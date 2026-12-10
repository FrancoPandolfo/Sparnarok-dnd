import { describe, it, expect } from 'vitest';
import {
  advanceCampaignTime,
  formatClockTime,
  getTimeOfDaySegment,
  rollRandomWeather,
} from './campaignClock';

describe('campaignClock utility', () => {
  it('advances minutes, hours, and rolls over days accurately', () => {
    const start = { day: 1, hour: 23, minute: 50, weather: 'clear' as const };
    const after20 = advanceCampaignTime(start, 20);
    expect(after20).toEqual({ day: 2, hour: 0, minute: 10, weather: 'clear' });
    expect(formatClockTime(after20.hour, after20.minute)).toBe('00:10');

    const afterLongRest = advanceCampaignTime(after20, 480); // +8h
    expect(afterLongRest).toEqual({ day: 2, hour: 8, minute: 10, weather: 'clear' });
  });

  it('maps hours to time-of-day segments and rolls weather deterministically', () => {
    expect(getTimeOfDaySegment(6)).toBe('dawn');
    expect(getTimeOfDaySegment(10)).toBe('morning');
    expect(getTimeOfDaySegment(15)).toBe('afternoon');
    expect(getTimeOfDaySegment(19)).toBe('evening');
    expect(getTimeOfDaySegment(23)).toBe('night');

    expect(rollRandomWeather(() => 0)).toBe('clear');
    expect(rollRandomWeather(() => 0.99)).toBe('snow');
  });
});
