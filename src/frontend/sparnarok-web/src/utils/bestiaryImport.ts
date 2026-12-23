import type {
  AbilityScoreType,
  ActionType,
  CreateActionRequestDto,
  CreateCreatureRequestDto,
  CreatureSize,
  CreatureType,
  DamageType,
} from '../types/dnd';

const VALID_SIZES: readonly CreatureSize[] = [
  'Tiny',
  'Small',
  'Medium',
  'Large',
  'Huge',
  'Gargantuan',
];

const VALID_TYPES: readonly CreatureType[] = [
  'Aberration',
  'Beast',
  'Celestial',
  'Construct',
  'Dragon',
  'Elemental',
  'Fey',
  'Fiend',
  'Giant',
  'Humanoid',
  'Monstrosity',
  'Ooze',
  'Plant',
  'Undead',
];

const VALID_ACTION_TYPES: readonly ActionType[] = [
  'Action',
  'BonusAction',
  'Reaction',
  'FreeAction',
  'LegendaryAction',
  'LairAction',
  'Special',
];

const VALID_DAMAGE_TYPES: readonly DamageType[] = [
  'Acid',
  'Bludgeoning',
  'Cold',
  'Fire',
  'Force',
  'Lightning',
  'Necrotic',
  'Piercing',
  'Poison',
  'Psychic',
  'Radiant',
  'Slashing',
  'Thunder',
];

const VALID_ABILITIES: readonly AbilityScoreType[] = [
  'Strength',
  'Dexterity',
  'Constitution',
  'Intelligence',
  'Wisdom',
  'Charisma',
];

/** Cantidad máxima de acciones importadas por criatura (protección anti-DoS). */
export const MAX_IMPORTED_ACTIONS_PER_CREATURE = 40;

/** Longitud máxima permitida para la descripción de una acción (soporta bloques OCR). */
export const MAX_IMPORTED_ACTION_DESCRIPTION_LENGTH = 8_000;

/** Tamaño máximo permitido de archivo JSON para importación del Bestiario (5 MB). */
export const MAX_BESTIARY_IMPORT_FILE_BYTES = 5 * 1024 * 1024;

/** Cantidad máxima de criaturas permitidas por archivo JSON importado. */
export const MAX_BESTIARY_IMPORT_CREATURES = 2_000;

/** Cantidad de criaturas enviadas por cada lote contra POST /api/v1/creatures/bulk. */
export const BESTIARY_IMPORT_CHUNK_SIZE = 100;

export interface BestiaryImportResult {
  creatures: CreateCreatureRequestDto[];
  skipped: number;
  error?: string;
  errorCode?: 'INVALID_JSON' | 'INVALID_FORMAT' | 'MAX_CREATURES_EXCEEDED' | 'EMPTY';
}

function clampNumber(val: unknown, fallback: number, min: number, max: number): number {
  const num = typeof val === 'number' ? val : Number(val);
  if (!Number.isFinite(num)) return fallback;
  return Math.min(max, Math.max(min, num));
}

function normalizeSize(raw: unknown): CreatureSize {
  if (typeof raw === 'string') {
    const match = VALID_SIZES.find((s) => s.toLowerCase() === raw.trim().toLowerCase());
    if (match) return match;
  }
  return 'Medium';
}

function normalizeType(raw: unknown): CreatureType {
  if (typeof raw === 'string') {
    const match = VALID_TYPES.find((t) => t.toLowerCase() === raw.trim().toLowerCase());
    if (match) return match;
  }
  return 'Humanoid';
}

function normalizeActionType(raw: unknown): ActionType {
  if (typeof raw === 'string') {
    const match = VALID_ACTION_TYPES.find((t) => t.toLowerCase() === raw.trim().toLowerCase());
    if (match) return match;
  }
  return 'Action';
}

function normalizeDamageType(raw: unknown): DamageType | null {
  if (typeof raw === 'string') {
    const match = VALID_DAMAGE_TYPES.find((d) => d.toLowerCase() === raw.trim().toLowerCase());
    if (match) return match;
  }
  return null;
}

function normalizeAbility(raw: unknown): AbilityScoreType | null {
  if (typeof raw === 'string') {
    const match = VALID_ABILITIES.find((a) => a.toLowerCase() === raw.trim().toLowerCase());
    if (match) return match;
  }
  return null;
}

function normalizeDamageTypeList(raw: unknown): DamageType[] {
  if (!Array.isArray(raw)) return [];
  const seen = new Set<DamageType>();
  for (const entry of raw) {
    const dt = normalizeDamageType(entry);
    if (dt) seen.add(dt);
  }
  return Array.from(seen);
}

function parseImportedActions(raw: unknown): CreateActionRequestDto[] {
  if (!Array.isArray(raw)) return [];
  const actions: CreateActionRequestDto[] = [];

  for (const item of raw) {
    if (actions.length >= MAX_IMPORTED_ACTIONS_PER_CREATURE) break;
    if (!item || typeof item !== 'object') continue;

    const rec = item as Record<string, unknown>;
    const rawName = typeof rec.name === 'string' ? rec.name.trim() : '';
    if (!rawName) continue;

    const isAttack = Boolean(rec.isAttack);
    const rawFormula = typeof rec.damageFormula === 'string' ? rec.damageFormula.trim() : '';
    const cleanedFormula = !isAttack && rawFormula === '0' ? '' : rawFormula.slice(0, 50);
    const rawDescription = typeof rec.description === 'string' ? rec.description.trim() : '';

    actions.push({
      name: rawName.slice(0, 150),
      type: normalizeActionType(rec.type),
      description: rawDescription.slice(0, MAX_IMPORTED_ACTION_DESCRIPTION_LENGTH),
      isAttack,
      reachOrRangeFeet: clampNumber(rec.reachOrRangeFeet, isAttack ? 5 : 0, 0, 10_000),
      damageFormula: cleanedFormula,
      damageType: cleanedFormula ? normalizeDamageType(rec.damageType) : null,
      attackModifierAbility: isAttack ? normalizeAbility(rec.attackModifierAbility) : null,
      associatedMasteryId: null,
    });
  }

  return actions;
}

