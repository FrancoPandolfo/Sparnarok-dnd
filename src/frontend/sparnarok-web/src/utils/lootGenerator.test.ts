import { describe, it, expect } from 'vitest';
import { generateDnd2024Loot, type LootCrTier } from './lootGenerator';

describe('generateDnd2024Loot', () => {
  it('generates deterministic hoard loot with coins and unique items for all 4 CR tiers', () => {
    const tiers: LootCrTier[] = ['0-4', '5-10', '11-16', '17+'];
    const fixedRoll = () => 2;

    for (const tier of tiers) {
      const result = generateDnd2024Loot(tier, 'hoard', fixedRoll);
      expect(result.tier).toBe(tier);
      expect(result.mode).toBe('hoard');
      expect(result.totalGoldValue).toBeGreaterThan(0);
      expect(result.items.length).toBeGreaterThanOrEqual(2);
      const uniqueNames = new Set(result.items.map((i) => i.name));
      expect(uniqueNames.size).toBe(result.items.length);
    }
  });

  it('scales coin value significantly higher for CR 17+ hoard than CR 0-4 individual', () => {
    const low = generateDnd2024Loot('0-4', 'individual', () => 3);
    const high = generateDnd2024Loot('17+', 'hoard', () => 3);

    expect(high.totalGoldValue).toBeGreaterThan(low.totalGoldValue * 100);
    expect(high.coins.platinumPieces).toBeGreaterThan(0);
  });

  it('respects individual treasure item chance (0 items on low roll, 1 item on high roll)', () => {
    const noItem = generateDnd2024Loot('5-10', 'individual', () => 1);
    const withItem = generateDnd2024Loot('5-10', 'individual', (sides) => sides);

    expect(noItem.items).toHaveLength(0);
    expect(withItem.items).toHaveLength(1);
  });
});
