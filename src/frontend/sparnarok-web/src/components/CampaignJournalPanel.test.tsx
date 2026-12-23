import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { CampaignJournalPanel } from './CampaignJournalPanel';
import { apiClient, ApiHttpError } from '../services/apiClient';
import { ToastProvider } from '../context/ToastContext';
import { ConfirmProvider } from '../context/ConfirmContext';
import type {
  CampaignJournalEntryDto,
  PagedCampaignJournalResponseDto,
} from '../types/campaignJournal';

vi.mock('../services/apiClient', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/apiClient')>();
  return {
    ...actual,
    apiClient: {
      getCampaignJournal: vi.fn(),
      createCampaignJournalEntry: vi.fn(),
      updateCampaignJournalEntry: vi.fn(),
      setCampaignJournalVisibility: vi.fn(),
      deleteCampaignJournalEntry: vi.fn(),
      updatePartyJournalSettings: vi.fn(),
    },
  };
});

const DM_ID = 'dm-user-1';
const PLAYER_ID = 'player-user-2';
const PARTY_ID = 'party-journal-1';

const dmHiddenEntry: CampaignJournalEntryDto = {
  id: 'entry-1',
  partyId: PARTY_ID,
  authorUserId: DM_ID,
  category: 'Quest',
  title: 'El Secreto de la Cripta',
  contentMarkdown: '# Pista Principal\n- Buscar la llave de hierro',
  status: 'Active',
  isVisibleToPlayers: false,
  tags: 'acto-1, cripta',
  createdAt: '2026-12-22T10:00:00Z',
  updatedAt: '2026-12-22T10:00:00Z',
};

const playerOwnedEntry: CampaignJournalEntryDto = {
  id: 'entry-2',
  partyId: PARTY_ID,
  authorUserId: PLAYER_ID,
  category: 'Npc',
  title: 'Posadero Bram',
  contentMarkdown: 'Nos dio refugio en la taberna.',
  status: 'Active',
  isVisibleToPlayers: true,
  tags: 'taberna',
  createdAt: '2026-12-22T11:00:00Z',
  updatedAt: '2026-12-22T11:00:00Z',
};

const dmPagedResponse = (
  items: CampaignJournalEntryDto[] = [dmHiddenEntry, playerOwnedEntry],
  overrides: Partial<PagedCampaignJournalResponseDto> = {}
): PagedCampaignJournalResponseDto => ({
  partyId: PARTY_ID,
  partyName: 'Compañía del Alba',
  isDungeonMaster: true,
  allowPlayerJournalContributions: false,
  allowedPlayerJournalCategories: ['Npc', 'Location', 'Quest', 'Lore'],
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  items,
  ...overrides,
});

function renderWithProviders(ui: React.ReactElement) {
  return render(
    <ToastProvider>
      <ConfirmProvider>{ui}</ConfirmProvider>
    </ToastProvider>
  );
}

