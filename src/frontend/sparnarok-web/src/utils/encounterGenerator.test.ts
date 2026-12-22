import { describe, it, expect } from 'vitest';
import type { CreatureResponseDto } from '../types/dnd';
import { generateBalancedEncounter } from './encounterGenerator';

const makeCreature = (id: string, name: string, cr: number, isHero = false): CreatureResponseDto => ({
  id,
  name,
  size: 'Medium',
  type: isHero ? 'Humanoid' : 'Monstrosity',
  alignment: 'Neutral',
  challengeRating: cr,
  level: isHero ? Math.max(1, Math.round(cr)) : undefined,
  speedFeet: 30,
  proficiencyBonus: 2,
  effectiveArmorClass: 14,
  abilityScores: {
    strength: 14, strengthModifier: 2,
    dexterity: 12, dexterityModifier: 1,
    constitution: 14, constitutionModifier: 2,
    intelligence: 10, intelligenceModifier: 0,
    wisdom: 10, wisdomModifier: 0,
    charisma: 10, charismaModifier: 0,
  },
  hitPoints: { max: 30, current: 30, temporary: 0 },
  armorClass: { base: 14, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
  actions: [],
  knownMasteries: [],
  isPlayerCharacter: isHero,
});

describe('generateBalancedEncounter', () => {
  const party = [
    makeCreature('h1', 'Valeros', 3, true),
    makeCreature('h2', 'Merisiel', 3, true),
  ];

  const monsters = [
    makeCreature('m1', 'Goblin', 0.25),
    makeCreature('m2', 'Orc', 0.5),
    makeCreature('m3', 'Bugbear', 1),
    makeCreature('m4', 'Owlbear', 3),
  ];

  it('returns an error when party or candidate pool is empty', () => {
    expect(generateBalancedEncounter([], monsters, 'Moderate').error).toBeTruthy();
    expect(generateBalancedEncounter(party, [], 'Moderate').error).toBeTruthy();
  });

  it('generates a non-empty monster roster within XP budget for Moderate and Deadly tiers', () => {
    const mod = generateBalancedEncounter(party, monsters, 'Moderate', () => 0.5);
    expect(mod.error).toBeUndefined();
    expect(mod.monsters.length).toBeGreaterThanOrEqual(1);
    expect(mod.monsters.length).toBeLessThanOrEqual(6);
    expect(mod.totalXp).toBeGreaterThan(0);

    const deadly = generateBalancedEncounter(party, monsters, 'Deadly', () => 0.9);
    expect(deadly.error).toBeUndefined();
    expect(deadly.totalXp).toBeGreaterThanOrEqual(mod.totalXp);
  });

  it('filters by creatureType, minCr, maxCr, and respects maxMonsters cap', () => {
    const undead = { ...makeCreature('u1', 'Ghoul', 1), type: 'Undead' as const };
    const wight = { ...makeCreature('u2', 'Wight', 3), type: 'Undead' as const };
    const dragon = { ...makeCreature('d1', 'Young Dragon', 10), type: 'Dragon' as const };

    const res = generateBalancedEncounter(
      party,
      [...monsters, undead, wight, dragon],
      'High',
      () => 0.4,
      { creatureType: 'Undead', minCr: 0.5, maxCr: 4, maxMonsters: 2 }
    );

    expect(res.error).toBeUndefined();
    expect(res.monsters.length).toBeGreaterThanOrEqual(1);
    expect(res.monsters.length).toBeLessThanOrEqual(2);
    expect(res.monsters.every((m) => m.type === 'Undead' && m.challengeRating >= 0.5 && m.challengeRating <= 4)).toBe(true);
  });

  it('returns an error when no monsters match the selected filters', () => {
    const res = generateBalancedEncounter(party, monsters, 'Moderate', () => 0.5, {
      creatureType: 'Celestial',
    });
    expect(res.monsters).toHaveLength(0);
    expect(res.error).toBeTruthy();
  });
});
