import { test, expect, type Page } from '@playwright/test';

const DM_USER_ID = '11111111-1111-1111-1111-111111111111';
const PLAYER_USER_ID = '22222222-2222-2222-2222-222222222222';
const PARTY_ID = '33333333-3333-3333-3333-333333333333';

interface MockEntry {
  id: string;
  partyId: string;
  authorUserId: string;
  category: string;
  title: string;
  contentMarkdown: string;
  status: string;
  isVisibleToPlayers: boolean;
  tags: string | null;
  createdAt: string;
  updatedAt: string;
}

async function setupBaseMocks(page: Page, role: 'DungeonMaster' | 'Player') {
  const userId = role === 'DungeonMaster' ? DM_USER_ID : PLAYER_USER_ID;

  await page.addInitScript(({ uid }) => {
    window.localStorage.setItem(
      'sparnarok_auth',
      JSON.stringify({
        id: uid,
        email: 'user@sparnarok.dnd',
        displayName: 'Test User',
        token: 'mock-jwt-token',
      })
    );
    window.localStorage.setItem('i18nextLng', 'es');
  }, { uid: userId });

  await page.route('**/api/auth/me', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ userId, email: 'user@sparnarok.dnd', displayName: 'Test User' }),
    });
  });

  await page.route('**/api/v1/creatures', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify([]),
    });
  });

  await page.route('**/api/v1/encounters**', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify([]),
    });
  });

  await page.route('**/api/v1/weapons**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
  });
  await page.route('**/api/v1/weaponmasteries**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
  });
  await page.route('**/api/ingestion/**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
  });
  await page.route('**/health**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '{"status":"Healthy"}' });
  });

  await page.route('**/api/v1/parties', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify([
        {
          id: PARTY_ID,
          name: 'Crónicas de Sparnarok',
          ownerUserId: DM_USER_ID,
          inviteToken: 'inv-journal-e2e',
          createdAt: '2026-12-22T00:00:00Z',
          members: [],
          partyMembers: [
            {
              id: 'pm-dm',
              partyId: PARTY_ID,
              userId: DM_USER_ID,
              role: 'DungeonMaster',
              inGameName: 'DM Franco',
              joinedAt: '2026-12-22T00:00:00Z',
            },
            {
              id: 'pm-player',
              partyId: PARTY_ID,
              userId: PLAYER_USER_ID,
              role: 'Player',
              inGameName: 'Lyra',
              joinedAt: '2026-12-22T00:00:00Z',
            },
          ],
          allowPlayerJournalContributions: false,
          allowedPlayerJournalCategories: ['Npc', 'Location', 'Quest', 'Lore'],
        },
      ]),
    });
  });

  await page.route('**/hubs/**', async (route) => {
    await route.abort();
  });
}

