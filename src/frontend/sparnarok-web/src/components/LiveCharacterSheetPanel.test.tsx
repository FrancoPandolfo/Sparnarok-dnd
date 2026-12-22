import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { LiveCharacterSheetPanel } from './LiveCharacterSheetPanel';
import { ToastProvider } from '../context/ToastContext';
import { ConfirmProvider } from '../context/ConfirmContext';
import { liveCombatHubService } from '../services/liveCombatHubService';
import type { CreatureResponseDto } from '../types/dnd';
import i18n from '../i18n';

const makeHero = (id: string, name: string, str = 16): CreatureResponseDto => ({
  id,
  name,
  size: 'Medium',
  type: 'Humanoid',
  alignment: 'Lawful Good',
  challengeRating: 5,
  level: 5,
  archetype: 'Paladin 2H',
  speedFeet: 30,
  proficiencyBonus: 3,
  effectiveArmorClass: 18,
  abilityScores: {
    strength: str,
    strengthModifier: Math.floor((str - 10) / 2),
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
  hitPoints: { max: 44, current: 30, temporary: 0 },
  armorClass: { base: 18, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
  actions: [
    {
      id: `atk-${id}`,
      creatureId: id,
      name: 'Espada Larga',
      type: 'Action',
      description: 'Ataque cuerpo a cuerpo',
      isAttack: true,
      attackBonus: 6,
      reachOrRangeFeet: 5,
      damageFormula: '1d8+3',
      damageType: 'Slashing',
      attackModifierAbility: 'Strength',
      associatedMasteryId: null,
    },
  ],
  knownMasteries: [],
  isPlayerCharacter: true,
  ownerUserId: 'user-1',
});

describe('LiveCharacterSheetPanel', () => {
  beforeEach(async () => {
    vi.restoreAllMocks();
    await i18n.changeLanguage('es');
  });

  const renderPanel = (props: Partial<React.ComponentProps<typeof LiveCharacterSheetPanel>> = {}) => {
    const defaultProps: React.ComponentProps<typeof LiveCharacterSheetPanel> = {
      partyId: 'party-1',
      role: 'Player',
      characters: [makeHero('h1', 'Thalion'), makeHero('h2', 'Lyra', 10)],
      combatState: null,
      recentRolls: [],
      onExecuteRest: vi.fn().mockResolvedValue(undefined),
      ...props,
    };

    return {
      ...defaultProps,
      ...render(
        <ToastProvider>
          <ConfirmProvider>
            <LiveCharacterSheetPanel {...defaultProps} />
          </ConfirmProvider>
        </ToastProvider>
      ),
    };
  };

  it('switches between multiple characters and broadcasts attack rolls with selected advantage mode', async () => {
    const rollSpy = vi
      .spyOn(liveCombatHubService, 'broadcastCharacterRoll')
      .mockResolvedValue(null);

    renderPanel();

    expect(screen.getByTestId('live-sheet-active-hero-name')).toHaveTextContent('Thalion');
    await userEvent.click(screen.getByTestId('sheet-hero-tab-h2'));
    expect(screen.getByTestId('live-sheet-active-hero-name')).toHaveTextContent('Lyra');

    await userEvent.click(screen.getByTestId('roll-mode-advantage'));
    await userEvent.click(screen.getByTestId('roll-attack-atk-h2'));

    await waitFor(() => {
      expect(rollSpy).toHaveBeenCalledWith(
        'party-1',
        expect.objectContaining({
          characterName: 'Lyra',
          formula: '1d20+6',
          rollType: 'Attack',
          advantageMode: 'Advantage',
        })
      );
    });
  });

  it('hides Long Rest button for Player and confirms Long Rest for DungeonMaster', async () => {
    const { unmount } = renderPanel({ role: 'Player' });
    expect(screen.queryByTestId('long-rest-btn')).not.toBeInTheDocument();
    expect(screen.getByTestId('short-rest-btn')).toBeInTheDocument();
    unmount();

    const onExecuteRest = vi.fn().mockResolvedValue(undefined);
    renderPanel({ role: 'DungeonMaster', onExecuteRest });

    await userEvent.click(screen.getByTestId('long-rest-btn'));
    await userEvent.click(document.getElementById('confirm-dialog-confirm-btn')!);

    await waitFor(() => {
      expect(onExecuteRest).toHaveBeenCalledWith('Long');
    });
  });

  it('shows error toast when broadcastCharacterRoll rejects', async () => {
    vi.spyOn(liveCombatHubService, 'broadcastCharacterRoll').mockRejectedValue(
      new Error('[RATE_LIMITED] Demasiadas tiradas seguidas.')
    );

    renderPanel();
    await userEvent.click(screen.getByTestId('roll-check-str'));

    expect(await screen.findByText(/Demasiadas tiradas seguidas/i)).toBeInTheDocument();
  });
});
