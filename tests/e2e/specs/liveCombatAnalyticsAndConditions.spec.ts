import { test, expect } from '@playwright/test';

test.describe('Live Combat Analytics, D&D 2024 Conditions, Concentration & Death Saves', () => {
  test('DM sees full analytics panel, toggles conditions & concentration, gets Concentration DC alert on damage, tracks Death Saves, and Player sees redacted analytics', async ({
    browser,
  }) => {
    const partyId = 'party-analytics-e2e';
    const dmUserId = '11111111-1111-1111-1111-111111111111';
    const playerUserId = '22222222-2222-2222-2222-222222222222';

    const partyData = {
      id: partyId,
      name: 'Compañía Analítica',
      ownerUserId: dmUserId,
      createdAt: new Date().toISOString(),
      members: [],
      partyMembers: [
        {
          id: 'pm-dm',
          partyId,
          userId: dmUserId,
          role: 'DungeonMaster',
          inGameName: 'Dungeon Master',
          joinedAt: new Date().toISOString(),
        },
        {
          id: 'pm-player',
          partyId,
          userId: playerUserId,
          role: 'Player',
          inGameName: 'Valeros',
          joinedAt: new Date().toISOString(),
        },
      ],
    };

    const initialCombatState = {
      partyId,
      partyName: 'Compañía Analítica',
      status: 'InProgress',
      currentRound: 2,
      currentTurnIndex: 0,
      combatants: [
        {
          id: 'hero-valeros',
          name: 'Valeros',
          initiative: 18,
          maxHp: 30,
          currentHp: 30,
          armorClass: 16,
          isPlayerCharacter: true,
          isVisibleToPlayers: true,
          assignedPlayerUserId: playerUserId,
          conditions: null,
          sortOrder: 0,
        },
        {
          id: 'hero-lyra',
          name: 'Lyra',
          initiative: 14,
          maxHp: 24,
          currentHp: 0,
          armorClass: 14,
          isPlayerCharacter: true,
          isVisibleToPlayers: true,
          assignedPlayerUserId: null,
          conditions: null,
          sortOrder: 1,
        },
        {
          id: 'monster-goblin-1',
          name: 'Goblin Arquero',
          initiative: 10,
          maxHp: 15,
          currentHp: 15,
          armorClass: 13,
          isPlayerCharacter: false,
          isVisibleToPlayers: true,
          assignedPlayerUserId: null,
          conditions: null,
          sortOrder: 2,
        },
        {
          id: 'monster-hidden-1',
          name: 'Asesino Oculto',
          initiative: 9,
          maxHp: 25,
          currentHp: 25,
          armorClass: 15,
          isPlayerCharacter: false,
          isVisibleToPlayers: false,
          assignedPlayerUserId: null,
          conditions: null,
          sortOrder: 3,
        },
      ],
    };

    const setupContext = async (userId: string, email: string, displayName: string) => {
      const ctx = await browser.newContext();
      const page = await ctx.newPage();

      await page.route('**/api/v1/parties**', async (route) => {
        const url = route.request().url();
        const isSingleParty = url.includes(`/api/v1/parties/${partyId}`);
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify(isSingleParty ? partyData : [partyData]),
        });
      });
      await page.route('**/api/v1/creatures**', async (route) => {
        await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
      });
      await page.route('**/api/ingestion/**', async (route) => {
        await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
      });
      await page.route('**/api/v1/weaponmasteries**', async (route) => {
        await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
      });

      await page.addInitScript(
        ({ partyData, combatState, userId, email, displayName }) => {
          window.localStorage.setItem(
            'sparnarok_auth',
            JSON.stringify({ id: userId, email, displayName, token: `jwt-${userId}` })
          );
          window.localStorage.setItem('sparnarok_parties', JSON.stringify([partyData]));
          window.localStorage.setItem(`sparnarok_combat_${partyData.id}`, JSON.stringify(combatState));
        },
        { partyData, combatState: initialCombatState, userId, email, displayName }
      );

      return { ctx, page };
    };

    const dm = await setupContext(dmUserId, 'dm@analytics.dnd', 'DM');
    const player = await setupContext(playerUserId, 'valeros@analytics.dnd', 'Valeros');

    try {
      // 1. DM abre Modo Partida -> Live Combat
      await dm.page.goto('/');
      await dm.page.locator('#tab-simulation-btn').click();
      await dm.page.locator('#open-live-session-btn').click();
      await expect(dm.page.locator('#live-session-modal-backdrop')).toBeVisible();
      await dm.page.locator('#live-session-party-select').selectOption({ label: 'Compañía Analítica' });

      const dmAnalytics = dm.page.locator('#live-combat-analytics-panel');
      await expect(dmAnalytics).toBeVisible();
      await expect(dmAnalytics).toContainText('40/40 (100%)');
      await expect(dmAnalytics).toContainText('#2');

      // 2. DM activa Concentración y Envenenado en Valeros
      const valerosStatusBar = dm.page.getByTestId('combatant-status-bar-hero-valeros');
      await valerosStatusBar.getByRole('button', { name: /\+ (Estados|Conditions)/i }).click();
      await valerosStatusBar.getByRole('button', { name: /Concentración|Concentrating/i }).click();
      await valerosStatusBar.getByRole('button', { name: /Envenenado|Poisoned/i }).click();

      await expect(valerosStatusBar).toContainText(/Concentración|Concentrating/i);
      await expect(valerosStatusBar).toContainText(/Envenenado|Poisoned/i);

      // 3. DM aplica -5 HP a Valeros -> aparece alerta de Concentración CD 10
      const valerosRow = dm.page.getByTestId('combatant-row-hero-valeros');
      await valerosRow.getByRole('button', { name: '-5' }).click();

      const concAlert = dm.page.locator('#concentration-check-alert');
      await expect(concAlert).toBeVisible();
      await expect(concAlert).toContainText('CD 10');

      // 4. DM verifica Death Saves en Lyra (0 HP) e incrementa éxitos
      const lyraStatusBar = dm.page.getByTestId('combatant-status-bar-hero-lyra');
      await expect(lyraStatusBar).toContainText('✓ 0/3');
      await lyraStatusBar.getByRole('button', { name: '+1' }).first().click();
      await expect(lyraStatusBar).toContainText('✓ 1/3');

      // 5. Jugador abre Modo Partida -> ve analítica redactada (sin Pool HP Enemigo ni ocultos)
      await player.page.goto('/');
      await player.page.locator('#tab-simulation-btn').click();
      await player.page.locator('#open-live-session-btn').click();
      await expect(player.page.locator('#live-session-modal-backdrop')).toBeVisible();
      await player.page.locator('#live-session-party-select').selectOption({ label: 'Compañía Analítica' });
      await expect(player.page.locator('#user-party-role-badge')).toContainText(/Jugador|Player/i);

      const playerAnalytics = player.page.locator('#live-combat-analytics-panel');
      await expect(playerAnalytics).toBeVisible();
      await expect(playerAnalytics).not.toContainText('40/40');
      await expect(playerAnalytics).not.toContainText('Pool HP Enemigo');
    } finally {
      await dm.ctx.close();
      await player.ctx.close();
    }
  });
});
