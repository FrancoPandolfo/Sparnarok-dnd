import { describe, it, expect } from 'vitest';
import {
  createSpellSlotsForPreset,
  toggleSpellSlot,
  restoreAllSpellSlots,
  restorePactSlots,
} from './spellSlots';

describe('spellSlots D&D 2024 utility', () => {
  it('generates accurate D&D 2024 Full Caster, Half Caster, and Pact Magic slots', () => {
    const full5 = createSpellSlotsForPreset('full', 5);
    expect(full5.slots[1]).toEqual({ max: 4, used: 0 });
    expect(full5.slots[2]).toEqual({ max: 3, used: 0 });
    expect(full5.slots[3]).toEqual({ max: 2, used: 0 });
    expect(full5.slots[4]).toBeUndefined();

    // D&D 2024 Half Caster (Paladin/Ranger) at level 1 has 2 level-1 slots
    const half1 = createSpellSlotsForPreset('half', 1);
    expect(half1.slots[1]).toEqual({ max: 2, used: 0 });

    // Warlock level 5 has 2 level-3 Pact slots
    const pact5 = createSpellSlotsForPreset('pact', 5);
    expect(pact5.slots[3]).toEqual({ max: 2, used: 0 });
    expect(pact5.slots[1]).toBeUndefined();
  });

  it('toggles slot usage and restores slots on Long Rest and Short Rest (Pact only)', () => {
    let state = createSpellSlotsForPreset('full', 3);
    state = toggleSpellSlot(state, 1, 1); // marks slots 0 and 1 used => used = 2
    expect(state.slots[1].used).toBe(2);

    // Short rest does not restore Full Caster slots
    expect(restorePactSlots(state).slots[1].used).toBe(2);

    // Long rest restores all slots
    const rested = restoreAllSpellSlots(state);
    expect(rested.slots[1].used).toBe(0);

    // Short rest DOES restore Pact Magic slots
    let pact = createSpellSlotsForPreset('pact', 5);
    pact = toggleSpellSlot(pact, 3, 1);
    expect(pact.slots[3].used).toBe(2);
    expect(restorePactSlots(pact).slots[3].used).toBe(0);
  });
});
