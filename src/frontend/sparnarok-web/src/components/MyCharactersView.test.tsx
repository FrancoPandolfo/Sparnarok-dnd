import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, within, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MyCharactersView } from './MyCharactersView';
import { ToastProvider } from '../context/ToastContext';
import { ConfirmProvider } from '../context/ConfirmContext';
import { apiClient, ApiHttpError } from '../services/apiClient';
import type { CreatureResponseDto } from '../types/dnd';
import type { PartyResponseDto } from '../types/partyEncounter';
import i18n from '../i18n';

const makeHero = (overrides: Partial<CreatureResponseDto> & { id: string; name: string }): CreatureResponseDto => ({
  type: 'Humanoid',
  size: 'Medium',
  alignment: 'Neutral Good',
  armorClass: { base: 18, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
  effectiveArmorClass: 18,
  hitPoints: { max: 44, current: 44, temporary: 0 },
  speedFeet: 30,
  abilityScores: {
    strength: 16,
    strengthModifier: 3,
    dexterity: 10,
    dexterityModifier: 0,
    constitution: 14,
    constitutionModifier: 2,
    intelligence: 10,
    intelligenceModifier: 0,
    wisdom: 12,
    wisdomModifier: 1,
    charisma: 16,
    charismaModifier: 3,
  },
  challengeRating: 5,
  proficiencyBonus: 3,
  actions: [],
  knownMasteries: [],
  isPlayerCharacter: true,
  ownerUserId: 'user-1',
  level: 5,
  archetype: 'Paladin',
  ...overrides,
});

const makeParty = (overrides: Partial<PartyResponseDto> & { id: string; name: string }): PartyResponseDto => ({
  id: overrides.id,
  name: overrides.name,
  ownerUserId: 'user-1',
  createdAt: '2026-01-01T00:00:00Z',
  members: overrides.members ?? [],
  partyMembers: overrides.partyMembers ?? [],
});

describe('MyCharactersView', () => {
  beforeEach(async () => {
    vi.restoreAllMocks();
    await i18n.changeLanguage('es');
  });

  const renderView = (props: Partial<React.ComponentProps<typeof MyCharactersView>> = {}) => {
    const defaultProps: React.ComponentProps<typeof MyCharactersView> = {
      creatures: [],
      parties: [],
      currentUserId: 'user-1',
      onHeroSaved: vi.fn(),
      onDeleteHero: vi.fn().mockResolvedValue(undefined),
      onPartyUpdated: vi.fn(),
      ...props,
    };

    return {
      ...defaultProps,
      ...render(
        <ToastProvider>
          <ConfirmProvider>
            <MyCharactersView {...defaultProps} />
          </ConfirmProvider>
        </ToastProvider>
      ),
    };
  };

  it('groups owned player characters by Party and places unassigned heroes in the Unassigned section', () => {
    const heroAssigned = makeHero({ id: 'hero-1', name: 'Thalion' });
    const heroSecondInParty = makeHero({ id: 'hero-2', name: 'Lyra' });
    const heroUnassigned = makeHero({ id: 'hero-3', name: 'Bram' });
    const monster = makeHero({ id: 'mon-1', name: 'Goblin', isPlayerCharacter: false });

    const partyA = makeParty({
      id: 'party-a',
      name: 'La Compañía del Norte',
      members: [heroAssigned, heroSecondInParty],
    });

    renderView({
      creatures: [heroAssigned, heroSecondInParty, heroUnassigned, monster],
      parties: [partyA],
    });

    const partySection = screen.getByTestId('characters-group-party-party-a');
    expect(within(partySection).getByText('Thalion')).toBeInTheDocument();
    expect(within(partySection).getByText('Lyra')).toBeInTheDocument();
    expect(within(partySection).queryByText('Bram')).not.toBeInTheDocument();

    const unassignedSection = screen.getByTestId('unassigned-characters-section');
    expect(within(unassignedSection).getByText('Bram')).toBeInTheDocument();
    expect(screen.queryByText('Goblin')).not.toBeInTheDocument();
  });

  it('assigns an unassigned character to a Party via apiClient.assignCharacterToParty', async () => {
    const heroUnassigned = makeHero({ id: 'hero-3', name: 'Bram' });
    const partyA = makeParty({ id: 'party-a', name: 'Compañía Alfa', members: [] });
    const updatedParty = makeParty({ id: 'party-a', name: 'Compañía Alfa', members: [heroUnassigned] });

    const assignSpy = vi
      .spyOn(apiClient, 'assignCharacterToParty')
      .mockResolvedValue(updatedParty);
    const onPartyUpdated = vi.fn();

    renderView({
      creatures: [heroUnassigned],
      parties: [partyA],
      onPartyUpdated,
    });

    const select = screen.getByTestId('assign-party-select-hero-3');
    await userEvent.selectOptions(select, 'party-a');

    const assignBtn = screen.getByTestId('assign-party-btn-hero-3');
    await userEvent.click(assignBtn);

    await waitFor(() => {
      expect(assignSpy).toHaveBeenCalledWith('party-a', 'hero-3');
      expect(onPartyUpdated).toHaveBeenCalledWith(updatedParty);
    });
  });

  it('unassigns a character from a Party via apiClient.removeCharacterFromParty', async () => {
    const heroAssigned = makeHero({ id: 'hero-1', name: 'Thalion' });
    const partyA = makeParty({ id: 'party-a', name: 'Compañía Alfa', members: [heroAssigned] });
    const updatedParty = makeParty({ id: 'party-a', name: 'Compañía Alfa', members: [] });

    const removeSpy = vi
      .spyOn(apiClient, 'removeCharacterFromParty')
      .mockResolvedValue(updatedParty);
    const onPartyUpdated = vi.fn();

    renderView({
      creatures: [heroAssigned],
      parties: [partyA],
      onPartyUpdated,
    });

    const unassignBtn = screen.getByTestId('unassign-hero-party-a-hero-1');
    await userEvent.click(unassignBtn);
    await userEvent.click(document.getElementById('confirm-dialog-confirm-btn')!);

    await waitFor(() => {
      expect(removeSpy).toHaveBeenCalledWith('party-a', 'hero-1');
      expect(onPartyUpdated).toHaveBeenCalledWith(updatedParty);
    });
  });

  it('shows an error toast when assigning a character fails', async () => {
    const heroUnassigned = makeHero({ id: 'hero-3', name: 'Bram' });
    const partyA = makeParty({ id: 'party-a', name: 'Compañía Alfa', members: [] });

    vi.spyOn(apiClient, 'assignCharacterToParty').mockRejectedValue(
      new ApiHttpError('Límite máximo de 10 personajes alcanzado', 400, { correlationId: 'corr-123' })
    );

    renderView({
      creatures: [heroUnassigned],
      parties: [partyA],
    });

    await userEvent.selectOptions(screen.getByTestId('assign-party-select-hero-3'), 'party-a');
    await userEvent.click(screen.getByTestId('assign-party-btn-hero-3'));

    expect(await screen.findByText(/Límite máximo de 10 personajes alcanzado/i)).toBeInTheDocument();
  });

  it('opens CustomHeroModal from the create button even when user has no Parties', async () => {
    renderView({ creatures: [], parties: [] });

    const createBtn = document.getElementById('my-characters-create-btn')!;
    await userEvent.click(createBtn);

    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });
});
