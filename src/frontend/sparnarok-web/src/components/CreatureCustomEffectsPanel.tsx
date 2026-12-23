import React, { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { apiClient, ApiHttpError } from '../services/apiClient';
import { useConfirm } from '../context/ConfirmContext';
import { useToast } from '../context/ToastContext';
import { getLocalizedErrorMessage } from '../utils/errorMessages';
import type {
  CreatureCustomEffectDto,
  CustomEffectKind,
  TurnTriggerEffectType,
  TurnTriggerTiming,
} from '../types/customEffects';

export const CUSTOM_EFFECTS_UPDATED_EVENT = 'sparnarok_custom_effects_updated';

const emitCustomEffectsUpdated = (creatureId: string) => {
  if (typeof window !== 'undefined') {
    window.dispatchEvent(new CustomEvent(CUSTOM_EFFECTS_UPDATED_EVENT, { detail: { creatureId } }));
  }
};

export interface CreatureCustomEffectsPanelProps {
  /** ID de la criatura/héroe propietario de los efectos. */
  creatureId: string;
  /** Nombre visible del héroe para mensajes y confirmaciones. */
  creatureName: string;
  /** Callback para sincronizar estado EXALTED y suma de Exhaustion con el combate en vivo. */
  onCombatEffectSync?: (sync: {
    hasActiveExaltation: boolean;
    exhaustionDeltaAdded: number;
    logMessage: string;
  }) => Promise<void>;
}

const KIND_ICONS: Record<CustomEffectKind, string> = {
  Exaltation: '✨',
  LingeringInjury: '🩹',
  CustomStatus: '🔮',
  ItemEffect: '💍',
};

/**
 * Panel de mecánicas custom de campaña en la ficha en vivo:
 * Exaltaciones (con suma automática de Exhaustion al finalizar), Lingering Injuries y efectos Start/End of Turn.
 */
export const CreatureCustomEffectsPanel: React.FC<CreatureCustomEffectsPanelProps> = ({
  creatureId,
  creatureName,
  onCombatEffectSync,
}) => {
  const { t } = useTranslation();
  const confirm = useConfirm();
  const { showToast } = useToast();

  const [effects, setEffects] = useState<CreatureCustomEffectDto[]>([]);
  const [isLoading, setIsLoading] = useState<boolean>(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [isBusy, setIsBusy] = useState<boolean>(false);

  // Formulario rápido de creación
  const [showAddForm, setShowAddForm] = useState<boolean>(false);
  const [name, setName] = useState<string>('');
  const [kind, setKind] = useState<CustomEffectKind>('Exaltation');
  const [description, setDescription] = useState<string>('');
  const [exhaustionOnEnd, setExhaustionOnEnd] = useState<number>(1);
  const [turnTrigger, setTurnTrigger] = useState<TurnTriggerTiming>('None');
  const [triggerEffectType, setTriggerEffectType] = useState<TurnTriggerEffectType>('None');
  const [triggerFormula, setTriggerFormula] = useState<string>('');

  const loadEffects = useCallback(async () => {
    if (!creatureId) return;
    setIsLoading(true);
    setLoadError(null);
    try {
      const list = await apiClient.getCreatureCustomEffects(creatureId);
      setEffects(list);
    } catch (err) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'customEffects.loadError'
      );
      setLoadError(resolved.message);
    } finally {
      setIsLoading(false);
    }
  }, [creatureId, t]);

  useEffect(() => {
    void loadEffects();
  }, [loadEffects]);

  const applyPreset = (preset: 'exaltation' | 'injury' | 'regen') => {
    setShowAddForm(true);
    if (preset === 'exaltation') {
      setKind('Exaltation');
      setName('');
      setDescription('');
      setExhaustionOnEnd(1);
      setTurnTrigger('None');
      setTriggerEffectType('None');
      setTriggerFormula('');
    } else if (preset === 'injury') {
      setKind('LingeringInjury');
      setName('');
      setDescription('');
      setExhaustionOnEnd(0);
      setTurnTrigger('None');
      setTriggerEffectType('None');
      setTriggerFormula('');
    } else {
      setKind('ItemEffect');
      setName('');
      setDescription('');
      setExhaustionOnEnd(0);
      setTurnTrigger('StartOfTurn');
      setTriggerEffectType('Heal');
      setTriggerFormula('1d6+2');
    }
  };

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!name.trim()) return;
    setIsBusy(true);
    try {
      await apiClient.createCreatureCustomEffect(creatureId, {
        name: name.trim(),
        kind,
        description: description.trim(),
        exhaustionOnEnd: kind === 'Exaltation' ? exhaustionOnEnd : 0,
        turnTrigger,
        triggerEffectType: turnTrigger === 'None' ? 'None' : triggerEffectType,
        triggerFormula:
          turnTrigger !== 'None' && triggerFormula.trim() ? triggerFormula.trim() : null,
      });
      showToast({
        type: 'success',
        message: t('customEffects.createdToast', 'Efecto custom guardado en la ficha.'),
      });
      setShowAddForm(false);
      setName('');
      setDescription('');
      setTriggerFormula('');
      await loadEffects();
      emitCustomEffectsUpdated(creatureId);
    } catch (err) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'customEffects.saveError'
      );
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId:
          resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setIsBusy(false);
    }
  };

  const handleActivate = async (effect: CreatureCustomEffectDto) => {
    setIsBusy(true);
    try {
      const updated = await apiClient.activateCreatureCustomEffect(creatureId, effect.id);
      const nextList = effects.map((item) => (item.id === updated.id ? updated : item));
      setEffects(nextList);
      emitCustomEffectsUpdated(creatureId);

      const hasAnyActiveExaltation = nextList.some(
        (item) => item.kind === 'Exaltation' && item.isActive
      );
      const logMsg = `✨ ${creatureName} activó "${updated.name}"`;
      if (onCombatEffectSync) {
        await onCombatEffectSync({
          hasActiveExaltation: hasAnyActiveExaltation,
          exhaustionDeltaAdded: 0,
          logMessage: logMsg,
        });
      }
      showToast({
        type: 'success',
        message: t('customEffects.activatedToast', {
          name: updated.name,
          defaultValue: `✨ "${updated.name}" activado.`,
        }),
      });
    } catch (err) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'customEffects.toggleError'
      );
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId:
          resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setIsBusy(false);
    }
  };

  const handleEnd = async (effect: CreatureCustomEffectDto) => {
    if (effect.exhaustionOnEnd > 0) {
      const confirmed = await confirm({
        title: t('customEffects.endExaltationConfirmTitle', 'Terminar Exaltación'),
        message: t('customEffects.endExaltationConfirmMessage', {
          name: effect.name,
          exhaustion: effect.exhaustionOnEnd,
          defaultValue: `¿Terminar "${effect.name}"? Se sumarán automáticamente +${effect.exhaustionOnEnd} punto(s) de Exhaustion.`,
        }),
        variant: 'danger',
      });
      if (!confirmed) return;
    }

    setIsBusy(true);
    try {
      const res = await apiClient.endCreatureCustomEffect(creatureId, effect.id);
      const nextList = effects.map((item) => (item.id === res.effect.id ? res.effect : item));
      setEffects(nextList);
      emitCustomEffectsUpdated(creatureId);

      const hasAnyActiveExaltation = nextList.some(
        (item) => item.kind === 'Exaltation' && item.isActive
      );
      const logMsg =
        res.exhaustionDeltaAdded > 0
          ? `😮‍💨 ${creatureName} terminó "${res.effect.name}" y ganó +${res.exhaustionDeltaAdded} Exhaustion`
          : `✓ ${creatureName} desactivó "${res.effect.name}"`;

      if (onCombatEffectSync) {
        await onCombatEffectSync({
          hasActiveExaltation: hasAnyActiveExaltation,
          exhaustionDeltaAdded: res.exhaustionDeltaAdded,
          logMessage: logMsg,
        });
      }

      showToast({
        type: res.exhaustionDeltaAdded > 0 ? 'warning' : 'info',
        message: logMsg,
      });
    } catch (err) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'customEffects.toggleError'
      );
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId:
          resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setIsBusy(false);
    }
  };

  const handleDelete = async (effect: CreatureCustomEffectDto) => {
    const confirmed = await confirm({
      title: t('customEffects.deleteConfirmTitle', 'Eliminar efecto custom'),
      message: t('customEffects.deleteConfirmMessage', {
        name: effect.name,
        defaultValue: `¿Eliminar permanentemente "${effect.name}" de la ficha?`,
      }),
      variant: 'danger',
    });
    if (!confirmed) return;

    setIsBusy(true);
    try {
      await apiClient.deleteCreatureCustomEffect(creatureId, effect.id);
      setEffects((prev) => prev.filter((item) => item.id !== effect.id));
      emitCustomEffectsUpdated(creatureId);
      showToast({
        type: 'success',
        message: t('customEffects.deletedToast', 'Efecto custom eliminado.'),
      });
    } catch (err) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'customEffects.deleteError'
      );
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId:
          resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setIsBusy(false);
    }
  };

  return (
    <section
      className="custom-effects-section"
      id="creature-custom-effects-panel"
      data-testid="creature-custom-effects-panel"
    >
      <div className="custom-effects-header">
        <h4 className="live-sheet-section-title">
          ✨ {t('customEffects.title', 'Exaltaciones, Heridas y Efectos Custom')}
        </h4>
        <div className="custom-effects-header-actions">
          <button
            type="button"
            id="add-custom-effect-btn"
            className="btn btn-outline btn-xs"
            onClick={() => setShowAddForm((v) => !v)}
          >
            {showAddForm
              ? t('common.cancel', 'Cancelar')
              : `+ ${t('customEffects.addBtn', 'Agregar Efecto')}`}
          </button>
        </div>
      </div>

      {showAddForm && (
        <form
          className="custom-effect-form"
          id="custom-effect-form"
          onSubmit={(e) => void handleCreate(e)}
        >
          <div className="custom-effect-presets">
            <button
              type="button"
              className="btn btn-gold btn-xs"
              onClick={() => applyPreset('exaltation')}
            >
              ✨ {t('customEffects.presetExaltation', 'Preset Exaltación')}
            </button>
            <button
              type="button"
              className="btn btn-outline btn-xs"
              onClick={() => applyPreset('injury')}
            >
              🩹 {t('customEffects.presetInjury', 'Preset Lingering Injury')}
            </button>
            <button
              type="button"
              className="btn btn-outline btn-xs"
              onClick={() => applyPreset('regen')}
            >
              🌅 {t('customEffects.presetRegen', 'Preset Curación Inicio Turno')}
            </button>
          </div>

          <div className="custom-effect-form-grid">
            <label className="journal-field">
              <span>{t('customEffects.nameLabel', 'Nombre')}</span>
              <input
                id="custom-effect-name-input"
                type="text"
                className="form-input"
                required
                maxLength={120}
                value={name}
                onChange={(e) => setName(e.target.value)}
                placeholder={t('customEffects.namePlaceholder', 'Ej. Dagas Exaltadas')}
              />
            </label>

            <label className="journal-field">
              <span>{t('customEffects.kindLabel', 'Tipo')}</span>
              <select
                id="custom-effect-kind-select"
                className="form-select"
                value={kind}
                onChange={(e) => setKind(e.target.value as CustomEffectKind)}
              >
                <option value="Exaltation">{t('customEffects.kinds.Exaltation', 'Exaltación')}</option>
                <option value="LingeringInjury">{t('customEffects.kinds.LingeringInjury', 'Herida Persistente (Lingering Injury)')}</option>
                <option value="ItemEffect">{t('customEffects.kinds.ItemEffect', 'Efecto de Ítem')}</option>
                <option value="CustomStatus">{t('customEffects.kinds.CustomStatus', 'Estado Custom')}</option>
              </select>
            </label>
          </div>

          {kind === 'Exaltation' && (
            <label className="journal-field">
              <span>{t('customEffects.exhaustionCostLabel', 'Exhaustion al terminar (0-6)')}</span>
              <input
                id="custom-effect-exhaustion-input"
                type="number"
                min={0}
                max={6}
                className="form-input"
                value={exhaustionOnEnd}
                onChange={(e) => setExhaustionOnEnd(Math.min(6, Math.max(0, Number(e.target.value) || 0)))}
              />
            </label>
          )}

          <div className="custom-effect-form-grid">
            <label className="journal-field">
              <span>{t('customEffects.turnTriggerLabel', 'Disparador de Turno')}</span>
              <select
                id="custom-effect-trigger-select"
                className="form-select"
                value={turnTrigger}
                onChange={(e) => setTurnTrigger(e.target.value as TurnTriggerTiming)}
              >
                <option value="None">{t('customEffects.triggers.None', 'Ninguno')}</option>
                <option value="StartOfTurn">{t('customEffects.triggers.StartOfTurn', 'Al inicio del turno')}</option>
                <option value="EndOfTurn">{t('customEffects.triggers.EndOfTurn', 'Al final del turno')}</option>
              </select>
            </label>

            {turnTrigger !== 'None' && (
              <label className="journal-field">
                <span>{t('customEffects.triggerActionLabel', 'Acción de Turno')}</span>
                <select
                  id="custom-effect-trigger-type-select"
                  className="form-select"
                  value={triggerEffectType}
                  onChange={(e) => setTriggerEffectType(e.target.value as TurnTriggerEffectType)}
                >
                  <option value="Heal">{t('customEffects.triggerTypes.Heal', 'Curar HP')}</option>
                  <option value="Damage">{t('customEffects.triggerTypes.Damage', 'Recibir Daño')}</option>
                  <option value="Reminder">{t('customEffects.triggerTypes.Reminder', 'Recordatorio')}</option>
                </select>
              </label>
            )}
          </div>

          {turnTrigger !== 'None' && triggerEffectType !== 'Reminder' && (
            <label className="journal-field">
              <span>{t('customEffects.formulaLabel', 'Fórmula (ej. 1d6+2 o 5)')}</span>
              <input
                id="custom-effect-formula-input"
                type="text"
                className="form-input"
                maxLength={50}
                value={triggerFormula}
                onChange={(e) => setTriggerFormula(e.target.value)}
                placeholder="1d6+2"
              />
            </label>
          )}

          <label className="journal-field">
            <span>{t('customEffects.descriptionLabel', 'Descripción / Reglas')}</span>
            <textarea
              id="custom-effect-desc-input"
              className="form-textarea"
              rows={2}
              maxLength={1000}
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              placeholder={t('customEffects.descriptionPlaceholder', 'Detalles de la mecánica o efecto...')}
            />
          </label>

          <div className="form-actions-footer">
            <button
              type="button"
              className="btn btn-secondary btn-xs"
              onClick={() => setShowAddForm(false)}
            >
              {t('common.cancel', 'Cancelar')}
            </button>
            <button
              type="submit"
              id="custom-effect-submit-btn"
              className="btn btn-primary btn-xs"
              disabled={isBusy || !name.trim()}
            >
              {t('customEffects.saveBtn', 'Guardar Efecto')}
            </button>
          </div>
        </form>
      )}

      {loadError && (
        <div
          className="form-error-banner journal-error-banner"
          role="alert"
          data-testid="custom-effects-load-error"
        >
          <span>⚠️ {loadError}</span>
          <button
            type="button"
            id="custom-effects-retry-btn"
            className="btn btn-secondary btn-xs"
            onClick={() => void loadEffects()}
          >
            🔄 {t('errors.retry', 'Reintentar')}
          </button>
        </div>
      )}

      {!isLoading && effects.length === 0 && !loadError ? (
        <p className="live-sheet-empty-rolls">
          {t(
            'customEffects.emptyHint',
            'Sin efectos custom aún. Agregá Exaltaciones, Lingering Injuries o efectos de inicio/fin de turno.'
          )}
        </p>
      ) : (
        <div className="custom-effects-list">
          {effects.map((effect) => (
            <div
              key={effect.id}
              className={`custom-effect-card ${effect.isActive ? 'is-active' : ''}`}
              data-testid={`custom-effect-card-${effect.id}`}
            >
              <div className="custom-effect-card-top">
                <div className="custom-effect-title-row">
                  <span className="custom-effect-name">
                    {KIND_ICONS[effect.kind]} {effect.name}
                  </span>
                  {effect.isActive && effect.kind === 'Exaltation' && (
                    <span className="combatant-exalted-pill">
                      ✨ {t('naturalTurn.exaltedOn', 'Exaltado')}
                    </span>
                  )}
                  {effect.turnTrigger !== 'None' && (
                    <span className="custom-effect-trigger-pill">
                      {effect.turnTrigger === 'StartOfTurn'
                        ? `🌅 ${t('customEffects.triggers.StartOfTurn', 'Inicio de turno')}`
                        : `🌆 ${t('customEffects.triggers.EndOfTurn', 'Fin de turno')}`}
                      {effect.triggerFormula ? ` · ${effect.triggerFormula}` : ''}
                    </span>
                  )}
                </div>

                <div className="custom-effect-card-actions">
                  {effect.isActive ? (
                    <button
                      type="button"
                      className={`btn btn-xs ${effect.exhaustionOnEnd > 0 ? 'btn-danger' : 'btn-outline'}`}
                      data-testid={`end-effect-btn-${effect.id}`}
                      disabled={isBusy}
                      onClick={() => void handleEnd(effect)}
                    >
                      {effect.exhaustionOnEnd > 0
                        ? t('customEffects.endExaltationBtn', {
                            exhaustion: effect.exhaustionOnEnd,
                            defaultValue: `Terminar Exaltación (+${effect.exhaustionOnEnd} Exh)`,
                          })
                        : t('customEffects.deactivateBtn', 'Desactivar')}
                    </button>
                  ) : (
                    <button
                      type="button"
                      className="btn btn-gold btn-xs"
                      data-testid={`activate-effect-btn-${effect.id}`}
                      disabled={isBusy}
                      onClick={() => void handleActivate(effect)}
                    >
                      ✨ {effect.kind === 'Exaltation'
                        ? t('customEffects.activateExaltationBtn', 'Activar Exaltación')
                        : t('customEffects.activateBtn', 'Activar')}
                    </button>
                  )}

                  <button
                    type="button"
                    className="btn btn-danger btn-xs"
                    data-testid={`delete-effect-btn-${effect.id}`}
                    disabled={isBusy}
                    aria-label={t('common.delete', 'Eliminar')}
                    onClick={() => void handleDelete(effect)}
                  >
                    🗑️
                  </button>
                </div>
              </div>

              {effect.description && (
                <p className="custom-effect-desc">{effect.description}</p>
              )}
            </div>
          ))}
        </div>
      )}
    </section>
  );
};
