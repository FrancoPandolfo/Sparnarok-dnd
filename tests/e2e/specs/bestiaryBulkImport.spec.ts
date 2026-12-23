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

  test('imports full monster stat block (actions, defenses, multiattack) and displays grouped sections in CreatureDetailModal', async ({
    page,
  }) => {
    await page.addInitScript(() => {
      window.localStorage.setItem(
        'sparnarok_auth',
        JSON.stringify({
          id: 'bulk-dragon-user',
          email: 'dragon@sparnarok.dnd',
          displayName: 'Dragon DM',
          token: 'jwt-valid-dragon',
          hasPassword: true,
          hasGoogleLinked: false,
        })
      );
      window.localStorage.setItem('i18nextLng', 'es');
    });

    await page.route('**/api/auth/me', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          token: 'jwt-valid-dragon',
          userId: 'bulk-dragon-user',
          email: 'dragon@sparnarok.dnd',
          displayName: 'Dragon DM',
          hasPassword: true,
          hasGoogleLinked: false,
        }),
      })
    );

    let capturedPayload: any = null;
    await page.route('**/api/v1/creatures/bulk', async (route) => {
      capturedPayload = route.request().postDataJSON();
      const c = capturedPayload.creatures[0];
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          processed: 1,
          inserted: 1,
          updated: 0,
          failed: 0,
          errors: [],
          creatures: [
            {
              id: 'e2e-adult-black-dragon',
              name: c.name,
              size: c.size,
              type: c.type,
              alignment: c.alignment,
              challengeRating: c.challengeRating,
              speedFeet: c.speedFeet,
              proficiencyBonus: 5,
              effectiveArmorClass: 19,
              abilityScores: {
                strength: 23, strengthModifier: 6,
                dexterity: 14, dexterityModifier: 2,
                constitution: 21, constitutionModifier: 5,
                intelligence: 14, intelligenceModifier: 2,
                wisdom: 13, wisdomModifier: 1,
                charisma: 17, charismaModifier: 3,
              },
              hitPoints: { max: 195, current: 195, temporary: 0 },
              armorClass: { base: 19, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
              damageResistances: c.damageResistances ?? [],
              damageVulnerabilities: c.damageVulnerabilities ?? [],
              damageImmunities: c.damageImmunities ?? [],
              attacksPerTurn: c.attacksPerTurn ?? 1,
              actions: (c.actions ?? []).map((a: any, idx: number) => ({
                id: `e2e-act-${idx}`,
                creatureId: 'e2e-adult-black-dragon',
                name: a.name,
                type: a.type,
                description: a.description,
                isAttack: a.isAttack,
                attackBonus: a.isAttack ? 11 : null,
                reachOrRangeFeet: a.reachOrRangeFeet,
                damageFormula: a.damageFormula,
                damageType: a.damageType,
                attackModifierAbility: a.attackModifierAbility,
                associatedMasteryId: null,
              })),
              knownMasteries: [],
              isPlayerCharacter: false,
            },
          ],
        }),
      });
    });

    await page.goto('/');

    const dragonJson = [
      {
        name: 'Adult Black Dragon',
        size: 'Huge',
        type: 'Dragon',
        alignment: 'chaotic evil',
        challengeRating: 14,
        speedFeet: 40,
        abilityScores: { strength: 23, dexterity: 14, constitution: 21, intelligence: 14, wisdom: 13, charisma: 17 },
        hitPoints: { max: 195, current: 195, temporary: 0 },
        armorClass: { base: 19, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
        damageImmunities: ['Acid'],
        attacksPerTurn: 3,
        actions: [
          { name: 'Amphibious', type: 'Special', description: 'Breathes air and water.', isAttack: false, reachOrRangeFeet: 0, damageFormula: '0', damageType: 'Bludgeoning' },
          { name: 'Bite', type: 'Action', description: 'Melee Weapon Attack.', isAttack: true, reachOrRangeFeet: 10, damageFormula: '2d10+6', damageType: 'Piercing', attackModifierAbility: 'Strength' },
          { name: 'Wing Attack (Costs 2 Actions)', type: 'LegendaryAction', description: 'Beats its wings.', isAttack: false, reachOrRangeFeet: 0, damageFormula: '2d6+6', damageType: 'Bludgeoning' },
          { name: 'Lair Actions - Rules', type: 'LairAction', description: 'Initiative count 20.', isAttack: false, reachOrRangeFeet: 0, damageFormula: '0', damageType: 'Piercing' },
          { name: 'Reference - Original Stat Block', type: 'Special', description: 'Monster Manual (2014).', isAttack: false, reachOrRangeFeet: 0, damageFormula: '0', damageType: 'Piercing' },
        ],
      },
    ];

    await page.locator('#import-bestiary-json-input').setInputFiles({
      name: 'adult-black-dragon.json',
      mimeType: 'application/json',
      buffer: Buffer.from(JSON.stringify(dragonJson), 'utf-8'),
    });

    await expect(page.locator('#bestiary-import-feedback')).toContainText('1');
    expect(capturedPayload.creatures[0].damageImmunities).toEqual(['Acid']);
    expect(capturedPayload.creatures[0].attacksPerTurn).toBe(3);
    expect(capturedPayload.creatures[0].actions).toHaveLength(5);

    // Abrir detalle del monstruo y verificar secciones agrupadas
    await page.locator('.creature-card', { hasText: 'Adult Black Dragon' }).locator('.btn-inspect').click();
    await expect(page.locator('#creature-damage-defenses')).toContainText('Acid');
    await expect(page.getByTestId('action-group-special')).toContainText('Amphibious');
    await expect(page.getByTestId('action-group-actions')).toContainText('Bite');
    await expect(page.getByTestId('action-group-legendary')).toContainText('Wing Attack');
    await expect(page.getByTestId('action-group-lair')).toContainText('Lair Actions - Rules');
    await expect(page.getByTestId('action-group-reference')).toBeVisible();
  });
});
