import { describe, it, expect, vi, afterEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import { ServerStatusBadge } from './ServerStatusBadge';

describe('ServerStatusBadge', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('displays API Online when /api/v1/health responds 200', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response(JSON.stringify({ status: 'Healthy' }), { status: 200 })
    );

    render(<ServerStatusBadge />);

    await waitFor(() => {
      expect(screen.getByTestId('server-status-badge').getAttribute('data-status')).toBe('healthy');
    });
  });

  it('falls back cleanly to offline mode when fetch fails', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValueOnce(new Error('Network down'));

    render(<ServerStatusBadge />);

    await waitFor(() => {
      expect(screen.getByTestId('server-status-badge').getAttribute('data-status')).toBe('offline');
    });
  });
});
