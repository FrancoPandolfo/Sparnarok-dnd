import { describe, it, expect } from 'vitest';
import {
  getXpProgressInfo,
  splitXpPerPlayer,
  awardPartyXp,
} from './partyXpTracker';

describe('partyXpTracker D&D 2024 utility', () => {
  it('computes accurate levels and progress percentages across D&D 2024 thresholds', () => {
    expect(getXpProgressInfo(0)).toMatchObject({ level: 1, nextLevelXp: 300, xpToNextLevel: 300, progressPercent: 0 });
    expect(getXpProgressInfo(150)).toMatchObject({ level: 1, progressPercent: 50 });
    expect(getXpProgressInfo(300)).toMatchObject({ level: 2, nextLevelXp: 900, xpToNextLevel: 600, progressPercent: 0 });
    expect(getXpProgressInfo(6500)).toMatchObject({ level: 5, nextLevelXp: 14000 });
    expect(getXpProgressInfo(400000)).toMatchObject({ level: 20, nextLevelXp: null, xpToNextLevel: 0, progressPercent: 100 });
  });

  it('splits XP evenly per player and detects level-ups on awardPartyXp', () => {
    expect(splitXpPerPlayer(1000, 4)).toBe(250);
    expect(splitXpPerPlayer(1000, 0)).toBe(1000);

    const res = awardPartyXp({ totalXp: 200, history: [] }, 150, 'Goblin Ambush');
    expect(res.leveledUp).toBe(true);
    expect(res.newLevel).toBe(2);
    expect(res.nextState.totalXp).toBe(350);
    expect(res.nextState.history).toHaveLength(1);
    expect(res.nextState.history[0].reason).toBe('Goblin Ambush');
  });
});
