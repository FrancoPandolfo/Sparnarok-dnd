import React from 'react';
import { useTranslation } from 'react-i18next';
import {
  computeLiveCombatAnalytics,
  type LiveCombatantView,
} from '../utils/liveCombatAnalytics';

export interface LiveCombatAnalyticsPanelProps {
  combatants: LiveCombatantView[];
  currentRound: number;
  isDm: boolean;
}

/**
 * Panel compacto de analítica de combate en tiempo real (Fase 4).
 * Respeta la proyección asimétrica: nunca expone HP exacto de enemigos ni monstruos ocultos a jugadores.
 */
export const LiveCombatAnalyticsPanel: React.FC<LiveCombatAnalyticsPanelProps> = ({
  combatants,
  currentRound,
  isDm,
}) => {
  const { t } = useTranslation();
  const stats = computeLiveCombatAnalytics(combatants, isDm);

  return (
    <section
      id="live-combat-analytics-panel"
      aria-label={t('liveCombat.analyticsTitle', 'Analítica en Tiempo Real')}
      style={{
        display: 'grid',
        gridTemplateColumns: 'repeat(auto-fit, minmax(150px, 1fr))',
        gap: '0.6rem',
        margin: '0.75rem 0',
        padding: '0.75rem',
        borderRadius: '8px',
        background: 'rgba(20, 24, 38, 0.72)',
        border: '1px solid rgba(212, 175, 55, 0.25)',
      }}
    >
      <div className="analytics-kpi-card">
        <div style={{ fontSize: '0.72rem', opacity: 0.75 }}>
          🛡️ {t('liveCombat.analyticsPartyStatus', 'Party Activa')}
        </div>
        <div style={{ fontSize: '1rem', fontWeight: 700, color: '#4ade80' }}>
          {stats.heroesAlive}/{stats.heroesTotal} ({stats.heroSurvivalRate}%)
        </div>
        {stats.heroHpMax > 0 && (
          <div style={{ fontSize: '0.75rem', opacity: 0.8 }}>
            HP: {stats.heroHpCurrent}/{stats.heroHpMax} ({stats.heroHpPercent}%)
          </div>
        )}
      </div>

      <div className="analytics-kpi-card">
        <div style={{ fontSize: '0.72rem', opacity: 0.75 }}>
          🐉 {t('liveCombat.analyticsEnemyStatus', 'Enemigos Activos')}
        </div>
        <div style={{ fontSize: '1rem', fontWeight: 700, color: '#f87171' }}>
          {stats.enemiesAlive}/{stats.enemiesTotal}
        </div>
        <div style={{ fontSize: '0.75rem', opacity: 0.8 }}>
          🩸 {stats.enemiesBloodied} &bull; 💀 {stats.enemiesDown}
          {isDm && stats.hiddenEnemiesCount > 0 && ` • 👁️‍🗨️ ${stats.hiddenEnemiesCount}`}
        </div>
      </div>

      {isDm && stats.enemyHpMax !== null && stats.enemyHpMax > 0 && (
        <div className="analytics-kpi-card">
          <div style={{ fontSize: '0.72rem', opacity: 0.75 }}>
            ❤️ {t('liveCombat.analyticsEnemyPool', 'Pool HP Enemigo')}
          </div>
          <div style={{ fontSize: '1rem', fontWeight: 700, color: '#fbbf24' }}>
            {stats.enemyHpCurrent}/{stats.enemyHpMax} ({stats.enemyHpPercent}%)
          </div>
        </div>
      )}

      <div className="analytics-kpi-card">
        <div style={{ fontSize: '0.72rem', opacity: 0.75 }}>
          ⏱️ {t('liveCombat.analyticsRound', 'Ronda Actual')}
        </div>
        <div style={{ fontSize: '1rem', fontWeight: 700 }}>
          #{currentRound}
        </div>
        <div style={{ fontSize: '0.75rem', opacity: 0.8 }}>
          {stats.totalCombatants} {t('liveCombat.analyticsCombatants', 'combatientes')}
        </div>
      </div>
    </section>
  );
};
