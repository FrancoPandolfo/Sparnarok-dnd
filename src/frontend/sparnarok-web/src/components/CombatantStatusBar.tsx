import React, { useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  DND_2024_CONDITIONS,
  parseCombatantStatus,
  serializeCombatantStatus,
  toggleCondition,
} from '../utils/liveCombatConditions';

export interface CombatantStatusBarProps {
  combatantId: string;
  conditions?: string | null;
  isPlayerCharacter: boolean;
  currentHp?: number | null;
  canEdit: boolean;
  onUpdateConditions: (combatantId: string, nextConditions: string | null) => void;
}

export const CombatantStatusBar: React.FC<CombatantStatusBarProps> = ({
  combatantId,
  conditions,
  isPlayerCharacter,
  currentHp,
  canEdit,
  onUpdateConditions,
}) => {
  const { t, i18n } = useTranslation();
  const [isPickerOpen, setIsPickerOpen] = useState(false);

  const status = parseCombatantStatus(conditions);
  const isEs = i18n.language?.toLowerCase().startsWith('es');
  const showDeathSaves =
    isPlayerCharacter &&
    (currentHp === 0 || status.deathSaves.successes > 0 || status.deathSaves.failures > 0);

  const handleToggleCondition = (conditionId: string) => {
    const next = toggleCondition(status, conditionId);
    onUpdateConditions(combatantId, serializeCombatantStatus(next));
  };

  const handleToggleConcentration = () => {
    const next = { ...status, isConcentrating: !status.isConcentrating };
    onUpdateConditions(combatantId, serializeCombatantStatus(next));
  };

  const handleDeathSaveChange = (field: 'successes' | 'failures', delta: number) => {
    const currentVal = status.deathSaves[field];
    const nextVal = Math.min(3, Math.max(0, currentVal + delta));
    const next = {
      ...status,
      deathSaves: { ...status.deathSaves, [field]: nextVal },
    };
    onUpdateConditions(combatantId, serializeCombatantStatus(next));
  };

  const handleResetDeathSaves = () => {
    const next = { ...status, deathSaves: { successes: 0, failures: 0 } };
    onUpdateConditions(combatantId, serializeCombatantStatus(next));
  };

  const handleSetTempHp = (nextTempHp: number) => {
    const next = { ...status, tempHp: Math.max(0, nextTempHp) };
    onUpdateConditions(combatantId, serializeCombatantStatus(next));
  };

  const hasAnyBadge =
    status.conditions.length > 0 || status.isConcentrating || status.tempHp > 0 || showDeathSaves;
  if (!hasAnyBadge && !canEdit) {
    return null;
  }

  return (
    <div
      className="combatant-status-bar"
      data-testid={`combatant-status-bar-${combatantId}`}
      style={{
        display: 'flex',
        flexDirection: 'column',
        gap: '0.35rem',
        marginTop: '0.4rem',
      }}
    >
      <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.3rem', alignItems: 'center' }}>
        {status.tempHp > 0 && (
          <span
            style={{
              fontSize: '0.72rem',
              padding: '0.15rem 0.45rem',
              borderRadius: '999px',
              background: 'rgba(56, 189, 248, 0.22)',
              border: '1px solid rgba(56, 189, 248, 0.5)',
              color: '#bae6fd',
              fontWeight: 600,
            }}
          >
            🛡️ +{status.tempHp} Temp HP
          </span>
        )}

        {status.isConcentrating && (
          <span
            className="badge badge-info"
            style={{
              fontSize: '0.72rem',
              padding: '0.15rem 0.45rem',
              borderRadius: '999px',
              background: 'rgba(139, 92, 246, 0.25)',
              border: '1px solid rgba(167, 139, 250, 0.5)',
              color: '#ddd6fe',
            }}
          >
            🧠 {t('liveCombat.concentrating', 'Concentración')}
          </span>
        )}

        {status.conditions.map((condId) => {
          const def = DND_2024_CONDITIONS.find((c) => c.id === condId);
          const label = def ? (isEs ? def.labelEs : def.labelEn) : condId;
          return (
            <span
              key={condId}
              style={{
                fontSize: '0.72rem',
                padding: '0.15rem 0.45rem',
                borderRadius: '999px',
                background: 'rgba(245, 158, 11, 0.2)',
                border: '1px solid rgba(245, 158, 11, 0.45)',
                color: '#fde68a',
                display: 'inline-flex',
                alignItems: 'center',
                gap: '0.2rem',
              }}
            >
              <span>{def?.icon ?? '⚠️'}</span>
              <span>{label}</span>
              {canEdit && (
                <button
                  type="button"
                  onClick={() => handleToggleCondition(condId)}
                  aria-label={`${t('liveCombat.removeCondition', 'Quitar')} ${label}`}
                  style={{
                    background: 'transparent',
                    border: 'none',
                    color: 'inherit',
                    cursor: 'pointer',
                    padding: '0 0.1rem',
                    fontSize: '0.72rem',
                    lineHeight: 1,
                  }}
                >
                  ×
                </button>
              )}
            </span>
          );
        })}

        {canEdit && (
          <button
            type="button"
            className="btn btn-xs btn-secondary"
            onClick={() => setIsPickerOpen((prev) => !prev)}
            style={{ fontSize: '0.72rem', padding: '0.12rem 0.45rem' }}
          >
            {isPickerOpen
              ? `▲ ${t('liveCombat.hideConditions', 'Ocultar')}`
              : `+ ${t('liveCombat.conditionsBtn', 'Estados')}`}
          </button>
        )}
      </div>

      {showDeathSaves && (
        <div
          className="death-saves-tracker"
          style={{
            display: 'flex',
            flexWrap: 'wrap',
            alignItems: 'center',
            gap: '0.5rem',
            fontSize: '0.75rem',
            padding: '0.25rem 0.5rem',
            borderRadius: '6px',
            background: 'rgba(127, 29, 29, 0.25)',
            border: '1px solid rgba(248, 113, 113, 0.35)',
          }}
        >
          <strong>💀 {t('liveCombat.deathSaves', 'Salvaciones de Muerte')}:</strong>
          <span style={{ color: '#4ade80' }}>
            ✓ {status.deathSaves.successes}/3
            {canEdit && (
              <button
                type="button"
                className="btn btn-xs btn-secondary"
                onClick={() => handleDeathSaveChange('successes', 1)}
                disabled={status.deathSaves.successes >= 3}
                style={{ marginLeft: '0.25rem', padding: '0 0.3rem', fontSize: '0.7rem' }}
              >
                +1
              </button>
            )}
          </span>
          <span style={{ color: '#f87171' }}>
            ✕ {status.deathSaves.failures}/3
            {canEdit && (
              <button
                type="button"
                className="btn btn-xs btn-secondary"
                onClick={() => handleDeathSaveChange('failures', 1)}
                disabled={status.deathSaves.failures >= 3}
                style={{ marginLeft: '0.25rem', padding: '0 0.3rem', fontSize: '0.7rem' }}
              >
                +1
              </button>
            )}
          </span>
          {canEdit && (status.deathSaves.successes > 0 || status.deathSaves.failures > 0) && (
            <button
              type="button"
              className="btn btn-xs btn-secondary"
              onClick={handleResetDeathSaves}
              style={{ padding: '0 0.35rem', fontSize: '0.68rem' }}
            >
              ↺
            </button>
          )}
        </div>
      )}

      {canEdit && isPickerOpen && (
        <div
          className="conditions-picker-popover"
          style={{
            display: 'flex',
            flexWrap: 'wrap',
            gap: '0.25rem',
            padding: '0.45rem',
            borderRadius: '8px',
            background: 'var(--bg-panel-elevated)',
            border: '1px solid rgba(255, 255, 255, 0.14)',
          }}
        >
          <button
            type="button"
            className={`btn btn-xs ${status.isConcentrating ? 'btn-primary' : 'btn-secondary'}`}
            onClick={handleToggleConcentration}
            style={{ fontSize: '0.72rem', padding: '0.15rem 0.45rem' }}
          >
            🧠 {t('liveCombat.concentrating', 'Concentración')}
          </button>
          <button
            type="button"
            className="btn btn-xs btn-secondary"
            onClick={() => handleSetTempHp(Math.max(status.tempHp, 5))}
            style={{ fontSize: '0.72rem', padding: '0.15rem 0.45rem' }}
          >
            🛡️ +5 THP
          </button>
          <button
            type="button"
            className="btn btn-xs btn-secondary"
            onClick={() => handleSetTempHp(Math.max(status.tempHp, 10))}
            style={{ fontSize: '0.72rem', padding: '0.15rem 0.45rem' }}
          >
            🛡️ +10 THP
          </button>
          {status.tempHp > 0 && (
            <button
              type="button"
              className="btn btn-xs btn-secondary"
              onClick={() => handleSetTempHp(0)}
              style={{ fontSize: '0.72rem', padding: '0.15rem 0.45rem' }}
            >
              🛡️ 0 THP
            </button>
          )}
          {DND_2024_CONDITIONS.map((cond) => {
            const active = status.conditions.includes(cond.id);
            const label = isEs ? cond.labelEs : cond.labelEn;
            return (
              <button
                key={cond.id}
                type="button"
                className={`btn btn-xs ${active ? 'btn-primary' : 'btn-secondary'}`}
                onClick={() => handleToggleCondition(cond.id)}
                style={{ fontSize: '0.72rem', padding: '0.15rem 0.45rem' }}
              >
                {cond.icon} {label}
              </button>
            );
          })}
        </div>
      )}
    </div>
  );
};
