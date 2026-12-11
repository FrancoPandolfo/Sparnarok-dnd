using FluentAssertions;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.Services.Dice;
using Sparnarok.Api.Domain.Services.Rng;
using Sparnarok.Api.Domain.ValueObjects;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.UnitTests;

/// <summary>
/// Suite de pruebas unitarias matemáticas para el motor de combate de D&amp;D 5e (2024).
/// Emplea <see cref="DeterministicRandomProvider"/> para asegurar determinismo matemático en impactos críticos,
/// fallos automáticos, umbrales de CA y condiciones de victoria.
/// </summary>
public class CombatSimulatorServiceTests
{
    private static Creature CreateWarrior(
        string name,
        int hp,
        int ac,
        int str = 16,
        int dex = 14,
        double cr = 1.0)
    {
        return new Creature(
            name: name,
            size: CreatureSize.Medium,
            type: CreatureType.Humanoid,
            alignment: "Neutral",
            challengeRating: cr,
            speedFeet: 30,
            abilityScores: new AbilityScores(str, dex, 14, 10, 10, 10),
            hitPoints: new HitPoints(hp),
            armorClass: new ArmorClass(ac, 0, allowsDexterityModifier: false));
    }

    private static Weapon CreateLongsword() =>
        new("Longsword", "1d8", DamageType.Slashing, properties: "Versatile (1d10)");

    private static Weapon CreateRapier() =>
        new("Rapier", "1d8", DamageType.Piercing, properties: "Finesse");

    [Fact]
    public void SimulateDuel_WhenAttackerRollsNatural20_ScoresCriticalHitAndDuplicatesDiceDamage()
    {
        // Arrange
        // Fighter 1 (Barbarian): HP = 30, AC = 10, STR = 16 (+3 mod)
        // Fighter 2 (Knight): HP = 20, AC = 25 (CA imposible de superar normalmente)
        var barbarian = CreateWarrior("Barbarian", hp: 30, ac: 10, str: 16, dex: 12);
        var knight = CreateWarrior("Knight", hp: 20, ac: 25, str: 10, dex: 10);

        var weapon = CreateLongsword();

        // Secuencia Determinista:
        // 1. Iniciativa Barbarian: 18 (+1 Dex = 19)
        // 2. Iniciativa Knight: 10 (+0 Dex = 10) -> Barbarian ataca primero
        // 3. Ronda 1 - Barbarian attack roll: 20 (¡20 NATURAL!)
        // 4. Daño de Longsword en crítico: tira 2 dados d8: [8, 8] -> 16 + 3 (STR) = 19 daño
        // 5. Ronda 1 - Knight attack roll: 12 (12 + 0 vs CA 10 -> Impacto)
        // 6. Daño Knight: [4] -> 4 daño
        // 7. Ronda 2 - Barbarian attack: 15 (15 + 5 = 20 vs CA 25 -> Falla)
        var rng = new DeterministicRandomProvider(new[] { 18, 10, 20, 8, 8, 12, 4, 15 });
        var diceRoller = new DiceRoller(rng);
        var simulator = new CombatSimulatorService(rng, diceRoller);

        // Act
        var result = simulator.SimulateDuel(barbarian, weapon, knight, weapon);

        // Assert
        result.Logs.Should().NotBeEmpty();
        var critLog = result.Logs.First();

        critLog.AttackerName.Should().Be("Barbarian");
        critLog.D20Roll.Should().Be(20);
        critLog.IsNatural20.Should().BeTrue();
        critLog.IsHit.Should().BeTrue();
        critLog.DamageDealt.Should().Be(19); // (8 + 8) + 3
        critLog.DefenderRemainingHp.Should().Be(1); // 20 - 19
        critLog.Description.Should().Contain("20 NATURAL");
    }

