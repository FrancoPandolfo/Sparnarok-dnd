/**
 * Tabla oficial de umbrales de XP por nivel (1 a 20) en D&D 5e (2024).
 */
export const DND_2024_LEVEL_XP_THRESHOLDS: readonly number[] = [
  0, // Nivel 1
  300, // Nivel 2
  900, // Nivel 3
  2700, // Nivel 4
  6500, // Nivel 5
  14000, // Nivel 6
  23000, // Nivel 7
  34000, // Nivel 8
  48000, // Nivel 9
  64000, // Nivel 10
  85000, // Nivel 11
  100000, // Nivel 12
  120000, // Nivel 13
  140000, // Nivel 14
  165000, // Nivel 15
  195000, // Nivel 16
  225000, // Nivel 17
  265000, // Nivel 18
  305000, // Nivel 19
  355000, // Nivel 20
];

export interface XpProgressInfo {
  level: number;
  totalXp: number;
  currentLevelFloorXp: number;
  nextLevelXp: number | null;
  xpToNextLevel: number;
  progressPercent: number;
}

export interface PartyXpAwardEntry {
  id: string;
  amount: number;
  reason: string;
  timestamp: string;
}

export interface PartyXpState {
  totalXp: number;
  history: PartyXpAwardEntry[];
}

/**
 * Calcula el nivel actual (1-20) y el progreso hacia el siguiente nivel según la tabla D&D 2024.
 */
export function getXpProgressInfo(rawXp: number): XpProgressInfo {
  const totalXp = Math.max(0, Math.floor(Number.isFinite(rawXp) ? rawXp : 0));
  let level = 1;
  for (let i = DND_2024_LEVEL_XP_THRESHOLDS.length - 1; i >= 0; i -= 1) {
    if (totalXp >= DND_2024_LEVEL_XP_THRESHOLDS[i]) {
      level = i + 1;
      break;
    }
  }

  const currentLevelFloorXp = DND_2024_LEVEL_XP_THRESHOLDS[level - 1];
  const isMaxLevel = level >= 20;
  const nextLevelXp = isMaxLevel ? null : DND_2024_LEVEL_XP_THRESHOLDS[level];
  const xpToNextLevel = nextLevelXp === null ? 0 : Math.max(0, nextLevelXp - totalXp);
  const progressPercent =
    nextLevelXp === null
      ? 100
      : Math.min(
          100,
          Math.max(
            0,
            Math.round(((totalXp - currentLevelFloorXp) / (nextLevelXp - currentLevelFloorXp)) * 100)
          )
        );

  return {
    level,
    totalXp,
    currentLevelFloorXp,
    nextLevelXp,
    xpToNextLevel,
    progressPercent,
  };
}

/**
 * Divide una bolsa total de XP equitativamente entre la cantidad de jugadores indicada.
 */
export function splitXpPerPlayer(totalXp: number, playerCount: number): number {
  const safePlayers = Math.max(1, Math.floor(playerCount) || 1);
  const safeXp = Math.max(0, Math.floor(totalXp) || 0);
  return Math.floor(safeXp / safePlayers);
}

/**
 * Suma XP a la Party y devuelve el nuevo estado junto con la bandera `leveledUp`.
 */
export function awardPartyXp(
  state: PartyXpState,
  xpToAdd: number,
  reason = 'Encuentro'
): { nextState: PartyXpState; leveledUp: boolean; newLevel: number } {
  const safeDelta = Math.max(0, Math.floor(Number.isFinite(xpToAdd) ? xpToAdd : 0));
  const before = getXpProgressInfo(state.totalXp);
  const nextTotal = state.totalXp + safeDelta;
  const after = getXpProgressInfo(nextTotal);

  const now = new Date();
  const timestamp = `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`;
  const entry: PartyXpAwardEntry = {
    id: `xp-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`,
    amount: safeDelta,
    reason: reason.trim() || 'Encuentro',
    timestamp,
  };

  return {
    nextState: {
      totalXp: nextTotal,
      history: safeDelta > 0 ? [entry, ...state.history].slice(0, 15) : state.history,
    },
    leveledUp: after.level > before.level,
    newLevel: after.level,
  };
}

export function loadPartyXpState(partyId: string): PartyXpState {
  const key = `sparnarok_party_xp_${partyId || 'quick-session'}`;
  try {
    const raw = window.localStorage.getItem(key);
    if (raw) {
      const parsed = JSON.parse(raw) as PartyXpState;
      if (parsed && typeof parsed.totalXp === 'number' && Array.isArray(parsed.history)) {
        return parsed;
      }
    }
  } catch {
    // Fallback limpio
  }
  return { totalXp: 0, history: [] };
}

export function savePartyXpState(partyId: string, state: PartyXpState): void {
  const key = `sparnarok_party_xp_${partyId || 'quick-session'}`;
  try {
    window.localStorage.setItem(key, JSON.stringify(state));
  } catch {
    // Ignorar errores de cuota
  }
}
