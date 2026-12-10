import { loadSpellSlotsState, saveSpellSlotsState, type SpellSlotsState } from './spellSlots';
import { loadPartyXpState, savePartyXpState, type PartyXpState } from './partyXpTracker';
import { loadSavedNpcs, saveSavedNpcs, type GeneratedNpc } from './npcGenerator';
import {
  loadCampaignClockState,
  saveCampaignClockState,
  type CampaignClockState,
} from './campaignClock';

export interface CampaignBackupPayload {
  schemaVersion: 1;
  partyId: string;
  partyName: string;
  exportedAt: string;
  spellSlots: SpellSlotsState;
  partyXp: PartyXpState;
  npcs: GeneratedNpc[];
  campaignClock: CampaignClockState;
}

/**
 * Empaqueta el estado local completo de la campaña para la Party activa en formato JSON.
 */
export function buildCampaignBackupJson(partyId: string, partyName: string): string {
  const payload: CampaignBackupPayload = {
    schemaVersion: 1,
    partyId: partyId || 'quick-session',
    partyName: partyName || 'Party',
    exportedAt: new Date().toISOString(),
    spellSlots: loadSpellSlotsState(partyId),
    partyXp: loadPartyXpState(partyId),
    npcs: loadSavedNpcs(partyId),
    campaignClock: loadCampaignClockState(partyId),
  };
  return JSON.stringify(payload, null, 2);
}

/**
 * Valida y restaura un respaldo JSON de campaña sobre el partyId indicado.
 */
export function restoreCampaignBackupJson(
  partyId: string,
  rawJson: string
): { restoredSections: string[]; error?: string } {
  let parsed: unknown;
  try {
    parsed = JSON.parse(rawJson);
  } catch {
    return { restoredSections: [], error: 'El archivo de respaldo no contiene un JSON válido.' };
  }

  if (!parsed || typeof parsed !== 'object') {
    return { restoredSections: [], error: 'Formato de respaldo inválido.' };
  }

  const rec = parsed as Partial<CampaignBackupPayload>;
  const restoredSections: string[] = [];

  if (rec.spellSlots && typeof rec.spellSlots === 'object' && rec.spellSlots.slots) {
    saveSpellSlotsState(partyId, rec.spellSlots);
    restoredSections.push('spellSlots');
  }
  if (rec.partyXp && typeof rec.partyXp.totalXp === 'number' && Array.isArray(rec.partyXp.history)) {
    savePartyXpState(partyId, rec.partyXp);
    restoredSections.push('partyXp');
  }
  if (Array.isArray(rec.npcs)) {
    saveSavedNpcs(partyId, rec.npcs);
    restoredSections.push('npcs');
  }
  if (rec.campaignClock && typeof rec.campaignClock.day === 'number') {
    saveCampaignClockState(partyId, rec.campaignClock);
    restoredSections.push('campaignClock');
  }

  if (restoredSections.length === 0) {
    return {
      restoredSections: [],
      error: 'El archivo JSON no contiene secciones reconocibles de respaldo de campaña.',
    };
  }

  return { restoredSections };
}