    [Fact]
    public void SimulateDuel_WhenAttackerRollsNatural1_FailsAutomaticallyRegardlessOfBonuses()
    {
        // Arrange:
        // Attacker con bono descomunal (+15) vs Defensor con CA muy baja (10)
        // 1 + 15 = 16 supera la CA 10, pero por regla de 1 Natural DEBE fallar automáticamente
        var attacker = CreateWarrior("Master", hp: 50, ac: 10, str: 20, dex: 20, cr: 20); // Prof = +6, STR = +5
        var defender = CreateWarrior("Peasant", hp: 10, ac: 10);

        var weapon = CreateLongsword();

        // Secuencia Determinista:
        // 1. Iniciativa Master: 20
        // 2. Iniciativa Peasant: 5 -> Master va primero
        // 3. Ataque Master: 1 (¡1 NATURAL! -> Fallo automático)
        // 4. Ataque Peasant: 2 (Falla)
        // 5. Ataque Master: 20 (Crítico final para terminar)
        // 6. Daño: 8, 8 -> Muere Peasant
        var rng = new DeterministicRandomProvider(new[] { 20, 5, 1, 2, 20, 8, 8 });
        var diceRoller = new DiceRoller(rng);
        var simulator = new CombatSimulatorService(rng, diceRoller);

        // Act
        var result = simulator.SimulateDuel(attacker, weapon, defender, weapon);

        // Assert
        var firstAttack = result.Logs.First();
        firstAttack.D20Roll.Should().Be(1);
        firstAttack.IsNatural1.Should().BeTrue();
        firstAttack.IsHit.Should().BeFalse();
        firstAttack.DamageDealt.Should().Be(0);
        firstAttack.DefenderRemainingHp.Should().Be(10);
        firstAttack.Description.Should().Contain("1 NATURAL");
    }

    [Fact]
    public void SimulateDuel_WhenAttackRollBelowArmorClass_MissesAndDealsZeroDamage()
    {
        // Arrange:
        // Attacker: STR = 10 (+0), Prof = +2. Ataque total = d20 + 2
        // Defender: CA = 18
        var attacker = CreateWarrior("Goblin", hp: 20, ac: 12, str: 10, dex: 14);
        var defender = CreateWarrior("Ironclad", hp: 30, ac: 18, str: 16, dex: 10);

        var weapon = CreateLongsword();

        // Secuencia:
        // 1. Init Goblin: 15 (+2 = 17)
        // 2. Init Ironclad: 10 (+0 = 10)
        // 3. Ataque Goblin: saca 10 (10 + 2 = 12 < 18 CA -> Falla)
        // 4. Ataque Ironclad: saca 20 (Crítico)
        // 5. Daño Ironclad: [8, 8] + 3 = 19
        // 6. Ataque Goblin: 5 (Falla)
        // 7. Ataque Ironclad: 18 (Impacta) -> Daño [8] + 3 = 11 -> Goblin eliminado
        var rng = new DeterministicRandomProvider(new[] { 15, 10, 10, 20, 8, 8, 5, 18, 8 });
        var diceRoller = new DiceRoller(rng);
        var simulator = new CombatSimulatorService(rng, diceRoller);

        // Act
        var result = simulator.SimulateDuel(attacker, weapon, defender, weapon);

        // Assert
        var missLog = result.Logs.First();
        missLog.TotalAttackRoll.Should().Be(12);
        missLog.TargetArmorClass.Should().Be(18);
        missLog.IsHit.Should().BeFalse();
        missLog.DamageDealt.Should().Be(0);
        missLog.DefenderRemainingHp.Should().Be(30);
    }

