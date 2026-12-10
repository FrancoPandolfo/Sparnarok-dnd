import { describe, it, expect } from 'vitest';
import { formatSessionSummaryMarkdown } from './sessionSummaryExport';
import { createSpellSlotsForPreset } from './spellSlots';

describe('formatSessionSummaryMarkdown', () => {
  it('generates full DM summary including AC, exact HP, spell slots, and combat log', () => {
    const md = formatSessionSummaryMarkdown({
      partyName: 'Compañía del Dragón',
      role: 'DungeonMaster',
      exportedAtIso: '2026-12-10T15:00:00.000Z',
      combatState: {
        partyId: 'p1',
        partyName: 'Compañía del Dragón',
        status: 'InProgress',
        currentRound: 2,
        currentTurnIndex: 0,
        activeCombatantId: 'c1',
        activeCombatantName: 'Valeros',
        combatants: [
          {
            id: 'c1',
            name: 'Valeros',
            initiative: 18,
            maxHp: 30,
            currentHp: 24,
            armorClass: 17,
            isPlayerCharacter: true,
            isVisibleToPlayers: true,
            assignedPlayerUserId: 'u1',
            sortOrder: 0,
          },
        ],
      },
      combatLog: [
        { id: 'log1', timestamp: '15:01:00', round: 2, type: 'damage', message: 'Valeros recibió 6 de daño.' },
      ],
      spellSlots: createSpellSlotsForPreset('full', 3),
    });

    expect(md).toContain('# Resumen de Sesión — Compañía del Dragón');
    expect(md).toContain('| 1 | Valeros | 18 | 24/30 | 17 | Visible |');
    expect(md).toContain('Espacios de Conjuro (full — Nv 3)');
    expect(md).toContain('Valeros recibió 6 de daño.');
  });

  it('enforces anti-metagaming for Player view (no AC column, no DM combat log)', () => {
    const md = formatSessionSummaryMarkdown({
      partyName: 'Compañía del Dragón',
      role: 'Player',
      exportedAtIso: '2026-12-10T15:00:00.000Z',
      combatState: {
        partyId: 'p1',
        partyName: 'Compañía del Dragón',
        status: 'InProgress',
        currentRound: 1,
        currentTurnIndex: 0,
        activeCombatantId: 'm1',
        activeCombatantName: 'Esqueleto',
        combatants: [
          {
            id: 'm1',
            name: 'Esqueleto',
            initiative: 12,
            healthStatus: 'Bloodied',
            isPlayerCharacter: false,
            sortOrder: 0,
          },
        ],
      },
      combatLog: [
        { id: 'log1', timestamp: '15:01:00', round: 1, type: 'info', message: 'Secreto DM' },
      ],
      spellSlots: null,
    });

    expect(md).toContain('| 1 | Esqueleto | 12 | Bloodied |');
    expect(md).not.toContain('| CA |');
    expect(md).not.toContain('Secreto DM');
  });
});
