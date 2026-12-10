import { describe, it, expect, beforeEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { QuickNpcGeneratorPanel } from './QuickNpcGeneratorPanel';

describe('QuickNpcGeneratorPanel', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('generates and saves an NPC to campaign roster', () => {
    render(<QuickNpcGeneratorPanel partyId="test-party-npcs" />);

    const toggleBtn = screen.getByRole('button', { name: /Generador Rápido de NPCs/i });
    expect(toggleBtn.textContent).toContain('(0)');
    fireEvent.click(toggleBtn);

    fireEvent.click(screen.getByRole('button', { name: /Generar NPC/i }));
    expect(screen.getByRole('button', { name: /Guardar/i })).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: /Guardar/i }));
    expect(toggleBtn.textContent).toContain('(1)');
  });
});
