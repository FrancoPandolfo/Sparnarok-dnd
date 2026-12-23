import type {
  AbilityScoreType,
  CharacterSheetProfileDto,
  CreateCustomHeroRequestDto,
  CreatureResponseDto,
} from '../types/dnd';

export const MAX_HERO_PDF_BYTES = 5 * 1024 * 1024; // 5 MB
export const MAX_HERO_JSON_BYTES = 1 * 1024 * 1024; // 1 MB
export const SPARNAROK_HERO_SCHEMA_V1 = 'sparnarok-hero-v1';

export type CharacterImportSource = 'sparnarok-json' | 'dndbeyond-json' | 'dndbeyond-pdf';

export type CharacterImportErrorCode =
  | 'FILE_TOO_LARGE'
  | 'UNSUPPORTED_FORMAT'
  | 'INVALID_JSON'
  | 'MISSING_CHARACTER_NAME'
  | 'PDF_NO_FORM_FIELDS'
  | 'PDF_PARSE_ERROR';

export interface CharacterImportResult {
  hero: CreateCustomHeroRequestDto | null;
  source?: CharacterImportSource;
  warnings: string[];
  errorCode?: CharacterImportErrorCode;
  errorDetail?: string;
}

export interface SparnarokHeroExportV1 {
  schema: typeof SPARNAROK_HERO_SCHEMA_V1;
  exportedAt: string;
  hero: {
    name: string;
    level: number;
    archetype?: string;
    maxHitPoints: number;
    armorClass: number;
    speedFeet: number;
    abilityScores: {
      strength: number;
      dexterity: number;
      constitution: number;
      intelligence: number;
      wisdom: number;
      charisma: number;
    };
    expectedDpr?: number | null;
    primaryAttack?: {
      name: string;
      damageFormula: string;
      modifierAbility: AbilityScoreType;
    };
    characterSheet?: CharacterSheetProfileDto;
  };
}

const VALID_ARCHETYPES = [
  'Fighter 2H',
  'Ranger Ranged',
  'Paladin 2H',
  'Barbarian 2H',
  'Rogue Sneak Attack',
  'Warlock Eldritch Blast',
] as const;

const clamp = (val: number, min: number, max: number, fallback: number): number => {
  if (!Number.isFinite(val)) return fallback;
  return Math.min(max, Math.max(min, Math.round(val)));
};

const parseFirstInt = (raw: unknown): number | null => {
  if (typeof raw === 'number' && Number.isFinite(raw)) return Math.round(raw);
  if (typeof raw !== 'string') return null;
  const m = raw.match(/-?\d+/);
  return m ? Number.parseInt(m[0], 10) : null;
};

const inferArchetypeFromClassText = (classText: string): string => {
  const lower = classText.toLowerCase();
  if (lower.includes('paladin') || lower.includes('paladín')) return 'Paladin 2H';
  if (lower.includes('barbarian') || lower.includes('bárbaro') || lower.includes('barbaro')) return 'Barbarian 2H';
  if (lower.includes('rogue') || lower.includes('pícaro') || lower.includes('picaro')) return 'Rogue Sneak Attack';
  if (lower.includes('ranger') || lower.includes('explorador')) return 'Ranger Ranged';
  if (
    lower.includes('warlock') ||
    lower.includes('brujo') ||
    lower.includes('wizard') ||
    lower.includes('mago') ||
    lower.includes('sorcerer') ||
    lower.includes('hechicero')
  ) {
    return 'Warlock Eldritch Blast';
  }
  return 'Fighter 2H';
};

const inferAttackAbility = (archetype?: string): AbilityScoreType => {
  if (archetype === 'Ranger Ranged' || archetype === 'Rogue Sneak Attack') return 'Dexterity';
  if (archetype === 'Warlock Eldritch Blast') return 'Charisma';
  return 'Strength';
};

