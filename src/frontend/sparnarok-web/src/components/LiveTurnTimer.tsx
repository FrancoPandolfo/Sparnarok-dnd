import React, { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';

export interface LiveTurnTimerProps {
  defaultDurationSeconds?: number;
  turnKey?: string;
}

const PRESET_DURATIONS = [30, 60, 90, 120] as const;

function formatSeconds(totalSeconds: number): string {
  const safe = Math.max(0, totalSeconds);
  const mins = Math.floor(safe / 60);
  const secs = safe % 60;
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`;
}

export const LiveTurnTimer: React.FC<LiveTurnTimerProps> = ({
  defaultDurationSeconds = 60,
  turnKey,
}) => {
  const { t } = useTranslation();
  const [durationSeconds, setDurationSeconds] = useState<number>(defaultDurationSeconds);
  const [remainingSeconds, setRemainingSeconds] = useState<number>(defaultDurationSeconds);
  const [isRunning, setIsRunning] = useState<boolean>(false);
  const prevTurnKeyRef = useRef<string | undefined>(turnKey);

  // Reiniciar el conteo cuando cambia de turno/ronda conservando la duración elegida por el DM
  useEffect(() => {
    if (prevTurnKeyRef.current !== turnKey) {
      prevTurnKeyRef.current = turnKey;
      setRemainingSeconds(durationSeconds);
      setIsRunning(false);
    }
  }, [turnKey, durationSeconds]);

  // Intervalo estable de 1s que solo depende de isRunning (sin recrearse cada segundo)
  useEffect(() => {
    if (!isRunning) return;

    const timerId = window.setInterval(() => {
      setRemainingSeconds((prev) => (prev <= 1 ? 0 : prev - 1));
    }, 1000);

    return () => window.clearInterval(timerId);
  }, [isRunning]);

  useEffect(() => {
    if (isRunning && remainingSeconds === 0) {
      setIsRunning(false);
    }
  }, [isRunning, remainingSeconds]);

  useEffect(() => {
    const handleToggleEvent = () => {
      setRemainingSeconds((prev) => (prev === 0 ? durationSeconds : prev));
      setIsRunning((prev) => !prev);
    };
    window.addEventListener('sparnarok:toggle-turn-timer', handleToggleEvent);
    return () => window.removeEventListener('sparnarok:toggle-turn-timer', handleToggleEvent);
  }, [durationSeconds]);

  const handleSelectDuration = (nextDuration: number) => {
    setDurationSeconds(nextDuration);
    setRemainingSeconds(nextDuration);
    setIsRunning(false);
  };

  const handleReset = () => {
    setRemainingSeconds(durationSeconds);
    setIsRunning(false);
  };

  const isExpired = remainingSeconds === 0;
  const isUrgent = remainingSeconds > 0 && remainingSeconds <= 10;
  const isWarning = remainingSeconds > 10 && remainingSeconds <= 20;

  const accentColor = isExpired
    ? '#f87171'
    : isUrgent
    ? '#fb923c'
    : isWarning
    ? '#facc15'
    : '#4ade80';

  return (
    <div
      id="live-turn-timer"
      data-testid="live-turn-timer"
      style={{
        display: 'inline-flex',
        flexWrap: 'wrap',
        alignItems: 'center',
        gap: '0.45rem',
        padding: '0.35rem 0.65rem',
        borderRadius: '8px',
        background: 'var(--bg-panel)',
        border: `1px solid ${accentColor}`,
        fontSize: '0.82rem',
        maxWidth: '100%',
      }}
    >
      <span style={{ fontWeight: 700, color: accentColor, fontVariantNumeric: 'tabular-nums' }}>
        ⏳ {formatSeconds(remainingSeconds)}
      </span>

      {isExpired && (
        <span style={{ color: '#fca5a5', fontWeight: 600 }}>
          {t('liveCombat.turnTimerExpired', '¡Tiempo agotado!')}
        </span>
      )}

      <button
        type="button"
        className="btn btn-xs btn-secondary"
        onClick={() => {
          if (isExpired) {
            setRemainingSeconds(durationSeconds);
            setIsRunning(true);
          } else {
            setIsRunning((prev) => !prev);
          }
        }}
        aria-label={
          isRunning
            ? t('liveCombat.turnTimerPause', 'Pausar temporizador')
            : t('liveCombat.turnTimerStart', 'Iniciar temporizador')
        }
        style={{ padding: '0.1rem 0.45rem', fontSize: '0.75rem' }}
      >
        {isRunning ? '⏸' : '▶'}
      </button>

      <button
        type="button"
        className="btn btn-xs btn-secondary"
        onClick={handleReset}
        aria-label={t('liveCombat.turnTimerReset', 'Reiniciar temporizador')}
        style={{ padding: '0.1rem 0.45rem', fontSize: '0.75rem' }}
      >
        ↺
      </button>

      <select
        aria-label={t('liveCombat.turnTimerDuration', 'Duración del turno')}
        value={durationSeconds}
        onChange={(e) => handleSelectDuration(Number(e.target.value))}
        style={{
          background: 'rgba(30, 41, 59, 0.9)',
          color: '#e2e8f0',
          border: '1px solid rgba(255, 255, 255, 0.18)',
          borderRadius: '6px',
          padding: '0.1rem 0.3rem',
          fontSize: '0.74rem',
        }}
      >
        {PRESET_DURATIONS.map((sec) => (
          <option key={sec} value={sec}>
            {sec}s
          </option>
        ))}
      </select>
    </div>
  );
};
