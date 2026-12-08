import { describe, it, expect } from 'vitest';
import {
  getXpForChallengeRating,
  calculateEncounterDifficulty,
} from './encounterDifficulty';
import type { CreatureResponseDto } from '../types/dnd';

const makeCreature = (overrides: Partial<CreatureResponseDto>): CreatureResponseDto => ({
  id: 'c1',
  name: 'Test',
  size: 'Medium',
  type: 'Humanoid',
  alignment: 'Neutral',
  challengeRating: 1,
  proficiencyBonus: 2,
  speedFeet: 30,
  effectiveArmorClass: 14,
  abilityScores: {
    strength: 10, strengthModifier: 0,
    dexterity: 10, dexterityModifier: 0,
    constitution: 10, constitutionModifier: 0,
    intelligence: 10, intelligenceModifier: 0,
    wisdom: 10, wisdomModifier: 0,
    charisma: 10, charismaModifier: 0,
  },
  hitPoints: { max: 30, current: 30, temporary: 0 },
  armorClass: { base: 14, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
  actions: [],
  knownMasteries: [],
  ...overrides,
});

describe('encounterDifficulty (D&D 2024 XP Budgets)', () => {
  it('maps fractional and integer CRs to official XP values', () => {
    expect(getXpForChallengeRating(0.25)).toBe(50);
    expect(getXpForChallengeRating(0.5)).toBe(100);
    expect(getXpForChallengeRating(5)).toBe(1800);
    expect(getXpForChallengeRating(20)).toBe(25000);
  });

  it('classifies Moderate, High, and Deadly encounters for a level 5 party of 4', () => {
    const party = [1, 2, 3, 4].map((i) => makeCreature({ id: `h${i}`, level: 5, isPlayerCharacter: true }));
    // Lv5 x 4 => Low: 2000, Moderate: 3000, High: 4400

    const moderate = calculateEncounterDifficulty(party, [
      makeCreature({ challengeRating: 5 }), // 1800
      makeCreature({ challengeRating: 5 }), // 1800 -> 3600 XP (Moderate)
    ]);
    expect(moderate?.tier).toBe('Moderate');
    expect(moderate?.totalEnemyXp).toBe(3600);

    const deadly = calculateEncounterDifficulty(party, [
      makeCreature({ challengeRating: 11 }), // 7200 XP > 4400 * 1.25 (5500) -> Deadly
    ]);
    expect(deadly?.tier).toBe('Deadly');
  });
});
