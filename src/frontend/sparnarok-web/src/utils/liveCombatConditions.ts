/**
 * Utilidades para Condiciones D&D 2024, Concentración y Death Saves en Live Combat.
 * Serializa de forma compacta y retrocompatible en el campo `conditions?: string | null`.
 */

export interface DndConditionDefinition {
  id: string;
  icon: string;
  labelEs: string;
  labelEn: string;
}

export const DND_2024_CONDITIONS: readonly DndConditionDefinition[] = [
  { id: 'Blinded', icon: '👁️‍🗨️', labelEs: 'Cegado', labelEn: 'Blinded' },
  { id: 'Charmed', icon: '💘', labelEs: 'Hechizado', labelEn: 'Charmed' },
  { id: 'Deafened', icon: '🔇', labelEs: 'Ensordecido', labelEn: 'Deafened' },
  { id: 'Exhaustion', icon: '😮‍💨', labelEs: 'Agotamiento', labelEn: 'Exhaustion' },
  { id: 'Frightened', icon: '😱', labelEs: 'Asustado', labelEn: 'Frightened' },
  { id: 'Grappled', icon: '🤼', labelEs: 'Agarrado', labelEn: 'Grappled' },
  { id: 'Incapacitated', icon: '💫', labelEs: 'Incapacitado', labelEn: 'Incapacitated' },
  { id: 'Invisible', icon: '👻', labelEs: 'Invisible', labelEn: 'Invisible' },
  { id: 'Paralyzed', icon: '⚡', labelEs: 'Paralizado', labelEn: 'Paralyzed' },
  { id: 'Petrified', icon: '🗿', labelEs: 'Petrificado', labelEn: 'Petrified' },
  { id: 'Poisoned', icon: '☠️', labelEs: 'Envenenado', labelEn: 'Poisoned' },
  { id: 'Prone', icon: '⬇️', labelEs: 'Derribado', labelEn: 'Prone' },
  { id: 'Restrained', icon: '⛓️', labelEs: 'Apresado', labelEn: 'Restrained' },
  { id: 'Stunned', icon: '💥', labelEs: 'Aturdido', labelEn: 'Stunned' },
  { id: 'Unconscious', icon: '💤', labelEs: 'Inconsciente', labelEn: 'Unconscious' },
] as const;

export interface DeathSavesState {
  successes: number; // 0..3
  failures: number; // 0..3
}

export interface CombatantStatusState {
  conditions: string[];
  isConcentrating: boolean;
  deathSaves: DeathSavesState;
  tempHp: number;
  exhaustionLevel?: number; // 0..6 (D&D 2024: -2 * level to d20 tests, -5 * level ft speed)
  isExalted?: boolean;
}

const CONCENTRATION_TOKEN = 'Concentrating';
const DEATH_SAVE_PREFIX = 'DS:';
const TEMP_HP_PREFIX = 'THP:';
const EXHAUSTION_PREFIX = 'EXH:';
const EXALTED_TOKEN = 'EXALTED';

/** Condiciones que impiden realizar acciones y reacciones (D&D 2024). */
export const BLOCKING_CONDITIONS: readonly string[] = [
  'Stunned',
  'Paralyzed',
  'Incapacitated',
  'Unconscious',
  'Petrified',
] as const;

/** Condiciones que imponen Desventaja en tiradas de ataque (D&D 2024). */
export const DISADVANTAGE_ATTACK_CONDITIONS: readonly string[] = [
  'Poisoned',
  'Frightened',
  'Blinded',
  'Prone',
  'Restrained',
] as const;

/**
 * Evaluación estructurada de advertencias tácticas activas para un combatiente.
 */
export interface CombatantActionWarnings {
  blockingConditions: string[];
  disadvantageConditions: string[];
  exhaustionLevel: number;
  exhaustionD20Penalty: number;
  exhaustionSpeedPenaltyFeet: number;
  isExalted: boolean;
  hasBlockingWarning: boolean;
  hasDisadvantageWarning: boolean;
}

/**
 * Parsea el string `conditions` del DTO en un estado estructurado.
 * Soporta tokens CSV como "Poisoned,Prone,Concentrating,DS:2/1,THP:10,EXH:2,EXALTED".
 */
