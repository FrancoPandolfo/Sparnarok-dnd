import { describe, it, expect } from 'vitest';
import {
  parseCombatantStatus,
  serializeCombatantStatus,
  calculateConcentrationDc,
  toggleCondition,
  DND_2024_CONDITIONS,
} from './liveCombatConditions';

describe('liveCombatConditions (D&D 2024)', () => {
  it('defines all 15 standard D&D 2024 conditions', () => {
    expect(DND_2024_CONDITIONS).toHaveLength(15);
    expect(DND_2024_CONDITIONS.some((c) => c.id === 'Prone')).toBe(true);
    expect(DND_2024_CONDITIONS.some((c) => c.id === 'Exhaustion')).toBe(true);
  });

  it('parses and serializes conditions, concentration, and death saves round-trip', () => {
    const raw = 'Poisoned,Prone,Concentrating,DS:2/1';
    const parsed = parseCombatantStatus(raw);

    expect(parsed.conditions).toEqual(['Poisoned', 'Prone']);
    expect(parsed.isConcentrating).toBe(true);
    expect(parsed.deathSaves).toEqual({ successes: 2, failures: 1 });

    expect(serializeCombatantStatus(parsed)).toBe(raw);
    expect(serializeCombatantStatus(parseCombatantStatus(null))).toBeNull();
  });

  it('calculates D&D 2024 Concentration DC with min 10 and max 30', () => {
    expect(calculateConcentrationDc(4)).toBe(10);
    expect(calculateConcentrationDc(20)).toBe(10);
    expect(calculateConcentrationDc(25)).toBe(12);
    expect(calculateConcentrationDc(80)).toBe(30);
  });

  it('toggles conditions immutably', () => {
    const initial = parseCombatantStatus('Blinded');
    const added = toggleCondition(initial, 'Prone');
    expect(added.conditions).toEqual(['Blinded', 'Prone']);
    const removed = toggleCondition(added, 'Blinded');
    expect(removed.conditions).toEqual(['Prone']);
  });
});
