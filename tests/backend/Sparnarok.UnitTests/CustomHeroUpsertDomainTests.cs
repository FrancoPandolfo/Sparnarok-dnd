using FluentAssertions;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.ValueObjects;
using Sparnarok.Api.Middleware;
using Xunit;

namespace Sparnarok.UnitTests;

public class CustomHeroUpsertDomainTests
{
    [Fact]
    public void UpdateCustomHeroProfile_UpdatesFieldsPreservesIdAndClampsCurrentHp()
    {
        var originalId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var hero = new Creature(
            "Sir Kaelen",
            CreatureSize.Medium,
            CreatureType.Humanoid,
            "Heroic",
            challengeRating: 1,
            speedFeet: 30,
            abilityScores: new AbilityScores(16, 12, 14, 10, 10, 14),
            hitPoints: new HitPoints(45, 45),
            armorClass: new ArmorClass(17, 0, false),
            id: originalId,
            isPlayerCharacter: true,
            level: 4,
            expectedDpr: 18.5,
            archetype: "Paladin 2H",
            ownerUserId: ownerId);

        hero.UpdateCustomHeroProfile(
            "Sir Kaelen",
            maxHitPoints: 38,
            armorClassBase: 19,
            speedFeet: 35,
            abilityScores: new AbilityScores(18, 12, 16, 10, 12, 16),
            level: 5,
            expectedDpr: 24.0,
            archetype: "Paladin 2H");

        hero.Id.Should().Be(originalId);
        hero.OwnerUserId.Should().Be(ownerId);
        hero.IsPlayerCharacter.Should().BeTrue();
        hero.Level.Should().Be(5);
        hero.HitPoints.Max.Should().Be(38);
        hero.HitPoints.Current.Should().Be(38);
        hero.EffectiveArmorClass.Should().Be(19);
        hero.SpeedFeet.Should().Be(35);
        hero.AbilityScores.Strength.Should().Be(18);
        hero.ExpectedDpr.Should().Be(24.0);
    }

    [Theory]
    [InlineData("/api/v1/creatures/custom/upsert", "POST", McpScopes.BestiaryWrite)]
    [InlineData("/api/v1/parties/11111111-1111-1111-1111-111111111111/characters/22222222-2222-2222-2222-222222222222", "POST", McpScopes.PartiesWrite)]
    [InlineData("/api/v1/parties/11111111-1111-1111-1111-111111111111/characters/22222222-2222-2222-2222-222222222222", "DELETE", McpScopes.PartiesWrite)]
    public void PatRestScopeEnforcement_MapsNewCustomHeroAndPartyCharacterRoutes(string path, string method, string expectedScope)
    {
        var decision = PatRestScopeEnforcementMiddleware.ResolveRequiredScope(path, method);

        decision.IsDeniedForPat.Should().BeFalse();
        decision.RequiredScope.Should().Be(expectedScope);
    }
}
