/**
 * Parser determinista O(n) (anti-ReDoS, cero dependencias externas) para "Cargar Turno" en lenguaje natural
 * en español o inglés (ej. "el dragon adulto blanco se comio 24 de daño y esta stunneado").
 */

export interface NaturalTurnCombatantRef {
  id: string;
  name: string;
  isPlayerCharacter: boolean;
}

export interface ParsedTurnResult {
  targetCombatantId: string | null;
  targetCombatantName: string | null;
  hpDelta: number;
  addConditions: string[];
  removeConditions: string[];
  exhaustionDelta: number;
  setExalted: boolean | null;
  hasChanges: boolean;
  rawInput: string;
}

const MAX_INPUT_LENGTH = 400;
const MAX_HP_CHANGE = 9_999;

const STOP_WORDS = new Set([
  'el', 'la', 'los', 'las', 'un', 'una', 'unos', 'unas', 'de', 'del', 'al', 'a', 'en',
  'y', 'e', 'o', 'con', 'por', 'para', 'se', 'le', 'lo', 'su', 'esta', 'estaba', 'queda',
  'quedo', 'tiene', 'the', 'is', 'and', 'with', 'from', 'to', 'hp', 'pv', 'puntos', 'vida',
]);

const ES_EN_NAME_ALIASES: Record<string, string> = {
  dragon: 'dragon',
  adulto: 'adult',
  adulta: 'adult',
  joven: 'young',
  antiguo: 'ancient',
  blanco: 'white',
  blanca: 'white',
  negro: 'black',
  negra: 'black',
  rojo: 'red',
  roja: 'red',
  azul: 'blue',
  verde: 'green',
  dorado: 'gold',
  plateado: 'silver',
  esqueleto: 'skeleton',
  zombi: 'zombie',
  lobo: 'wolf',
  arana: 'spider',
  trasgo: 'goblin',
  orco: 'orc',
  ogro: 'ogre',
  trol: 'troll',
};

const CONDITION_ALIASES: Record<string, string> = {
  stunneado: 'Stunned',
  stuneado: 'Stunned',
  stun: 'Stunned',
  stunned: 'Stunned',
  aturdido: 'Stunned',
  aturdida: 'Stunned',

  paralizado: 'Paralyzed',
  paralizada: 'Paralyzed',
  paralyzed: 'Paralyzed',

  derribado: 'Prone',
  derribada: 'Prone',
  tirado: 'Prone',
  tirada: 'Prone',
  prone: 'Prone',

  envenenado: 'Poisoned',
  envenenada: 'Poisoned',
  veneno: 'Poisoned',
  poisoned: 'Poisoned',
  poison: 'Poisoned',

  asustado: 'Frightened',
  asustada: 'Frightened',
  miedo: 'Frightened',
  frightened: 'Frightened',

  cegado: 'Blinded',
  cegada: 'Blinded',
  ciego: 'Blinded',
  blinded: 'Blinded',

  apresado: 'Restrained',
  apresada: 'Restrained',
  inmovilizado: 'Restrained',
  restrained: 'Restrained',

  agarrado: 'Grappled',
  agarrada: 'Grappled',
  grappled: 'Grappled',

  inconsciente: 'Unconscious',
  unconscious: 'Unconscious',
  caido: 'Unconscious',

  incapacitado: 'Incapacitated',
  incapacitada: 'Incapacitated',
  incapacitated: 'Incapacitated',

  petrificado: 'Petrified',
  petrificada: 'Petrified',
  petrified: 'Petrified',

  hechizado: 'Charmed',
  hechizada: 'Charmed',
  charmed: 'Charmed',

  ensordecido: 'Deafened',
  ensordecida: 'Deafened',
  sordo: 'Deafened',
  deafened: 'Deafened',

  invisible: 'Invisible',
};

const DAMAGE_VERBS = new Set([
  'comio', 'recibio', 'recibe', 'sufrio', 'sufre', 'pegaron', 'pego', 'took', 'takes', 'hits', 'hit',
]);

const DAMAGE_NOUNS = new Set(['dano', 'damage', 'dmg']);

const HEAL_VERBS = new Set([
  'curo', 'cura', 'curado', 'recupero', 'recupera', 'sano', 'sana', 'heal', 'healed', 'heals',
]);

