import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { QuickDiceRoller } from './QuickDiceRoller';

describe('QuickDiceRoller', () => {
  it('rolls d20 with modifier and triggers onRoll callback', () => {
    const onRoll = vi.fn();
    render(<QuickDiceRoller onRoll={onRoll} rollFn={() => 15} />);

    fireEvent.change(screen.getByLabelText(/^Mod$/i), { target: { value: '3' } });
    fireEvent.click(screen.getByRole('button', { name: 'd20' }));

    expect(screen.getByTestId('quick-dice-result')).toHaveTextContent('1d20 + 3 = 18 (15)');
    expect(onRoll).toHaveBeenCalledWith(expect.stringContaining('1d20 + 3 = 18'));
  });

  it('supports Advantage (2d20 taking highest) and flags Natural 20', () => {
    const rolls = [7, 20];
    let idx = 0;
    render(<QuickDiceRoller rollFn={() => rolls[idx++]} />);

    fireEvent.change(screen.getByLabelText(/Modo d20|d20 Mode/i), { target: { value: 'advantage' } });
    fireEvent.click(screen.getByRole('button', { name: 'd20' }));

    const res = screen.getByTestId('quick-dice-result');
    expect(res).toHaveTextContent('20 NATURAL');
    expect(res).toHaveTextContent('= 20');
  });
});
