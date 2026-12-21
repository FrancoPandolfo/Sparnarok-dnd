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

/// <summary>
/// Pruebas de integración reales de protocolo MCP (Streamable HTTP JSON-RPC en <c>/mcp</c>)
/// autenticadas mediante Personal Access Tokens (<c>spk_live_...</c>) para Fase 2:
/// descubrimiento de herramientas, enforcement de scopes/roles, bestiario y catálogo global.
/// </summary>
public class McpServerPhase2IntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public McpServerPhase2IntegrationTests(CustomWebApplicationFactory factory)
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
        created.Should().NotBeNull();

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

        // Streamable HTTP puede responder en JSON directo o en formato SSE ("data: {...}")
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
    public async Task McpEndpoint_RejectsAnonymousRequestsWith401()
    {
        var anonClient = _factory.CreateClient();
        var (status, _) = await SendMcpRpcAsync(anonClient, new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/list",
            @params = new { }
        });

        status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task McpEndpoint_InitializeAndListTools_ExposesAllPhase2BestiaryAndCatalogTools()
    {
        var jwtClient = _factory.CreateAuthenticatedClient($"mcp-list-{Guid.NewGuid():N}@sparnarok.dnd", "MCP List User");
        var patClient = await CreatePatClientAsync(jwtClient, "List Tools PAT", McpScopes.CodexRead);

        var (initStatus, initDoc) = await SendMcpRpcAsync(patClient, new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "initialize",
            @params = new
            {
                protocolVersion = "2025-03-26",
                capabilities = new { },
                clientInfo = new { name = "sparnarok-test-client", version = "1.0.0" }
            }
        });

        initStatus.Should().Be(HttpStatusCode.OK);
        initDoc.Should().NotBeNull();
        initDoc!.RootElement.GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString()
            .Should().Be("sparnarok-mcp");

        var (listStatus, listDoc) = await SendMcpRpcAsync(patClient, new
        {
            jsonrpc = "2.0",
            id = 2,
            method = "tools/list",
            @params = new { }
        });

        listStatus.Should().Be(HttpStatusCode.OK);
        var toolNames = listDoc!.RootElement
            .GetProperty("result")
            .GetProperty("tools")
            .EnumerateArray()
            .Select(t => t.GetProperty("name").GetString())
            .ToHashSet();

        toolNames.Should().Contain(new[]
        {
            "search_creatures",
            "get_creature",
            "create_creature",
            "bulk_upsert_creatures",
            "add_creature_action",
            "equip_creature",
            "create_custom_hero",
            "list_weapons",
            "list_armors",
            "list_weapon_masteries",
            "upsert_weapons",
            "upsert_armors",
            "sync_open5e_catalog"
        });
    }

    [Fact]
    public async Task RegularUserPat_EnforcesScopesAndAllowsPersonalBestiaryOperations()
    {
        var jwtClient = _factory.CreateAuthenticatedClient($"mcp-user-{Guid.NewGuid():N}@sparnarok.dnd", "MCP Regular User");
        var readOnlyPat = await CreatePatClientAsync(jwtClient, "ReadOnly PAT", McpScopes.CodexRead);
        var writerPat = await CreatePatClientAsync(jwtClient, "Bestiary Writer PAT", McpScopes.CodexRead, McpScopes.BestiaryWrite);

        // 1. Read-only PAT no puede crear criaturas -> FORBIDDEN
        var (forbidStatus, forbidDoc) = await SendMcpRpcAsync(readOnlyPat, new
        {
            jsonrpc = "2.0",
            id = 10,
            method = "tools/call",
            @params = new
            {
                name = "create_creature",
                arguments = new { name = "Denied Goblin", size = "Small", type = "Humanoid" }
            }
        });

        forbidStatus.Should().Be(HttpStatusCode.OK);
        var (isError, errBody) = ParseToolCallResult(forbidDoc!);
        isError.Should().BeTrue();
        errBody.RootElement.GetProperty("code").GetString().Should().Be("FORBIDDEN");
        errBody.RootElement.GetProperty("correlationId").GetString().Should().NotBeNullOrWhiteSpace();

        // 2. Writer PAT sí puede crear su propia criatura
        var creatureName = $"Mcp Shadow Stalker {Guid.NewGuid():N}";
        var (createStatus, createDoc) = await SendMcpRpcAsync(writerPat, new
        {
            jsonrpc = "2.0",
            id = 11,
            method = "tools/call",
            @params = new
            {
                name = "create_creature",
                arguments = new
                {
                    name = creatureName,
                    size = "Medium",
                    type = "Monstrosity",
                    alignment = "Neutral Evil",
                    challengeRating = 3,
                    maxHitPoints = 45,
                    armorClassBase = 13,
                    dexterity = 16
                }
            }
        });

        createStatus.Should().Be(HttpStatusCode.OK);
        var (createErr, createBody) = ParseToolCallResult(createDoc!);
        createErr.Should().BeFalse();
        var createdId = createBody.RootElement.GetProperty("id").GetGuid();
        createdId.Should().NotBeEmpty();

        // 3. Agregar acción a la criatura creada
        var (_, actionDoc) = await SendMcpRpcAsync(writerPat, new
        {
            jsonrpc = "2.0",
            id = 12,
            method = "tools/call",
            @params = new
            {
                name = "add_creature_action",
                arguments = new
                {
                    creatureId = createdId,
                    name = "Shadow Claw",
                    type = "Action",
                    description = "Melee Weapon Attack.",
                    isAttack = true,
                    reachOrRangeFeet = 5,
                    damageFormula = "2d6+3",
                    damageType = "Slashing",
                    attackModifierAbility = "Dexterity"
                }
            }
        });
        var (actionErr, actionBody) = ParseToolCallResult(actionDoc!);
        actionErr.Should().BeFalse();
        actionBody.RootElement.GetProperty("name").GetString().Should().Be("Shadow Claw");

        // 4. Writer PAT NO puede publicar al catálogo global (isGlobal = true) ni hacer upsert de armas
        var (_, globalAttemptDoc) = await SendMcpRpcAsync(writerPat, new
        {
            jsonrpc = "2.0",
            id = 13,
            method = "tools/call",
            @params = new
            {
                name = "create_creature",
                arguments = new { name = "Unauthorized Global", size = "Large", type = "Dragon", isGlobal = true }
            }
        });
        var (globalErr, globalBody) = ParseToolCallResult(globalAttemptDoc!);
        globalErr.Should().BeTrue();
        globalBody.RootElement.GetProperty("code").GetString().Should().Be("FORBIDDEN");

        var (_, weaponAttemptDoc) = await SendMcpRpcAsync(writerPat, new
        {
            jsonrpc = "2.0",
            id = 14,
            method = "tools/call",
            @params = new
            {
                name = "upsert_weapons",
                arguments = new
                {
                    weapons = new[] { new { name = "Forbidden Blade", damage = "1d8", damageType = "Slashing" } }
                }
            }
        });
        var (weaponErr, weaponBody) = ParseToolCallResult(weaponAttemptDoc!);
        weaponErr.Should().BeTrue();
        weaponBody.RootElement.GetProperty("code").GetString().Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task AdminPat_CanBulkUpsertWeaponsArmorsAndGlobalCreaturesAndEquipCreature()
    {
        var adminJwt = _factory.CreateAdminClient();
        var adminPat = await CreatePatClientAsync(
            adminJwt,
            "Admin Catalog PAT",
            McpScopes.CodexRead,
            McpScopes.BestiaryWrite,
            McpScopes.CatalogAdmin);

        // 1. Upsert armas (1 válida + 1 inválida para comprobar reporte parcial)
        var weaponName = $"MCP Runeblade {Guid.NewGuid():N}";
        var (_, weaponsDoc1) = await SendMcpRpcAsync(adminPat, new
        {
            jsonrpc = "2.0",
            id = 20,
            method = "tools/call",
            @params = new
            {
                name = "upsert_weapons",
                arguments = new
                {
                    weapons = new object[]
                    {
                        new { name = weaponName, damage = "1d10", damageType = "Slashing", properties = "Versatile (1d12)", weight = 4.0, cost = "50 gp" },
                        new { name = "Broken Weapon", damage = "1d4", damageType = "NotAType", weight = 1.0 }
                    }
                }
            }
        });
        var (w1Err, w1Body) = ParseToolCallResult(weaponsDoc1!);
        w1Err.Should().BeFalse();
        w1Body.RootElement.GetProperty("inserted").GetInt32().Should().Be(1);
        w1Body.RootElement.GetProperty("errors").GetArrayLength().Should().Be(1);

        // Re-upsert idempotente -> actualiza el arma existente
        var (_, weaponsDoc2) = await SendMcpRpcAsync(adminPat, new
        {
            jsonrpc = "2.0",
            id = 21,
            method = "tools/call",
            @params = new
            {
                name = "upsert_weapons",
                arguments = new
                {
                    weapons = new object[]
                    {
                        new { name = weaponName, damage = "2d6", damageType = "Radiant", properties = "Heavy", weight = 5.0, cost = "120 gp" }
                    }
                }
            }
        });
        var (w2Err, w2Body) = ParseToolCallResult(weaponsDoc2!);
        w2Err.Should().BeFalse();
        w2Body.RootElement.GetProperty("updated").GetInt32().Should().Be(1);

        // 2. Upsert armadura + escudo
        var plateName = $"MCP Mythril Plate {Guid.NewGuid():N}";
        var shieldName = $"MCP Aegis Shield {Guid.NewGuid():N}";
        var (_, armorsDoc) = await SendMcpRpcAsync(adminPat, new
        {
            jsonrpc = "2.0",
            id = 22,
            method = "tools/call",
            @params = new
            {
                name = "upsert_armors",
                arguments = new
                {
                    armors = new object[]
                    {
                        new { name = plateName, category = "Heavy", armorClass = "18", strengthRequirement = 15, stealthDisadvantage = false, weight = 32.0, cost = "2000 gp" },
                        new { name = shieldName, category = "Shield", armorClass = "+2", weight = 6.0, cost = "10 gp" }
                    }
                }
            }
        });
        var (aErr, aBody) = ParseToolCallResult(armorsDoc!);
        aErr.Should().BeFalse();
        aBody.RootElement.GetProperty("inserted").GetInt32().Should().Be(2);
        var armorId = aBody.RootElement.GetProperty("affectedIds")[0].GetGuid();
        var shieldId = aBody.RootElement.GetProperty("affectedIds")[1].GetGuid();

        // 3. Bulk upsert bestia global
        var monsterName = $"MCP Obsidian Golem {Guid.NewGuid():N}";
        var (_, bulkDoc) = await SendMcpRpcAsync(adminPat, new
        {
            jsonrpc = "2.0",
            id = 23,
            method = "tools/call",
            @params = new
            {
                name = "bulk_upsert_creatures",
                arguments = new
                {
                    creatures = new object[]
                    {
                        new
                        {
                            name = monsterName,
                            size = "Large",
                            type = "Construct",
                            alignment = "Unaligned",
                            challengeRating = 8,
                            maxHitPoints = 120,
                            armorClassBase = 12,
                            strength = 20,
                            dexterity = 10
                        }
                    }
                }
            }
        });
        var (bErr, bBody) = ParseToolCallResult(bulkDoc!);
        bErr.Should().BeFalse();
        bBody.RootElement.GetProperty("inserted").GetInt32().Should().Be(1);
        var monsterId = bBody.RootElement.GetProperty("affectedIds")[0].GetGuid();

        // 4. Equipar armadura (18) + escudo (+2) -> CA efectiva debe recalcularse a 20
        var (_, equipDoc) = await SendMcpRpcAsync(adminPat, new
        {
            jsonrpc = "2.0",
            id = 24,
            method = "tools/call",
            @params = new
            {
                name = "equip_creature",
                arguments = new { creatureId = monsterId, armorId, shieldId }
            }
        });
        var (eqErr, eqBody) = ParseToolCallResult(equipDoc!);
        eqErr.Should().BeFalse();
        eqBody.RootElement.GetProperty("effectiveArmorClass").GetInt32().Should().Be(20);
    }
}
