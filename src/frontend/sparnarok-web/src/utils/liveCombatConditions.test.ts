import { describe, it, expect } from 'vitest';
import {
  parseCombatantStatus,
  serializeCombatantStatus,
  calculateConcentrationDc,
  toggleCondition,
  applyDamageWithTempHp,
  evaluateCombatantActionWarnings,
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

  it('parses, serializes, and absorbs damage with Temp HP (D&D 2024)', () => {
    const parsed = parseCombatantStatus('Concentrating,THP:12');
    expect(parsed.tempHp).toBe(12);
    expect(serializeCombatantStatus(parsed)).toBe('Concentrating,THP:12');

    expect(applyDamageWithTempHp(12, 5)).toEqual({
      nextTempHp: 7,
      remainingDamageToHp: 0,
      absorbed: 5,
    });

    expect(applyDamageWithTempHp(7, 10)).toEqual({
      nextTempHp: 0,
      remainingDamageToHp: 3,
      absorbed: 7,
    });
  });

  it('parses EXH:N, EXALTED and evaluates blocking, disadvantage, and D&D 2024 exhaustion warnings', () => {
    const parsed = parseCombatantStatus('Stunned,Poisoned,EXH:2,EXALTED');
    expect(parsed.exhaustionLevel).toBe(2);
    expect(parsed.isExalted).toBe(true);
    expect(serializeCombatantStatus(parsed)).toBe('Stunned,Poisoned,EXH:2,EXALTED');

    const warnings = evaluateCombatantActionWarnings(parsed);
    expect(warnings.hasBlockingWarning).toBe(true);
    expect(warnings.blockingConditions).toEqual(['Stunned']);
    expect(warnings.hasDisadvantageWarning).toBe(true);
    expect(warnings.disadvantageConditions).toEqual(['Poisoned']);
    expect(warnings.exhaustionLevel).toBe(2);
    expect(warnings.exhaustionD20Penalty).toBe(-4);
    expect(warnings.exhaustionSpeedPenaltyFeet).toBe(-10);
    expect(warnings.isExalted).toBe(true);
  });
});
