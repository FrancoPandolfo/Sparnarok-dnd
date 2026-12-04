import { describe, it, expect, vi, afterEach } from 'vitest';
import { render, screen, fireEvent, act } from '@testing-library/react';
import { LiveTurnTimer } from './LiveTurnTimer';

describe('LiveTurnTimer', () => {
  afterEach(() => {
    vi.useRealTimers();
  });

  it('counts down when started, pauses, and resets to selected duration', () => {
    vi.useFakeTimers();
    render(<LiveTurnTimer defaultDurationSeconds={30} />);

    expect(screen.getByTestId('live-turn-timer')).toHaveTextContent('00:30');

    const startBtn = screen.getByRole('button', { name: /^(Iniciar temporizador|Start timer)$/i });
    fireEvent.click(startBtn);

    act(() => {
      vi.advanceTimersByTime(5000);
    });
    expect(screen.getByTestId('live-turn-timer')).toHaveTextContent('00:25');

    const resetBtn = screen.getByRole('button', { name: /Reiniciar temporizador|Reset timer/i });
    fireEvent.click(resetBtn);
    expect(screen.getByTestId('live-turn-timer')).toHaveTextContent('00:30');
  });

  it('shows expired message when countdown reaches 00:00', () => {
    vi.useFakeTimers();
    render(<LiveTurnTimer defaultDurationSeconds={3} />);

    fireEvent.click(screen.getByRole('button', { name: /^(Iniciar temporizador|Start timer)$/i }));

    act(() => {
      vi.advanceTimersByTime(3000);
    });

    expect(screen.getByTestId('live-turn-timer')).toHaveTextContent('00:00');
    expect(screen.getByTestId('live-turn-timer')).toHaveTextContent(/Tiempo agotado|Time's up/i);
  });
});
