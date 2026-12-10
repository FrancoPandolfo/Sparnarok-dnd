import type { CreateStashItemRequestDto } from '../types/stash';

export type LootCrTier = '0-4' | '5-10' | '11-16' | '17+';
export type LootMode = 'individual' | 'hoard';

export interface GeneratedLootCoins {
  copperPieces: number;
  silverPieces: number;
  electrumPieces: number;
  goldPieces: number;
  platinumPieces: number;
}

export interface GeneratedLootResult {
  tier: LootCrTier;
  mode: LootMode;
  coins: GeneratedLootCoins;
  items: CreateStashItemRequestDto[];
  totalGoldValue: number;
}

type RollFn = (sides: number) => number;

const defaultRoll: RollFn = (sides) => Math.floor(Math.random() * sides) + 1;

function rollDice(count: number, sides: number, rollFn: RollFn): number {
  let total = 0;
  for (let i = 0; i < count; i += 1) {
    total += Math.max(1, Math.min(sides, rollFn(sides)));
  }
  return total;
}

const LOOT_TABLES: Record<LootCrTier, readonly CreateStashItemRequestDto[]> = {
  '0-4': [
    {
      name: 'Potion of Healing',
      quantity: 1,
      weight: 0.5,
      description: 'Restores 2d4 + 2 hit points when consumed.',
      rarity: 'Common',
      itemType: 'Potion',
      isOfficialSrd: true,
    },
    {
      name: 'Spell Scroll (1st Level)',
      quantity: 1,
      weight: 0,
      description: 'Contains a 1st-level arcane or divine spell ready to cast.',
      rarity: 'Common',
      itemType: 'Scroll',
      isOfficialSrd: true,
    },
    {
      name: 'Bag of Holding',
      quantity: 1,
      weight: 15,
      description: 'Interior space holds up to 500 pounds, always weighing 15 pounds.',
      rarity: 'Uncommon',
      itemType: 'Wondrous Item',
      isOfficialSrd: true,
    },
    {
      name: 'Silvered Dagger',
      quantity: 1,
      weight: 1,
      description: 'A finely balanced dagger coated in alchemical silver.',
      rarity: 'Common',
      itemType: 'Weapon',
      isOfficialSrd: false,
    },
    {
      name: 'Carved Bone Statuette (25 GP)',
      quantity: 1,
      weight: 0.5,
      description: 'Art object worth 25 GP to collectors and merchants.',
      rarity: 'Common',
      itemType: 'Treasure',
      isOfficialSrd: false,
    },
  ],
  '5-10': [
    {
      name: 'Potion of Greater Healing',
      quantity: 1,
      weight: 0.5,
      description: 'Restores 4d4 + 4 hit points when consumed.',
      rarity: 'Uncommon',
      itemType: 'Potion',
      isOfficialSrd: true,
    },
    {
      name: 'Cloak of Protection',
      quantity: 1,
      weight: 1,
      description: 'Grants +1 bonus to AC and saving throws while attuned.',
      rarity: 'Uncommon',
      itemType: 'Wondrous Item',
      isOfficialSrd: true,
    },
    {
      name: 'Weapon +1',
      quantity: 1,
      weight: 3,
      description: 'Magic weapon granting +1 to attack and damage rolls.',
      rarity: 'Uncommon',
      itemType: 'Weapon',
      isOfficialSrd: true,
    },
    {
      name: 'Ring of Resistance',
      quantity: 1,
      weight: 0,
      description: 'Grants resistance to one elemental damage type while attuned.',
      rarity: 'Rare',
      itemType: 'Ring',
      isOfficialSrd: true,
    },
    {
      name: 'Gold Goblet Set with Emeralds (250 GP)',
      quantity: 1,
      weight: 1,
      description: 'Art object worth 250 GP.',
      rarity: 'Uncommon',
      itemType: 'Treasure',
      isOfficialSrd: false,
    },
  ],
  '11-16': [
    {
      name: 'Potion of Superior Healing',
      quantity: 1,
      weight: 0.5,
      description: 'Restores 8d4 + 8 hit points when consumed.',
      rarity: 'Rare',
      itemType: 'Potion',
      isOfficialSrd: true,
    },
    {
      name: 'Amulet of Health',
      quantity: 1,
      weight: 0.5,
      description: 'Sets your Constitution score to 19 while attuned.',
      rarity: 'Rare',
      itemType: 'Wondrous Item',
      isOfficialSrd: true,
    },
    {
      name: 'Armor +2',
      quantity: 1,
      weight: 20,
      description: 'Grants a +2 bonus to Armor Class.',
      rarity: 'Very Rare',
      itemType: 'Armor',
      isOfficialSrd: true,
    },
    {
      name: 'Flame Tongue Longsword',
      quantity: 1,
      weight: 3,
      description: 'Ignites with magical fire dealing an extra 2d6 fire damage on a hit.',
      rarity: 'Rare',
      itemType: 'Weapon',
      isOfficialSrd: true,
    },
    {
      name: 'Platinum Crown with Sapphires (750 GP)',
      quantity: 1,
      weight: 2,
      description: 'Royal art object worth 750 GP.',
      rarity: 'Rare',
      itemType: 'Treasure',
      isOfficialSrd: false,
    },
  ],
  '17+': [
    {
      name: 'Potion of Supreme Healing',
      quantity: 1,
      weight: 0.5,
      description: 'Restores 10d4 + 20 hit points when consumed.',
      rarity: 'Very Rare',
      itemType: 'Potion',
      isOfficialSrd: true,
    },
    {
      name: 'Ring of Three Wishes',
      quantity: 1,
      weight: 0,
      description: 'Contains 1d3 charges to cast the Wish spell.',
      rarity: 'Legendary',
      itemType: 'Ring',
      isOfficialSrd: true,
    },
    {
      name: 'Holy Avenger',
      quantity: 1,
      weight: 3,
      description: '+3 magic sword dealing +2d10 radiant damage to fiends and undead.',
      rarity: 'Legendary',
      itemType: 'Weapon',
      isOfficialSrd: true,
    },
    {
      name: 'Robe of the Archmagi',
      quantity: 1,
      weight: 4,
      description: 'Base AC 15 + Dex, advantage on saves vs spells, +2 spell attack and DC.',
      rarity: 'Legendary',
      itemType: 'Wondrous Item',
      isOfficialSrd: true,
    },
    {
      name: 'Star Ruby (5,000 GP)',
      quantity: 1,
      weight: 0.1,
      description: 'Flawless gemstone worth 5,000 GP.',
      rarity: 'Very Rare',
      itemType: 'Treasure',
      isOfficialSrd: false,
    },
  ],
};

