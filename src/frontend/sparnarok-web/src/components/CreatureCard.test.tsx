import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { CreatureCard } from './CreatureCard';
import type { CreatureResponseDto } from '../types/dnd';

const sampleCreature: CreatureResponseDto = {
  id: 'c-dragon-1',
  name: 'Young Red Dragon',
  size: 'Large',
  type: 'Dragon',
  alignment: 'Chaotic Evil',
  challengeRating: 10,
  proficiencyBonus: 4,
  speedFeet: 40,
  effectiveArmorClass: 18,
  armorClass: { base: 18, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
  hitPoints: { max: 178, current: 178, temporary: 0 },
  abilityScores: {
    strength: 23,
    dexterity: 10,
    constitution: 21,
    intelligence: 14,
    wisdom: 11,
    charisma: 19,
    strengthModifier: 6,
    dexterityModifier: 0,
    constitutionModifier: 5,
    intelligenceModifier: 2,
    wisdomModifier: 0,
    charismaModifier: 4,
  },
  actions: [],
  knownMasteries: [
    {
      id: 'm-1',
      name: 'Topple',
      property: 'Topple',
      prerequisiteWeapon: 'Battleaxe',
      description: 'Forces a CON save or knocks prone.',
    },
  ],
};

describe('CreatureCard Component Suite', () => {
  it('renders creature vitals, ability modifiers, and weapon masteries', () => {
    render(
      <CreatureCard creature={sampleCreature} onSelect={vi.fn()} onDelete={vi.fn()} />
    );

    expect(screen.getByText('Young Red Dragon')).toBeInTheDocument();
    expect(screen.getByText('18')).toBeInTheDocument();
    expect(screen.getByText('178')).toBeInTheDocument();
    expect(screen.getByText("40'")).toBeInTheDocument();
    expect(screen.getByText('+6')).toBeInTheDocument();
    expect(screen.getByText(/✦ Topple/)).toBeInTheDocument();
  });

  it('invokes onSelect and onDelete callbacks when buttons are clicked', () => {
    const onSelect = vi.fn();
    const onDelete = vi.fn();

    render(
      <CreatureCard creature={sampleCreature} onSelect={onSelect} onDelete={onDelete} />
    );

    fireEvent.click(screen.getByRole('button', { name: /viewDetails|→/i }));
    expect(onSelect).toHaveBeenCalledWith(sampleCreature);

    fireEvent.click(screen.getByRole('button', { name: /Young Red Dragon/i }));
    expect(onDelete).toHaveBeenCalledWith('c-dragon-1', 'Young Red Dragon');
  });
});
