import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { CreatureCompareModal } from './CreatureCompareModal';
import type { CreatureResponseDto } from '../types/dnd';

const makeCreature = (id: string, name: string, cr: number, hp: number, ac: number): CreatureResponseDto => ({
  id,
  name,
  size: 'Medium',
  type: 'Humanoid',
  alignment: 'Neutral',
  challengeRating: cr,
  proficiencyBonus: 2,
  speedFeet: 30,
  effectiveArmorClass: ac,
  abilityScores: {
    strength: 16, strengthModifier: 3,
    dexterity: 12, dexterityModifier: 1,
    constitution: 14, constitutionModifier: 2,
    intelligence: 10, intelligenceModifier: 0,
    wisdom: 10, wisdomModifier: 0,
    charisma: 8, charismaModifier: -1,
  },
  hitPoints: { max: hp, current: hp, temporary: 0 },
  armorClass: { base: ac, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
  actions: [],
  knownMasteries: [],
});

describe('CreatureCompareModal', () => {
  it('renders comparison table for two creatures and closes on button click', () => {
    const onClose = vi.fn();
    const creatures = [
      makeCreature('c1', 'Goblin', 0.25, 7, 15),
      makeCreature('c2', 'Ogre', 2, 59, 11),
    ];

    render(<CreatureCompareModal isOpen={true} creatures={creatures} onClose={onClose} />);

    const modal = screen.getByTestId('creature-compare-modal');
    expect(modal).toHaveTextContent('Goblin');
    expect(modal).toHaveTextContent('Ogre');
    expect(modal).toHaveTextContent('59');
    expect(modal).toHaveTextContent('15');

    fireEvent.click(screen.getByRole('button', { name: /Cerrar|Close|✕/i }));
    expect(onClose).toHaveBeenCalledTimes(1);
  });
});
