using FluentAssertions;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Middleware;
using Xunit;

namespace Sparnarok.UnitTests;

public class CampaignJournalDomainAndScopeTests
{
    [Fact]
    public void PartyJournalSettings_DefaultsToDisabled_AndNormalizesAllowedCategories()
    {
        var party = new Party(Guid.NewGuid(), "Compañía del Alba", Guid.NewGuid());
        party.AllowPlayerJournalContributions.Should().BeFalse();
        party.IsJournalCategoryAllowedForPlayers("Npc").Should().BeFalse();

        party.UpdateJournalSettings(true, new[] { "npc", "LOCATION", "InvalidCat", "Npc" });
        party.AllowPlayerJournalContributions.Should().BeTrue();
        party.GetAllowedPlayerJournalCategoriesList().Should().Equal("Npc", "Location");
        party.IsJournalCategoryAllowedForPlayers("Npc").Should().BeTrue();
        party.IsJournalCategoryAllowedForPlayers("Handout").Should().BeFalse();
    }

    [Fact]
    public void CampaignJournalEntry_EnforcesValidCategoryStatusAndLengths()
    {
        var entry = new CampaignJournalEntry(
            Guid.Empty,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "quest",
            "  Rescatar al Herrero  ",
            "El herrero fue visto cerca del bosque.",
            "active",
            isVisibleToPlayers: false,
            tags: "main, bosque");

        entry.Category.Should().Be("Quest");
        entry.Status.Should().Be("Active");
        entry.Title.Should().Be("Rescatar al Herrero");
        entry.IsVisibleToPlayers.Should().BeFalse();

        entry.SetVisibility(true);
        entry.IsVisibleToPlayers.Should().BeTrue();

        var invalidCat = () => new CampaignJournalEntry(
            Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), "SecretHack", "Title", "Body");
        invalidCat.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void PatRestScopeEnforcement_EnforcesNotesScopesForJournal_AndPartiesWriteForSettings()
    {
        var partyId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        PatRestScopeEnforcementMiddleware.ResolveRequiredScope($"/api/v1/parties/{partyId}/journal", "GET")
            .RequiredScope.Should().Be(McpScopes.NotesRead);

        PatRestScopeEnforcementMiddleware.ResolveRequiredScope($"/api/v1/parties/{partyId}/journal", "POST")
            .RequiredScope.Should().Be(McpScopes.NotesWrite);

        PatRestScopeEnforcementMiddleware.ResolveRequiredScope($"/api/v1/parties/{partyId}/journal/{entryId}/visibility", "PATCH")
            .RequiredScope.Should().Be(McpScopes.NotesWrite);

        PatRestScopeEnforcementMiddleware.ResolveRequiredScope($"/api/v1/parties/{partyId}/journal-settings", "PATCH")
            .RequiredScope.Should().Be(McpScopes.PartiesWrite);
    }
}
