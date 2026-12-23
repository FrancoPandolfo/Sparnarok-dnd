using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.ValueObjects;
using Sparnarok.Api.Infrastructure.Persistence;
using Xunit;
using DomainAction = Sparnarok.Api.Domain.Entities.Action;

namespace Sparnarok.IntegrationTests;

/// <summary>
/// Pruebas de integración reales vía protocolo MCP (/mcp) para Fase B:
/// build_and_launch_combat (resolución ES/EN, proyección asimétrica LiveCombat, RBAC DM)
/// y clone_creature_actions (clonación selectiva, anti-duplicados y anti-IDOR).
/// </summary>
public class McpCombatBuilderAndCloningIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public McpCombatBuilderAndCloningIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;

        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        TestDatabaseInitializer.EnsureCreated(context);
    }

    private async Task<HttpClient> CreatePatClientAsync(HttpClient jwtClient, string tokenName, params string[] scopes)
    {
        var createResp = await jwtClient.PostAsJsonAsync(
            "/api/v1/tokens",
            new CreateApiTokenRequestDto(tokenName, scopes, ExpiresInDays: 7));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createResp.Content.ReadFromJsonAsync<CreateApiTokenResponseDto>(_jsonOptions);
        var patClient = _factory.CreateClient();
        patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", created!.PlainTextToken);
        return patClient;
    }

    private static async Task<(HttpStatusCode StatusCode, JsonDocument? Json)> SendMcpRpcAsync(
        HttpClient client,
        object rpcPayload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(JsonSerializer.Serialize(rpcPayload), Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode || string.IsNullOrWhiteSpace(raw))
        {
            return (response.StatusCode, null);
        }

        var jsonText = raw.Trim();
        if (jsonText.Contains("data:", StringComparison.Ordinal))
        {
            var dataLines = jsonText
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.StartsWith("data:", StringComparison.Ordinal))
                .Select(l => l["data:".Length..].Trim())
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .ToList();

            jsonText = dataLines.Last();
        }

        return (response.StatusCode, JsonDocument.Parse(jsonText));
    }

    private static (bool IsError, JsonDocument Payload) ParseToolCallResult(JsonDocument rpcDoc)
    {
        var result = rpcDoc.RootElement.GetProperty("result");
        var isError = result.TryGetProperty("isError", out var errProp) && errProp.GetBoolean();
        var text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
        return (isError, JsonDocument.Parse(text));
    }

    [Fact]
    public async Task BuildAndLaunchCombat_ResolvesSpanishAndFuzzyNames_LaunchesLiveCombatAndEnforcesDmRbac()
    {
        var dmEmail = $"mcp-combat-dm-{Guid.NewGuid():N}@sparnarok.dnd";
        var playerEmail = $"mcp-combat-player-{Guid.NewGuid():N}@sparnarok.dnd";
        var dmJwt = _factory.CreateAuthenticatedClient(dmEmail, "Combat DM");
        var playerJwt = _factory.CreateAuthenticatedClient(playerEmail, "Combat Player");

        var dmPat = await CreatePatClientAsync(dmJwt, "Combat DM PAT", McpScopes.PartiesRead, McpScopes.PartiesWrite, McpScopes.CodexRead);
        var playerPat = await CreatePatClientAsync(playerJwt, "Combat Player PAT", McpScopes.PartiesRead, McpScopes.PartiesWrite);

        // Seed bestiary monsters globally for this test (unique suffix-free canonical names if not present)
        var whiteDragon = new Creature("Adult White Dragon", CreatureSize.Huge, CreatureType.Dragon, "Chaotic Evil", 13, 40, AbilityScores.StandardBaseline, new HitPoints(200), new ArmorClass(18, 0, false), ownerUserId: null);
        var aarakocra = new Creature("Aarakocra", CreatureSize.Medium, CreatureType.Humanoid, "Neutral Good", 0.25, 20, AbilityScores.StandardBaseline, new HitPoints(13), new ArmorClass(12, 0, false), ownerUserId: null);
        var youngBlack = new Creature("Young Black Dragon", CreatureSize.Large, CreatureType.Dragon, "Chaotic Evil", 7, 40, AbilityScores.StandardBaseline, new HitPoints(127), new ArmorClass(18, 0, false), ownerUserId: null);

        var seededIds = new List<Guid>();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            foreach (var candidate in new[] { whiteDragon, aarakocra, youngBlack })
            {
                if (!await db.Creatures.AnyAsync(c => c.OwnerUserId == null && c.Name == candidate.Name))
                {
                    db.Creatures.Add(candidate);
                    seededIds.Add(candidate.Id);
                }
            }
            await db.SaveChangesAsync();
        }

        // Create hero and Party as DM, and join as Player
        var heroRes = await dmJwt.PostAsJsonAsync("/api/v1/creatures/custom", new CreateCustomHeroRequestDto
        {
            Name = "Judope",
            MaxHitPoints = 58,
            ArmorClass = 16,
            Level = 7,
            Archetype = "Rogue Sneak Attack"
        }, _jsonOptions);
        heroRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var hero = await heroRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);

        var partyName = $"La Fortaleza {Guid.NewGuid():N}"[..24];
        var partyRes = await dmJwt.PostAsJsonAsync("/api/v1/parties", new CreatePartyRequestDto(partyName, new List<Guid> { hero!.Id }), _jsonOptions);
        partyRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var party = await partyRes.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions);

        var joinRes = await playerJwt.PostAsJsonAsync($"/api/v1/parties/join/{party!.InviteToken}", new JoinPartyRequestDto("Player", "Judope"), _jsonOptions);
        joinRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 1. Player (non-DM) trying to invoke build_and_launch_combat -> FORBIDDEN
        var (forbStatus, forbDoc) = await SendMcpRpcAsync(playerPat, new
        {
            jsonrpc = "2.0",
            id = 10,
            method = "tools/call",
            @params = new
            {
                name = "build_and_launch_combat",
                arguments = new
                {
                    partyIdOrName = party.Id.ToString(),
                    enemies = new[] { new { name = "Aarakocra", quantity = 1 } }
                }
            }
        });
        forbStatus.Should().Be(HttpStatusCode.OK);
        var (forbIsErr, forbPayload) = ParseToolCallResult(forbDoc!);
        forbIsErr.Should().BeTrue();
        forbPayload.RootElement.GetProperty("code").GetString().Should().Be("FORBIDDEN");

        // 2. Unresolved creature returns UNRESOLVED_CREATURES with suggestions
        var (_, unresDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 11,
            method = "tools/call",
            @params = new
            {
                name = "build_and_launch_combat",
                arguments = new
                {
                    partyIdOrName = party.Name,
                    enemies = new[] { new { name = "Dragon Purpura Inexistente", quantity = 1 } }
                }
            }
        });
        var (unresIsErr, unresPayload) = ParseToolCallResult(unresDoc!);
        unresIsErr.Should().BeTrue();
        unresPayload.RootElement.GetProperty("code").GetString().Should().Be("UNRESOLVED_CREATURES");

        // 3. DM invokes Peter's exact scenario by Party name + Spanish/fuzzy monster names
        var (okStatus, okDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 12,
            method = "tools/call",
            @params = new
            {
                name = "build_and_launch_combat",
                arguments = new
                {
                    partyIdOrName = party.Name,
                    enemies = new object[]
                    {
                        new { name = "Dragon adulto blanco", quantity = 1, visibleToPlayers = false },
                        new { name = "araacokras", quantity = 2, visibleToPlayers = true },
                        new { name = "dragon joven negro", quantity = 1, visibleToPlayers = false }
                    },
                    launchLiveCombat = true,
                    autoRollMonsterInitiative = true
                }
            }
        });
        okStatus.Should().Be(HttpStatusCode.OK);
        var (okIsErr, okPayload) = ParseToolCallResult(okDoc!);
        okIsErr.Should().BeFalse();
        okPayload.RootElement.GetProperty("launchedLive").GetBoolean().Should().BeTrue();
        okPayload.RootElement.GetProperty("enemyInstancesCount").GetInt32().Should().Be(4);
        okPayload.RootElement.GetProperty("combatantsCount").GetInt32().Should().Be(5); // 1 hero + 4 enemies

        // 4. Verify LiveCombatManager asymmetric projections (DM sees all 5, Player only sees Hero + 2 visible Aarakocras)
        var combatManager = _factory.Services.GetRequiredService<ILiveCombatManager>();
        var dmProj = combatManager.CreateDmProjection(party.Id);
        dmProj.Combatants.Should().HaveCount(5);
        dmProj.Combatants.Should().Contain(c => c.Name == "Adult White Dragon");
        dmProj.Combatants.Should().Contain(c => c.Name == "Aarakocra #1");
        dmProj.Combatants.Should().Contain(c => c.Name == "Aarakocra #2");
        dmProj.Combatants.Should().Contain(c => c.Name == "Young Black Dragon");

        var playerProj = combatManager.CreatePlayerProjection(party.Id);
        playerProj.Combatants.Should().HaveCount(3);
        playerProj.Combatants.Should().NotContain(c => c.Name == "Adult White Dragon");
        playerProj.Combatants.Should().NotContain(c => c.Name == "Young Black Dragon");

        // Cleanup seeded global creatures
        if (seededIds.Count > 0)
        {
            using var cleanScope = _factory.Services.CreateScope();
            var db = cleanScope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            var toRemove = await db.Creatures.Where(c => seededIds.Contains(c.Id)).ToListAsync();
            db.Creatures.RemoveRange(toRemove);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task CloneCreatureActions_ClonesSelectedActionsAndPreventsIdor()
    {
        var userEmail = $"mcp-clone-user-{Guid.NewGuid():N}@sparnarok.dnd";
        var otherEmail = $"mcp-clone-other-{Guid.NewGuid():N}@sparnarok.dnd";
        var userJwt = _factory.CreateAuthenticatedClient(userEmail, "Clone User");
        var otherJwt = _factory.CreateAuthenticatedClient(otherEmail, "Other User");

        var userPat = await CreatePatClientAsync(userJwt, "Clone PAT", McpScopes.CodexRead, McpScopes.BestiaryWrite);

        // Seed a global source dragon with Special + Action + LegendaryAction
        var sourceName = $"Clone Source Dragon {Guid.NewGuid():N}"[..28];
        var sourceDragon = new Creature(sourceName, CreatureSize.Huge, CreatureType.Dragon, "Chaotic Evil", 14, 40, AbilityScores.StandardBaseline, new HitPoints(195), new ArmorClass(19, 0, false), ownerUserId: null);
        sourceDragon.AddAction(new DomainAction(sourceDragon.Id, "Bite", ActionType.Action, "Melee bite", true, 10, "2d10+6", DamageType.Piercing, AbilityScoreType.Strength));
        sourceDragon.AddAction(new DomainAction(sourceDragon.Id, "Wing Attack", ActionType.LegendaryAction, "Beats wings", false, 0, "2d6+6", DamageType.Bludgeoning, null));
        sourceDragon.AddAction(new DomainAction(sourceDragon.Id, "Amphibious", ActionType.Special, "Breathes air and water", false, 0, "", null, null));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            db.Creatures.Add(sourceDragon);
            await db.SaveChangesAsync();
        }

        // Create user's own target creature AND another user's private creature
        var targetRes = await userJwt.PostAsJsonAsync("/api/v1/creatures", new CreateCreatureRequestDto("My Custom Wyrm", CreatureSize.Large, CreatureType.Dragon, "Neutral", 10), _jsonOptions);
        var targetCreature = await targetRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);

        var otherRes = await otherJwt.PostAsJsonAsync("/api/v1/creatures", new CreateCreatureRequestDto("Other User Wyrm", CreatureSize.Large, CreatureType.Dragon, "Neutral", 10), _jsonOptions);
        var otherCreature = await otherRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);

        // 1. Happy path: clone Bite & Wing Attack into user's target creature
        var (okStatus, okDoc) = await SendMcpRpcAsync(userPat, new
        {
            jsonrpc = "2.0",
            id = 20,
            method = "tools/call",
            @params = new
            {
                name = "clone_creature_actions",
                arguments = new
                {
                    sourceCreatureIdOrName = sourceName,
                    targetCreatureId = targetCreature!.Id,
                    actionNames = new[] { "Bite", "Wing Attack" }
                }
            }
        });
        okStatus.Should().Be(HttpStatusCode.OK);
        var (isErr, payload) = ParseToolCallResult(okDoc!);
        isErr.Should().BeFalse();
        payload.RootElement.GetProperty("clonedCount").GetInt32().Should().Be(2);
        payload.RootElement.GetProperty("totalTargetActions").GetInt32().Should().Be(2);

        // 2. Anti-IDOR: user CANNOT clone into another user's creature -> FORBIDDEN
        var (_, idorDoc) = await SendMcpRpcAsync(userPat, new
        {
            jsonrpc = "2.0",
            id = 21,
            method = "tools/call",
            @params = new
            {
                name = "clone_creature_actions",
                arguments = new
                {
                    sourceCreatureIdOrName = sourceName,
                    targetCreatureId = otherCreature!.Id
                }
            }
        });
        var (idorErr, idorPayload) = ParseToolCallResult(idorDoc!);
        idorErr.Should().BeTrue();
        idorPayload.RootElement.GetProperty("code").GetString().Should().Be("FORBIDDEN");

        // 3. Anti-IDOR: non-admin CANNOT clone into a global public creature -> FORBIDDEN
        var (_, globalDoc) = await SendMcpRpcAsync(userPat, new
        {
            jsonrpc = "2.0",
            id = 22,
            method = "tools/call",
            @params = new
            {
                name = "clone_creature_actions",
                arguments = new
                {
                    sourceCreatureIdOrName = sourceName,
                    targetCreatureId = sourceDragon.Id
                }
            }
        });
        var (globalErr, globalPayload) = ParseToolCallResult(globalDoc!);
        globalErr.Should().BeTrue();
        globalPayload.RootElement.GetProperty("code").GetString().Should().Be("FORBIDDEN");

        // Cleanup
        using (var cleanScope = _factory.Services.CreateScope())
        {
            var db = cleanScope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            var src = await db.Creatures.FirstOrDefaultAsync(c => c.Id == sourceDragon.Id);
            if (src != null)
            {
                db.Creatures.Remove(src);
                await db.SaveChangesAsync();
            }
        }
    }
}
