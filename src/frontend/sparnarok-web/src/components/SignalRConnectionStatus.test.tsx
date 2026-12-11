import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, act, waitFor } from '@testing-library/react';
import { LiveSessionModal } from './LiveSessionModal';
import { liveCombatHubService, type SignalRConnectionState } from '../services/liveCombatHubService';
import i18n from '../i18n';

vi.mock('../services/liveCombatHubService', () => ({
  liveCombatHubService: {
    startConnection: vi.fn().mockResolvedValue(undefined),
    stopConnection: vi.fn().mockResolvedValue(undefined),
    reconnect: vi.fn().mockResolvedValue(undefined),
    getHubConnection: vi.fn().mockReturnValue(null),
    initializeCombat: vi.fn().mockResolvedValue(undefined),
  },
}));

describe('LiveSessionModal SignalR connection status indicator', () => {
  beforeEach(async () => {
    vi.clearAllMocks();
    await i18n.changeLanguage('es');
  });

  it('reflects real SignalR state transitions (offline-local -> reconnecting -> connected -> disconnected) and triggers manual reconnect', async () => {
    let emitConnectionState: ((state: SignalRConnectionState) => void) | undefined;

    vi.mocked(liveCombatHubService.startConnection).mockImplementation(
      async (_partyId, _role, callbacks) => {
        emitConnectionState = callbacks.onConnectionStateChange;
        emitConnectionState?.('offline-local');
      }
    );

    render(
      <LiveSessionModal
        isOpen={true}
        parties={[
          {
            id: 'party-signalr-1',
            name: 'SignalR Party',
            ownerUserId: 'dm-1',
            createdAt: new Date().toISOString(),
            members: [],
          },
        ]}
        activePartyId="party-signalr-1"
        currentUserId="dm-1"
        onClose={vi.fn()}
      />
    );

    await waitFor(() => {
      expect(liveCombatHubService.startConnection).toHaveBeenCalled();
    });

    const badge = screen.getByTestId('live-signalr-status-badge');
    expect(badge.getAttribute('data-connection-state')).toBe('offline-local');

    // Manual reconnect button should be visible when offline-local
    const reconnectBtn = document.getElementById('live-signalr-reconnect-btn')!;
    expect(reconnectBtn).toBeInTheDocument();
    fireEvent.click(reconnectBtn);
    expect(liveCombatHubService.reconnect).toHaveBeenCalledTimes(1);

    act(() => {
      emitConnectionState?.('reconnecting');
    });
    expect(badge.getAttribute('data-connection-state')).toBe('reconnecting');
    expect(document.getElementById('live-signalr-reconnect-btn')).not.toBeInTheDocument();

    act(() => {
      emitConnectionState?.('connected');
    });
    expect(badge.getAttribute('data-connection-state')).toBe('connected');
    expect(document.getElementById('live-signalr-reconnect-btn')).not.toBeInTheDocument();

    act(() => {
      emitConnectionState?.('disconnected');
    });
    expect(badge.getAttribute('data-connection-state')).toBe('disconnected');
    expect(document.getElementById('live-signalr-reconnect-btn')).toBeInTheDocument();
  });
});
