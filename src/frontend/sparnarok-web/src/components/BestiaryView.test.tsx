import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { BestiaryView } from './BestiaryView';
import { apiClient, INITIAL_CREATURES, CANONICAL_MASTERIES } from '../services/apiClient';
import i18n from '../i18n';

describe('BestiaryView Component Suite', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('es');
  });

  const mockCreate = vi.fn().mockResolvedValue(undefined);
  const mockDelete = vi.fn().mockResolvedValue(undefined);
  const mockAddAction = vi.fn().mockResolvedValue(undefined);
  const mockLearnMastery = vi.fn().mockResolvedValue(undefined);
  const mockCloseCreateModal = vi.fn();

  const renderComponent = (props = {}) => {
    return render(
      <BestiaryView
        creatures={INITIAL_CREATURES}
        allMasteries={CANONICAL_MASTERIES}
        isCreateModalOpen={false}
        onCloseCreateModal={mockCloseCreateModal}
        onCreateCreature={mockCreate}
        onDeleteCreature={mockDelete}
        onAddAction={mockAddAction}
        onLearnMastery={mockLearnMastery}
        {...props}
      />
    );
  };

  it('renders creature cards with names, AC, HP, CR and abilities', () => {
    renderComponent();

    // Check Bugbear Stalker card
    expect(screen.getByText('Bugbear Stalker')).toBeInTheDocument();
    expect(screen.getByText('Gorgon Vanguard')).toBeInTheDocument();
    expect(screen.getByText('Drow Duelist')).toBeInTheDocument();

    // Check stats are rendered
    expect(screen.getAllByText('CR 1').length).toBeGreaterThan(0);
    expect(screen.getByText('27')).toBeInTheDocument(); // Bugbear HP
    expect(screen.getAllByText('16').length).toBeGreaterThan(0); // Bugbear AC / ability
  });

  it('filters creatures interactively when typing in search input', async () => {
    renderComponent();

    const searchInput = screen.getByPlaceholderText('Buscar criatura por nombre...');
    await userEvent.type(searchInput, 'Gorgon');

    expect(screen.getByText('Gorgon Vanguard')).toBeInTheDocument();
    expect(screen.queryByText('Bugbear Stalker')).not.toBeInTheDocument();
    expect(screen.queryByText('Drow Duelist')).not.toBeInTheDocument();
  });

  it('filters creatures by Type dropdown', async () => {
    renderComponent();

    const typeSelect = screen.getByDisplayValue('Todos los Tipos');
    fireEvent.change(typeSelect, { target: { value: 'Monstrosity' } });

    expect(screen.getByText('Gorgon Vanguard')).toBeInTheDocument();
    expect(screen.queryByText('Bugbear Stalker')).not.toBeInTheDocument();
  });

  it('opens detailed stat block modal when clicking Ver Ficha Táctica', async () => {
    renderComponent();

    const inspectButtons = screen.getAllByRole('button', { name: /Ver Ficha Táctica/i });
    fireEvent.click(inspectButtons[0]);

    // Modal should be open showing detailed title and saving throw DC
    await waitFor(() => {
      expect(screen.getByText('Características y Modificadores')).toBeInTheDocument();
      expect(screen.getByText('Acciones y Ataques Tácticos')).toBeInTheDocument();
      expect(screen.getByText('Propiedades de Maestría de Armas (2024)')).toBeInTheDocument();
    });
  });

  it('submits new creature form when create modal is open', async () => {
    renderComponent({ isCreateModalOpen: true });

    expect(
      screen.getByRole('heading', { name: /Registrar Nueva Criatura en el Códice/i })
    ).toBeInTheDocument();

    const nameInput = screen.getByLabelText(/Nombre de la Criatura/i);
    await userEvent.type(nameInput, 'Ancient Red Dragon');

    const submitBtn = screen.getByRole('button', { name: /Crear Criatura/i });
    fireEvent.click(submitBtn);

    await waitFor(() => {
      expect(mockCreate).toHaveBeenCalledWith(
        expect.objectContaining({
          name: 'Ancient Red Dragon',
          size: 'Medium',
          type: 'Humanoid',
        })
      );
    });
  });

  it('calls apiClient.searchCreatures upon debounced typing and renders results', async () => {
    const searchSpy = vi.spyOn(apiClient, 'searchCreatures').mockResolvedValue([
      {
        ...INITIAL_CREATURES[0],
        id: 'new-beholder-id',
        name: 'Beholder Tyrant',
      },
    ]);

    renderComponent();

    const searchInput = screen.getByPlaceholderText('Buscar criatura por nombre...');
    await userEvent.type(searchInput, 'Beholder');

    await waitFor(
      () => {
        expect(searchSpy).toHaveBeenCalledWith('Beholder', expect.any(AbortSignal));
        expect(screen.getByText('Beholder Tyrant')).toBeInTheDocument();
      },
      { timeout: 1500 }
    );

    searchSpy.mockRestore();
  });

  it('equips armor from CreatureDetailModal and notifies onCreatureUpdated', async () => {
    const getArmorsSpy = vi.spyOn(apiClient, 'getArmors').mockResolvedValue([
      {
        id: 'armor-plate-1',
        name: 'Plate Armor',
        category: 'Heavy',
        rawArmorClass: '18',
        baseArmorClass: 18,
        allowsDexterityModifier: false,
        maxDexterityModifier: null,
        shieldBonus: 0,
        strengthRequirement: 15,
        stealthDisadvantage: true,
        weight: 65,
        cost: '1,500 GP',
      },
      {
        id: 'armor-shield-1',
        name: 'Shield',
        category: 'Shield',
        rawArmorClass: '+2',
        baseArmorClass: 0,
        allowsDexterityModifier: false,
        maxDexterityModifier: null,
        shieldBonus: 2,
        strengthRequirement: null,
        stealthDisadvantage: false,
        weight: 6,
        cost: '10 GP',
      },
    ]);

    const updatedCreature = {
      ...INITIAL_CREATURES[0],
      equippedArmorId: 'armor-plate-1',
      equippedArmorName: 'Plate Armor',
      effectiveArmorClass: 18,
    };
    const equipSpy = vi.spyOn(apiClient, 'equipCreature').mockResolvedValue(updatedCreature);
    const onCreatureUpdated = vi.fn();

    renderComponent({ onCreatureUpdated });

    await waitFor(() => {
      expect(getArmorsSpy).toHaveBeenCalled();
    });

    const inspectButtons = screen.getAllByRole('button', { name: /Ver Ficha Táctica/i });
    fireEvent.click(inspectButtons[0]);

    const armorSelect = await screen.findByLabelText(/Armadura Corporal/i);
    await userEvent.selectOptions(armorSelect, 'armor-plate-1');

    await waitFor(() => {
      expect(equipSpy).toHaveBeenCalledWith(INITIAL_CREATURES[0].id, { armorId: 'armor-plate-1' });
      expect(onCreatureUpdated).toHaveBeenCalledWith(updatedCreature);
    });

    getArmorsSpy.mockRestore();
    equipSpy.mockRestore();
  });

  it('shows inline search error banner with Retry button when SRD search fails and recovers on retry', async () => {
    const searchSpy = vi
      .spyOn(apiClient, 'searchCreatures')
      .mockRejectedValueOnce(new Error('Open5e temporalmente no disponible'))
      .mockResolvedValueOnce(INITIAL_CREATURES);

    renderComponent();

    const searchInput = document.getElementById('creature-search-input') as HTMLInputElement;
    fireEvent.change(searchInput, { target: { value: 'Beholder' } });

    const errorBanner = await screen.findByTestId('bestiary-search-error', {}, { timeout: 2000 });
    expect(errorBanner).toHaveTextContent('Open5e temporalmente no disponible');

    const retryBtn = document.getElementById('bestiary-search-retry-btn')!;
    fireEvent.click(retryBtn);

    await waitFor(() => {
      expect(screen.queryByTestId('bestiary-search-error')).not.toBeInTheDocument();
      expect(searchSpy).toHaveBeenCalledTimes(2);
    });

    searchSpy.mockRestore();
  });

  it('paginates creature cards at 48 per page and navigates between pages', () => {
    const manyCreatures = Array.from({ length: 55 }, (_, i) => ({
      ...INITIAL_CREATURES[0],
      id: `paged-creature-${i + 1}`,
      name: `Paged Monster ${String(i + 1).padStart(3, '0')}`,
    }));

    renderComponent({ creatures: manyCreatures });

    expect(document.querySelectorAll('.creature-card')).toHaveLength(48);
    expect(screen.getByTestId('bestiary-pagination')).toBeInTheDocument();

    fireEvent.click(document.getElementById('bestiary-next-page-btn')!);
    expect(document.querySelectorAll('.creature-card')).toHaveLength(7);

    fireEvent.click(document.getElementById('bestiary-prev-page-btn')!);
    expect(document.querySelectorAll('.creature-card')).toHaveLength(48);
  });

  it('imports JSON creatures in 100-item chunks using apiClient.bulkImportCreatures', async () => {
    const bulkSpy = vi.spyOn(apiClient, 'bulkImportCreatures').mockImplementation(async (chunk) => ({
      processed: chunk.length,
      inserted: chunk.length,
      failed: 0,
      errors: [],
      creatures: chunk.map((c, idx) => ({
        ...INITIAL_CREATURES[0],
        id: `imported-${c.name}-${idx}`,
        name: c.name,
      })),
    }));
    const onCreaturesImported = vi.fn();

    renderComponent({ onCreaturesImported });

    const payload = Array.from({ length: 120 }, (_, i) => ({
      name: `Bulk Imp ${i + 1}`,
      size: 'Medium',
      type: 'Fiend',
      challengeRating: 1,
      maxHitPoints: 20,
      armorClassBase: 13,
    }));

    const fileInput = document.getElementById('import-bestiary-json-input') as HTMLInputElement;
    const mockFile = {
      name: 'bulk-120.json',
      size: 12_000,
      text: vi.fn().mockResolvedValue(JSON.stringify(payload)),
    } as unknown as File;

    fireEvent.change(fileInput, { target: { files: [mockFile] } });

    await waitFor(() => {
      expect(bulkSpy).toHaveBeenCalledTimes(2);
    });
    expect(bulkSpy.mock.calls[0][0]).toHaveLength(100);
    expect(bulkSpy.mock.calls[1][0]).toHaveLength(20);
    expect(onCreaturesImported).toHaveBeenCalledTimes(2);

    bulkSpy.mockRestore();
  });

  it('shows upsert summary when bulkImportCreatures returns updated creatures alongside newly inserted ones', async () => {
    const bulkSpy = vi.spyOn(apiClient, 'bulkImportCreatures').mockResolvedValueOnce({
      processed: 3,
      inserted: 1,
      updated: 2,
      failed: 0,
      errors: [],
      creatures: [
        { ...INITIAL_CREATURES[0], id: 'existing-1', name: 'Goblin' },
        { ...INITIAL_CREATURES[0], id: 'new-1', name: 'Kobold' },
      ],
    });
    const onCreaturesImported = vi.fn();

    renderComponent({ onCreaturesImported });

    const fileInput = document.getElementById('import-bestiary-json-input') as HTMLInputElement;
    const mockFile = {
      name: 'upsert.json',
      size: 512,
      text: vi.fn().mockResolvedValue(
        JSON.stringify([
          { name: 'Goblin', size: 'Small', type: 'Humanoid', challengeRating: 0.25, maxHitPoints: 12, armorClassBase: 14 },
          { name: 'Kobold', size: 'Small', type: 'Humanoid', challengeRating: 0.125, maxHitPoints: 5, armorClassBase: 12 },
        ])
      ),
    } as unknown as File;

    fireEvent.change(fileInput, { target: { files: [mockFile] } });

    await waitFor(() => {
      expect(onCreaturesImported).toHaveBeenCalledTimes(1);
    });
    const feedback = document.getElementById('bestiary-import-feedback');
    expect(feedback?.textContent).toMatch(/1/);
    expect(feedback?.textContent).toMatch(/2/);

    bulkSpy.mockRestore();
  });
});

