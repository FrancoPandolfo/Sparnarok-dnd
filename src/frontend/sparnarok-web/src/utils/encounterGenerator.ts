import type { CreatureResponseDto } from '../types/dnd';
import {
  calculateEncounterDifficulty,
  getXpForChallengeRating,
} from './encounterDifficulty';

export type TargetEncounterTier = 'Low' | 'Moderate' | 'High' | 'Deadly';

export interface GeneratedEncounterResult {
  monsters: CreatureResponseDto[];
  totalXp: number;
  targetBudgetXp: number;
  error?: string;
}

type RngFn = () => number;

/**
 * Genera un encuentro (lista de 1 a 6 monstruos) ajustado al presupuesto de XP D&D 2024
 * para la Party indicada y la dificultad objetivo (Low / Moderate / High / Deadly).
 */
export function generateBalancedEncounter(
  partyCreatures: readonly CreatureResponseDto[],
  candidateCreatures: readonly CreatureResponseDto[],
  targetTier: TargetEncounterTier,
  rngFn: RngFn = Math.random
): GeneratedEncounterResult {
  if (partyCreatures.length === 0) {
    return {
      monsters: [],
      totalXp: 0,
      targetBudgetXp: 0,
      error: 'Añade al menos un miembro a la Party (Equipo A) para generar un encuentro.',
    };
  }

  const nonHeroPool = candidateCreatures.filter((c) => !c.isPlayerCharacter);
  const pool = nonHeroPool.length > 0 ? nonHeroPool : [...candidateCreatures];
  if (pool.length === 0) {
    return {
      monsters: [],
      totalXp: 0,
      targetBudgetXp: 0,
      error: 'No hay monstruos disponibles en el catálogo para generar un encuentro.',
    };
  }

  // Obtener presupuestos oficiales de XP para la Party actual usando un monstruo dummy
  const summary = calculateEncounterDifficulty(partyCreatures, [pool[0]]);
  if (!summary) {
    return { monsters: [], totalXp: 0, targetBudgetXp: 0, error: 'No se pudo calcular el presupuesto de XP.' };
  }

  const targetBudgetXp =
    targetTier === 'Low'
      ? summary.lowBudget
      : targetTier === 'Moderate'
      ? summary.moderateBudget
      : targetTier === 'High'
      ? summary.highBudget
      : Math.round(summary.highBudget * 1.4);

  const maxXpCap = Math.round(targetBudgetXp * 1.25);
  const maxMonsters = 6;
  const selected: CreatureResponseDto[] = [];
  let totalXp = 0;

  // Ordenar candidatos por XP para poder elegir siempre opciones que encajen en el presupuesto restante
  const withXp = pool
    .map((c) => ({ creature: c, xp: getXpForChallengeRating(c.challengeRating) }))
    .sort((a, b) => a.xp - b.xp);

  for (let slot = 0; slot < maxMonsters; slot += 1) {
    const remaining = maxXpCap - totalXp;
    const fitting = withXp.filter((item) => item.xp <= remaining);

    if (fitting.length === 0) {
      // Si todavía no hay ningún monstruo, elegir el más cercano al presupuesto
      if (selected.length === 0) {
        selected.push(withXp[0].creature);
        totalXp += withXp[0].xp;
      }
      break;
    }

    const pickIdx = Math.min(fitting.length - 1, Math.floor(Math.max(0, rngFn()) * fitting.length));
    const chosen = fitting[pickIdx];
    selected.push(chosen.creature);
    totalXp += chosen.xp;

    // Detener si ya alcanzamos al menos el 85% del presupuesto objetivo
    if (totalXp >= targetBudgetXp * 0.85) {
      break;
    }
  }

  return {
    monsters: selected,
    totalXp,
    targetBudgetXp,
  };
}
