import React, { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  advanceCampaignTime,
  formatClockTime,
  getTimeOfDaySegment,
  loadCampaignClockState,
  rollRandomWeather,
  saveCampaignClockState,
  WEATHER_ICONS,
  WEATHER_OPTIONS,
  type CampaignClockState,
  type CampaignWeather,
} from '../utils/campaignClock';

export interface CampaignClockPanelProps {
  partyId: string;
  isDm: boolean;
}

const SEGMENT_ICONS = {
  dawn: '🌅',
  morning: '☀️',
  afternoon: '🌤️',
  evening: '🌇',
  night: '🌙',
} as const;

/**
 * Panel colapsable para el Reloj de Campaña (Día, Hora, Momento del Día y Clima).
 * Persiste automáticamente por Party en localStorage.
 */
export const CampaignClockPanel: React.FC<CampaignClockPanelProps> = ({ partyId, isDm }) => {
  const { t } = useTranslation();
  const [isExpanded, setIsExpanded] = useState<boolean>(false);
  const [state, setState] = useState<CampaignClockState>(() => loadCampaignClockState(partyId));

  useEffect(() => {
    setState(loadCampaignClockState(partyId));
  }, [partyId]);

  const updateState = (next: CampaignClockState) => {
    setState(next);
    saveCampaignClockState(partyId, next);
  };

  const segment = getTimeOfDaySegment(state.hour);

  return (
    <section
      id="campaign-clock-panel"
      data-testid="campaign-clock-panel"
      style={{
        marginTop: '0.9rem',
        padding: '0.75rem 1rem',
        borderRadius: '10px',
        background: 'var(--bg-panel)',
        border: '1px solid rgba(251, 146, 60, 0.28)',
        display: 'flex',
        flexDirection: 'column',
        gap: '0.6rem',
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
          id="toggle-campaign-clock-btn"
          className="btn btn-xs btn-secondary"
          onClick={() => setIsExpanded((prev) => !prev)}
          style={{ fontWeight: 600, fontSize: '0.82rem' }}
        >
          {isExpanded ? '▼' : '▶'} {SEGMENT_ICONS[segment]}{' '}
          {t('liveCombat.clockDayLabel', { day: state.day, defaultValue: 'Día {{day}}' })} •{' '}
          {formatClockTime(state.hour, state.minute)} • {WEATHER_ICONS[state.weather]}{' '}
          {t(`liveCombat.weather.${state.weather}`, state.weather)}
        </button>

        {isExpanded && isDm && (
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.35rem', alignItems: 'center' }}>
            <button
              type="button"
              id="clock-plus-10m-btn"
              className="btn btn-xs btn-secondary"
              onClick={() => updateState(advanceCampaignTime(state, 10))}
            >
              +10m
            </button>
            <button
              type="button"
              id="clock-plus-1h-btn"
              className="btn btn-xs btn-secondary"
              onClick={() => updateState(advanceCampaignTime(state, 60))}
            >
              +1h
            </button>
            <button
              type="button"
              id="clock-plus-8h-btn"
              className="btn btn-xs btn-secondary"
              onClick={() => updateState(advanceCampaignTime(state, 480))}
            >
              +8h
            </button>
            <select
              id="clock-weather-select"
              aria-label={t('liveCombat.clockWeatherLabel', 'Clima')}
              value={state.weather}
              onChange={(e) => updateState({ ...state, weather: e.target.value as CampaignWeather })}
              style={{
                padding: '0.15rem 0.4rem',
                borderRadius: '6px',
                background: 'rgba(30, 41, 59, 0.9)',
                color: 'var(--text-primary)',
                border: '1px solid rgba(255,255,255,0.18)',
                fontSize: '0.76rem',
              }}
            >
              {WEATHER_OPTIONS.map((w) => (
                <option key={w} value={w}>
                  {WEATHER_ICONS[w]} {t(`liveCombat.weather.${w}`, w)}
                </option>
              ))}
            </select>
            <button
              type="button"
              id="clock-roll-weather-btn"
              className="btn btn-xs btn-secondary"
              onClick={() => updateState({ ...state, weather: rollRandomWeather() })}
            >
              🎲 {t('liveCombat.clockRollWeatherBtn', 'Clima')}
            </button>
          </div>
        )}
      </div>
    </section>
  );
};