/**
 * Genera botín (monedas y objetos/tesoros) siguiendo los 4 Tiers de CR de D&D 5e (2024)
 * en modalidad Individual o Guarida (Hoard).
 */
export function generateDnd2024Loot(
  tier: LootCrTier,
  mode: LootMode,
  rollFn: RollFn = defaultRoll
): GeneratedLootResult {
  const coins: GeneratedLootCoins = {
    copperPieces: 0,
    silverPieces: 0,
    electrumPieces: 0,
    goldPieces: 0,
    platinumPieces: 0,
  };

  if (mode === 'individual') {
    switch (tier) {
      case '0-4':
        coins.copperPieces = rollDice(3, 6, rollFn);
        coins.silverPieces = rollDice(2, 6, rollFn);
        coins.goldPieces = rollDice(1, 6, rollFn);
        break;
      case '5-10':
        coins.silverPieces = rollDice(4, 6, rollFn) * 5;
        coins.goldPieces = rollDice(3, 6, rollFn) * 10;
        break;
      case '11-16':
        coins.goldPieces = rollDice(4, 6, rollFn) * 50;
        coins.platinumPieces = rollDice(2, 6, rollFn) * 5;
        break;
      case '17+':
        coins.goldPieces = rollDice(2, 6, rollFn) * 200;
        coins.platinumPieces = rollDice(3, 6, rollFn) * 25;
        break;
    }
  } else {
    // Hoard (Guarida)
    switch (tier) {
      case '0-4':
        coins.copperPieces = rollDice(6, 6, rollFn) * 100;
        coins.silverPieces = rollDice(3, 6, rollFn) * 100;
        coins.goldPieces = rollDice(2, 6, rollFn) * 10;
        break;
      case '5-10':
        coins.copperPieces = rollDice(2, 6, rollFn) * 100;
        coins.silverPieces = rollDice(2, 6, rollFn) * 1000;
        coins.goldPieces = rollDice(6, 6, rollFn) * 100;
        coins.platinumPieces = rollDice(3, 6, rollFn) * 10;
        break;
      case '11-16':
        coins.goldPieces = rollDice(4, 6, rollFn) * 1000;
        coins.platinumPieces = rollDice(5, 6, rollFn) * 100;
        break;
      case '17+':
        coins.goldPieces = rollDice(12, 6, rollFn) * 1000;
        coins.platinumPieces = rollDice(8, 6, rollFn) * 1000;
        break;
    }
  }

  const pool = LOOT_TABLES[tier];
  const itemCount = mode === 'hoard' ? Math.min(pool.length, rollDice(1, 3, rollFn) + 1) : rollFn(100) > 65 ? 1 : 0;
  const items: CreateStashItemRequestDto[] = [];
  const usedIndices = new Set<number>();

  for (let i = 0; i < itemCount; i += 1) {
    let idx = (rollFn(pool.length) - 1) % pool.length;
    if (idx < 0) idx = 0;
    let attempts = 0;
    while (usedIndices.has(idx) && attempts < pool.length) {
      idx = (idx + 1) % pool.length;
      attempts += 1;
    }
    usedIndices.add(idx);
    items.push({ ...pool[idx] });
  }

  const totalGoldValue = Number(
    (
      coins.copperPieces * 0.01 +
      coins.silverPieces * 0.1 +
      coins.electrumPieces * 0.5 +
      coins.goldPieces +
      coins.platinumPieces * 10
    ).toFixed(2)
  );

  return {
    tier,
    mode,
    coins,
    items,
    totalGoldValue,
  };
}