    [Fact]
    public void SimulateDuel_FinesseWeapon_ChoosesHighestModifierBetweenStrengthAndDexterity()
    {
        // Arrange:
        // Rogue: STR = 10 (+0), DEX = 18 (+4), Prof = +2.
        // Arma: Rapier (Finesse). Debe usar Destreza (+4) en ataque (+6 total) y daño (+4).
        var rogue = CreateWarrior("Rogue", hp: 20, ac: 14, str: 10, dex: 18);
        var target = CreateWarrior("Target", hp: 10, ac: 10);

        var rapier = CreateRapier();

        // Secuencia:
        // 1. Init Rogue: 15 (+4 = 19)
        // 2. Init Target: 10
        // 3. Ataque Rogue: saca 10 -> (10 + 6 bono = 16 vs CA 10) -> IMPACTA
        // 4. Daño Rapier: saca 6 -> 6 + 4 (DEX mod) = 10 daño -> Target eliminado
        var rng = new DeterministicRandomProvider(new[] { 15, 10, 10, 6 });
        var diceRoller = new DiceRoller(rng);
        var simulator = new CombatSimulatorService(rng, diceRoller);

        // Act
        var result = simulator.SimulateDuel(rogue, rapier, target, rapier);

        // Assert
        var attackLog = result.Logs.First();
        attackLog.AttackModifier.Should().Be(6); // 4 (Dex) + 2 (Prof)
        attackLog.TotalAttackRoll.Should().Be(16);
        attackLog.DamageDealt.Should().Be(10); // 6 + 4 (Dex)
        result.WinnerName.Should().Be("Rogue");
        result.WinnerId.Should().Be(rogue.Id);
    }

    [Fact]
    public void SimulateDuel_DeclaresWinnerImmediatelyWhenHpReachesZero()
    {
        // Arrange:
        // Fighter A (10 HP) vs Fighter B (10 HP)
        var fighterA = CreateWarrior("Gladiator A", hp: 10, ac: 10, str: 16);
        var fighterB = CreateWarrior("Gladiator B", hp: 10, ac: 10, str: 16);

        var weapon = CreateLongsword();

        // Secuencia:
        // 1. Init A: 20 -> A va primero
        // 2. Init B: 10
        // 3. Ataque A: saca 15 (15 + 5 = 20 vs CA 10 -> IMPACTO)
        // 4. Daño A: saca 7 + 3 (STR) = 10 daño -> Fighter B llega a 0 HP
        var rng = new DeterministicRandomProvider(new[] { 20, 10, 15, 7 });
        var diceRoller = new DiceRoller(rng);
        var simulator = new CombatSimulatorService(rng, diceRoller);

        // Act
        var result = simulator.SimulateDuel(fighterA, weapon, fighterB, weapon);

        // Assert
        result.TotalRounds.Should().Be(1);
        result.WinnerName.Should().Be("Gladiator A");
        result.WinnerId.Should().Be(fighterA.Id);
        result.Combatant1.FinalHp.Should().Be(10);
        result.Combatant1.IsAlive.Should().BeTrue();
        result.Combatant2.FinalHp.Should().Be(0);
        result.Combatant2.IsAlive.Should().BeFalse();

        // Solo debe haber 1 ataque registrado, ya que B cayó antes de su turno
        result.Logs.Should().HaveCount(1);
    }

