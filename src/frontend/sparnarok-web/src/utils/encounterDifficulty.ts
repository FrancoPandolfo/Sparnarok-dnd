import type { CreatureResponseDto } from '../types/dnd';

export type EncounterDifficultyTier = 'Trivial' | 'Low' | 'Moderate' | 'High' | 'Deadly';

export interface EncounterDifficultySummary {
  partySize: number;
  averagePartyLevel: number;
  enemyCount: number;
  totalEnemyXp: number;
  lowBudget: number;
  moderateBudget: number;
  highBudget: number;
  tier: EncounterDifficultyTier;
}

const CR_TO_XP: Record<number, number> = {
  0: 10,
  0.125: 25,
  0.25: 50,
  0.5: 100,
  1: 200,
  2: 450,
  3: 700,
  4: 1100,
  5: 1800,
  6: 2300,
  7: 2900,
  8: 3900,
  9: 5000,
  10: 5900,
  11: 7200,
  12: 8400,
  13: 10000,
  14: 11500,
  15: 13000,
  16: 15000,
  17: 18000,
  18: 20000,
  19: 22000,
  20: 25000,
  21: 33000,
  22: 41000,
  23: 50000,
  24: 62000,
  25: 75000,
  26: 90000,
  27: 105000,
  28: 120000,
  29: 135000,
  30: 155000,
};

// D&D 2024 DMG XP Budget per character level [Low, Moderate, High]
const LEVEL_XP_BUDGETS: Record<number, [number, number, number]> = {
  1: [50, 75, 100],
  2: [100, 150, 200],
  3: [150, 225, 400],
  4: [250, 375, 500],
  5: [500, 750, 1100],
  6: [600, 1000, 1400],
  7: [750, 1300, 1700],
  8: [1000, 1700, 2100],
  9: [1300, 2000, 2600],
  10: [1600, 2300, 3100],
  11: [1900, 2900, 4100],
  12: [2200, 3700, 4700],
  13: [2600, 4200, 5400],
  14: [2900, 4900, 6200],
  15: [3300, 5400, 7800],
  16: [3800, 6100, 9800],
  17: [4500, 7200, 11700],
  18: [5000, 8700, 14200],
  19: [5500, 10700, 17200],
  20: [6400, 13200, 22000],
};

export function getXpForChallengeRating(cr: number): number {
  if (cr in CR_TO_XP) return CR_TO_XP[cr];
  if (cr <= 0) return 10;
  const rounded = Math.min(30, Math.max(1, Math.round(cr)));
  return CR_TO_XP[rounded] ?? 200;
}

export function calculateEncounterDifficulty(
  partyCreatures: readonly CreatureResponseDto[],
  enemyCreatures: readonly CreatureResponseDto[]
): EncounterDifficultySummary | null {
  if (partyCreatures.length === 0 || enemyCreatures.length === 0) {
    return null;
  }

  let lowBudget = 0;
  let moderateBudget = 0;
  let highBudget = 0;
  let levelSum = 0;

  for (const hero of partyCreatures) {
    const rawLevel = hero.level ?? Math.max(1, Math.round(hero.challengeRating || 1));
    const clampedLevel = Math.min(20, Math.max(1, rawLevel));
    levelSum += clampedLevel;
    const [low, mod, high] = LEVEL_XP_BUDGETS[clampedLevel];
    lowBudget += low;
    moderateBudget += mod;
    highBudget += high;
  }

  const totalEnemyXp = enemyCreatures.reduce(
    (sum, enemy) => sum + getXpForChallengeRating(enemy.challengeRating),
    0
  );

  let tier: EncounterDifficultyTier = 'Trivial';
  if (totalEnemyXp > highBudget * 1.25) {
    tier = 'Deadly';
  } else if (totalEnemyXp >= highBudget) {
    tier = 'High';
  } else if (totalEnemyXp >= moderateBudget) {
    tier = 'Moderate';
  } else if (totalEnemyXp >= lowBudget) {
    tier = 'Low';
  }

  return {
    partySize: partyCreatures.length,
    averagePartyLevel: Math.round((levelSum / partyCreatures.length) * 10) / 10,
    enemyCount: enemyCreatures.length,
    totalEnemyXp,
    lowBudget,
    moderateBudget,
    highBudget,
    tier,
  };
}
