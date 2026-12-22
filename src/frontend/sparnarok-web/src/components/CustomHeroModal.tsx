import React, { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type {
  AbilityScoreType,
  CreateCustomHeroRequestDto,
  CreatureResponseDto,
  UpsertCustomHeroResponseDto,
} from '../types/dnd';
import { calculateExpectedDpr } from '../services/apiClient';
import {
  buildHeroTemplateJson,
  downloadHeroJsonFile,
  parseCharacterImportFile,
  type CharacterImportSource,
} from '../utils/characterImport';

export interface CustomHeroModalProps {
  isOpen: boolean;
  onClose: () => void;
  onSaveHero: (request: CreateCustomHeroRequestDto) => Promise<CreatureResponseDto>;
  onHeroSaved: (hero: CreatureResponseDto) => void;
  existingHeroes?: CreatureResponseDto[];
  initialHero?: CreatureResponseDto | null;
  onUpsertHero?: (request: CreateCustomHeroRequestDto) => Promise<UpsertCustomHeroResponseDto>;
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

/**
 * Modal interactivo para crear, editar manualmente en detalle o importar (.pdf D&D Beyond / .json)
 * perfiles de personajes (Héroes / PCs) con estadísticas completas y soporte upsert.
 */
export const CustomHeroModal: React.FC<CustomHeroModalProps> = ({
  isOpen,
  onClose,
  onSaveHero,
  onHeroSaved,
  existingHeroes = [],
  initialHero = null,
  onUpsertHero,
}) => {
  const { t } = useTranslation();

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

  const [isSubmitting, setIsSubmitting] = useState(false);
  const [isImporting, setIsImporting] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [importNotice, setImportNotice] = useState<{
    source: CharacterImportSource;
    warnings: string[];
  } | null>(null);

  const fileInputRef = useRef<HTMLInputElement | null>(null);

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
      setErrorMessage(null);
      setImportNotice(null);
    } else {
      resetDefaults();
    }
  }, [isOpen, initialHero]);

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

  const handleClose = () => {
    resetDefaults();
    onClose();
  };

  const handleArchetypeChange = (nextArchetype: string) => {
    setArchetype(nextArchetype);
    if (!attackName.trim()) {
      setAttackModifierAbility(defaultAbilityForArchetype(nextArchetype));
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
      const payload: CreateCustomHeroRequestDto = {
        name: name.trim(),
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
      };

      let savedHero: CreatureResponseDto;
      if (onUpsertHero) {
        const res = await onUpsertHero(payload);
        savedHero = res.creature;
      } else {
        savedHero = await onSaveHero(payload);
      }

      onHeroSaved(savedHero);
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
        className="modal-content custom-hero-modal fade-in"
        id="custom-hero-modal"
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
          <button
            type="button"
            id="close-custom-hero-modal-btn"
            className="modal-close-btn"
            onClick={handleClose}
            aria-label={t('simulation.customHeroModal.cancel')}
          >
            ✕
          </button>
        </header>

        {/* Barra de importación opcional (D&D Beyond PDF/JSON o JSON genérico Sparnarok) */}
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

          {/* Abstracción de DPR por Arquetipo y Nivel */}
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
              <label htmlFor="hero-level-select" className="form-label">
                {t('simulation.customHeroModal.level')}
              </label>
              <select
                id="hero-level-select"
                className="form-select"
                value={level}
                onChange={(e) => setLevel(Number(e.target.value))}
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

          {/* Ataque Principal manual */}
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
