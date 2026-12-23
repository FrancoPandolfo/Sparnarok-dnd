import { describe, it, expect } from 'vitest';
import { parseNaturalTurnInput, type NaturalTurnCombatantRef } from './naturalTurnParser';

const roster: NaturalTurnCombatantRef[] = [
  { id: 'c-hero', name: 'Thalion', isPlayerCharacter: true },
  { id: 'c-dragon', name: 'Adult White Dragon', isPlayerCharacter: false },
  { id: 'c-aara-1', name: 'Aarakocra #1', isPlayerCharacter: false },
  { id: 'c-aara-2', name: 'Aarakocra #2', isPlayerCharacter: false },
];

describe('parseNaturalTurnInput', () => {
  it('parses Spanish colloquial damage + stunneado targeting a dragon', () => {
    const res = parseNaturalTurnInput(
      'el dragon adulto blanco se comió 24 de daño y está stunneado',
      roster
    );

    expect(res.hasChanges).toBe(true);
    expect(res.targetCombatantId).toBe('c-dragon');
    expect(res.hpDelta).toBe(-24);
    expect(res.addConditions).toEqual(['Stunned']);
    expect(res.removeConditions).toEqual([]);
  });

  it('disambiguates numbered enemy instances like "aarakocra 2"', () => {
    const res = parseNaturalTurnInput('aarakocra 2 recibe 12 daño y queda derribado', roster);

    expect(res.targetCombatantId).toBe('c-aara-2');
    expect(res.hpDelta).toBe(-12);
    expect(res.addConditions).toEqual(['Prone']);
  });

  it('parses healing and negated condition removal', () => {
    const res = parseNaturalTurnInput('Thalion se curó 15 y ya no está envenenado', roster);

    expect(res.targetCombatantId).toBe('c-hero');
    expect(res.hpDelta).toBe(15);
    expect(res.removeConditions).toEqual(['Poisoned']);
    expect(res.addConditions).toEqual([]);
  });

  it('parses exhaustion deltas and exalted state', () => {
    const res = parseNaturalTurnInput('Thalion +2 exhaustion y exaltado', roster);

    expect(res.targetCombatantId).toBe('c-hero');
    expect(res.exhaustionDelta).toBe(2);
    expect(res.setExalted).toBe(true);
  });

  it('returns hasChanges=false for unrecognized text and safely caps very long input', () => {
    expect(parseNaturalTurnInput('hola mundo sin efectos', roster).hasChanges).toBe(false);

    const huge = `${'a'.repeat(5000)} -10 hp`;
    const res = parseNaturalTurnInput(huge, roster);
    expect(res.rawInput.length).toBeLessThanOrEqual(400);
  });
});