describe('CampaignJournalPanel Component Suite', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('loads and displays entries for DM with visibility controls and markdown detail', async () => {
    vi.mocked(apiClient.getCampaignJournal).mockResolvedValue(dmPagedResponse());

    renderWithProviders(
      <CampaignJournalPanel partyId={PARTY_ID} role="DungeonMaster" currentUserId={DM_ID} />
    );

    await waitFor(() => {
      expect(screen.getAllByText('El Secreto de la Cripta').length).toBeGreaterThan(0);
    });

    expect(screen.getByTestId('journal-total-count')).toHaveTextContent('2');
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Pista Principal');
    expect(screen.getByRole('button', { name: /Revelar a Jugadores/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Permisos de Jugadores/i })).toBeInTheDocument();
  });

  it('allows DM to create a new entry with markdown preview and submit to API', async () => {
    vi.mocked(apiClient.getCampaignJournal).mockResolvedValue(dmPagedResponse([]));
    vi.mocked(apiClient.createCampaignJournalEntry).mockResolvedValue({
      ...dmHiddenEntry,
      id: 'entry-created',
      title: 'Torre de Obsidiana',
      category: 'Location',
      isVisibleToPlayers: true,
    });

    renderWithProviders(
      <CampaignJournalPanel partyId={PARTY_ID} role="DungeonMaster" currentUserId={DM_ID} />
    );

    await waitFor(() => {
      expect(screen.getByTestId('journal-empty-state')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: /Nueva Entrada/i }));

    fireEvent.change(document.getElementById('journal-form-category')!, {
      target: { value: 'Location' },
    });
    fireEvent.change(document.getElementById('journal-form-title')!, {
      target: { value: 'Torre de Obsidiana' },
    });
    fireEvent.change(document.getElementById('journal-form-content')!, {
      target: { value: '## Ruinas\nOscuras y antiguas' },
    });
    fireEvent.click(document.getElementById('journal-form-visible')!);

    // Toggle preview
    fireEvent.click(screen.getByRole('button', { name: /Vista Previa/i }));
    expect(screen.getByTestId('journal-form-preview')).toHaveTextContent('Ruinas');

    fireEvent.click(document.getElementById('journal-save-entry-btn')!);

    await waitFor(() => {
      expect(apiClient.createCampaignJournalEntry).toHaveBeenCalledWith(PARTY_ID, {
        category: 'Location',
        title: 'Torre de Obsidiana',
        contentMarkdown: '## Ruinas\nOscuras y antiguas',
        status: 'Active',
        tags: null,
        isVisibleToPlayers: true,
      });
    });
  });

  it('allows DM to reveal an entry to players via PATCH visibility', async () => {
    vi.mocked(apiClient.getCampaignJournal).mockResolvedValue(dmPagedResponse([dmHiddenEntry]));
    vi.mocked(apiClient.setCampaignJournalVisibility).mockResolvedValue({
      ...dmHiddenEntry,
      isVisibleToPlayers: true,
    });

    renderWithProviders(
      <CampaignJournalPanel partyId={PARTY_ID} role="DungeonMaster" currentUserId={DM_ID} />
    );

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Revelar a Jugadores/i })).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: /Revelar a Jugadores/i }));

    await waitFor(() => {
      expect(apiClient.setCampaignJournalVisibility).toHaveBeenCalledWith(
        PARTY_ID,
        'entry-1',
        true
      );
    });
  });

  it('allows DM to enable player contributions and save settings', async () => {
    vi.mocked(apiClient.getCampaignJournal).mockResolvedValue(dmPagedResponse([dmHiddenEntry]));
    vi.mocked(apiClient.updatePartyJournalSettings).mockResolvedValue({
      partyId: PARTY_ID,
      allowPlayerJournalContributions: true,
      allowedPlayerJournalCategories: ['Npc', 'Location', 'Quest', 'Lore'],
    });

    renderWithProviders(
      <CampaignJournalPanel partyId={PARTY_ID} role="DungeonMaster" currentUserId={DM_ID} />
    );

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Permisos de Jugadores/i })).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: /Permisos de Jugadores/i }));
    fireEvent.click(document.getElementById('journal-allow-players-checkbox')!);
    fireEvent.click(document.getElementById('journal-save-settings-btn')!);

    await waitFor(() => {
      expect(apiClient.updatePartyJournalSettings).toHaveBeenCalledWith(PARTY_ID, {
        allowPlayerJournalContributions: true,
        allowedPlayerJournalCategories: ['Npc', 'Location', 'Quest', 'Lore'],
      });
    });
  });

  it('enforces Player RBAC: hides DM actions and restricts create/edit/delete by ownership and settings', async () => {
    const visibleDmEntry: CampaignJournalEntryDto = {
      ...dmHiddenEntry,
      isVisibleToPlayers: true,
    };

    // Case 1: Contributions disabled
    vi.mocked(apiClient.getCampaignJournal).mockResolvedValue(
      dmPagedResponse([visibleDmEntry, playerOwnedEntry], {
        isDungeonMaster: false,
        allowPlayerJournalContributions: false,
        allowedPlayerJournalCategories: ['Npc'],
      })
    );

    const { rerender } = renderWithProviders(
      <CampaignJournalPanel partyId={PARTY_ID} role="Player" currentUserId={PLAYER_ID} />
    );

    await waitFor(() => {
      expect(screen.getAllByText('El Secreto de la Cripta').length).toBeGreaterThan(0);
    });

    expect(screen.queryByRole('button', { name: /Nueva Entrada/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Permisos de Jugadores/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Revelar a Jugadores/i })).not.toBeInTheDocument();
    expect(document.getElementById('journal-edit-entry-btn')).not.toBeInTheDocument();

    // Case 2: Contributions enabled for Npc -> Player can create & edit own Npc entry, but not DM entry
    vi.mocked(apiClient.getCampaignJournal).mockResolvedValue(
      dmPagedResponse([visibleDmEntry, playerOwnedEntry], {
        isDungeonMaster: false,
        allowPlayerJournalContributions: true,
        allowedPlayerJournalCategories: ['Npc'],
      })
    );

    rerender(
      <ToastProvider>
        <ConfirmProvider>
          <CampaignJournalPanel
            partyId={PARTY_ID}
            role="Player"
            currentUserId={PLAYER_ID}
            refreshVersion={1}
          />
        </ConfirmProvider>
      </ToastProvider>
    );

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Nueva Entrada/i })).toBeInTheDocument();
    });

    // DM entry still not editable by Player
    expect(document.getElementById('journal-edit-entry-btn')).not.toBeInTheDocument();

    // Select own entry -> editable & deletable
    fireEvent.click(screen.getByText('Posadero Bram'));
    expect(document.getElementById('journal-edit-entry-btn')).toBeInTheDocument();
    expect(document.getElementById('journal-delete-entry-btn')).toBeInTheDocument();
  });

  it('confirms deletion via ConfirmProvider before calling deleteCampaignJournalEntry', async () => {
    vi.mocked(apiClient.getCampaignJournal)
      .mockResolvedValueOnce(dmPagedResponse([dmHiddenEntry]))
      .mockResolvedValueOnce(dmPagedResponse([]));
    vi.mocked(apiClient.deleteCampaignJournalEntry).mockResolvedValue(undefined);

    renderWithProviders(
      <CampaignJournalPanel partyId={PARTY_ID} role="DungeonMaster" currentUserId={DM_ID} />
    );

    await waitFor(() => {
      expect(document.getElementById('journal-delete-entry-btn')).toBeInTheDocument();
    });

    fireEvent.click(document.getElementById('journal-delete-entry-btn')!);

    // Confirm modal appears
    const confirmBtn = await screen.findByRole('button', { name: /Confirmar/i });
    fireEvent.click(confirmBtn);

    await waitFor(() => {
      expect(apiClient.deleteCampaignJournalEntry).toHaveBeenCalledWith(PARTY_ID, 'entry-1');
    });
  });

  it('shows inline error banner with Retry button on load failure and recovers on retry (ADR-0021)', async () => {
    vi.mocked(apiClient.getCampaignJournal)
      .mockRejectedValueOnce(new ApiHttpError('Error interno del servidor', 500, { correlationId: 'corr-500' }))
      .mockResolvedValueOnce(dmPagedResponse([dmHiddenEntry]));

    renderWithProviders(
      <CampaignJournalPanel partyId={PARTY_ID} role="DungeonMaster" currentUserId={DM_ID} />
    );

    await waitFor(() => {
      expect(screen.getByTestId('journal-load-error')).toBeInTheDocument();
    });

    fireEvent.click(document.getElementById('journal-retry-btn')!);

    await waitFor(() => {
      expect(screen.queryByTestId('journal-load-error')).not.toBeInTheDocument();
      expect(screen.getAllByText('El Secreto de la Cripta').length).toBeGreaterThan(0);
    });
  });
});
