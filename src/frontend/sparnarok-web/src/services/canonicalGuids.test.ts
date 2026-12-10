import { describe, it, expect, vi, afterEach } from 'vitest';
import {
  apiClient,
  CANONICAL_ARMORS,
  CANONICAL_MASTERIES,
  CANONICAL_WEAPONS,
  INITIAL_CREATURES,
} from './apiClient';

const HEX_UUID_REGEX = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

describe('Canonical catalog GUIDs & Montecarlo payload sanitization', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('ensures every canonical fallback ID is a valid hexadecimal UUID accepted by .NET Guid deserialization', () => {
    for (const weapon of CANONICAL_WEAPONS) {
      expect(weapon.id, `Weapon "${weapon.name}" has invalid GUID`).toMatch(HEX_UUID_REGEX);
    }
    for (const armor of CANONICAL_ARMORS) {
      expect(armor.id, `Armor "${armor.name}" has invalid GUID`).toMatch(HEX_UUID_REGEX);
    }
    for (const mastery of CANONICAL_MASTERIES) {
      expect(mastery.id, `Mastery "${mastery.name}" has invalid GUID`).toMatch(HEX_UUID_REGEX);
    }
    for (const creature of INITIAL_CREATURES) {
      expect(creature.id, `Creature "${creature.name}" has invalid GUID`).toMatch(HEX_UUID_REGEX);
      for (const action of creature.actions || []) {
        expect(action.id, `Action "${action.name}" has invalid GUID`).toMatch(HEX_UUID_REGEX);
      }
    }
  });

  it('strips empty weaponId strings before sending POST /api/simulation/montecarlo', async () => {
    let sentBody: Record<string, unknown> | null = null;
    vi.spyOn(globalThis, 'fetch').mockImplementationOnce(async (_url, init) => {
      sentBody = JSON.parse(String(init?.body || '{}'));
      return new Response(
        JSON.stringify({
          combatantAName: 'Hero',
          combatantBName: 'Goblin',
          weaponAName: 'DPR',
          weaponBName: 'Longsword',
          totalIterations: 100,
          combatantAWins: 80,
          combatantBWins: 20,
          draws: 0,
          combatantAWinRate: 80,
          combatantBWinRate: 20,
          drawRate: 0,
          averageRounds: 2.5,
          combatantAAverageDpr: 15,
          combatantBAverageDpr: 5,
          executionTimeMs: 10,
        }),
        { status: 200, headers: { 'Content-Type': 'application/json' } }
      );
    });

    await apiClient.runMontecarlo({
      teamA: [{ creatureId: 'b0000001-0000-0000-0000-000000000001', weaponId: '' }],
      teamB: [{ creatureId: 'b0000001-0000-0000-0000-000000000002', weaponId: 'd0000001-0000-0000-0000-000000000001' }],
      weaponAId: '',
      weaponBId: 'd0000001-0000-0000-0000-000000000001',
      iterations: 100,
    });

    expect(sentBody).not.toBeNull();
    const teamA = (sentBody as any).teamA;
    expect(teamA[0].weaponId).toBeUndefined();
    expect((sentBody as any).weaponAId).toBeUndefined();
  });
});
