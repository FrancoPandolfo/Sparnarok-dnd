import { describe, it, expect } from 'vitest';
import { DND_2024_CLASSES, DND_2024_SPECIES, DND_2024_BACKGROUNDS } from '../data/dnd2024CharacterCatalog';
import { buildHeroTemplateJson, parseCharacterJson } from './characterImport';
import { buildHeroSheetPdfBytes } from './heroPdfExport';

describe('D&D 5e 2024 Character Catalog, Template & PDF Export Suite', () => {
  it('contains all 12 official 2024 base classes and 48 official subclasses (4 per class)', () => {
    expect(DND_2024_CLASSES).toHaveLength(12);
    const totalSubclasses = DND_2024_CLASSES.reduce((sum, cls) => sum + cls.subclasses.length, 0);
    expect(totalSubclasses).toBe(48);
    expect(DND_2024_SPECIES).toHaveLength(10);
    expect(DND_2024_BACKGROUNDS).toHaveLength(16);
  });

  it('sample JSON template round-trips through parseCharacterJson preserving full characterSheet', () => {
    const templateJson = buildHeroTemplateJson();
    const parsed = parseCharacterJson(templateJson);

    expect(parsed.errorCode).toBeUndefined();
    expect(parsed.hero).not.toBeNull();
    expect(parsed.hero!.name).toBe('Sir Kaelen');
    expect(parsed.hero!.characterSheet?.characterClass).toBe('Paladin');
    expect(parsed.hero!.characterSheet?.subclass).toBe('Oath of Devotion');
    expect(parsed.hero!.characterSheet?.species).toBe('Human');
    expect(parsed.hero!.characterSheet?.weaponMasteries).toEqual(['Sap', 'Topple']);
  });

  it('generates a valid PDF binary with Spanish accents and extended 2024 sheet sections', async () => {
    const bytes = await buildHeroSheetPdfBytes({
      name: 'Álvaro de la Peña',
      maxHitPoints: 48,
      armorClass: 17,
      speedFeet: 30,
      level: 5,
      archetype: 'Fighter 2H',
      strength: 18,
      dexterity: 12,
      constitution: 16,
      intelligence: 10,
      wisdom: 11,
      charisma: 10,
      attackName: 'Espadón +1',
      damageFormula: '2d6+5',
      attackModifierAbility: 'Strength',
      characterSheet: {
        characterClass: 'Fighter',
        subclass: 'Battle Master',
        species: 'Human',
        background: 'Soldier',
        alignment: 'Lawful Good',
        hitDice: '5d10',
        savingThrowProficiencies: ['Strength', 'Constitution'],
        skillProficiencies: ['Athletics', 'Perception'],
        weaponMasteries: ['Graze', 'Topple'],
        languages: 'Común, Enano',
        senses: 'Visión normal',
        equipmentNotes: 'Armadura de placas, Espadón +1 ⚔️',
        featuresAndTraits: 'Acción Súbita, Maniobras de Batalla',
        spellsNotes: '',
        backstoryNotes: 'Veterano de la frontera norte.',
      },
    });

    expect(bytes.byteLength).toBeGreaterThan(500);
    const header = new TextDecoder('latin1').decode(bytes.slice(0, 5));
    expect(header).toBe('%PDF-');
  });
});
