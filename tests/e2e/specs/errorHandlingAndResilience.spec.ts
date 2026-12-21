import { test, expect } from '@playwright/test';

test.describe('Phase 12 — Global Error Handling, ProblemDetails & UI Resilience', () => {
  test('handles 401 session expiration by clearing auth, showing toast, and opening AuthModal', async ({
    page,
  }) => {
    const partyId = 'e2e-401-party';
    const mockParty = {
      id: partyId,
      name: 'Expired Token Party',
      ownerUserId: 'user-401',
      createdAt: new Date().toISOString(),
      members: [],
    };

    await page.addInitScript(
      ({ party }) => {
        window.localStorage.setItem(
          'sparnarok_auth',
          JSON.stringify({
            id: 'user-401',
            email: 'expired@sparnarok.dnd',
            displayName: 'Expired Adventurer',
            token: 'jwt-about-to-expire',
            hasPassword: true,
            hasGoogleLinked: false,
          })
        );
        window.localStorage.setItem('sparnarok_parties', JSON.stringify([party]));
      },
      { party: mockParty }
    );

    await page.route('**/api/auth/me', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          token: 'jwt-about-to-expire',
          userId: 'user-401',
          email: 'expired@sparnarok.dnd',
          displayName: 'Expired Adventurer',
          hasPassword: true,
          hasGoogleLinked: false,
        }),
      })
    );

    await page.route('**/api/v1/parties', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([mockParty]),
      })
    );

    // Return 401 Unauthorized when attempting to delete the party
    await page.route(`**/api/v1/parties/${partyId}`, (route) => {
      if (route.request().method() === 'DELETE') {
        return route.fulfill({
          status: 401,
          contentType: 'application/problem+json',
          body: JSON.stringify({
            title: 'Unauthorized',
            detail: 'Token expirado.',
            status: 401,
            correlationId: 'corr-e2e-401',
          }),
        });
      }
      return route.continue();
    });

    await page.goto('/');
    await page.locator('#open-parties-modal-btn').click();
    await expect(page.locator('#party-manager-modal-backdrop')).toBeVisible();

    await page.locator(`#delete-party-${partyId}`).click();
    await expect(page.locator('#confirm-dialog')).toBeVisible();
    await page.locator('#confirm-dialog-confirm-btn').click();

    // Global 401 interceptor must display session expired warning toast and open AuthModal
    await expect(page.locator('[data-testid="toast-warning"]')).toBeVisible();
    await expect(page.locator('[data-testid="auth-modal-overlay"]')).toBeVisible();

    // Stored auth session must be purged
    const storedAuth = await page.evaluate(() => window.localStorage.getItem('sparnarok_auth'));
    expect(storedAuth).toBeNull();
  });

  test('displays RFC 7807 ProblemDetails (403 & 500 with correlationId) in toasts and shows SignalR status + reconnect button', async ({
    page,
  }) => {
    const partyId = 'e2e-resilience-party';
    const mockParty = {
      id: partyId,
      name: 'Resilience Party',
      ownerUserId: 'dm-resilience',
      createdAt: new Date().toISOString(),
      members: [],
    };

    await page.addInitScript(
      ({ party }) => {
        window.localStorage.setItem(
          'sparnarok_auth',
          JSON.stringify({
            id: 'dm-resilience',
            email: 'dm@resilience.dnd',
            displayName: 'DM Resilience',
            token: 'jwt-valid-resilience',
            hasPassword: true,
            hasGoogleLinked: false,
          })
        );
        window.localStorage.setItem('sparnarok_parties', JSON.stringify([party]));
      },
      { party: mockParty }
    );

    await page.route('**/api/auth/me', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          token: 'jwt-valid-resilience',
          userId: 'dm-resilience',
          email: 'dm@resilience.dnd',
          displayName: 'DM Resilience',
          hasPassword: true,
          hasGoogleLinked: false,
        }),
      })
    );

    await page.route('**/api/v1/parties', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([mockParty]),
      })
    );

    await page.route(`**/api/v1/parties/${partyId}/stash`, (route) => {
      if (route.request().method() === 'GET') {
        return route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            partyId,
            partyName: mockParty.name,
            totalWeight: 0,
            items: [],
            funds: {
              partyId,
              copperPieces: 0,
              silverPieces: 0,
              electrumPieces: 0,
              goldPieces: 50,
              platinumPieces: 0,
              totalGoldEquivalent: 50,
            },
            craftingQueue: [],
          }),
        });
      }
      // POST -> simulate 500 RFC 7807 ProblemDetails with correlationId
      return route.fulfill({
        status: 500,
        contentType: 'application/problem+json',
        body: JSON.stringify({
          title: 'Error interno del servidor',
          detail: 'Fallo controlado en servidor de prueba.',
          status: 500,
          errorCode: 'INTERNAL_ERROR',
          correlationId: 'corr-500-e2e-check',
        }),
      });
    });

    await page.route(`**/api/v1/parties/${partyId}/stash/logs**`, (route) =>
      route.fulfill({ status: 200, contentType: 'application/json', body: '[]' })
    );

    await page.route('**/api/v1/creatures/**', (route) => {
      if (route.request().method() === 'DELETE') {
        return route.fulfill({
          status: 403,
          contentType: 'application/problem+json',
          body: JSON.stringify({
            title: 'Acceso denegado',
            detail: 'Las criaturas del catálogo global solo pueden ser eliminadas por un administrador.',
            status: 403,
            errorCode: 'FORBIDDEN',
            correlationId: 'corr-403-e2e-check',
          }),
        });
      }
      return route.continue();
    });

    await page.goto('/');

    // 1. Trigger 500 ProblemDetails in PartyStashModal and verify toast shows detail + correlationId
    await page.locator('#open-stash-btn').click();
    await expect(page.locator('#party-stash-modal-backdrop')).toBeVisible();

    await page.locator('#open-add-stash-item-btn').click();
    await page.locator('#stash-item-name-input').fill('Cursed Amulet');
    await page.locator('#save-stash-item-btn').click();

    const errorToast = page.locator('[data-testid="toast-error"]').first();
    await expect(errorToast).toBeVisible();
    await expect(errorToast).toContainText('Fallo controlado en servidor de prueba.');
    await expect(errorToast).toContainText('corr-500-e2e-check');

    // Verify SignalR connection badge & manual reconnect control in PartyStashModal
    const stashStatus = page.locator('[data-testid="stash-signalr-status-badge"]');
    await expect(stashStatus).toBeVisible();
    await expect(stashStatus).toHaveAttribute('data-connection-state', 'offline-local');
    await expect(page.locator('#stash-signalr-reconnect-btn')).toBeVisible();

    await page.locator('#close-party-stash-btn').click();

    // 2. Open LiveSessionModal and verify real SignalR status badge + Reconnect button
    await page.locator('#nav-open-live-session-btn').click();
    await expect(page.locator('#live-session-modal-backdrop')).toBeVisible();
    const liveStatus = page.locator('[data-testid="live-signalr-status-badge"]');
    await expect(liveStatus).toBeVisible();
    await expect(liveStatus).toHaveAttribute('data-connection-state', 'offline-local');
    await expect(page.locator('#live-signalr-reconnect-btn')).toBeVisible();
    await page.locator('#close-live-session-modal-btn').click();

    // 3. Invalid CSV upload rejection in WeaponIngestionModal (400 ProblemDetails from backend)
    await page.route('**/api/ingestion/weapons', (route) =>
      route.fulfill({
        status: 400,
        contentType: 'application/problem+json',
        body: JSON.stringify({
          title: 'Archivo CSV inválido',
          detail: "El archivo 'not-a-csv.txt' no posee una extensión .csv válida.",
          status: 400,
          correlationId: 'corr-csv-400',
        }),
      })
    );
    await page.locator('#open-ingestion-btn').click();
    await expect(page.locator('#upload-csv-btn')).toBeVisible();
    await page.locator('#weapon-csv-input').setInputFiles({
      name: 'not-a-csv.txt',
      mimeType: 'text/plain',
      buffer: Buffer.from('plain text', 'utf-8'),
    });
    await page.locator('#upload-csv-btn').click();
    await expect(page.locator('.form-error-banner')).toBeVisible();
    await expect(page.locator('.form-error-banner')).toContainText('not-a-csv.txt');
    await page.locator('.modal-close-btn').first().click();

    // 4. Trigger 403 ProblemDetails when deleting a global catalog creature and verify correlationId toast
    const deleteCreatureBtn = page.locator('.creature-card .btn-delete').first();
    await expect(deleteCreatureBtn).toBeVisible();
    await deleteCreatureBtn.click();
    await expect(page.locator('#confirm-dialog')).toBeVisible();
    await page.locator('#confirm-dialog-confirm-btn').click();

    const forbiddenToast = page.locator('[data-testid="toast-error"]').filter({ hasText: 'corr-403-e2e-check' });
    await expect(forbiddenToast).toBeVisible();
    await expect(forbiddenToast).toContainText('administrador');
  });

  test('renders inline Retry banner on PartyStashModal load failure and recovers on Retry click', async ({
    page,
  }) => {
    const partyId = 'e2e-retry-party';
    const mockParty = {
      id: partyId,
      name: 'Retry Fellowship',
      ownerUserId: 'dm-retry',
      createdAt: new Date().toISOString(),
      members: [],
    };

    await page.addInitScript(
      ({ party }) => {
        window.localStorage.setItem(
          'sparnarok_auth',
          JSON.stringify({
            id: 'dm-retry',
            email: 'dm@retry.dnd',
            displayName: 'DM Retry',
            token: 'jwt-valid-retry',
            hasPassword: true,
            hasGoogleLinked: false,
          })
        );
        window.localStorage.setItem('sparnarok_parties', JSON.stringify([party]));
      },
      { party: mockParty }
    );

    await page.route('**/api/auth/me', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          token: 'jwt-valid-retry',
          userId: 'dm-retry',
          email: 'dm@retry.dnd',
          displayName: 'DM Retry',
          hasPassword: true,
          hasGoogleLinked: false,
        }),
      })
    );

    await page.route('**/api/v1/parties', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([mockParty]),
      })
    );

    let shouldFailStash = true;
    await page.route(`**/api/v1/parties/${partyId}/stash`, (route) => {
      if (shouldFailStash) {
        return route.fulfill({
          status: 503,
          contentType: 'application/problem+json',
          body: JSON.stringify({
            title: 'Servicio no disponible',
            detail: 'Error temporal cargando el stash.',
            status: 503,
            correlationId: 'corr-stash-503',
          }),
        });
      }
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          partyId,
          partyName: mockParty.name,
          totalWeight: 2,
          items: [
            {
              id: 'recovered-item-1',
              partyId,
              name: 'Recovered Torch',
              quantity: 2,
              weight: 1,
              description: 'Recovered after retry',
              rarity: 'Common',
              itemType: 'Adventuring Gear',
              isOfficialSrd: false,
              isIdentified: true,
              createdAt: new Date().toISOString(),
            },
          ],
          funds: {
            partyId,
            copperPieces: 0,
            silverPieces: 0,
            electrumPieces: 0,
            goldPieces: 25,
            platinumPieces: 0,
            totalGoldEquivalent: 25,
          },
          craftingQueue: [],
        }),
      });
    });

    await page.route(`**/api/v1/parties/${partyId}/stash/logs**`, (route) =>
      route.fulfill({ status: 200, contentType: 'application/json', body: '[]' })
    );

    await page.goto('/');
    await page.locator('#open-stash-btn').click();
    await expect(page.locator('#party-stash-modal-backdrop')).toBeVisible();

    const retryBanner = page.locator('[data-testid="stash-load-error"]');
    await expect(retryBanner).toBeVisible();
    await expect(retryBanner).toContainText('Error temporal cargando el stash.');

    shouldFailStash = false;
    await page.locator('#stash-load-retry-btn').click();
    await expect(retryBanner).toBeHidden();
    await expect(page.getByText('Recovered Torch')).toBeVisible();
  });
});
