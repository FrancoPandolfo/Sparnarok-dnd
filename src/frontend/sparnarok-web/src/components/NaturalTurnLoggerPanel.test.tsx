import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { NaturalTurnLoggerPanel } from './NaturalTurnLoggerPanel';
import { ToastProvider } from '../context/ToastContext';

const combatants = [
  { id: 'hero-1', name: 'Thalion', isPlayerCharacter: true, conditions: null },
  { id: 'enemy-1', name: 'Adult White Dragon', isPlayerCharacter: false, conditions: 'Poisoned' },
];

describe('NaturalTurnLoggerPanel Component Suite', () => {
  it('interprets Spanish turn text, shows editable preview, and applies HP + conditions', async () => {
    const onApply = vi.fn().mockResolvedValue(undefined);

    render(
      <ToastProvider>
        <NaturalTurnLoggerPanel combatants={combatants} onApplyTurn={onApply} />
      </ToastProvider>
    );

    fireEvent.change(document.getElementById('natural-turn-input')!, {
      target: { value: 'el dragon blanco se comio 24 de daño y esta stunneado' },
    });
    fireEvent.click(document.getElementById('natural-turn-parse-btn')!);

    const preview = screen.getByTestId('natural-turn-preview');
    expect(preview).toHaveTextContent('-24 HP');
    expect(preview).toHaveTextContent('+Stunned');
    expect((document.getElementById('natural-turn-target-select') as HTMLSelectElement).value).toBe('enemy-1');

    fireEvent.click(document.getElementById('natural-turn-apply-btn')!);

    await waitFor(() => {
      expect(onApply).toHaveBeenCalledWith(
        'enemy-1',
        -24,
        'Poisoned,Stunned',
        expect.stringContaining('Adult White Dragon')
      );
    });
  });

  it('shows inline warning when text contains no recognizable combat changes', () => {
    render(
      <ToastProvider>
        <NaturalTurnLoggerPanel combatants={combatants} onApplyTurn={vi.fn()} />
      </ToastProvider>
    );

    fireEvent.change(document.getElementById('natural-turn-input')!, {
      target: { value: 'solo texto cualquiera' },
    });
    fireEvent.click(document.getElementById('natural-turn-parse-btn')!);

    expect(screen.getByTestId('natural-turn-parse-error')).toBeInTheDocument();
  });

  it('shows error toast when onApplyTurn rejects (ADR-0021)', async () => {
    const onApply = vi.fn().mockRejectedValue(new Error('SignalR desconectado'));

    render(
      <ToastProvider>
        <NaturalTurnLoggerPanel combatants={combatants} onApplyTurn={onApply} />
      </ToastProvider>
    );

    fireEvent.change(document.getElementById('natural-turn-input')!, {
      target: { value: 'Thalion -10 hp' },
    });
    fireEvent.click(document.getElementById('natural-turn-parse-btn')!);
    fireEvent.click(document.getElementById('natural-turn-apply-btn')!);

    await waitFor(() => {
      expect(screen.getByTestId('toast-error')).toHaveTextContent('SignalR desconectado');
    });
  });
});
