import { describe, it, expect } from 'vitest';
import { parseBestiaryImportJson } from './bestiaryImport';

describe('parseBestiaryImportJson', () => {
  it('parses Sparnarok exported envelope format { creatures: [...] }', () => {
    const json = JSON.stringify({
      exportedAt: '2026-12-10T00:00:00.000Z',
      count: 1,
      creatures: [
        {
          name: 'Shadow Drake',
          size: 'Large',
          type: 'Dragon',
          alignment: 'Chaotic Evil',
          challengeRating: 6,
          speedFeet: 40,
          abilityScores: {
            strength: 18,
            dexterity: 14,
            constitution: 16,
            intelligence: 10,
            wisdom: 12,
            charisma: 15,
          },
          hitPoints: { max: 95, current: 95, temporary: 0 },
          armorClass: {
            base: 16,
            shieldBonus: 0,
            allowsDexterityModifier: false,
            maxDexterityModifier: null,
          },
        },
      ],
    });

    const result = parseBestiaryImportJson(json);
    expect(result.error).toBeUndefined();
    expect(result.skipped).toBe(0);
    expect(result.creatures).toHaveLength(1);
    expect(result.creatures[0]).toMatchObject({
      name: 'Shadow Drake',
      size: 'Large',
      type: 'Dragon',
      challengeRating: 6,
      maxHitPoints: 95,
      armorClassBase: 16,
      strength: 18,
      allowsDexterityModifier: false,
    });
  });

  it('accepts a direct array, normalizes missing fields, and skips invalid items', () => {
    const json = JSON.stringify([
      { name: 'Minimal Goblin', challengeRating: 0.25, maxHitPoints: 7, armorClassBase: 13 },
      { name: '   ' },
      null,
    ]);

    const result = parseBestiaryImportJson(json);
    expect(result.error).toBeUndefined();
    expect(result.skipped).toBe(2);
    expect(result.creatures).toHaveLength(1);
    expect(result.creatures[0]).toMatchObject({
      name: 'Minimal Goblin',
      size: 'Medium',
      type: 'Humanoid',
      alignment: 'Unaligned',
      maxHitPoints: 7,
      armorClassBase: 13,
      strength: 10,
    });
  });

  it('returns an error on invalid JSON or wrong structure', () => {
    expect(parseBestiaryImportJson('{bad json')).toMatchObject({
      creatures: [],
      error: expect.stringContaining('JSON válido'),
    });
    expect(parseBestiaryImportJson(JSON.stringify({ foo: 'bar' }))).toMatchObject({
      creatures: [],
      error: expect.stringContaining('creatures'),
    });
  });
});
