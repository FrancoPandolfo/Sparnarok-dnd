import React, { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useToast } from '../context/ToastContext';
import { downloadHeroJsonFile, exportHeroToJson } from '../utils/characterImport';
import { ApiHttpError } from '../services/apiClient';
import type {
  ActionResponseDto,
  ArmorDto,
  CreatureResponseDto,
  EquipItemsRequestDto,
  WeaponMasteryResponseDto,
} from '../types/dnd';

export interface CreatureDetailModalProps {
  creature: CreatureResponseDto | null;
  allMasteries: WeaponMasteryResponseDto[];
  armors?: ArmorDto[];
  onClose: () => void;
  onOpenAddAction: (creature: CreatureResponseDto) => void;
  onLearnMastery: (creatureId: string, masteryId: string) => void;
  onEquipCreature?: (creatureId: string, request: EquipItemsRequestDto) => Promise<void>;
  onDuplicateCreature?: (creature: CreatureResponseDto) => Promise<void>;
}

const formatModifier = (mod: number): string => (mod >= 0 ? `+${mod}` : `${mod}`);

/**
 * Modal detallado que renderiza el Bloque de Estadísticas canónico de D&D 5e (2024).
 */
export const CreatureDetailModal: React.FC<CreatureDetailModalProps> = ({
  creature,
  allMasteries,
  armors = [],
  onClose,
  onOpenAddAction,
  onLearnMastery,
  onEquipCreature,
  onDuplicateCreature,
}) => {
  const { t } = useTranslation();
  const { showToast } = useToast();
  const [isEquipping, setIsEquipping] = useState(false);
  const [isDuplicating, setIsDuplicating] = useState(false);
  const [equipError, setEquipError] = useState<string | null>(null);

  const groupedActions = useMemo(() => {
    const actions = creature?.actions ?? [];
    const referenceBlocks: ActionResponseDto[] = [];
    const specialTraits: ActionResponseDto[] = [];
    const standardActions: ActionResponseDto[] = [];
    const bonusActions: ActionResponseDto[] = [];
    const reactions: ActionResponseDto[] = [];
    const legendaryActions: ActionResponseDto[] = [];
    const lairActions: ActionResponseDto[] = [];

    for (const action of actions) {
      if (action.type === 'Special') {
        if (/^reference\b/i.test(action.name.trim())) {
          referenceBlocks.push(action);
        } else {
          specialTraits.push(action);
        }
      } else if (action.type === 'BonusAction') {
        bonusActions.push(action);
      } else if (action.type === 'Reaction') {
        reactions.push(action);
      } else if (action.type === 'LegendaryAction') {
        legendaryActions.push(action);
      } else if (action.type === 'LairAction') {
        lairActions.push(action);
      } else {
        standardActions.push(action);
      }
    }

    return {
      specialTraits,
      standardActions,
      bonusActions,
      reactions,
      legendaryActions,
      lairActions,
      referenceBlocks,
    };
  }, [creature?.actions]);

  if (!creature) return null;

  const renderActionCard = (action: ActionResponseDto, icon: string) => {
    const hasFormula =
      Boolean(action.damageFormula) && action.damageFormula.trim() !== '' && action.damageFormula.trim() !== '0';
    const showMetaRow = action.isAttack || hasFormula || action.reachOrRangeFeet > 0;

    return (
      <div key={action.id} className="action-item">
        <div className="action-heading">
          <span className="action-name">
            {icon} {action.name}
          </span>
          <span className="action-type-pill">{action.type}</span>
          {action.associatedMastery && (
            <span className="action-mastery-pill">✦ {action.associatedMastery.name}</span>
          )}
        </div>
        {showMetaRow && (
          <p className="action-meta">
            {action.isAttack && action.attackBonus !== null && (
              <span className="action-metric">
                {t('bestiary.details.toHit', {
                  bonus: action.attackBonus,
                  defaultValue: `+${action.attackBonus} para impactar`,
                })}
              </span>
            )}
            {action.reachOrRangeFeet > 0 && (
              <span className="action-metric">
                {action.isAttack && action.attackBonus !== null ? ' • ' : ''}
                {t('bestiary.details.reachLabel', 'Alcance')} {action.reachOrRangeFeet}&apos;
              </span>
            )}
            {hasFormula && (
              <span className="action-metric">
                {(action.isAttack && action.attackBonus !== null) || action.reachOrRangeFeet > 0 ? ' • ' : '🎲 '}
                {action.damageFormula} {action.damageType || ''}
              </span>
            )}
          </p>
        )}
        {action.description && <p className="action-desc">{action.description}</p>}
      </div>
    );
  };

  const bodyArmors = armors.filter((a) => a.category !== 'Shield');
  const shields = armors.filter((a) => a.category === 'Shield');

  const handleEquipChange = async (request: EquipItemsRequestDto) => {
    if (!onEquipCreature) return;
    setIsEquipping(true);
    setEquipError(null);
    try {
      await onEquipCreature(creature.id, request);
    } catch (err: any) {
      setEquipError(err?.message || t('bestiary.details.equipError', 'No se pudo actualizar el equipamiento.'));
    } finally {
      setIsEquipping(false);
    }
  };

  const unlearnedMasteries = allMasteries.filter(
    (m) => !creature.knownMasteries.some((km) => km.id === m.id)
  );

  return (
    <div className="modal-backdrop" onClick={onClose} role="dialog" aria-modal="true">
      <div className="modal-content stat-block-modal fade-in" onClick={(e) => e.stopPropagation()}>
        {/* Encabezado del bloque de estadísticas */}
        <header className="stat-block-header">
          <div>
            <h2 className="stat-creature-name">{creature.name}</h2>
            <p className="stat-creature-meta">
              {creature.size} {creature.type}, {creature.alignment}
            </p>
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
            {onDuplicateCreature && (
              <button
                type="button"
                id="duplicate-creature-btn"
                className="btn btn-secondary btn-xs"
                disabled={isDuplicating}
                onClick={async () => {
                  setIsDuplicating(true);
                  try {
                    await onDuplicateCreature(creature);
                  } catch (err: unknown) {
                    showToast({
                      type: 'error',
                      message:
                        err instanceof Error
                          ? err.message
                          : t('errors.actionFailed', 'No se pudo completar la operación.'),
                      correlationId: err instanceof ApiHttpError ? err.correlationId : undefined,
                    });
                  } finally {
                    setIsDuplicating(false);
                  }
                }}
              >
                📋 {isDuplicating ? t('common.saving', 'Guardando...') : t('bestiary.duplicateBtn', 'Duplicar')}
              </button>
            )}
            {creature.isPlayerCharacter && (
              <button
                type="button"
                id="export-hero-json-btn"
                className="btn btn-outline btn-xs"
                onClick={() => {
                  const slug = creature.name.toLowerCase().replace(/[^a-z0-9]+/g, '-');
                  downloadHeroJsonFile(`sparnarok-hero-${slug}.json`, exportHeroToJson(creature));
                }}
              >
                ⬇ {t('heroImport.exportJsonBtn', 'Exportar .json')}
              </button>
            )}
            <button
              type="button"
              id="close-stat-modal-btn"
              className="modal-close-btn"
              onClick={onClose}
              aria-label={t('bestiary.form.cancel')}
            >
              ✕
            </button>
          </div>
        </header>

        <div className="stat-block-divider" />

        {/* Parámetros defensivos y de movilidad */}
        <div className="stat-core-stats">
          <div className="stat-line">
            <span className="stat-label">{t('bestiary.stats.ac')}:</span>
            <span className="stat-value">
              {creature.effectiveArmorClass} ({t('bestiary.details.acBase', 'Base')}: {creature.armorClass.base}
              {creature.armorClass.shieldBonus > 0 &&
                `, ${t('bestiary.details.acShield', 'Escudo')}: +${creature.armorClass.shieldBonus}`}
              {creature.armorClass.allowsDexterityModifier &&
                `, ${t('bestiary.details.acDexterity', 'Destreza')}`})
            </span>
          </div>

          <div className="stat-line">
            <span className="stat-label">{t('bestiary.stats.hp')}:</span>
            <span className="stat-value">
              {creature.hitPoints.max}
              {creature.hitPoints.temporary > 0 && ` (+${creature.hitPoints.temporary} temp)`}
            </span>
          </div>

          <div className="stat-line">
            <span className="stat-label">{t('bestiary.stats.speed')}:</span>
            <span className="stat-value">{t('bestiary.stats.speedValue', { value: creature.speedFeet })}</span>
          </div>

          <div className="stat-line">
            <span className="stat-label">{t('bestiary.stats.cr')}:</span>
            <span className="stat-value">
              {creature.challengeRating} ({t('bestiary.details.proficiencyBonusLabel', 'Bono de Competencia')}: +{creature.proficiencyBonus})
            </span>
          </div>
        </div>

        <div className="stat-block-divider" />

        {/* Sección de Equipamiento (Armadura y Escudo) */}
        {onEquipCreature && armors.length > 0 && (
          <>
            <section className="stat-equipment-section" aria-label={t('bestiary.details.equipmentTitle', 'Equipamiento Defensivo')}>
              <h4 className="section-title">🛡️ {t('bestiary.details.equipmentTitle', 'Equipamiento Defensivo')}</h4>
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: '0.75rem', marginTop: '0.5rem' }}>
                <label style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem', fontSize: '0.85rem' }}>
                  <span>{t('bestiary.details.armorLabel', 'Armadura Corporal')}</span>
                  <select
                    id="select-equipped-armor"
                    className="mastery-select"
                    value={creature.equippedArmorId || ''}
                    disabled={isEquipping}
                    onChange={(e) => handleEquipChange({ armorId: e.target.value || null })}
                  >
                    <option value="">{t('bestiary.details.noArmor', 'Sin armadura (Unarmored)')}</option>
                    {bodyArmors.map((armor) => (
                      <option key={armor.id} value={armor.id}>
                        {armor.name} ({armor.rawArmorClass})
                      </option>
                    ))}
                  </select>
                </label>

                <label style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem', fontSize: '0.85rem' }}>
                  <span>{t('bestiary.details.shieldLabel', 'Escudo')}</span>
                  <select
                    id="select-equipped-shield"
                    className="mastery-select"
                    value={creature.equippedShieldId || ''}
                    disabled={isEquipping}
                    onChange={(e) => handleEquipChange({ shieldId: e.target.value || null })}
                  >
                    <option value="">{t('bestiary.details.noShield', 'Sin escudo')}</option>
                    {shields.map((shield) => (
                      <option key={shield.id} value={shield.id}>
                        {shield.name} ({shield.rawArmorClass})
                      </option>
                    ))}
                  </select>
                </label>
              </div>
              {equipError && (
                <p id="equip-error-msg" style={{ color: '#f87171', fontSize: '0.82rem', marginTop: '0.4rem' }} role="alert">
                  {equipError}
                </p>
              )}
            </section>
            <div className="stat-block-divider" />
          </>
        )}

        {/* Tabla de Características y Salvaciones canónicas (2024) */}
        <section className="stat-abilities-section">
          <h4 className="section-title">{t('bestiary.details.abilityScores')}</h4>
          <div className="stat-abilities-grid">
            <div className="stat-ability-col">
              <span className="col-name">{t('bestiary.stats.str')}</span>
              <span className="col-val">{creature.abilityScores.strength} ({formatModifier(creature.abilityScores.strengthModifier)})</span>
              <span className="col-dc">CD {8 + creature.proficiencyBonus + creature.abilityScores.strengthModifier}</span>
            </div>
            <div className="stat-ability-col">
              <span className="col-name">{t('bestiary.stats.dex')}</span>
              <span className="col-val">{creature.abilityScores.dexterity} ({formatModifier(creature.abilityScores.dexterityModifier)})</span>
              <span className="col-dc">CD {8 + creature.proficiencyBonus + creature.abilityScores.dexterityModifier}</span>
            </div>
            <div className="stat-ability-col">
              <span className="col-name">{t('bestiary.stats.con')}</span>
              <span className="col-val">{creature.abilityScores.constitution} ({formatModifier(creature.abilityScores.constitutionModifier)})</span>
              <span className="col-dc">CD {8 + creature.proficiencyBonus + creature.abilityScores.constitutionModifier}</span>
            </div>
            <div className="stat-ability-col">
              <span className="col-name">{t('bestiary.stats.int')}</span>
              <span className="col-val">{creature.abilityScores.intelligence} ({formatModifier(creature.abilityScores.intelligenceModifier)})</span>
              <span className="col-dc">CD {8 + creature.proficiencyBonus + creature.abilityScores.intelligenceModifier}</span>
            </div>
            <div className="stat-ability-col">
              <span className="col-name">{t('bestiary.stats.wis')}</span>
              <span className="col-val">{creature.abilityScores.wisdom} ({formatModifier(creature.abilityScores.wisdomModifier)})</span>
              <span className="col-dc">CD {8 + creature.proficiencyBonus + creature.abilityScores.wisdomModifier}</span>
            </div>
            <div className="stat-ability-col">
              <span className="col-name">{t('bestiary.stats.cha')}</span>
              <span className="col-val">{creature.abilityScores.charisma} ({formatModifier(creature.abilityScores.charismaModifier)})</span>
              <span className="col-dc">CD {8 + creature.proficiencyBonus + creature.abilityScores.charismaModifier}</span>
            </div>
          </div>
        </section>

        <div className="stat-block-divider" />

        {/* Sección de Defensas de Daño y Multiattack (D&D 2024) */}
        {((creature.damageResistances && creature.damageResistances.length > 0) ||
          (creature.damageVulnerabilities && creature.damageVulnerabilities.length > 0) ||
          (creature.damageImmunities && creature.damageImmunities.length > 0) ||
          (creature.attacksPerTurn && creature.attacksPerTurn > 1)) && (
          <>
            <section
              className="stat-defenses-section"
              id="creature-damage-defenses"
              style={{ display: 'flex', flexDirection: 'column', gap: '0.45rem' }}
            >
              <h4 className="section-title">
                {t('bestiary.details.defensesTitle', 'Defensas de Daño y Multiattack')}
              </h4>
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.4rem' }}>
                {creature.attacksPerTurn && creature.attacksPerTurn > 1 && (
                  <span
                    className="badge badge-info"
                    style={{
                      padding: '0.2rem 0.55rem',
                      borderRadius: '999px',
                      fontSize: '0.78rem',
                      background: 'rgba(59, 130, 246, 0.2)',
                      border: '1px solid rgba(96, 165, 250, 0.45)',
                      color: '#bfdbfe',
                    }}
                  >
                    ⚔️ {t('bestiary.details.attacksPerTurn', { count: creature.attacksPerTurn, defaultValue: 'Multiattack: {{count}} ataques/turno' })}
                  </span>
                )}
                {creature.damageImmunities?.map((dmg) => (
                  <span
                    key={`imm-${dmg}`}
                    style={{
                      padding: '0.2rem 0.55rem',
                      borderRadius: '999px',
                      fontSize: '0.78rem',
                      background: 'rgba(139, 92, 246, 0.2)',
                      border: '1px solid rgba(167, 139, 250, 0.45)',
                      color: '#ddd6fe',
                    }}
                  >
                    ⛔ {t('bestiary.details.immuneTo', 'Inmune')}: {dmg}
                  </span>
                ))}
                {creature.damageResistances?.map((dmg) => (
                  <span
                    key={`res-${dmg}`}
                    style={{
                      padding: '0.2rem 0.55rem',
                      borderRadius: '999px',
                      fontSize: '0.78rem',
                      background: 'rgba(16, 185, 129, 0.2)',
                      border: '1px solid rgba(52, 211, 153, 0.45)',
                      color: '#a7f3d0',
                    }}
                  >
                    🛡️ {t('bestiary.details.resistantTo', 'Resistente')}: {dmg}
                  </span>
                ))}
                {creature.damageVulnerabilities?.map((dmg) => (
                  <span
                    key={`vuln-${dmg}`}
                    style={{
                      padding: '0.2rem 0.55rem',
                      borderRadius: '999px',
                      fontSize: '0.78rem',
                      background: 'rgba(239, 68, 68, 0.2)',
                      border: '1px solid rgba(248, 113, 113, 0.45)',
                      color: '#fecaca',
                    }}
                  >
                    🔥 {t('bestiary.details.vulnerableTo', 'Vulnerable')}: {dmg}
                  </span>
                ))}
              </div>
            </section>
            <div className="stat-block-divider" />
          </>
        )}

        {/* Sección de Acciones Tácticas */}
        <section className="stat-actions-section">
          <div className="section-header-row">
            <h4 className="section-title">{t('bestiary.details.actionsTitle')}</h4>
            <button
              type="button"
              id="add-action-btn"
              className="btn btn-gold btn-xs btn-small-gold"
              onClick={() => onOpenAddAction(creature)}
            >
              + {t('bestiary.details.addAction')}
            </button>
          </div>

          {creature.actions.length === 0 ? (
            <p className="empty-subtext">{t('bestiary.details.noActions')}</p>
          ) : (
            <div className="stat-action-groups" data-testid="creature-action-groups">
              {groupedActions.specialTraits.length > 0 && (
                <div className="stat-action-group" data-testid="action-group-special">
                  <h5 className="stat-action-group-title">
                    ✨ {t('bestiary.details.specialTraitsTitle', 'Rasgos y Habilidades Especiales')}
                  </h5>
                  <div className="actions-list">
                    {groupedActions.specialTraits.map((a) => renderActionCard(a, '✨'))}
                  </div>
                </div>
              )}

              {groupedActions.standardActions.length > 0 && (
                <div className="stat-action-group" data-testid="action-group-actions">
                  <h5 className="stat-action-group-title">
                    ⚔️ {t('bestiary.details.standardActionsTitle', 'Acciones')}
                  </h5>
                  <div className="actions-list">
                    {groupedActions.standardActions.map((a) => renderActionCard(a, '⚔️'))}
                  </div>
                </div>
              )}

              {groupedActions.bonusActions.length > 0 && (
                <div className="stat-action-group" data-testid="action-group-bonus">
                  <h5 className="stat-action-group-title">
                    ⚡ {t('bestiary.details.bonusActionsTitle', 'Acciones Adicionales')}
                  </h5>
                  <div className="actions-list">
                    {groupedActions.bonusActions.map((a) => renderActionCard(a, '⚡'))}
                  </div>
                </div>
              )}

              {groupedActions.reactions.length > 0 && (
                <div className="stat-action-group" data-testid="action-group-reactions">
                  <h5 className="stat-action-group-title">
                    🛡️ {t('bestiary.details.reactionsTitle', 'Reacciones')}
                  </h5>
                  <div className="actions-list">
                    {groupedActions.reactions.map((a) => renderActionCard(a, '🛡️'))}
                  </div>
                </div>
              )}

              {groupedActions.legendaryActions.length > 0 && (
                <div className="stat-action-group" data-testid="action-group-legendary">
                  <h5 className="stat-action-group-title">
                    👑 {t('bestiary.details.legendaryActionsTitle', 'Acciones Legendarias')}
                  </h5>
                  <div className="actions-list">
                    {groupedActions.legendaryActions.map((a) => renderActionCard(a, '👑'))}
                  </div>
                </div>
              )}

              {groupedActions.lairActions.length > 0 && (
                <div className="stat-action-group" data-testid="action-group-lair">
                  <h5 className="stat-action-group-title">
                    🌋 {t('bestiary.details.lairActionsTitle', 'Acciones de Guarida')}
                  </h5>
                  <div className="actions-list">
                    {groupedActions.lairActions.map((a) => renderActionCard(a, '🌋'))}
                  </div>
                </div>
              )}

              {groupedActions.referenceBlocks.length > 0 && (
                <details className="stat-reference-collapse" data-testid="action-group-reference">
                  <summary className="stat-reference-summary">
                    📜 {t('bestiary.details.referenceStatBlockTitle', 'Ver Stat Block Original / Referencia')}
                  </summary>
                  <div className="actions-list stat-reference-body">
                    {groupedActions.referenceBlocks.map((a) => renderActionCard(a, '📜'))}
                  </div>
                </details>
              )}
            </div>
          )}
        </section>

        <div className="stat-block-divider" />

        {/* Sección de Maestrías de Armas (2024) */}
        <section className="stat-masteries-section">
          <div className="section-header-row">
            <h4 className="section-title">{t('bestiary.details.masteriesTitle')}</h4>
            {unlearnedMasteries.length > 0 && (
              <div className="learn-mastery-group">
                <select
                  id="select-mastery"
                  className="mastery-select"
                  defaultValue=""
                  onChange={(e) => {
                    if (e.target.value) {
                      onLearnMastery(creature.id, e.target.value);
                      e.target.value = '';
                    }
                  }}
                >
                  <option value="" disabled>
                    + {t('bestiary.details.learnMastery')}...
                  </option>
                  {unlearnedMasteries.map((m) => (
                    <option key={m.id} value={m.id}>
                      {m.name} ({m.property})
                    </option>
                  ))}
                </select>
              </div>
            )}
          </div>

          {creature.knownMasteries.length === 0 ? (
            <p className="empty-subtext">{t('bestiary.details.noMasteries')}</p>
          ) : (
            <div className="masteries-detail-list">
              {creature.knownMasteries.map((m) => (
                <div key={m.id} className="mastery-detail-card">
                  <div className="mastery-card-header">
                    <span className="mastery-title">✦ {m.name}</span>
                    <span className="mastery-req">{m.prerequisiteWeapon}</span>
                  </div>
                  <p className="mastery-body">{m.description}</p>
                </div>
              ))}
            </div>
          )}
        </section>
      </div>
    </div>
  );
};
