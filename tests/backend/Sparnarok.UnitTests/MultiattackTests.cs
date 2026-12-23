using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.Services.Dice;
using Sparnarok.Api.Domain.Services.Rng;
using Sparnarok.Api.Domain.ValueObjects;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.UnitTests;

public class MultiattackTests
{
    private static Creature CreateFighter(string name, int hp = 60, int ac = 10, int attacksPerTurn = 1)
    {
        var creature = new Creature(
            name: name,
            size: CreatureSize.Medium,
            type: CreatureType.Humanoid,
            alignment: "Neutral",
            challengeRating: 1,
            speedFeet: 30,
            abilityScores: new AbilityScores(16, 12, 14, 10, 10, 10),
            hitPoints: new HitPoints(hp),
            armorClass: new ArmorClass(ac, 0, allowsDexterityModifier: false));

        if (attacksPerTurn > 1)
        {
            creature.SetAttacksPerTurn(attacksPerTurn);
        }

        return creature;
    }

    [Fact]
    public void SetAttacksPerTurn_ValidatesAllowedRange()
    {
        var hero = CreateFighter("Fighter");
        Assert.Equal(1, hero.AttacksPerTurn);

        hero.SetAttacksPerTurn(3);
        Assert.Equal(3, hero.AttacksPerTurn);

        Assert.Throws<ArgumentOutOfRangeException>(() => hero.SetAttacksPerTurn(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => hero.SetAttacksPerTurn(11));
    }

    [Fact]
    public void SimulateDuel_MultiattackExecutesMultipleAttacksInSameRound()
    {
        var fighter = CreateFighter("Fighter Lv5", hp: 60, ac: 15, attacksPerTurn: 2);
        var ogre = CreateFighter("Ogre", hp: 60, ac: 10, attacksPerTurn: 1);
        var sword = new Weapon("Longsword", "1d8", DamageType.Slashing);

        // Iniciativa: Fighter 18, Ogre 10 -> Fighter ataca 2 veces en Ronda 1
        var rng = new DeterministicRandomProvider(new[] { 18, 10, 15, 6, 14, 5, 12, 4, 15, 6, 15, 6 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));

        var result = simulator.SimulateDuel(fighter, sword, ogre, sword);

        var round1FighterAttacks = result.Logs
            .Where(l => l.Round == 1 && l.AttackerName == "Fighter Lv5")
            .ToList();

        Assert.Equal(2, round1FighterAttacks.Count);
    }

    [Fact]
    public void SimulateTeamCombat_MultiattackRedirectsSecondAttackWhenFirstTargetDies()
    {
        var hero = CreateFighter("Paladin", hp: 80, ac: 18, attacksPerTurn: 2);
        var goblin1 = CreateFighter("Goblin 1", hp: 5, ac: 8);
        var goblin2 = CreateFighter("Goblin 2", hp: 5, ac: 8);
        var sword = new Weapon("Longsword", "1d8", DamageType.Slashing);

        // Iniciativa: Paladin 20, Goblin1 5, Goblin2 4 -> Paladin mata a ambos en Ronda 1
        var rng = new DeterministicRandomProvider(new[] { 20, 5, 4, 15, 6, 15, 6 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));

        var result = simulator.SimulateEncounter(
            [(hero, sword)],
            [(goblin1, sword), (goblin2, sword)],
            TargetingStrategy.LowestHp);

        Assert.Equal(CombatWinner.TeamA, result.WinnerTeam);
        Assert.Equal(1, result.TotalRounds);
        Assert.Equal(2, result.Logs.Count(l => l.Round == 1 && l.AttackerName == "Paladin"));
        Assert.Contains(result.Logs, l => l.DefenderName == "Goblin 1");
        Assert.Contains(result.Logs, l => l.DefenderName == "Goblin 2");
    }
}
