import { ApiHttpError } from '../services/apiClient';

export type TranslateFn = (key: string, defaultValue: string) => string;

export interface ResolvedUiError {
  message: string;
  correlationId?: string;
  status?: number;
  errorCode?: string;
}

const HUB_EXCEPTION_PREFIX_REGEX = /^.*HubException:\s*/i;
const STRUCTURED_CODE_REGEX = /^\[([A-Z0-9_]+)\]\s*(.*)$/s;

/**
 * Extrae un código estructurado `[CODE]` y un mensaje limpio de errores de SignalR HubException.
 */
export function parseHubError(err: unknown): { code?: string; message?: string } {
  if (!(err instanceof Error) || !err.message) return {};
  const cleaned = err.message.replace(HUB_EXCEPTION_PREFIX_REGEX, '').trim();
  const match = cleaned.match(STRUCTURED_CODE_REGEX);
  if (match) {
    return { code: match[1], message: match[2].trim() || undefined };
  }
  return { message: cleaned || undefined };
}

/**
 * Determina si un error proveniente de SignalR es un rechazo explícito del servidor (HubException)
 * que NO debe degradarse silenciosamente a fallback local.
 */
export function isServerHubException(err: unknown): boolean {
  if (!(err instanceof Error) || !err.message) return false;
  if (/HubException/i.test(err.message)) return true;
  return STRUCTURED_CODE_REGEX.test(err.message.trim());
}

/**
 * Resuelve cualquier error HTTP, de SignalR, de timeout o de red en un mensaje localizado
 * listo para mostrar en Toasts o alertas inline, preservando el correlationId cuando exista.
 */
export function getLocalizedErrorMessage(
  err: unknown,
  t: TranslateFn,
  fallbackKey = 'errors.actionFailed'
): ResolvedUiError {
  if (err instanceof ApiHttpError) {
    const codeKeyMap: Record<string, string> = {
      REQUEST_TIMEOUT: 'errors.requestTimeout',
      GATEWAY_TIMEOUT: 'errors.requestTimeout',
      FORBIDDEN: 'errors.forbidden',
      NOT_FOUND: 'errors.notFound',
      CONCURRENCY_CONFLICT: 'errors.conflict',
      DUPLICATE_CONFLICT: 'errors.conflict',
      UPSTREAM_UNAVAILABLE: 'errors.upstreamUnavailable',
      UPSTREAM_TIMEOUT: 'errors.upstreamUnavailable',
      INTERNAL_ERROR: 'errors.serverError',
    };

    if (err.errorCode === 'REQUEST_TIMEOUT' || err.status === 408 || err.status === 504) {
      return {
        message: t('errors.requestTimeout', 'La solicitud tardó demasiado en responder. Intenta nuevamente.'),
        correlationId: err.correlationId,
        status: err.status,
        errorCode: err.errorCode,
      };
    }

    if (err.status === 401) {
      return {
        message: err.message || t('errors.sessionExpired', 'Tu sesión expiró. Inicia sesión nuevamente para continuar.'),
        correlationId: err.correlationId,
        status: err.status,
        errorCode: err.errorCode,
      };
    }

    // Si el servidor devolvió un mensaje específico (ya localizado según Accept-Language), priorizarlo
    const hasSpecificServerMessage =
      Boolean(err.message?.trim()) && !/\(HTTP \d{3}\)$/.test(err.message.trim());

    if (hasSpecificServerMessage) {
      return {
        message: err.message,
        correlationId: err.correlationId,
        status: err.status,
        errorCode: err.errorCode,
      };
    }

    if (err.errorCode && codeKeyMap[err.errorCode]) {
      return {
        message: t(codeKeyMap[err.errorCode], err.message),
        correlationId: err.correlationId,
        status: err.status,
        errorCode: err.errorCode,
      };
    }

    if (err.status === 403) {
      return { message: t('errors.forbidden', err.message), correlationId: err.correlationId, status: err.status };
    }
    if (err.status === 404) {
      return { message: t('errors.notFound', err.message), correlationId: err.correlationId, status: err.status };
    }
    if (err.status === 409) {
      return { message: t('errors.conflict', err.message), correlationId: err.correlationId, status: err.status };
    }
    if (err.status === 502 || err.status === 503) {
      return { message: t('errors.upstreamUnavailable', err.message), correlationId: err.correlationId, status: err.status };
    }
    if (err.status >= 500) {
      return { message: t('errors.serverError', err.message), correlationId: err.correlationId, status: err.status };
    }

    return {
      message: err.message || t(fallbackKey, 'No se pudo completar la operación.'),
      correlationId: err.correlationId,
      status: err.status,
      errorCode: err.errorCode,
    };
  }

  if (err instanceof TypeError) {
    return {
      message: t('errors.networkError', 'Error de red al comunicarse con el servidor.'),
    };
  }

  if (err instanceof Error) {
    const hubParsed = parseHubError(err);
    if (hubParsed.code) {
      const hubFallbackByCode: Record<string, string> = {
        FORBIDDEN: t('errors.forbidden', 'No tienes permisos para realizar esta acción.'),
        NOT_FOUND: t('errors.notFound', 'El recurso solicitado no fue encontrado.'),
        PERSISTENCE_ERROR: t('errors.serverError', 'Error interno del servidor. Intenta nuevamente más tarde.'),
      };
      return {
        message: hubParsed.message || hubFallbackByCode[hubParsed.code] || t(fallbackKey, 'No se pudo completar la operación.'),
        errorCode: hubParsed.code,
      };
    }

    return {
      message: hubParsed.message || err.message || t(fallbackKey, 'No se pudo completar la operación.'),
    };
  }

  return {
    message: t(fallbackKey, 'No se pudo completar la operación.'),
  };
}
