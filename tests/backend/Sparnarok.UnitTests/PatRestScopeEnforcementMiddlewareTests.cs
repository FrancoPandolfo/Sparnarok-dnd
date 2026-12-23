using FluentAssertions;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Middleware;
using Xunit;

namespace Sparnarok.UnitTests;

public class PatRestScopeEnforcementMiddlewareTests
{
    [Theory]
    [InlineData("/api/v1/creatures", "GET", McpScopes.CodexRead)]
    [InlineData("/api/v1/creatures/11111111-1111-1111-1111-111111111111", "GET", McpScopes.CodexRead)]
    [InlineData("/api/v1/creatures", "POST", McpScopes.BestiaryWrite)]
    [InlineData("/api/v1/creatures/bulk", "POST", McpScopes.BestiaryWrite)]
    [InlineData("/api/v1/creatures/11111111-1111-1111-1111-111111111111", "DELETE", McpScopes.BestiaryWrite)]
    [InlineData("/api/v1/creatures/11111111-1111-1111-1111-111111111111/custom-effects", "GET", McpScopes.CodexRead)]
    [InlineData("/api/v1/creatures/11111111-1111-1111-1111-111111111111/custom-effects", "POST", McpScopes.BestiaryWrite)]
    [InlineData("/api/v1/creatures/11111111-1111-1111-1111-111111111111/custom-effects/22222222-2222-2222-2222-222222222222", "DELETE", McpScopes.BestiaryWrite)]
    [InlineData("/api/v1/weaponmasteries", "GET", McpScopes.CodexRead)]
    [InlineData("/api/v1/dpr-baselines", "GET", McpScopes.CodexRead)]
    [InlineData("/api/v1/reference/equipment", "GET", McpScopes.CodexRead)]
    [InlineData("/api/ingestion/weapons", "GET", McpScopes.CodexRead)]
    [InlineData("/api/ingestion/weapons", "POST", McpScopes.CatalogAdmin)]
    [InlineData("/api/ingestion/open5e/monsters/sync", "POST", McpScopes.CatalogAdmin)]
    [InlineData("/api/v1/parties/11111111-1111-1111-1111-111111111111/notes", "GET", McpScopes.NotesRead)]
    [InlineData("/api/v1/parties/11111111-1111-1111-1111-111111111111/notes", "POST", McpScopes.NotesWrite)]
    [InlineData("/api/v1/parties/11111111-1111-1111-1111-111111111111/notes/22222222-2222-2222-2222-222222222222", "DELETE", McpScopes.NotesWrite)]
    [InlineData("/api/v1/parties", "GET", McpScopes.PartiesRead)]
    [InlineData("/api/v1/parties/11111111-1111-1111-1111-111111111111/stash", "GET", McpScopes.PartiesRead)]
    [InlineData("/api/v1/parties/11111111-1111-1111-1111-111111111111/stash", "POST", McpScopes.PartiesWrite)]
    [InlineData("/api/v1/parties/11111111-1111-1111-1111-111111111111/custom-effects", "GET", McpScopes.PartiesRead)]
    [InlineData("/api/v1/parties/11111111-1111-1111-1111-111111111111/journal-settings", "GET", McpScopes.PartiesRead)]
    [InlineData("/api/v1/parties/11111111-1111-1111-1111-111111111111/journal-settings", "PUT", McpScopes.PartiesWrite)]
    [InlineData("/api/v1/encounters", "GET", McpScopes.PartiesRead)]
    [InlineData("/api/v1/encounters", "POST", McpScopes.PartiesWrite)]
    [InlineData("/api/simulation/montecarlo", "POST", McpScopes.SimulationRun)]
    public void ResolveRequiredScope_MapsKnownRoutesToExpectedScope(string path, string method, string expectedScope)
    {
        var decision = PatRestScopeEnforcementMiddleware.ResolveRequiredScope(path, method);

        decision.IsDeniedForPat.Should().BeFalse();
        decision.RequiredScope.Should().Be(expectedScope);
    }

    [Theory]
    [InlineData("/api/auth/me", "GET")]
    [InlineData("/api/users/profile", "GET")]
    [InlineData("/api/v1/codexstatus", "GET")]
    [InlineData("/api/v1/health", "GET")]
    public void ResolveRequiredScope_AllowsIdentityAndHealthReadRoutesForAnyPat(string path, string method)
    {
        var decision = PatRestScopeEnforcementMiddleware.ResolveRequiredScope(path, method);

        decision.IsDeniedForPat.Should().BeFalse();
        decision.RequiredScope.Should().BeNull();
    }

    [Theory]
    [InlineData("/api/v1/tokens", "GET")]
    [InlineData("/api/v1/tokens", "POST")]
    [InlineData("/api/v1/tokens/11111111-1111-1111-1111-111111111111", "DELETE")]
    [InlineData("/api/auth/set-password", "POST")]
    [InlineData("/api/auth/link-google", "POST")]
    [InlineData("/api/users/profile", "PUT")]
    [InlineData("/api/v1/weaponmasteries", "POST")]
    [InlineData("/api/v1/unknown-future-admin-endpoint", "POST")]
    public void ResolveRequiredScope_DeniesSensitiveAndUnknownRoutesFailClosed(string path, string method)
    {
        var decision = PatRestScopeEnforcementMiddleware.ResolveRequiredScope(path, method);

        decision.IsDeniedForPat.Should().BeTrue();
    }
}