const normalizeAbility = (raw: unknown, fallback: AbilityScoreType): AbilityScoreType => {
  if (typeof raw !== 'string') return fallback;
  const map: Record<string, AbilityScoreType> = {
    str: 'Strength',
    strength: 'Strength',
    dex: 'Dexterity',
    dexterity: 'Dexterity',
    con: 'Constitution',
    constitution: 'Constitution',
    int: 'Intelligence',
    intelligence: 'Intelligence',
    wis: 'Wisdom',
    wisdom: 'Wisdom',
    cha: 'Charisma',
    charisma: 'Charisma',
  };
  return map[raw.trim().toLowerCase()] ?? fallback;
};

const normalizeArchetype = (raw: unknown): string => {
  if (typeof raw !== 'string' || !raw.trim()) return 'Fighter 2H';
  const trimmed = raw.trim();
  const exact = VALID_ARCHETYPES.find((a) => a.toLowerCase() === trimmed.toLowerCase());
  return exact ?? inferArchetypeFromClassText(trimmed);
};

/**
 * Serializa un payload de formulario/creación de héroe en el estándar genérico JSON v1.
 */
export function exportHeroRequestToJson(hero: CreateCustomHeroRequestDto): string {
  const payload: SparnarokHeroExportV1 = {
    schema: SPARNAROK_HERO_SCHEMA_V1,
    exportedAt: new Date().toISOString(),
    hero: {
      name: hero.name,
      level: hero.level ?? 1,
      archetype: hero.archetype ?? 'Fighter 2H',
      maxHitPoints: hero.maxHitPoints,
      armorClass: hero.armorClass,
      speedFeet: hero.speedFeet ?? 30,
      abilityScores: {
        strength: hero.strength ?? 10,
        dexterity: hero.dexterity ?? 10,
        constitution: hero.constitution ?? 10,
        intelligence: hero.intelligence ?? 10,
        wisdom: hero.wisdom ?? 10,
        charisma: hero.charisma ?? 10,
      },
      expectedDpr: typeof hero.expectedDpr === 'number' ? hero.expectedDpr : null,
      primaryAttack: {
        name: hero.attackName || 'Ataque Principal',
        damageFormula: hero.damageFormula || '1d8',
        modifierAbility: hero.attackModifierAbility || inferAttackAbility(hero.archetype),
      },
      ...(hero.characterSheet ? { characterSheet: hero.characterSheet } : {}),
    },
  };
  return JSON.stringify(payload, null, 2);
}

/**
 * Serializa un héroe existente de Sparnarok en el estándar genérico JSON v1.
 */
export function exportHeroToJson(creature: CreatureResponseDto): string {
  const firstAttack = creature.actions?.find((a) => a.isAttack) ?? creature.actions?.[0];
  return exportHeroRequestToJson({
    name: creature.name,
    level: creature.level ?? 1,
    archetype: creature.archetype ?? 'Fighter 2H',
    maxHitPoints: creature.hitPoints.max,
    armorClass: creature.effectiveArmorClass,
    speedFeet: creature.speedFeet ?? 30,
    strength: creature.abilityScores.strength,
    dexterity: creature.abilityScores.dexterity,
    constitution: creature.abilityScores.constitution,
    intelligence: creature.abilityScores.intelligence,
    wisdom: creature.abilityScores.wisdom,
    charisma: creature.abilityScores.charisma,
    expectedDpr: typeof creature.expectedDpr === 'number' ? creature.expectedDpr : undefined,
    attackName: firstAttack?.name || 'Ataque Principal',
    damageFormula: firstAttack?.damageFormula || '1d8',
    attackModifierAbility:
      firstAttack?.attackModifierAbility || inferAttackAbility(creature.archetype ?? undefined),
    characterSheet: creature.characterSheet ?? undefined,
  });
}

/**
 * Genera una plantilla JSON v1 completa (D&D 5e 2024) lista para descargar y ver el formato esperado.
 */
