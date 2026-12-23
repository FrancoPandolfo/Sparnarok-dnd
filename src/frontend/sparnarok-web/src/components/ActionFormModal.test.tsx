import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { ActionFormModal } from './ActionFormModal';
import type { CreatureResponseDto } from '../types/dnd';

const mockCreature: CreatureResponseDto = {
  id: 'creature-1',
  name: 'Goblin Raider',
  size: 'Small',
  type: 'Humanoid',
  alignment: 'Neutral Evil',
  challengeRating: 0.25,
  proficiencyBonus: 2,
  speedFeet: 30,
  effectiveArmorClass: 15,
  armorClass: { base: 13, shieldBonus: 0, allowsDexterityModifier: true, maxDexterityModifier: null },
  hitPoints: { max: 7, current: 7, temporary: 0 },
  abilityScores: {
    strength: 8,
    dexterity: 14,
    constitution: 10,
    intelligence: 10,
    wisdom: 8,
    charisma: 8,
    strengthModifier: -1,
    dexterityModifier: 2,
    constitutionModifier: 0,
    intelligenceModifier: 0,
    wisdomModifier: -1,
    charismaModifier: -1,
  },
  actions: [],
  knownMasteries: [],
};

describe('ActionFormModal Component Suite', () => {
  it('validates required action name before submitting', async () => {
    const onSubmit = vi.fn();
    render(
      <ActionFormModal
        creature={mockCreature}
        allMasteries={[]}
        isOpen={true}
        onClose={vi.fn()}
        onSubmit={onSubmit}
      />
    );

    const form = screen.getByRole('dialog').querySelector('form')!;
    fireEvent.submit(form);

    expect(await screen.findByText(/obligatorio/i)).toBeInTheDocument();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it('submits valid action payload and closes modal', async () => {
    const onSubmit = vi.fn().mockResolvedValueOnce(undefined);
    const onClose = vi.fn();

    render(
      <ActionFormModal
        creature={mockCreature}
        allMasteries={[]}
        isOpen={true}
        onClose={onClose}
        onSubmit={onSubmit}
      />
    );

    const nameInput = screen.getByRole('dialog').querySelector('#action-name') as HTMLInputElement;
    fireEvent.change(nameInput, { target: { value: 'Scimitar Slash' } });

    const form = screen.getByRole('dialog').querySelector('form')!;
    fireEvent.submit(form);

    await waitFor(() => {
      expect(onSubmit).toHaveBeenCalledWith(
        'creature-1',
        expect.objectContaining({
          name: 'Scimitar Slash',
          isAttack: true,
        })
      );
      expect(onClose).toHaveBeenCalledTimes(1);
    });
  });

  it('displays error banner when onSubmit rejects', async () => {
    const onSubmit = vi.fn().mockRejectedValueOnce(new Error('Fórmula de daño inválida'));

    render(
      <ActionFormModal
        creature={mockCreature}
        allMasteries={[]}
        isOpen={true}
        onClose={vi.fn()}
        onSubmit={onSubmit}
      />
    );

    const nameInput = screen.getByRole('dialog').querySelector('#action-name') as HTMLInputElement;
    fireEvent.change(nameInput, { target: { value: 'Broken Attack' } });

    const form = screen.getByRole('dialog').querySelector('form')!;
    fireEvent.submit(form);

    expect(await screen.findByText(/Fórmula de daño inválida/i)).toBeInTheDocument();
  });
});
