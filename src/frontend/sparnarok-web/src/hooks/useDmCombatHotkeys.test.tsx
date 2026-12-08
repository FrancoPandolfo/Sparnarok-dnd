import { describe, it, expect, vi } from 'vitest';
import { render, fireEvent } from '@testing-library/react';
import { useDmCombatHotkeys } from './useDmCombatHotkeys';

function TestHarness(props: {
  enabled: boolean;
  onNextTurn: () => void;
  onPreviousTurn: () => void;
  onToggleTimer: () => void;
}) {
  useDmCombatHotkeys(props);
  return <input data-testid="text-input" />;
}

describe('useDmCombatHotkeys', () => {
  it('fires callbacks on N, P, ArrowRight, ArrowLeft, and T when enabled', () => {
    const onNextTurn = vi.fn();
    const onPreviousTurn = vi.fn();
    const onToggleTimer = vi.fn();

    render(
      <TestHarness
        enabled={true}
        onNextTurn={onNextTurn}
        onPreviousTurn={onPreviousTurn}
        onToggleTimer={onToggleTimer}
      />
    );

    fireEvent.keyDown(window, { key: 'n' });
    fireEvent.keyDown(window, { key: 'ArrowRight' });
    fireEvent.keyDown(window, { key: 'p' });
    fireEvent.keyDown(window, { key: 'ArrowLeft' });
    fireEvent.keyDown(window, { key: 't' });

    expect(onNextTurn).toHaveBeenCalledTimes(2);
    expect(onPreviousTurn).toHaveBeenCalledTimes(2);
    expect(onToggleTimer).toHaveBeenCalledTimes(1);
  });

  it('ignores hotkeys when typing inside an input or when disabled', () => {
    const onNextTurn = vi.fn();
    const onPreviousTurn = vi.fn();
    const onToggleTimer = vi.fn();

    const { getByTestId, rerender } = render(
      <TestHarness
        enabled={true}
        onNextTurn={onNextTurn}
        onPreviousTurn={onPreviousTurn}
        onToggleTimer={onToggleTimer}
      />
    );

    const input = getByTestId('text-input');
    fireEvent.keyDown(input, { key: 'n' });
    expect(onNextTurn).not.toHaveBeenCalled();

    rerender(
      <TestHarness
        enabled={false}
        onNextTurn={onNextTurn}
        onPreviousTurn={onPreviousTurn}
        onToggleTimer={onToggleTimer}
      />
    );
    fireEvent.keyDown(window, { key: 'n' });
    expect(onNextTurn).not.toHaveBeenCalled();
  });
});
