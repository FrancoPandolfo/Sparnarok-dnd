import React, { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';

type ServerHealthState = 'checking' | 'healthy' | 'degraded' | 'offline';

/**
 * Indicador discreto del estado de conectividad con la API de Sparnarok (`GET /api/v1/health`).
 */
export const ServerStatusBadge: React.FC = () => {
  const { t } = useTranslation();
  const [status, setStatus] = useState<ServerHealthState>('checking');

  useEffect(() => {
    const controller = new AbortController();
    fetch('/api/v1/health', { signal: controller.signal })
      .then((res) => {
        if (res.ok) {
          setStatus('healthy');
        } else if (res.status === 503) {
          setStatus('degraded');
        } else {
          setStatus('offline');
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) {
          setStatus('offline');
        }
      });

    return () => controller.abort();
  }, []);

  const config: Record<ServerHealthState, { dot: string; color: string; label: string }> = {
    checking: {
      dot: '⚪',
      color: '#94a3b8',
      label: t('app.serverStatus.checking', 'Comprobando API...'),
    },
    healthy: {
      dot: '🟢',
      color: '#4ade80',
      label: t('app.serverStatus.healthy', 'API Online'),
    },
    degraded: {
      dot: '🟡',
      color: '#facc15',
      label: t('app.serverStatus.degraded', 'API Degradada'),
    },
    offline: {
      dot: '🟠',
      color: '#fb923c',
      label: t('app.serverStatus.offline', 'Modo Offline / Local'),
    },
  };

  const current = config[status];

  return (
    <span
      id="server-status-badge"
      data-testid="server-status-badge"
      data-status={status}
      style={{
        display: 'inline-flex',
        alignItems: 'center',
        gap: '0.35rem',
        fontSize: '0.76rem',
        color: current.color,
        padding: '0.18rem 0.55rem',
        borderRadius: '999px',
        background: 'rgba(15, 23, 42, 0.55)',
        border: '1px solid rgba(255, 255, 255, 0.12)',
      }}
    >
      <span>{current.dot}</span>
      <span>{current.label}</span>
    </span>
  );
};