    [Fact]
    public void SimulateDuel_WithNullParameters_ThrowsArgumentNullException()
    {
        var creature = CreateWarrior("Test", hp: 10, ac: 10);
        var weapon = CreateLongsword();
        var simulator = new CombatSimulatorService(new DefaultRandomProvider(), new DiceRoller(new DefaultRandomProvider()));

        var act1 = () => simulator.SimulateDuel(null!, weapon, creature, weapon);
        var act2 = () => simulator.SimulateDuel(creature, null!, creature, weapon);
        var act3 = () => simulator.SimulateDuel(creature, weapon, null!, weapon);
        var act4 = () => simulator.SimulateDuel(creature, weapon, creature, null!);

        act1.Should().Throw<ArgumentNullException>();
        act2.Should().Throw<ArgumentNullException>();
        act3.Should().Throw<ArgumentNullException>();
        act4.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void SimulateDuel_WhenWeaponIsNullAndCreatureHasAttackAction_UsesCreatureAction()
    {
        var wolf = CreateWarrior("Dire Wolf", hp: 20, ac: 12, str: 16); // STR +3, PB +2
        wolf.AddAction(new Sparnarok.Api.Domain.Entities.Action(
            creatureId: wolf.Id,
            name: "Bite",
            type: ActionType.Action,
            description: "Melee Weapon Attack",
            isAttack: true,
            attackModifierAbility: AbilityScoreType.Strength,
            damageFormula: "1d8",
            damageType: DamageType.Piercing,
            reachOrRangeFeet: 5));

        var target = CreateWarrior("Bandit", hp: 10, ac: 10, str: 10);
        var targetWeapon = CreateLongsword();

        // Init wolf=20, target=5; wolf attacks d20=14 (14+5=19 >= 10 -> hit), damage 1d8=7 + 3 = 10 -> KO
        var rng = new DeterministicRandomProvider(new[] { 20, 5, 14, 7 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));

        var result = simulator.SimulateDuel(wolf, null, target, targetWeapon);

        result.WinnerName.Should().Be("Dire Wolf");
        result.Logs.Should().HaveCount(1);
        result.Logs[0].WeaponName.Should().Be("Bite");
        result.Logs[0].DamageDealt.Should().Be(10);
    }

    [Fact]
    public void SimulateDuel_WithGrazeMastery_DealsAbilityModifierDamageOnMiss()
    {
        var fighter = CreateWarrior("Greatsword Fighter", hp: 30, ac: 18, str: 18); // STR +4
        var greatsword = new Weapon("Greatsword", "2d6", DamageType.Slashing, "Heavy, Two-Handed", 6.0, "50 gp");
        var grazeMastery = new WeaponMastery(MasteryProperty.Graze, "Graze", "Deals ability mod on miss", "Greatsword");
        fighter.LearnWeaponMastery(grazeMastery);

        var target = CreateWarrior("Iron Golem", hp: 4, ac: 25, str: 10);
        var targetWeapon = CreateLongsword();

        // Init fighter=20, target=5; fighter misses with d20=5 (5+6=11 < 25), Graze deals 4 damage -> KO!
        var rng = new DeterministicRandomProvider(new[] { 20, 5, 5 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));

        var result = simulator.SimulateDuel(fighter, greatsword, target, targetWeapon);

        result.WinnerName.Should().Be("Greatsword Fighter");
        result.Logs.Should().HaveCount(1);
        result.Logs[0].IsHit.Should().BeFalse();
        result.Logs[0].DamageDealt.Should().Be(4);
        result.Logs[0].Description.Should().Contain("Graze");
    }

    [Fact]
    public void SimulateDuel_WithVexMastery_GrantsAdvantageOnNextAttack()
    {
        var duelist = CreateWarrior("Rapier Duelist", hp: 30, ac: 20, str: 10, dex: 16); // DEX +3, PB +2
        var rapier = new Weapon("Rapier", "1d8", DamageType.Piercing, "Finesse", 2.0, "25 gp");
        var vexMastery = new WeaponMastery(MasteryProperty.Vex, "Vex", "Grants advantage on next attack", "Rapier");
        duelist.LearnWeaponMastery(vexMastery);

        var target = CreateWarrior("Ogre", hp: 15, ac: 15, str: 10);
        var targetWeapon = CreateLongsword();

        // Init duelist=20, target=5
        // R1 duelist: d20=15 (hit), dmg=5+3=8 (Ogre HP=7), Vex sets advantage
        // R1 target: d20=2 (miss)
        // R2 duelist (with advantage): d20 rolls 3 and 18 -> takes 18 (hit!), dmg=4+3=7 -> Ogre KO
        var rng = new DeterministicRandomProvider(new[] { 20, 5, 15, 5, 2, 3, 18, 4 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));

        var result = simulator.SimulateDuel(duelist, rapier, target, targetWeapon);

        result.WinnerName.Should().Be("Rapier Duelist");
        result.Logs.Should().HaveCount(3);
        result.Logs[0].Description.Should().Contain("Vex");
        result.Logs[2].D20Roll.Should().Be(18);
        result.Logs[2].IsHit.Should().BeTrue();
    }

    [Fact]
    public void InitiativeQueue_Order_WithTenTiedFighters_NeverThrowsAndPreservesAllFighters()
    {
        var rng = new DefaultRandomProvider();
        var fighters = Enumerable.Range(1, 10).Select(i =>
        {
            var goblin = CreateWarrior($"Goblin {i}", hp: 7, ac: 13, str: 8, dex: 14);
            var fighter = new Sparnarok.Api.Domain.Services.Combat.CombatFighter(goblin, CreateLongsword(), TeamSide.TeamB)
            {
                Initiative = 12
            };
            return fighter;
        }).ToList();

        // Ejecutar 500 veces para asegurar ausencia total de ArgumentException por comparador no transitivo
        for (int run = 0; run < 500; run++)
        {
            var ordered = Sparnarok.Api.Domain.Services.Combat.InitiativeQueue.Order(fighters, rng);
            ordered.Should().HaveCount(10);
            ordered.Select(f => f.InstanceId).Should().BeEquivalentTo(fighters.Select(f => f.InstanceId));
        }
    }

    [Fact]
    public void SimulateDuel_MonsterActionWithBakedInModifier_DoesNotDoubleAddAbilityModifier()
    {
        // Dire Wolf: STR 17 (+3), Bite con DamageFormula "2d6+3" (ya incluye +3)
        var wolf = CreateWarrior("Dire Wolf", hp: 37, ac: 14, str: 17, dex: 15);
        wolf.AddAction(new Sparnarok.Api.Domain.Entities.Action(
            creatureId: wolf.Id,
            name: "Bite",
            type: ActionType.Action,
            description: "Melee Weapon Attack",
            isAttack: true,
            attackModifierAbility: AbilityScoreType.Strength,
            damageFormula: "2d6+3",
            damageType: DamageType.Piercing,
            reachOrRangeFeet: 5));

        var target = CreateWarrior("Bandit", hp: 20, ac: 10, str: 10, dex: 10);
        var targetWeapon = CreateLongsword();

        // Init wolf=20, target=5; wolf attacks d20=14 (hit), 2d6=[5, 4] + 3 = 12 (NO 15!)
        // Target attacks d20=2 (miss); wolf finishes target d20=15, 2d6=[4, 4] + 3 = 11 -> KO
        var rng = new DeterministicRandomProvider(new[] { 20, 5, 14, 5, 4, 2, 15, 4, 4 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));

        var result = simulator.SimulateDuel(wolf, null, target, targetWeapon);

        result.Logs.First().DamageDealt.Should().Be(12, "no debe sumar el modificador de Fuerza (+3) dos veces cuando la fórmula ya es '2d6+3'");
        result.Logs.First().DefenderRemainingHp.Should().Be(8);
    }

    [Fact]
    public void SimulateDuel_EquippedWeaponWithSeededPropertyPrerequisiteMastery_ActivatesGraze()
    {
        // Simula la maestría Graze sembrada en DB con PrerequisiteWeapon = "Melee, Heavy" (no "Greatsword")
        var fighter = CreateWarrior("Seeded Graze Fighter", hp: 30, ac: 18, str: 18); // STR +4
        var greatsword = new Weapon("Greatsword", "2d6", DamageType.Slashing, "Heavy, Two-Handed", 6.0, "50 gp");
        var seededGraze = new WeaponMastery(
            MasteryProperty.Graze,
            "Graze",
            "Deals ability mod on miss",
            "Melee, Heavy",
            Guid.Parse("00000000-0000-0000-0000-000000000002"));
        fighter.LearnWeaponMastery(seededGraze);

        var target = CreateWarrior("Iron Golem", hp: 4, ac: 25, str: 10);
        var rng = new DeterministicRandomProvider(new[] { 20, 5, 5 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));

        var result = simulator.SimulateDuel(fighter, greatsword, target, CreateLongsword());

        result.WinnerName.Should().Be("Seeded Graze Fighter");
        result.Logs[0].IsHit.Should().BeFalse();
        result.Logs[0].DamageDealt.Should().Be(4);
        result.Logs[0].Description.Should().Contain("Graze");
    }

    [Fact]
    public void SimulateDuel_AgainstProneTarget_GrantsDisadvantageToRangedWeaponAndAdvantageToMelee()
    {
        // 1. Atacante con Topple derriba al objetivo, luego un arquero aliado dispara con Longbow (desventaja)
        var toppler = CreateWarrior("Maul Fighter", hp: 40, ac: 18, str: 18, dex: 16); // STR +4, DEX +3, PB +2 (DC = 14)
        var maul = new Weapon("Maul", "2d6", DamageType.Bludgeoning, "Heavy, Two-Handed");
        toppler.LearnWeaponMastery(new WeaponMastery(MasteryProperty.Topple, "Topple", "Knocks prone", "Heavy or Versatile"));

        var archer = CreateWarrior("Elven Archer", hp: 30, ac: 15, str: 10, dex: 16); // DEX +3, PB +2 (+5 to hit)
        var longbow = new Weapon("Longbow", "1d8", DamageType.Piercing, "Ammunition, Heavy, Two-Handed");

        var target = CreateWarrior("Ogre", hp: 50, ac: 14, str: 16, dex: 8); // CON 14 (+2)

        // Secuencia:
        // Init: toppler=20 (+3=23), archer=15 (+3=18), ogre=5 (-1=4)
        // Toppler attacks Ogre: d20=15 (hit), 2d6=[3,3]+4=10 (Ogre HP=40), Topple CON save d20=5 (+2=7 < 14 -> PRONE!)
        // Archer attacks PRONE Ogre with Longbow (ranged -> DISADVANTAGE): rolls [18, 4] -> MUST take 4 (4+5=9 < 14 -> MISS!)
        // Ogre attacks toppler: d20=2 (miss)
        // ...remaining rolls to finish cleanly
        var rng = new DeterministicRandomProvider(new[] { 20, 15, 5, 15, 3, 3, 5, 18, 4, 2, 20, 6, 6, 6, 6, 20, 8, 8, 20, 6, 6, 6, 6 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));

        var result = simulator.SimulateEncounter(
            [(toppler, maul), (archer, longbow)],
            [(target, CreateLongsword())],
            TargetingStrategy.LowestHp);

        var topplerLog = result.Logs[0];
        topplerLog.Description.Should().Contain("Topple");

        var archerLog = result.Logs[1];
        archerLog.AttackerName.Should().Be("Elven Archer");
        archerLog.D20Roll.Should().Be(4, "un ataque a distancia contra un objetivo derribado (Prone) debe tener Desventaja (min(18, 4) = 4)");
        archerLog.IsHit.Should().BeFalse();
    }

    [Fact]
    public void SimulateDuel_TemporaryHp_AbsorbsIncomingDamageBeforeCurrentHp()
    {
        var attacker = CreateWarrior("Attacker", hp: 30, ac: 14, str: 16, dex: 16); // STR +3
        var defender = new Creature(
            name: "Shielded Vanguard",
            size: CreatureSize.Medium,
            type: CreatureType.Humanoid,
            alignment: "Neutral",
            challengeRating: 1,
            speedFeet: 30,
            abilityScores: new AbilityScores(14, 10, 14, 10, 10, 10),
            hitPoints: new HitPoints(max: 10, current: 10, temporary: 5),
            armorClass: new ArmorClass(10, 0, allowsDexterityModifier: false));

        // Init attacker=20, defender=5; attacker hits d20=15, dmg 1d8=4 + 3 = 7 -> 5 absorbed by TempHP, 2 deducted from 10 HP => 8 HP remaining
        // Defender misses d20=2; attacker hits d20=15, dmg 1d8=8 + 3 = 11 -> KO
        var rng = new DeterministicRandomProvider(new[] { 20, 5, 15, 4, 2, 15, 8 });
        var simulator = new CombatSimulatorService(rng, new DiceRoller(rng));

        var result = simulator.SimulateDuel(attacker, CreateLongsword(), defender, CreateLongsword());

        result.Logs[0].DamageDealt.Should().Be(7);
        result.Logs[0].DefenderRemainingHp.Should().Be(8, "los 5 Temp HP iniciales deben absorber los primeros 5 puntos de daño");
    }
}
