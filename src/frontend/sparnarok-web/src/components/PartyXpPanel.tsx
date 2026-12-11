import React, { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useConfirm } from '../context/ConfirmContext';
import {
  awardPartyXp,
  getXpProgressInfo,
  loadPartyXpState,
  savePartyXpState,
  type PartyXpState,
} from '../utils/partyXpTracker';

export interface PartyXpPanelProps {
  partyId: string;
  isDm: boolean;
}

/**
 * Panel colapsable para rastrear XP acumulada y subidas de nivel D&D 2024 de la Party.
 * Persiste automáticamente por Party en localStorage.
 */
export const PartyXpPanel: React.FC<PartyXpPanelProps> = ({ partyId, isDm }) => {
  const { t } = useTranslation();
  const confirm = useConfirm();
  const [isExpanded, setIsExpanded] = useState<boolean>(false);
  const [state, setState] = useState<PartyXpState>(() => loadPartyXpState(partyId));
  const [xpInput, setXpInput] = useState<string>('300');
  const [reasonInput, setReasonInput] = useState<string>('');
  const [levelUpBanner, setLevelUpBanner] = useState<number | null>(null);

  useEffect(() => {
    setState(loadPartyXpState(partyId));
    setLevelUpBanner(null);
  }, [partyId]);

  const progress = getXpProgressInfo(state.totalXp);

  const handleAwardXp = (e: React.FormEvent) => {
    e.preventDefault();
    const amount = Number.parseInt(xpInput, 10);
    if (Number.isNaN(amount) || amount <= 0) return;

    const { nextState, leveledUp, newLevel } = awardPartyXp(
      state,
      amount,
      reasonInput || t('liveCombat.xpDefaultReason', 'Encuentro')
    );
    setState(nextState);
    savePartyXpState(partyId, nextState);
    setReasonInput('');
    if (leveledUp) {
      setLevelUpBanner(newLevel);
    }
  };

  const handleResetXp = async () => {
    const confirmed = await confirm({
      message: t(
        'errors.confirmResetXp',
        '¿Estás seguro de reiniciar a 0 la experiencia acumulada de la Party?'
      ),
      variant: 'danger',
    });
    if (!confirmed) return;

    const empty: PartyXpState = { totalXp: 0, history: [] };
    setState(empty);
    savePartyXpState(partyId, empty);
    setLevelUpBanner(null);
  };

  return (
    <section
      id="party-xp-panel"
      data-testid="party-xp-panel"
      style={{
        marginTop: '0.9rem',
        padding: '0.75rem 1rem',
        borderRadius: '10px',
        background: 'var(--bg-panel)',
        border: '1px solid rgba(74, 222, 128, 0.25)',
        display: 'flex',
        flexDirection: 'column',
        gap: '0.65rem',
      }}
    >
      <div
        style={{
          display: 'flex',
          flexWrap: 'wrap',
          justifyContent: 'space-between',
          alignItems: 'center',
          gap: '0.5rem',
        }}
      >
        <button
          type="button"
          id="toggle-party-xp-btn"
          className="btn btn-xs btn-secondary"
          onClick={() => setIsExpanded((prev) => !prev)}
          style={{ fontWeight: 600, fontSize: '0.82rem' }}
        >
          {isExpanded ? '▼' : '▶'} ⭐ {t('liveCombat.partyXpTitle', 'XP y Nivel de Party')} —{' '}
          {t('liveCombat.partyLevelBadge', { level: progress.level, defaultValue: 'Nivel {{level}}' })} (
          {progress.totalXp.toLocaleString()} XP)
        </button>

        {progress.nextLevelXp !== null && (
          <span style={{ fontSize: '0.76rem', color: '#94a3b8' }}>
            {t('liveCombat.xpNextLevelHint', {
              remaining: progress.xpToNextLevel.toLocaleString(),
              nextLevel: progress.level + 1,
              defaultValue: 'Faltan {{remaining}} XP para Nv {{nextLevel}}',
            })}
          </span>
        )}
      </div>

      {/* Barra de progreso visual */}
      <div
        role="progressbar"
        aria-valuenow={progress.progressPercent}
        aria-valuemin={0}
        aria-valuemax={100}
        style={{
          width: '100%',
          height: '8px',
          borderRadius: '999px',
          background: 'rgba(51, 65, 85, 0.8)',
          overflow: 'hidden',
        }}
      >
        <div
          style={{
            width: `${progress.progressPercent}%`,
            height: '100%',
            background: 'linear-gradient(90deg, #22c55e, #4ade80)',
            transition: 'width 0.3s ease',
          }}
        />
      </div>

      {levelUpBanner !== null && (
        <div
          id="party-level-up-banner"
          role="status"
          style={{
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            gap: '0.5rem',
            padding: '0.45rem 0.7rem',
            borderRadius: '8px',
            background: 'rgba(34, 197, 94, 0.2)',
            border: '1px solid rgba(74, 222, 128, 0.5)',
            color: '#bbf7d0',
            fontSize: '0.82rem',
            fontWeight: 600,
          }}
        >
          <span>
            🎉{' '}
            {t('liveCombat.partyLevelUpAlert', {
              level: levelUpBanner,
              defaultValue: '¡Subida de Nivel! La Party alcanzó el Nivel {{level}}.',
            })}
          </span>
          <button
            type="button"
            className="btn btn-xs btn-secondary"
            onClick={() => setLevelUpBanner(null)}
          >
            ✕
          </button>
        </div>
      )}

      {isExpanded && (
        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.6rem' }}>
          {isDm && (
            <form
              onSubmit={handleAwardXp}
              style={{ display: 'flex', flexWrap: 'wrap', gap: '0.45rem', alignItems: 'center' }}
            >
              <input
                id="award-xp-input"
                type="number"
                min={1}
                max={355000}
                value={xpInput}
                onChange={(e) => setXpInput(e.target.value)}
                aria-label={t('liveCombat.awardXpAmountLabel', 'XP a otorgar')}
                style={{
                  width: '90px',
                  padding: '0.2rem 0.45rem',
                  borderRadius: '6px',
                  background: 'rgba(30, 41, 59, 0.9)',
                  color: 'var(--text-primary)',
                  border: '1px solid rgba(255,255,255,0.18)',
                  fontSize: '0.78rem',
                }}
              />
              <input
                id="award-xp-reason-input"
                type="text"
                value={reasonInput}
                onChange={(e) => setReasonInput(e.target.value)}
                placeholder={t('liveCombat.awardXpReasonPlaceholder', 'Motivo (ej. Emboscada Goblin)')}
                style={{
                  flex: '1 1 150px',
                  minWidth: 0,
                  padding: '0.2rem 0.5rem',
                  borderRadius: '6px',
                  background: 'rgba(30, 41, 59, 0.9)',
                  color: 'var(--text-primary)',
                  border: '1px solid rgba(255,255,255,0.18)',
                  fontSize: '0.78rem',
                }}
              />
              <button type="submit" id="award-xp-btn" className="btn btn-xs btn-primary">
                + {t('liveCombat.awardXpBtn', 'Otorgar XP')}
              </button>
              {state.totalXp > 0 && (
                <button
                  type="button"
                  id="reset-xp-btn"
                  className="btn btn-xs btn-secondary"
                  onClick={handleResetXp}
                >
                  ↺ {t('liveCombat.resetXpBtn', 'Reiniciar')}
                </button>
              )}
            </form>
          )}

          {state.history.length > 0 && (
            <ul
              style={{
                margin: 0,
                paddingLeft: '1.1rem',
                fontSize: '0.76rem',
                color: '#cbd5e1',
                maxHeight: '110px',
                overflowY: 'auto',
              }}
            >
              {state.history.map((h) => (
                <li key={h.id}>
                  <strong>+{h.amount.toLocaleString()} XP</strong> — {h.reason}{' '}
                  <span style={{ color: '#64748b' }}>({h.timestamp})</span>
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </section>
  );
};
