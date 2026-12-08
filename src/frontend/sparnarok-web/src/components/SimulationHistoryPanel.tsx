import React from 'react';
import { useTranslation } from 'react-i18next';
import type { MontecarloResultDto } from '../types/dnd';

export interface SimulationHistoryEntry {
  id: string;
  timestamp: string;
  label: string;
  result: MontecarloResultDto;
}

export interface SimulationHistoryPanelProps {
  entries: SimulationHistoryEntry[];
  activeResult: MontecarloResultDto | null;
  onSelectEntry: (entry: SimulationHistoryEntry) => void;
  onClearHistory: () => void;
}

export const SimulationHistoryPanel: React.FC<SimulationHistoryPanelProps> = ({
  entries,
  activeResult,
  onSelectEntry,
  onClearHistory,
}) => {
  const { t } = useTranslation();

  if (entries.length === 0) return null;

  return (
    <section
      id="simulation-history-panel"
      data-testid="simulation-history-panel"
      style={{
        marginTop: '1.25rem',
        padding: '1rem',
        borderRadius: '12px',
        background: 'rgba(15, 23, 42, 0.72)',
        border: '1px solid rgba(255, 255, 255, 0.12)',
      }}
    >
      <div
        style={{
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'center',
          marginBottom: '0.75rem',
          gap: '0.5rem',
        }}
      >
        <h4 style={{ margin: 0, fontSize: '0.95rem', color: '#e2e8f0' }}>
          📊 {t('simulator.historyTitle', 'Historial de Simulaciones (Sesión)')} ({entries.length})
        </h4>
        <button
          type="button"
          className="btn btn-xs btn-secondary"
          onClick={onClearHistory}
          style={{ fontSize: '0.75rem' }}
        >
          {t('simulator.historyClear', 'Limpiar historial')}
        </button>
      </div>

      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.82rem' }}>
          <thead>
            <tr style={{ borderBottom: '1px solid rgba(255,255,255,0.12)', color: '#94a3b8', textAlign: 'left' }}>
              <th style={{ padding: '0.4rem 0.5rem' }}>{t('simulator.historyColTime', 'Hora')}</th>
              <th style={{ padding: '0.4rem 0.5rem' }}>{t('simulator.historyColMatchup', 'Encuentro')}</th>
              <th style={{ padding: '0.4rem 0.5rem' }}>{t('simulator.historyColWinRate', 'Win Rate Party')}</th>
              <th style={{ padding: '0.4rem 0.5rem' }}>{t('simulator.historyColRounds', 'Rondas')}</th>
              <th style={{ padding: '0.4rem 0.5rem' }}>{t('simulator.historyColDpr', 'DPR A / B')}</th>
              <th style={{ padding: '0.4rem 0.5rem' }} />
            </tr>
          </thead>
          <tbody>
            {entries.map((entry) => {
              const isSelected = activeResult === entry.result;
              return (
                <tr
                  key={entry.id}
                  style={{
                    borderBottom: '1px solid rgba(255,255,255,0.06)',
                    background: isSelected ? 'rgba(59, 130, 246, 0.14)' : 'transparent',
                  }}
                >
                  <td style={{ padding: '0.4rem 0.5rem', color: '#94a3b8', whiteSpace: 'nowrap' }}>
                    {entry.timestamp}
                  </td>
                  <td style={{ padding: '0.4rem 0.5rem', fontWeight: 600, color: '#f1f5f9' }}>
                    {entry.label}
                  </td>
                  <td style={{ padding: '0.4rem 0.5rem', color: '#4ade80', fontWeight: 600 }}>
                    {entry.result.combatantAWinRate.toFixed(1)}%
                  </td>
                  <td style={{ padding: '0.4rem 0.5rem', color: '#cbd5e1' }}>
                    {entry.result.averageRounds.toFixed(1)}
                  </td>
                  <td style={{ padding: '0.4rem 0.5rem', color: '#cbd5e1' }}>
                    {entry.result.combatantAAverageDpr.toFixed(1)} / {entry.result.combatantBAverageDpr.toFixed(1)}
                  </td>
                  <td style={{ padding: '0.4rem 0.5rem', textAlign: 'right' }}>
                    <button
                      type="button"
                      className="btn btn-xs btn-secondary"
                      onClick={() => onSelectEntry(entry)}
                      disabled={isSelected}
                      style={{ fontSize: '0.74rem' }}
                    >
                      {isSelected
                        ? t('simulator.historyActive', 'Activo')
                        : t('simulator.historyInspect', 'Ver')}
                    </button>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </section>
  );
};
