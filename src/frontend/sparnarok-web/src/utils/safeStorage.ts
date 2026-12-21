/**
 * Wrappers seguros para localStorage que toleran QuotaExceededError, SecurityError
 * o navegación privada restringida sin provocar crashes en la interfaz.
 */

export const STORAGE_ERROR_EVENT = 'sparnarok:storage-error';

export interface StorageWriteResult {
  ok: boolean;
  quotaExceeded: boolean;
}

function isQuotaExceededError(err: unknown): boolean {
  if (!err || typeof err !== 'object') return false;
  const e = err as { name?: string; code?: number };
  return (
    e.name === 'QuotaExceededError' ||
    e.name === 'NS_ERROR_DOM_QUOTA_REACHED' ||
    e.code === 22 ||
    e.code === 1014
  );
}

let lastQuotaEventTimestamp = 0;

function emitStorageQuotaEvent(): void {
  if (typeof window === 'undefined') return;
  const now = Date.now();
  // Deduplicar notificaciones rápidas dentro de una ventana de 5 segundos
  if (now - lastQuotaEventTimestamp < 5000) return;
  lastQuotaEventTimestamp = now;
  try {
    window.dispatchEvent(new CustomEvent(STORAGE_ERROR_EVENT, { detail: { quotaExceeded: true } }));
  } catch {
    // Entornos sin soporte CustomEvent
  }
}

export function safeLocalStorageGet(key: string): string | null {
  if (typeof window === 'undefined') return null;
  try {
    return window.localStorage.getItem(key);
  } catch {
    return null;
  }
}

export function safeLocalStorageSet(key: string, value: string): StorageWriteResult {
  if (typeof window === 'undefined') {
    return { ok: false, quotaExceeded: false };
  }
  try {
    window.localStorage.setItem(key, value);
    return { ok: true, quotaExceeded: false };
  } catch (err) {
    const quotaExceeded = isQuotaExceededError(err);
    if (quotaExceeded) {
      emitStorageQuotaEvent();
    }
    return { ok: false, quotaExceeded };
  }
}

export function safeLocalStorageRemove(key: string): boolean {
  if (typeof window === 'undefined') return false;
  try {
    window.localStorage.removeItem(key);
    return true;
  } catch {
    return false;
  }
}

export function resetStorageErrorThrottleForTests(): void {
  lastQuotaEventTimestamp = 0;
}
