import { test, expect, type Page } from '@playwright/test';

const USER_ID = '11111111-1111-1111-1111-111111111111';
const PARTY_ID = 'party-live-sheet-e2e';

const heroThalion = {
  id: '11111111-2222-3333-4444-555555555501',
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
      creatureId: '11111111-2222-3333-4444-555555555501',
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

const heroLyra = {
  id: '11111111-2222-3333-4444-555555555502',
  name: 'Lyra',
  size: 'Medium',
  type: 'Humanoid',
  alignment: 'Neutral Good',
  challengeRating: 5,
  level: 5,
  archetype: 'Warlock Eldritch Blast',
  speedFeet: 30,
  proficiencyBonus: 3,
  effectiveArmorClass: 14,
  abilityScores: {
    strength: 8, strengthModifier: -1,
    dexterity: 14, dexterityModifier: 2,
    constitution: 12, constitutionModifier: 1,
    intelligence: 14, intelligenceModifier: 2,
    wisdom: 12, wisdomModifier: 1,
    charisma: 18, charismaModifier: 4,
  },
  hitPoints: { max: 32, current: 32, temporary: 0 },
  armorClass: { base: 14, shieldBonus: 0, allowsDexterityModifier: true, maxDexterityModifier: null },
  actions: [
    {
      id: 'act-lyra-blast',
      creatureId: '11111111-2222-3333-4444-555555555502',
      name: 'Eldritch Blast',
      type: 'Action',
      description: 'Ranged Spell Attack',
      isAttack: true,
      attackBonus: 7,
      reachOrRangeFeet: 120,
      damageFormula: '1d10+4',
      damageType: 'Force',
      attackModifierAbility: 'Charisma',
      associatedMasteryId: null,
    },
  ],
  knownMasteries: [],
  isPlayerCharacter: true,
  ownerUserId: USER_ID,
};

async function setupMocks(page: Page) {
  await page.addInitScript(({ uid, partyId }) => {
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
      `sparnarok_campaign_clock_${partyId}`,
      JSON.stringify({ day: 1, hour: 8, minute: 0, weather: 'clear' })
    );
    window.localStorage.setItem(
      `sparnarok_combat_${partyId}`,
      JSON.stringify({
        partyId,
        partyName: 'Compañía del Fénix',
        status: 'InProgress',
        currentRound: 2,
        currentTurnIndex: 0,
        combatants: [
          {
            id: '11111111-2222-3333-4444-555555555501',
            name: 'Thalion',
            initiative: 18,
            maxHp: 44,
            currentHp: 15,
            armorClass: 18,
            isPlayerCharacter: true,
            isVisibleToPlayers: true,
            assignedPlayerUserId: uid,
            conditions: 'Poisoned',
          },
        ],
      })
    );
  }, { uid: USER_ID, partyId: PARTY_ID });

  await page.route('**/api/auth/me', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ id: USER_ID, email: 'dm@sparnarok.dnd', displayName: 'DM Franco' }),
    });
  });

  await page.route('**/api/v1/creatures', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify([heroThalion, heroLyra]),
    });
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
          inviteToken: 'inv-live-sheet',
          createdAt: '2026-01-01T00:00:00Z',
          members: [heroThalion, heroLyra],
          partyMembers: [
            {
              id: 'pm-1',
              partyId: PARTY_ID,
              userId: USER_ID,
              role: 'DungeonMaster',
              inGameName: 'DM Franco',
              joinedAt: '2026-01-01T00:00:00Z',
            },
          ],
        },
      ]),
    });
  });

  await page.route('**/api/v1/encounters**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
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
}

test.describe('Live Character Sheet & Short/Long Rest', () => {
  test('switches characters, rolls attack into Live Combat Log, and executes Long Rest restoring HP and advancing clock +8h', async ({ page }) => {
    await setupMocks(page);
    await page.goto('/');

    // 1. Abrir Modo Partida en Vivo
    await page.locator('#nav-open-live-session-btn').click();
    await expect(page.locator('#live-session-modal-backdrop')).toBeVisible();

    // 2. Ir a la pestaña Mi Ficha / Descanso
    await page.locator('#tab-live-sheet').click();
    await expect(page.getByTestId('live-character-sheet-panel')).toBeVisible();
    await expect(page.getByTestId('live-sheet-current-hp')).toHaveText('15');

    // 3. Cambiar al segundo personaje (Lyra), activar Ventaja y tirar Eldritch Blast
    await page.getByTestId(`sheet-hero-tab-${heroLyra.id}`).click();
    await expect(page.getByTestId('live-sheet-active-hero-name')).toContainText('Lyra');

    await page.getByTestId('roll-mode-advantage').click();
    await page.getByTestId('roll-attack-act-lyra-blast').click();
    await expect(page.getByTestId('live-sheet-recent-rolls')).toContainText('Lyra');
    await expect(page.getByTestId('live-sheet-recent-rolls')).toContainText('Eldritch Blast');

    // 4. Volver a Thalion y ejecutar Descanso Largo (+8h)
    await page.getByTestId(`sheet-hero-tab-${heroThalion.id}`).click();
    await page.getByTestId('long-rest-btn').click();
    await page.locator('#confirm-dialog-confirm-btn').click();

    // Verificar que HP de Thalion volvió a 44/44
    await expect(page.getByTestId('live-sheet-current-hp')).toHaveText('44');

    // 5. Volver a la pestaña Tracker y verificar que el Combat Log muestra la tirada de Lyra y el Descanso Largo
    await page.locator('#tab-live-combat').click();
    const combatLog = page.getByTestId('live-combat-log-panel');
    await expect(combatLog).toContainText('Eldritch Blast');
    await expect(combatLog).toContainText(/Descanso Largo/i);

    // Verificar que el reloj avanzó de 08:00 a 16:00
    const clockHour = await page.evaluate((pid) => {
      const raw = window.localStorage.getItem(`sparnarok_campaign_clock_${pid}`);
      return raw ? JSON.parse(raw).hour : null;
    }, PARTY_ID);
    expect(clockHour).toBe(16);
  });
});
