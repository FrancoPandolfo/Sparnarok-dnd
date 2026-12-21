import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { McpTokensPanel } from './McpTokensPanel';
import { ToastProvider } from '../context/ToastContext';
import { ConfirmProvider } from '../context/ConfirmContext';
import { apiClient } from '../services/apiClient';
import type { ApiTokenSummaryDto, McpScopeCatalogItemDto } from '../types/apiTokens';

vi.mock('../services/apiClient', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/apiClient')>();
  return {
    ...actual,
    apiClient: {
      ...actual.apiClient,
      getApiTokens: vi.fn(),
      getAvailableMcpScopes: vi.fn(),
      createApiToken: vi.fn(),
      revokeApiToken: vi.fn(),
      getMcpEndpointUrl: vi.fn(() => 'https://sparnarok-dnd.onrender.com/mcp'),
    },
  };
});

describe('McpTokensPanel Component Suite', () => {
  const defaultScopes: McpScopeCatalogItemDto[] = [
    { scope: 'codex:read', requiresAdmin: false, eligible: true },
    { scope: 'notes:read', requiresAdmin: false, eligible: true },
    { scope: 'notes:write', requiresAdmin: false, eligible: true },
    { scope: 'catalog:admin', requiresAdmin: true, eligible: false },
  ];

  const existingToken: ApiTokenSummaryDto = {
    id: 'tok-1',
    name: 'Cursor Home',
    tokenPrefix: 'spk_live_abcdef1',
    scopes: ['codex:read', 'notes:read'],
    createdAtUtc: '2026-12-20T10:00:00Z',
    expiresAtUtc: '2027-03-20T10:00:00Z',
    lastUsedAtUtc: '2026-12-21T09:00:00Z',
    revokedAtUtc: null,
    isActive: true,
  };

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(apiClient.getAvailableMcpScopes).mockResolvedValue(defaultScopes);
    vi.mocked(apiClient.getApiTokens).mockResolvedValue([existingToken]);
  });

  const renderPanel = () =>
    render(
      <ToastProvider>
        <ConfirmProvider>
          <McpTokensPanel />
        </ConfirmProvider>
      </ToastProvider>
    );

  it('loads tokens and eligible scopes, hiding ineligible admin scopes', async () => {
    renderPanel();

    await waitFor(() => {
      expect(screen.getByText('Cursor Home')).toBeInTheDocument();
    });

    expect(document.getElementById('mcp-scope-codex:read')).toBeInTheDocument();
    expect(document.getElementById('mcp-scope-catalog:admin')).not.toBeInTheDocument();
  });

  it('shows inline load error banner with Retry button and recovers on retry', async () => {
    vi.mocked(apiClient.getApiTokens)
      .mockRejectedValueOnce(new Error('Fallo temporal de red'))
      .mockResolvedValueOnce([existingToken]);

    renderPanel();

    const errorBanner = await screen.findByTestId('mcp-tokens-load-error');
    expect(errorBanner).toHaveTextContent('Fallo temporal de red');

    fireEvent.click(document.getElementById('mcp-tokens-retry-btn')!);

    await waitFor(() => {
      expect(screen.queryByTestId('mcp-tokens-load-error')).not.toBeInTheDocument();
      expect(screen.getByText('Cursor Home')).toBeInTheDocument();
    });
  });

  it('creates a new token, displays one-time secret banner, and handles clipboard copy failure gracefully', async () => {
    vi.mocked(apiClient.createApiToken).mockResolvedValueOnce({
      token: {
        id: 'tok-new',
        name: 'Antigravity Laptop',
        tokenPrefix: 'spk_live_newtok1',
        scopes: ['codex:read', 'notes:read', 'notes:write'],
        createdAtUtc: '2026-12-21T12:00:00Z',
        expiresAtUtc: '2027-03-21T12:00:00Z',
        lastUsedAtUtc: null,
        revokedAtUtc: null,
        isActive: true,
      },
      plainTextToken: 'spk_live_newtok1234567890abcdef',
    });

    const writeTextSpy = vi.fn().mockRejectedValue(new Error('Clipboard blocked'));
    Object.assign(navigator, { clipboard: { writeText: writeTextSpy } });

    renderPanel();

    await waitFor(() => {
      expect(screen.getByText('Cursor Home')).toBeInTheDocument();
    });

    fireEvent.change(document.getElementById('mcp-token-name-input')!, {
      target: { value: 'Antigravity Laptop' },
    });
    fireEvent.click(document.getElementById('create-mcp-token-btn')!);

    const secretBanner = await screen.findByTestId('mcp-token-created-banner');
    expect(secretBanner).toHaveTextContent('spk_live_newtok1234567890abcdef');
    expect(screen.getByTestId('mcp-config-snippet')).toHaveTextContent('spk_live_newtok1234567890abcdef');

    fireEvent.click(document.getElementById('copy-mcp-token-btn')!);
    await waitFor(() => {
      expect(screen.getByTestId('toast-error')).toBeInTheDocument();
    });
  });

  it('revokes an active token after ConfirmDialog confirmation', async () => {
    vi.mocked(apiClient.revokeApiToken).mockResolvedValueOnce(undefined);

    renderPanel();

    await waitFor(() => {
      expect(screen.getByText('Cursor Home')).toBeInTheDocument();
    });

    fireEvent.click(document.getElementById('revoke-mcp-token-tok-1')!);

    await screen.findByTestId('confirm-dialog');
    fireEvent.click(document.getElementById('confirm-dialog-confirm-btn')!);

    await waitFor(() => {
      expect(apiClient.revokeApiToken).toHaveBeenCalledWith('tok-1');
      expect(document.getElementById('revoke-mcp-token-tok-1')).not.toBeInTheDocument();
    });
  });
});
