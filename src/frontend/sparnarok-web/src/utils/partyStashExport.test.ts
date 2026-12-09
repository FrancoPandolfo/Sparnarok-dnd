import { describe, it, expect } from 'vitest';
import { formatPartyStashJson, formatPartyStashMarkdown } from './partyStashExport';
import type { PartyFundDto, StashItemDto } from '../types/stash';

const sampleItems: StashItemDto[] = [
  {
    id: 'i1',
    partyId: 'p1',
    name: 'Potion of Healing',
    quantity: 3,
    weight: 0.5,
    description: 'Restores 2d4+2 HP.',
    rarity: 'Common',
    itemType: 'Potion',
    isOfficialSrd: true,
    createdAt: '2026-01-01T00:00:00Z',
  },
];

const sampleFunds: PartyFundDto = {
  partyId: 'p1',
  platinumPieces: 2,
  goldPieces: 150,
  electrumPieces: 0,
  silverPieces: 40,
  copperPieces: 12,
  totalGoldEquivalent: 174.12,
};

describe('partyStashExport', () => {
  it('formats party stash as structured JSON', () => {
    const json = formatPartyStashJson('La Compañía', sampleItems, sampleFunds, 1.5);
    const parsed = JSON.parse(json);

    expect(parsed.partyName).toBe('La Compañía');
    expect(parsed.totalWeightLb).toBe(1.5);
    expect(parsed.funds.gold).toBe(150);
    expect(parsed.items).toHaveLength(1);
    expect(parsed.items[0].name).toBe('Potion of Healing');
  });

  it('formats party stash as Markdown with funds table and items table', () => {
    const md = formatPartyStashMarkdown('La Compañía', sampleItems, sampleFunds, 1.5);

    expect(md).toContain('# Inventario de Party — La Compañía');
    expect(md).toContain('**Peso total:** 1.5 lb');
    expect(md).toContain('| 2 | 150 | 0 | 40 | 12 |');
    expect(md).toContain('| Potion of Healing | 3 | 1.5 | Potion | Common |');
  });
});
