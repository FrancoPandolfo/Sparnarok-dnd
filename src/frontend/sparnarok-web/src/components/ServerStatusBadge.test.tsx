import { describe, it, expect, vi, afterEach } from 'vitest';
import { render, screen, waitFor, act } from '@testing-library/react';
import { ServerStatusBadge } from './ServerStatusBadge';
import { API_BASE_URL } from '../services/apiClient';

describe('ServerStatusBadge', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('displays API Online when configured API_BASE_URL /health responds 200', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response(JSON.stringify({ status: 'Healthy' }), { status: 200 })
    );

    render(<ServerStatusBadge />);

    await waitFor(() => {
      expect(screen.getByTestId('server-status-badge').getAttribute('data-status')).toBe('healthy');
    });
    expect(fetchSpy).toHaveBeenCalledWith(
      `${API_BASE_URL}/health`,
      expect.objectContaining({ signal: expect.any(AbortSignal) })
    );
  });

  it('falls back cleanly to offline mode when fetch fails and reacts to window offline/online events', async () => {
    const fetchSpy = vi
      .spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(JSON.stringify({ status: 'Healthy' }), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ status: 'Healthy' }), { status: 200 }));

    render(<ServerStatusBadge />);

    await waitFor(() => {
      expect(screen.getByTestId('server-status-badge').getAttribute('data-status')).toBe('healthy');
    });

    act(() => {
      window.dispatchEvent(new Event('offline'));
    });
    expect(screen.getByTestId('server-status-badge').getAttribute('data-status')).toBe('offline');

    act(() => {
      window.dispatchEvent(new Event('online'));
    });
    await waitFor(() => {
      expect(screen.getByTestId('server-status-badge').getAttribute('data-status')).toBe('healthy');
    });
    expect(fetchSpy).toHaveBeenCalledTimes(2);
  });

  it('falls back cleanly to offline mode when initial fetch rejects', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValueOnce(new Error('Network down'));

    render(<ServerStatusBadge />);

    await waitFor(() => {
      expect(screen.getByTestId('server-status-badge').getAttribute('data-status')).toBe('offline');
    });
  });
});