const DAMAGE_TRIGGERS = new Set([...DAMAGE_VERBS, ...DAMAGE_NOUNS]);
const HEAL_TRIGGERS = HEAL_VERBS;

const NEGATION_TOKENS = new Set([
  'no', 'sin', 'pierde', 'perdio', 'limpia', 'limpio', 'quita', 'quito', 'curado', 'removes', 'remove', 'clears', 'clear', 'cured',
]);

function normalizeText(input: string): string {
  return input
    .slice(0, MAX_INPUT_LENGTH)
    .toLowerCase()
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '');
}

function tokenizeWords(normalized: string): string[] {
  const out: string[] = [];
  let current = '';
  for (let i = 0; i < normalized.length; i++) {
    const ch = normalized[i];
    const isAlnum = (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9');
    const isSign = (ch === '+' || ch === '-' || ch === '#') && current.length === 0;
    if (isAlnum || isSign) {
      current += ch;
    } else if (current.length > 0) {
      out.push(current);
      current = '';
    }
  }
  if (current.length > 0) out.push(current);
  return out;
}

function translateNameToken(token: string): string {
  const clean = token.replace(/^#/, '');
  if (ES_EN_NAME_ALIASES[clean]) return ES_EN_NAME_ALIASES[clean];
  if (clean.length > 4 && clean.endsWith('s')) {
    const singular = clean.slice(0, -1);
    if (ES_EN_NAME_ALIASES[singular]) return ES_EN_NAME_ALIASES[singular];
    return singular;
  }
  return clean;
}

function resolveTargetCombatant(
  tokens: string[],
  combatants: NaturalTurnCombatantRef[]
): NaturalTurnCombatantRef | null {
  if (combatants.length === 0) return null;

  // Filtrar tokens candidatos a nombre (quitando stop words, condiciones y verbos de daño/cura)
  const nameTokens = tokens
    .filter((tok) => {
      if (tok.startsWith('+') || tok.startsWith('-')) return false;
      if (STOP_WORDS.has(tok) || CONDITION_ALIASES[tok] || DAMAGE_TRIGGERS.has(tok) || HEAL_TRIGGERS.has(tok) || NEGATION_TOKENS.has(tok)) {
        return false;
      }
      if (tok === 'exhaustion' || tok === 'agotamiento' || tok === 'exaltado' || tok === 'exhaltado') {
        return false;
      }
      return true;
    })
    .map(translateNameToken);

  if (nameTokens.length === 0) return null;

  let best: NaturalTurnCombatantRef | null = null;
  let bestScore = 0;

  for (const combatant of combatants) {
    const cNorm = normalizeText(combatant.name);
    const cTokens = tokenizeWords(cNorm).map(translateNameToken);
    if (cTokens.length === 0) continue;

    let score = 0;
    for (const nt of nameTokens) {
      if (cTokens.includes(nt)) {
        // Bonus extra si coincide un número de instancia (ej. "2" en "Aarakocra #2")
        score += /^\d+$/.test(nt) ? 4 : 3;
      } else if (nt.length >= 3 && cTokens.some((ct) => ct.startsWith(nt) || nt.startsWith(ct))) {
        score += 2;
      }
    }

    if (score > bestScore) {
      bestScore = score;
      best = combatant;
    }
  }

  return bestScore > 0 ? best : null;
}

/**
 * Interpreta una instrucción de turno escrita en español o inglés y devuelve una vista previa estructurada.
 */
export function parseNaturalTurnInput(
  rawInput: string,
  combatants: NaturalTurnCombatantRef[]
): ParsedTurnResult {
  const safeRaw = (rawInput ?? '').trim().slice(0, MAX_INPUT_LENGTH);
  if (!safeRaw) {
    return {
      targetCombatantId: null,
      targetCombatantName: null,
      hpDelta: 0,
      addConditions: [],
      removeConditions: [],
      exhaustionDelta: 0,
      setExalted: null,
      hasChanges: false,
      rawInput: safeRaw,
    };
  }

  const normalized = normalizeText(safeRaw);
  const tokens = tokenizeWords(normalized);

  let hpDelta = 0;
  let exhaustionDelta = 0;
  let setExalted: boolean | null = null;
  const addConditions: string[] = [];
  const removeConditions: string[] = [];

  for (let i = 0; i < tokens.length; i++) {
    const tok = tokens[i];
    const prev = i > 0 ? tokens[i - 1] : '';
    const prev2 = i > 1 ? tokens[i - 2] : '';
    const next = i + 1 < tokens.length ? tokens[i + 1] : '';
    const next2 = i + 2 < tokens.length ? tokens[i + 2] : '';

    // 1. Delta explícito con signo (-24, +15)
    if ((tok.startsWith('-') || tok.startsWith('+')) && /^[-+]\d+$/.test(tok)) {
      const val = Number.parseInt(tok, 10);
      if (next === 'exhaustion' || next === 'agotamiento') {
        exhaustionDelta += Math.max(-6, Math.min(6, val));
        i++;
      } else if (Math.abs(val) > 0 && Math.abs(val) <= MAX_HP_CHANGE) {
        hpDelta += val;
      }
      continue;
    }

    // 2. Número asociado a verbo de daño o curación (ej. "se comio 24 de daño", "recibe 12 daño", "se cura 15")
    if (/^\d+$/.test(tok)) {
      const amount = Math.min(MAX_HP_CHANGE, Number.parseInt(tok, 10));
      if (amount > 0) {
        const isExhaustion = next === 'exhaustion' || next === 'agotamiento' || next2 === 'exhaustion' || next2 === 'agotamiento';
        const isHeal = HEAL_VERBS.has(prev) || HEAL_VERBS.has(prev2);
        const isDamage =
          DAMAGE_VERBS.has(prev) ||
          DAMAGE_VERBS.has(prev2) ||
          DAMAGE_NOUNS.has(next) ||
          DAMAGE_NOUNS.has(next2);

        if (isExhaustion) {
          const isNeg = NEGATION_TOKENS.has(prev) || NEGATION_TOKENS.has(prev2);
          exhaustionDelta += isNeg ? -Math.min(6, amount) : Math.min(6, amount);
        } else if (isHeal) {
          hpDelta += amount;
        } else if (isDamage) {
          hpDelta -= amount;
        }
      }
      continue;
    }

    // 3. Exhaustion sin número explícito
    if (tok === 'exhaustion' || tok === 'agotamiento') {
      const alreadyCounted = /^\d+$/.test(prev) || /^[-+]\d+$/.test(prev) || /^\d+$/.test(prev2);
      if (!alreadyCounted) {
        const isNeg = NEGATION_TOKENS.has(prev) || NEGATION_TOKENS.has(prev2);
        exhaustionDelta += isNeg ? -1 : 1;
      }
      continue;
    }

    // 4. Exaltación (Exaltado / Exhaltado)
    if (tok === 'exaltado' || tok === 'exaltada' || tok === 'exhaltado' || tok === 'exalted') {
      const isNeg = NEGATION_TOKENS.has(prev) || NEGATION_TOKENS.has(prev2) || prev === 'termina';
      setExalted = !isNeg;
      continue;
    }

    // 5. Condiciones D&D 2024 (ES / EN / Spanglish)
    const mappedCond = CONDITION_ALIASES[tok];
    if (mappedCond) {
      const isNegated =
        NEGATION_TOKENS.has(prev) ||
        NEGATION_TOKENS.has(prev2) ||
        (prev === 'esta' && NEGATION_TOKENS.has(prev2));
      if (isNegated) {
        if (!removeConditions.includes(mappedCond)) removeConditions.push(mappedCond);
      } else if (!addConditions.includes(mappedCond)) {
        addConditions.push(mappedCond);
      }
    }
  }

  const target = resolveTargetCombatant(tokens, combatants);
  const hasChanges =
    hpDelta !== 0 ||
    addConditions.length > 0 ||
    removeConditions.length > 0 ||
    exhaustionDelta !== 0 ||
    setExalted !== null;

  return {
    targetCombatantId: target?.id ?? null,
    targetCombatantName: target?.name ?? null,
    hpDelta,
    addConditions,
    removeConditions,
    exhaustionDelta,
    setExalted,
    hasChanges,
    rawInput: safeRaw,
  };
}
