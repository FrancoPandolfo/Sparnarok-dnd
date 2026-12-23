import { describe, it, expect } from 'vitest';
import { parseBestiaryImportJson, MAX_BESTIARY_IMPORT_CREATURES } from './bestiaryImport';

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

  it('rejects files exceeding MAX_BESTIARY_IMPORT_CREATURES with MAX_CREATURES_EXCEEDED', () => {
    const oversized = Array.from({ length: MAX_BESTIARY_IMPORT_CREATURES + 1 }, (_, idx) => ({
      name: `Goblin ${idx + 1}`,
    }));

    const result = parseBestiaryImportJson(JSON.stringify(oversized));
    expect(result.creatures).toHaveLength(0);
    expect(result.errorCode).toBe('MAX_CREATURES_EXCEEDED');
    expect(result.error).toContain(String(MAX_BESTIARY_IMPORT_CREATURES));
  });

  it('preserves full actions (Special, Action, LegendaryAction, LairAction), damage defenses, and attacksPerTurn', () => {
    const adultBlackDragon = [
      {
        name: 'Adult Black Dragon',
        size: 'Huge',
        type: 'Dragon',
        alignment: 'chaotic evil',
        challengeRating: 14,
        speedFeet: 40,
        abilityScores: { strength: 23, dexterity: 14, constitution: 21, intelligence: 14, wisdom: 13, charisma: 17 },
        hitPoints: { max: 195, current: 195, temporary: 0 },
        armorClass: { base: 19, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
        damageResistances: [],
        damageVulnerabilities: [],
        damageImmunities: ['Acid'],
        attacksPerTurn: 3,
        actions: [
          {
            name: 'Amphibious',
            description: 'The dragon can breathe air and water.',
            type: 'Special',
            isAttack: false,
            attackModifierAbility: 'Strength',
            reachOrRangeFeet: 0,
            damageFormula: '0',
            damageType: 'Bludgeoning',
          },
          {
            name: 'Bite',
            description: 'Melee Weapon Attack: +11 to hit, reach 10ft.',
            type: 'Action',
            isAttack: true,
            attackModifierAbility: 'Strength',
            reachOrRangeFeet: 10,
            damageFormula: '2d10+6',
            damageType: 'Piercing',
          },
          {
            name: 'Acid Breath (Recharge 5-6)',
            description: 'DC 18 Dexterity saving throw.',
            type: 'Action',
            isAttack: false,
            reachOrRangeFeet: 0,
            damageFormula: '12d8',
            damageType: 'Acid',
          },
          {
            name: 'Wing Attack (Costs 2 Actions)',
            description: 'The dragon beats its wings.',
            type: 'LegendaryAction',
            isAttack: false,
            reachOrRangeFeet: 0,
            damageFormula: '2d6+6',
            damageType: 'Bludgeoning',
          },
          {
            name: 'Lair Actions - Rules',
            description: 'On initiative count 20...',
            type: 'LairAction',
            isAttack: false,
            reachOrRangeFeet: 0,
            damageFormula: '0',
            damageType: 'Piercing',
          },
        ],
      },
    ];

    const result = parseBestiaryImportJson(JSON.stringify(adultBlackDragon));
    expect(result.error).toBeUndefined();
    expect(result.creatures).toHaveLength(1);

    const dragon = result.creatures[0];
    expect(dragon.damageImmunities).toEqual(['Acid']);
    expect(dragon.attacksPerTurn).toBe(3);
    expect(dragon.actions).toHaveLength(5);

    expect(dragon.actions![0]).toMatchObject({
      name: 'Amphibious',
      type: 'Special',
      isAttack: false,
      damageFormula: '',
      damageType: null,
      attackModifierAbility: null,
    });
    expect(dragon.actions![1]).toMatchObject({
      name: 'Bite',
      type: 'Action',
      isAttack: true,
      reachOrRangeFeet: 10,
      damageFormula: '2d10+6',
      damageType: 'Piercing',
      attackModifierAbility: 'Strength',
    });
    expect(dragon.actions![2]).toMatchObject({
      name: 'Acid Breath (Recharge 5-6)',
      damageFormula: '12d8',
      damageType: 'Acid',
    });
    expect(dragon.actions![3].type).toBe('LegendaryAction');
    expect(dragon.actions![4].type).toBe('LairAction');
  });
});
