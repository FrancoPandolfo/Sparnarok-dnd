using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.Services.Dice;
using Sparnarok.Api.Domain.Services.Rng;
using Sparnarok.Api.Domain.ValueObjects;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.UnitTests;

public class DamageModifiersTests
{
    private static Creature CreateTestCreature(string name, int hp = 100, int ac = 10)
    {
        return new Creature(
            name: name,
            size: CreatureSize.Medium,
            type: CreatureType.Humanoid,
            alignment: "Neutral",
            challengeRating: 1,
            speedFeet: 30,
            abilityScores: new AbilityScores(16, 10, 14, 10, 10, 10),
            hitPoints: new HitPoints(hp),
            armorClass: new ArmorClass(ac, 0, allowsDexterityModifier: false));
    }

    [Fact]
    public void ApplyDamageModifiers_RespectsImmunityResistanceAndVulnerabilityRules()
    {
        var creature = CreateTestCreature("Elemental");
        creature.AddDamageResistance(DamageType.Slashing);
        creature.AddDamageVulnerability(DamageType.Cold);
        creature.AddDamageImmunity(DamageType.Fire);

        var (resDamage, resTag) = creature.ApplyDamageModifiers(15, DamageType.Slashing);
        Assert.Equal(7, resDamage);
        Assert.Contains("Resistente", resTag);

        var (vulnDamage, vulnTag) = creature.ApplyDamageModifiers(15, DamageType.Cold);
        Assert.Equal(30, vulnDamage);
        Assert.Contains("Vulnerable", vulnTag);

        var (immDamage, immTag) = creature.ApplyDamageModifiers(50, DamageType.Fire);
        Assert.Equal(0, immDamage);
        Assert.Contains("Inmune", immTag);

        // Resistencia + Vulnerabilidad se cancelan
        creature.AddDamageVulnerability(DamageType.Slashing);
        var (cancelledDamage, cancelledTag) = creature.ApplyDamageModifiers(15, DamageType.Slashing);
        Assert.Equal(15, cancelledDamage);
        Assert.Equal(string.Empty, cancelledTag);
    }

    [Fact]
    public void SimulateDuel_ImmunityBlocksAllWeaponDamageAndLogsTag()
    {
        var attacker = CreateTestCreature("Pyromancer", hp: 50, ac: 12);
        var defender = CreateTestCreature("Fire Elemental", hp: 100, ac: 5);
        defender.AddDamageImmunity(DamageType.Fire);

        var fireBlade = new Weapon("Flame Blade", "2d6", DamageType.Fire);
        var club = new Weapon("Club", "1d6", DamageType.Bludgeoning);

        // Iniciativa: 18 vs 10 -> Pyromancer ataca primero; hit con 15, daño 2d6=[4,5]+3=12 -> 0 por inmunidad
        var rng = new DeterministicRandomProvider(new[] { 18, 10, 15, 4, 5, 15, 6 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));
        var result = simulator.SimulateDuel(attacker, fireBlade, defender, club);

        var firstHit = result.Logs.First(l => l.AttackerName == "Pyromancer" && l.IsHit);
        Assert.Equal(0, firstHit.DamageDealt);
        Assert.Contains("[Inmune a Fire]", firstHit.Description);
    }
}