/**
 * Parsea y valida un archivo JSON exportado del Bestiario de Sparnarok
 * (acepta tanto `{ creatures: [...] }` como un array JSON directo `[...]`).
 */
export function parseBestiaryImportJson(rawJson: string): BestiaryImportResult {
  let parsed: unknown;
  try {
    parsed = JSON.parse(rawJson);
  } catch {
    return {
      creatures: [],
      skipped: 0,
      errorCode: 'INVALID_JSON',
      error: 'El archivo no contiene un JSON válido.',
    };
  }

  let rawList: unknown[] | null = null;
  if (Array.isArray(parsed)) {
    rawList = parsed;
  } else if (
    parsed &&
    typeof parsed === 'object' &&
    'creatures' in parsed &&
    Array.isArray((parsed as { creatures: unknown }).creatures)
  ) {
    rawList = (parsed as { creatures: unknown[] }).creatures;
  }

  if (!rawList) {
    return {
      creatures: [],
      skipped: 0,
      errorCode: 'INVALID_FORMAT',
      error: 'Formato inválido: se esperaba un array de criaturas o un objeto con la propiedad "creatures".',
    };
  }

  if (rawList.length > MAX_BESTIARY_IMPORT_CREATURES) {
    return {
      creatures: [],
      skipped: 0,
      errorCode: 'MAX_CREATURES_EXCEEDED',
      error: `El archivo contiene ${rawList.length} criaturas y supera el límite seguro de ${MAX_BESTIARY_IMPORT_CREATURES} por importación.`,
    };
  }

  const creatures: CreateCreatureRequestDto[] = [];
  let skipped = 0;

  for (const item of rawList) {
    if (!item || typeof item !== 'object') {
      skipped += 1;
      continue;
    }

    const rec = item as Record<string, unknown>;
    const name = typeof rec.name === 'string' ? rec.name.trim() : '';
    if (!name) {
      skipped += 1;
      continue;
    }

    const abilities =
      rec.abilityScores && typeof rec.abilityScores === 'object'
        ? (rec.abilityScores as Record<string, unknown>)
        : {};
    const hpObj =
      rec.hitPoints && typeof rec.hitPoints === 'object'
        ? (rec.hitPoints as Record<string, unknown>)
        : {};
    const acObj =
      rec.armorClass && typeof rec.armorClass === 'object'
        ? (rec.armorClass as Record<string, unknown>)
        : {};

    const maxDexRaw = acObj.maxDexterityModifier ?? rec.maxDexterityModifier;
    const maxDexterityModifier =
      maxDexRaw === null || maxDexRaw === undefined || maxDexRaw === ''
        ? null
        : clampNumber(maxDexRaw, 2, 0, 10);

    const parsedActions = parseImportedActions(rec.actions);
    const damageResistances = normalizeDamageTypeList(rec.damageResistances);
    const damageVulnerabilities = normalizeDamageTypeList(rec.damageVulnerabilities);
    const damageImmunities = normalizeDamageTypeList(rec.damageImmunities);
    const attacksPerTurn = clampNumber(rec.attacksPerTurn, 1, 1, 10);

    creatures.push({
      name,
      size: normalizeSize(rec.size),
      type: normalizeType(rec.type),
      alignment: typeof rec.alignment === 'string' && rec.alignment.trim() ? rec.alignment.trim() : 'Unaligned',
      challengeRating: clampNumber(rec.challengeRating, 0, 0, 30),
      speedFeet: clampNumber(rec.speedFeet, 30, 0, 300),
      strength: clampNumber(abilities.strength ?? rec.strength, 10, 1, 30),
      dexterity: clampNumber(abilities.dexterity ?? rec.dexterity, 10, 1, 30),
      constitution: clampNumber(abilities.constitution ?? rec.constitution, 10, 1, 30),
      intelligence: clampNumber(abilities.intelligence ?? rec.intelligence, 10, 1, 30),
      wisdom: clampNumber(abilities.wisdom ?? rec.wisdom, 10, 1, 30),
      charisma: clampNumber(abilities.charisma ?? rec.charisma, 10, 1, 30),
      maxHitPoints: clampNumber(hpObj.max ?? rec.maxHitPoints, 10, 1, 9999),
      armorClassBase: clampNumber(acObj.base ?? rec.armorClassBase ?? rec.effectiveArmorClass, 10, 1, 40),
      shieldBonus: clampNumber(acObj.shieldBonus ?? rec.shieldBonus, 0, 0, 10),
      allowsDexterityModifier:
        typeof acObj.allowsDexterityModifier === 'boolean'
          ? acObj.allowsDexterityModifier
          : typeof rec.allowsDexterityModifier === 'boolean'
          ? rec.allowsDexterityModifier
          : true,
      maxDexterityModifier,
      ...(parsedActions.length > 0 ? { actions: parsedActions } : {}),
      ...(damageResistances.length > 0 ? { damageResistances } : {}),
      ...(damageVulnerabilities.length > 0 ? { damageVulnerabilities } : {}),
      ...(damageImmunities.length > 0 ? { damageImmunities } : {}),
      attacksPerTurn,
    });
  }

  if (creatures.length === 0) {
    return {
      creatures: [],
      skipped,
      error: 'No se encontraron criaturas válidas para importar en el JSON.',
    };
  }

  return { creatures, skipped };
}
