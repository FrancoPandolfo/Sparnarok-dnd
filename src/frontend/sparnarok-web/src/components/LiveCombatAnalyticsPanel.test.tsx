import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import { LiveCombatAnalyticsPanel } from './LiveCombatAnalyticsPanel';
import type { LiveCombatantView } from '../utils/liveCombatAnalytics';

const sampleCombatants: LiveCombatantView[] = [
  {
    id: 'h-1',
    name: 'Valeros',
    initiative: 18,
    armorClass: 17,
    isPlayerCharacter: true,
    isVisibleToPlayers: true,
    currentHp: 24,
    maxHp: 30,
  },
  {
    id: 'e-1',
    name: 'Orc Captain',
    initiative: 14,
    armorClass: 15,
    isPlayerCharacter: false,
    isVisibleToPlayers: true,
    currentHp: 10,
    maxHp: 40,
  },
  {
    id: 'e-hidden',
    name: 'Hidden Assassin',
    initiative: 12,
    armorClass: 16,
    isPlayerCharacter: false,
    isVisibleToPlayers: false,
    currentHp: 35,
    maxHp: 35,
  },
];

describe('LiveCombatAnalyticsPanel Component Suite', () => {
  it('shows enemy HP pool and hidden enemy count for Dungeon Master', () => {
    render(
      <LiveCombatAnalyticsPanel combatants={sampleCombatants} currentRound={3} isDm={true} />
    );

    expect(screen.getByText('#3')).toBeInTheDocument();
    expect(screen.getByText(/Pool HP Enemigo/i)).toBeInTheDocument();
    expect(screen.getByText(/45\/75/)).toBeInTheDocument();
    expect(screen.getByText(/👁️‍🗨️ 1/)).toBeInTheDocument();
  });

  it('hides enemy HP pool and hidden enemy count for Player (asymmetric projection)', () => {
    render(
      <LiveCombatAnalyticsPanel combatants={sampleCombatants} currentRound={3} isDm={false} />
    );

    expect(screen.getByText('#3')).toBeInTheDocument();
    expect(screen.queryByText(/Pool HP Enemigo/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/45\/75/)).not.toBeInTheDocument();
    expect(screen.queryByText(/👁️‍🗨️/)).not.toBeInTheDocument();
  });
});
