import React, { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type {
  AbilityScoreType,
  CharacterSheetProfileDto,
  CreateCustomHeroRequestDto,
  CreatureResponseDto,
  UpsertCustomHeroResponseDto,
} from '../types/dnd';
import type { PartyResponseDto } from '../types/partyEncounter';
import { calculateExpectedDpr } from '../services/apiClient';
import {
  buildHeroTemplateJson,
  downloadHeroJsonFile,
  exportHeroRequestToJson,
  parseCharacterImportFile,
  type CharacterImportSource,
} from '../utils/characterImport';
import { downloadHeroPdfFile } from '../utils/heroPdfExport';
import {
  computeProficiencyBonusForLevel,
  DND_2024_ALIGNMENTS,
  DND_2024_BACKGROUNDS,
  DND_2024_CLASSES,
  DND_2024_SKILLS,
  DND_2024_SPECIES,
  DND_2024_WEAPON_MASTERIES,
  findDnd2024Class,
} from '../data/dnd2024CharacterCatalog';

export interface CustomHeroModalProps {
  isOpen: boolean;
  onClose: () => void;
  onSaveHero: (request: CreateCustomHeroRequestDto) => Promise<CreatureResponseDto>;
  onHeroSaved: (hero: CreatureResponseDto) => void;
  existingHeroes?: CreatureResponseDto[];
  initialHero?: CreatureResponseDto | null;
  onUpsertHero?: (request: CreateCustomHeroRequestDto) => Promise<UpsertCustomHeroResponseDto>;
  /** Partys del usuario para vincular el personaje recién creado a un slot solo-nombre o como extra. */
  parties?: PartyResponseDto[];
  currentUserId?: string | null;
  initialLinkPartyId?: string | null;
  initialHeroName?: string | null;
  onLinkHeroToParty?: (partyId: string, hero: CreatureResponseDto) => Promise<void>;
}

export const ARCHETYPES = [
  'Fighter 2H',
  'Ranger Ranged',
  'Paladin 2H',
  'Barbarian 2H',
  'Rogue Sneak Attack',
  'Warlock Eldritch Blast',
] as const;

const ABILITY_OPTIONS: AbilityScoreType[] = [
  'Strength',
  'Dexterity',
  'Constitution',
  'Intelligence',
  'Wisdom',
  'Charisma',
];

const formatMod = (score: number): string => {
  const mod = Math.floor((score - 10) / 2);
  return mod >= 0 ? `+${mod}` : `${mod}`;
};

const defaultAbilityForArchetype = (archetype: string): AbilityScoreType => {
  if (archetype === 'Ranger Ranged' || archetype === 'Rogue Sneak Attack') return 'Dexterity';
  if (archetype === 'Warlock Eldritch Blast') return 'Charisma';
  return 'Strength';
};

const toSlug = (raw: string): string =>
  (raw.trim() || 'personaje').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'personaje';

/**
 * Modal interactivo (con modo pantalla completa) para crear, editar en detalle
 * o importar/exportar (.pdf / .json / plantilla .json) personajes D&D 5e (2024)
 * con las 12 clases oficiales, 48 subclases oficiales y campos extendidos opcionales.
 */
export const CustomHeroModal: React.FC<CustomHeroModalProps> = ({
  isOpen,
  onClose,
  onSaveHero,
  onHeroSaved,
  existingHeroes = [],
  initialHero = null,
  onUpsertHero,
  parties = [],
  currentUserId = null,
  initialLinkPartyId = null,
  initialHeroName = null,
  onLinkHeroToParty,
}) => {
  const { t, i18n } = useTranslation();
  const isEs = (i18n?.language || 'es').toLowerCase().startsWith('es');

  // Core combat & stats
  const [name, setName] = useState('');
  const [armorClass, setArmorClass] = useState(16);
  const [maxHitPoints, setMaxHitPoints] = useState(35);
  const [speedFeet, setSpeedFeet] = useState(30);
  const [strength, setStrength] = useState(16);
  const [dexterity, setDexterity] = useState(14);
  const [constitution, setConstitution] = useState(14);
  const [intelligence, setIntelligence] = useState(10);
  const [wisdom, setWisdom] = useState(10);
  const [charisma, setCharisma] = useState(10);
  const [archetype, setArchetype] = useState<string>('Fighter 2H');
  const [level, setLevel] = useState<number>(5);
  const [customDprInput, setCustomDprInput] = useState<string>('');
  const [attackName, setAttackName] = useState<string>('');
  const [damageFormula, setDamageFormula] = useState<string>('');
  const [attackModifierAbility, setAttackModifierAbility] = useState<AbilityScoreType>('Strength');

  // Extended optional D&D 5e 2024 character sheet fields
  const [characterClass, setCharacterClass] = useState<string>('');
  const [subclass, setSubclass] = useState<string>('');
  const [species, setSpecies] = useState<string>('');
  const [background, setBackground] = useState<string>('');
  const [alignment, setAlignment] = useState<string>('');
  const [hitDice, setHitDice] = useState<string>('');
  const [initiativeBonusInput, setInitiativeBonusInput] = useState<string>('');
  const [passivePerceptionInput, setPassivePerceptionInput] = useState<string>('');
  const [savingThrowProficiencies, setSavingThrowProficiencies] = useState<string[]>([]);
  const [skillProficiencies, setSkillProficiencies] = useState<string[]>([]);
  const [weaponMasteries, setWeaponMasteries] = useState<string[]>([]);
  const [languages, setLanguages] = useState<string>('');
  const [senses, setSenses] = useState<string>('');
  const [equipmentNotes, setEquipmentNotes] = useState<string>('');
  const [featuresAndTraits, setFeaturesAndTraits] = useState<string>('');
  const [spellsNotes, setSpellsNotes] = useState<string>('');
  const [backstoryNotes, setBackstoryNotes] = useState<string>('');

  // UI state
  const [selectedLinkPartyId, setSelectedLinkPartyId] = useState<string>('');
  const [isFullscreen, setIsFullscreen] = useState(false);
  const [showExtendedSheet, setShowExtendedSheet] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [isImporting, setIsImporting] = useState(false);
  const [isExportingPdf, setIsExportingPdf] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [importNotice, setImportNotice] = useState<{
    source: CharacterImportSource;
    warnings: string[];
  } | null>(null);

  const fileInputRef = useRef<HTMLInputElement | null>(null);

  const applyCharacterSheet = (sheet?: CharacterSheetProfileDto | null) => {
    setCharacterClass(sheet?.characterClass || '');
    setSubclass(sheet?.subclass || '');
    setSpecies(sheet?.species || '');
    setBackground(sheet?.background || '');
    setAlignment(sheet?.alignment || '');
    setHitDice(sheet?.hitDice || '');
    setInitiativeBonusInput(
      typeof sheet?.initiativeBonus === 'number' ? String(sheet.initiativeBonus) : ''
    );
    setPassivePerceptionInput(
      typeof sheet?.passivePerception === 'number' ? String(sheet.passivePerception) : ''
    );
    setSavingThrowProficiencies(sheet?.savingThrowProficiencies ? [...sheet.savingThrowProficiencies] : []);
    setSkillProficiencies(sheet?.skillProficiencies ? [...sheet.skillProficiencies] : []);
    setWeaponMasteries(sheet?.weaponMasteries ? [...sheet.weaponMasteries] : []);
    setLanguages(sheet?.languages || '');
    setSenses(sheet?.senses || '');
    setEquipmentNotes(sheet?.equipmentNotes || '');
    setFeaturesAndTraits(sheet?.featuresAndTraits || '');
    setSpellsNotes(sheet?.spellsNotes || '');
    setBackstoryNotes(sheet?.backstoryNotes || '');

    const hasDetails = Boolean(
      sheet?.savingThrowProficiencies?.length ||
        sheet?.skillProficiencies?.length ||
        sheet?.weaponMasteries?.length ||
        sheet?.languages ||
        sheet?.senses ||
        sheet?.equipmentNotes ||
        sheet?.featuresAndTraits ||
        sheet?.spellsNotes ||
        sheet?.backstoryNotes
    );
    if (hasDetails) {
      setShowExtendedSheet(true);
    }
  };

  const resetDefaults = () => {
    setName('');
    setArmorClass(16);
    setMaxHitPoints(35);
    setSpeedFeet(30);
    setStrength(16);
    setDexterity(14);
    setConstitution(14);
    setIntelligence(10);
    setWisdom(10);
    setCharisma(10);
    setArchetype('Fighter 2H');
    setLevel(5);
    setCustomDprInput('');
    setAttackName('');
    setDamageFormula('');
    setAttackModifierAbility('Strength');
    applyCharacterSheet(null);
    setShowExtendedSheet(false);
    setIsFullscreen(false);
    setSelectedLinkPartyId('');
    setErrorMessage(null);
    setImportNotice(null);
  };

  useEffect(() => {
    if (!isOpen) return;
    if (initialHero) {
      const firstAttack = initialHero.actions?.find((a) => a.isAttack) ?? initialHero.actions?.[0];
      const resolvedArchetype = initialHero.archetype || 'Fighter 2H';
      setName(initialHero.name);
      setArmorClass(initialHero.effectiveArmorClass);
      setMaxHitPoints(initialHero.hitPoints.max);
      setSpeedFeet(initialHero.speedFeet ?? 30);
      setStrength(initialHero.abilityScores.strength);
      setDexterity(initialHero.abilityScores.dexterity);
      setConstitution(initialHero.abilityScores.constitution);
      setIntelligence(initialHero.abilityScores.intelligence);
      setWisdom(initialHero.abilityScores.wisdom);
      setCharisma(initialHero.abilityScores.charisma);
      setArchetype(resolvedArchetype);
      setLevel(initialHero.level ?? 1);
      setCustomDprInput(
        typeof initialHero.expectedDpr === 'number' ? String(initialHero.expectedDpr) : ''
      );
      setAttackName(firstAttack?.name || '');
      setDamageFormula(firstAttack?.damageFormula || '');
      setAttackModifierAbility(
        firstAttack?.attackModifierAbility || defaultAbilityForArchetype(resolvedArchetype)
      );
      applyCharacterSheet(initialHero.characterSheet);
      setSelectedLinkPartyId('');
      setErrorMessage(null);
      setImportNotice(null);
    } else {
      resetDefaults();
      if (initialHeroName) {
        setName(initialHeroName);
      }
      if (initialLinkPartyId) {
        setSelectedLinkPartyId(initialLinkPartyId);
      }
    }
  }, [isOpen, initialHero, initialHeroName, initialLinkPartyId]);

  const partyLinkOptions = useMemo(() => {
    if (!parties || parties.length === 0) return [];
    return parties.map((party) => {
      const myMembership = currentUserId
        ? party.partyMembers?.find((pm) => pm.userId === currentUserId)
        : undefined;
      const inGameName = myMembership?.inGameName?.trim() || '';
      const hasLinkedHeroInParty = Boolean(
        currentUserId &&
          (party.members ?? []).some(
            (m) => m.isPlayerCharacter && m.ownerUserId === currentUserId
          )
      );
      const isNameOnlySlot = Boolean(inGameName && !hasLinkedHeroInParty);
      return {
        partyId: party.id,
        partyName: party.name,
        inGameName,
        isNameOnlySlot,
      };
    });
  }, [parties, currentUserId]);

  const selectedClassDef = useMemo(() => findDnd2024Class(characterClass), [characterClass]);
  const proficiencyBonus = useMemo(() => computeProficiencyBonusForLevel(level), [level]);
  const baselineDpr = useMemo(() => calculateExpectedDpr(archetype, level), [archetype, level]);

  const effectiveDpr = useMemo(() => {
    const trimmed = customDprInput.trim();
    if (!trimmed) return baselineDpr;
    const parsed = Number(trimmed);
    return Number.isFinite(parsed) && parsed >= 0 ? parsed : baselineDpr;
  }, [customDprInput, baselineDpr]);

  const matchedExistingHero = useMemo(() => {
    const normalized = name.trim().toLowerCase();
    if (!normalized) return null;
    if (initialHero && initialHero.name.trim().toLowerCase() === normalized) {
      return initialHero;
    }
    return (
      existingHeroes.find(
        (h) => h.isPlayerCharacter && h.name.trim().toLowerCase() === normalized
      ) ?? null
    );
  }, [name, existingHeroes, initialHero]);

  if (!isOpen) return null;

  const buildCharacterSheetPayload = (): CharacterSheetProfileDto | undefined => {
    const parseOptInt = (raw: string): number | undefined => {
      const trimmed = raw.trim();
      if (!trimmed) return undefined;
      const n = Number(trimmed);
      return Number.isFinite(n) ? Math.round(n) : undefined;
    };

    const sheet: CharacterSheetProfileDto = {
      characterClass: characterClass.trim() || undefined,
      subclass: subclass.trim() || undefined,
      species: species.trim() || undefined,
      background: background.trim() || undefined,
      alignment: alignment.trim() || undefined,
      hitDice: hitDice.trim() || undefined,
      initiativeBonus: parseOptInt(initiativeBonusInput),
      passivePerception: parseOptInt(passivePerceptionInput),
      savingThrowProficiencies: savingThrowProficiencies.length > 0 ? savingThrowProficiencies : undefined,
      skillProficiencies: skillProficiencies.length > 0 ? skillProficiencies : undefined,
      weaponMasteries: weaponMasteries.length > 0 ? weaponMasteries : undefined,
      languages: languages.trim() || undefined,
      senses: senses.trim() || undefined,
      equipmentNotes: equipmentNotes.trim() || undefined,
      featuresAndTraits: featuresAndTraits.trim() || undefined,
      spellsNotes: spellsNotes.trim() || undefined,
      backstoryNotes: backstoryNotes.trim() || undefined,
    };

    const hasAny = Object.values(sheet).some((v) =>
      Array.isArray(v) ? v.length > 0 : v !== undefined && v !== null && v !== ''
    );
    return hasAny ? sheet : undefined;
  };

  const buildCurrentHeroPayload = (): CreateCustomHeroRequestDto => {
    const sheet = buildCharacterSheetPayload();
    return {
      name: name.trim() || 'Aventurero',
      armorClass: Number(armorClass),
      maxHitPoints: Number(maxHitPoints),
      speedFeet: Number(speedFeet) || 30,
      strength: Number(strength),
      dexterity: Number(dexterity),
      constitution: Number(constitution),
      intelligence: Number(intelligence),
      wisdom: Number(wisdom),
      charisma: Number(charisma),
      level: Number(level),
      archetype,
      expectedDpr: effectiveDpr,
      attackName: attackName.trim() || `${archetype} Baseline`,
      damageFormula: damageFormula.trim() || `${effectiveDpr} DPR`,
      attackModifierAbility,
      ...(sheet ? { characterSheet: sheet } : {}),
    };
  };

  const handleClose = () => {
    resetDefaults();
    onClose();
  };

  const handleToggleFullscreen = () => {
    setIsFullscreen((prev) => {
      const next = !prev;
      if (next) setShowExtendedSheet(true);
      return next;
    });
  };

  const handleClassChange = (nextClassId: string) => {
    setCharacterClass(nextClassId);
    setSubclass('');
    const def = findDnd2024Class(nextClassId);
    if (def) {
      setArchetype(def.defaultDprArchetype);
      setHitDice(`${level}${def.hitDie}`);
      if (savingThrowProficiencies.length === 0) {
        setSavingThrowProficiencies([...def.savingThrows]);
      }
      if (!attackName.trim()) {
        setAttackModifierAbility(def.primaryAbility);
      }
    }
  };

  const handleSpeciesChange = (nextSpeciesId: string) => {
    setSpecies(nextSpeciesId);
    const sp = DND_2024_SPECIES.find((s) => s.id === nextSpeciesId);
    if (sp) {
      setSpeedFeet(sp.baseSpeed);
    }
  };

  const handleLevelChange = (nextLevel: number) => {
    setLevel(nextLevel);
    if (selectedClassDef) {
      setHitDice(`${nextLevel}${selectedClassDef.hitDie}`);
    }
  };

  const handleArchetypeChange = (nextArchetype: string) => {
    setArchetype(nextArchetype);
    if (!attackName.trim()) {
      setAttackModifierAbility(defaultAbilityForArchetype(nextArchetype));
    }
  };

  const toggleChip = (
    list: string[],
    setter: React.Dispatch<React.SetStateAction<string[]>>,
    value: string
  ) => {
    setter(list.includes(value) ? list.filter((item) => item !== value) : [...list, value]);
  };

  const handleExportCurrentJson = () => {
    const payload = buildCurrentHeroPayload();
    downloadHeroJsonFile(`sparnarok-hero-${toSlug(payload.name)}.json`, exportHeroRequestToJson(payload));
  };

  const handleExportCurrentPdf = async () => {
    setIsExportingPdf(true);
    setErrorMessage(null);
    try {
      const payload = buildCurrentHeroPayload();
      await downloadHeroPdfFile(`sparnarok-hero-${toSlug(payload.name)}.pdf`, payload);
    } catch (err: unknown) {
      setErrorMessage(
        err instanceof Error
          ? err.message
          : t('heroImport.exportPdfError', 'No se pudo generar el PDF de la hoja de personaje.')
      );
    } finally {
      setIsExportingPdf(false);
    }
  };

  const handleImportFileChange = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;

    setIsImporting(true);
    setErrorMessage(null);
    setImportNotice(null);

    try {
      const result = await parseCharacterImportFile(file);
      if (result.errorCode || !result.hero) {
        const errorKeyMap: Record<string, { key: string; fallback: string }> = {
          FILE_TOO_LARGE: {
            key: 'heroImport.errors.fileTooLarge',
            fallback: 'El archivo supera el tamaño máximo permitido (5 MB para PDF, 1 MB para JSON).',
          },
          UNSUPPORTED_FORMAT: {
            key: 'heroImport.errors.unsupportedFormat',
            fallback: 'Formato no soportado. Seleccioná un PDF de D&D Beyond o un archivo JSON.',
          },
          INVALID_JSON: {
            key: 'heroImport.errors.invalidJson',
            fallback: 'El archivo JSON no tiene un formato válido.',
          },
          MISSING_CHARACTER_NAME: {
            key: 'heroImport.errors.missingName',
            fallback: 'No se encontró el nombre del personaje en el archivo.',
          },
          PDF_NO_FORM_FIELDS: {
            key: 'heroImport.errors.pdfNoFields',
            fallback:
              'El PDF no contiene campos de formulario legibles (AcroForm). Exportá la hoja directamente desde D&D Beyond o usá la plantilla JSON.',
          },
          PDF_PARSE_ERROR: {
            key: 'heroImport.errors.pdfParseError',
            fallback: 'No se pudo leer el archivo PDF. Verificá que no esté dañado.',
          },
        };
        const mapped = errorKeyMap[result.errorCode ?? 'INVALID_JSON'];
        setErrorMessage(t(mapped.key, mapped.fallback));
        return;
      }

      const h = result.hero;
      setName(h.name);
      setArmorClass(h.armorClass);
      setMaxHitPoints(h.maxHitPoints);
      setSpeedFeet(h.speedFeet ?? 30);
      setStrength(h.strength ?? 10);
      setDexterity(h.dexterity ?? 10);
      setConstitution(h.constitution ?? 10);
      setIntelligence(h.intelligence ?? 10);
      setWisdom(h.wisdom ?? 10);
      setCharisma(h.charisma ?? 10);
      setArchetype(h.archetype || 'Fighter 2H');
      setLevel(h.level ?? 1);
      setCustomDprInput(typeof h.expectedDpr === 'number' ? String(h.expectedDpr) : '');
      setAttackName(h.attackName || '');
      setDamageFormula(h.damageFormula || '');
      setAttackModifierAbility(
        h.attackModifierAbility || defaultAbilityForArchetype(h.archetype || 'Fighter 2H')
      );
      applyCharacterSheet(h.characterSheet);
      setImportNotice({
        source: result.source ?? 'sparnarok-json',
        warnings: result.warnings,
      });
    } catch (err: unknown) {
      setErrorMessage(
        err instanceof Error
          ? err.message
          : t('heroImport.errors.generic', 'No se pudo importar el archivo del personaje.')
      );
    } finally {
      setIsImporting(false);
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!name.trim()) return;

    setIsSubmitting(true);
    setErrorMessage(null);

    try {
      const payload = buildCurrentHeroPayload();

      let savedHero: CreatureResponseDto;
      if (onUpsertHero) {
        const res = await onUpsertHero(payload);
        savedHero = res.creature;
      } else {
        savedHero = await onSaveHero(payload);
      }

      onHeroSaved(savedHero);

      if (selectedLinkPartyId && onLinkHeroToParty) {
        try {
          await onLinkHeroToParty(selectedLinkPartyId, savedHero);
        } catch (linkErr: unknown) {
          console.warn('[CustomHeroModal] Failed to auto-link hero to party:', linkErr);
          setErrorMessage(
            linkErr instanceof Error
              ? linkErr.message
              : t(
                  'heroImport.linkPartyFailed',
                  'El personaje se guardó, pero no se pudo vincular automáticamente a la Party.'
                )
          );
          return;
        }
      }

      handleClose();
    } catch (err: unknown) {
      setErrorMessage(
        err instanceof Error
          ? err.message
          : t('simulation.customHeroModal.saveFailed', 'Error al guardar el héroe custom.')
      );
    } finally {
      setIsSubmitting(false);
    }
  };

  const sourceLabelMap: Record<CharacterImportSource, string> = {
    'sparnarok-json': t('heroImport.sourceSparnarokJson', 'JSON Genérico Sparnarok'),
    'dndbeyond-json': t('heroImport.sourceDndBeyondJson', 'D&D Beyond (JSON)'),
    'dndbeyond-pdf': t('heroImport.sourceDndBeyondPdf', 'D&D Beyond (PDF)'),
  };

  const isUpdatingExisting = Boolean(matchedExistingHero && (onUpsertHero || initialHero));

  return (
    <div className="modal-backdrop" onClick={handleClose} role="dialog" aria-modal="true">
      <div
        className={`modal-content custom-hero-modal fade-in ${isFullscreen ? 'is-fullscreen' : ''}`}
        id="custom-hero-modal"
        data-fullscreen={isFullscreen ? 'true' : 'false'}
        onClick={(e) => e.stopPropagation()}
      >
        <header className="modal-header">
          <div>
            <h3 className="modal-title">
              {initialHero
                ? t('heroImport.editTitle', 'Editar Personaje')
                : t('simulation.customHeroModal.title')}
            </h3>
            <p className="modal-subtitle">{t('simulation.customHeroModal.subtitle')}</p>
          </div>
          <div className="custom-hero-header-actions">
            <button
              type="button"
              id="toggle-custom-hero-fullscreen-btn"
              className="btn btn-outline btn-xs"
              onClick={handleToggleFullscreen}
              aria-label={
                isFullscreen
                  ? t('heroImport.fullscreenExit', 'Salir de pantalla completa')
                  : t('heroImport.fullscreenEnter', 'Pantalla completa')
              }
              title={
                isFullscreen
                  ? t('heroImport.fullscreenExit', 'Salir de pantalla completa')
                  : t('heroImport.fullscreenEnter', 'Pantalla completa')
              }
            >
              {isFullscreen ? '⤢' : '⛶'}{' '}
              {isFullscreen
                ? t('heroImport.fullscreenExit', 'Salir de pantalla completa')
                : t('heroImport.fullscreenEnter', 'Pantalla completa')}
            </button>
            <button
              type="button"
              id="close-custom-hero-modal-btn"
              className="modal-close-btn"
              onClick={handleClose}
              aria-label={t('common.close', 'Cerrar')}
            >
              ✕
            </button>
          </div>
        </header>

        {/* Barra de importación, plantilla de muestra y exportación (JSON / PDF) */}
        <div className="hero-import-toolbar">
          <input
            ref={fileInputRef}
            id="import-hero-file-input"
            type="file"
            accept=".pdf,.json,application/pdf,application/json"
            style={{ display: 'none' }}
            onChange={(e) => void handleImportFileChange(e)}
          />
          <button
            type="button"
            id="import-hero-file-btn"
            className="btn btn-outline btn-xs"
            disabled={isImporting || isSubmitting}
            onClick={() => fileInputRef.current?.click()}
          >
            📥{' '}
            {isImporting
              ? t('heroImport.importing', 'Leyendo archivo...')
              : t('heroImport.importBtn', 'Importar (.pdf / .json)')}
          </button>
          <button
            type="button"
            id="download-hero-template-btn"
            className="btn btn-outline btn-xs"
            disabled={isSubmitting}
            onClick={() => downloadHeroJsonFile('sparnarok-hero-template.json', buildHeroTemplateJson())}
          >
            📄 {t('heroImport.templateBtn', 'Plantilla .json')}
          </button>
          <button
            type="button"
            id="export-hero-json-btn"
            className="btn btn-outline btn-xs"
            disabled={isSubmitting}
            onClick={handleExportCurrentJson}
          >
            ⬇️ {t('heroImport.exportJsonBtn', 'Exportar .json')}
          </button>
          <button
            type="button"
            id="export-hero-pdf-btn"
            className="btn btn-outline btn-xs"
            disabled={isSubmitting || isExportingPdf}
            onClick={() => void handleExportCurrentPdf()}
          >
            📕{' '}
            {isExportingPdf
              ? t('heroImport.exportingPdf', 'Generando PDF...')
              : t('heroImport.exportPdfBtn', 'Exportar .pdf')}
          </button>
          <span className="hero-import-hint">
            {t('heroImport.supportedHint', 'Soporta PDF/JSON de D&D Beyond o JSON genérico')}
          </span>
        </div>

        {importNotice && (
          <div className="hero-import-banner" data-testid="hero-import-status" role="status">
            ✓{' '}
            {t('heroImport.loadedPreview', {
              source: sourceLabelMap[importNotice.source],
              defaultValue: `Datos cargados desde ${sourceLabelMap[importNotice.source]}. Revisá los valores antes de guardar.`,
            })}
            {importNotice.warnings.includes('dndbeyond_verify_bonuses') && (
              <div className="hero-import-warning">
                ⚠️{' '}
                {t(
                  'heroImport.verifyBonusesWarning',
                  'Verificá tu CA y HP finales si usás ítems mágicos o bonos homebrew en D&D Beyond.'
                )}
              </div>
            )}
          </div>
        )}

        {isUpdatingExisting && matchedExistingHero && (
          <div className="hero-upsert-banner" data-testid="hero-upsert-notice" role="status">
            🔄{' '}
            {t('heroImport.willUpdateExisting', {
              name: matchedExistingHero.name,
              oldLevel: matchedExistingHero.level ?? 1,
              newLevel: level,
              defaultValue: `Se actualizará tu personaje existente "${matchedExistingHero.name}" (Nv. ${matchedExistingHero.level ?? 1} → ${level}).`,
            })}
          </div>
        )}

        {errorMessage && (
          <div className="alert alert-danger" role="alert">
            {errorMessage}
          </div>
        )}

        <form onSubmit={handleSubmit} className="hero-form">
          <div className="form-row-2">
            <div className="form-group">
              <label htmlFor="hero-name-input" className="form-label">
                {t('simulation.customHeroModal.name')}
              </label>
              <input
                id="hero-name-input"
                className="form-input"
                type="text"
                required
                placeholder={t('simulation.customHeroModal.namePlaceholder')}
                value={name}
                onChange={(e) => setName(e.target.value)}
                disabled={isSubmitting}
              />
            </div>

            <div className="form-group">
              <label htmlFor="hero-level-select" className="form-label">
                {t('simulation.customHeroModal.level')} ({t('heroImport.proficiencyBadge', 'Bono Competencia')}: +{proficiencyBonus})
              </label>
              <select
                id="hero-level-select"
                className="form-select"
                value={level}
                onChange={(e) => handleLevelChange(Number(e.target.value))}
                disabled={isSubmitting}
              >
                {Array.from({ length: 20 }, (_, i) => i + 1).map((lvl) => (
                  <option key={lvl} value={lvl}>
                    {lvl}
                  </option>
                ))}
              </select>
            </div>
          </div>

          {!initialHero && partyLinkOptions.length > 0 && onLinkHeroToParty && (
            <div className="form-group">
              <label htmlFor="hero-link-party-select" className="form-label">
                {t('heroImport.linkPartyLabel', 'Vincular a Party / Personaje en Party (opcional)')}
              </label>
              <select
                id="hero-link-party-select"
                className="form-select"
                value={selectedLinkPartyId}
                onChange={(e) => {
                  const nextPartyId = e.target.value;
                  setSelectedLinkPartyId(nextPartyId);
                  const opt = partyLinkOptions.find((o) => o.partyId === nextPartyId);
                  if (opt?.isNameOnlySlot && opt.inGameName && !name.trim()) {
                    setName(opt.inGameName);
                  }
                }}
                disabled={isSubmitting}
              >
                <option value="">
                  {t('heroImport.linkPartyNone', '— Sin vincular (guardar libre en Mis Personajes) —')}
                </option>
                {partyLinkOptions.map((opt) => (
                  <option key={opt.partyId} value={opt.partyId}>
                    {opt.isNameOnlySlot
                      ? t('heroImport.linkPartyNameOnlySlot', {
                          party: opt.partyName,
                          name: opt.inGameName,
                          defaultValue: `🔗 ${opt.partyName} — Vincular a "${opt.inGameName}" (solo nombre)`,
                        })
                      : t('heroImport.linkPartyExtraHero', {
                          party: opt.partyName,
                          defaultValue: `🛡️ ${opt.partyName} — Agregar como personaje extra`,
                        })}
                  </option>
                ))}
              </select>
              <span className="hero-import-hint" style={{ marginLeft: 0 }}>
                {t(
                  'heroImport.linkPartyHint',
                  'Si te uniste a una Party solo con un nombre, podés vincularle esta ficha ahora o sumar personajes extra cuando quieras.'
                )}
              </span>
            </div>
          )}

          {/* Identidad oficial D&D 5e (2024): 12 Clases Base + 48 Subclases + Especie + Trasfondo + Alineamiento */}
          <div className="form-row-2">
            <div className="form-group">
              <label htmlFor="hero-class-select" className="form-label">
                {t('heroImport.classLabel', 'Clase (D&D 5e 2024)')}
              </label>
              <select
                id="hero-class-select"
                className="form-select"
                value={characterClass}
                onChange={(e) => handleClassChange(e.target.value)}
                disabled={isSubmitting}
              >
                <option value="">{t('heroImport.optionalNone', '— Opcional —')}</option>
                {DND_2024_CLASSES.map((cls) => (
                  <option key={cls.id} value={cls.id}>
                    {isEs ? `${cls.labelEs} (${cls.labelEn})` : cls.labelEn} · {cls.hitDie}
                  </option>
                ))}
              </select>
            </div>

            <div className="form-group">
              <label htmlFor="hero-subclass-select" className="form-label">
                {t('heroImport.subclassLabel', 'Subclase / Arquetipo 2024')}
              </label>
              <select
                id="hero-subclass-select"
                className="form-select"
                value={subclass}
                onChange={(e) => setSubclass(e.target.value)}
                disabled={isSubmitting || !selectedClassDef}
              >
                <option value="">
                  {selectedClassDef
                    ? t('heroImport.optionalNone', '— Opcional —')
                    : t('heroImport.selectClassFirst', '— Elegí una clase primero —')}
                </option>
                {selectedClassDef?.subclasses.map((sub) => (
                  <option key={sub.id} value={sub.id}>
                    {isEs ? `${sub.labelEs} (${sub.labelEn})` : sub.labelEn}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="form-row-3">
            <div className="form-group">
              <label htmlFor="hero-species-select" className="form-label">
                {t('heroImport.speciesLabel', 'Especie (2024)')}
              </label>
              <select
                id="hero-species-select"
                className="form-select"
                value={species}
                onChange={(e) => handleSpeciesChange(e.target.value)}
                disabled={isSubmitting}
              >
                <option value="">{t('heroImport.optionalNone', '— Opcional —')}</option>
                {DND_2024_SPECIES.map((sp) => (
                  <option key={sp.id} value={sp.id}>
                    {isEs ? `${sp.labelEs} (${sp.labelEn})` : sp.labelEn}
                  </option>
                ))}
              </select>
            </div>

            <div className="form-group">
              <label htmlFor="hero-background-select" className="form-label">
                {t('heroImport.backgroundLabel', 'Trasfondo (2024)')}
              </label>
              <select
                id="hero-background-select"
                className="form-select"
                value={background}
                onChange={(e) => setBackground(e.target.value)}
                disabled={isSubmitting}
              >
                <option value="">{t('heroImport.optionalNone', '— Opcional —')}</option>
                {DND_2024_BACKGROUNDS.map((bg) => (
                  <option key={bg.id} value={bg.id}>
                    {isEs ? `${bg.labelEs} (${bg.labelEn})` : bg.labelEn}
                  </option>
                ))}
              </select>
            </div>

            <div className="form-group">
              <label htmlFor="hero-alignment-select" className="form-label">
                {t('heroImport.alignmentLabel', 'Alineamiento')}
              </label>
              <select
                id="hero-alignment-select"
                className="form-select"
                value={alignment}
                onChange={(e) => setAlignment(e.target.value)}
                disabled={isSubmitting}
              >
                <option value="">{t('heroImport.optionalNone', '— Opcional —')}</option>
                {DND_2024_ALIGNMENTS.map((al) => (
                  <option key={al.id} value={al.id}>
                    {isEs ? al.labelEs : al.labelEn}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="form-row-3">
            <div className="form-group">
              <label htmlFor="hero-ac-input" className="form-label">
                {t('simulation.customHeroModal.ac')}
              </label>
              <input
                id="hero-ac-input"
                className="form-input"
                type="number"
                min="1"
                max="40"
                required
                value={armorClass}
                onChange={(e) => setArmorClass(Number(e.target.value))}
                disabled={isSubmitting}
              />
            </div>

            <div className="form-group">
              <label htmlFor="hero-hp-input" className="form-label">
                {t('simulation.customHeroModal.hp')}
              </label>
              <input
                id="hero-hp-input"
                className="form-input"
                type="number"
                min="1"
                max="1000"
                required
                value={maxHitPoints}
                onChange={(e) => setMaxHitPoints(Number(e.target.value))}
                disabled={isSubmitting}
              />
            </div>

            <div className="form-group">
              <label htmlFor="hero-speed-input" className="form-label">
                {t('heroImport.speedFeet', 'Velocidad (ft)')}
              </label>
              <input
                id="hero-speed-input"
                className="form-input"
                type="number"
                min="0"
                max="120"
                value={speedFeet}
                onChange={(e) => setSpeedFeet(Number(e.target.value))}
                disabled={isSubmitting}
              />
            </div>
          </div>

          {/* 6 Atributos completos con modificador en vivo */}
          <div className="form-row-3">
            <div className="form-group">
              <label htmlFor="hero-str-input" className="form-label">
                {t('simulation.customHeroModal.str')} ({formatMod(strength)})
              </label>
              <input
                id="hero-str-input"
                className="form-input"
                type="number"
                min="1"
                max="30"
                value={strength}
                onChange={(e) => setStrength(Number(e.target.value))}
                disabled={isSubmitting}
              />
            </div>

            <div className="form-group">
              <label htmlFor="hero-dex-input" className="form-label">
                {t('simulation.customHeroModal.dex')} ({formatMod(dexterity)})
              </label>
              <input
                id="hero-dex-input"
                className="form-input"
                type="number"
                min="1"
                max="30"
                value={dexterity}
                onChange={(e) => setDexterity(Number(e.target.value))}
                disabled={isSubmitting}
              />
            </div>

            <div className="form-group">
              <label htmlFor="hero-con-input" className="form-label">
                {t('simulation.customHeroModal.con')} ({formatMod(constitution)})
              </label>
              <input
                id="hero-con-input"
                className="form-input"
                type="number"
                min="1"
                max="30"
                value={constitution}
                onChange={(e) => setConstitution(Number(e.target.value))}
                disabled={isSubmitting}
              />
            </div>
          </div>

          <div className="form-row-3">
            <div className="form-group">
              <label htmlFor="hero-int-input" className="form-label">
                {t('heroImport.int', 'INT')} ({formatMod(intelligence)})
              </label>
              <input
                id="hero-int-input"
                className="form-input"
                type="number"
                min="1"
                max="30"
                value={intelligence}
                onChange={(e) => setIntelligence(Number(e.target.value))}
                disabled={isSubmitting}
              />
            </div>

            <div className="form-group">
              <label htmlFor="hero-wis-input" className="form-label">
                {t('heroImport.wis', 'SAB / WIS')} ({formatMod(wisdom)})
              </label>
              <input
                id="hero-wis-input"
                className="form-input"
                type="number"
                min="1"
                max="30"
                value={wisdom}
                onChange={(e) => setWisdom(Number(e.target.value))}
                disabled={isSubmitting}
              />
            </div>

            <div className="form-group">
              <label htmlFor="hero-cha-input" className="form-label">
                {t('heroImport.cha', 'CAR / CHA')} ({formatMod(charisma)})
              </label>
              <input
                id="hero-cha-input"
                className="form-input"
                type="number"
                min="1"
                max="30"
                value={charisma}
                onChange={(e) => setCharisma(Number(e.target.value))}
                disabled={isSubmitting}
              />
            </div>
          </div>

          {/* Abstracción de DPR por Arquetipo + Ataque Principal */}
          <div className="form-row-2">
            <div className="form-group">
              <label htmlFor="hero-archetype-select" className="form-label">
                {t('simulation.customHeroModal.archetype')}
              </label>
              <select
                id="hero-archetype-select"
                className="form-select"
                value={archetype}
                onChange={(e) => handleArchetypeChange(e.target.value)}
                disabled={isSubmitting}
              >
                {ARCHETYPES.map((arch) => (
                  <option key={arch} value={arch}>
                    {arch}
                  </option>
                ))}
              </select>
            </div>

            <div className="form-group">
              <label htmlFor="hero-hit-dice-input" className="form-label">
                {t('heroImport.hitDiceLabel', 'Dados de Golpe')}
              </label>
              <input
                id="hero-hit-dice-input"
                className="form-input"
                type="text"
                placeholder={`${level}${selectedClassDef?.hitDie ?? 'd10'}`}
                value={hitDice}
                onChange={(e) => setHitDice(e.target.value)}
                disabled={isSubmitting}
              />
            </div>
          </div>

          <div className="form-row-3">
            <div className="form-group">
              <label htmlFor="hero-attack-name-input" className="form-label">
                {t('heroImport.attackName', 'Ataque Principal')}
              </label>
              <input
                id="hero-attack-name-input"
                className="form-input"
                type="text"
                placeholder={t('heroImport.attackNamePlaceholder', 'ej. Espada Larga')}
                value={attackName}
                onChange={(e) => setAttackName(e.target.value)}
                disabled={isSubmitting}
              />
            </div>

            <div className="form-group">
              <label htmlFor="hero-damage-formula-input" className="form-label">
                {t('heroImport.damageFormula', 'Daño (ej. 1d8+4)')}
              </label>
              <input
                id="hero-damage-formula-input"
                className="form-input"
                type="text"
                placeholder="1d8+3"
                value={damageFormula}
                onChange={(e) => setDamageFormula(e.target.value)}
                disabled={isSubmitting}
              />
            </div>

            <div className="form-group">
              <label htmlFor="hero-attack-ability-select" className="form-label">
                {t('heroImport.attackAbility', 'Atributo Ataque')}
              </label>
              <select
                id="hero-attack-ability-select"
                className="form-select"
                value={attackModifierAbility}
                onChange={(e) => setAttackModifierAbility(e.target.value as AbilityScoreType)}
                disabled={isSubmitting}
              >
                {ABILITY_OPTIONS.map((ab) => (
                  <option key={ab} value={ab}>
                    {ab}
                  </option>
                ))}
              </select>
            </div>
          </div>

          {/* Toggle de Detalles Opcionales de Ficha 2024 */}
          <div className="hero-sheet-expand-row">
            <button
              type="button"
              id="toggle-extended-sheet-btn"
              className="btn btn-outline btn-sm"
              onClick={() => setShowExtendedSheet((prev) => !prev)}
            >
              {showExtendedSheet
                ? `▲ ${t('heroImport.extendedSheetToggleHide', 'Ocultar detalles opcionales de Ficha 2024')}`
                : `▼ ${t('heroImport.extendedSheetToggleShow', 'Mostrar detalles opcionales de Ficha 2024 (Competencias, Equipo, Conjuros, Historia)')}`}
            </button>
          </div>

          {showExtendedSheet && (
            <div className="hero-sheet-extended-panel fade-in" data-testid="hero-extended-sheet-panel">
              <div className="form-row-2">
                <div className="form-group">
                  <label htmlFor="hero-init-bonus-input" className="form-label">
                    {t('heroImport.initiativeLabel', 'Bono Iniciativa (opc.)')}
                  </label>
                  <input
                    id="hero-init-bonus-input"
                    className="form-input"
                    type="number"
                    min="-10"
                    max="30"
                    placeholder={formatMod(dexterity)}
                    value={initiativeBonusInput}
                    onChange={(e) => setInitiativeBonusInput(e.target.value)}
                    disabled={isSubmitting}
                  />
                </div>

                <div className="form-group">
                  <label htmlFor="hero-passive-perc-input" className="form-label">
                    {t('heroImport.passivePerceptionLabel', 'Percepción Pasiva (opc.)')}
                  </label>
                  <input
                    id="hero-passive-perc-input"
                    className="form-input"
                    type="number"
                    min="1"
                    max="40"
                    placeholder={String(10 + Math.floor((wisdom - 10) / 2))}
                    value={passivePerceptionInput}
                    onChange={(e) => setPassivePerceptionInput(e.target.value)}
                    disabled={isSubmitting}
                  />
                </div>
              </div>

              <div className="form-group">
                <span className="form-label">
                  {t('heroImport.savingThrowsLabel', 'Competencias en Salvaciones (opcional)')}
                </span>
                <div className="hero-sheet-chips-grid">
                  {ABILITY_OPTIONS.map((ab) => {
                    const active = savingThrowProficiencies.includes(ab);
                    return (
                      <button
                        key={ab}
                        type="button"
                        className={`btn btn-xs ${active ? 'btn-primary' : 'btn-outline'}`}
                        onClick={() => toggleChip(savingThrowProficiencies, setSavingThrowProficiencies, ab)}
                      >
                        {active ? '✓ ' : ''}
                        {ab}
                      </button>
                    );
                  })}
                </div>
              </div>

              <div className="form-group">
                <span className="form-label">
                  {t('heroImport.skillsLabel', 'Competencias en Habilidades (opcional)')}
                </span>
                <div className="hero-sheet-chips-grid">
                  {DND_2024_SKILLS.map((skill) => {
                    const active = skillProficiencies.includes(skill.id);
                    return (
                      <button
                        key={skill.id}
                        type="button"
                        className={`btn btn-xs ${active ? 'btn-primary' : 'btn-outline'}`}
                        onClick={() => toggleChip(skillProficiencies, setSkillProficiencies, skill.id)}
                      >
                        {active ? '✓ ' : ''}
                        {isEs ? skill.labelEs : skill.labelEn}
                      </button>
                    );
                  })}
                </div>
              </div>

              <div className="form-group">
                <span className="form-label">
                  {t('heroImport.weaponMasteriesLabel', 'Maestrías de Armas 2024 (opcional)')}
                </span>
                <div className="hero-sheet-chips-grid">
                  {DND_2024_WEAPON_MASTERIES.map((mastery) => {
                    const active = weaponMasteries.includes(mastery);
                    return (
                      <button
                        key={mastery}
                        type="button"
                        className={`btn btn-xs ${active ? 'btn-gold' : 'btn-outline'}`}
                        onClick={() => toggleChip(weaponMasteries, setWeaponMasteries, mastery)}
                      >
                        {active ? '✦ ' : ''}
                        {mastery}
                      </button>
                    );
                  })}
                </div>
              </div>

              <div className="form-row-2">
                <div className="form-group">
                  <label htmlFor="hero-languages-input" className="form-label">
                    {t('heroImport.languagesLabel', 'Idiomas (opcional)')}
                  </label>
                  <input
                    id="hero-languages-input"
                    className="form-input"
                    type="text"
                    placeholder={t('heroImport.languagesPlaceholder', 'ej. Común, Élfico, Enano')}
                    value={languages}
                    onChange={(e) => setLanguages(e.target.value)}
                    disabled={isSubmitting}
                  />
                </div>

                <div className="form-group">
                  <label htmlFor="hero-senses-input" className="form-label">
                    {t('heroImport.sensesLabel', 'Sentidos (opcional)')}
                  </label>
                  <input
                    id="hero-senses-input"
                    className="form-input"
                    type="text"
                    placeholder={t('heroImport.sensesPlaceholder', 'ej. Visión en la Oscuridad 60 ft')}
                    value={senses}
                    onChange={(e) => setSenses(e.target.value)}
                    disabled={isSubmitting}
                  />
                </div>
              </div>

              <div className="form-row-2">
                <div className="form-group">
                  <label htmlFor="hero-equipment-textarea" className="form-label">
                    {t('heroImport.equipmentLabel', 'Equipo e Inventario (opcional)')}
                  </label>
                  <textarea
                    id="hero-equipment-textarea"
                    className="form-input hero-sheet-textarea"
                    rows={3}
                    placeholder={t('heroImport.equipmentPlaceholder', 'Armadura, armas, pociones, objetos mágicos...')}
                    value={equipmentNotes}
                    onChange={(e) => setEquipmentNotes(e.target.value)}
                    disabled={isSubmitting}
                  />
                </div>

                <div className="form-group">
                  <label htmlFor="hero-features-textarea" className="form-label">
                    {t('heroImport.featuresLabel', 'Rasgos, Dotes y Habilidades de Clase (opcional)')}
                  </label>
                  <textarea
                    id="hero-features-textarea"
                    className="form-input hero-sheet-textarea"
                    rows={3}
                    placeholder={t('heroImport.featuresPlaceholder', 'Ataque Extra, Segunda Aliento, Canalizar Divinidad...')}
                    value={featuresAndTraits}
                    onChange={(e) => setFeaturesAndTraits(e.target.value)}
                    disabled={isSubmitting}
                  />
                </div>
              </div>

              <div className="form-row-2">
                <div className="form-group">
                  <label htmlFor="hero-spells-textarea" className="form-label">
                    {t('heroImport.spellsLabel', 'Conjuros y Espacios de Conjuro (opcional)')}
                  </label>
                  <textarea
                    id="hero-spells-textarea"
                    className="form-input hero-sheet-textarea"
                    rows={3}
                    placeholder={t('heroImport.spellsPlaceholder', 'Trucos y conjuros preparados...')}
                    value={spellsNotes}
                    onChange={(e) => setSpellsNotes(e.target.value)}
                    disabled={isSubmitting}
                  />
                </div>

                <div className="form-group">
                  <label htmlFor="hero-backstory-textarea" className="form-label">
                    {t('heroImport.backstoryLabel', 'Historia, Personalidad y Notas (opcional)')}
                  </label>
                  <textarea
                    id="hero-backstory-textarea"
                    className="form-input hero-sheet-textarea"
                    rows={3}
                    placeholder={t('heroImport.backstoryPlaceholder', 'Trasfondo, vínculos, objetivos del personaje...')}
                    value={backstoryNotes}
                    onChange={(e) => setBackstoryNotes(e.target.value)}
                    disabled={isSubmitting}
                  />
                </div>
              </div>
            </div>
          )}

          {/* Panel con DPR Estimado + Override opcional */}
          <div className="dpr-indicator-panel" id="hero-expected-dpr-display">
            <div className="dpr-indicator-header">
              <span className="dpr-indicator-title">
                {t('simulation.customHeroModal.expectedDpr')}:
              </span>
              <span className="dpr-indicator-value">{effectiveDpr.toFixed(1)} DPR</span>
            </div>
            <div className="hero-dpr-override-row">
              <label htmlFor="hero-custom-dpr-input" className="form-label">
                {t('heroImport.customDprOverride', 'DPR manual (opcional)')}
              </label>
              <input
                id="hero-custom-dpr-input"
                className="form-input"
                type="number"
                min="0"
                max="500"
                step="0.5"
                placeholder={baselineDpr.toFixed(1)}
                value={customDprInput}
                onChange={(e) => setCustomDprInput(e.target.value)}
                disabled={isSubmitting}
              />
            </div>
            <p className="dpr-indicator-note">
              {t('simulation.customHeroModal.expectedDprNote')}
            </p>
          </div>

          <div className="modal-actions">
            <button
              type="button"
              id="cancel-custom-hero-btn"
              className="btn btn-secondary"
              onClick={handleClose}
              disabled={isSubmitting}
            >
              {t('simulation.customHeroModal.cancel')}
            </button>
            <button
              type="submit"
              id="save-custom-hero-btn"
              className="btn btn-primary"
              disabled={isSubmitting || !name.trim()}
            >
              {isSubmitting
                ? t('simulation.customHeroModal.saving')
                : isUpdatingExisting
                ? t('heroImport.updateSubmit', 'Actualizar Personaje')
                : t('simulation.customHeroModal.submit')}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};
