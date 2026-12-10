import { describe, it, expect, beforeEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { SpellSlotsPanel } from './SpellSlotsPanel';

describe('SpellSlotsPanel', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('expands, toggles a spell slot, and restores all slots on Long Rest', () => {
    render(<SpellSlotsPanel partyId="test-party-slots" />);

    const toggleBtn = screen.getByRole('button', { name: /Espacios de Conjuro/i });
    expect(toggleBtn.textContent).toContain('(9/9)');
    fireEvent.click(toggleBtn);

    const slotBtn = screen.getByRole('button', { name: 'Slot 1-1' });
    fireEvent.click(slotBtn);
    expect(toggleBtn.textContent).toContain('(8/9)');

    const restoreBtn = screen.getByRole('button', { name: /Restaurar Todos/i });
    fireEvent.click(restoreBtn);
    expect(toggleBtn.textContent).toContain('(9/9)');
  });
});
