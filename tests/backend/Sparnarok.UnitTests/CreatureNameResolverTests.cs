using FluentAssertions;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.ValueObjects;
using Sparnarok.Api.Mcp;
using Xunit;

namespace Sparnarok.UnitTests;

public class CreatureNameResolverTests
{
    private static Creature MakeCreature(string name, Guid? id = null) =>
        new(
            name,
            CreatureSize.Large,
            CreatureType.Dragon,
            "Chaotic Evil",
            10,
            40,
            AbilityScores.StandardBaseline,
            new HitPoints(100),
            new ArmorClass(16, 0, false),
            id: id);

    [Fact]
    public void Resolve_MatchesSpanishDragonNamesAndFuzzyTyposDeterministically()
    {
        var whiteDragon = MakeCreature("Adult White Dragon");
        var blackYoung = MakeCreature("Young Black Dragon");
        var aarakocra = MakeCreature("Aarakocra");
        var goblin = MakeCreature("Goblin");
        var catalog = new[] { whiteDragon, blackYoung, aarakocra, goblin };

        // Peter's exact scenario
        CreatureNameResolver.Resolve("Dragon adulto blanco", catalog).Match!.Id.Should().Be(whiteDragon.Id);
        CreatureNameResolver.Resolve("Dragón adulto blanco", catalog).Match!.Id.Should().Be(whiteDragon.Id);
        CreatureNameResolver.Resolve("araacokras", catalog).Match!.Id.Should().Be(aarakocra.Id);
        CreatureNameResolver.Resolve("dragon joven negro", catalog).Match!.Id.Should().Be(blackYoung.Id);
        CreatureNameResolver.Resolve("trasgos", catalog).Match!.Id.Should().Be(goblin.Id);
    }

    [Fact]
    public void Resolve_MatchesByExactGuid()
    {
        var fixedId = Guid.NewGuid();
        var creature = MakeCreature("Ancient Red Dragon", fixedId);

        var result = CreatureNameResolver.Resolve(fixedId.ToString(), new[] { creature });
        result.Match.Should().NotBeNull();
        result.Match!.Id.Should().Be(fixedId);
    }

    [Fact]
    public void Resolve_ReturnsSuggestionsWhenCreatureIsNotFound()
    {
        var catalog = new[]
        {
            MakeCreature("Adult White Dragon"),
            MakeCreature("Adult Black Dragon"),
            MakeCreature("Young Black Dragon"),
        };

        var result = CreatureNameResolver.Resolve("Dragon purpura cosmico", catalog);
        result.Match.Should().BeNull();
        result.IsAmbiguous.Should().BeFalse();
        result.Suggestions.Should().NotBeEmpty();
        result.Suggestions.Should().Contain("Adult White Dragon");
    }

    [Fact]
    public void Resolve_HandlesEmptyInputSafely()
    {
        var catalog = new[] { MakeCreature("Goblin") };
        var result = CreatureNameResolver.Resolve("   ", catalog);
        result.Match.Should().BeNull();
        result.Suggestions.Should().BeEmpty();
    }
}
