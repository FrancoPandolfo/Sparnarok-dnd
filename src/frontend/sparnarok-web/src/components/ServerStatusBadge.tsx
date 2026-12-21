import React, { useEffect, useState, useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { API_BASE_URL } from '../services/apiClient';

type ServerHealthState = 'checking' | 'healthy' | 'degraded' | 'offline';

/**
 * Indicador discreto del estado de conectividad con la API de Sparnarok (`GET /api/v1/health`).
 */
export const ServerStatusBadge: React.FC = () => {
  const { t } = useTranslation();
  const [status, setStatus] = useState<ServerHealthState>('checking');

  const checkHealth = useCallback((signal?: AbortSignal) => {
    const timeoutController = new AbortController();
    const onExternalAbort = () => timeoutController.abort();
    if (signal) {
      if (signal.aborted) {
        timeoutController.abort();
      } else {
        signal.addEventListener('abort', onExternalAbort, { once: true });
      }
    }
    const timer = window.setTimeout(() => timeoutController.abort(), 8000);

    fetch(`${API_BASE_URL}/health`, { signal: timeoutController.signal })
      .then((res) => {
        if (signal?.aborted) return;
        if (res.ok) {
          setStatus('healthy');
        } else if (res.status === 503) {
          setStatus('degraded');
        } else {
          setStatus('offline');
        }
      })
      .catch(() => {
        if (!signal?.aborted) {
          setStatus('offline');
        }
      })
      .finally(() => {
        window.clearTimeout(timer);
        signal?.removeEventListener('abort', onExternalAbort);
      });
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    checkHealth(controller.signal);

    const handleOnline = () => checkHealth(controller.signal);
    const handleOffline = () => setStatus('offline');

    window.addEventListener('online', handleOnline);
    window.addEventListener('offline', handleOffline);

    return () => {
      controller.abort();
      window.removeEventListener('online', handleOnline);
      window.removeEventListener('offline', handleOffline);
    };
  }, [checkHealth]);

  const config: Record<ServerHealthState, { dot: string; color: string; label: string }> = {
    checking: {
      dot: '⚪',
      color: 'var(--text-muted)',
      label: t('app.serverStatus.checking', 'Comprobando API...'),
    },
    healthy: {
      dot: '🟢',
      color: '#16a34a',
      label: t('app.serverStatus.healthy', 'API Online'),
    },
    degraded: {
      dot: '🟡',
      color: '#ca8a04',
      label: t('app.serverStatus.degraded', 'API Degradada'),
    },
    offline: {
      dot: '🟠',
      color: '#ea580c',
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
        background: 'var(--bg-panel)',
        border: '1px solid var(--border-subtle)',
      }}
    >
      <span>{current.dot}</span>
      <span>{current.label}</span>
    </span>
  );
};
