using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Infrastructure.Persistence;
using Xunit;

namespace Sparnarok.IntegrationTests;

public class CreatureCustomEffectsIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public CreatureCustomEffectsIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        TestDatabaseInitializer.EnsureCreated(db);
    }

    [Fact]
    public async Task CustomEffects_FullLifecycleExaltationAndAntiIdor_WorksEndToEnd()
    {
        using var ownerClient = _factory.CreateAuthenticatedClient($"judope_{Guid.NewGuid():N}@sparnarok.dnd", "Judope Owner");
        using var strangerClient = _factory.CreateAuthenticatedClient($"stranger_{Guid.NewGuid():N}@sparnarok.dnd", "Stranger");

        // 1. Create hero Judope
        var heroRes = await ownerClient.PostAsJsonAsync("/api/v1/creatures/custom", new CreateCustomHeroRequestDto
        {
            Name = "Judope",
            MaxHitPoints = 52,
            ArmorClass = 16,
            Level = 6,
            Archetype = "Rogue Sneak Attack"
        }, _jsonOptions);
        heroRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var hero = await heroRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);

        // Create party with Judope
        var partyRes = await ownerClient.PostAsJsonAsync("/api/v1/parties", new CreatePartyRequestDto(
            $"Party Custom Effects {Guid.NewGuid():N}"[..24],
            new List<Guid> { hero!.Id }), _jsonOptions);
        partyRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var party = await partyRes.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions);

        // 2. Create Exaltation ("Dagas Exaltadas", exhaustionOnEnd = 2)
        var createRes = await ownerClient.PostAsJsonAsync(
            $"/api/v1/creatures/{hero.Id}/custom-effects",
            new UpsertCreatureCustomEffectRequestDto(
                Name: "Dagas Exaltadas",
                Kind: "Exaltation",
                Description: "Exalta las dagas durante el combate.",
                ExhaustionOnEnd: 2),
            _jsonOptions);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createRes.Content.ReadFromJsonAsync<CreatureCustomEffectDto>(_jsonOptions);
        created!.IsActive.Should().BeFalse();
        created.ExhaustionOnEnd.Should().Be(2);

        // 3. Create StartOfTurn Heal item effect
        var regenRes = await ownerClient.PostAsJsonAsync(
            $"/api/v1/creatures/{hero.Id}/custom-effects",
            new UpsertCreatureCustomEffectRequestDto(
                Name: "Anillo de Regeneración",
                Kind: "ItemEffect",
                Description: "Curate al principio de turno.",
                TurnTrigger: "StartOfTurn",
                TriggerEffectType: "Heal",
                TriggerFormula: "1d6+2"),
            _jsonOptions);
        regenRes.StatusCode.Should().Be(HttpStatusCode.Created);

        // 4. Reject malicious oversized dice formula (anti-DoS) -> 400
        var badFormulaRes = await ownerClient.PostAsJsonAsync(
            $"/api/v1/creatures/{hero.Id}/custom-effects",
            new UpsertCreatureCustomEffectRequestDto(
                Name: "Malicioso",
                Kind: "ItemEffect",
                TurnTrigger: "StartOfTurn",
                TriggerEffectType: "Damage",
                TriggerFormula: "999d999"),
            _jsonOptions);
        badFormulaRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 5. Anti-IDOR: stranger cannot read or mutate Judope's custom effects -> 403
        (await strangerClient.GetAsync($"/api/v1/creatures/{hero.Id}/custom-effects")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await strangerClient.PostAsync($"/api/v1/creatures/{hero.Id}/custom-effects/{created.Id}/activate", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await strangerClient.DeleteAsync($"/api/v1/creatures/{hero.Id}/custom-effects/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 6. Batch party endpoint returns both effects
        var partyEffectsRes = await ownerClient.GetAsync($"/api/v1/parties/{party!.Id}/custom-effects");
        partyEffectsRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var partyEffects = await partyEffectsRes.Content.ReadFromJsonAsync<List<CreatureCustomEffectDto>>(_jsonOptions);
        partyEffects.Should().HaveCount(2);

        // 7. Activate Exaltation -> End Exaltation -> returns exhaustionDeltaAdded = 2
        var actRes = await ownerClient.PostAsync($"/api/v1/creatures/{hero.Id}/custom-effects/{created.Id}/activate", null);
        actRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await actRes.Content.ReadFromJsonAsync<CreatureCustomEffectDto>(_jsonOptions))!.IsActive.Should().BeTrue();

        var endRes = await ownerClient.PostAsync($"/api/v1/creatures/{hero.Id}/custom-effects/{created.Id}/end", null);
        endRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var endBody = await endRes.Content.ReadFromJsonAsync<EndCreatureCustomEffectResponseDto>(_jsonOptions);
        endBody!.Effect.IsActive.Should().BeFalse();
        endBody.ExhaustionDeltaAdded.Should().Be(2);

        // 8. Delete effect -> 204
        (await ownerClient.DeleteAsync($"/api/v1/creatures/{hero.Id}/custom-effects/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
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
    public async Task McpEndpoint_CustomEffectsTools_EnforcesScopesAndRunsFullLifecycle()
    {
        var email = $"mcp-effects-{Guid.NewGuid():N}@sparnarok.dnd";
        using var jwtClient = _factory.CreateAuthenticatedClient(email, "Effects MCP User");

        // Create hero
        var heroRes = await jwtClient.PostAsJsonAsync("/api/v1/creatures/custom", new CreateCustomHeroRequestDto
        {
            Name = "Judope MCP",
            MaxHitPoints = 48,
            ArmorClass = 16,
            Level = 6,
            Archetype = "Rogue Sneak Attack"
        }, _jsonOptions);
        heroRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var hero = await heroRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);

        using var readOnlyPat = await CreatePatClientAsync(jwtClient, "Read Only Effects PAT", McpScopes.CodexRead);
        using var writePat = await CreatePatClientAsync(jwtClient, "Write Effects PAT", McpScopes.CodexRead, McpScopes.BestiaryWrite);

        // 1. Read-only PAT cannot call upsert_creature_custom_effect
        var (deniedStatus, deniedDoc) = await SendMcpRpcAsync(readOnlyPat, new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/call",
            @params = new
            {
                name = "upsert_creature_custom_effect",
                arguments = new
                {
                    creatureIdOrName = hero!.Id.ToString(),
                    name = "Dagas Exaltadas",
                    kind = "Exaltation",
                    exhaustionOnEnd = 2
                }
            }
        });
        deniedStatus.Should().Be(HttpStatusCode.OK);
        var (deniedIsError, deniedPayload) = ParseToolCallResult(deniedDoc!);
        deniedIsError.Should().BeTrue();
        deniedPayload.RootElement.GetProperty("code").GetString().Should().Contain("FORBIDDEN");

        // 2. Write PAT upserts Exaltation
        var (upsertStatus, upsertDoc) = await SendMcpRpcAsync(writePat, new
        {
            jsonrpc = "2.0",
            id = 2,
            method = "tools/call",
            @params = new
            {
                name = "upsert_creature_custom_effect",
                arguments = new
                {
                    creatureIdOrName = hero.Id.ToString(),
                    name = "Dagas Exaltadas",
                    kind = "Exaltation",
                    description = "Exalta las dagas en combate.",
                    exhaustionOnEnd = 2
                }
            }
        });
        upsertStatus.Should().Be(HttpStatusCode.OK);
        var (upsertIsError, upsertPayload) = ParseToolCallResult(upsertDoc!);
        upsertIsError.Should().BeFalse();
        var effectId = upsertPayload.RootElement.GetProperty("effect").GetProperty("id").GetString();
        effectId.Should().NotBeNullOrWhiteSpace();

        // 3. Read-only PAT can list custom effects
        var (listStatus, listDoc) = await SendMcpRpcAsync(readOnlyPat, new
        {
            jsonrpc = "2.0",
            id = 3,
            method = "tools/call",
            @params = new
            {
                name = "list_creature_custom_effects",
                arguments = new { creatureIdOrName = hero.Id.ToString() }
            }
        });
        listStatus.Should().Be(HttpStatusCode.OK);
        var (listIsError, listPayload) = ParseToolCallResult(listDoc!);
        listIsError.Should().BeFalse();
        listPayload.RootElement.GetProperty("count").GetInt32().Should().Be(1);

        // 4. Write PAT activates then ends Exaltation -> returns exhaustionDeltaAdded = 2
        var (_, actDoc) = await SendMcpRpcAsync(writePat, new
        {
            jsonrpc = "2.0",
            id = 4,
            method = "tools/call",
            @params = new
            {
                name = "toggle_creature_custom_effect",
                arguments = new { creatureIdOrName = hero.Id.ToString(), effectIdOrName = effectId, activate = true }
            }
        });
        var (actIsError, actPayload) = ParseToolCallResult(actDoc!);
        actIsError.Should().BeFalse();
        actPayload.RootElement.GetProperty("effect").GetProperty("isActive").GetBoolean().Should().BeTrue();

        var (_, endDoc) = await SendMcpRpcAsync(writePat, new
        {
            jsonrpc = "2.0",
            id = 5,
            method = "tools/call",
            @params = new
            {
                name = "toggle_creature_custom_effect",
                arguments = new { creatureIdOrName = hero.Id.ToString(), effectIdOrName = effectId, activate = false }
            }
        });
        var (endIsError, endPayload) = ParseToolCallResult(endDoc!);
        endIsError.Should().BeFalse();
        endPayload.RootElement.GetProperty("exhaustionDeltaAdded").GetInt32().Should().Be(2);
    }
}
