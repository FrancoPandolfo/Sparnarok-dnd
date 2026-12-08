using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.Services.Dice;
using Sparnarok.Api.Domain.Services.Rng;
using Sparnarok.Api.Domain.ValueObjects;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;
using DomainAction = Sparnarok.Api.Domain.Entities.Action;

namespace Sparnarok.UnitTests;

public class SavingThrowActionTests
{
    private static Creature CreateCreature(string name, int hp = 60, int dex = 10)
    {
        return new Creature(
            name: name,
            size: CreatureSize.Medium,
            type: CreatureType.Humanoid,
            alignment: "Neutral",
            challengeRating: 2,
            speedFeet: 30,
            abilityScores: new AbilityScores(10, dex, 14, 16, 10, 10),
            hitPoints: new HitPoints(hp),
            armorClass: new ArmorClass(12, 0, allowsDexterityModifier: false));
    }

    [Fact]
    public void ConfigureSavingThrow_ValidatesDcRange()
    {
        var action = new DomainAction(Guid.NewGuid(), "Fireball", ActionType.Action, damageFormula: "8d6", damageType: DamageType.Fire);
        action.ConfigureSavingThrow(AbilityScoreType.Dexterity, 15, halfDamageOnSave: true, isAreaOfEffect: true);

        Assert.Equal(AbilityScoreType.Dexterity, action.SaveAbility);
        Assert.Equal(15, action.SaveDc);
        Assert.True(action.HalfDamageOnSave);
        Assert.True(action.IsAreaOfEffect);

        Assert.Throws<ArgumentOutOfRangeException>(() => action.ConfigureSavingThrow(AbilityScoreType.Dexterity, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => action.ConfigureSavingThrow(AbilityScoreType.Dexterity, 31));
    }

    [Fact]
    public void SimulateEncounter_AoESavingThrowHitsAllLivingEnemiesWithHalfOnSaveAndRespectsImmunity()
    {
        var dragon = CreateCreature("Young Red Dragon", hp: 100, dex: 10);
        var fireBreath = new DomainAction(dragon.Id, "Fire Breath", ActionType.Action, damageFormula: "2d6", damageType: DamageType.Fire);
        fireBreath.ConfigureSavingThrow(AbilityScoreType.Dexterity, 15, halfDamageOnSave: true, isAreaOfEffect: true);
        dragon.AddAction(fireBreath);

        var rogue = CreateCreature("Rogue", hp: 40, dex: 14);      // +2 Dex -> 15+2=17 >= 15 (Éxito -> mitad)
        var warrior = CreateCreature("Warrior", hp: 40, dex: 10);  // +0 Dex -> 5+0=5 < 15 (Fallo -> completo)
        var elemental = CreateCreature("Fire Elemental", hp: 40, dex: 10);
        elemental.AddDamageImmunity(DamageType.Fire);              // Inmune -> 0

        var sword = new Weapon("Shortsword", "1d6", DamageType.Piercing);

        // Iniciativa: Dragon 20, Rogue 5, Warrior 4, Elemental 3
        // Ronda 1 Fire Breath: 2d6=[5,5]=10 daño base. Saves: Rogue 15 (saved->5), Warrior 5 (fail->10), Elemental 5 (immune->0)
        var rng = new DeterministicRandomProvider(new[] { 20, 5, 4, 3, 5, 5, 15, 5, 5, 1, 1, 1 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));

        var result = simulator.SimulateEncounter(
            [(dragon, null)],
            [(rogue, sword), (warrior, sword), (elemental, sword)],
            TargetingStrategy.LowestHp);

        var r1Logs = result.Logs.Where(l => l.Round == 1 && l.AttackerName == "Young Red Dragon").ToList();
        Assert.Equal(3, r1Logs.Count);

        Assert.Equal(5, r1Logs.Single(l => l.DefenderName == "Rogue").DamageDealt);
        Assert.Equal(10, r1Logs.Single(l => l.DefenderName == "Warrior").DamageDealt);
        Assert.Equal(0, r1Logs.Single(l => l.DefenderName == "Fire Elemental").DamageDealt);
    }
}
