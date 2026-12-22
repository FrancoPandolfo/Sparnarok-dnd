import { describe, it, expect, beforeEach } from 'vitest';
import {
  applyRestToCampaignState,
  formatCombatRollLogMessage,
  rollDiceFormulaLocally,
} from './liveDiceAndRest';
import { loadCampaignClockState, saveCampaignClockState } from './campaignClock';
import {
  createSpellSlotsForPreset,
  loadSpellSlotsState,
  saveSpellSlotsState,
  toggleSpellSlot,
} from './spellSlots';

describe('liveDiceAndRest utilities', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('rolls normal, advantage, disadvantage, detects crits, and rejects unsafe formulas', () => {
    const seq = [0.1, 0.99]; // 3 and 20
    let idx = 0;
    const adv = rollDiceFormulaLocally('1d20+5', 'Advantage', () => seq[idx++]);
    expect(adv).not.toBeNull();
    expect(adv!.rolls).toEqual([3, 20]);
    expect(adv!.total).toBe(25);
    expect(adv!.isCriticalSuccess).toBe(true);
    expect(adv!.isCriticalFailure).toBe(false);

    const dis = rollDiceFormulaLocally('1d20-1', 'Disadvantage', () => 0.0);
    expect(dis!.total).toBe(0);
    expect(dis!.isCriticalFailure).toBe(true);

    expect(rollDiceFormulaLocally('99d20')).toBeNull();
    expect(rollDiceFormulaLocally('1d1000')).toBeNull();
    expect(rollDiceFormulaLocally('1d20+500')).toBeNull();
    expect(rollDiceFormulaLocally('invalid')).toBeNull();
  });

  it('formats combat roll log messages clearly including criticals', () => {
    const msg = formatCombatRollLogMessage({
      id: 'r1',
      partyId: 'p1',
      characterName: 'Thalion',
      label: 'Espada Larga (Ataque)',
      rollType: 'Attack',
      formula: '1d20+7',
      advantageMode: 'Advantage',
      rolls: [8, 20],
      modifier: 7,
      total: 27,
      isCriticalSuccess: true,
      isCriticalFailure: false,
      timestampUtc: '2026-01-01T00:00:00Z',
    });
    expect(msg).toContain('Thalion');
    expect(msg).toContain('Espada Larga');
    expect(msg).toContain('Ventaja');
    expect(msg).toContain('27');
    expect(msg).toContain('CRÍTICO');
  });

  it('advances campaign clock exactly once and restores spell slots for party and all characters on Long Rest', () => {
    saveCampaignClockState('party-1', { day: 1, hour: 8, minute: 0, weather: 'clear' });
    const usedCharSlots = toggleSpellSlot(createSpellSlotsForPreset('full', 5), 1, 0);
    saveSpellSlotsState('party-1_char_hero-1', usedCharSlots);
    saveSpellSlotsState('party-1_char_hero-2', usedCharSlots);

    const res = applyRestToCampaignState('party-1', 'Long', [
      'party-1_char_hero-1',
      'party-1_char_hero-2',
    ]);

    expect(res.minutesAdvanced).toBe(480);
    expect(res.nextClock).toEqual({ day: 1, hour: 16, minute: 0, weather: 'clear' });
    expect(loadCampaignClockState('party-1').hour).toBe(16);
    expect(loadSpellSlotsState('party-1_char_hero-1').slots[1].used).toBe(0);
    expect(loadSpellSlotsState('party-1_char_hero-2').slots[1].used).toBe(0);
  });
});
