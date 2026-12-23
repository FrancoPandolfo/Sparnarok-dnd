import { test, expect, type Page } from '@playwright/test';

const USER_ID = '11111111-1111-1111-1111-111111111111';
const PARTY_ID = 'party-natural-turn-e2e';
const HERO_ID = '11111111-2222-3333-4444-555555555501';

const heroThalion = {
  id: HERO_ID,
  name: 'Thalion',
  size: 'Medium',
  type: 'Humanoid',
  alignment: 'Lawful Good',
  challengeRating: 5,
  level: 5,
  archetype: 'Paladin 2H',
  speedFeet: 30,
  proficiencyBonus: 3,
  effectiveArmorClass: 18,
  abilityScores: {
    strength: 18, strengthModifier: 4,
    dexterity: 10, dexterityModifier: 0,
    constitution: 14, constitutionModifier: 2,
    intelligence: 10, intelligenceModifier: 0,
    wisdom: 12, wisdomModifier: 1,
    charisma: 16, charismaModifier: 3,
  },
  hitPoints: { max: 44, current: 44, temporary: 0 },
  armorClass: { base: 18, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
  actions: [
    {
      id: 'act-thalion-sword',
      creatureId: HERO_ID,
      name: 'Espada Larga',
      type: 'Action',
      description: 'Melee Weapon Attack',
      isAttack: true,
      attackBonus: 7,
      reachOrRangeFeet: 5,
      damageFormula: '1d8+4',
      damageType: 'Slashing',
      attackModifierAbility: 'Strength',
      associatedMasteryId: null,
    },
  ],
  knownMasteries: [],
  isPlayerCharacter: true,
  ownerUserId: USER_ID,
};

async function setupMocks(page: Page) {
  await page.addInitScript(({ uid, partyId, heroId }) => {
    window.localStorage.setItem(
      'sparnarok_auth',
      JSON.stringify({
        id: uid,
        email: 'dm@sparnarok.dnd',
        displayName: 'DM Franco',
        token: 'mock-jwt-token',
      })
    );
    window.localStorage.setItem('i18nextLng', 'es');
    window.localStorage.setItem(
      `sparnarok_combat_${partyId}`,
      JSON.stringify({
        partyId,
        partyName: 'Compañía del Fénix',
        status: 'InProgress',
        currentRound: 1,
        currentTurnIndex: 0,
        combatants: [
          {
            id: heroId,
            name: 'Thalion',
            initiative: 18,
            maxHp: 44,
            currentHp: 44,
            armorClass: 18,
            isPlayerCharacter: true,
            isVisibleToPlayers: true,
            assignedPlayerUserId: uid,
            conditions: null,
          },
          {
            id: 'enemy-dragon-1',
            name: 'Adult White Dragon',
            initiative: 14,
            maxHp: 200,
            currentHp: 200,
            armorClass: 18,
            isPlayerCharacter: false,
            isVisibleToPlayers: true,
            assignedPlayerUserId: null,
            conditions: null,
          },
        ],
      })
    );
  }, { uid: USER_ID, partyId: PARTY_ID, heroId: HERO_ID });

  await page.route('**/api/auth/me', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ userId: USER_ID, email: 'dm@sparnarok.dnd', displayName: 'DM Franco' }),
    });
  });

  await page.route('**/api/v1/creatures', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([heroThalion]) });
  });

  await page.route('**/api/v1/parties', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify([
        {
          id: PARTY_ID,
          name: 'Compañía del Fénix',
          ownerUserId: USER_ID,
          inviteToken: 'inv-nt-e2e',
          createdAt: '2026-12-23T00:00:00Z',
          members: [heroThalion],
          partyMembers: [
            {
              id: 'pm-1',
              partyId: PARTY_ID,
              userId: USER_ID,
              role: 'DungeonMaster',
              inGameName: 'DM Franco',
              joinedAt: '2026-12-23T00:00:00Z',
            },
          ],
        },
      ]),
    });
  });

  await page.route('**/api/v1/encounters**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '[]' }));
  await page.route('**/api/v1/weapons**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '[]' }));
  await page.route('**/api/v1/weaponmasteries**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '[]' }));
  await page.route('**/api/ingestion/**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '[]' }));
  await page.route('**/health**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '{"status":"Healthy"}' }));
  await page.route('**/hubs/**', (r) => r.abort());
}

test.describe('Phase D: Natural Turn Logger & Condition Warnings (STUNNED)', () => {
  test('logs Spanish turn damage + stunneado, displays STUNNED warning in Live Sheet, and confirms before attacking', async ({
    page,
  }) => {
    await setupMocks(page);
    await page.goto('/');

    // 1. Abrir Modo Partida en Vivo
    await page.locator('#nav-open-live-session-btn').click();
    await expect(page.getByTestId('natural-turn-logger-panel')).toBeVisible();

    // 2. Escribir turno en español natural
    await page.fill('#natural-turn-input', 'Thalion se comió 14 de daño y está stunneado');
    await page.click('#natural-turn-parse-btn');

    await expect(page.getByTestId('natural-turn-preview')).toContainText('-14 HP');
    await expect(page.getByTestId('natural-turn-preview')).toContainText('+Stunned');

    // 3. Aplicar al combate y verificar pill STUNNED en la fila del Tracker
    await page.click('#natural-turn-apply-btn');
    await expect(page.getByTestId(`blocking-pill-${HERO_ID}`)).toContainText('STUNNED');

    // 4. Ir a Mi Ficha y verificar HP actualizado (30/44) y banner rojo de STUNNED
    await page.click('#tab-live-sheet');
    await expect(page.getByTestId('live-sheet-current-hp')).toHaveText('30');
    await expect(page.getByTestId('sheet-blocking-warning')).toContainText('STUNNED');

    // 5. Intentar atacar estando Stunned -> aparece ConfirmProvider advirtiendo
    await page.getByTestId('roll-attack-act-thalion-sword').click();
    await expect(page.locator('#confirm-dialog-confirm-btn')).toBeVisible();
    await page.locator('#confirm-dialog-confirm-btn').click();

    // 6. Tras confirmar, la tirada se registra en Recent Rolls
    await expect(page.getByTestId('live-sheet-recent-rolls')).toContainText('Espada Larga');
  });
});
