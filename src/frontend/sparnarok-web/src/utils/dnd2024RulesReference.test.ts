import { describe, it, expect } from 'vitest';
import { DND_2024_RULES_REFERENCE, filterRulesReference } from './dnd2024RulesReference';

describe('dnd2024RulesReference', () => {
  it('returns all entries when query is empty and category is all', () => {
    expect(filterRulesReference('', 'all')).toHaveLength(DND_2024_RULES_REFERENCE.length);
  });

  it('filters by category and bilingual search query', () => {
    const conditions = filterRulesReference('', 'condition');
    expect(conditions.length).toBeGreaterThan(5);
    expect(conditions.every((c) => c.category === 'condition')).toBe(true);

    const exhaustion = filterRulesReference('Exhaustion', 'all');
    expect(exhaustion).toHaveLength(1);
    expect(exhaustion[0].id).toBe('cond-exhaustion-2024');

    const surprised = filterRulesReference('Sorprendido', 'combat');
    expect(surprised).toHaveLength(1);
    expect(surprised[0].id).toBe('cmb-surprised-2024');
  });
});
