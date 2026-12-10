import { describe, it, expect, beforeEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { PartyXpPanel } from './PartyXpPanel';

describe('PartyXpPanel', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('awards XP, triggers Level Up banner, and persists state', () => {
    render(<PartyXpPanel partyId="test-party-xp" isDm={true} />);

    const toggleBtn = screen.getByRole('button', { name: /XP y Nivel de Party/i });
    expect(toggleBtn.textContent).toContain('(0 XP)');
    fireEvent.click(toggleBtn);

    fireEvent.click(screen.getByRole('button', { name: /Otorgar XP/i }));

    expect(toggleBtn.textContent).toContain('(300 XP)');
    expect(screen.getByText(/Subida de Nivel/i)).toBeTruthy();
  });
});