export function parseCombatantStatus(raw?: string | null): CombatantStatusState {
  const result: CombatantStatusState = {
    conditions: [],
    isConcentrating: false,
    deathSaves: { successes: 0, failures: 0 },
    tempHp: 0,
    exhaustionLevel: 0,
    isExalted: false,
  };

  if (!raw || !raw.trim()) {
    return result;
  }

  const tokens = raw
    .split(',')
    .map((t) => t.trim())
    .filter(Boolean);

  for (const token of tokens) {
    if (token === CONCENTRATION_TOKEN) {
      result.isConcentrating = true;
    } else if (token === EXALTED_TOKEN) {
      result.isExalted = true;
    } else if (token.startsWith(EXHAUSTION_PREFIX)) {
      const parsed = Number.parseInt(token.slice(EXHAUSTION_PREFIX.length), 10) || 0;
      result.exhaustionLevel = Math.min(6, Math.max(0, parsed));
    } else if (token === 'Exhaustion') {
      result.exhaustionLevel = Math.max(result.exhaustionLevel ?? 0, 1);
      if (!result.conditions.includes('Exhaustion')) {
        result.conditions.push('Exhaustion');
      }
    } else if (token.startsWith(DEATH_SAVE_PREFIX)) {
      const parts = token.slice(DEATH_SAVE_PREFIX.length).split('/');
      const successes = Math.min(3, Math.max(0, Number.parseInt(parts[0] ?? '0', 10) || 0));
      const failures = Math.min(3, Math.max(0, Number.parseInt(parts[1] ?? '0', 10) || 0));
      result.deathSaves = { successes, failures };
    } else if (token.startsWith(TEMP_HP_PREFIX)) {
      const parsed = Number.parseInt(token.slice(TEMP_HP_PREFIX.length), 10) || 0;
      result.tempHp = Math.max(0, parsed);
    } else if (!result.conditions.includes(token)) {
      result.conditions.push(token);
    }
  }

  return result;
}

/**
 * Serializa el estado estructurado nuevamente a un string CSV compacto (o null si está vacío).
 */
export function serializeCombatantStatus(state: CombatantStatusState): string | null {
  const tokens: string[] = [...state.conditions];

  if (state.isConcentrating) {
    tokens.push(CONCENTRATION_TOKEN);
  }

  const exh = Math.min(6, Math.max(0, Math.floor(state.exhaustionLevel ?? 0)));
  if (exh > 0) {
    tokens.push(`${EXHAUSTION_PREFIX}${exh}`);
  }

  if (state.isExalted) {
    tokens.push(EXALTED_TOKEN);
  }

  const successes = Math.min(3, Math.max(0, state.deathSaves.successes));
  const failures = Math.min(3, Math.max(0, state.deathSaves.failures));
  if (successes > 0 || failures > 0) {
    tokens.push(`${DEATH_SAVE_PREFIX}${successes}/${failures}`);
  }

  const safeTempHp = Math.max(0, Math.floor(state.tempHp || 0));
  if (safeTempHp > 0) {
    tokens.push(`${TEMP_HP_PREFIX}${safeTempHp}`);
  }

  return tokens.length > 0 ? tokens.join(',') : null;
}

/**
 * Evalúa las advertencias tácticas D&D 2024 activas (incapacitantes, desventaja en ataques y Exhaustion).
 */
export function evaluateCombatantActionWarnings(
  state: CombatantStatusState
): CombatantActionWarnings {
  const blockingConditions = state.conditions.filter((c) => BLOCKING_CONDITIONS.includes(c));
  const disadvantageConditions = state.conditions.filter((c) =>
    DISADVANTAGE_ATTACK_CONDITIONS.includes(c)
  );
  const exhaustionLevel = Math.min(6, Math.max(0, Math.floor(state.exhaustionLevel ?? 0)));

  return {
    blockingConditions,
    disadvantageConditions,
    exhaustionLevel,
    exhaustionD20Penalty: exhaustionLevel > 0 ? -2 * exhaustionLevel : 0,
    exhaustionSpeedPenaltyFeet: exhaustionLevel > 0 ? -5 * exhaustionLevel : 0,
    isExalted: Boolean(state.isExalted),
    hasBlockingWarning: blockingConditions.length > 0,
    hasDisadvantageWarning: disadvantageConditions.length > 0,
  };
}

/**
 * Aplica daño absorbiendo primero con Temp HP según las reglas de D&D 2024.
 */
export function applyDamageWithTempHp(
  currentTempHp: number,
  damage: number
): { nextTempHp: number; remainingDamageToHp: number; absorbed: number } {
  const safeTemp = Math.max(0, Math.floor(currentTempHp));
  const safeDmg = Math.max(0, Math.floor(damage));
  const absorbed = Math.min(safeTemp, safeDmg);
  return {
    nextTempHp: safeTemp - absorbed,
    remainingDamageToHp: safeDmg - absorbed,
    absorbed,
  };
}

/**
 * Calcula la CD de tirada de salvación de Constitución para mantener Concentración (D&D 2024):
 * max(10, floor(daño / 2)), con tope de 30 en las reglas 2024.
 */
export function calculateConcentrationDc(damageTaken: number): number {
  const positiveDamage = Math.max(0, Math.floor(damageTaken));
  return Math.min(30, Math.max(10, Math.floor(positiveDamage / 2)));
}

/**
 * Alterna una condición dentro del estado.
 */
export function toggleCondition(
  state: CombatantStatusState,
  conditionId: string
): CombatantStatusState {
  const exists = state.conditions.includes(conditionId);
  return {
    ...state,
    conditions: exists
      ? state.conditions.filter((c) => c !== conditionId)
      : [...state.conditions, conditionId],
  };
}
