import { describe, it, expect } from 'vitest';
import type { LiveCombatantDmDto, LiveCombatantPlayerDto } from '../types/liveCombat';
import { computeLiveCombatAnalytics } from './liveCombatAnalytics';

describe('computeLiveCombatAnalytics', () => {
  it('computes full HP, survival, bloodied and hidden enemy metrics for DM', () => {
    const dmRoster: LiveCombatantDmDto[] = [
      {
        id: 'h1',
        name: 'Valeria',
        initiative: 18,
        maxHp: 50,
        currentHp: 40,
        armorClass: 18,
        isPlayerCharacter: true,
        isVisibleToPlayers: true,
      },
      {
        id: 'h2',
        name: 'Lyra',
        initiative: 15,
        maxHp: 30,
        currentHp: 0,
        armorClass: 15,
        isPlayerCharacter: true,
        isVisibleToPlayers: true,
      },
      {
        id: 'm1',
        name: 'Goblin Boss',
        initiative: 12,
        maxHp: 40,
        currentHp: 15,
        armorClass: 16,
        isPlayerCharacter: false,
        isVisibleToPlayers: true,
      },
      {
        id: 'm2',
        name: 'Shadow Assassin',
        initiative: 10,
        maxHp: 60,
        currentHp: 60,
        armorClass: 17,
        isPlayerCharacter: false,
        isVisibleToPlayers: false,
      },
    ];

    const stats = computeLiveCombatAnalytics(dmRoster, true);

    expect(stats.heroesTotal).toBe(2);
    expect(stats.heroesAlive).toBe(1);
    expect(stats.heroSurvivalRate).toBe(50);
    expect(stats.heroHpCurrent).toBe(40);
    expect(stats.heroHpMax).toBe(80);
    expect(stats.heroHpPercent).toBe(50);
    expect(stats.enemiesTotal).toBe(2);
    expect(stats.enemiesAlive).toBe(2);
    expect(stats.enemiesBloodied).toBe(1);
    expect(stats.enemiesDown).toBe(0);
    expect(stats.enemyHpCurrent).toBe(75);
    expect(stats.enemyHpMax).toBe(100);
    expect(stats.enemyHpPercent).toBe(75);
    expect(stats.hiddenEnemiesCount).toBe(1);
  });

  it('redacts exact enemy HP for Player view while keeping qualitative counts', () => {
    const playerRoster: LiveCombatantPlayerDto[] = [
      {
        id: 'h1',
        name: 'Valeria',
        initiative: 18,
        maxHp: 50,
        currentHp: 50,
        isPlayerCharacter: true,
        healthStatus: 'Healthy',
      },
      {
        id: 'm1',
        name: 'Goblin Boss',
        initiative: 12,
        maxHp: null,
        currentHp: null,
        isPlayerCharacter: false,
        healthStatus: 'Bloodied',
      },
      {
        id: 'm2',
        name: 'Goblin Scout',
        initiative: 8,
        maxHp: null,
        currentHp: null,
        isPlayerCharacter: false,
        healthStatus: 'Down',
      },
    ];

    const stats = computeLiveCombatAnalytics(playerRoster, false);

    expect(stats.heroesAlive).toBe(1);
    expect(stats.heroSurvivalRate).toBe(100);
    expect(stats.enemiesTotal).toBe(2);
    expect(stats.enemiesAlive).toBe(1);
    expect(stats.enemiesBloodied).toBe(1);
    expect(stats.enemiesDown).toBe(1);
    expect(stats.enemyHpCurrent).toBeNull();
    expect(stats.enemyHpMax).toBeNull();
    expect(stats.enemyHpPercent).toBeNull();
    expect(stats.hiddenEnemiesCount).toBe(0);
  });
});
