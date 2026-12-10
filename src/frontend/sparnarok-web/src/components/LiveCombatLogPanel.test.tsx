import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { LiveCombatLogPanel } from './LiveCombatLogPanel';
import {
  formatLiveCombatLogMarkdown,
  type LiveCombatLogEntry,
} from '../utils/liveCombatLog';

describe('LiveCombatLogPanel', () => {
  it('formats combat log entries as Markdown', () => {
    const entries: LiveCombatLogEntry[] = [
      { id: '1', timestamp: '13:01', round: 1, type: 'damage', message: 'Goblin recibió 8 de daño.' },
      { id: '2', timestamp: '13:02', round: 2, type: 'turn', message: 'Inicio de turno: Valeros.' },
    ];
    const md = formatLiveCombatLogMarkdown(entries, 'La Compañía');
    expect(md).toContain('# Registro de Combate en Vivo — La Compañía');
    expect(md).toContain('Total de eventos: 2');
    expect(md).toContain('**[13:01] (Ronda 1)** Goblin recibió 8 de daño.');
  });

  it('renders entries and invokes onClearLog', () => {
    const onClear = vi.fn();
    const entries: LiveCombatLogEntry[] = [
      { id: '1', timestamp: '13:05', round: 1, type: 'heal', message: 'Valeros recuperó 5 HP.' },
    ];
    render(<LiveCombatLogPanel entries={entries} partyName="Test Party" onClearLog={onClear} />);

    expect(screen.getByTestId('live-combat-log-panel')).toHaveTextContent('Valeros recuperó 5 HP.');
    fireEvent.click(screen.getByRole('button', { name: /Limpiar|Clear/i }));
    expect(onClear).toHaveBeenCalledTimes(1);
  });
});
