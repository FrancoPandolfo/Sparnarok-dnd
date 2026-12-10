import { describe, it, expect, beforeEach } from 'vitest';
import { buildCampaignBackupJson, restoreCampaignBackupJson } from './campaignBackup';
import { loadPartyXpState, savePartyXpState } from './partyXpTracker';
import { loadCampaignClockState, saveCampaignClockState } from './campaignClock';

describe('campaignBackup utility', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('exports and restores full campaign state across parties', () => {
    savePartyXpState('party-a', { totalXp: 900, history: [] });
    saveCampaignClockState('party-a', { day: 4, hour: 15, minute: 30, weather: 'rain' });

    const json = buildCampaignBackupJson('party-a', 'Compañía A');
    const result = restoreCampaignBackupJson('party-b', json);

    expect(result.error).toBeUndefined();
    expect(result.restoredSections).toContain('partyXp');
    expect(result.restoredSections).toContain('campaignClock');
    expect(loadPartyXpState('party-b').totalXp).toBe(900);
    expect(loadCampaignClockState('party-b')).toEqual({
      day: 4,
      hour: 15,
      minute: 30,
      weather: 'rain',
    });
  });

  it('returns clear errors on malformed JSON or empty object', () => {
    expect(restoreCampaignBackupJson('party-a', '{invalid').error).toBeTruthy();
    expect(restoreCampaignBackupJson('party-a', '{}').error).toBeTruthy();
  });
});
