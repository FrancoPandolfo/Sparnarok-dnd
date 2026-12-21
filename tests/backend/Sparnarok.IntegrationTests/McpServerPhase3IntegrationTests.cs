using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Infrastructure.Persistence;
using Xunit;

namespace Sparnarok.IntegrationTests;

/// <summary>
/// Pruebas de integración reales de protocolo MCP (Streamable HTTP JSON-RPC en <c>/mcp</c>) para Fase 3:
/// Notas privadas de sesión (con RLS estricto entre usuarios), Encuentros, Party Stash, Fondos DM-only,
/// Simulación Montecarlo con techo de iteraciones, Resources y Prompts.
/// </summary>
public class McpServerPhase3IntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public McpServerPhase3IntegrationTests(CustomWebApplicationFactory factory)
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
    public async Task McpEndpoint_ListsPhase3ToolsResourcesAndPromptsAndReadsProfileResource()
    {
        var email = $"mcp-p3-discovery-{Guid.NewGuid():N}@sparnarok.dnd";
        var jwtClient = _factory.CreateAuthenticatedClient(email, "Discovery User");
        var patClient = await CreatePatClientAsync(jwtClient, "Discovery PAT", McpScopes.CodexRead, McpScopes.NotesRead, McpScopes.PartiesRead);

        // 1. tools/list incluye las 13 herramientas de Fase 3
        var (toolsStatus, toolsDoc) = await SendMcpRpcAsync(patClient, new { jsonrpc = "2.0", id = 1, method = "tools/list", @params = new { } });
        toolsStatus.Should().Be(HttpStatusCode.OK);
        var toolNames = toolsDoc!.RootElement.GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(t => t.GetProperty("name").GetString()).ToHashSet();

        toolNames.Should().Contain(new[]
        {
            "list_my_parties",
            "list_session_notes",
            "get_session_note",
            "create_session_note",
            "update_session_note",
            "append_to_session_note",
            "delete_session_note",
            "list_encounters",
            "create_encounter",
            "get_party_stash",
            "add_stash_item",
            "update_party_funds",
            "run_montecarlo_simulation"
        });

        // 2. prompts/list + prompts/get
        var (promptsStatus, promptsDoc) = await SendMcpRpcAsync(patClient, new { jsonrpc = "2.0", id = 2, method = "prompts/list", @params = new { } });
        promptsStatus.Should().Be(HttpStatusCode.OK);
        var promptNames = promptsDoc!.RootElement.GetProperty("result").GetProperty("prompts").EnumerateArray()
            .Select(p => p.GetProperty("name").GetString()).ToHashSet();
        promptNames.Should().Contain(new[] { "import_monsters_from_text", "summarize_session_to_note", "design_balanced_encounter" });

        var (getPromptStatus, getPromptDoc) = await SendMcpRpcAsync(patClient, new
        {
            jsonrpc = "2.0",
            id = 3,
            method = "prompts/get",
            @params = new
            {
                name = "summarize_session_to_note",
                arguments = new { partyReference = "Fellowship", rawSessionNotes = "Met the goblin king." }
            }
        });
        getPromptStatus.Should().Be(HttpStatusCode.OK);
        getPromptDoc!.RootElement.GetProperty("result").GetProperty("messages").GetArrayLength().Should().BeGreaterThan(0);

        // 3. resources/read -> sparnarok://me y sparnarok://bestiary/summary
        var (meStatus, meDoc) = await SendMcpRpcAsync(patClient, new
        {
            jsonrpc = "2.0",
            id = 4,
            method = "resources/read",
            @params = new { uri = "sparnarok://me" }
        });
        meStatus.Should().Be(HttpStatusCode.OK);
        var meText = meDoc!.RootElement.GetProperty("result").GetProperty("contents")[0].GetProperty("text").GetString()!;
        using var meJson = JsonDocument.Parse(meText);
        meJson.RootElement.GetProperty("email").GetString().Should().Be(email);
        meJson.RootElement.GetProperty("authMethod").GetString().Should().Be(McpScopes.PatAuthMethod);

        var (summaryStatus, summaryDoc) = await SendMcpRpcAsync(patClient, new
        {
            jsonrpc = "2.0",
            id = 5,
            method = "resources/read",
            @params = new { uri = "sparnarok://bestiary/summary" }
        });
        summaryStatus.Should().Be(HttpStatusCode.OK);
        var summaryText = summaryDoc!.RootElement.GetProperty("result").GetProperty("contents")[0].GetProperty("text").GetString()!;
        using var summaryJson = JsonDocument.Parse(summaryText);
        summaryJson.RootElement.TryGetProperty("totalCreatures", out _).Should().BeTrue();
    }

    [Fact]
    public async Task SessionNotesTools_FullLifecycleAndStrictRowLevelSecurityBetweenPartyMembers()
    {
        var dmJwt = _factory.CreateAuthenticatedClient($"mcp-dm-{Guid.NewGuid():N}@sparnarok.dnd", "DM Notes");
        var playerJwt = _factory.CreateAuthenticatedClient($"mcp-player-{Guid.NewGuid():N}@sparnarok.dnd", "Player Notes");

        // Crear Party como DM y unir al Player mediante inviteToken
        var createPartyResp = await dmJwt.PostAsJsonAsync("/api/v1/parties", new CreatePartyRequestDto("MCP Notes Party", new List<Guid>(), "DungeonMaster", "Grand DM"));
        createPartyResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var party = await createPartyResp.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions);
        party.Should().NotBeNull();

        var joinResp = await playerJwt.PostAsJsonAsync($"/api/v1/parties/join/{party!.InviteToken}", new JoinPartyRequestDto("Player", "Curious Rogue"));
        joinResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var dmPat = await CreatePatClientAsync(dmJwt, "DM Notes PAT", McpScopes.NotesRead, McpScopes.NotesWrite);
        var playerPat = await CreatePatClientAsync(playerJwt, "Player Notes PAT", McpScopes.NotesRead, McpScopes.NotesWrite);

        // 1. list_my_parties funciona con notes:read
        var (_, partiesDoc) = await SendMcpRpcAsync(dmPat, new { jsonrpc = "2.0", id = 10, method = "tools/call", @params = new { name = "list_my_parties", arguments = new { } } });
        var (partiesErr, partiesBody) = ParseToolCallResult(partiesDoc!);
        partiesErr.Should().BeFalse();
        partiesBody.RootElement.GetProperty("count").GetInt32().Should().BeGreaterThanOrEqualTo(1);

        // 2. DM crea una nota privada vía MCP
        var (_, createDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 11,
            method = "tools/call",
            @params = new
            {
                name = "create_session_note",
                arguments = new { partyId = party.Id, title = "Sesión 1: Secretos del DM", contentMarkdown = "# Trampa\nEl cofre tiene veneno." }
            }
        });
        var (createErr, createBody) = ParseToolCallResult(createDoc!);
        createErr.Should().BeFalse();
        var noteId = createBody.RootElement.GetProperty("id").GetGuid();

        // 3. DM anexa contenido con append_to_session_note
        var (_, appendDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 12,
            method = "tools/call",
            @params = new
            {
                name = "append_to_session_note",
                arguments = new { partyId = party.Id, noteId, markdownSection = "## Botín\n- 150 GP" }
            }
        });
        var (appendErr, appendBody) = ParseToolCallResult(appendDoc!);
        appendErr.Should().BeFalse();
        appendBody.RootElement.GetProperty("content").GetString().Should().Contain("El cofre tiene veneno.").And.Contain("## Botín");

        // 4. Player de la MISMA Party NO puede ver ni leer la nota privada del DM (RLS estricto)
        var (_, playerListDoc) = await SendMcpRpcAsync(playerPat, new
        {
            jsonrpc = "2.0",
            id = 13,
            method = "tools/call",
            @params = new { name = "list_session_notes", arguments = new { partyId = party.Id } }
        });
        var (pListErr, pListBody) = ParseToolCallResult(playerListDoc!);
        pListErr.Should().BeFalse();
        pListBody.RootElement.GetProperty("count").GetInt32().Should().Be(0);

        var (_, playerReadDoc) = await SendMcpRpcAsync(playerPat, new
        {
            jsonrpc = "2.0",
            id = 14,
            method = "tools/call",
            @params = new { name = "get_session_note", arguments = new { partyId = party.Id, noteId } }
        });
        var (pReadErr, pReadBody) = ParseToolCallResult(playerReadDoc!);
        pReadErr.Should().BeTrue();
        pReadBody.RootElement.GetProperty("code").GetString().Should().Be("FORBIDDEN");

        // 5. delete_session_note exige confirm=true
        var (_, delNoConfirmDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 15,
            method = "tools/call",
            @params = new { name = "delete_session_note", arguments = new { partyId = party.Id, noteId, confirm = false } }
        });
        var (delNoErr, delNoBody) = ParseToolCallResult(delNoConfirmDoc!);
        delNoErr.Should().BeTrue();
        delNoBody.RootElement.GetProperty("code").GetString().Should().Be("VALIDATION_ERROR");

        var (_, delConfirmDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 16,
            method = "tools/call",
            @params = new { name = "delete_session_note", arguments = new { partyId = party.Id, noteId, confirm = true } }
        });
        var (delErr, delBody) = ParseToolCallResult(delConfirmDoc!);
        delErr.Should().BeFalse();
        delBody.RootElement.GetProperty("deleted").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task StashEncounterAndSimulationTools_EnforceDmFundsAndMontecarloCap()
    {
        var dmJwt = _factory.CreateAuthenticatedClient($"mcp-dm-sim-{Guid.NewGuid():N}@sparnarok.dnd", "DM Sim");
        var playerJwt = _factory.CreateAuthenticatedClient($"mcp-player-sim-{Guid.NewGuid():N}@sparnarok.dnd", "Player Sim");

        var createPartyResp = await dmJwt.PostAsJsonAsync("/api/v1/parties", new CreatePartyRequestDto("MCP Tactical Party", new List<Guid>(), "DungeonMaster", "Tactician DM"));
        var party = await createPartyResp.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions);
        await playerJwt.PostAsJsonAsync($"/api/v1/parties/join/{party!.InviteToken}", new JoinPartyRequestDto("Player", "Fighter"));

        var dmPat = await CreatePatClientAsync(dmJwt, "DM Tactical PAT", McpScopes.CodexRead, McpScopes.BestiaryWrite, McpScopes.PartiesRead, McpScopes.PartiesWrite, McpScopes.SimulationRun);
        var playerPat = await CreatePatClientAsync(playerJwt, "Player Tactical PAT", McpScopes.PartiesRead, McpScopes.PartiesWrite);

        // 1. Player puede añadir botín al Stash
        var (_, addStashDoc) = await SendMcpRpcAsync(playerPat, new
        {
            jsonrpc = "2.0",
            id = 20,
            method = "tools/call",
            @params = new
            {
                name = "add_stash_item",
                arguments = new { partyId = party.Id, name = "Potion of Healing", quantity = 3, weight = 0.5m, rarity = "Common", itemType = "Potion" }
            }
        });
        var (addErr, addBody) = ParseToolCallResult(addStashDoc!);
        addErr.Should().BeFalse();
        addBody.RootElement.GetProperty("name").GetString().Should().Be("Potion of Healing");

        // 2. Player NO puede modificar fondos (solo DM) -> FORBIDDEN
        var (_, playerFundsDoc) = await SendMcpRpcAsync(playerPat, new
        {
            jsonrpc = "2.0",
            id = 21,
            method = "tools/call",
            @params = new { name = "update_party_funds", arguments = new { partyId = party.Id, goldPieces = 999 } }
        });
        var (pfErr, pfBody) = ParseToolCallResult(playerFundsDoc!);
        pfErr.Should().BeTrue();
        pfBody.RootElement.GetProperty("code").GetString().Should().Be("FORBIDDEN");

        // 3. DM sí puede actualizar fondos y get_party_stash refleja tanto el ítem como los fondos
        var (_, dmFundsDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 22,
            method = "tools/call",
            @params = new { name = "update_party_funds", arguments = new { partyId = party.Id, goldPieces = 250, platinumPieces = 5 } }
        });
        var (dfErr, dfBody) = ParseToolCallResult(dmFundsDoc!);
        dfErr.Should().BeFalse();
        dfBody.RootElement.GetProperty("goldPieces").GetInt32().Should().Be(250);

        var (_, stashDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 23,
            method = "tools/call",
            @params = new { name = "get_party_stash", arguments = new { partyId = party.Id } }
        });
        var (stErr, stBody) = ParseToolCallResult(stashDoc!);
        stErr.Should().BeFalse();
        stBody.RootElement.GetProperty("items").GetArrayLength().Should().Be(1);

        // 4. Crear héroe custom y monstruo, armar encuentro y correr Montecarlo (cap 5000 + ejecución real)
        var (_, heroDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 24,
            method = "tools/call",
            @params = new { name = "create_custom_hero", arguments = new { name = "MCP Paladin", maxHitPoints = 45, armorClass = 18, level = 5, archetype = "Fighter 2H", expectedDpr = 18.0 } }
        });
        var heroId = ParseToolCallResult(heroDoc!).Payload.RootElement.GetProperty("id").GetGuid();

        var (_, foeDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 25,
            method = "tools/call",
            @params = new { name = "create_custom_hero", arguments = new { name = "MCP Orc Warchief", maxHitPoints = 40, armorClass = 15, level = 4, expectedDpr = 14.0 } }
        });
        var foeId = ParseToolCallResult(foeDoc!).Payload.RootElement.GetProperty("id").GetGuid();

        var (_, encDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 26,
            method = "tools/call",
            @params = new { name = "create_encounter", arguments = new { name = "Bridge Ambush", creatureIds = new[] { foeId }, partyId = party.Id, difficultyNotes = "Moderate" } }
        });
        var (encErr, encBody) = ParseToolCallResult(encDoc!);
        encErr.Should().BeFalse();
        encBody.RootElement.GetProperty("name").GetString().Should().Be("Bridge Ambush");

        // Cap > 5000 -> VALIDATION_ERROR
        var (_, capDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 27,
            method = "tools/call",
            @params = new
            {
                name = "run_montecarlo_simulation",
                arguments = new
                {
                    teamA = new[] { new { creatureId = heroId } },
                    teamB = new[] { new { creatureId = foeId } },
                    iterations = 10000
                }
            }
        });
        var (capErr, capBody) = ParseToolCallResult(capDoc!);
        capErr.Should().BeTrue();
        capBody.RootElement.GetProperty("code").GetString().Should().Be("VALIDATION_ERROR");

        // Simulación válida (200 iteraciones)
        var (_, simDoc) = await SendMcpRpcAsync(dmPat, new
        {
            jsonrpc = "2.0",
            id = 28,
            method = "tools/call",
            @params = new
            {
                name = "run_montecarlo_simulation",
                arguments = new
                {
                    teamA = new[] { new { creatureId = heroId } },
                    teamB = new[] { new { creatureId = foeId } },
                    iterations = 200,
                    targetingStrategy = "LowestHp"
                }
            }
        });
        var (simErr, simBody) = ParseToolCallResult(simDoc!);
        simErr.Should().BeFalse();
        simBody.RootElement.GetProperty("totalIterations").GetInt32().Should().Be(200);
    }

    [Fact]
    public async Task McpEndpoint_EnforcesPerTokenRateLimitWith429ProblemDetailsAndRetryAfter()
    {
        using var rateLimitedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Mcp:RateLimitPermitLimit"] = "2",
                    ["Mcp:RateLimitWindowSeconds"] = "60"
                });
            });
        });

        var jwtClient = _factory.CreateAuthenticatedClient($"mcp-ratelimit-{Guid.NewGuid():N}@sparnarok.dnd", "RateLimit Tester");
        var createResp = await jwtClient.PostAsJsonAsync(
            "/api/v1/tokens",
            new CreateApiTokenRequestDto("RateLimit PAT", new[] { McpScopes.CodexRead }, ExpiresInDays: 7));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResp.Content.ReadFromJsonAsync<CreateApiTokenResponseDto>(_jsonOptions);

        var patClient = rateLimitedFactory.CreateClient();
        patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", created!.PlainTextToken);

        var rpcPayload = new { jsonrpc = "2.0", id = 1, method = "tools/list", @params = new { } };

        var (status1, _) = await SendMcpRpcAsync(patClient, rpcPayload);
        var (status2, _) = await SendMcpRpcAsync(patClient, rpcPayload);

        status1.Should().Be(HttpStatusCode.OK);
        status2.Should().Be(HttpStatusCode.OK);

        // La 3ª solicitud en la misma ventana debe devolver 429 con Retry-After y ProblemDetails RFC 7807
        using var req3 = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(JsonSerializer.Serialize(rpcPayload), Encoding.UTF8, "application/json")
        };
        req3.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req3.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var resp3 = await patClient.SendAsync(req3);
        resp3.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        resp3.Headers.Contains("Retry-After").Should().BeTrue();
        resp3.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");

        var rawProblem = await resp3.Content.ReadAsStringAsync();
        using var problemDoc = JsonDocument.Parse(rawProblem);
        problemDoc.RootElement.GetProperty("status").GetInt32().Should().Be(429);
        problemDoc.RootElement.GetProperty("errorCode").GetString().Should().Be("RATE_LIMIT_EXCEEDED");
        problemDoc.RootElement.GetProperty("correlationId").GetString().Should().NotBeNullOrWhiteSpace();
    }
}