export function buildHeroTemplateJson(): string {
  const template: SparnarokHeroExportV1 = {
    schema: SPARNAROK_HERO_SCHEMA_V1,
    exportedAt: new Date().toISOString(),
    hero: {
      name: 'Sir Kaelen',
      level: 5,
      archetype: 'Paladin 2H',
      maxHitPoints: 44,
      armorClass: 18,
      speedFeet: 30,
      abilityScores: {
        strength: 18,
        dexterity: 10,
        constitution: 14,
        intelligence: 10,
        wisdom: 12,
        charisma: 16,
      },
      expectedDpr: null,
      primaryAttack: {
        name: 'Espada Larga',
        damageFormula: '1d8+4',
        modifierAbility: 'Strength',
      },
      characterSheet: {
        characterClass: 'Paladin',
        subclass: 'Oath of Devotion',
        species: 'Human',
        background: 'Soldier',
        alignment: 'Lawful Good',
        hitDice: '5d10',
        initiativeBonus: 0,
        passivePerception: 14,
        savingThrowProficiencies: ['Wisdom', 'Charisma'],
        skillProficiencies: ['Athletics', 'Insight', 'Intimidation', 'Perception'],
        weaponMasteries: ['Sap', 'Topple'],
        languages: 'Common, Celestial, Dwarvish',
        senses: 'Normal vision (Passive Perception 14)',
        equipmentNotes: 'Chain Mail, Shield, Longsword +1, Holy Symbol, Explorer Pack, 2x Potion of Healing',
        featuresAndTraits: 'Lay on Hands (25 HP), Divine Smite, Extra Attack, Sacred Weapon (Channel Divinity)',
        spellsNotes: 'Prepared: Bless, Cure Wounds, Shield of Faith, Aid, Lesser Restoration, Find Steed',
        backstoryNotes: 'Sworn protector of the Silver Bastion, seeking the lost relic of Dawn.',
      },
    },
  };
  return JSON.stringify(template, null, 2);
}

/**
 * Descarga un archivo JSON en el navegador.
 */
