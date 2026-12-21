using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Enums;
using Xunit;

namespace Sparnarok.IntegrationTests;

public class RestApiPatSecurityAndSwaggerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions;

    public RestApiPatSecurityAndSwaggerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        _jsonOptions.Converters.Add(new JsonStringEnumConverter());
    }

    private async Task<string> IssuePatAsync(HttpClient jwtClient, params string[] scopes)
    {
        var createResp = await jwtClient.PostAsJsonAsync("/api/v1/tokens", new CreateApiTokenRequestDto(
            Name: $"REST PAT {Guid.NewGuid():N}",
            Scopes: scopes,
            ExpiresInDays: 30));

        createResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResp.Content.ReadFromJsonAsync<CreateApiTokenResponseDto>(_jsonOptions);
        created.Should().NotBeNull();
        created!.PlainTextToken.Should().StartWith(McpScopes.TokenPrefix);
        return created.PlainTextToken;
    }

    [Fact]
    public async Task RestApiWithPat_EnforcesGranularScopesAndBlocksTokenEscalation()
    {
        var email = $"pat-rest-{Guid.NewGuid():N}@sparnarok.dnd";
        var jwtClient = _factory.CreateAuthenticatedClient(email, "PAT REST User");

        // 1. Read-only PAT (codex:read)
        var readOnlyPat = await IssuePatAsync(jwtClient, McpScopes.CodexRead);
        var patClient = _factory.CreateClient();
        patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", readOnlyPat);

        var listResp = await patClient.GetAsync("/api/v1/creatures");
        listResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var meResp = await patClient.GetAsync("/api/auth/me");
        meResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Missing bestiary:write -> 403 ProblemDetails with INSUFFICIENT_SCOPE
        var createResp = await patClient.PostAsJsonAsync("/api/v1/creatures", new CreateCreatureRequestDto(
            Name: $"BlockedGoblin_{Guid.NewGuid():N}",
            Size: CreatureSize.Small,
            Type: CreatureType.Humanoid,
            Alignment: "Neutral Evil",
            ChallengeRating: 0.25,
            SpeedFeet: 30,
            Strength: 8,
            Dexterity: 14,
            Constitution: 10,
            Intelligence: 10,
            Wisdom: 8,
            Charisma: 8,
            MaxHitPoints: 7,
            ArmorClassBase: 13,
            ShieldBonus: 0,
            AllowsDexterityModifier: true,
            MaxDexterityModifier: null));

        createResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        createResp.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        var createProblem = await createResp.Content.ReadFromJsonAsync<ProblemDetails>(_jsonOptions);
        createProblem.Should().NotBeNull();
        createProblem!.Extensions["errorCode"]?.ToString().Should().Be("INSUFFICIENT_SCOPE");
        createProblem.Extensions.ContainsKey("correlationId").Should().BeTrue();

        // Missing parties:read -> 403
        var partiesResp = await patClient.GetAsync("/api/v1/parties");
        partiesResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Token management blocked for PAT -> 403 PAT_ENDPOINT_FORBIDDEN
        var tokensResp = await patClient.GetAsync("/api/v1/tokens");
        tokensResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var tokensProblem = await tokensResp.Content.ReadFromJsonAsync<ProblemDetails>(_jsonOptions);
        tokensProblem!.Extensions["errorCode"]?.ToString().Should().Be("PAT_ENDPOINT_FORBIDDEN");

        // Profile mutation blocked for PAT -> 403 PAT_ENDPOINT_FORBIDDEN
        var profilePutResp = await patClient.PutAsJsonAsync("/api/users/profile", new { globalNickname = "Hijacked" });
        profilePutResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. Write PAT (bestiary:write) succeeds on POST /api/v1/creatures
        var writePat = await IssuePatAsync(jwtClient, McpScopes.CodexRead, McpScopes.BestiaryWrite);
        patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", writePat);

        var okCreateResp = await patClient.PostAsJsonAsync("/api/v1/creatures", new CreateCreatureRequestDto(
            Name: $"AllowedGoblin_{Guid.NewGuid():N}",
            Size: CreatureSize.Small,
            Type: CreatureType.Humanoid,
            Alignment: "Neutral Evil",
            ChallengeRating: 0.25,
            SpeedFeet: 30,
            Strength: 8,
            Dexterity: 14,
            Constitution: 10,
            Intelligence: 10,
            Wisdom: 8,
            Charisma: 8,
            MaxHitPoints: 7,
            ArmorClassBase: 13,
            ShieldBonus: 0,
            AllowsDexterityModifier: true,
            MaxDexterityModifier: null));

        okCreateResp.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task RestApiWithPat_EnforcesPerTokenRateLimitingWith429ProblemDetails()
    {
        await using var rlFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RestApi:PatRateLimitPermitLimit"] = "2",
                    ["RestApi:PatRateLimitWindowSeconds"] = "60"
                });
            });
        });

        var email = $"pat-rl-{Guid.NewGuid():N}@sparnarok.dnd";
        var jwtClient = _factory.CreateAuthenticatedClient(email, "PAT RateLimit User");
        var pat = await IssuePatAsync(jwtClient, McpScopes.CodexRead);

        var patClient = rlFactory.CreateClient();
        patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pat);

        var r1 = await patClient.GetAsync("/api/v1/creatures");
        var r2 = await patClient.GetAsync("/api/v1/creatures");
        var r3 = await patClient.GetAsync("/api/v1/creatures");

        r1.StatusCode.Should().Be(HttpStatusCode.OK);
        r2.StatusCode.Should().Be(HttpStatusCode.OK);
        r3.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        r3.Headers.Contains("Retry-After").Should().BeTrue();
        r3.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task SwaggerOpenApiJson_IsServedWhenEnabledAndDocumentsBearerAuthAndBulkEndpoint()
    {
        await using var swaggerFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ENABLE_SWAGGER"] = "true"
                });
            });
        });

        var client = swaggerFactory.CreateClient();
        var resp = await client.GetAsync("/swagger/v1/swagger.json");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        var json = await resp.Content.ReadAsStringAsync();
        json.Should().Contain("Sparnarok: The Architect's Codex API");
        json.Should().Contain("spk_live_");
        json.Should().ContainEquivalentOf("/api/v1/creatures/bulk");
    }

    [Fact]
    public async Task McpWhitelist_BlocksUnlistedUsersAllowsWhitelistedAndAdminsAndRevokesPatWhenRemoved()
    {
        var allowedEmail = $"wl-ok-{Guid.NewGuid():N}@sparnarok.dnd";
        var blockedEmail = $"wl-no-{Guid.NewGuid():N}@sparnarok.dnd";

        await using var wlFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Mcp:RequireWhitelist"] = "true",
                    ["Mcp:AllowedEmails"] = allowedEmail
                });
            });
        });

        var allowedJwtSource = _factory.CreateAuthenticatedClient(allowedEmail, "Whitelisted User");
        var blockedJwtSource = _factory.CreateAuthenticatedClient(blockedEmail, "Blocked User");
        var adminJwtSource = _factory.CreateAdminClient();

        // 1. Blocked user: canUseMcp=false on /me and 403 on /api/v1/tokens
        var blockedClient = wlFactory.CreateClient();
        blockedClient.DefaultRequestHeaders.Authorization = blockedJwtSource.DefaultRequestHeaders.Authorization;

        var blockedMe = await blockedClient.GetFromJsonAsync<AuthResponseDto>("/api/auth/me", _jsonOptions);
        blockedMe!.CanUseMcp.Should().BeFalse();

        var blockedCreate = await blockedClient.PostAsJsonAsync("/api/v1/tokens", new CreateApiTokenRequestDto(
            "Blocked Token", new[] { McpScopes.CodexRead }, 30));
        blockedCreate.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. Whitelisted user: canUseMcp=true, creates PAT, and accesses REST with PAT
        var allowedClient = wlFactory.CreateClient();
        allowedClient.DefaultRequestHeaders.Authorization = allowedJwtSource.DefaultRequestHeaders.Authorization;

        var allowedMe = await allowedClient.GetFromJsonAsync<AuthResponseDto>("/api/auth/me", _jsonOptions);
        allowedMe!.CanUseMcp.Should().BeTrue();

        var pat = await IssuePatAsync(allowedClient, McpScopes.CodexRead);
        var patClient = wlFactory.CreateClient();
        patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pat);
        (await patClient.GetAsync("/api/v1/creatures")).StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Admin user: always allowed even when not in Mcp:AllowedEmails
        var adminClient = wlFactory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = adminJwtSource.DefaultRequestHeaders.Authorization;
        var adminMe = await adminClient.GetFromJsonAsync<AuthResponseDto>("/api/auth/me", _jsonOptions);
        adminMe!.CanUseMcp.Should().BeTrue();

        // 4. Removing user from whitelist immediately invalidates their existing PAT (401)
        await using var strictFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Mcp:RequireWhitelist"] = "true",
                    ["Mcp:AllowedEmails"] = "someone-else@sparnarok.dnd"
                });
            });
        });

        var revokedPatClient = strictFactory.CreateClient();
        revokedPatClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pat);
        var afterRemovalResp = await revokedPatClient.GetAsync("/api/auth/me");
        afterRemovalResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
