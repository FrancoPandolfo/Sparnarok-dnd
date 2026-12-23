import { test, expect, type Page } from '@playwright/test';

const USER_ID = '11111111-1111-1111-1111-111111111111';
const PARTY_ID = '22222222-2222-2222-2222-222222222222';
const HERO_ID = '33333333-3333-3333-3333-333333333333';

const heroJudope = {
  id: HERO_ID,
  name: 'Judope',
  size: 'Medium',
  type: 'Humanoid',
  alignment: 'Chaotic Good',
  challengeRating: 6,
  level: 6,
  archetype: 'Rogue Sneak Attack',
  speedFeet: 30,
  proficiencyBonus: 3,
  effectiveArmorClass: 16,
  abilityScores: {
    strength: 10, strengthModifier: 0,
    dexterity: 18, dexterityModifier: 4,
    constitution: 14, constitutionModifier: 2,
    intelligence: 12, intelligenceModifier: 1,
    wisdom: 12, wisdomModifier: 1,
    charisma: 14, charismaModifier: 2,
  },
  hitPoints: { max: 45, current: 30, temporary: 0 },
  armorClass: { base: 16, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
  actions: [],
  knownMasteries: [],
  isPlayerCharacter: true,
  ownerUserId: USER_ID,
};

async function setupMocks(page: Page) {
  let exaltActive = false;

  const getEffects = () => [
    {
      id: 'eff-dagas',
      creatureId: HERO_ID,
      name: 'Dagas Exaltadas',
      kind: 'Exaltation',
      description: 'Exalta las dagas durante el combate.',
      isActive: exaltActive,
      exhaustionOnEnd: 1,
      turnTrigger: 'None',
      triggerEffectType: 'None',
      triggerFormula: null,
      createdAt: '2026-12-23T00:00:00Z',
      updatedAt: '2026-12-23T00:00:00Z',
    },
    {
      id: 'eff-regen',
      creatureId: HERO_ID,
      name: 'Anillo de Regeneración',
      kind: 'ItemEffect',
      description: 'Curate al principio de turno.',
      isActive: true,
      exhaustionOnEnd: 0,
      turnTrigger: 'StartOfTurn',
      triggerEffectType: 'Heal',
      triggerFormula: '5',
      createdAt: '2026-12-23T00:00:00Z',
      updatedAt: '2026-12-23T00:00:00Z',
    },
  ];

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
        partyName: 'Compañía de Judope',
        status: 'InProgress',
        currentRound: 1,
        currentTurnIndex: 0,
        combatants: [
          {
            id: 'enemy-1',
            name: 'Goblin Boss',
            initiative: 20,
            maxHp: 21,
            currentHp: 21,
            armorClass: 15,
            isPlayerCharacter: false,
            isVisibleToPlayers: true,
            assignedPlayerUserId: null,
            conditions: null,
          },
          {
            id: heroId,
            name: 'Judope',
            initiative: 15,
            maxHp: 45,
            currentHp: 30,
            armorClass: 16,
            isPlayerCharacter: true,
            isVisibleToPlayers: true,
            assignedPlayerUserId: uid,
            conditions: null,
          },
        ],
      })
    );
  }, { uid: USER_ID, partyId: PARTY_ID, heroId: HERO_ID });

  await page.route('**/api/auth/me', (r) =>
    r.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ userId: USER_ID, email: 'dm@sparnarok.dnd', displayName: 'DM Franco' }),
    })
  );
  await page.route('**/api/v1/creatures', (r) =>
    r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([heroJudope]) })
  );
  await page.route('**/api/v1/parties', (r) =>
    r.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify([
        {
          id: PARTY_ID,
          name: 'Compañía de Judope',
          ownerUserId: USER_ID,
          inviteToken: 'inv-ce-e2e',
          createdAt: '2026-12-23T00:00:00Z',
          members: [heroJudope],
          partyMembers: [
            { id: 'pm-1', partyId: PARTY_ID, userId: USER_ID, role: 'DungeonMaster', inGameName: 'DM Franco', joinedAt: '2026-12-23T00:00:00Z' },
          ],
        },
      ]),
    })
  );

  await page.route(`**/api/v1/creatures/${HERO_ID}/custom-effects`, (r) =>
    r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(getEffects()) })
  );
  await page.route(`**/api/v1/parties/${PARTY_ID}/custom-effects`, (r) =>
    r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(getEffects()) })
  );
  await page.route(`**/api/v1/creatures/${HERO_ID}/custom-effects/eff-dagas/activate`, (r) => {
    exaltActive = true;
    return r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(getEffects()[0]) });
  });
  await page.route(`**/api/v1/creatures/${HERO_ID}/custom-effects/eff-dagas/end`, (r) => {
    exaltActive = false;
    return r.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ effect: getEffects()[0], exhaustionDeltaAdded: 1 }),
    });
  });

  await page.route('**/api/v1/encounters**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '[]' }));
  await page.route('**/api/v1/weapons**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '[]' }));
  await page.route('**/api/v1/weaponmasteries**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '[]' }));
  await page.route('**/api/ingestion/**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '[]' }));
  await page.route('**/health**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '{"status":"Healthy"}' }));
  await page.route('**/hubs/**', (r) => r.abort());
}

test.describe('Phase C: Campaign Custom Effects (Exaltation + Exhaustion & StartOfTurn Trigger)', () => {
  test('Judope activates and ends Exaltation gaining +1 Exhaustion, then receives StartOfTurn Heal trigger on turn advance', async ({
    page,
  }) => {
    await setupMocks(page);
    await page.goto('/');

    // 1. Abrir Modo Partida e ir a Mi Ficha
    await page.locator('#nav-open-live-session-btn').click();
    await page.click('#tab-live-sheet');
    await expect(page.getByTestId('creature-custom-effects-panel')).toBeVisible();

    // 2. Activar Exaltación -> aparece badge EXALTADO
    await page.getByTestId('activate-effect-btn-eff-dagas').click();
    await expect(page.getByTestId('sheet-exalted-badge')).toBeVisible();

    // 3. Terminar Exaltación -> confirmar -> aparece banner Agotamiento Nivel 1 (-2 a pruebas d20)
    await page.getByTestId('end-effect-btn-eff-dagas').click();
    await page.locator('#confirm-dialog-confirm-btn').click();
    await expect(page.getByTestId('sheet-exhaustion-banner')).toContainText('Nivel 1');

    // 4. Volver al Tracker -> avanzar turno a Judope -> aparece banner StartOfTurn Heal -> aplicar cura +5 HP (30 -> 35)
    await page.click('#tab-live-combat');
    await page.locator('#next-turn-btn').click();
    await expect(page.getByTestId('turn-trigger-banner')).toContainText('Anillo de Regeneración');
    await page.getByTestId('apply-turn-trigger-eff-regen').click();
    await expect(page.getByTestId('turn-trigger-banner')).toBeHidden();

    // Verificar en Mi Ficha que HP subió de 30 a 35
    await page.click('#tab-live-sheet');
    await expect(page.getByTestId('live-sheet-current-hp')).toHaveText('35');
  });
});