export function downloadHeroJsonFile(filename: string, jsonContent: string): void {
  const blob = new Blob([jsonContent], { type: 'application/json;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  link.click();
  URL.revokeObjectURL(url);
}

/**
 * Detecta y normaliza tanto el JSON genérico de Sparnarok (v1) como el JSON de personaje de D&D Beyond.
 */
export function parseCharacterJson(rawText: string): CharacterImportResult {
  let parsed: unknown;
  try {
    parsed = JSON.parse(rawText);
  } catch (err: unknown) {
    return {
      hero: null,
      warnings: [],
      errorCode: 'INVALID_JSON',
      errorDetail: err instanceof Error ? err.message : 'Invalid JSON',
    };
  }

  if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
    return { hero: null, warnings: [], errorCode: 'INVALID_JSON' };
  }

  const root = parsed as Record<string, unknown>;

  // 1. Formato D&D Beyond JSON ({ data: { stats, classes, baseHitPoints, ... } } o raíz directa)
  const ddbCandidate =
    root.data && typeof root.data === 'object' && !Array.isArray(root.data)
      ? (root.data as Record<string, unknown>)
      : root;

  if (Array.isArray(ddbCandidate.stats) && Array.isArray(ddbCandidate.classes)) {
    return parseDndBeyondJsonObject(ddbCandidate);
  }

  // 2. Formato genérico Sparnarok Hero v1 ({ schema: 'sparnarok-hero-v1', hero: { ... } } o plano)
  const heroObj =
    root.hero && typeof root.hero === 'object' && !Array.isArray(root.hero)
      ? (root.hero as Record<string, unknown>)
      : root;

  const name = typeof heroObj.name === 'string' ? heroObj.name.trim() : '';
  if (!name) {
    return { hero: null, warnings: [], errorCode: 'MISSING_CHARACTER_NAME' };
  }

  const scores =
    heroObj.abilityScores && typeof heroObj.abilityScores === 'object'
      ? (heroObj.abilityScores as Record<string, unknown>)
      : heroObj;
  const attack =
    heroObj.primaryAttack && typeof heroObj.primaryAttack === 'object'
      ? (heroObj.primaryAttack as Record<string, unknown>)
      : heroObj;

  const archetype = normalizeArchetype(heroObj.archetype);
  const level = clamp(parseFirstInt(heroObj.level) ?? 1, 1, 20, 1);
  const maxHitPoints = clamp(
    parseFirstInt(heroObj.maxHitPoints ?? (heroObj.hitPoints as Record<string, unknown> | undefined)?.max) ?? 30,
    1,
    1000,
    30
  );
  const armorClass = clamp(
    parseFirstInt(heroObj.armorClass ?? heroObj.effectiveArmorClass ?? heroObj.armorClassBase) ?? 15,
    1,
    40,
    15
  );
  const speedFeet = clamp(parseFirstInt(heroObj.speedFeet ?? heroObj.speed) ?? 30, 0, 120, 30);

  const expectedDprRaw =
    typeof heroObj.expectedDpr === 'number' && Number.isFinite(heroObj.expectedDpr) && heroObj.expectedDpr >= 0
      ? heroObj.expectedDpr
      : undefined;

  const attackName =
    typeof (attack.name ?? heroObj.attackName) === 'string' && String(attack.name ?? heroObj.attackName).trim()
      ? String(attack.name ?? heroObj.attackName).trim()
      : 'Ataque Principal';
  const damageFormula =
    typeof (attack.damageFormula ?? heroObj.damageFormula) === 'string' &&
    String(attack.damageFormula ?? heroObj.damageFormula).trim()
      ? String(attack.damageFormula ?? heroObj.damageFormula).trim()
      : '1d8';
  const attackModifierAbility = normalizeAbility(
    attack.modifierAbility ?? heroObj.attackModifierAbility,
    inferAttackAbility(archetype)
  );

  const rawSheet =
    heroObj.characterSheet && typeof heroObj.characterSheet === 'object' && !Array.isArray(heroObj.characterSheet)
      ? (heroObj.characterSheet as Record<string, unknown>)
      : null;

  const toOptStr = (v: unknown): string | undefined =>
    typeof v === 'string' && v.trim() ? v.trim() : undefined;
  const toOptStrList = (v: unknown): string[] | undefined =>
    Array.isArray(v)
      ? v.filter((x): x is string => typeof x === 'string' && x.trim().length > 0).map((x) => x.trim())
      : undefined;

  const characterSheet: CharacterSheetProfileDto | undefined = rawSheet
    ? {
        characterClass: toOptStr(rawSheet.characterClass),
        subclass: toOptStr(rawSheet.subclass),
        species: toOptStr(rawSheet.species),
        background: toOptStr(rawSheet.background),
        alignment: toOptStr(rawSheet.alignment),
        hitDice: toOptStr(rawSheet.hitDice),
        initiativeBonus: parseFirstInt(rawSheet.initiativeBonus) ?? undefined,
        passivePerception: parseFirstInt(rawSheet.passivePerception) ?? undefined,
        savingThrowProficiencies: toOptStrList(rawSheet.savingThrowProficiencies),
        skillProficiencies: toOptStrList(rawSheet.skillProficiencies),
        weaponMasteries: toOptStrList(rawSheet.weaponMasteries),
        languages: toOptStr(rawSheet.languages),
        senses: toOptStr(rawSheet.senses),
        equipmentNotes: toOptStr(rawSheet.equipmentNotes),
        featuresAndTraits: toOptStr(rawSheet.featuresAndTraits),
        spellsNotes: toOptStr(rawSheet.spellsNotes),
        backstoryNotes: toOptStr(rawSheet.backstoryNotes),
      }
    : undefined;

  return {
    source: 'sparnarok-json',
    warnings: [],
    hero: {
      name,
      maxHitPoints,
      armorClass,
      level,
      archetype,
      expectedDpr: expectedDprRaw,
      strength: clamp(parseFirstInt(scores.strength ?? scores.str) ?? 10, 1, 30, 10),
      dexterity: clamp(parseFirstInt(scores.dexterity ?? scores.dex) ?? 10, 1, 30, 10),
      constitution: clamp(parseFirstInt(scores.constitution ?? scores.con) ?? 10, 1, 30, 10),
      intelligence: clamp(parseFirstInt(scores.intelligence ?? scores.int) ?? 10, 1, 30, 10),
      wisdom: clamp(parseFirstInt(scores.wisdom ?? scores.wis) ?? 10, 1, 30, 10),
      charisma: clamp(parseFirstInt(scores.charisma ?? scores.cha) ?? 10, 1, 30, 10),
      speedFeet,
      attackName,
      damageFormula,
      attackModifierAbility,
      ...(characterSheet ? { characterSheet } : {}),
    },
  };
}

function parseDndBeyondJsonObject(data: Record<string, unknown>): CharacterImportResult {
  const warnings: string[] = [];
  const name = typeof data.name === 'string' ? data.name.trim() : '';
  if (!name) {
    return { hero: null, warnings, errorCode: 'MISSING_CHARACTER_NAME' };
  }

  const statById = (arr: unknown, id: number): number | null => {
    if (!Array.isArray(arr)) return null;
    const found = arr.find((s) => s && typeof s === 'object' && (s as Record<string, unknown>).id === id) as
      | Record<string, unknown>
      | undefined;
    return found && typeof found.value === 'number' && Number.isFinite(found.value) ? found.value : null;
  };

  const resolveScore = (id: number): number => {
    const overrideVal = statById(data.overrideStats, id);
    if (overrideVal !== null) return clamp(overrideVal, 1, 30, 10);
    const baseVal = statById(data.stats, id) ?? 10;
    const bonusVal = statById(data.bonusStats, id) ?? 0;
    return clamp(baseVal + bonusVal, 1, 30, 10);
  };

  // D&D Beyond stat IDs: 1=STR, 2=DEX, 3=CON, 4=INT, 5=WIS, 6=CHA
  const strength = resolveScore(1);
  const dexterity = resolveScore(2);
  const constitution = resolveScore(3);
  const intelligence = resolveScore(4);
  const wisdom = resolveScore(5);
  const charisma = resolveScore(6);

  const classes = Array.isArray(data.classes) ? data.classes : [];
  let totalLevel = 0;
  const classNames: string[] = [];
  for (const cls of classes) {
    if (cls && typeof cls === 'object') {
      const c = cls as Record<string, unknown>;
      if (typeof c.level === 'number' && Number.isFinite(c.level)) {
        totalLevel += c.level;
      }
      const def = c.definition as Record<string, unknown> | undefined;
      if (def && typeof def.name === 'string') {
        classNames.push(def.name);
      }
    }
  }
  const level = clamp(totalLevel || 1, 1, 20, 1);
  const archetype = inferArchetypeFromClassText(classNames.join(' '));

  const conMod = Math.floor((constitution - 10) / 2);
  const overrideHp = parseFirstInt(data.overrideHitPoints);
  const baseHp = parseFirstInt(data.baseHitPoints) ?? 10;
  const bonusHp = parseFirstInt(data.bonusHitPoints) ?? 0;
  const maxHitPoints = clamp(
    overrideHp ?? baseHp + bonusHp + conMod * level,
    1,
    1000,
    30
  );

  // CA estimada desde inventario equipado o fallback 10 + DEX
  const dexMod = Math.floor((dexterity - 10) / 2);
  let armorClass = clamp(10 + dexMod, 1, 40, 12);
  let attackName = 'Ataque Principal';
  let damageFormula = '1d8';

  if (Array.isArray(data.inventory)) {
    let bestArmorAc: number | null = null;
    let shieldBonus = 0;
    for (const inv of data.inventory) {
      if (!inv || typeof inv !== 'object') continue;
      const item = inv as Record<string, unknown>;
      if (!item.equipped) continue;
      const def = item.definition as Record<string, unknown> | undefined;
      if (!def) continue;

      if (typeof def.armorClass === 'number') {
        const filterType = String(def.filterType ?? '').toLowerCase();
        const typeStr = String(def.type ?? '').toLowerCase();
        if (typeStr.includes('shield') || def.armorTypeId === 4) {
          shieldBonus = Math.max(shieldBonus, def.armorClass);
        } else if (filterType === 'armor' || def.armorClass >= 10) {
          const armorTypeId = def.armorTypeId;
          const appliedDex = armorTypeId === 3 ? 0 : armorTypeId === 2 ? Math.min(2, dexMod) : dexMod;
          bestArmorAc = Math.max(bestArmorAc ?? 0, def.armorClass + appliedDex);
        }
      }

      if (
        attackName === 'Ataque Principal' &&
        String(def.filterType ?? '').toLowerCase() === 'weapon' &&
        typeof def.name === 'string'
      ) {
        attackName = def.name.trim();
        const dmg = def.damage as Record<string, unknown> | undefined;
        if (dmg && typeof dmg.diceString === 'string' && dmg.diceString.trim()) {
          damageFormula = dmg.diceString.trim();
        }
      }
    }
    if (bestArmorAc !== null) {
      armorClass = clamp(bestArmorAc + shieldBonus, 1, 40, 15);
    } else if (shieldBonus > 0) {
      armorClass = clamp(10 + dexMod + shieldBonus, 1, 40, 14);
    }
  }

  const race = data.race as Record<string, unknown> | undefined;
  const weightSpeeds = race?.weightSpeeds as Record<string, unknown> | undefined;
  const normalSpeeds = weightSpeeds?.normal as Record<string, unknown> | undefined;
  const speedFeet = clamp(parseFirstInt(normalSpeeds?.walk) ?? 30, 0, 120, 30);

  warnings.push('dndbeyond_verify_bonuses');

  return {
    source: 'dndbeyond-json',
    warnings,
    hero: {
      name,
      maxHitPoints,
      armorClass,
      level,
      archetype,
      strength,
      dexterity,
      constitution,
      intelligence,
      wisdom,
      charisma,
      speedFeet,
      attackName,
      damageFormula,
      attackModifierAbility: inferAttackAbility(archetype),
    },
  };
}

/**
 * Extrae los campos AcroForm de una hoja de personaje PDF oficial de D&D Beyond.
 */
export async function parseDndBeyondPdf(bytes: ArrayBuffer | Uint8Array): Promise<CharacterImportResult> {
  try {
    const { PDFDocument } = await import('pdf-lib');
    const pdfDoc = await PDFDocument.load(bytes, { ignoreEncryption: true });
    const form = pdfDoc.getForm();
    const fields = form.getFields();

    if (fields.length === 0) {
      return { hero: null, warnings: [], errorCode: 'PDF_NO_FORM_FIELDS' };
    }

    const fieldMap = new Map<string, string>();
    for (const field of fields) {
      const key = field.getName().trim().toLowerCase();
      try {
        const asText = form.getTextField(field.getName());
        const val = asText.getText();
        if (val && val.trim()) {
          fieldMap.set(key, val.trim());
        }
      } catch {
        // Ignorar checkboxes, dropdowns o botones no textuales del PDF
      }
    }

    const pick = (...aliases: string[]): string | undefined => {
      for (const alias of aliases) {
        const direct = fieldMap.get(alias.toLowerCase());
        if (direct) return direct;
      }
      return undefined;
    };

    const name = pick('charactername', 'character name', 'charactername 2', 'name');
    if (!name) {
      return { hero: null, warnings: [], errorCode: 'PDF_NO_FORM_FIELDS' };
    }

    const classLevelText = pick('classlevel', 'class & level', 'classlevel 2') ?? '';
    const levelMatches = classLevelText.match(/\d+/g);
    const summedLevel = levelMatches
      ? levelMatches.reduce((acc, n) => acc + Number.parseInt(n, 10), 0)
      : 1;
    const level = clamp(summedLevel || 1, 1, 20, 1);
    const archetype = inferArchetypeFromClassText(classLevelText);

    const parseAbilityField = (primary: string[], fallback: number): number => {
      const raw = pick(...primary);
      const val = parseFirstInt(raw);
      if (val === null) return fallback;
      // Si el PDF devolvió un score 1..30 válido lo usamos directo
      return clamp(val, 1, 30, fallback);
    };

    const strength = parseAbilityField(['str', 'strength', 'strscore'], 10);
    const dexterity = parseAbilityField(['dex', 'dexterity', 'dexscore'], 10);
    const constitution = parseAbilityField(['con', 'constitution', 'conscore'], 10);
    const intelligence = parseAbilityField(['int', 'intelligence', 'intscore'], 10);
    const wisdom = parseAbilityField(['wis', 'wisdom', 'wisscore'], 10);
    const charisma = parseAbilityField(['cha', 'charisma', 'chascore'], 10);

    const armorClass = clamp(parseFirstInt(pick('ac', 'armorclass', 'armor class')) ?? 15, 1, 40, 15);
    const maxHitPoints = clamp(
      parseFirstInt(pick('maxhp', 'hpmax', 'max hp', 'hitpointmax', 'hit point maximum')) ?? 30,
      1,
      1000,
      30
    );
    const speedFeet = clamp(parseFirstInt(pick('speed', 'walkingspeed')) ?? 30, 0, 120, 30);

    const attackName = pick('wpn name', 'wpn name 1', 'weapon1', 'attack1') ?? 'Ataque Principal';
    const rawDmg = pick('wpn1 damage', 'wpn1 damage ', 'wpn damage 1', 'damage1') ?? '1d8';
    const diceMatch = rawDmg.match(/\d+d\d+(?:\s*[+-]\s*\d+)?/i);
    const damageFormula = diceMatch ? diceMatch[0].replace(/\s+/g, '') : '1d8';

    return {
      source: 'dndbeyond-pdf',
      warnings: [],
      hero: {
        name,
        maxHitPoints,
        armorClass,
        level,
        archetype,
        strength,
        dexterity,
        constitution,
        intelligence,
        wisdom,
        charisma,
        speedFeet,
        attackName,
        damageFormula,
        attackModifierAbility: inferAttackAbility(archetype),
      },
    };
  } catch (err: unknown) {
    return {
      hero: null,
      warnings: [],
      errorCode: 'PDF_PARSE_ERROR',
      errorDetail: err instanceof Error ? err.message : 'PDF parse failure',
    };
  }
}

/**
 * Punto de entrada único para importar un archivo de personaje (.pdf de D&D Beyond o .json genérico/D&D Beyond).
 */
export async function parseCharacterImportFile(file: File): Promise<CharacterImportResult> {
  const lowerName = file.name.toLowerCase();
  const isPdf = lowerName.endsWith('.pdf') || file.type === 'application/pdf';
  const isJson = lowerName.endsWith('.json') || file.type === 'application/json';

  if (!isPdf && !isJson) {
    return { hero: null, warnings: [], errorCode: 'UNSUPPORTED_FORMAT' };
  }

  const maxBytes = isPdf ? MAX_HERO_PDF_BYTES : MAX_HERO_JSON_BYTES;
  if (file.size > maxBytes) {
    return { hero: null, warnings: [], errorCode: 'FILE_TOO_LARGE' };
  }

  try {
    if (isPdf) {
      const buffer = await file.arrayBuffer();
      return await parseDndBeyondPdf(buffer);
    }

    const text = await file.text();
    return parseCharacterJson(text);
  } catch (err: unknown) {
    return {
      hero: null,
      warnings: [],
      errorCode: isPdf ? 'PDF_PARSE_ERROR' : 'INVALID_JSON',
      errorDetail: err instanceof Error ? err.message : 'File read error',
    };
  }
}
