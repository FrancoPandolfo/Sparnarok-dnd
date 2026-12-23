import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { CustomHeroModal } from './CustomHeroModal';

const downloadJsonSpy = vi.fn();
const downloadPdfSpy = vi.fn().mockResolvedValue(undefined);

vi.mock('../utils/characterImport', async () => {
  const actual = await vi.importActual<typeof import('../utils/characterImport')>('../utils/characterImport');
  return {
    ...actual,
    downloadHeroJsonFile: (...args: unknown[]) => downloadJsonSpy(...args),
  };
});

vi.mock('../utils/heroPdfExport', async () => {
  const actual = await vi.importActual<typeof import('../utils/heroPdfExport')>('../utils/heroPdfExport');
  return {
    ...actual,
    downloadHeroPdfFile: (...args: unknown[]) => downloadPdfSpy(...args),
  };
});

describe('CustomHeroModal 2024 Fullscreen & Export Suite', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('toggles fullscreen mode, lists all 12 official 2024 classes + 4 subclasses per class, and submits extended sheet', async () => {
    const onSaveHero = vi.fn().mockImplementation(async (req) => ({
      id: 'hero-2024-1',
      name: req.name,
      size: 'Medium',
      type: 'Humanoid',
      alignment: 'Heroic',
      challengeRating: 1,
      speedFeet: req.speedFeet,
      proficiencyBonus: 3,
      effectiveArmorClass: req.armorClass,
      abilityScores: {
        strength: req.strength,
        strengthModifier: 3,
        dexterity: req.dexterity,
        dexterityModifier: 2,
        constitution: req.constitution,
        constitutionModifier: 2,
        intelligence: req.intelligence,
        intelligenceModifier: 0,
        wisdom: req.wisdom,
        wisdomModifier: 0,
        charisma: req.charisma,
        charismaModifier: 0,
      },
      hitPoints: { max: req.maxHitPoints, current: req.maxHitPoints, temporary: 0 },
      armorClass: { base: req.armorClass, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
      actions: [],
      knownMasteries: [],
      isPlayerCharacter: true,
      level: req.level,
      archetype: req.archetype,
      characterSheet: req.characterSheet,
    }));
    const onHeroSaved = vi.fn();

    render(
      <CustomHeroModal
        isOpen={true}
        onClose={vi.fn()}
        onSaveHero={onSaveHero}
        onHeroSaved={onHeroSaved}
      />
    );

    const modalEl = document.getElementById('custom-hero-modal')!;
    expect(modalEl.getAttribute('data-fullscreen')).toBe('false');

    // Toggle fullscreen (also auto-opens extended sheet details)
    fireEvent.click(document.getElementById('toggle-custom-hero-fullscreen-btn')!);
    expect(modalEl.getAttribute('data-fullscreen')).toBe('true');
    expect(screen.getByTestId('hero-extended-sheet-panel')).toBeInTheDocument();

    // Verify 12 official 2024 classes + optional blank option = 13 options
    const classSelect = document.getElementById('hero-class-select') as HTMLSelectElement;
    expect(classSelect.options.length).toBe(13);

    fireEvent.change(classSelect, { target: { value: 'Paladin' } });

    const subclassSelect = document.getElementById('hero-subclass-select') as HTMLSelectElement;
    expect(subclassSelect.options.length).toBe(5); // blank + 4 official 2024 Paladin subclasses
    fireEvent.change(subclassSelect, { target: { value: 'Oath of Devotion' } });

    fireEvent.change(document.getElementById('hero-name-input')!, {
      target: { value: 'Sir Kaelen' },
    });
    fireEvent.change(document.getElementById('hero-species-select')!, {
      target: { value: 'Human' },
    });

    // Export template JSON, current JSON, and current PDF
    fireEvent.click(document.getElementById('download-hero-template-btn')!);
    expect(downloadJsonSpy).toHaveBeenCalledWith('sparnarok-hero-template.json', expect.stringContaining('Oath of Devotion'));

    fireEvent.click(document.getElementById('export-hero-json-btn')!);
    expect(downloadJsonSpy).toHaveBeenCalledWith('sparnarok-hero-sir-kaelen.json', expect.stringContaining('"characterClass": "Paladin"'));

    fireEvent.click(document.getElementById('export-hero-pdf-btn')!);
    await waitFor(() => {
      expect(downloadPdfSpy).toHaveBeenCalledWith(
        'sparnarok-hero-sir-kaelen.pdf',
        expect.objectContaining({
          name: 'Sir Kaelen',
          characterSheet: expect.objectContaining({
            characterClass: 'Paladin',
            subclass: 'Oath of Devotion',
            species: 'Human',
          }),
        })
      );
    });

    // Submit form and verify characterSheet is persisted
    const form = modalEl.querySelector('form')!;
    fireEvent.submit(form);

    await waitFor(() => {
      expect(onSaveHero).toHaveBeenCalledWith(
        expect.objectContaining({
          name: 'Sir Kaelen',
          characterSheet: expect.objectContaining({
            characterClass: 'Paladin',
            subclass: 'Oath of Devotion',
            species: 'Human',
          }),
        })
      );
      expect(onHeroSaved).toHaveBeenCalledTimes(1);
    });
  });

  it('auto-fills name from name-only Party slot and links saved hero to that Party', async () => {
    const onSaveHero = vi.fn().mockResolvedValue({
      id: 'hero-elendur-1',
      name: 'Elendur',
      size: 'Medium',
      type: 'Humanoid',
      alignment: 'Heroic',
      challengeRating: 1,
      speedFeet: 30,
      proficiencyBonus: 2,
      effectiveArmorClass: 16,
      abilityScores: {
        strength: 16,
        strengthModifier: 3,
        dexterity: 14,
        dexterityModifier: 2,
        constitution: 14,
        constitutionModifier: 2,
        intelligence: 10,
        intelligenceModifier: 0,
        wisdom: 10,
        wisdomModifier: 0,
        charisma: 10,
        charismaModifier: 0,
      },
      hitPoints: { max: 35, current: 35, temporary: 0 },
      armorClass: { base: 16, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
      actions: [],
      knownMasteries: [],
      isPlayerCharacter: true,
      ownerUserId: 'user-player-1',
      level: 5,
    });
    const onHeroSaved = vi.fn();
    const onLinkHeroToParty = vi.fn().mockResolvedValue(undefined);

    render(
      <CustomHeroModal
        isOpen={true}
        onClose={vi.fn()}
        onSaveHero={onSaveHero}
        onHeroSaved={onHeroSaved}
        currentUserId="user-player-1"
        onLinkHeroToParty={onLinkHeroToParty}
        parties={[
          {
            id: 'party-dawn-1',
            name: 'Compañía del Alba',
            ownerUserId: 'dm-1',
            createdAt: '2026-01-01T00:00:00Z',
            members: [],
            partyMembers: [
              {
                id: 'pm-1',
                partyId: 'party-dawn-1',
                userId: 'user-player-1',
                role: 'Player',
                inGameName: 'Elendur',
                joinedAt: '2026-01-01T00:00:00Z',
              },
            ],
          },
        ]}
      />
    );

    const linkSelect = document.getElementById('hero-link-party-select') as HTMLSelectElement;
    expect(linkSelect).not.toBeNull();
    fireEvent.change(linkSelect, { target: { value: 'party-dawn-1' } });

    // Name input is auto-filled from the name-only Party slot
    const nameInput = document.getElementById('hero-name-input') as HTMLInputElement;
    expect(nameInput.value).toBe('Elendur');

    const form = document.getElementById('custom-hero-modal')!.querySelector('form')!;
    fireEvent.submit(form);

    await waitFor(() => {
      expect(onSaveHero).toHaveBeenCalledWith(expect.objectContaining({ name: 'Elendur' }));
      expect(onLinkHeroToParty).toHaveBeenCalledWith(
        'party-dawn-1',
        expect.objectContaining({ id: 'hero-elendur-1', name: 'Elendur' })
      );
    });
  });
});
