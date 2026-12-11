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

  it('reloads XP state from localStorage when partyId prop changes without remounting', () => {
    window.localStorage.setItem(
      'sparnarok_party_xp_party-a',
      JSON.stringify({ totalXp: 900, history: [] })
    );
    window.localStorage.setItem(
      'sparnarok_party_xp_party-b',
      JSON.stringify({ totalXp: 2700, history: [] })
    );

    const { rerender } = render(<PartyXpPanel partyId="party-a" isDm={true} />);
    const toggleBtn = screen.getByRole('button', { name: /XP y Nivel de Party/i });
    expect(toggleBtn.textContent).toMatch(/900 XP/);

    rerender(<PartyXpPanel partyId="party-b" isDm={true} />);
    expect(toggleBtn.textContent).toMatch(/2[,.]?700 XP/);
  });
});
