using FluentAssertions;
using Sparnarok.Api.Application.Services;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.ValueObjects;

namespace Sparnarok.UnitTests;

public class EncounterGeneratorServiceTests
{
    private static Creature MakeCreature(string name, CreatureType type, double cr, bool isPlayerCharacter = false) =>
        new(
            name,
            CreatureSize.Medium,
            type,
            "Neutral",
            cr,
            30,
            new AbilityScores(12, 12, 12, 10, 10, 10),
            new HitPoints(20),
            new ArmorClass(13, 0, true, null),
            ownerUserId: isPlayerCharacter ? Guid.NewGuid() : null,
            isPlayerCharacter: isPlayerCharacter);

    [Fact]
    public void Generate_FiltersByCreatureTypeAndCrRange_AndRespectsMaxMonsters()
    {
        var catalog = new List<Creature>
        {
            MakeCreature("Skeleton", CreatureType.Undead, 0.25),
            MakeCreature("Ghoul", CreatureType.Undead, 1),
            MakeCreature("Wight", CreatureType.Undead, 3),
            MakeCreature("Goblin", CreatureType.Humanoid, 0.25),
            MakeCreature("Ancient Red Dragon", CreatureType.Dragon, 24),
        };

        var result = EncounterGeneratorService.Generate(
            heroLevels: new[] { 5, 5, 5, 5 },
            catalog: catalog,
            difficulty: "Moderate",
            creatureType: CreatureType.Undead,
            minChallengeRating: 0.5,
            maxChallengeRating: 5,
            maxMonsters: 4,
            seed: 42);

        result.Monsters.Should().NotBeEmpty();
        result.Monsters.Count.Should().BeLessThanOrEqualTo(4);
        result.Monsters.Should().OnlyContain(m => m.Type == CreatureType.Undead && m.ChallengeRating >= 0.5 && m.ChallengeRating <= 5);
        result.TargetBudgetXp.Should().Be(3000); // 4 x 750 (Level 5 Moderate DMG 2024)
        result.TotalXp.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Generate_ExcludesPlayerCharacters_AndReturnsEmptyWhenNoMatch()
    {
        var hero = MakeCreature("Thalion", CreatureType.Humanoid, 5, isPlayerCharacter: true);

        var result = EncounterGeneratorService.Generate(
            heroLevels: new[] { 5 },
            catalog: new[] { hero },
            difficulty: "Low",
            seed: 1);

        result.Monsters.Should().BeEmpty();
        result.TotalXp.Should().Be(0);
    }
}
