import { describe, expect, it } from 'vitest';
import { PDFDocument } from 'pdf-lib';
import {
  buildHeroTemplateJson,
  exportHeroToJson,
  MAX_HERO_PDF_BYTES,
  parseCharacterImportFile,
  parseCharacterJson,
  parseDndBeyondPdf,
  SPARNAROK_HERO_SCHEMA_V1,
} from './characterImport';
import type { CreatureResponseDto } from '../types/dnd';

describe('characterImport adapters (Sparnarok JSON + D&D Beyond JSON + D&D Beyond PDF)', () => {
  it('parses Sparnarok generic hero JSON v1 template and round-trips exportHeroToJson', () => {
    const templateText = buildHeroTemplateJson();
    const parsed = parseCharacterJson(templateText);

    expect(parsed.errorCode).toBeUndefined();
    expect(parsed.source).toBe('sparnarok-json');
    expect(parsed.hero).toMatchObject({
      name: 'Sir Kaelen',
      level: 5,
      archetype: 'Paladin 2H',
      maxHitPoints: 44,
      armorClass: 18,
      speedFeet: 30,
      strength: 18,
      charisma: 16,
      attackName: 'Espada Larga',
      damageFormula: '1d8+4',
      attackModifierAbility: 'Strength',
    });

    const mockCreature: CreatureResponseDto = {
      id: 'hero-1',
      name: 'Lyra Shadowstep',
      size: 'Medium',
      type: 'Humanoid',
      alignment: 'Heroic',
      challengeRating: 1,
      speedFeet: 35,
      proficiencyBonus: 3,
      effectiveArmorClass: 16,
      isPlayerCharacter: true,
      level: 6,
      archetype: 'Rogue Sneak Attack',
      expectedDpr: 22.5,
      abilityScores: {
        strength: 10,
        strengthModifier: 0,
        dexterity: 18,
        dexterityModifier: 4,
        constitution: 14,
        constitutionModifier: 2,
        intelligence: 12,
        intelligenceModifier: 1,
        wisdom: 12,
        wisdomModifier: 1,
        charisma: 14,
        charismaModifier: 2,
      },
      hitPoints: { max: 45, current: 45, temporary: 0 },
      armorClass: { base: 16, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
      actions: [
        {
          id: 'act-1',
          creatureId: 'hero-1',
          name: 'Rapier',
          type: 'Action',
          description: 'Finesse thrust',
          isAttack: true,
          attackBonus: 7,
          reachOrRangeFeet: 5,
          damageFormula: '1d8+4',
          damageType: 'Piercing',
          attackModifierAbility: 'Dexterity',
          associatedMasteryId: null,
        },
      ],
      knownMasteries: [],
    };

    const exported = exportHeroToJson(mockCreature);
    expect(exported).toContain(SPARNAROK_HERO_SCHEMA_V1);

    const reimported = parseCharacterJson(exported);
    expect(reimported.hero).toMatchObject({
      name: 'Lyra Shadowstep',
      level: 6,
      archetype: 'Rogue Sneak Attack',
      maxHitPoints: 45,
      armorClass: 16,
      speedFeet: 35,
      dexterity: 18,
      expectedDpr: 22.5,
      attackName: 'Rapier',
      damageFormula: '1d8+4',
      attackModifierAbility: 'Dexterity',
    });
  });

  it('parses D&D Beyond JSON with multiclass levels, bonusStats, equipped armor/shield, and emits verification warning', () => {
    const ddbPayload = {
      data: {
        name: 'Thorin Oakenshield',
        baseHitPoints: 42,
        bonusHitPoints: 5,
        overrideHitPoints: null,
        stats: [
          { id: 1, value: 16 },
          { id: 2, value: 12 },
          { id: 3, value: 14 },
          { id: 4, value: 10 },
          { id: 5, value: 12 },
          { id: 6, value: 14 },
        ],
        bonusStats: [{ id: 1, value: 2 }],
        overrideStats: [],
        classes: [
          { level: 4, definition: { name: 'Paladin' } },
          { level: 2, definition: { name: 'Fighter' } },
        ],
        race: { weightSpeeds: { normal: { walk: 25 } } },
        inventory: [
          {
            equipped: true,
            definition: { name: 'Plate', filterType: 'Armor', armorTypeId: 3, armorClass: 18 },
          },
          {
            equipped: true,
            definition: { name: 'Shield', filterType: 'Armor', type: 'Shield', armorTypeId: 4, armorClass: 2 },
          },
          {
            equipped: true,
            definition: { name: 'Warhammer', filterType: 'Weapon', damage: { diceString: '1d8' } },
          },
        ],
      },
    };

    const result = parseCharacterJson(JSON.stringify(ddbPayload));
    expect(result.errorCode).toBeUndefined();
    expect(result.source).toBe('dndbeyond-json');
    expect(result.warnings).toContain('dndbeyond_verify_bonuses');
    expect(result.hero).toMatchObject({
      name: 'Thorin Oakenshield',
      level: 6,
      archetype: 'Paladin 2H',
      strength: 18,
      armorClass: 20,
      maxHitPoints: 42 + 5 + 2 * 6,
      speedFeet: 25,
      attackName: 'Warhammer',
      damageFormula: '1d8',
    });
  });

  it('parses a D&D Beyond-style PDF with AcroForm fields and rejects PDFs without form fields', async () => {
    const pdfDoc = await PDFDocument.create();
    const page = pdfDoc.addPage([600, 800]);
    const form = pdfDoc.getForm();

    const addField = (name: string, value: string, y: number) => {
      const f = form.createTextField(name);
      f.setText(value);
      f.addToPage(page, { x: 20, y, width: 120, height: 18 });
    };

    addField('CharacterName', 'Elara Swiftbow', 740);
    addField('ClassLevel', 'Ranger 7', 710);
    addField('AC', '17', 680);
    addField('MaxHP', '62', 650);
    addField('STR', '12', 620);
    addField('DEX', '18', 590);
    addField('CON', '14', 560);
    addField('INT', '11', 530);
    addField('WIS', '16', 500);
    addField('CHA', '10', 470);
    addField('Speed', '35 ft.', 440);
    addField('Wpn Name', 'Longbow', 410);
    addField('Wpn1 Damage', '1d8+4 piercing', 380);

    const bytes = await pdfDoc.save();
    const parsed = await parseDndBeyondPdf(bytes);

    expect(parsed.errorCode).toBeUndefined();
    expect(parsed.source).toBe('dndbeyond-pdf');
    expect(parsed.hero).toMatchObject({
      name: 'Elara Swiftbow',
      level: 7,
      archetype: 'Ranger Ranged',
      armorClass: 17,
      maxHitPoints: 62,
      dexterity: 18,
      wisdom: 16,
      speedFeet: 35,
      attackName: 'Longbow',
      damageFormula: '1d8+4',
      attackModifierAbility: 'Dexterity',
    });

    // Empty PDF without AcroForm fields -> PDF_NO_FORM_FIELDS
    const emptyPdf = await PDFDocument.create();
    emptyPdf.addPage([400, 400]);
    const emptyBytes = await emptyPdf.save();
    const emptyRes = await parseDndBeyondPdf(emptyBytes);
    expect(emptyRes.hero).toBeNull();
    expect(emptyRes.errorCode).toBe('PDF_NO_FORM_FIELDS');
  });

  it('rejects oversized files and invalid JSON safely', async () => {
    const oversizedFile = {
      name: 'huge-sheet.pdf',
      type: 'application/pdf',
      size: MAX_HERO_PDF_BYTES + 1,
    } as unknown as File;

    const sizeRes = await parseCharacterImportFile(oversizedFile);
    expect(sizeRes.hero).toBeNull();
    expect(sizeRes.errorCode).toBe('FILE_TOO_LARGE');

    const invalidJsonRes = parseCharacterJson('{ invalid json');
    expect(invalidJsonRes.hero).toBeNull();
    expect(invalidJsonRes.errorCode).toBe('INVALID_JSON');
  });
});
