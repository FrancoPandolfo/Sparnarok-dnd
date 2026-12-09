import React, { useState } from 'react';
import { useTranslation } from 'react-i18next';

export type LiveCombatLogType = 'damage' | 'heal' | 'condition' | 'turn' | 'info';

export interface LiveCombatLogEntry {
  id: string;
  timestamp: string;
  round: number;
  type: LiveCombatLogType;
  message: string;
}

export function formatLiveCombatLogMarkdown(
  entries: readonly LiveCombatLogEntry[],
  partyName: string
): string {
  const lines = [
    `# Registro de Combate en Vivo — ${partyName}`,
    '',
    `Total de eventos: ${entries.length}`,
    '',
    ...entries.map((e) => `- **[${e.timestamp}] (Ronda ${e.round})** ${e.message}`),
    '',
  ];
  return lines.join('\n');
}

export interface LiveCombatLogPanelProps {
  entries: LiveCombatLogEntry[];
  partyName: string;
  onClearLog: () => void;
}

const TYPE_ICONS: Record<LiveCombatLogType, string> = {
  damage: '💥',
  heal: '💚',
  condition: '⚡',
  turn: '⏭️',
  info: '📜',
};

export const LiveCombatLogPanel: React.FC<LiveCombatLogPanelProps> = ({
  entries,
  partyName,
  onClearLog,
}) => {
  const { t } = useTranslation();
  const [isExpanded, setIsExpanded] = useState(true);

  const handleExportMarkdown = () => {
    const md = formatLiveCombatLogMarkdown(entries, partyName);
    const blob = new Blob([md], { type: 'text/markdown;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `sparnarok-combat-log-${partyName.toLowerCase().replace(/[^a-z0-9]+/g, '-')}.md`;
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <section
      id="live-combat-log-panel"
      data-testid="live-combat-log-panel"
      style={{
        marginTop: '1rem',
        padding: '0.85rem 1rem',
        borderRadius: '10px',
        background: 'rgba(15, 23, 42, 0.7)',
        border: '1px solid rgba(255, 255, 255, 0.12)',
      }}
    >
      <div
        style={{
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'center',
          flexWrap: 'wrap',
          gap: '0.5rem',
        }}
      >
        <button
          type="button"
          className="btn btn-xs btn-secondary"
          onClick={() => setIsExpanded((prev) => !prev)}
          style={{ fontWeight: 600, fontSize: '0.82rem' }}
        >
          {isExpanded ? '▼' : '▶'} 📜 {t('liveCombat.logTitle', 'Registro de Combate')} ({entries.length})
        </button>

        <div style={{ display: 'flex', gap: '0.4rem' }}>
          <button
            type="button"
            className="btn btn-xs btn-secondary"
            onClick={handleExportMarkdown}
            disabled={entries.length === 0}
            style={{ fontSize: '0.75rem' }}
          >
            ⬇ {t('liveCombat.logExportMd', 'Exportar Markdown')}
          </button>
          <button
            type="button"
            className="btn btn-xs btn-secondary"
            onClick={onClearLog}
            disabled={entries.length === 0}
            style={{ fontSize: '0.75rem' }}
          >
            {t('liveCombat.logClear', 'Limpiar')}
          </button>
        </div>
      </div>

      {isExpanded && (
        <div
          style={{
            marginTop: '0.65rem',
            maxHeight: '180px',
            overflowY: 'auto',
            display: 'flex',
            flexDirection: 'column',
            gap: '0.3rem',
            fontSize: '0.8rem',
          }}
        >
          {entries.length === 0 ? (
            <span style={{ color: '#94a3b8' }}>
              {t('liveCombat.logEmpty', 'Aún no hay eventos registrados en este combate.')}
            </span>
          ) : (
            entries.map((entry) => (
              <div
                key={entry.id}
                style={{
                  display: 'flex',
                  gap: '0.45rem',
                  alignItems: 'baseline',
                  color: '#e2e8f0',
                  borderBottom: '1px solid rgba(255, 255, 255, 0.05)',
                  paddingBottom: '0.2rem',
                }}
              >
                <span style={{ color: '#94a3b8', fontSize: '0.74rem', whiteSpace: 'nowrap', flexShrink: 0 }}>
                  [{entry.timestamp}] R{entry.round}
                </span>
                <span style={{ flexShrink: 0 }}>{TYPE_ICONS[entry.type]}</span>
                <span style={{ minWidth: 0, overflowWrap: 'anywhere' }}>{entry.message}</span>
              </div>
            ))
          )}
        </div>
      )}
    </section>
  );
};
