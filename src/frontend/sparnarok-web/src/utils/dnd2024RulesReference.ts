export type RulesCategory = 'all' | 'condition' | 'action' | 'combat';

export interface RuleReferenceEntry {
  id: string;
  category: Exclude<RulesCategory, 'all'>;
  titleEs: string;
  titleEn: string;
  summaryEs: string;
  summaryEn: string;
}

/**
 * Compendio rápido de reglas y condiciones clave de D&D 5e (Revisión 2024)
 * para consulta instantánea en mesa (DM Screen).
 */
export const DND_2024_RULES_REFERENCE: readonly RuleReferenceEntry[] = [
  {
    id: 'cond-blinded',
    category: 'condition',
    titleEs: 'Cegado (Blinded)',
    titleEn: 'Blinded',
    summaryEs: 'Fallas pruebas que requieran vista. Tus ataques tienen Desventaja; ataques contra ti tienen Ventaja.',
    summaryEn: 'Auto-fail sight checks. Your attack rolls have Disadvantage; attacks against you have Advantage.',
  },
  {
    id: 'cond-charmed',
    category: 'condition',
    titleEs: 'Hechizado (Charmed)',
    titleEn: 'Charmed',
    summaryEs: 'No puedes atacar ni dañar al hechizador. El hechizador tiene Ventaja en pruebas sociales contra ti.',
    summaryEn: 'Cannot attack or harm the charmer. The charmer has Advantage on social checks against you.',
  },
  {
    id: 'cond-exhaustion-2024',
    category: 'condition',
    titleEs: 'Agotamiento (Exhaustion 2024)',
    titleEn: 'Exhaustion (2024)',
    summaryEs: 'Niveles 1–6: penalización de -2 × nivel a todas las pruebas d20 y -5 pies × nivel de velocidad. Al nivel 6 mueres. Descanso Largo reduce 1 nivel.',
    summaryEn: 'Levels 1–6: -2 × level penalty to all D20 Tests and -5 ft × level to Speed. Death at level 6. Long Rest reduces 1 level.',
  },
  {
    id: 'cond-frightened',
    category: 'condition',
    titleEs: 'Asustado (Frightened)',
    titleEn: 'Frightened',
    summaryEs: 'Desventaja en pruebas de característica y ataques mientras la fuente esté a la vista; no puedes acercarte voluntariamente.',
    summaryEn: 'Disadvantage on ability checks and attack rolls while source is in line of sight; cannot willingly move closer.',
  },
  {
    id: 'cond-grappled',
    category: 'condition',
    titleEs: 'Agarrado (Grappled)',
    titleEn: 'Grappled',
    summaryEs: 'Velocidad 0. Desventaja en ataques contra objetivos distintos del agarrador. Termina si el agarrador queda Incapacitado.',
    summaryEn: 'Speed becomes 0. Disadvantage on attacks against targets other than the grappler. Ends if grappler is Incapacitated.',
  },
  {
    id: 'cond-incapacitated',
    category: 'condition',
    titleEs: 'Incapacitado (Incapacitated)',
    titleEn: 'Incapacitated',
    summaryEs: 'No puedes realizar Acciones, Bonus Actions ni Reacciones. Pierdes Concentración y no puedes hablar.',
    summaryEn: 'Cannot take Actions, Bonus Actions, or Reactions. Concentration is broken and you cannot speak.',
  },
  {
    id: 'cond-invisible',
    category: 'condition',
    titleEs: 'Invisible',
    titleEn: 'Invisible',
    summaryEs: 'Ventaja en Iniciativa y tiradas de ataque; ataques contra ti tienen Desventaja. No eres afectado por efectos que requieran verte.',
    summaryEn: 'Advantage on Initiative and attack rolls; attacks against you have Disadvantage. Unaffected by sight-only effects.',
  },
  {
    id: 'cond-paralyzed',
    category: 'condition',
    titleEs: 'Paralizado (Paralyzed)',
    titleEn: 'Paralyzed',
    summaryEs: 'Incapacitado, velocidad 0, fallas salvaciones de FUE y DES. Ataques contra ti tienen Ventaja y son Críticos automáticos a 5 pies.',
    summaryEn: 'Incapacitated, Speed 0, auto-fail STR/DEX saves. Attacks have Advantage and are automatic Critical Hits within 5 ft.',
  },
  {
    id: 'cond-poisoned',
    category: 'condition',
    titleEs: 'Envenenado (Poisoned)',
    titleEn: 'Poisoned',
    summaryEs: 'Desventaja en tiradas de ataque y pruebas de característica.',
    summaryEn: 'Disadvantage on attack rolls and ability checks.',
  },
  {
    id: 'cond-prone',
    category: 'condition',
    titleEs: 'Derribado (Prone)',
    titleEn: 'Prone',
    summaryEs: 'Solo puedes arrastrarte (cuesta +1 pie). Desventaja en tus ataques; ataques a 5 pies contra ti tienen Ventaja, a distancia Desventaja.',
    summaryEn: 'Crawl only (+1 ft cost). Disadvantage on attacks; melee attacks within 5 ft have Advantage, ranged attacks have Disadvantage.',
  },
  {
    id: 'cond-restrained',
    category: 'condition',
    titleEs: 'Apresado (Restrained)',
    titleEn: 'Restrained',
    summaryEs: 'Velocidad 0. Tus ataques y salvaciones de DES tienen Desventaja; ataques contra ti tienen Ventaja.',
    summaryEn: 'Speed 0. Your attack rolls and DEX saves have Disadvantage; attacks against you have Advantage.',
  },
  {
    id: 'cond-stunned',
    category: 'condition',
    titleEs: 'Aturdido (Stunned)',
    titleEn: 'Stunned',
    summaryEs: 'Incapacitado, fallas salvaciones de FUE y DES, ataques contra ti tienen Ventaja.',
    summaryEn: 'Incapacitated, auto-fail STR and DEX saves, attack rolls against you have Advantage.',
  },
  {
    id: 'act-dodge',
    category: 'action',
    titleEs: 'Esquivar (Dodge)',
    titleEn: 'Dodge',
    summaryEs: 'Hasta tu próximo turno, los ataques contra ti tienen Desventaja (si ves al atacante) y tienes Ventaja en salvaciones de DES.',
    summaryEn: 'Until your next turn, attacks against you have Disadvantage (if you see the attacker) and you have Advantage on DEX saves.',
  },
  {
    id: 'act-disengage',
    category: 'action',
    titleEs: 'Destrabarse (Disengage)',
    titleEn: 'Disengage',
    summaryEs: 'Tu movimiento no provoca Ataques de Oportunidad por el resto del turno.',
    summaryEn: 'Your movement does not provoke Opportunity Attacks for the rest of the turn.',
  },
  {
    id: 'act-help',
    category: 'action',
    titleEs: 'Ayudar (Help)',
    titleEn: 'Help',
    summaryEs: 'Otorgas Ventaja a un aliado en su próxima prueba de habilidad o en su próximo ataque contra un enemigo a 5 pies de ti.',
    summaryEn: 'Grant an ally Advantage on their next ability check or next attack roll against an enemy within 5 ft of you.',
  },
  {
    id: 'act-magic-utilize',
    category: 'action',
    titleEs: 'Magia / Utilizar / Estudiar (2024)',
    titleEn: 'Magic / Utilize / Study (2024)',
    summaryEs: 'En 2024: Magic lanza conjuros o usa objetos mágicos; Utilize usa objetos no mágicos; Study hace pruebas de INT para recordar/analizar.',
    summaryEn: 'In 2024: Magic casts spells or uses magic items; Utilize interacts with non-magical objects; Study makes INT checks to recall/analyze.',
  },
  {
    id: 'cmb-cover',
    category: 'combat',
    titleEs: 'Cobertura (Cover)',
    titleEn: 'Cover',
    summaryEs: 'Media cobertura: +2 a CA y salvaciones de DES. Tres cuartos: +5 a CA y salvaciones de DES. Total: no puedes ser objetivo directo.',
    summaryEn: 'Half Cover: +2 AC and DEX saves. Three-Quarters: +5 AC and DEX saves. Total Cover: cannot be targeted directly.',
  },
  {
    id: 'cmb-concentration',
    category: 'combat',
    titleEs: 'Concentración (Concentration)',
    titleEn: 'Concentration',
    summaryEs: 'Al recibir daño: salvación de CON con CD = máx(10, floor(daño / 2)) (máx CD 30 en 2024). Se pierde al quedar Incapacitado o lanzar otro conjuro de concentración.',
    summaryEn: 'On taking damage: CON save DC = max(10, floor(damage / 2)) (capped at DC 30 in 2024). Broken if Incapacitated or casting another concentration spell.',
  },
  {
    id: 'cmb-surprised-2024',
    category: 'combat',
    titleEs: 'Sorprendido (Surprised 2024)',
    titleEn: 'Surprised (2024)',
    summaryEs: 'En D&D 2024 ya no pierdes el primer turno: si estás sorprendido, simplemente tiras Iniciativa con Desventaja.',
    summaryEn: 'In D&D 2024 you no longer lose your first turn: if surprised, you simply have Disadvantage on your Initiative roll.',
  },
];

/**
 * Filtra el compendio de reglas rápidas por categoría y término de búsqueda (en ES o EN).
 */
export function filterRulesReference(
  query: string,
  category: RulesCategory = 'all'
): RuleReferenceEntry[] {
  const q = query.trim().toLowerCase();
  return DND_2024_RULES_REFERENCE.filter((entry) => {
    if (category !== 'all' && entry.category !== category) return false;
    if (!q) return true;
    return (
      entry.titleEs.toLowerCase().includes(q) ||
      entry.titleEn.toLowerCase().includes(q) ||
      entry.summaryEs.toLowerCase().includes(q) ||
      entry.summaryEn.toLowerCase().includes(q)
    );
  });
}
