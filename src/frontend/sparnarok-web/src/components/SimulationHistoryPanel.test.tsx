import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { SimulationHistoryPanel, type SimulationHistoryEntry } from './SimulationHistoryPanel';
import type { MontecarloResultDto } from '../types/dnd';

const makeResult = (winRate: number, rounds: number): MontecarloResultDto => ({
  totalIterations: 1000,
  combatantAWins: Math.round(winRate * 10),
  combatantBWins: 1000 - Math.round(winRate * 10),
  draws: 0,
  combatantAWinRate: winRate,
  combatantBWinRate: 100 - winRate,
  drawRate: 0,
  averageRounds: rounds,
  combatantAAverageDpr: 24.5,
  combatantBAverageDpr: 12.1,
  combatantAName: 'Party Alpha',
  combatantBName: 'Goblins',
  weaponAName: 'Longsword',
  weaponBName: 'Scimitar',
  executionTimeMs: 42,
});

describe('SimulationHistoryPanel', () => {
  it('renders nothing when history is empty', () => {
    const { container } = render(
      <SimulationHistoryPanel
        entries={[]}
        activeResult={null}
        onSelectEntry={vi.fn()}
        onClearHistory={vi.fn()}
      />
    );
    expect(container.firstChild).toBeNull();
  });

  it('displays entries and triggers onSelectEntry and onClearHistory', () => {
    const res1 = makeResult(78.5, 3.4);
    const res2 = makeResult(45.0, 5.2);
    const entries: SimulationHistoryEntry[] = [
      { id: '1', timestamp: '12:01', label: 'Party Alpha vs Goblins', result: res1 },
      { id: '2', timestamp: '12:00', label: 'Party Alpha vs Dragon', result: res2 },
    ];
    const onSelect = vi.fn();
    const onClear = vi.fn();

    render(
      <SimulationHistoryPanel
        entries={entries}
        activeResult={res1}
        onSelectEntry={onSelect}
        onClearHistory={onClear}
      />
    );

    expect(screen.getByTestId('simulation-history-panel')).toHaveTextContent('78.5%');
    expect(screen.getByTestId('simulation-history-panel')).toHaveTextContent('45.0%');

    fireEvent.click(screen.getByRole('button', { name: /Ver|Inspect/i }));
    expect(onSelect).toHaveBeenCalledWith(entries[1]);

    fireEvent.click(screen.getByRole('button', { name: /Limpiar historial|Clear history/i }));
    expect(onClear).toHaveBeenCalledTimes(1);
  });
});
