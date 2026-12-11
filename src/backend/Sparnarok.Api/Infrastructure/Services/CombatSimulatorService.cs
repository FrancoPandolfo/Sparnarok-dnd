using Microsoft.EntityFrameworkCore;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.Services.Combat;
using Sparnarok.Api.Domain.Services.Dice;
using Sparnarok.Api.Domain.Services.Rng;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.Api.Infrastructure.Services;

/// <summary>
/// Implementación del servicio de simulación de combate de D&amp;D 5e (2024).
/// Orquesta la resolución estocástica y determinista de iniciativa global,
/// ataques d20 contra CA, daño directo por DPR de arquetipo, impactos críticos,
/// targeting AI heurístico y bucle de turnos en encuentros individuales (1v1) y grupales (N vs M).
/// </summary>
public class CombatSimulatorService : ICombatSimulatorService
{
    private readonly IRandomProvider _random;
    private readonly IDiceRoller _diceRoller;
    private readonly SparnarokDbContext? _context;
    private const int MaxRounds = 100;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="CombatSimulatorService"/>.
    /// </summary>
    /// <param name="random">Proveedor de números aleatorios (producción o determinista para tests).</param>
    /// <param name="diceRoller">Servicio evaluador de fórmulas de dados.</param>
    /// <param name="context">Contexto de base de datos relacional (opcional para ejecución pura en memoria).</param>
    public CombatSimulatorService(
        IRandomProvider random,
        IDiceRoller diceRoller,
        SparnarokDbContext? context = null)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _diceRoller = diceRoller ?? throw new ArgumentNullException(nameof(diceRoller));
        _context = context;
    }

    /// <inheritdoc />
    public CombatSimulationResult SimulateEncounter(
        IReadOnlyList<(Creature Creature, Weapon? Weapon)> teamA,
        IReadOnlyList<(Creature Creature, Weapon? Weapon)> teamB,
        TargetingStrategy targetingStrategy = TargetingStrategy.LowestHp)
    {
        ValidateTeam(teamA, nameof(teamA));
        ValidateTeam(teamB, nameof(teamB));

        var simulationId = Guid.NewGuid();
        var logs = new List<CombatEventLog>();

        // 1. Instanciación de CombatFighters para cada combatiente
        var teamAFighters = teamA.Select(t => new CombatFighter(t.Creature, t.Weapon, TeamSide.TeamA)).ToList();
        var teamBFighters = teamB.Select(t => new CombatFighter(t.Creature, t.Weapon, TeamSide.TeamB)).ToList();

        var allFighters = new List<CombatFighter>(teamAFighters.Count + teamBFighters.Count);
        allFighters.AddRange(teamAFighters);
        allFighters.AddRange(teamBFighters);

        // 2. Tirada de Iniciativa Global y ordenación de la cola de turnos
        var turnOrder = InitiativeQueue.RollAndOrder(allFighters, _random);

        var strategy = TargetingStrategyFactory.GetStrategy(targetingStrategy);
        int currentRound = 0;

        // 3. Bucle de Combate Ronda a Ronda
        while (teamAFighters.Any(f => f.IsAlive) && teamBFighters.Any(f => f.IsAlive) && currentRound < MaxRounds)
        {
            currentRound++;

            foreach (var attacker in turnOrder)
            {
                if (!attacker.IsAlive) continue;
                attacker.IsProne = false;

                var savingThrowAction = ResolveSavingThrowAction(attacker);
                if (savingThrowAction != null)
                {
                    var livingEnemies = (attacker.Team == TeamSide.TeamA ? teamBFighters : teamAFighters)
                        .Where(e => e.IsAlive)
                        .ToList();

                    if (livingEnemies.Count == 0) break;

                    var targets = savingThrowAction.IsAreaOfEffect
                        ? livingEnemies
                        : strategy.SelectTarget(attacker, livingEnemies, _random) is { } singleTarget
                            ? [singleTarget]
                            : [];

                    if (targets.Count > 0)
                    {
                        ExecuteSavingThrowAction(currentRound, attacker, savingThrowAction, targets, logs);
                    }
                }
                else
                {
                    var attacksCount = GetAttacksPerTurn(attacker);
                    for (int attackIndex = 0; attackIndex < attacksCount; attackIndex++)
                    {
                        // Verificar si el equipo enemigo ya fue completamente aniquilado antes de cada ataque
                        var livingEnemies = (attacker.Team == TeamSide.TeamA ? teamBFighters : teamAFighters)
                            .Where(e => e.IsAlive)
                            .ToList();

                        if (livingEnemies.Count == 0) break;

                        // Selección de objetivo mediante IA de Targeting
                        var target = strategy.SelectTarget(attacker, livingEnemies, _random);
                        if (target == null) break;

                        // Ejecución del ataque
                        ExecuteAttack(currentRound, attacker, target, logs);
                    }
                }

                // Fin inmediato si el equipo opuesto cayó por completo
                if (attacker.Team == TeamSide.TeamA && !teamBFighters.Any(f => f.IsAlive)) break;
                if (attacker.Team == TeamSide.TeamB && !teamAFighters.Any(f => f.IsAlive)) break;
            }
        }

        // 4. Determinación del Vencedor y Resumen
        bool teamAWon = teamAFighters.Any(f => f.IsAlive) && !teamBFighters.Any(f => f.IsAlive);
        bool teamBWon = teamBFighters.Any(f => f.IsAlive) && !teamAFighters.Any(f => f.IsAlive);

        CombatWinner winnerTeam;
        string winnerName;
        Guid? winnerId;

        if (teamAWon)
        {
            winnerTeam = CombatWinner.TeamA;
            winnerName = teamAFighters.Count == 1 ? teamAFighters[0].Creature.Name : "Equipo A (La Party)";
            winnerId = teamAFighters.Count == 1 ? teamAFighters[0].Creature.Id : null;
        }
        else if (teamBWon)
        {
            winnerTeam = CombatWinner.TeamB;
            winnerName = teamBFighters.Count == 1 ? teamBFighters[0].Creature.Name : "Equipo B (Los Monstruos)";
            winnerId = teamBFighters.Count == 1 ? teamBFighters[0].Creature.Id : null;
        }
        else
        {
            winnerTeam = CombatWinner.Draw;
            winnerName = "Empate";
            winnerId = null;
        }

        var summariesA = teamAFighters.Select(f => CreateSummary(f)).ToList();
        var summariesB = teamBFighters.Select(f => CreateSummary(f)).ToList();

        var primaryA = summariesA[0];
        var primaryB = summariesB[0];
        var teamASurvivors = teamAFighters.Count(f => f.IsAlive);

        return new CombatSimulationResult(
            simulationId,
            primaryA,
            primaryB,
            winnerName,
            winnerId,
            currentRound,
            logs.AsReadOnly(),
            DateTime.UtcNow,
            winnerTeam,
            teamASurvivors,
            summariesA.AsReadOnly(),
            summariesB.AsReadOnly());
    }

    /// <inheritdoc />
    public FastEncounterResult SimulateFastEncounter(
        IReadOnlyList<(Creature Creature, Weapon? Weapon)> teamA,
        IReadOnlyList<(Creature Creature, Weapon? Weapon)> teamB,
        TargetingStrategy targetingStrategy = TargetingStrategy.LowestHp)
    {
        ValidateTeam(teamA, nameof(teamA));
        ValidateTeam(teamB, nameof(teamB));

        var teamAFighters = teamA.Select(t => new CombatFighter(t.Creature, t.Weapon, TeamSide.TeamA)).ToList();
        var teamBFighters = teamB.Select(t => new CombatFighter(t.Creature, t.Weapon, TeamSide.TeamB)).ToList();

        var allFighters = new List<CombatFighter>(teamAFighters.Count + teamBFighters.Count);
        allFighters.AddRange(teamAFighters);
        allFighters.AddRange(teamBFighters);

        var turnOrder = InitiativeQueue.RollAndOrder(allFighters, _random);
        var strategy = TargetingStrategyFactory.GetStrategy(targetingStrategy);

        int currentRound = 0;
        int totalDamageA = 0;
        int totalDamageB = 0;

        while (teamAFighters.Any(f => f.IsAlive) && teamBFighters.Any(f => f.IsAlive) && currentRound < MaxRounds)
        {
            currentRound++;

            foreach (var attacker in turnOrder)
            {
                if (!attacker.IsAlive) continue;
                attacker.IsProne = false;

                var opponents = attacker.Team == TeamSide.TeamA ? teamBFighters : teamAFighters;
                var savingThrowAction = ResolveSavingThrowAction(attacker);
                if (savingThrowAction != null)
                {
                    var livingEnemies = opponents.Where(o => o.IsAlive).ToList();
                    if (livingEnemies.Count == 0) break;

                    var targets = savingThrowAction.IsAreaOfEffect
                        ? livingEnemies
                        : strategy.SelectTarget(attacker, livingEnemies, _random) is { } singleTarget
                            ? [singleTarget]
                            : [];

                    if (targets.Count > 0)
                    {
                        var dmg = ExecuteFastSavingThrowAction(savingThrowAction, targets);
                        if (attacker.Team == TeamSide.TeamA) totalDamageA += dmg;
                        else totalDamageB += dmg;
                    }
                }
                else
                {
                    var attacksCount = GetAttacksPerTurn(attacker);
                    for (int attackIndex = 0; attackIndex < attacksCount; attackIndex++)
                    {
                        if (!opponents.Any(o => o.IsAlive)) break;

                        var target = strategy.SelectTarget(attacker, opponents, _random);
                        if (target == null) break;

                        var dmg = ExecuteFastAttack(attacker, target);
                        if (attacker.Team == TeamSide.TeamA) totalDamageA += dmg;
                        else totalDamageB += dmg;
                    }
                }

                if (attacker.Team == TeamSide.TeamA && !teamBFighters.Any(f => f.IsAlive)) break;
                if (attacker.Team == TeamSide.TeamB && !teamAFighters.Any(f => f.IsAlive)) break;
            }
        }

        CombatWinner winner;
        if (teamAFighters.Any(f => f.IsAlive) && !teamBFighters.Any(f => f.IsAlive))
        {
            winner = CombatWinner.TeamA;
        }
        else if (teamBFighters.Any(f => f.IsAlive) && !teamAFighters.Any(f => f.IsAlive))
        {
            winner = CombatWinner.TeamB;
        }
        else
        {
            winner = CombatWinner.Draw;
        }

        int teamASurvivors = teamAFighters.Count(f => f.IsAlive);
        return new FastEncounterResult(winner, currentRound, teamASurvivors, totalDamageA, totalDamageB);
    }

    /// <inheritdoc />
    public CombatSimulationResult SimulateDuel(
        Creature combatant1,
        Weapon? weapon1,
        Creature combatant2,
        Weapon? weapon2)
    {
        return SimulateEncounter(
            new[] { (combatant1, weapon1) },
            new[] { (combatant2, weapon2) },
            TargetingStrategy.LowestHp);
    }

    /// <inheritdoc />
    public FastDuelResult SimulateFastDuel(
        Creature combatant1,
        Weapon? weapon1,
        Creature combatant2,
        Weapon? weapon2)
    {
        var result = SimulateFastEncounter(
            new[] { (combatant1, weapon1) },
            new[] { (combatant2, weapon2) },
            TargetingStrategy.LowestHp);

        Guid? winnerId = result.Winner switch
        {
            CombatWinner.TeamA => combatant1.Id,
            CombatWinner.TeamB => combatant2.Id,
            _ => null
        };

        return new FastDuelResult(winnerId, result.Rounds, result.TeamADamageDealt, result.TeamBDamageDealt);
    }

    /// <inheritdoc />
    public async Task<CombatSimulationResult> SimulateDuelAsync(
        Guid creature1Id,
        Guid? weapon1Id,
        Guid creature2Id,
        Guid? weapon2Id,
        CancellationToken cancellationToken = default)
    {
        if (_context == null)
            throw new InvalidOperationException("El contexto de base de datos no fue proporcionado para operaciones asíncronas de persistencia.");

        var creature1 = await _context.Creatures
            .Include(c => c.EquippedArmor)
            .Include(c => c.EquippedShield)
            .Include(c => c.Actions).ThenInclude(a => a.AssociatedMastery)
            .Include(c => c.KnownMasteries)
            .FirstOrDefaultAsync(c => c.Id == creature1Id, cancellationToken)
            ?? throw new KeyNotFoundException($"No se encontró la criatura con ID: {creature1Id}");

        Weapon? weapon1 = null;
        if (weapon1Id.HasValue && weapon1Id.Value != Guid.Empty)
        {
            weapon1 = await _context.Weapons
                .FirstOrDefaultAsync(w => w.Id == weapon1Id.Value, cancellationToken)
                ?? throw new KeyNotFoundException($"No se encontró el arma con ID: {weapon1Id}");
        }
        else if (!CanAttackWithoutWeapon(creature1))
        {
            throw new KeyNotFoundException($"Se requiere un arma para la criatura {creature1.Name} al no tener configurado ExpectedDpr.");
        }

        var creature2 = await _context.Creatures
            .Include(c => c.EquippedArmor)
            .Include(c => c.EquippedShield)
            .Include(c => c.Actions).ThenInclude(a => a.AssociatedMastery)
            .Include(c => c.KnownMasteries)
            .FirstOrDefaultAsync(c => c.Id == creature2Id, cancellationToken)
            ?? throw new KeyNotFoundException($"No se encontró la criatura con ID: {creature2Id}");

        Weapon? weapon2 = null;
        if (weapon2Id.HasValue && weapon2Id.Value != Guid.Empty)
        {
            weapon2 = await _context.Weapons
                .FirstOrDefaultAsync(w => w.Id == weapon2Id.Value, cancellationToken)
                ?? throw new KeyNotFoundException($"No se encontró el arma con ID: {weapon2Id}");
        }
        else if (!CanAttackWithoutWeapon(creature2))
        {
            throw new KeyNotFoundException($"Se requiere un arma para la criatura {creature2.Name} al no tener configurado ExpectedDpr.");
        }

        return SimulateDuel(creature1, weapon1, creature2, weapon2);
    }

    private int ExecuteFastAttack(CombatFighter attacker, CombatFighter defender)
    {
        // 1. Flujo alternativo de ExpectedDpr para Personajes de Jugador (PCs)
        if (attacker.Creature.IsPlayerCharacter && attacker.Creature.ExpectedDpr.HasValue && attacker.Creature.ExpectedDpr.Value > 0)
        {
            var baseDpr = attacker.Creature.ExpectedDpr.Value;
            var variancePercent = _random.Next(-15, 16);
            var factor = 1.0 + (variancePercent / 100.0);
            var damage = Math.Max(1, (int)Math.Round(baseDpr * factor, MidpointRounding.AwayFromZero));
            defender.ApplyDamage(damage);
            return damage;
        }

        var attackProfile = ResolveAttackProfile(attacker);
        if (attackProfile == null)
            return 0;

        var (weaponName, damageFormula, abilityMod, damageAdditionalMod, mastery, damageType, isRanged) = attackProfile.Value;
        _ = weaponName;
        var attackBonus = abilityMod + attacker.Creature.ProficiencyBonus;

        var d20 = RollAttackD20(attacker, defender, isRanged);
        bool isNatural20 = d20 == 20;
        bool isNatural1 = d20 == 1;

        bool isHit = isNatural20 || (!isNatural1 && (d20 + attackBonus) >= defender.EffectiveAc);

        if (isHit)
        {
            var damageResult = _diceRoller.Roll(
                damageFormula,
                additionalModifier: damageAdditionalMod,
                isCritical: isNatural20);

            var (damage, _) = defender.Creature.ApplyDamageModifiers(damageResult.Total, damageType);
            defender.ApplyDamage(damage);
            ApplyOnHitMastery(mastery, attacker, defender, abilityMod);
            return damage;
        }

        if (mastery == MasteryProperty.Graze && abilityMod > 0)
        {
            var (grazeDamage, _) = defender.Creature.ApplyDamageModifiers(abilityMod, damageType);
            defender.ApplyDamage(grazeDamage);
            return grazeDamage;
        }

        return 0;
    }

    private void ExecuteAttack(
        int round,
        CombatFighter attacker,
        CombatFighter defender,
        List<CombatEventLog> logs)
    {
        if (attacker.Creature.IsPlayerCharacter && attacker.Creature.ExpectedDpr.HasValue && attacker.Creature.ExpectedDpr.Value > 0)
        {
            var baseDpr = attacker.Creature.ExpectedDpr.Value;
            var variancePercent = _random.Next(-15, 16);
            var factor = 1.0 + (variancePercent / 100.0);
            var dprDamage = Math.Max(1, (int)Math.Round(baseDpr * factor, MidpointRounding.AwayFromZero));

            defender.ApplyDamage(dprDamage);

            var dprWeaponName = attacker.Weapon?.Name ?? $"DPR Baseline ({attacker.Creature.Archetype ?? "Hero"})";
            var sign = variancePercent >= 0 ? "+" : "";
            var dprDescription = $"{attacker.Creature.Name} ejecuta su turno con DPR de arquetipo ({baseDpr:F1} DPR, varianza {sign}{variancePercent}%): inflige {dprDamage} de daño directo a {defender.Creature.Name}. (HP restantes: {defender.CurrentHp})";

            logs.Add(new CombatEventLog(
                Round: round,
                AttackerName: attacker.Creature.Name,
                DefenderName: defender.Creature.Name,
                WeaponName: dprWeaponName,
                D20Roll: 0,
                AttackModifier: 0,
                TotalAttackRoll: 0,
                TargetArmorClass: defender.EffectiveAc,
                IsNatural20: false,
                IsNatural1: false,
                IsHit: true,
                DamageDealt: dprDamage,
                DefenderRemainingHp: defender.CurrentHp,
                Description: dprDescription));

            return;
        }

        var attackProfile = ResolveAttackProfile(attacker);
        if (attackProfile == null)
            throw new InvalidOperationException($"El combatiente {attacker.Creature.Name} no tiene un arma equipada, acción de ataque ni ExpectedDpr configurado.");

        var (weaponName, damageFormula, abilityMod, damageAdditionalMod, mastery, damageType, isRanged) = attackProfile.Value;
        var attackBonus = abilityMod + attacker.Creature.ProficiencyBonus;

        var d20 = RollAttackD20(attacker, defender, isRanged);
        bool isNatural20 = d20 == 20;
        bool isNatural1 = d20 == 1;

        int totalAttack = d20 + attackBonus;
        int targetAc = defender.EffectiveAc;

        bool isHit;
        if (isNatural20)
        {
            isHit = true;
        }
        else if (isNatural1)
        {
            isHit = false;
        }
        else
        {
            isHit = totalAttack >= targetAc;
        }

        int damageDealt = 0;
        string description;

        if (isHit)
        {
            var damageResult = _diceRoller.Roll(
                damageFormula,
                additionalModifier: damageAdditionalMod,
                isCritical: isNatural20);

            var (modifiedDamage, modifierTag) = defender.Creature.ApplyDamageModifiers(damageResult.Total, damageType);
            damageDealt = modifiedDamage;
            defender.ApplyDamage(damageDealt);

            var masteryNote = ApplyOnHitMastery(mastery, attacker, defender, abilityMod);

            if (isNatural20)
            {
                description = $"{attacker.Creature.Name} obtiene un ¡20 NATURAL! Impacto crítico con {weaponName} infligiendo {damageDealt} de daño{modifierTag} a {defender.Creature.Name}.{masteryNote} (HP restantes: {defender.CurrentHp})";
            }
            else
            {
                description = $"{attacker.Creature.Name} ataca con {weaponName} ({d20} + {attackBonus} = {totalAttack} vs CA {targetAc}): IMPACTO. Inflige {damageDealt} de daño{modifierTag}.{masteryNote} (HP restantes: {defender.CurrentHp})";
            }
        }
        else if (mastery == MasteryProperty.Graze && abilityMod > 0)
        {
            var (modifiedGraze, modifierTag) = defender.Creature.ApplyDamageModifiers(abilityMod, damageType);
            damageDealt = modifiedGraze;
            defender.ApplyDamage(damageDealt);
            description = $"{attacker.Creature.Name} falla con {weaponName} ({d20} + {attackBonus} = {totalAttack} vs CA {targetAc}), pero Maestría Graze inflige {damageDealt} de daño{modifierTag} a {defender.Creature.Name}. (HP restantes: {defender.CurrentHp})";
        }
        else
        {
            if (isNatural1)
            {
                description = $"{attacker.Creature.Name} obtiene un 1 NATURAL con {weaponName}: FALLO AUTOMÁTICO.";
            }
            else
            {
                description = $"{attacker.Creature.Name} ataca con {weaponName} ({d20} + {attackBonus} = {totalAttack} vs CA {targetAc}): FALLA.";
            }
        }

        logs.Add(new CombatEventLog(
            Round: round,
            AttackerName: attacker.Creature.Name,
            DefenderName: defender.Creature.Name,
            WeaponName: weaponName,
            D20Roll: d20,
            AttackModifier: attackBonus,
            TotalAttackRoll: totalAttack,
            TargetArmorClass: targetAc,
            IsNatural20: isNatural20,
            IsNatural1: isNatural1,
            IsHit: isHit,
            DamageDealt: damageDealt,
            DefenderRemainingHp: defender.CurrentHp,
            Description: description));
    }

    private static CombatantSummary CreateSummary(CombatFighter fighter)
    {
        var fallbackActionName = fighter.Creature.Actions
            .FirstOrDefault(a => a.IsAttack && !string.IsNullOrWhiteSpace(a.DamageFormula))?.Name;
        var weaponName = fighter.Weapon?.Name
            ?? (fighter.Creature.ExpectedDpr.HasValue ? $"DPR Baseline ({fighter.Creature.Archetype ?? "Hero"})" : fallbackActionName ?? "Unarmed");
        return new CombatantSummary(
            fighter.Creature.Id,
            fighter.Creature.Name,
            weaponName,
            fighter.Initiative,
            fighter.StartingHp,
            fighter.CurrentHp,
            fighter.IsAlive);
    }

    private static void ValidateTeam(IReadOnlyList<(Creature Creature, Weapon? Weapon)> team, string paramName)
    {
        ArgumentNullException.ThrowIfNull(team, paramName);
        if (team.Count == 0)
        {
            throw new ArgumentException("El equipo debe contener al menos un combatiente.", paramName);
        }

        foreach (var (creature, weapon) in team)
        {
            ArgumentNullException.ThrowIfNull(creature, "Combatiente");
            if (weapon == null && !CanAttackWithoutWeapon(creature))
            {
                throw new ArgumentNullException(nameof(weapon), $"El combatiente {creature.Name} requiere un arma al no poseer ExpectedDpr ni acciones de ataque.");
            }
        }
    }

    private static int GetAttacksPerTurn(CombatFighter attacker)
    {
        if (attacker.Creature.IsPlayerCharacter && attacker.Creature.ExpectedDpr.HasValue && attacker.Creature.ExpectedDpr.Value > 0)
            return 1;

        return Math.Max(1, attacker.Creature.AttacksPerTurn);
    }

    private static bool CanAttackWithoutWeapon(Creature creature)
    {
        if (creature.IsPlayerCharacter && creature.ExpectedDpr.HasValue && creature.ExpectedDpr.Value > 0)
            return true;

        return creature.Actions.Any(a =>
            !string.IsNullOrWhiteSpace(a.DamageFormula) &&
            (a.IsAttack || (a.SaveAbility.HasValue && a.SaveDc.HasValue)));
    }

    private static Domain.Entities.Action? ResolveSavingThrowAction(CombatFighter attacker)
    {
        if (attacker.Weapon != null)
            return null;

        if (attacker.Creature.IsPlayerCharacter && attacker.Creature.ExpectedDpr.HasValue && attacker.Creature.ExpectedDpr.Value > 0)
            return null;

        return attacker.Creature.Actions.FirstOrDefault(a =>
            a.SaveAbility.HasValue &&
            a.SaveDc.HasValue &&
            !string.IsNullOrWhiteSpace(a.DamageFormula));
    }

    private int ExecuteFastSavingThrowAction(Domain.Entities.Action action, IReadOnlyList<CombatFighter> targets)
    {
        var rawDamage = _diceRoller.Roll(action.DamageFormula, additionalModifier: 0, isCritical: false).Total;
        var saveAbility = action.SaveAbility!.Value;
        var saveDc = action.SaveDc!.Value;
        var totalDealt = 0;

        foreach (var defender in targets)
        {
            if (!defender.IsAlive) continue;
            var saveRoll = _random.Next(1, 21) + defender.Creature.AbilityScores.GetModifier(saveAbility);
            var saved = saveRoll >= saveDc;
            var damageAfterSave = saved ? (action.HalfDamageOnSave ? rawDamage / 2 : 0) : rawDamage;
            var (finalDamage, _) = defender.Creature.ApplyDamageModifiers(damageAfterSave, action.DamageType);
            defender.ApplyDamage(finalDamage);
            totalDealt += finalDamage;
        }

        return totalDealt;
    }

    private void ExecuteSavingThrowAction(
        int round,
        CombatFighter attacker,
        Domain.Entities.Action action,
        IReadOnlyList<CombatFighter> targets,
        List<CombatEventLog> logs)
    {
        var rawDamage = _diceRoller.Roll(action.DamageFormula, additionalModifier: 0, isCritical: false).Total;
        var saveAbility = action.SaveAbility!.Value;
        var saveDc = action.SaveDc!.Value;

        foreach (var defender in targets)
        {
            if (!defender.IsAlive) continue;
            var d20 = _random.Next(1, 21);
            var saveMod = defender.Creature.AbilityScores.GetModifier(saveAbility);
            var totalSave = d20 + saveMod;
            var saved = totalSave >= saveDc;
            var damageAfterSave = saved ? (action.HalfDamageOnSave ? rawDamage / 2 : 0) : rawDamage;
            var (finalDamage, modifierTag) = defender.Creature.ApplyDamageModifiers(damageAfterSave, action.DamageType);
            defender.ApplyDamage(finalDamage);

            var outcome = saved
                ? (action.HalfDamageOnSave ? "ÉXITO (mitad de daño)" : "ÉXITO (sin daño)")
                : "FALLO";
            var description = $"{attacker.Creature.Name} usa {action.Name} (Salvación {saveAbility} CD {saveDc}) sobre {defender.Creature.Name}: tirada {d20} + {saveMod} = {totalSave} → {outcome}. Inflige {finalDamage} de daño{modifierTag}. (HP restantes: {defender.CurrentHp})";

            logs.Add(new CombatEventLog(
                Round: round,
                AttackerName: attacker.Creature.Name,
                DefenderName: defender.Creature.Name,
                WeaponName: action.Name,
                D20Roll: d20,
                AttackModifier: saveMod,
                TotalAttackRoll: totalSave,
                TargetArmorClass: saveDc,
                IsNatural20: d20 == 20,
                IsNatural1: d20 == 1,
                IsHit: !saved || finalDamage > 0,
                DamageDealt: finalDamage,
                DefenderRemainingHp: defender.CurrentHp,
                Description: description));
        }
    }

    private static (string WeaponName, string DamageFormula, int AbilityMod, int DamageAdditionalMod, MasteryProperty? Mastery, DamageType? DamageType, bool IsRanged)? ResolveAttackProfile(CombatFighter attacker)
    {
        if (attacker.Weapon != null)
        {
            var abilityMod = GetWeaponAbilityModifier(attacker.Creature, attacker.Weapon);
            var matchedMastery = ResolveEquippedWeaponMastery(attacker.Creature, attacker.Weapon);
            var isRanged = IsRangedWeapon(attacker.Weapon);
            return (attacker.Weapon.Name, attacker.Weapon.Damage, abilityMod, abilityMod, matchedMastery?.Property, attacker.Weapon.DamageType, isRanged);
        }

        var action = attacker.Creature.Actions
            .FirstOrDefault(a => a.IsAttack && !string.IsNullOrWhiteSpace(a.DamageFormula));

        if (action == null)
            return null;

        var abilityType = action.AttackModifierAbility ?? AbilityScoreType.Strength;
        var actionAbilityMod = attacker.Creature.AbilityScores.GetModifier(abilityType);
        // Evitar doble suma de modificador cuando la acción (ej. Open5e o catálogo sembrado) ya incluye "+N"/"-N" en DamageFormula
        var damageAdditionalMod = DiceRoller.HasExplicitFlatModifier(action.DamageFormula) ? 0 : actionAbilityMod;
        var isRangedAction = action.ReachOrRangeFeet > 15;
        return (action.Name, action.DamageFormula!, actionAbilityMod, damageAdditionalMod, action.AssociatedMastery?.Property, action.DamageType, isRangedAction);
    }

    private static WeaponMastery? ResolveEquippedWeaponMastery(Creature attacker, Weapon weapon)
    {
        if (attacker.KnownMasteries.Count == 0)
            return null;

        // 1. Mapeo canónico de armas D&D 5e (2024) por nombre (compatible con las 8 maestrías sembradas)
        var canonicalProperty = Open5eSyncService.DetermineWeaponMastery(weapon.Name, string.Empty);
        if (canonicalProperty.HasValue)
        {
            var canonicalMatch = attacker.KnownMasteries.FirstOrDefault(m => m.Property == canonicalProperty.Value);
            if (canonicalMatch != null)
            {
                return canonicalMatch;
            }
        }

        // 2. Coincidencia directa por nombre de arma en PrerequisiteWeapon (maestrías custom/homebrew)
        var directNameMatch = attacker.KnownMasteries.FirstOrDefault(m =>
            !string.IsNullOrWhiteSpace(m.PrerequisiteWeapon) &&
            weapon.Name.Contains(m.PrerequisiteWeapon, StringComparison.OrdinalIgnoreCase));
        if (directNameMatch != null)
        {
            return directNameMatch;
        }

        // 3. Coincidencia por propiedades tácticas del arma (ej. "Melee, Heavy", "Ammunition, Finesse or Light")
        var props = weapon.Properties ?? string.Empty;
        var isRanged = IsRangedWeapon(weapon);

        return attacker.KnownMasteries.FirstOrDefault(m => MatchesMasteryPrerequisite(m.PrerequisiteWeapon, props, isRanged));
    }

    private static bool MatchesMasteryPrerequisite(string? prerequisite, string weaponProperties, bool isRanged)
    {
        if (string.IsNullOrWhiteSpace(prerequisite))
            return false;

        // Separar alternativas por " or " y luego requisitos por ","
        var orClauses = prerequisite.Split(" or ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var clause in orClauses)
        {
            var tokens = clause.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (tokens.Length == 0) continue;

            bool allMatch = true;
            foreach (var token in tokens)
            {
                if (token.Equals("Melee", StringComparison.OrdinalIgnoreCase))
                {
                    if (isRanged) { allMatch = false; break; }
                }
                else if (token.Equals("Ranged", StringComparison.OrdinalIgnoreCase))
                {
                    if (!isRanged) { allMatch = false; break; }
                }
                else if (!weaponProperties.Contains(token, StringComparison.OrdinalIgnoreCase))
                {
                    allMatch = false;
                    break;
                }
            }

            if (allMatch)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRangedWeapon(Weapon weapon)
    {
        var props = weapon.Properties ?? string.Empty;
        return props.Contains("Ammunition", StringComparison.OrdinalIgnoreCase) ||
               props.Contains("Ranged", StringComparison.OrdinalIgnoreCase);
    }

    private int RollAttackD20(CombatFighter attacker, CombatFighter defender, bool isRangedAttack)
    {
        // D&D 5e (2024): Contra un objetivo Derribado (Prone), los ataques cuerpo a cuerpo tienen Ventaja
        // y los ataques a distancia tienen Desventaja.
        bool hasAdvantage = attacker.HasAdvantageOnNextAttack || (defender.IsProne && !isRangedAttack);
        bool hasDisadvantage = attacker.HasDisadvantageOnNextAttack || (defender.IsProne && isRangedAttack);

        attacker.HasAdvantageOnNextAttack = false;
        attacker.HasDisadvantageOnNextAttack = false;

        if (hasAdvantage == hasDisadvantage)
        {
            return _random.RollD20();
        }

        var roll1 = _random.RollD20();
        var roll2 = _random.RollD20();
        return hasAdvantage ? Math.Max(roll1, roll2) : Math.Min(roll1, roll2);
    }

    private string ApplyOnHitMastery(
        MasteryProperty? mastery,
        CombatFighter attacker,
        CombatFighter defender,
        int abilityMod)
    {
        if (!mastery.HasValue || !defender.IsAlive)
            return string.Empty;

        switch (mastery.Value)
        {
            case MasteryProperty.Vex:
                attacker.HasAdvantageOnNextAttack = true;
                return " [Maestría Vex: ventaja en el próximo ataque]";

            case MasteryProperty.Sap:
                defender.HasDisadvantageOnNextAttack = true;
                return $" [Maestría Sap: {defender.Creature.Name} tiene desventaja en su próximo ataque]";

            case MasteryProperty.Topple:
                var dc = 8 + attacker.Creature.ProficiencyBonus + abilityMod;
                var saveRoll = _random.RollD20() + defender.Creature.AbilityScores.GetModifier(AbilityScoreType.Constitution);
                if (saveRoll < dc)
                {
                    defender.IsProne = true;
                    return $" [Maestría Topple: {defender.Creature.Name} falla salvación de CON ({saveRoll} vs CD {dc}) y cae derribado]";
                }
                return string.Empty;

            default:
                return string.Empty;
        }
    }

    private static int GetWeaponAbilityModifier(Creature creature, Weapon? weapon)
    {
        var strMod = creature.AbilityScores.GetModifier(AbilityScoreType.Strength);
        var dexMod = creature.AbilityScores.GetModifier(AbilityScoreType.Dexterity);

        if (weapon == null) return strMod;

        var props = weapon.Properties ?? string.Empty;

        if (props.Contains("Finesse", StringComparison.OrdinalIgnoreCase))
        {
            return Math.Max(strMod, dexMod);
        }

        if (props.Contains("Ammunition", StringComparison.OrdinalIgnoreCase) &&
            !props.Contains("Thrown", StringComparison.OrdinalIgnoreCase))
        {
            return dexMod;
        }

        return strMod;
    }
}
