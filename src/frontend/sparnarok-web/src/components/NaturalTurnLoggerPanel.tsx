import React, { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useToast } from '../context/ToastContext';
import {
  parseCombatantStatus,
  serializeCombatantStatus,
} from '../utils/liveCombatConditions';
import {
  parseNaturalTurnInput,
  type ParsedTurnResult,
} from '../utils/naturalTurnParser';

export interface NaturalTurnCombatantItem {
  id: string;
  name: string;
  isPlayerCharacter: boolean;
  conditions?: string | null;
}

export interface NaturalTurnLoggerPanelProps {
  /** Lista de combatientes visibles y editables en el encuentro actual. */
  combatants: NaturalTurnCombatantItem[];
  /** Callback asíncrono para aplicar daño/curación y condiciones al combatiente objetivo. */
  onApplyTurn: (
    targetId: string,
    hpDelta: number,
    nextConditions: string | null,
    summaryLog: string
  ) => Promise<void>;
}

/**
 * Barra rápida de "Cargar Turno" en lenguaje natural (ES/EN) con vista previa editable antes de aplicar al combate.
 */
export const NaturalTurnLoggerPanel: React.FC<NaturalTurnLoggerPanelProps> = ({
  combatants,
  onApplyTurn,
}) => {
  const { t } = useTranslation();
  const { showToast } = useToast();

  const [inputText, setInputText] = useState<string>('');
  const [preview, setPreview] = useState<ParsedTurnResult | null>(null);
  const [selectedTargetId, setSelectedTargetId] = useState<string>('');
  const [parseFeedback, setParseFeedback] = useState<string | null>(null);
  const [isApplying, setIsApplying] = useState<boolean>(false);

  if (combatants.length === 0) return null;

  const handleInterpret = (e?: React.FormEvent) => {
    e?.preventDefault();
    const trimmed = inputText.trim();
    if (!trimmed) return;

    const result = parseNaturalTurnInput(trimmed, combatants);
    if (!result.hasChanges) {
      setPreview(null);
      setParseFeedback(
        t(
          'naturalTurn.unrecognizedHint',
          'No detecté daño, curación ni condiciones. Probá por ejemplo: "Thalion se comió 14 de daño y está stunneado".'
        )
      );
      return;
    }

    setParseFeedback(null);
    setPreview(result);
    setSelectedTargetId(result.targetCombatantId ?? combatants[0]?.id ?? '');
  };

  const handleApply = async () => {
    if (!preview || !selectedTargetId) return;
    const target = combatants.find((c) => c.id === selectedTargetId);
    if (!target) return;

    const currentStatus = parseCombatantStatus(target.conditions);
    const nextConditionsSet = new Set(currentStatus.conditions);
    for (const c of preview.addConditions) nextConditionsSet.add(c);
    for (const c of preview.removeConditions) nextConditionsSet.delete(c);

    const nextExhaustion = Math.min(
      6,
      Math.max(0, (currentStatus.exhaustionLevel ?? 0) + preview.exhaustionDelta)
    );
    const nextExalted =
      preview.setExalted !== null ? preview.setExalted : Boolean(currentStatus.isExalted);

    const serializedConditions = serializeCombatantStatus({
      ...currentStatus,
      conditions: Array.from(nextConditionsSet),
      exhaustionLevel: nextExhaustion,
      isExalted: nextExalted,
    });

    const summaryParts: string[] = [];
    if (preview.hpDelta < 0) summaryParts.push(`${preview.hpDelta} HP`);
    if (preview.hpDelta > 0) summaryParts.push(`+${preview.hpDelta} HP`);
    if (preview.addConditions.length > 0) {
      summaryParts.push(`+${preview.addConditions.join(', ')}`);
    }
    if (preview.removeConditions.length > 0) {
      summaryParts.push(`-${preview.removeConditions.join(', ')}`);
    }
    if (preview.exhaustionDelta !== 0) {
      summaryParts.push(`Exhaustion ${preview.exhaustionDelta > 0 ? `+${preview.exhaustionDelta}` : preview.exhaustionDelta} (Nv.${nextExhaustion})`);
    }
    if (preview.setExalted !== null) {
      summaryParts.push(preview.setExalted ? '✨ Exaltado' : 'Fin Exaltación');
    }

    const summaryLog = `⚡ ${target.name}: ${summaryParts.join(' · ')}`;

    setIsApplying(true);
    try {
      await onApplyTurn(target.id, preview.hpDelta, serializedConditions, summaryLog);
      showToast({
        type: 'success',
        message: t('naturalTurn.appliedToast', {
          summary: summaryLog,
          defaultValue: `Turno aplicado: ${summaryLog}`,
        }),
      });
      setInputText('');
      setPreview(null);
      setParseFeedback(null);
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message:
          err instanceof Error
            ? err.message
            : t('naturalTurn.applyError', 'No se pudo aplicar el turno al combate.'),
      });
    } finally {
      setIsApplying(false);
    }
  };

  return (
    <section
      className="natural-turn-panel"
      id="natural-turn-logger-panel"
      data-testid="natural-turn-logger-panel"
      aria-label={t('naturalTurn.title', 'Cargar Turno Rápido')}
    >
      <form className="natural-turn-form" onSubmit={handleInterpret}>
        <span className="natural-turn-label">
          ⚡ {t('naturalTurn.title', 'Cargar Turno')}
        </span>
        <input
          type="text"
          id="natural-turn-input"
          className="form-input natural-turn-input"
          maxLength={400}
          value={inputText}
          onChange={(e) => setInputText(e.target.value)}
          placeholder={t(
            'naturalTurn.placeholder',
            'Ej: "el dragon blanco se comió 24 de daño y está stunneado"'
          )}
        />
        <button
          type="submit"
          id="natural-turn-parse-btn"
          className="btn btn-primary btn-sm"
          disabled={!inputText.trim() || isApplying}
        >
          {t('naturalTurn.interpretBtn', 'Interpretar')}
        </button>
      </form>

      {parseFeedback && (
        <div
          className="natural-turn-feedback"
          role="alert"
          data-testid="natural-turn-parse-error"
        >
          <span>⚠️ {parseFeedback}</span>
        </div>
      )}

      {preview && (
        <div className="natural-turn-preview" data-testid="natural-turn-preview">
          <div className="natural-turn-preview-row">
            <label className="natural-turn-target-label" htmlFor="natural-turn-target-select">
              🎯 {t('naturalTurn.targetLabel', 'Objetivo')}:
            </label>
            <select
              id="natural-turn-target-select"
              className="form-select natural-turn-target-select"
              value={selectedTargetId}
              onChange={(e) => setSelectedTargetId(e.target.value)}
            >
              {combatants.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </select>

            <div className="natural-turn-chips">
              {preview.hpDelta < 0 && (
                <span className="nt-chip nt-chip-damage">🩸 {preview.hpDelta} HP</span>
              )}
              {preview.hpDelta > 0 && (
                <span className="nt-chip nt-chip-heal">💚 +{preview.hpDelta} HP</span>
              )}
              {preview.addConditions.map((cond) => (
                <span key={`add-${cond}`} className="nt-chip nt-chip-cond">
                  💥 +{cond}
                </span>
              ))}
              {preview.removeConditions.map((cond) => (
                <span key={`rem-${cond}`} className="nt-chip nt-chip-clear">
                  ✓ -{cond}
                </span>
              ))}
              {preview.exhaustionDelta !== 0 && (
                <span className="nt-chip nt-chip-cond">
                  😮‍💨 Exhaustion {preview.exhaustionDelta > 0 ? `+${preview.exhaustionDelta}` : preview.exhaustionDelta}
                </span>
              )}
              {preview.setExalted !== null && (
                <span className="nt-chip nt-chip-exalted">
                  ✨ {preview.setExalted ? t('naturalTurn.exaltedOn', 'Exaltado') : t('naturalTurn.exaltedOff', 'Fin Exaltación')}
                </span>
              )}
            </div>
          </div>

          <div className="natural-turn-preview-actions">
            <button
              type="button"
              className="btn btn-secondary btn-xs"
              onClick={() => setPreview(null)}
              disabled={isApplying}
            >
              {t('common.cancel', 'Cancelar')}
            </button>
            <button
              type="button"
              id="natural-turn-apply-btn"
              className="btn btn-gold btn-xs"
              disabled={!selectedTargetId || isApplying}
              onClick={() => void handleApply()}
            >
              {isApplying
                ? t('common.saving', 'Aplicando...')
                : t('naturalTurn.applyBtn', 'Aplicar al Combate')}
            </button>
          </div>
        </div>
      )}
    </section>
  );
};
