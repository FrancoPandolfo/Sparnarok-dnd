import React, { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';

export type ToastType = 'success' | 'error' | 'warning' | 'info';

export interface ToastInput {
  type: ToastType;
  message: string;
  title?: string;
  correlationId?: string;
  durationMs?: number;
}

export interface ToastItem extends ToastInput {
  id: string;
}

export interface ToastContextType {
  toasts: ToastItem[];
  showToast: (toast: ToastInput) => string;
  dismissToast: (id: string) => void;
}

const noopShowToast = () => '';
const noopDismissToast = () => {};

const defaultToastContext: ToastContextType = {
  toasts: [],
  showToast: noopShowToast,
  dismissToast: noopDismissToast,
};

export const ToastContext = createContext<ToastContextType>(defaultToastContext);

export const ToastProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const { t } = useTranslation();
  const [toasts, setToasts] = useState<ToastItem[]>([]);
  const timersRef = useRef<Map<string, number>>(new Map());

  const dismissToast = useCallback((id: string) => {
    const timerId = timersRef.current.get(id);
    if (timerId !== undefined) {
      window.clearTimeout(timerId);
      timersRef.current.delete(id);
    }
    setToasts((prev) => prev.filter((item) => item.id !== id));
  }, []);

  const showToast = useCallback(
    (toast: ToastInput): string => {
      const id = `toast-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
      const item: ToastItem = { ...toast, id };
      setToasts((prev) => [...prev.slice(-4), item]);

      const duration = toast.durationMs ?? (toast.type === 'error' ? 8000 : 5000);
      if (duration > 0 && typeof window !== 'undefined') {
        const timerId = window.setTimeout(() => {
          timersRef.current.delete(id);
          setToasts((prev) => prev.filter((t) => t.id !== id));
        }, duration);
        timersRef.current.set(id, timerId);
      }

      return id;
    },
    []
  );

  useEffect(() => {
    const timers = timersRef.current;
    return () => {
      timers.forEach((timerId) => window.clearTimeout(timerId));
      timers.clear();
    };
  }, []);

  return (
    <ToastContext.Provider value={{ toasts, showToast, dismissToast }}>
      {children}
      {toasts.length > 0 && (
        <div
          id="toast-container"
          data-testid="toast-container"
          className="toast-container"
          role="region"
          aria-live="polite"
          aria-label={t('common.notifications', 'Notificaciones')}
        >
          {toasts.map((toast) => (
            <div
              key={toast.id}
              data-testid={`toast-${toast.type}`}
              className={`toast-item toast-${toast.type} fade-in`}
              role={toast.type === 'error' ? 'alert' : 'status'}
            >
              <div className="toast-body">
                {toast.title && <strong className="toast-title">{toast.title}</strong>}
                <p className="toast-message">{toast.message}</p>
                {toast.correlationId && (
                  <span className="toast-correlation-id">
                    {t('errors.correlationIdLabel', 'ID de diagnóstico')}: {toast.correlationId}
                  </span>
                )}
              </div>
              <button
                type="button"
                className="toast-close-btn"
                onClick={() => dismissToast(toast.id)}
                aria-label={t('common.dismissNotification', 'Cerrar notificación')}
              >
                ✕
              </button>
            </div>
          ))}
        </div>
      )}
    </ToastContext.Provider>
  );
};

export function useToast(): ToastContextType {
  return useContext(ToastContext);
}
