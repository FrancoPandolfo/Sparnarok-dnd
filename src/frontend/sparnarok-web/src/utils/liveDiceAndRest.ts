import type { CombatRollBroadcastDto, PartyRestType, RollAdvantageMode } from '../types/liveCombat';
import {
  advanceCampaignTime,
  loadCampaignClockState,
  saveCampaignClockState,
  type CampaignClockState,
} from './campaignClock';
import {
  loadSpellSlotsState,
  restoreAllSpellSlots,
  restorePactSlots,
  saveSpellSlotsState,
} from './spellSlots';

const DICE_FORMULA_REGEX = /^\s*(\d{1,2})\s*[dD]\s*(\d{1,3})\s*(?:([+-])\s*(\d{1,3}))?\s*$/;

export interface LocalDiceRollResult {
  formula: string;
  advantageMode: RollAdvantageMode;
  rolls: number[];
  modifier: number;
  total: number;
  isCriticalSuccess: boolean;
  isCriticalFailure: boolean;
}

export function getAbilityModifier(score: number): number {
  return Math.floor((score - 10) / 2);
}

export function formatSignedModifier(mod: number): string {
  return mod >= 0 ? `+${mod}` : `${mod}`;
}

export function getProficiencyBonusForLevel(level: number): number {
  const clamped = Math.min(20, Math.max(1, Math.round(level || 1)));
  return Math.ceil(clamped / 4) + 1;
}

/**
 * Evaluador seguro de fórmulas de dados (XdY±Z) para fallback local offline,
 * replicando exactamente los límites de seguridad del servidor (máx. 20 dados, 2..100 caras, ±100 mod).
 */
export function rollDiceFormulaLocally(
  rawFormula: string,
  advantageMode: RollAdvantageMode = 'Normal',
  rngFn: () => number = Math.random
): LocalDiceRollResult | null {
  if (!rawFormula || rawFormula.length > 32) return null;
  const match = DICE_FORMULA_REGEX.exec(rawFormula);
  if (!match) return null;

  const count = Number.parseInt(match[1], 10);
  const sides = Number.parseInt(match[2], 10);
  const modifier =
    match[3] && match[4]
      ? (match[3] === '-' ? -1 : 1) * Number.parseInt(match[4], 10)
      : 0;

  if (count < 1 || count > 20 || sides < 2 || sides > 100 || Math.abs(modifier) > 100) {
    return null;
  }

  const rollOne = (s: number) => Math.min(s, Math.max(1, Math.floor(Math.max(0, rngFn()) * s) + 1));
  const rolls: number[] = [];
  let diceSum = 0;
  let isCriticalSuccess = false;
  let isCriticalFailure = false;

  if (count === 1 && sides === 20 && advantageMode !== 'Normal') {
    const r1 = rollOne(20);
    const r2 = rollOne(20);
    rolls.push(r1, r2);
    diceSum = advantageMode === 'Advantage' ? Math.max(r1, r2) : Math.min(r1, r2);
    isCriticalSuccess = diceSum === 20;
    isCriticalFailure = diceSum === 1;
  } else {
    for (let i = 0; i < count; i += 1) {
      const r = rollOne(sides);
      rolls.push(r);
      diceSum += r;
    }
    if (count === 1 && sides === 20) {
      isCriticalSuccess = diceSum === 20;
      isCriticalFailure = diceSum === 1;
    }
  }

  const modSuffix = modifier === 0 ? '' : modifier > 0 ? `+${modifier}` : `${modifier}`;
  return {
    formula: `${count}d${sides}${modSuffix}`,
    advantageMode,
    rolls,
    modifier,
    total: diceSum + modifier,
    isCriticalSuccess,
    isCriticalFailure,
  };
}

/**
 * Formatea una tirada emitida para mostrarse de forma clara en el Registro de Combate en Vivo.
 */
export function formatCombatRollLogMessage(roll: CombatRollBroadcastDto): string {
  const rollsText = `[${roll.rolls.join(', ')}]`;
  const modText =
    roll.modifier === 0 ? '' : roll.modifier > 0 ? ` + ${roll.modifier}` : ` - ${Math.abs(roll.modifier)}`;
  const advTag =
    roll.advantageMode === 'Advantage'
      ? ' (Ventaja)'
      : roll.advantageMode === 'Disadvantage'
      ? ' (Desventaja)'
      : '';
  const critTag = roll.isCriticalSuccess
    ? ' 💥 ¡CRÍTICO!'
    : roll.isCriticalFailure
    ? ' 💀 ¡PIFIA!'
    : '';
  return `🎲 ${roll.characterName} — ${roll.label} (${roll.formula}${advTag}): ${rollsText}${modText} = ${roll.total}${critTag}`;
}

/**
 * Aplica los efectos locales de un Descanso Corto o Largo sobre el Reloj de Campaña
 * y las Ranuras de Conjuros (incluyendo Pact Magic en Descanso Corto).
 */
export function applyRestToCampaignState(
  partyId: string,
  restType: PartyRestType,
  characterSpellKeys: readonly string[] = []
): { nextClock: CampaignClockState; minutesAdvanced: number; resetSpellSlots: boolean } {
  const minutesAdvanced = restType === 'Long' ? 480 : 60;
  const currentClock = loadCampaignClockState(partyId);
  const nextClock = advanceCampaignTime(currentClock, minutesAdvanced);
  saveCampaignClockState(partyId, nextClock);

  const uniqueSlotKeys = new Set<string>([partyId, ...characterSpellKeys]);
  for (const key of uniqueSlotKeys) {
    const currentSlots = loadSpellSlotsState(key);
    const nextSlots =
      restType === 'Long' ? restoreAllSpellSlots(currentSlots) : restorePactSlots(currentSlots);
    saveSpellSlotsState(key, nextSlots);
  }

  return {
    nextClock,
    minutesAdvanced,
    resetSpellSlots: restType === 'Long',
  };
}
