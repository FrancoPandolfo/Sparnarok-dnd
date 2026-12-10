import { describe, it, expect, beforeEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { CampaignClockPanel } from './CampaignClockPanel';

describe('CampaignClockPanel', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('expands and advances campaign time by +1h', () => {
    render(<CampaignClockPanel partyId="test-party-clock" isDm={true} />);

    const toggleBtn = screen.getByRole('button', { name: /08:00/i });
    fireEvent.click(toggleBtn);

    fireEvent.click(screen.getByRole('button', { name: '+1h' }));
    expect(toggleBtn.textContent).toContain('09:00');
  });
});
