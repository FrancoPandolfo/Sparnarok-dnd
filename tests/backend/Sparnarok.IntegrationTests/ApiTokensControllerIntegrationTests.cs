using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Infrastructure.Persistence;
using Xunit;

namespace Sparnarok.IntegrationTests;

/// <summary>
/// Pruebas de integración extremo a extremo para la gestión de Personal Access Tokens (PAT),
/// scopes granulares, prevención de escalada de privilegios y autenticación dual JWT + PAT (Fase 1 MCP).
/// </summary>
public class ApiTokensControllerIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public ApiTokensControllerIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;

        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        TestDatabaseInitializer.EnsureCreated(context);
    }

    [Fact]
    public async Task GetAvailableScopes_ReflectsAdminEligibilityAndRejectsAnonymous()
    {
        var anonymousClient = _factory.CreateClient();
        var anonResponse = await anonymousClient.GetAsync("/api/v1/tokens/scopes");
        anonResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var regularClient = _factory.CreateAuthenticatedClient($"pat-scopes-user-{Guid.NewGuid():N}@sparnarok.dnd", "Regular User");
        var regularResponse = await regularClient.GetAsync("/api/v1/tokens/scopes");
        regularResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var regularScopes = await regularResponse.Content.ReadFromJsonAsync<List<McpScopeCatalogItemDto>>(_jsonOptions);
        regularScopes.Should().NotBeNull();
        regularScopes!.Single(s => s.Scope == McpScopes.CatalogAdmin).Eligible.Should().BeFalse();
        regularScopes.Single(s => s.Scope == McpScopes.NotesWrite).Eligible.Should().BeTrue();

        var adminClient = _factory.CreateAdminClient();
        var adminResponse = await adminClient.GetAsync("/api/v1/tokens/scopes");
        adminResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var adminScopes = await adminResponse.Content.ReadFromJsonAsync<List<McpScopeCatalogItemDto>>(_jsonOptions);
        adminScopes!.Single(s => s.Scope == McpScopes.CatalogAdmin).Eligible.Should().BeTrue();
    }

    [Fact]
    public async Task CreateUseAndRevokeToken_FullLifecycleWorksWithDualAuth()
    {
        var email = $"pat-owner-{Guid.NewGuid():N}@sparnarok.dnd";
        var jwtClient = _factory.CreateAuthenticatedClient(email, "DM Pat Owner");

        // 1. Crear PAT desde sesión JWT
        var createRequest = new CreateApiTokenRequestDto(
            "Antigravity Local",
            new[] { McpScopes.CodexRead, McpScopes.NotesRead, McpScopes.NotesWrite },
            ExpiresInDays: 30);

        var createResponse = await jwtClient.PostAsJsonAsync("/api/v1/tokens", createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createResponse.Content.ReadFromJsonAsync<CreateApiTokenResponseDto>(_jsonOptions);
        created.Should().NotBeNull();
        created!.PlainTextToken.Should().StartWith(McpScopes.TokenPrefix);
        created.Token.Name.Should().Be("Antigravity Local");
        created.Token.TokenPrefix.Should().Be(created.PlainTextToken[..16]);
        created.Token.IsActive.Should().BeTrue();
        created.Token.Scopes.Should().Equal(McpScopes.CodexRead, McpScopes.NotesRead, McpScopes.NotesWrite);

        // 2. Listar tokens no expone el secreto en texto plano
        var listResponse = await jwtClient.GetAsync("/api/v1/tokens");
        listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var rawListJson = await listResponse.Content.ReadAsStringAsync();
        rawListJson.Should().NotContain(created.PlainTextToken);
        var listed = JsonSerializer.Deserialize<List<ApiTokenSummaryDto>>(rawListJson, _jsonOptions);
        listed.Should().ContainSingle(t => t.Id == created.Token.Id);

        // 3. Autenticar contra un endpoint protegido (/api/auth/me) usando el PAT
        var patClient = _factory.CreateClient();
        patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", created.PlainTextToken);
        var meResponse = await patClient.GetAsync("/api/auth/me");
        meResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var me = await meResponse.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        me.Should().NotBeNull();
        me!.Email.Should().Be(email);

        // 4. Un PAT NO puede gestionar (listar, crear ni revocar) otros PATs -> 403 Forbidden
        var patListAttempt = await patClient.GetAsync("/api/v1/tokens");
        patListAttempt.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var patCreateAttempt = await patClient.PostAsJsonAsync("/api/v1/tokens", createRequest);
        patCreateAttempt.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var patRevokeAttempt = await patClient.DeleteAsync($"/api/v1/tokens/{created.Token.Id}");
        patRevokeAttempt.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 5. Otro usuario no puede revocar el token del propietario -> 404 NotFound
        var otherUserClient = _factory.CreateAuthenticatedClient($"other-{Guid.NewGuid():N}@sparnarok.dnd", "Other");
        var crossRevoke = await otherUserClient.DeleteAsync($"/api/v1/tokens/{created.Token.Id}");
        crossRevoke.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 6. El propietario revoca el token desde su sesión JWT -> 204 NoContent
        var revokeResponse = await jwtClient.DeleteAsync($"/api/v1/tokens/{created.Token.Id}");
        revokeResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 7. El PAT revocado queda invalidado inmediatamente -> 401 Unauthorized
        var afterRevokeMe = await patClient.GetAsync("/api/auth/me");
        afterRevokeMe.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreateToken_RejectsAdminScopeEscalationForNonAdminAndAllowsForAdmin()
    {
        var regularClient = _factory.CreateAuthenticatedClient($"nonadmin-{Guid.NewGuid():N}@sparnarok.dnd", "Regular");

        var escalationRequest = new CreateApiTokenRequestDto(
            "Attempted Admin Token",
            new[] { McpScopes.CodexRead, McpScopes.CatalogAdmin },
            ExpiresInDays: 7);

        var forbiddenResponse = await regularClient.PostAsJsonAsync("/api/v1/tokens", escalationRequest);
        forbiddenResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await forbiddenResponse.Content.ReadFromJsonAsync<ProblemDetails>(_jsonOptions);
        problem.Should().NotBeNull();
        problem!.Status.Should().Be(403);
        problem.Detail.Should().Contain("catalog:admin");

        // Admin sí puede emitir un token con catalog:admin y autenticarse con él
        var adminClient = _factory.CreateAdminClient();
        var adminCreateResponse = await adminClient.PostAsJsonAsync("/api/v1/tokens", escalationRequest);
        adminCreateResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var adminToken = await adminCreateResponse.Content.ReadFromJsonAsync<CreateApiTokenResponseDto>(_jsonOptions);
        adminToken!.Token.Scopes.Should().Contain(McpScopes.CatalogAdmin);

        var adminPatClient = _factory.CreateClient();
        adminPatClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.PlainTextToken);
        var meResponse = await adminPatClient.GetAsync("/api/auth/me");
        meResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CreateToken_WithInvalidPayload_ReturnsLocalizedValidationProblemDetails()
    {
        var jwtClient = _factory.CreateAuthenticatedClient($"validator-{Guid.NewGuid():N}@sparnarok.dnd", "Validator Tester");
        jwtClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");

        var invalidRequest = new CreateApiTokenRequestDto(
            "X",
            new[] { "bogus:scope" },
            ExpiresInDays: 999);

        var response = await jwtClient.PostAsJsonAsync("/api/v1/tokens", invalidRequest);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var validation = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(_jsonOptions);
        validation.Should().NotBeNull();
        validation!.Errors.Should().ContainKey("Name");
        validation.Errors.Should().ContainKey("ExpiresInDays");
        validation.Errors.Keys.Should().Contain(k => k.StartsWith("Scopes", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnknownPat_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            $"{McpScopes.TokenPrefix}nonexistent_secret_token_value_1234567890");

        var response = await client.GetAsync("/api/auth/me");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
