import { describe, it, expect, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import { CreatureDetailModal } from './CreatureDetailModal';
import { ToastProvider } from '../context/ToastContext';
import type { CreatureResponseDto } from '../types/dnd';

const adultBlackDragon: CreatureResponseDto = {
  id: '25b24531-e287-5f3e-9b47-95f58bee09d9',
  name: 'Adult Black Dragon',
  size: 'Huge',
  type: 'Dragon',
  alignment: 'chaotic evil',
  challengeRating: 14,
  speedFeet: 40,
  proficiencyBonus: 5,
  effectiveArmorClass: 19,
  abilityScores: {
    strength: 23,
    strengthModifier: 6,
    dexterity: 14,
    dexterityModifier: 2,
    constitution: 21,
    constitutionModifier: 5,
    intelligence: 14,
    intelligenceModifier: 2,
    wisdom: 13,
    wisdomModifier: 1,
    charisma: 17,
    charismaModifier: 3,
  },
  hitPoints: { max: 195, current: 195, temporary: 0 },
  armorClass: { base: 19, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
  damageResistances: [],
  damageVulnerabilities: [],
  damageImmunities: ['Acid'],
  attacksPerTurn: 3,
  actions: [
    {
      id: 'act-1',
      creatureId: '25b24531-e287-5f3e-9b47-95f58bee09d9',
      name: 'Amphibious',
      type: 'Special',
      description: 'The dragon can breathe air and water.',
      isAttack: false,
      attackBonus: null,
      reachOrRangeFeet: 0,
      damageFormula: '',
      damageType: null,
      attackModifierAbility: null,
      associatedMasteryId: null,
    },
    {
      id: 'act-2',
      creatureId: '25b24531-e287-5f3e-9b47-95f58bee09d9',
      name: 'Bite',
      type: 'Action',
      description: 'Melee Weapon Attack: +11 to hit, reach 10ft.',
      isAttack: true,
      attackBonus: 11,
      reachOrRangeFeet: 10,
      damageFormula: '2d10+6',
      damageType: 'Piercing',
      attackModifierAbility: 'Strength',
      associatedMasteryId: null,
    },
    {
      id: 'act-3',
      creatureId: '25b24531-e287-5f3e-9b47-95f58bee09d9',
      name: 'Wing Attack (Costs 2 Actions)',
      type: 'LegendaryAction',
      description: 'DC 19 Dexterity saving throw.',
      isAttack: false,
      attackBonus: null,
      reachOrRangeFeet: 0,
      damageFormula: '2d6+6',
      damageType: 'Bludgeoning',
      attackModifierAbility: null,
      associatedMasteryId: null,
    },
    {
      id: 'act-4',
      creatureId: '25b24531-e287-5f3e-9b47-95f58bee09d9',
      name: 'Lair Actions - Rules',
      type: 'LairAction',
      description: 'On initiative count 20...',
      isAttack: false,
      attackBonus: null,
      reachOrRangeFeet: 0,
      damageFormula: '',
      damageType: null,
      attackModifierAbility: null,
      associatedMasteryId: null,
    },
    {
      id: 'act-5',
      creatureId: '25b24531-e287-5f3e-9b47-95f58bee09d9',
      name: 'Reference - Original Stat Block',
      type: 'Special',
      description: 'Monster Manual (2014), printed page 88.',
      isAttack: false,
      attackBonus: null,
      reachOrRangeFeet: 0,
      damageFormula: '',
      damageType: null,
      attackModifierAbility: null,
      associatedMasteryId: null,
    },
  ],
  knownMasteries: [],
};

describe('CreatureDetailModal Component Suite', () => {
  it('groups Special traits, Actions, Legendary Actions, Lair Actions, and collapsible Reference block', () => {
    render(
      <ToastProvider>
        <CreatureDetailModal
          creature={adultBlackDragon}
          allMasteries={[]}
          onClose={vi.fn()}
          onOpenAddAction={vi.fn()}
          onLearnMastery={vi.fn()}
        />
      </ToastProvider>
    );

    // Defenses and multiattack rendered
    const defenses = document.getElementById('creature-damage-defenses')!;
    expect(defenses).toHaveTextContent('Acid');

    // Grouped sections
    const specialGroup = screen.getByTestId('action-group-special');
    expect(within(specialGroup).getByText(/Amphibious/i)).toBeInTheDocument();
    // Non-attack trait with 0 reach and empty formula should NOT render "Alcance 0'"
    expect(specialGroup).not.toHaveTextContent("Alcance 0'");

    const actionsGroup = screen.getByTestId('action-group-actions');
    expect(within(actionsGroup).getByText(/Bite/i)).toBeInTheDocument();
    expect(actionsGroup).toHaveTextContent('+11 para impactar');
    expect(actionsGroup).toHaveTextContent('2d10+6 Piercing');

    const legendaryGroup = screen.getByTestId('action-group-legendary');
    expect(within(legendaryGroup).getByText(/Wing Attack/i)).toBeInTheDocument();
    expect(legendaryGroup).toHaveTextContent('2d6+6 Bludgeoning');

    const lairGroup = screen.getByTestId('action-group-lair');
    expect(within(lairGroup).getByText(/Lair Actions - Rules/i)).toBeInTheDocument();

    const refCollapse = screen.getByTestId('action-group-reference');
    expect(refCollapse.tagName).toBe('DETAILS');
    expect(refCollapse).toHaveTextContent('Reference - Original Stat Block');
  });
});
