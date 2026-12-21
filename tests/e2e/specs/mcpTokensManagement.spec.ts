import { test, expect } from '@playwright/test';

test.describe('MCP Server Phase 5 — Personal Access Tokens UI & Error Resilience', () => {
  test('creates, inspects JSON snippet, and revokes an MCP Personal Access Token via UserProfileModal', async ({
    page,
  }) => {
    const existingToken = {
      id: 'e2e-tok-existing',
      name: 'Cursor Escritorio',
      tokenPrefix: 'spk_live_exist12',
      scopes: ['codex:read', 'notes:read'],
      createdAtUtc: '2026-12-20T12:00:00Z',
      expiresAtUtc: '2027-03-20T12:00:00Z',
      lastUsedAtUtc: '2026-12-21T10:00:00Z',
      revokedAtUtc: null,
      isActive: true,
    };

    const scopesCatalog = [
      { scope: 'codex:read', requiresAdmin: false, eligible: true },
      { scope: 'bestiary:write', requiresAdmin: false, eligible: true },
      { scope: 'catalog:admin', requiresAdmin: true, eligible: false },
      { scope: 'notes:read', requiresAdmin: false, eligible: true },
      { scope: 'notes:write', requiresAdmin: false, eligible: true },
    ];

    await page.addInitScript(() => {
      window.localStorage.setItem(
        'sparnarok_auth',
        JSON.stringify({
          id: 'user-mcp-e2e',
          email: 'dm@sparnarok.dnd',
          displayName: 'DM MCP Tester',
          token: 'jwt-valid-mcp-e2e',
          hasPassword: true,
          hasGoogleLinked: false,
        })
      );
    });

    await page.route('**/api/auth/me', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          token: 'jwt-valid-mcp-e2e',
          userId: 'user-mcp-e2e',
          email: 'dm@sparnarok.dnd',
          displayName: 'DM MCP Tester',
          hasPassword: true,
          hasGoogleLinked: false,
        }),
      })
    );

    await page.route('**/api/v1/tokens/scopes', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(scopesCatalog),
      })
    );

    await page.route('**/api/v1/tokens', (route) => {
      if (route.request().method() === 'GET') {
        return route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify([existingToken]),
        });
      }
      if (route.request().method() === 'POST') {
        return route.fulfill({
          status: 201,
          contentType: 'application/json',
          body: JSON.stringify({
            token: {
              id: 'e2e-tok-created',
              name: 'Antigravity Laptop',
              tokenPrefix: 'spk_live_new9988',
              scopes: ['codex:read', 'notes:read', 'notes:write'],
              createdAtUtc: new Date().toISOString(),
              expiresAtUtc: '2027-03-21T12:00:00Z',
              lastUsedAtUtc: null,
              revokedAtUtc: null,
              isActive: true,
            },
            plainTextToken: 'spk_live_new99887766554433221100aabbccdd',
          }),
        });
      }
      return route.continue();
    });

    await page.route('**/api/v1/tokens/e2e-tok-existing', (route) => {
      if (route.request().method() === 'DELETE') {
        return route.fulfill({ status: 204 });
      }
      return route.continue();
    });

    await page.goto('/');
    await page.locator('#open-profile-btn').click();
    await expect(page.locator('[data-testid="user-profile-modal-overlay"]')).toBeVisible();

    // Cambiar a pestaña MCP
    await page.locator('#profile-tab-mcp-btn').click();
    await expect(page.locator('[data-testid="mcp-tokens-panel"]')).toBeVisible();

    // Verifica token existente y que catalog:admin NO se muestre al no ser elegible
    await expect(page.getByText('Cursor Escritorio')).toBeVisible();
    await expect(page.locator('#mcp-scope-catalog\\:admin')).toHaveCount(0);

    // Crear nuevo token
    await page.locator('#mcp-token-name-input').fill('Antigravity Laptop');
    await page.locator('#create-mcp-token-btn').click();

    const secretBanner = page.locator('[data-testid="mcp-token-created-banner"]');
    await expect(secretBanner).toBeVisible();
    await expect(secretBanner).toContainText('spk_live_new99887766554433221100aabbccdd');

    // Verificar snippet Streamable HTTP y toggle a stdio (mcp-remote)
    const snippet = page.locator('[data-testid="mcp-config-snippet"]');
    await expect(snippet).toContainText('/mcp');
    await expect(snippet).toContainText('spk_live_new99887766554433221100aabbccdd');

    await page.getByRole('button', { name: 'stdio (mcp-remote)' }).click();
    await expect(snippet).toContainText('mcp-remote');

    // Revocar token existente mediante ConfirmDialog
    await page.locator('#revoke-mcp-token-e2e-tok-existing').click();
    await expect(page.locator('#confirm-dialog')).toBeVisible();
    await page.locator('#confirm-dialog-confirm-btn').click();

    await expect(page.locator('#revoke-mcp-token-e2e-tok-existing')).toHaveCount(0);
    await expect(page.locator('[data-testid="toast-success"]').last()).toBeVisible();
  });

  test('shows inline Retry banner on load 503 failure, recovers on Retry, and surfaces 403 ProblemDetails with correlationId', async ({
    page,
  }) => {
    await page.addInitScript(() => {
      window.localStorage.setItem(
        'sparnarok_auth',
        JSON.stringify({
          id: 'user-mcp-err',
          email: 'err@sparnarok.dnd',
          displayName: 'Error Tester',
          token: 'jwt-valid-err-e2e',
          hasPassword: true,
          hasGoogleLinked: false,
        })
      );
    });

    await page.route('**/api/auth/me', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          token: 'jwt-valid-err-e2e',
          userId: 'user-mcp-err',
          email: 'err@sparnarok.dnd',
          displayName: 'Error Tester',
          hasPassword: true,
          hasGoogleLinked: false,
        }),
      })
    );

    await page.route('**/api/v1/tokens/scopes', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([
          { scope: 'codex:read', requiresAdmin: false, eligible: true },
          { scope: 'notes:read', requiresAdmin: false, eligible: true },
          { scope: 'notes:write', requiresAdmin: false, eligible: true },
        ]),
      })
    );

    let shouldFailLoad = true;
    await page.route('**/api/v1/tokens', (route) => {
      if (route.request().method() === 'GET') {
        if (shouldFailLoad) {
          return route.fulfill({
            status: 503,
            contentType: 'application/problem+json',
            body: JSON.stringify({
              title: 'Servicio no disponible',
              detail: 'Base de datos de tokens temporalmente no disponible.',
              status: 503,
              correlationId: 'corr-mcp-load-503',
            }),
          });
        }
        return route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
      }
      if (route.request().method() === 'POST') {
        return route.fulfill({
          status: 403,
          contentType: 'application/problem+json',
          body: JSON.stringify({
            title: 'Acceso denegado',
            detail: "El scope administrativo 'catalog:admin' solo puede ser otorgado por administradores.",
            status: 403,
            correlationId: 'corr-mcp-create-403',
          }),
        });
      }
      return route.continue();
    });

    await page.goto('/');
    await page.locator('#open-profile-btn').click();
    await page.locator('#profile-tab-mcp-btn').click();

    const loadError = page.locator('[data-testid="mcp-tokens-load-error"]');
    await expect(loadError).toBeVisible();
    await expect(loadError).toContainText('Base de datos de tokens temporalmente no disponible.');

    // Recuperar con botón Reintentar
    shouldFailLoad = false;
    await page.locator('#mcp-tokens-retry-btn').click();
    await expect(loadError).toBeHidden();

    // Intentar crear token y recibir 403 ProblemDetails con correlationId
    await page.locator('#mcp-token-name-input').fill('Blocked Token');
    await page.locator('#create-mcp-token-btn').click();

    await expect(page.locator('[data-testid="mcp-token-form-error"]')).toBeVisible();
    const errorToast = page.locator('[data-testid="toast-error"]').filter({ hasText: 'corr-mcp-create-403' });
    await expect(errorToast).toBeVisible();
  });
});