test.describe('Phase 4: Campaign Journal UI, RBAC Reveal & Resilience', () => {
  test('DM can create a hidden entry, reveal it to players, and configure player contribution permissions', async ({
    page,
  }) => {
    await setupBaseMocks(page, 'DungeonMaster');

    const entries: MockEntry[] = [];
    let allowPlayers = false;
    let allowedCategories = ['Npc', 'Location', 'Quest', 'Lore'];

    await page.route(`**/api/v1/parties/${PARTY_ID}/journal**`, async (route) => {
      const req = route.request();
      const method = req.method();
      const url = req.url();

      if (method === 'GET') {
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            partyId: PARTY_ID,
            partyName: 'Crónicas de Sparnarok',
            isDungeonMaster: true,
            allowPlayerJournalContributions: allowPlayers,
            allowedPlayerJournalCategories: allowedCategories,
            page: 1,
            pageSize: 20,
            totalCount: entries.length,
            items: entries,
          }),
        });
        return;
      }

      if (method === 'POST') {
        const body = req.postDataJSON();
        const created: MockEntry = {
          id: `entry-${entries.length + 1}`,
          partyId: PARTY_ID,
          authorUserId: DM_USER_ID,
          category: body.category,
          title: body.title,
          contentMarkdown: body.contentMarkdown,
          status: body.status || 'Active',
          isVisibleToPlayers: Boolean(body.isVisibleToPlayers),
          tags: body.tags ?? null,
          createdAt: '2026-12-22T12:00:00Z',
          updatedAt: '2026-12-22T12:00:00Z',
        };
        entries.unshift(created);
        await route.fulfill({
          status: 201,
          contentType: 'application/json',
          body: JSON.stringify(created),
        });
        return;
      }

      if (method === 'PATCH' && url.endsWith('/visibility')) {
        const body = req.postDataJSON();
        const entry = entries[0];
        entry.isVisibleToPlayers = Boolean(body.isVisibleToPlayers);
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify(entry),
        });
        return;
      }

      await route.continue();
    });

    await page.route(`**/api/v1/parties/${PARTY_ID}/journal-settings`, async (route) => {
      const body = route.request().postDataJSON();
      allowPlayers = Boolean(body.allowPlayerJournalContributions);
      allowedCategories = body.allowedPlayerJournalCategories ?? allowedCategories;
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          partyId: PARTY_ID,
          allowPlayerJournalContributions: allowPlayers,
          allowedPlayerJournalCategories: allowedCategories,
        }),
      });
    });

    await page.goto('/');
    await page.locator('#nav-open-live-session-btn').click();
    await expect(page.locator('#tab-campaign-journal')).toBeVisible();
    await page.click('#tab-campaign-journal');

    await expect(page.locator('#campaign-journal-panel')).toBeVisible();
    await expect(page.getByTestId('journal-empty-state')).toBeVisible();

    // Create hidden Quest entry
    await page.click('#journal-new-entry-btn');
    await page.selectOption('#journal-form-category', 'Quest');
    await page.fill('#journal-form-title', 'La Corona de Ceniza');
    await page.fill('#journal-form-tags', 'acto-1, corona');
    await page.fill('#journal-form-content', '# Objetivo\n- Recuperar la corona del volcán');
    await page.click('#journal-save-entry-btn');

    await expect(page.getByTestId('journal-entry-detail')).toContainText('La Corona de Ceniza');
    await expect(page.locator('#journal-toggle-visibility-btn')).toContainText('Revelar a Jugadores');

    // Reveal to players
    await page.click('#journal-toggle-visibility-btn');
    await expect(page.locator('#journal-toggle-visibility-btn')).toContainText('Ocultar');

    // Configure player permissions
    await page.click('#journal-settings-toggle-btn');
    await expect(page.locator('#journal-settings-panel')).toBeVisible();
    await page.check('#journal-allow-players-checkbox');
    await page.click('#journal-save-settings-btn');
    await expect(page.locator('#journal-settings-panel')).toBeHidden();
  });

  test('Player sees revealed entries, respects RBAC, and recovers from load error via Retry', async ({
    page,
  }) => {
    await setupBaseMocks(page, 'Player');

    let failFirstGet = true;
    const entries: MockEntry[] = [
      {
        id: 'entry-revealed-1',
        partyId: PARTY_ID,
        authorUserId: DM_USER_ID,
        category: 'Lore',
        title: 'Tratado de los Cinco Reinos',
        contentMarkdown: 'Firmado hace tres siglos.',
        status: 'Active',
        isVisibleToPlayers: true,
        tags: 'historia',
        createdAt: '2026-12-22T12:00:00Z',
        updatedAt: '2026-12-22T12:00:00Z',
      },
    ];

    await page.route(`**/api/v1/parties/${PARTY_ID}/journal**`, async (route) => {
      const req = route.request();
      if (req.method() === 'GET') {
        if (failFirstGet) {
          failFirstGet = false;
          await route.fulfill({
            status: 500,
            contentType: 'application/problem+json',
            body: JSON.stringify({
              title: 'Error interno',
              detail: 'Fallo temporal consultando el Diario.',
              status: 500,
            }),
          });
          return;
        }

        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            partyId: PARTY_ID,
            partyName: 'Crónicas de Sparnarok',
            isDungeonMaster: false,
            allowPlayerJournalContributions: true,
            allowedPlayerJournalCategories: ['Npc', 'Lore'],
            page: 1,
            pageSize: 20,
            totalCount: entries.length,
            items: entries,
          }),
        });
        return;
      }

      if (req.method() === 'POST') {
        const body = req.postDataJSON();
        const created: MockEntry = {
          id: 'entry-player-1',
          partyId: PARTY_ID,
          authorUserId: PLAYER_USER_ID,
          category: body.category,
          title: body.title,
          contentMarkdown: body.contentMarkdown,
          status: body.status || 'Active',
          isVisibleToPlayers: true,
          tags: body.tags ?? null,
          createdAt: '2026-12-22T13:00:00Z',
          updatedAt: '2026-12-22T13:00:00Z',
        };
        entries.unshift(created);
        await route.fulfill({
          status: 201,
          contentType: 'application/json',
          body: JSON.stringify(created),
        });
        return;
      }

      await route.continue();
    });

    await page.goto('/');
    await page.locator('#nav-open-live-session-btn').click();
    await page.click('#tab-campaign-journal');

    // First load fails -> inline error + Retry button
    await expect(page.getByTestId('journal-load-error')).toBeVisible();
    await page.click('#journal-retry-btn');

    // Recovers cleanly
    await expect(page.getByTestId('journal-load-error')).toBeHidden();
    await expect(page.getByTestId('journal-entry-detail')).toContainText('Tratado de los Cinco Reinos');

    // Player cannot see DM controls
    await expect(page.locator('#journal-settings-toggle-btn')).toHaveCount(0);
    await expect(page.locator('#journal-toggle-visibility-btn')).toHaveCount(0);
    await expect(page.locator('#journal-edit-entry-btn')).toHaveCount(0);

    // Player creates own NPC entry
    await page.click('#journal-new-entry-btn');
    await page.selectOption('#journal-form-category', 'Npc');
    await page.fill('#journal-form-title', 'Mercader Garrick');
    await page.fill('#journal-form-content', 'Vende pociones en el puerto.');
    await page.click('#journal-save-entry-btn');

    await expect(page.getByTestId('journal-entry-detail')).toContainText('Mercader Garrick');
    await expect(page.locator('#journal-edit-entry-btn')).toBeVisible();
  });
});
