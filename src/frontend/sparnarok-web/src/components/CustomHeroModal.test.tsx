import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, fireEvent } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { CustomHeroModal } from './CustomHeroModal';
import i18n from '../i18n';
import type { CreatureResponseDto } from '../types/dnd';

describe('CustomHeroModal Component', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('es');
  });

  const mockSavedHero: CreatureResponseDto = {
    id: 'hero-1',
    name: 'Paladín Roland',
    size: 'Medium',
    type: 'Humanoid',
    alignment: 'Heroic',
    challengeRating: 1,
    speedFeet: 30,
    proficiencyBonus: 2,
    effectiveArmorClass: 18,
    isPlayerCharacter: true,
    level: 5,
    archetype: 'Fighter 2H',
    expectedDpr: 19.4,
    abilityScores: {
      strength: 18,
      strengthModifier: 4,
      dexterity: 12,
      dexterityModifier: 1,
      constitution: 16,
      constitutionModifier: 3,
      intelligence: 10,
      intelligenceModifier: 0,
      wisdom: 12,
      wisdomModifier: 1,
      charisma: 16,
      charismaModifier: 3,
    },
    hitPoints: { max: 52, current: 52, temporary: 0 },
    armorClass: { base: 18, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
    actions: [],
    knownMasteries: [],
  };

  it('does not render when isOpen is false', () => {
    const { container } = render(
      <CustomHeroModal
        isOpen={false}
        onClose={vi.fn()}
        onSaveHero={vi.fn()}
        onHeroSaved={vi.fn()}
      />
    );
    expect(container.firstChild).toBeNull();
  });

  it('renders all form fields including archetype, level, and expected DPR when isOpen is true', () => {
    render(
      <CustomHeroModal
        isOpen={true}
        onClose={vi.fn()}
        onSaveHero={vi.fn()}
        onHeroSaved={vi.fn()}
      />
    );

    expect(screen.getByText(/Añadir Héroe Custom/i)).toBeInTheDocument();
    expect(document.getElementById('hero-name-input')).toBeInTheDocument();
    expect(document.getElementById('hero-ac-input')).toBeInTheDocument();
    expect(document.getElementById('hero-hp-input')).toBeInTheDocument();
    expect(document.getElementById('hero-str-input')).toBeInTheDocument();
    expect(document.getElementById('hero-dex-input')).toBeInTheDocument();
    expect(document.getElementById('hero-con-input')).toBeInTheDocument();
    expect(document.getElementById('hero-archetype-select')).toBeInTheDocument();
    expect(document.getElementById('hero-level-select')).toBeInTheDocument();
    expect(document.getElementById('hero-expected-dpr-display')).toBeInTheDocument();
    expect(document.getElementById('save-custom-hero-btn')).toBeInTheDocument();

    // Default Fighter 2H Level 5 gives 19.4 DPR
    expect(screen.getByText('19.4 DPR')).toBeInTheDocument();
  });

  it('updates live Expected DPR when selecting a different archetype or level', async () => {
    render(
      <CustomHeroModal
        isOpen={true}
        onClose={vi.fn()}
        onSaveHero={vi.fn()}
        onHeroSaved={vi.fn()}
      />
    );

    const levelSelect = document.getElementById('hero-level-select') as HTMLSelectElement;
    await userEvent.selectOptions(levelSelect, '1');

    // Fighter 2H Level 1 has 9.2 DPR
    expect(screen.getByText('9.2 DPR')).toBeInTheDocument();

    const archetypeSelect = document.getElementById('hero-archetype-select') as HTMLSelectElement;
    await userEvent.selectOptions(archetypeSelect, 'Ranger Ranged');

    // Ranger Ranged Level 1 has 7.5 DPR
    expect(screen.getByText('7.5 DPR')).toBeInTheDocument();
  });

  it('submits valid hero data with expected DPR and triggers callbacks', async () => {
    const mockSave = vi.fn().mockResolvedValue(mockSavedHero);
    const mockSaved = vi.fn();
    const mockClose = vi.fn();

    render(
      <CustomHeroModal
        isOpen={true}
        onClose={mockClose}
        onSaveHero={mockSave}
        onHeroSaved={mockSaved}
      />
    );

    const nameInput = document.getElementById('hero-name-input') as HTMLInputElement;
    const acInput = document.getElementById('hero-ac-input') as HTMLInputElement;
    const hpInput = document.getElementById('hero-hp-input') as HTMLInputElement;

    await userEvent.type(nameInput, 'Paladín Roland');
    await userEvent.clear(acInput);
    await userEvent.type(acInput, '18');
    await userEvent.clear(hpInput);
    await userEvent.type(hpInput, '52');

    const saveBtn = document.getElementById('save-custom-hero-btn') as HTMLButtonElement;
    await userEvent.click(saveBtn);

    await waitFor(() => {
      expect(mockSave).toHaveBeenCalledWith({
        name: 'Paladín Roland',
        armorClass: 18,
        maxHitPoints: 52,
        speedFeet: 30,
        strength: 16,
        dexterity: 14,
        constitution: 14,
        intelligence: 10,
        wisdom: 10,
        charisma: 10,
        level: 5,
        archetype: 'Fighter 2H',
        expectedDpr: 19.4,
        attackName: 'Fighter 2H Baseline',
        damageFormula: '19.4 DPR',
        attackModifierAbility: 'Strength',
      });
      expect(mockSaved).toHaveBeenCalledWith(mockSavedHero);
      expect(mockClose).toHaveBeenCalled();
    });
  });

  it('maps attackModifierAbility dynamically based on selected archetype (Dexterity / Charisma)', async () => {
    const mockSave = vi.fn().mockResolvedValue(mockSavedHero);

    render(
      <CustomHeroModal
        isOpen={true}
        onClose={vi.fn()}
        onSaveHero={mockSave}
        onHeroSaved={vi.fn()}
      />
    );

    const nameInput = document.getElementById('hero-name-input') as HTMLInputElement;
    const archetypeSelect = document.getElementById('hero-archetype-select') as HTMLSelectElement;
    const saveBtn = document.getElementById('save-custom-hero-btn') as HTMLButtonElement;

    await userEvent.type(nameInput, 'Legolas');
    await userEvent.selectOptions(archetypeSelect, 'Ranger Ranged');
    await userEvent.click(saveBtn);

    await waitFor(() => {
      expect(mockSave).toHaveBeenCalledWith(
        expect.objectContaining({
          name: 'Legolas',
          archetype: 'Ranger Ranged',
          attackModifierAbility: 'Dexterity',
        })
      );
    });

    await userEvent.type(nameInput, 'Wyll');
    await userEvent.selectOptions(archetypeSelect, 'Warlock Eldritch Blast');
    await userEvent.click(saveBtn);

    await waitFor(() => {
      expect(mockSave).toHaveBeenCalledWith(
        expect.objectContaining({
          name: 'Wyll',
          archetype: 'Warlock Eldritch Blast',
          attackModifierAbility: 'Charisma',
        })
      );
    });
  });

  it('displays error message if save fails', async () => {
    const mockSave = vi.fn().mockRejectedValue(new Error('Duplicate name or validation error'));

    render(
      <CustomHeroModal
        isOpen={true}
        onClose={vi.fn()}
        onSaveHero={mockSave}
        onHeroSaved={vi.fn()}
      />
    );

    const nameInput = document.getElementById('hero-name-input') as HTMLInputElement;
    await userEvent.type(nameInput, 'Hero Error');

    const saveBtn = document.getElementById('save-custom-hero-btn') as HTMLButtonElement;
    await userEvent.click(saveBtn);

    await waitFor(() => {
      expect(screen.getByText('Duplicate name or validation error')).toBeInTheDocument();
    });
  });

  it('imports a Sparnarok JSON file, pre-fills detailed stats, detects existing hero upsert, and calls onUpsertHero', async () => {
    const existingHero = {
      id: 'hero-existing-1',
      name: 'Sir Kaelen',
      size: 'Medium' as const,
      type: 'Humanoid' as const,
      alignment: 'Heroic',
      challengeRating: 1,
      speedFeet: 30,
      proficiencyBonus: 2,
      effectiveArmorClass: 17,
      isPlayerCharacter: true,
      level: 4,
      archetype: 'Paladin 2H',
      expectedDpr: 18,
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
      hitPoints: { max: 36, current: 36, temporary: 0 },
      armorClass: { base: 17, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
      actions: [],
      knownMasteries: [],
    };

    const mockUpsert = vi.fn().mockResolvedValue({
      action: 'updated',
      creature: { ...existingHero, level: 5, hitPoints: { max: 44, current: 44, temporary: 0 } },
    });
    const mockSaved = vi.fn();

    render(
      <CustomHeroModal
        isOpen={true}
        onClose={vi.fn()}
        onSaveHero={vi.fn()}
        onUpsertHero={mockUpsert}
        existingHeroes={[existingHero]}
        onHeroSaved={mockSaved}
      />
    );

    const fileInput = document.getElementById('import-hero-file-input') as HTMLInputElement;
    const jsonPayload = JSON.stringify({
      schema: 'sparnarok-hero-v1',
      hero: {
        name: 'Sir Kaelen',
        level: 5,
        archetype: 'Paladin 2H',
        maxHitPoints: 44,
        armorClass: 18,
        speedFeet: 35,
        abilityScores: { strength: 18, dexterity: 10, constitution: 14, intelligence: 11, wisdom: 13, charisma: 16 },
        primaryAttack: { name: 'Espada Larga', damageFormula: '1d8+4', modifierAbility: 'Strength' },
      },
    });
    const mockFile = {
      name: 'sir-kaelen.json',
      type: 'application/json',
      size: jsonPayload.length,
      text: vi.fn().mockResolvedValue(jsonPayload),
    } as unknown as File;

    fireEvent.change(fileInput, { target: { files: [mockFile] } });

    await waitFor(() => {
      expect(screen.getByTestId('hero-import-status')).toBeInTheDocument();
      expect(screen.getByTestId('hero-upsert-notice')).toBeInTheDocument();
    });

    expect((document.getElementById('hero-int-input') as HTMLInputElement).value).toBe('11');
    expect((document.getElementById('hero-speed-input') as HTMLInputElement).value).toBe('35');
    expect((document.getElementById('hero-attack-name-input') as HTMLInputElement).value).toBe('Espada Larga');

    await userEvent.click(document.getElementById('save-custom-hero-btn')!);

    await waitFor(() => {
      expect(mockUpsert).toHaveBeenCalledWith(
        expect.objectContaining({
          name: 'Sir Kaelen',
          level: 5,
          maxHitPoints: 44,
          armorClass: 18,
          intelligence: 11,
          wisdom: 13,
          speedFeet: 35,
          attackName: 'Espada Larga',
          damageFormula: '1d8+4',
        })
      );
      expect(mockSaved).toHaveBeenCalledTimes(1);
    });
  });
});
