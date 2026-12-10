export type CasterType = 'full' | 'half' | 'pact';

export interface SpellSlotLevelState {
  max: number;
  used: number;
}

export interface SpellSlotsState {
  casterType: CasterType;
  level: number;
  slots: Record<number, SpellSlotLevelState>;
}

/**
 * Tabla oficial de espacios de conjuro D&D 5e (2024) para Full Caster (niveles 1 a 20).
 * Cada fila representa los espacios disponibles por nivel de conjuro (1° a 9°).
 */
const FULL_CASTER_TABLE: readonly (readonly number[])[] = [
  [2],
  [3],
  [4, 2],
  [4, 3],
  [4, 3, 2],
  [4, 3, 3],
  [4, 3, 3, 1],
  [4, 3, 3, 2],
  [4, 3, 3, 3, 1],
  [4, 3, 3, 3, 2],
  [4, 3, 3, 3, 2, 1],
  [4, 3, 3, 3, 2, 1],
  [4, 3, 3, 3, 2, 1, 1],
  [4, 3, 3, 3, 2, 1, 1],
  [4, 3, 3, 3, 2, 1, 1, 1],
  [4, 3, 3, 3, 2, 1, 1, 1],
  [4, 3, 3, 3, 2, 1, 1, 1, 1],
  [4, 3, 3, 3, 3, 1, 1, 1, 1],
  [4, 3, 3, 3, 3, 2, 1, 1, 1],
  [4, 3, 3, 3, 3, 2, 2, 1, 1],
];

/**
 * Tabla D&D 5e (2024) para Pact Magic (Warlock): [cantidadDeEspacios, nivelDelEspacio].
 */
const PACT_MAGIC_TABLE: readonly (readonly [number, number])[] = [
  [1, 1],
  [2, 1],
  [2, 2],
  [2, 2],
  [2, 3],
  [2, 3],
  [2, 4],
  [2, 4],
  [2, 5],
  [2, 5],
  [3, 5],
  [3, 5],
  [3, 5],
  [3, 5],
  [3, 5],
  [3, 5],
  [4, 5],
  [4, 5],
  [4, 5],
  [4, 5],
];

/**
 * Genera el estado inicial de espacios de conjuro para un arquetipo y nivel (1-20) de D&D 2024.
 */
export function createSpellSlotsForPreset(casterType: CasterType, rawLevel: number): SpellSlotsState {
  const level = Math.min(20, Math.max(1, Math.floor(rawLevel) || 1));
  const slots: Record<number, SpellSlotLevelState> = {};

  if (casterType === 'pact') {
    const [count, slotLevel] = PACT_MAGIC_TABLE[level - 1];
    slots[slotLevel] = { max: count, used: 0 };
    return { casterType, level, slots };
  }

  // En D&D 2024 los Half Casters (Paladin/Ranger) tienen conjuros desde nivel 1 (ceil(level / 2))
  const effectiveCasterLevel = casterType === 'half' ? Math.ceil(level / 2) : level;
  const row = FULL_CASTER_TABLE[Math.min(20, Math.max(1, effectiveCasterLevel)) - 1];
  row.forEach((maxCount, idx) => {
    slots[idx + 1] = { max: maxCount, used: 0 };
  });

  return { casterType, level, slots };
}

/**
 * Alterna (gasta o recupera) un espacio de conjuro específico de un nivel dado.
 */
export function toggleSpellSlot(
  state: SpellSlotsState,
  spellLevel: number,
  slotIndex: number
): SpellSlotsState {
  const current = state.slots[spellLevel];
  if (!current || slotIndex < 0 || slotIndex >= current.max) return state;

  const isCurrentlyUsed = slotIndex < current.used;
  const nextUsed = isCurrentlyUsed ? slotIndex : slotIndex + 1;

  return {
    ...state,
    slots: {
      ...state.slots,
      [spellLevel]: {
        ...current,
        used: Math.min(current.max, Math.max(0, nextUsed)),
      },
    },
  };
}

/**
 * Restaura todos los espacios de conjuro (Descanso Largo).
 */
export function restoreAllSpellSlots(state: SpellSlotsState): SpellSlotsState {
  const nextSlots: Record<number, SpellSlotLevelState> = {};
  for (const [lvl, entry] of Object.entries(state.slots)) {
    nextSlots[Number(lvl)] = { ...entry, used: 0 };
  }
  return { ...state, slots: nextSlots };
}

/**
 * Restaura espacios de Pact Magic en Descanso Corto (solo afecta si casterType === 'pact').
 */
export function restorePactSlots(state: SpellSlotsState): SpellSlotsState {
  if (state.casterType !== 'pact') return state;
  return restoreAllSpellSlots(state);
}

/**
 * Lee el estado persistido de espacios de conjuro para una Party desde localStorage.
 */
export function loadSpellSlotsState(partyId: string): SpellSlotsState {
  const key = `sparnarok_spell_slots_${partyId || 'quick-session'}`;
  try {
    const raw = window.localStorage.getItem(key);
    if (raw) {
      const parsed = JSON.parse(raw) as SpellSlotsState;
      if (parsed && parsed.casterType && typeof parsed.level === 'number' && parsed.slots) {
        return parsed;
      }
    }
  } catch {
    // Fallback al preset inicial
  }
  return createSpellSlotsForPreset('full', 5);
}

/**
 * Persiste el estado de espacios de conjuro para una Party en localStorage.
 */
export function saveSpellSlotsState(partyId: string, state: SpellSlotsState): void {
  const key = `sparnarok_spell_slots_${partyId || 'quick-session'}`;
  try {
    window.localStorage.setItem(key, JSON.stringify(state));
  } catch {
    // Ignorar errores de cuota de almacenamiento
  }
}
