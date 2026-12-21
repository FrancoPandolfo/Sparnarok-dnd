import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { apiClient, ApiHttpError } from '../services/apiClient';
import { useConfirm } from '../context/ConfirmContext';
import { useToast } from '../context/ToastContext';
import { getLocalizedErrorMessage } from '../utils/errorMessages';
import type {
  ApiTokenSummaryDto,
  CreateApiTokenResponseDto,
  McpScopeCatalogItemDto,
} from '../types/apiTokens';

type SnippetMode = 'http' | 'stdio';

/**
 * Panel de gestión de Personal Access Tokens (PAT) y configuración del Servidor MCP
 * embebido dentro de UserProfileModal (ADR-0022).
 */
export const McpTokensPanel: React.FC = () => {
  const { t } = useTranslation();
  const confirm = useConfirm();
  const { showToast } = useToast();

  const [tokens, setTokens] = useState<ApiTokenSummaryDto[]>([]);
  const [availableScopes, setAvailableScopes] = useState<McpScopeCatalogItemDto[]>([]);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [loadError, setLoadError] = useState<string | null>(null);

  const [nameInput, setNameInput] = useState<string>('');
  const [selectedScopes, setSelectedScopes] = useState<string[]>(['codex:read', 'notes:read', 'notes:write']);
  const [expiresInDays, setExpiresInDays] = useState<string>('90');
  const [formError, setFormError] = useState<string | null>(null);
  const [isCreating, setIsCreating] = useState<boolean>(false);
  const [revokingId, setRevokingId] = useState<string | null>(null);

  const [newlyCreated, setNewlyCreated] = useState<CreateApiTokenResponseDto | null>(null);
  const [copiedTarget, setCopiedTarget] = useState<'token' | 'snippet' | null>(null);
  const [snippetMode, setSnippetMode] = useState<SnippetMode>('http');

  const loadData = useCallback(
    async (signal?: AbortSignal) => {
      setIsLoading(true);
      setLoadError(null);
      try {
        const [loadedTokens, loadedScopes] = await Promise.all([
          apiClient.getApiTokens(signal),
          apiClient.getAvailableMcpScopes(signal),
        ]);
        if (signal?.aborted) return;
        setTokens(loadedTokens);
        setAvailableScopes(loadedScopes);
      } catch (err: unknown) {
        if (signal?.aborted || (err instanceof Error && err.name === 'AbortError')) {
          return;
        }
        const resolved = getLocalizedErrorMessage(
          err,
          (key, fallback) => t(key, { defaultValue: fallback }),
          'errors.loadFailed'
        );
        setLoadError(resolved.message);
      } finally {
        if (!signal?.aborted) {
          setIsLoading(false);
        }
      }
    },
    [t]
  );

  useEffect(() => {
    const controller = new AbortController();
    void loadData(controller.signal);
    return () => controller.abort();
  }, [loadData]);

  const eligibleScopes = useMemo(
    () => availableScopes.filter((s) => s.eligible),
    [availableScopes]
  );

  const mcpEndpointUrl = useMemo(() => apiClient.getMcpEndpointUrl(), []);

  const configSnippet = useMemo(() => {
    const tokenPlaceholder = newlyCreated?.plainTextToken || 'spk_live_YOUR_TOKEN_HERE';
    if (snippetMode === 'http') {
      return JSON.stringify(
        {
          mcpServers: {
            sparnarok: {
              url: mcpEndpointUrl,
              headers: {
                Authorization: `Bearer ${tokenPlaceholder}`,
              },
            },
          },
        },
        null,
        2
      );
    }

    return JSON.stringify(
      {
        mcpServers: {
          sparnarok: {
            command: 'npx',
            args: [
              '-y',
              'mcp-remote',
              mcpEndpointUrl,
              '--header',
              `Authorization: Bearer ${tokenPlaceholder}`,
            ],
          },
        },
      },
      null,
      2
    );
  }, [mcpEndpointUrl, newlyCreated, snippetMode]);

  const handleToggleScope = (scope: string) => {
    setSelectedScopes((prev) =>
      prev.includes(scope) ? prev.filter((s) => s !== scope) : [...prev, scope]
    );
  };

  const handleCopyText = async (text: string, target: 'token' | 'snippet') => {
    try {
      if (!navigator.clipboard || typeof navigator.clipboard.writeText !== 'function') {
        throw new Error('Clipboard API unavailable');
      }
      await navigator.clipboard.writeText(text);
      setCopiedTarget(target);
      window.setTimeout(() => {
        setCopiedTarget((current) => (current === target ? null : current));
      }, 2500);
    } catch {
      showToast({
        type: 'error',
        message: t(
          'errors.clipboardCopyFailed',
          'No se pudo copiar al portapapeles. Copiá el valor manualmente.'
        ),
      });
    }
  };

  const handleCreateToken = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    const trimmedName = nameInput.trim();
    if (trimmedName.length < 2) {
      setFormError(
        t('profile.mcpTokens.errors.nameRequired', 'El nombre del token debe tener al menos 2 caracteres.')
      );
      return;
    }

    if (selectedScopes.length === 0) {
      setFormError(
        t('profile.mcpTokens.errors.scopesRequired', 'Selecciona al menos un permiso (scope) para el token.')
      );
      return;
    }

    setIsCreating(true);
    try {
      const parsedExpiry = expiresInDays === 'never' ? null : Number(expiresInDays);
      const created = await apiClient.createApiToken({
        name: trimmedName,
        scopes: selectedScopes,
        expiresInDays: parsedExpiry,
      });

      setNewlyCreated(created);
      setTokens((prev) => [created.token, ...prev]);
      setNameInput('');
      showToast({
        type: 'success',
        message: t('profile.mcpTokens.createdToast', '¡Token MCP creado! Copialo ahora, solo se muestra una vez.'),
      });
    } catch (err: unknown) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'profile.mcpTokens.errors.createFailed'
      );
      setFormError(resolved.message);
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId: resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setIsCreating(false);
    }
  };

  const handleRevokeToken = async (token: ApiTokenSummaryDto) => {
    const accepted = await confirm({
      title: t('profile.mcpTokens.revokeConfirmTitle', 'Revocar API Token'),
      message: t('profile.mcpTokens.revokeConfirmMessage', {
        name: token.name,
        defaultValue: '¿Seguro que deseas revocar el token "{{name}}"? Cualquier cliente MCP que lo use perderá acceso de inmediato.',
      }),
      confirmLabel: t('profile.mcpTokens.revokeBtn', 'Revocar'),
      variant: 'danger',
    });
    if (!accepted) return;

    setRevokingId(token.id);
    try {
      await apiClient.revokeApiToken(token.id);
      const revokedNow = new Date().toISOString();
      setTokens((prev) =>
        prev.map((item) =>
          item.id === token.id ? { ...item, isActive: false, revokedAtUtc: revokedNow } : item
        )
      );
      if (newlyCreated?.token.id === token.id) {
        setNewlyCreated(null);
      }
      showToast({
        type: 'success',
        message: t('profile.mcpTokens.revokedToast', 'Token revocado correctamente.'),
      });
    } catch (err: unknown) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'profile.mcpTokens.errors.revokeFailed'
      );
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId: resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setRevokingId(null);
    }
  };

  const formatDate = (iso?: string | null) => {
    if (!iso) return '—';
    try {
      return new Date(iso).toLocaleDateString();
    } catch {
      return iso;
    }
  };

  const getScopeLabel = (scope: string) =>
    t(`profile.mcpTokens.scopes.${scope.replace(':', '_')}`, { defaultValue: scope });

  return (
    <div className="mcp-tokens-panel" id="mcp-tokens-panel" data-testid="mcp-tokens-panel">
      <div className="profile-section">
        <h3 className="section-title">🔌 {t('profile.mcpTokens.title', 'Integración MCP / API Tokens')}</h3>
        <p className="section-description">
          {t(
            'profile.mcpTokens.subtitle',
            'Genera Personal Access Tokens con permisos granulares para conectar Antigravity, Claude Desktop, Cursor o Gemini CLI a Sparnarok.'
          )}
        </p>

        {loadError && (
          <div
            className="form-error-banner"
            role="alert"
            data-testid="mcp-tokens-load-error"
            style={{
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'space-between',
              gap: '0.75rem',
              marginBottom: '0.75rem',
            }}
          >
            <span>⚠️ {loadError}</span>
            <button
              type="button"
              id="mcp-tokens-retry-btn"
              className="btn btn-secondary btn-sm"
              onClick={() => void loadData()}
            >
              {t('common.retry', 'Reintentar')}
            </button>
          </div>
        )}

        {/* Banner de visualización única del secreto */}
        {newlyCreated && (
          <div
            className="mcp-token-secret-box"
            role="status"
            data-testid="mcp-token-created-banner"
          >
            <div className="mcp-secret-header">
              <strong>🔑 {t('profile.mcpTokens.oneTimeNotice', 'Copia tu token ahora — no volverá a mostrarse:')}</strong>
              <button
                type="button"
                className="btn btn-outline btn-xs"
                onClick={() => setNewlyCreated(null)}
              >
                {t('common.close', 'Cerrar')}
              </button>
            </div>
            <div className="mcp-secret-value-row">
              <code className="mcp-secret-code" data-testid="mcp-plaintext-token">
                {newlyCreated.plainTextToken}
              </code>
              <button
                type="button"
                id="copy-mcp-token-btn"
                className="btn btn-primary btn-sm"
                onClick={() => void handleCopyText(newlyCreated.plainTextToken, 'token')}
              >
                {copiedTarget === 'token'
                  ? t('profile.mcpTokens.copied', '✓ Copiado')
                  : t('profile.mcpTokens.copyTokenBtn', 'Copiar Token')}
              </button>
            </div>
          </div>
        )}

        {/* Formulario de creación */}
        <form onSubmit={handleCreateToken} className="mcp-create-form" id="mcp-create-token-form">
          {formError && (
            <div className="auth-alert error-alert" role="alert" data-testid="mcp-token-form-error">
              ⚠️ {formError}
            </div>
          )}

          <div className="mcp-form-row">
            <div className="form-group" style={{ flex: 2 }}>
              <label htmlFor="mcp-token-name-input" className="form-label">
                {t('profile.mcpTokens.nameLabel', 'Nombre del Token')}:
              </label>
              <input
                type="text"
                id="mcp-token-name-input"
                className="form-input"
                placeholder={t('profile.mcpTokens.namePlaceholder', 'Ej: Antigravity Laptop, Cursor Casa...')}
                value={nameInput}
                onChange={(e) => setNameInput(e.target.value)}
                maxLength={100}
                disabled={isCreating}
              />
            </div>

            <div className="form-group" style={{ flex: 1 }}>
              <label htmlFor="mcp-token-expiry-select" className="form-label">
                {t('profile.mcpTokens.expiryLabel', 'Expiración')}:
              </label>
              <select
                id="mcp-token-expiry-select"
                className="form-input"
                value={expiresInDays}
                onChange={(e) => setExpiresInDays(e.target.value)}
                disabled={isCreating}
              >
                <option value="7">{t('profile.mcpTokens.expiry7d', '7 días')}</option>
                <option value="30">{t('profile.mcpTokens.expiry30d', '30 días')}</option>
                <option value="90">{t('profile.mcpTokens.expiry90d', '90 días')}</option>
                <option value="365">{t('profile.mcpTokens.expiry365d', '1 año')}</option>
                <option value="never">{t('profile.mcpTokens.expiryNever', 'Sin expiración')}</option>
              </select>
            </div>
          </div>

          <div className="form-group">
            <span className="form-label">{t('profile.mcpTokens.scopesLabel', 'Permisos (Scopes)')}:</span>
            {isLoading && eligibleScopes.length === 0 ? (
              <p className="section-description">{t('common.loading', 'Cargando...')}</p>
            ) : (
              <div className="mcp-scope-grid">
                {eligibleScopes.map((item) => {
                  const checked = selectedScopes.includes(item.scope);
                  return (
                    <label
                      key={item.scope}
                      className={`mcp-scope-option ${checked ? 'selected' : ''}`}
                      htmlFor={`mcp-scope-${item.scope}`}
                    >
                      <input
                        type="checkbox"
                        id={`mcp-scope-${item.scope}`}
                        checked={checked}
                        onChange={() => handleToggleScope(item.scope)}
                        disabled={isCreating}
                      />
                      <span className="mcp-scope-text">
                        <span className="mcp-scope-name">
                          <code>{item.scope}</code>
                          {item.requiresAdmin && (
                            <span className="mcp-admin-badge">Admin</span>
                          )}
                        </span>
                        <span className="mcp-scope-desc">{getScopeLabel(item.scope)}</span>
                      </span>
                    </label>
                  );
                })}
              </div>
            )}
          </div>

          <div className="form-actions-row">
            <button
              type="submit"
              id="create-mcp-token-btn"
              className="btn btn-primary primary-gold"
              disabled={isCreating || isLoading}
            >
              {isCreating
                ? t('profile.mcpTokens.creating', 'Generando token...')
                : t('profile.mcpTokens.createBtn', '+ Generar Token MCP')}
            </button>
          </div>
        </form>
      </div>

      {/* Lista de tokens emitidos */}
      <div className="profile-section">
        <h3 className="section-title">🗝️ {t('profile.mcpTokens.listTitle', 'Tus API Tokens')}</h3>
        {isLoading ? (
          <p className="section-description">{t('common.loading', 'Cargando...')}</p>
        ) : tokens.length === 0 ? (
          <p className="section-description">
            {t('profile.mcpTokens.emptyList', 'Todavía no generaste ningún token MCP.')}
          </p>
        ) : (
          <div className="mcp-tokens-list">
            {tokens.map((token) => (
              <div
                key={token.id}
                className={`mcp-token-row ${token.isActive ? '' : 'revoked'}`}
                data-testid={`mcp-token-row-${token.id}`}
              >
                <div className="mcp-token-meta">
                  <div className="mcp-token-title-line">
                    <strong>{token.name}</strong>
                    <code className="mcp-token-prefix">{token.tokenPrefix}...</code>
                    <span className={token.isActive ? 'badge-linked' : 'badge-not-linked'}>
                      {token.isActive
                        ? t('profile.mcpTokens.statusActive', 'Activo')
                        : token.revokedAtUtc
                        ? t('profile.mcpTokens.statusRevoked', 'Revocado')
                        : t('profile.mcpTokens.statusExpired', 'Expirado')}
                    </span>
                  </div>
                  <div className="mcp-token-scopes-row">
                    {token.scopes.map((s) => (
                      <span key={s} className="mcp-scope-chip">
                        {s}
                      </span>
                    ))}
                  </div>
                  <div className="mcp-token-dates">
                    <span>
                      {t('profile.mcpTokens.lastUsed', 'Último uso')}: {formatDate(token.lastUsedAtUtc)}
                    </span>
                    <span>
                      {t('profile.mcpTokens.expiresAt', 'Expira')}:{' '}
                      {token.expiresAtUtc
                        ? formatDate(token.expiresAtUtc)
                        : t('profile.mcpTokens.expiryNever', 'Sin expiración')}
                    </span>
                  </div>
                </div>
                {token.isActive && (
                  <button
                    type="button"
                    id={`revoke-mcp-token-${token.id}`}
                    className="btn btn-danger btn-sm"
                    disabled={revokingId === token.id}
                    onClick={() => void handleRevokeToken(token)}
                  >
                    {revokingId === token.id
                      ? t('common.loading', 'Cargando...')
                      : t('profile.mcpTokens.revokeBtn', 'Revocar')}
                  </button>
                )}
              </div>
            ))}
          </div>
        )}
      </div>

      {/* Snippet listo para pegar */}
      <div className="profile-section">
        <div className="mcp-snippet-header">
          <h3 className="section-title" style={{ marginBottom: 0 }}>
            📋 {t('profile.mcpTokens.snippetTitle', 'Configuración para Clientes MCP')}
          </h3>
          <div className="mcp-snippet-mode-toggle">
            <button
              type="button"
              className={`btn btn-xs ${snippetMode === 'http' ? 'btn-primary' : 'btn-outline'}`}
              onClick={() => setSnippetMode('http')}
            >
              Streamable HTTP
            </button>
            <button
              type="button"
              className={`btn btn-xs ${snippetMode === 'stdio' ? 'btn-primary' : 'btn-outline'}`}
              onClick={() => setSnippetMode('stdio')}
            >
              stdio (mcp-remote)
            </button>
          </div>
        </div>
        <pre className="mcp-snippet-pre" data-testid="mcp-config-snippet">
          <code>{configSnippet}</code>
        </pre>
        <div className="form-actions-row">
          <button
            type="button"
            id="copy-mcp-snippet-btn"
            className="btn btn-secondary btn-sm"
            onClick={() => void handleCopyText(configSnippet, 'snippet')}
          >
            {copiedTarget === 'snippet'
              ? t('profile.mcpTokens.copied', '✓ Copiado')
              : t('profile.mcpTokens.copySnippetBtn', 'Copiar configuración JSON')}
          </button>
        </div>
      </div>
    </div>
  );
};
