import { test, expect } from '@playwright/test';

test.describe('Bestiary Bulk Import (Chunked) & Pagination E2E', () => {
  test('imports 120 creatures in 2 bulk batches of 100 + 20 and paginates the Bestiary grid', async ({
    page,
  }) => {
    await page.addInitScript(() => {
      window.localStorage.setItem(
        'sparnarok_auth',
        JSON.stringify({
          id: 'bulk-e2e-user',
          email: 'bulk@sparnarok.dnd',
          displayName: 'Bulk DM',
          token: 'jwt-valid-bulk-e2e',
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
          token: 'jwt-valid-bulk-e2e',
          userId: 'bulk-e2e-user',
          email: 'bulk@sparnarok.dnd',
          displayName: 'Bulk DM',
          hasPassword: true,
          hasGoogleLinked: false,
        }),
      })
    );

    const batchSizes: number[] = [];
    await page.route('**/api/v1/creatures/bulk', async (route) => {
      const body = route.request().postDataJSON() as { creatures: Array<{ name: string }> };
      batchSizes.push(body.creatures.length);

      const created = body.creatures.map((c, idx) => ({
        id: `e2e-bulk-${batchSizes.length}-${idx}`,
        name: c.name,
        size: 'Medium',
        type: 'Humanoid',
        alignment: 'Neutral',
        challengeRating: 1,
        speedFeet: 30,
        abilityScores: {
          strength: 12,
          dexterity: 12,
          constitution: 12,
          intelligence: 10,
          wisdom: 10,
          charisma: 10,
          strengthModifier: 1,
          dexterityModifier: 1,
          constitutionModifier: 1,
          intelligenceModifier: 0,
          wisdomModifier: 0,
          charismaModifier: 0,
        },
        hitPoints: { max: 20, current: 20, temporary: 0 },
        armorClass: { base: 13, shieldBonus: 0, allowsDexterityModifier: true, maxDexterityModifier: null },
        effectiveArmorClass: 14,
        actions: [],
        knownMasteries: [],
        isPlayerCharacter: false,
      }));

      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          processed: created.length,
          inserted: created.length,
          failed: 0,
          errors: [],
          creatures: created,
        }),
      });
    });

    await page.goto('/');

    const creatures120 = Array.from({ length: 120 }, (_, i) => ({
      name: `E2E Bulk Goblin ${String(i + 1).padStart(3, '0')}`,
      size: 'Small',
      type: 'Humanoid',
      challengeRating: 0.25,
      maxHitPoints: 7,
      armorClassBase: 13,
    }));

    await page.locator('#import-bestiary-json-input').setInputFiles({
      name: 'bestiary-120.json',
      mimeType: 'application/json',
      buffer: Buffer.from(JSON.stringify(creatures120), 'utf-8'),
    });

    await expect(page.locator('#bestiary-import-feedback')).toContainText('120');
    expect(batchSizes).toEqual([100, 20]);

    // Paginación activa (48 por página)
    const pagination = page.locator('[data-testid="bestiary-pagination"]');
    await expect(pagination).toBeVisible();
    await expect(page.locator('.creature-card')).toHaveCount(48);

    await page.locator('#bestiary-next-page-btn').click();
    await expect(page.locator('[data-testid="bestiary-pagination-status"]')).toContainText('2');
  });

  test('surfaces 429 Too Many Requests ProblemDetails toast with correlationId on bulk import rate limit', async ({
    page,
  }) => {
    await page.addInitScript(() => {
      window.localStorage.setItem(
        'sparnarok_auth',
        JSON.stringify({
          id: 'bulk-rl-user',
          email: 'bulk-rl@sparnarok.dnd',
          displayName: 'Bulk RL DM',
          token: 'jwt-valid-bulk-rl',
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
          token: 'jwt-valid-bulk-rl',
          userId: 'bulk-rl-user',
          email: 'bulk-rl@sparnarok.dnd',
          displayName: 'Bulk RL DM',
          hasPassword: true,
          hasGoogleLinked: false,
        }),
      })
    );

    await page.route('**/api/v1/creatures/bulk', (route) =>
      route.fulfill({
        status: 429,
        contentType: 'application/problem+json',
        headers: { 'Retry-After': '60' },
        body: JSON.stringify({
          title: 'Límite de solicitudes excedido',
          detail: 'Demasiadas importaciones seguidas. Intenta nuevamente en 60 segundos.',
          status: 429,
          errorCode: 'RATE_LIMIT_EXCEEDED',
          correlationId: 'corr-bulk-429-e2e',
        }),
      })
    );

    await page.goto('/');

    await page.locator('#import-bestiary-json-input').setInputFiles({
      name: 'bestiary-small.json',
      mimeType: 'application/json',
      buffer: Buffer.from(JSON.stringify([{ name: 'Rate Limited Orc', maxHitPoints: 15 }]), 'utf-8'),
    });

    const toast = page.locator('[data-testid="toast-error"]').filter({ hasText: 'corr-bulk-429-e2e' });
    await expect(toast).toBeVisible();
    await expect(toast).toContainText('60 segundos');
  });
});
