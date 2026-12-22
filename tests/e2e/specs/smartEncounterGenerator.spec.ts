import { test, expect, type Page } from '@playwright/test';

const USER_ID = '11111111-1111-1111-1111-111111111111';
const PARTY_ID = 'party-smart-gen-e2e';

const heroThalion = {
  id: 'hero-gen-1',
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
    strength: 16, strengthModifier: 3,
    dexterity: 10, dexterityModifier: 0,
    constitution: 14, constitutionModifier: 2,
    intelligence: 10, intelligenceModifier: 0,
    wisdom: 12, wisdomModifier: 1,
    charisma: 16, charismaModifier: 3,
  },
  hitPoints: { max: 44, current: 44, temporary: 0 },
  armorClass: { base: 18, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
  actions: [],
  knownMasteries: [],
  isPlayerCharacter: true,
  ownerUserId: USER_ID,
};

const mockCatalog = [
  heroThalion,
  {
    id: 'mon-undead-1',
    name: 'Ghoul Stalker',
    size: 'Medium',
    type: 'Undead',
    alignment: 'Chaotic Evil',
    challengeRating: 1,
    speedFeet: 30,
    proficiencyBonus: 2,
    effectiveArmorClass: 12,
    abilityScores: {
      strength: 13, strengthModifier: 1,
      dexterity: 15, dexterityModifier: 2,
      constitution: 10, constitutionModifier: 0,
      intelligence: 7, intelligenceModifier: -2,
      wisdom: 10, wisdomModifier: 0,
      charisma: 6, charismaModifier: -2,
    },
    hitPoints: { max: 22, current: 22, temporary: 0 },
    armorClass: { base: 12, shieldBonus: 0, allowsDexterityModifier: true, maxDexterityModifier: null },
    actions: [],
    knownMasteries: [],
    isPlayerCharacter: false,
  },
  {
    id: 'mon-undead-2',
    name: 'Wight Captain',
    size: 'Medium',
    type: 'Undead',
    alignment: 'Neutral Evil',
    challengeRating: 3,
    speedFeet: 30,
    proficiencyBonus: 2,
    effectiveArmorClass: 14,
    abilityScores: {
      strength: 15, strengthModifier: 2,
      dexterity: 14, dexterityModifier: 2,
      constitution: 16, constitutionModifier: 3,
      intelligence: 10, intelligenceModifier: 0,
      wisdom: 13, wisdomModifier: 1,
      charisma: 15, charismaModifier: 2,
    },
    hitPoints: { max: 45, current: 45, temporary: 0 },
    armorClass: { base: 14, shieldBonus: 0, allowsDexterityModifier: true, maxDexterityModifier: 2 },
    actions: [],
    knownMasteries: [],
    isPlayerCharacter: false,
  },
  {
    id: 'mon-dragon-1',
    name: 'Ancient Red Dragon',
    size: 'Gargantuan',
    type: 'Dragon',
    alignment: 'Chaotic Evil',
    challengeRating: 24,
    speedFeet: 40,
    proficiencyBonus: 7,
    effectiveArmorClass: 22,
    abilityScores: {
      strength: 30, strengthModifier: 10,
      dexterity: 10, dexterityModifier: 0,
      constitution: 29, constitutionModifier: 9,
      intelligence: 18, intelligenceModifier: 4,
      wisdom: 15, wisdomModifier: 2,
      charisma: 23, charismaModifier: 6,
    },
    hitPoints: { max: 546, current: 546, temporary: 0 },
    armorClass: { base: 22, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
    actions: [],
    knownMasteries: [],
    isPlayerCharacter: false,
  },
];

async function setupMocks(page: Page) {
  await page.addInitScript((uid) => {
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
  }, USER_ID);

  await page.route('**/api/auth/me', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ id: USER_ID, email: 'dm@sparnarok.dnd', displayName: 'DM Franco' }),
    });
  });

  await page.route('**/api/v1/creatures', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(mockCatalog) });
  });

  await page.route('**/api/v1/parties', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify([
        {
          id: PARTY_ID,
          name: 'Guardia del Alba',
          ownerUserId: USER_ID,
          inviteToken: 'inv-smart-gen',
          createdAt: '2026-01-01T00:00:00Z',
          members: [heroThalion],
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

  await page.route('**/api/v1/parties/*/encounters**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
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

test.describe('Smart Encounter Generator & One-Click Live Session Launch', () => {
  test('filters by type and CR, validates CR order, generates balanced Undead encounter, and launches directly to Live Session', async ({ page }) => {
    await setupMocks(page);
    await page.goto('/');

    // 1. Abrir pestaña Simulador Táctico
    await page.locator('#tab-simulation-btn').click();
    await expect(page.getByTestId('encounter-gen-filters-bar')).toBeVisible();

    // 2. Seleccionar la Party real (carga Thalion automáticamente en Equipo A)
    await page.locator('#saved-party-select').selectOption(PARTY_ID);

    // 3. Probar validación de error: Min CR > Max CR
    await page.locator('#encounter-gen-min-cr-input').fill('10');
    await page.locator('#encounter-gen-max-cr-input').fill('2');
    await page.locator('#generate-random-encounter-btn').click();
    await expect(page.getByRole('alert')).toContainText(/CR mínimo/i);

    // 4. Aplicar filtros válidos: Undead, máx 2, CR 0.5-5
    await page.locator('#encounter-gen-type-select').selectOption('Undead');
    await page.locator('#encounter-gen-max-select').selectOption('2');
    await page.locator('#encounter-gen-min-cr-input').fill('0.5');
    await page.locator('#encounter-gen-max-cr-input').fill('5');
    await page.locator('#generate-random-encounter-btn').click();

    // Verificar resumen y botones rápidos
    await expect(page.getByTestId('encounter-gen-summary-pill')).toBeVisible();
    await expect(page.getByTestId('generated-encounter-actions')).toBeVisible();

    // 5. Lanzar a Partida en Vivo con 1 clic
    await page.locator('#launch-encounter-live-btn').click();
    await expect(page.locator('#live-session-modal-backdrop')).toBeVisible();
    await expect(page.locator('#init-live-combat-btn')).toBeVisible();

    // Inicializar combate: debe cargar los monstruos Undead generados (ocultos por defecto)
    await page.locator('#init-live-combat-btn').click();
    await expect(page.locator('#live-session-modal-backdrop')).toContainText(/Ghoul Stalker|Wight Captain/);
  });
});
