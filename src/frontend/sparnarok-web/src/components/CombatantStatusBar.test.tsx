import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { CombatantStatusBar } from './CombatantStatusBar';
import { serializeCombatantStatus } from '../utils/liveCombatConditions';

describe('CombatantStatusBar Component Suite', () => {
  it('returns null when read-only and no badges are active', () => {
    const { container } = render(
      <CombatantStatusBar
        combatantId="c-1"
        conditions={null}
        isPlayerCharacter={false}
        currentHp={20}
        canEdit={false}
        onUpdateConditions={vi.fn()}
      />
    );
    expect(container.firstChild).toBeNull();
  });

  it('renders Temp HP, Concentration, active condition, and Death Saves at 0 HP', () => {
    const encoded = serializeCombatantStatus({
      conditions: ['poisoned'],
      isConcentrating: true,
      tempHp: 8,
      deathSaves: { successes: 1, failures: 2 },
    });

    render(
      <CombatantStatusBar
        combatantId="hero-1"
        conditions={encoded}
        isPlayerCharacter={true}
        currentHp={0}
        canEdit={false}
        onUpdateConditions={vi.fn()}
      />
    );

    expect(screen.getByText(/\+8 Temp HP/i)).toBeInTheDocument();
    expect(screen.getByText(/Concentración/i)).toBeInTheDocument();
    expect(screen.getByText(/✓ 1\/3/)).toBeInTheDocument();
    expect(screen.getByText(/✕ 2\/3/)).toBeInTheDocument();
  });

  it('opens picker, toggles concentration, and increments death save when editable', () => {
    const onUpdate = vi.fn();
    render(
      <CombatantStatusBar
        combatantId="hero-2"
        conditions={null}
        isPlayerCharacter={true}
        currentHp={0}
        canEdit={true}
        onUpdateConditions={onUpdate}
      />
    );

    // Increment death save success
    const plusButtons = screen.getAllByRole('button', { name: '+1' });
    fireEvent.click(plusButtons[0]);
    expect(onUpdate).toHaveBeenCalledTimes(1);
    expect(onUpdate.mock.calls[0][1]).toContain('DS:1/0');

    // Open conditions picker and toggle concentration
    fireEvent.click(screen.getByRole('button', { name: /\+ Estados/i }));
    fireEvent.click(screen.getByRole('button', { name: /Concentración/i }));
    expect(onUpdate).toHaveBeenCalledTimes(2);
    expect(onUpdate.mock.calls[1][1]).toContain('Concentrating');
  });
});
