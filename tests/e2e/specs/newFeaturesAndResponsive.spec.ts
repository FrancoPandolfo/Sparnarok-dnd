import { test, expect, type Page } from '@playwright/test';

const DM_USER_ID = '11111111-1111-1111-1111-111111111111';
const PLAYER_USER_ID = '22222222-2222-2222-2222-222222222222';
const PARTY_ID = 'party-qa-audit-e2e';

const mockCreatures = [
  {
    id: 'c0000001-0000-0000-0000-000000000001',
    name: 'Goblin Scout',
    size: 'Small',
    type: 'Humanoid',
    alignment: 'Neutral Evil',
    challengeRating: 0.25,
    speedFeet: 30,
    proficiencyBonus: 2,
    effectiveArmorClass: 15,
    abilityScores: {
      strength: 8, strengthModifier: -1,
      dexterity: 14, dexterityModifier: 2,
      constitution: 10, constitutionModifier: 0,
      intelligence: 10, intelligenceModifier: 0,
      wisdom: 8, wisdomModifier: -1,
      charisma: 8, charismaModifier: -1,
    },
    hitPoints: { max: 7, current: 7, temporary: 0 },
    armorClass: { base: 13, shieldBonus: 2, allowsDexterityModifier: true, maxDexterityModifier: null },
    actions: [
      {
        id: 'act-1',
        name: 'Scimitar',
        description: 'Melee Weapon Attack',
        attackBonus: 4,
        damageDice: '1d6+2',
        damageType: 'Slashing',
        isSpell: false,
      },
    ],
    knownMasteries: [],
    isPlayerCharacter: false,
  },
  {
    id: 'c0000001-0000-0000-0000-000000000002',
    name: 'Owlbear Matriarch',
    size: 'Large',
    type: 'Monstrosity',
    alignment: 'Unaligned',
    challengeRating: 3,
    speedFeet: 40,
    proficiencyBonus: 2,
    effectiveArmorClass: 13,
    abilityScores: {
      strength: 20, strengthModifier: 5,
      dexterity: 12, dexterityModifier: 1,
      constitution: 17, constitutionModifier: 3,
      intelligence: 3, intelligenceModifier: -4,
      wisdom: 12, wisdomModifier: 1,
      charisma: 7, charismaModifier: -2,
    },
    hitPoints: { max: 59, current: 59, temporary: 0 },
    armorClass: { base: 13, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
    actions: [],
    knownMasteries: [],
    isPlayerCharacter: false,
  },
  {
    id: 'c0000001-0000-0000-0000-000000000003',
    name: 'Young Red Dragon',
    size: 'Large',
    type: 'Dragon',
    alignment: 'Chaotic Evil',
    challengeRating: 10,
    speedFeet: 40,
    proficiencyBonus: 4,
    effectiveArmorClass: 18,
    abilityScores: {
      strength: 23, strengthModifier: 6,
      dexterity: 10, dexterityModifier: 0,
      constitution: 21, constitutionModifier: 5,
      intelligence: 14, intelligenceModifier: 2,
      wisdom: 11, wisdomModifier: 0,
      charisma: 19, charismaModifier: 4,
    },
    hitPoints: { max: 178, current: 178, temporary: 0 },
    armorClass: { base: 18, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
    actions: [],
    knownMasteries: [],
    isPlayerCharacter: false,
  },
];

const mockWeapons = [
  {
    id: 'd0000001-0000-0000-0000-000000000001',
    name: 'Longsword',
    damage: '1d8',
    damageType: 'Slashing',
    properties: ['Versatile'],
    mastery: 'Sap',
  },
];

const mockParty = {
  id: PARTY_ID,
  name: 'Compañía de Auditoría QA',
  ownerUserId: DM_USER_ID,
  inviteToken: 'QA-INVITE-TOKEN',
  createdAt: '2026-01-01T00:00:00.000Z',
  members: [mockCreatures[1]],
  partyMembers: [
    {
      id: 'pm-dm-qa',
      partyId: PARTY_ID,
      userId: DM_USER_ID,
      role: 'DungeonMaster',
      inGameName: 'DM Auditor',
      joinedAt: '2026-01-01T00:00:00.000Z',
    },
    {
      id: 'pm-player-qa',
      partyId: PARTY_ID,
      userId: PLAYER_USER_ID,
      role: 'Player',
      inGameName: 'Valeros',
      joinedAt: '2026-01-01T00:00:00.000Z',
    },
  ],
};

const initialCombatState = {
  partyId: PARTY_ID,
  partyName: mockParty.name,
  status: 'InProgress',
  currentRound: 1,
  currentTurnIndex: 0,
  activeCombatantId: 'hero-valeros',
  activeCombatantName: 'Valeros',
  combatants: [
    {
      id: 'hero-valeros',
      name: 'Valeros',
      initiative: 18,
      maxHp: 30,
      currentHp: 30,
      armorClass: 17,
      isPlayerCharacter: true,
      isVisibleToPlayers: true,
      assignedPlayerUserId: PLAYER_USER_ID,
      conditions: null,
      sortOrder: 0,
    },
    {
      id: 'enemy-skeleton',
      name: 'Esqueleto Guardián',
      initiative: 12,
      maxHp: 15,
      currentHp: 15,
      armorClass: 13,
      isPlayerCharacter: false,
      isVisibleToPlayers: true,
      assignedPlayerUserId: null,
      conditions: null,
      sortOrder: 1,
    },
    {
      id: 'enemy-fallen-goblin',
      name: 'Goblin Caído',
      initiative: 5,
      maxHp: 12,
      currentHp: 0,
      armorClass: 12,
      isPlayerCharacter: false,
      isVisibleToPlayers: true,
      assignedPlayerUserId: null,
      conditions: null,
      sortOrder: 2,
    },
  ],
};

const mockSessionNotes = [
  {
    id: 'note-1',
    partyId: PARTY_ID,
    ownerUserId: DM_USER_ID,
    title: 'Emboscada en el Puente',
    content: '# Detalles\nLos goblins atacan desde los árboles.',
    createdAt: '2026-01-02T10:00:00.000Z',
    updatedAt: '2026-01-02T10:00:00.000Z',
  },
  {
    id: 'note-2',
    partyId: PARTY_ID,
    ownerUserId: DM_USER_ID,
    title: 'Tesoro del Dragón Rojo',
    content: '500 PO y una espada mágica +1.',
    createdAt: '2026-01-03T10:00:00.000Z',
    updatedAt: '2026-01-03T10:00:00.000Z',
  },
];

async function setupCommonRoutes(page: Page, creaturesRef: typeof mockCreatures) {
  await page.route('**/api/v1/creatures*', async (route) => {
    const req = route.request();
    if (req.method() === 'POST') {
      const body = req.postDataJSON();
      const created = {
        ...creaturesRef[0],
        id: `c0000001-0000-0000-0000-${String(Date.now()).slice(-12)}`,
        name: body?.name || 'Duplicated Creature',
        size: body?.size || 'Medium',
        type: body?.type || 'Humanoid',
        alignment: body?.alignment || 'Unaligned',
        challengeRating: body?.challengeRating ?? 1,
        speedFeet: body?.speedFeet ?? 30,
        effectiveArmorClass: body?.baseArmorClass ?? 13,
        hitPoints: { max: body?.maxHitPoints ?? 20, current: body?.maxHitPoints ?? 20, temporary: 0 },
      };
      creaturesRef.push(created);
      await route.fulfill({
        status: 201,
        contentType: 'application/json',
        body: JSON.stringify(created),
      });
      return;
    }

    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(creaturesRef),
    });
  });

  await page.route('**/api/v1/creatures/bulk', async (route) => {
    if (route.request().method() !== 'POST') {
      await route.continue();
      return;
    }
    const body = route.request().postDataJSON();
    const incoming = Array.isArray(body?.creatures) ? body.creatures : [];
    const createdList = incoming.map((item: Record<string, unknown>, idx: number) => ({
      ...creaturesRef[0],
      id: `c0000001-0000-0000-0000-${String(Date.now() + idx).slice(-12)}`,
      name: (item?.name as string) || `Imported Creature ${idx + 1}`,
      size: (item?.size as string) || 'Medium',
      type: (item?.type as string) || 'Humanoid',
      alignment: (item?.alignment as string) || 'Unaligned',
      challengeRating: (item?.challengeRating as number) ?? 1,
      speedFeet: (item?.speedFeet as number) ?? 30,
      effectiveArmorClass: (item?.baseArmorClass as number) ?? 13,
      hitPoints: {
        max: (item?.maxHitPoints as number) ?? 20,
        current: (item?.maxHitPoints as number) ?? 20,
        temporary: 0,
      },
    }));
    creaturesRef.push(...createdList);
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        processed: createdList.length,
        inserted: createdList.length,
        failed: 0,
        errors: [],
        creatures: createdList,
      }),
    });
  });

  await page.route('**/api/v1/weapons*', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(mockWeapons),
    });
  });

  await page.route('**/api/ingestion/weapons*', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(mockWeapons),
    });
  });

  await page.route('**/api/ingestion/armors*', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
  });

  await page.route('**/api/v1/armors*', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
  });

  await page.route('**/api/v1/weaponmasteries*', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
  });

  await page.route('**/api/v1/masteries*', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
  });

  await page.route('**/api/v1/parties**', async (route) => {
    const url = route.request().url();
    if (url.includes('/notes')) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(mockSessionNotes),
      });
      return;
    }
    if (url.includes('/stash') && route.request().method() === 'POST') {
      const body = route.request().postDataJSON();
      await route.fulfill({
        status: 201,
        contentType: 'application/json',
        body: JSON.stringify({
          id: `loot-item-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`,
          name: body?.name || 'Loot Item',
          quantity: body?.quantity ?? 1,
          weight: body?.weight ?? 0.5,
          description: body?.description || '',
          rarity: body?.rarity || 'Uncommon',
          itemType: body?.itemType || 'Treasure',
          isOfficialSrd: Boolean(body?.isOfficialSrd),
          addedByUserId: DM_USER_ID,
          addedAt: new Date().toISOString(),
        }),
      });
      return;
    }
    if (url.includes('/funds') && route.request().method() === 'PUT') {
      const body = route.request().postDataJSON();
      const totalGoldEquivalent = Number(
        (
          (body?.copperPieces ?? 0) * 0.01 +
          (body?.silverPieces ?? 0) * 0.1 +
          (body?.electrumPieces ?? 0) * 0.5 +
          (body?.goldPieces ?? 0) +
          (body?.platinumPieces ?? 0) * 10
        ).toFixed(2)
      );
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          partyId: PARTY_ID,
          copperPieces: body?.copperPieces ?? 0,
          silverPieces: body?.silverPieces ?? 0,
          electrumPieces: body?.electrumPieces ?? 0,
          goldPieces: body?.goldPieces ?? 0,
          platinumPieces: body?.platinumPieces ?? 0,
          totalGoldEquivalent,
        }),
      });
      return;
    }
    if (url.includes('/stash') && url.includes('/logs')) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([]),
      });
      return;
    }
    if (url.includes('/stash')) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          partyId: PARTY_ID,
          items: [
            {
              id: 'item-1',
              name: 'Poción de Curación Mayor',
              quantity: 3,
              weight: 0.5,
              description: 'Recupera 4d4+4 PG.',
              rarity: 'Uncommon',
              itemType: 'Potion',
              isOfficialSrd: true,
              addedByUserId: DM_USER_ID,
              addedAt: '2026-01-01T00:00:00.000Z',
            },
          ],
          totalWeight: 1.5,
          funds: {
            partyId: PARTY_ID,
            copperPieces: 15,
            silverPieces: 40,
            electrumPieces: 0,
            goldPieces: 250,
            platinumPieces: 5,
            totalGoldEquivalent: 304.15,
          },
          craftingQueue: [],
        }),
      });
      return;
    }
    if (url.includes('/encounters')) {
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
      return;
    }
    if (url.endsWith(`/parties/${PARTY_ID}`)) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(mockParty),
      });
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify([mockParty]),
    });
  });

  await page.route('**/api/v1/encounters*', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
  });

  await page.route('**/api/simulation/montecarlo*', async (route) => {
    const uuidRegex = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
    const reqBody = route.request().postDataJSON();
    for (const member of [...(reqBody?.teamA || []), ...(reqBody?.teamB || [])]) {
      expect(member.creatureId).toMatch(uuidRegex);
      if (member.weaponId !== undefined && member.weaponId !== null) {
        expect(member.weaponId).toMatch(uuidRegex);
      }
    }
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        combatantAName: 'Owlbear Matriarch',
        combatantBName: 'Goblin Scout',
        weaponAName: 'Longsword',
        weaponBName: 'Longsword',
        totalIterations: 1000,
        combatantAWins: 870,
        combatantBWins: 110,
        draws: 20,
        combatantAWinRate: 87.0,
        combatantBWinRate: 11.0,
        drawRate: 2.0,
        averageRounds: 3.4,
        combatantAAverageDpr: 18.6,
        combatantBAverageDpr: 5.2,
        executionTimeMs: 42,
      }),
    });
  });
}

async function assertNoHorizontalPageOverflow(page: Page, contextLabel: string) {
  const metrics = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    innerWidth: window.innerWidth,
  }));
  expect(
    metrics.scrollWidth,
    `Horizontal overflow detected in "${contextLabel}": scrollWidth=${metrics.scrollWidth} > innerWidth=${metrics.innerWidth}`
  ).toBeLessThanOrEqual(metrics.innerWidth + 2);
}

async function assertWithinViewport(page: Page, selector: string, contextLabel: string) {
  const box = await page.locator(selector).first().boundingBox();
  const viewportWidth = page.viewportSize()?.width ?? 1280;
  expect(box, `Element "${selector}" must have a bounding box in "${contextLabel}"`).not.toBeNull();
  if (box) {
    expect(
      box.x,
      `Element "${selector}" clips past left edge in "${contextLabel}": x=${box.x}`
    ).toBeGreaterThanOrEqual(-2);
    expect(
      box.x + box.width,
      `Element "${selector}" clips past right edge in "${contextLabel}": right=${box.x + box.width} > viewport=${viewportWidth}`
    ).toBeLessThanOrEqual(viewportWidth + 2);
  }
}

test.describe('QA Audit — New Features, Persistence & Responsive Layout Suite', () => {
  test('Live Combat flow: Turn Timer preset retention, negative dice mod, Temp HP absorption, roster filter, log persistence across tabs & F5, Short Rest & Reset', async ({
    page,
  }) => {
    const creatures = [...mockCreatures];
    await setupCommonRoutes(page, creatures);

    // Sembrar solo en la primera carga (para poder validar persistencia real tras page.reload())
    await page.addInitScript(
      ({ partyData, combatState, dmUserId }) => {
        if (!window.sessionStorage.getItem('__qa_seeded')) {
          window.localStorage.setItem(
            'sparnarok_auth',
            JSON.stringify({
              id: dmUserId,
              email: 'dm@qa-audit.dnd',
              displayName: 'DM Auditor',
              token: 'jwt-qa-dm-token',
            })
          );
          window.localStorage.setItem('sparnarok_parties', JSON.stringify([partyData]));
          window.localStorage.setItem(`sparnarok_combat_${partyData.id}`, JSON.stringify(combatState));
          window.sessionStorage.setItem('__qa_seeded', '1');
        }
      },
      { partyData: mockParty, combatState: initialCombatState, dmUserId: DM_USER_ID }
    );

    await page.goto('/');
    await page.locator('#tab-simulation-btn').click();
    await page.locator('#open-live-session-btn').click();

    await expect(page.locator('#live-session-modal-backdrop')).toBeVisible();
    await page.locator('#live-session-party-select').selectOption({ label: mockParty.name });
    await expect(page.locator('#live-combat-tracker')).toBeVisible();

    // 1. LiveTurnTimer: elegir preset 30s, avanzar turno y confirmar que conserva 00:30 (no vuelve a 01:00)
    const timerBox = page.locator('#live-turn-timer');
    await expect(timerBox).toBeVisible();
    await timerBox.locator('select').selectOption('30');
    await expect(timerBox).toContainText('00:30');
    await page.locator('#next-turn-btn').click();
    await expect(page.locator('#active-turn-banner')).toContainText('Esqueleto Guardián');
    await expect(timerBox).toContainText('00:30');

    // 2. QuickDiceRoller: modificador negativo (-2) y registro en LiveCombatLogPanel
    const diceRoller = page.locator('#quick-dice-roller');
    await expect(diceRoller).toBeVisible();
    const modInput = diceRoller.locator('input[type="number"]');
    await modInput.fill('-2');
    await diceRoller.getByRole('button', { name: 'd20', exact: true }).click();
    await expect(page.locator('[data-testid="quick-dice-result"]')).toContainText('- 2');
    await expect(page.locator('#live-combat-log-panel')).toContainText('1d20 - 2');

    // 3. Temp HP absorption: dar +10 THP a Valeros, aplicar -5 HP -> queda +5 Temp HP y 30 / 30 PG reales
    const valerosRow = page.locator('#combatant-row-hero-valeros');
    await valerosRow.getByRole('button', { name: /Estados/i }).click();
    await valerosRow.getByRole('button', { name: /\+10 THP/i }).click();
    await expect(valerosRow).toContainText('+10 Temp HP');

    await valerosRow.locator('button[title="-5 HP"]').click();
    await expect(valerosRow).toContainText('+5 Temp HP');
    await expect(valerosRow.locator('.hp-value')).toHaveText('30 / 30');

    // Aplicar dos golpes más de -5 HP para agotar los 5 THP y bajar 5 PG reales (25 / 30)
    await valerosRow.locator('button[title="-5 HP"]').click();
    await valerosRow.locator('button[title="-5 HP"]').click();
    await expect(valerosRow.locator('.hp-value')).toHaveText('25 / 30');

    // 4. Roster filter: Todos (3) -> Solo Vivos (2) -> Solo Enemigos (2) -> Todos (3)
    const filterBar = page.locator('#live-combat-roster-filter');
    await expect(page.locator('#initiative-order-table tbody tr')).toHaveCount(3);
    await filterBar.getByRole('button', { name: /Solo Vivos/i }).click();
    await expect(page.locator('#initiative-order-table tbody tr')).toHaveCount(2);
    await expect(page.locator('#combatant-row-enemy-fallen-goblin')).toHaveCount(0);

    await filterBar.getByRole('button', { name: /Solo Enemigos/i }).click();
    await expect(page.locator('#initiative-order-table tbody tr')).toHaveCount(2);
    await expect(page.locator('#combatant-row-hero-valeros')).toHaveCount(0);

    await filterBar.getByRole('button', { name: /Todos/i }).click();
    await expect(page.locator('#initiative-order-table tbody tr')).toHaveCount(3);

    // 5. Cambiar a pestaña Notas de Sesión: probar buscador y botón exportar .md
    await page.locator('#tab-session-notes').click();
    await expect(page.locator('#session-notes-editor-panel')).toBeVisible();
    await expect(page.locator('#session-notes-search-input')).toBeVisible();
    await page.locator('#session-notes-search-input').fill('Dragón');
    await expect(page.locator('.note-list-item')).toHaveCount(1);
    await expect(page.locator('.note-list-item').first()).toContainText('Tesoro del Dragón Rojo');
    await expect(page.locator('#export-note-md-btn')).toBeVisible();

    // 6. Volver a Tracker y confirmar que el Registro de Combate persistió tras cambiar de pestaña
    await page.locator('#tab-live-combat').click();
    await expect(page.locator('#live-combat-log-panel')).toContainText('1d20 - 2');

    // 7. Short Rest (+50% max HP a héroes -> Valeros pasa de 25/30 a 30/30) y Reset Encounter (usando ConfirmDialog accesible)
    await page.locator('#short-rest-btn').click();
    await expect(page.locator('#confirm-dialog')).toBeVisible();
    await page.locator('#confirm-dialog-confirm-btn').click();
    await expect(page.locator('#combatant-row-hero-valeros .hp-value')).toHaveText('30 / 30');

    await page.locator('#reset-encounter-btn').click();
    await expect(page.locator('#confirm-dialog')).toBeVisible();
    await page.locator('#confirm-dialog-confirm-btn').click();
    await expect(page.locator('#combat-status-badge')).toContainText(/Esperando Iniciativas|Waiting/i);

    // 8. Recargar la página (F5) y verificar persistencia de estado de combate y combat log
    await page.reload();
    await page.locator('#tab-simulation-btn').click();
    await page.locator('#open-live-session-btn').click();
    await page.locator('#live-session-party-select').selectOption({ label: mockParty.name });
    await expect(page.locator('#combat-status-badge')).toContainText(/Esperando Iniciativas|Waiting/i);
    await expect(page.locator('#combatant-row-hero-valeros .hp-value')).toHaveText('30 / 30');
    await expect(page.locator('#live-combat-log-panel')).toContainText('1d20 - 2');
  });

  test('Bestiary filters, compare modal, duplicate & JSON export + Simulator difficulty banner & session history persistence across tab switch & F5', async ({
    page,
  }) => {
    const creatures = [...mockCreatures];
    await setupCommonRoutes(page, creatures);

    await page.addInitScript(
      ({ partyData, dmUserId }) => {
        window.localStorage.setItem(
          'sparnarok_auth',
          JSON.stringify({
            id: dmUserId,
            email: 'dm@qa-audit.dnd',
            displayName: 'DM Auditor',
            token: 'jwt-qa-dm-token',
          })
        );
        window.localStorage.setItem('sparnarok_parties', JSON.stringify([partyData]));
      },
      { partyData: mockParty, dmUserId: DM_USER_ID }
    );

    await page.goto('/');
    await expect(page.locator('.creature-card')).toHaveCount(3);

    // 1. Filtro CR y ordenamiento
    await page.locator('#filter-cr-select').selectOption('2-4');
    await expect(page.locator('.creature-card')).toHaveCount(1);
    await expect(page.locator('.creature-card').first()).toContainText('Owlbear Matriarch');
    await page.locator('#clear-filters-btn').click();
    await expect(page.locator('.creature-card')).toHaveCount(3);

    await page.locator('#sort-creatures-select').selectOption('hp-desc');
    await expect(page.locator('.creature-card').first()).toContainText('Young Red Dragon');

    // 2. Comparador de criaturas (verificar fondo opaco y tabla visible)
    await page.locator('#open-compare-creatures-btn').click();
    const compareModal = page.locator('[data-testid="creature-compare-modal"]');
    await expect(compareModal).toBeVisible();
    await expect(compareModal).toContainText('Young Red Dragon');
    const modalContentBg = await compareModal
      .locator('.modal-content')
      .evaluate((el) => window.getComputedStyle(el).backgroundColor);
    expect(modalContentBg).not.toBe('rgba(0, 0, 0, 0)');
    await compareModal.locator('.modal-close-btn').click();
    await expect(compareModal).toHaveCount(0);

    // 3. Exportar JSON visible, Importar JSON y Duplicar criatura
    await expect(page.locator('#export-bestiary-json-btn')).toBeVisible();
    await expect(page.locator('#import-bestiary-json-btn')).toBeVisible();

    await page.locator('#import-bestiary-json-input').setInputFiles({
      name: 'sparnarok-import-test.json',
      mimeType: 'application/json',
      buffer: Buffer.from(
        JSON.stringify({
          creatures: [
            {
              name: 'Frost Giant Imported',
              size: 'Huge',
              type: 'Giant',
              alignment: 'Neutral Evil',
              challengeRating: 8,
              speedFeet: 40,
              hitPoints: { max: 138, current: 138, temporary: 0 },
              armorClass: { base: 15, shieldBonus: 0, allowsDexterityModifier: false, maxDexterityModifier: null },
            },
          ],
        }),
        'utf-8'
      ),
    });
    await expect(page.locator('#bestiary-import-feedback')).toContainText(/1/);
    await expect(page.locator('.creature-card')).toHaveCount(4);
    await expect(page.locator('.creatures-grid')).toContainText('Frost Giant Imported');

    await page
      .locator('.creature-card', { hasText: 'Owlbear Matriarch' })
      .getByRole('button', { name: /Ver Ficha Táctica|View Stat Block/i })
      .click();
    await expect(page.locator('#duplicate-creature-btn')).toBeVisible();
    await page.locator('#duplicate-creature-btn').click();
    await expect(page.locator('.creature-card')).toHaveCount(5);
    await expect(page.locator('.creatures-grid')).toContainText('Owlbear Matriarch (Copia)');

    // 4. Simulador: Banner Dificultad D&D 2024 + Historial persistido al cambiar de tab y tras F5
    await page.locator('#tab-simulation-btn').click();
    await expect(page.locator('#encounter-difficulty-banner')).toBeVisible();
    await expect(page.locator('#encounter-difficulty-banner')).toContainText(/XP/i);

    await page.locator('#run-montecarlo-btn').click();
    await expect(page.locator('#montecarlo-results-panel')).toBeVisible();
    await expect(page.locator('#simulation-history-panel')).toBeVisible();
    await expect(page.locator('#simulation-history-panel')).toContainText('87.0%');

    // Cambiar a Bestiario y volver al Simulador -> el historial debe seguir allí
    await page.locator('#tab-bestiary-btn').click();
    await expect(page.locator('.creatures-grid')).toBeVisible();
    await page.locator('#tab-simulation-btn').click();
    await expect(page.locator('#simulation-history-panel')).toBeVisible();
    await expect(page.locator('#simulation-history-panel')).toContainText('87.0%');

    // Recargar (F5) y volver al Simulador -> el historial persiste en sessionStorage
    await page.reload();
    await page.locator('#tab-simulation-btn').click();
    await expect(page.locator('#simulation-history-panel')).toBeVisible();
    await expect(page.locator('#simulation-history-panel')).toContainText('87.0%');
  });

  test('Responsive audit: Desktop (1280x800), Tablet (768x1024) & Mobile (390x844) have zero horizontal page overflow across all major views and modals', async ({
    page,
  }) => {
    const creatures = [...mockCreatures];
    await setupCommonRoutes(page, creatures);

    await page.addInitScript(
      ({ partyData, combatState, dmUserId }) => {
        window.localStorage.setItem(
          'sparnarok_auth',
          JSON.stringify({
            id: dmUserId,
            email: 'dm@qa-audit.dnd',
            displayName: 'DM Auditor',
            token: 'jwt-qa-dm-token',
          })
        );
        window.localStorage.setItem('sparnarok_parties', JSON.stringify([partyData]));
        window.localStorage.setItem(`sparnarok_combat_${partyData.id}`, JSON.stringify(combatState));
      },
      { partyData: mockParty, combatState: initialCombatState, dmUserId: DM_USER_ID }
    );

    const viewports = [
      { name: 'Desktop', width: 1280, height: 800 },
      { name: 'Tablet', width: 768, height: 1024 },
      { name: 'Mobile', width: 390, height: 844 },
    ];

    for (const vp of viewports) {
      await page.setViewportSize({ width: vp.width, height: vp.height });
      await page.goto('/');

      // Bestiary view
      await expect(page.locator('.creatures-grid')).toBeVisible();
      await assertNoHorizontalPageOverflow(page, `${vp.name} - Bestiary`);

      // Theme switcher check (dark -> parchment -> dark)
      await page.locator('#theme-toggle-btn').click();
      await expect(page.locator('html')).toHaveAttribute('data-theme', 'parchment');
      await page.locator('#theme-toggle-btn').click();
      await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');

      // Keyboard shortcuts help modal check
      await page.locator('#open-shortcuts-modal-btn').click();
      await expect(page.locator('#keyboard-shortcuts-modal')).toBeVisible();
      await assertWithinViewport(page, '#keyboard-shortcuts-modal', `${vp.name} - Keyboard Shortcuts Modal`);
      await page.locator('#close-shortcuts-modal-btn').click();

      // Compare modal
      await page.locator('#open-compare-creatures-btn').click();
      await expect(page.locator('[data-testid="creature-compare-modal"]')).toBeVisible();
      await assertNoHorizontalPageOverflow(page, `${vp.name} - Creature Compare Modal`);
      await assertWithinViewport(page, '.creature-compare-modal', `${vp.name} - Creature Compare Modal`);
      await page.locator('[data-testid="creature-compare-modal"] .modal-close-btn').click();

      // Simulator view
      await page.locator('#tab-simulation-btn').click();
      await expect(page.locator('#run-montecarlo-btn')).toBeVisible();
      await assertNoHorizontalPageOverflow(page, `${vp.name} - Simulator`);
      await assertWithinViewport(page, '#run-montecarlo-btn', `${vp.name} - Simulator Run Button`);
      await assertWithinViewport(page, '#encounter-difficulty-banner', `${vp.name} - Difficulty Banner`);
      await assertWithinViewport(page, '#generate-random-encounter-btn', `${vp.name} - Generate Encounter Button`);
      await page.locator('#generate-random-encounter-btn').click();
      await expect(page.locator('#status-feedback-banner')).toContainText(/XP/i);

      // Save Party modal (.modal-card styling check)
      await page.locator('#save-party-btn').click();
      const savePartyCard = page.locator('#save-party-modal .modal-card');
      await expect(savePartyCard).toBeVisible();
      const savePartyBg = await savePartyCard.evaluate((el) => window.getComputedStyle(el).backgroundColor);
      expect(savePartyBg, `Save Party modal-card must have an opaque background in ${vp.name}`).not.toBe(
        'rgba(0, 0, 0, 0)'
      );
      await assertNoHorizontalPageOverflow(page, `${vp.name} - Save Party Modal`);
      await assertWithinViewport(page, '#save-party-modal .modal-card', `${vp.name} - Save Party Modal`);
      await page.locator('#close-save-party-modal').click();

      // Live Session Modal — Tracker, Notes & Stash tabs
      await page.locator('#open-live-session-btn').click();
      await expect(page.locator('#live-session-modal-backdrop')).toBeVisible();
      await page.locator('#live-session-party-select').selectOption({ label: mockParty.name });
      await expect(page.locator('#live-combat-tracker')).toBeVisible();
      await assertNoHorizontalPageOverflow(page, `${vp.name} - Live Combat Tracker`);
      await assertWithinViewport(page, '.live-session-modal-dialog', `${vp.name} - Live Session Modal`);
      await assertWithinViewport(page, '#export-session-summary-btn', `${vp.name} - Export Session Summary Button`);
      await assertWithinViewport(page, '#export-campaign-backup-btn', `${vp.name} - Export Campaign Backup Button`);
      await assertWithinViewport(page, '#import-campaign-backup-btn', `${vp.name} - Import Campaign Backup Button`);
      await page.locator('#import-campaign-backup-input').setInputFiles({
        name: 'sparnarok-backup-test.json',
        mimeType: 'application/json',
        buffer: Buffer.from(
          JSON.stringify({
            schemaVersion: 1,
            partyXp: { totalXp: 350, history: [] },
            campaignClock: { day: 3, hour: 14, minute: 0, weather: 'cloudy' },
          }),
          'utf-8'
        ),
      });
      await expect(page.locator('#campaign-backup-feedback')).toContainText(/2/);
      await assertWithinViewport(page, '#live-turn-timer', `${vp.name} - Turn Timer`);
      await assertWithinViewport(page, '#live-combat-roster-filter', `${vp.name} - Roster Filter`);
      await assertWithinViewport(page, '#quick-dice-roller', `${vp.name} - Quick Dice Roller`);
      await assertWithinViewport(page, '#spell-slots-panel', `${vp.name} - Spell Slots Panel`);
      await page.locator('#toggle-spell-slots-btn').click();
      await expect(page.locator('#spell-caster-type-select')).toBeVisible();
      await page.locator('button[aria-label="Slot 1-1"]').click();
      await expect(page.locator('#toggle-spell-slots-btn')).toContainText('(8/9)');
      await page.locator('#restore-all-slots-btn').click();
      await expect(page.locator('#toggle-spell-slots-btn')).toContainText('(9/9)');
      await assertWithinViewport(page, '#spell-slots-panel', `${vp.name} - Spell Slots Panel Expanded`);
      await page.locator('#toggle-spell-slots-btn').click();

      await assertWithinViewport(page, '#dm-rules-reference-panel', `${vp.name} - Rules Reference Panel`);
      await page.locator('#toggle-rules-reference-btn').click();
      await page.locator('#rules-ref-search-input').fill('Exhaustion');
      await expect(page.locator('#dm-rules-reference-panel')).toContainText(/Exhaustion/i);
      await assertWithinViewport(page, '#dm-rules-reference-panel', `${vp.name} - Rules Reference Expanded`);
      await page.locator('#toggle-rules-reference-btn').click();

      await assertWithinViewport(page, '#party-xp-panel', `${vp.name} - Party XP Panel`);
      await page.locator('#toggle-party-xp-btn').click();
      await assertWithinViewport(page, '#party-xp-panel', `${vp.name} - Party XP Panel Expanded`);
      await page.locator('#toggle-party-xp-btn').click();

      await assertWithinViewport(page, '#quick-npc-panel', `${vp.name} - Quick NPC Panel`);
      await page.locator('#toggle-quick-npc-btn').click();
      await page.locator('#generate-npc-btn').click();
      await expect(page.locator('#generated-npc-card')).toBeVisible();
      await assertWithinViewport(page, '#quick-npc-panel', `${vp.name} - Quick NPC Panel Expanded`);
      await page.locator('#toggle-quick-npc-btn').click();

      await assertWithinViewport(page, '#campaign-clock-panel', `${vp.name} - Campaign Clock Panel`);
      await page.locator('#toggle-campaign-clock-btn').click();
      await page.locator('#clock-plus-1h-btn').click();
      await assertWithinViewport(page, '#campaign-clock-panel', `${vp.name} - Campaign Clock Expanded`);
      await page.locator('#toggle-campaign-clock-btn').click();

      await page.locator('#tab-session-notes').click();
      await expect(page.locator('#session-notes-editor-panel')).toBeVisible();
      await assertNoHorizontalPageOverflow(page, `${vp.name} - Session Notes Tab`);

      await page.locator('#tab-session-stash').click();
      await expect(page.locator('#pane-session-stash')).toBeVisible();
      await assertNoHorizontalPageOverflow(page, `${vp.name} - Party Stash Tab`);

      // Generador de Botín D&D 2024: generar y depositar en Stash (verificando responsive)
      await page.locator('#open-loot-generator-btn').click();
      await expect(page.locator('#loot-generator-panel')).toBeVisible();
      await assertWithinViewport(page, '#loot-generator-panel', `${vp.name} - Loot Generator Panel`);
      await page.locator('#roll-loot-btn').click();
      await expect(page.locator('#loot-preview-box')).toBeVisible();
      await page.locator('#deposit-loot-btn').click();
      await expect(page.locator('#loot-generator-feedback')).toContainText(/Botín depositado|Loot deposited/i);
      await page.locator('#open-loot-generator-btn').click();

      await page.locator('#close-live-session-modal-btn').click();
    }
  });

  test('Parchment theme renders light body background and offline stash deletion persists across F5 reload', async ({
    page,
  }) => {
    const offlinePartyId = 'e2e-offline-stash-party';
    const offlineParty = {
      id: offlinePartyId,
      name: 'Offline Persistence Party',
      ownerUserId: 'dm-offline',
      createdAt: new Date().toISOString(),
      members: [],
    };
    const initialStashItems = [
      {
        id: 'item-keep-e2e',
        partyId: offlinePartyId,
        name: 'Lantern of Revealing',
        quantity: 1,
        weight: 2,
        description: 'Bright light.',
        rarity: 'Uncommon',
        itemType: 'Wondrous Item',
        isOfficialSrd: true,
        isIdentified: true,
        createdAt: new Date().toISOString(),
      },
      {
        id: 'item-delete-e2e',
        partyId: offlinePartyId,
        name: 'Rusty Dagger',
        quantity: 1,
        weight: 1,
        description: 'To be deleted.',
        rarity: 'Common',
        itemType: 'Weapon',
        isOfficialSrd: false,
        isIdentified: true,
        createdAt: new Date().toISOString(),
      },
    ];

    // Force network error on stash endpoints to verify offline localStorage fallback
    await page.route('**/api/v1/parties/*/stash**', (route) => route.abort('failed'));
    await page.route('**/api/v1/parties', (route) => route.abort('failed'));

    await page.addInitScript(
      ({ party, items }) => {
        if (!window.sessionStorage.getItem('e2e_stash_seeded')) {
          window.localStorage.setItem('sparnarok_parties', JSON.stringify([party]));
          window.localStorage.setItem(`sparnarok_stash_${party.id}`, JSON.stringify(items));
          window.sessionStorage.setItem('e2e_stash_seeded', '1');
        }
      },
      { party: offlineParty, items: initialStashItems }
    );

    await page.goto('/');

    // 1. Toggle Parchment theme and verify body computed background is light (not dark #0e141a)
    const themeToggle = page.locator('#theme-toggle-btn');
    await expect(themeToggle).toBeVisible();
    await themeToggle.click();

    await expect(page.locator('html')).toHaveAttribute('data-theme', 'parchment');
    const parchmentBodyBg = await page.evaluate(
      () => window.getComputedStyle(document.body).backgroundColor
    );
    expect(parchmentBodyBg).not.toBe('rgb(14, 20, 26)');
    expect(parchmentBodyBg).not.toBe('rgb(13, 18, 23)');

    const navbarBg = await page
      .locator('.navbar-container')
      .evaluate((el) => window.getComputedStyle(el).backgroundColor);
    expect(navbarBg).not.toBe('rgb(21, 29, 36)');

    // 2. Open Party Stash, verify parchment modal surface & ink contrast, delete "Rusty Dagger", reload (F5)
    await page.locator('#open-stash-btn').click();
    await expect(page.locator('#party-stash-modal-backdrop')).toBeVisible();
    const stashModalStyle = await page
      .locator('#party-stash-modal-backdrop [role="dialog"]')
      .evaluate((el) => {
        const s = window.getComputedStyle(el);
        return { bg: s.backgroundColor, color: s.color };
      });
    expect(stashModalStyle.bg).toBe('rgb(251, 247, 238)');
    expect(stashModalStyle.color).toBe('rgb(35, 26, 18)');
    await expect(page.getByText('Rusty Dagger')).toBeVisible();
    await expect(page.getByText('Lantern of Revealing')).toBeVisible();

    await page.locator('#delete-stash-item-item-delete-e2e').click();
    await expect(page.getByText('Rusty Dagger')).toHaveCount(0);

    await page.reload();
    await page.locator('#open-stash-btn').click();
    await expect(page.locator('#party-stash-modal-backdrop')).toBeVisible();
    await expect(page.getByText('Lantern of Revealing')).toBeVisible();
    await expect(page.getByText('Rusty Dagger')).toHaveCount(0);
  });

  test('Phase 1 UX: Character inGameName visible in Mis Partys & Live Session, Fullscreen toggle, and top-right close button', async ({
    page,
  }) => {
    const creatures = [...mockCreatures];
    await setupCommonRoutes(page, creatures);

    await page.addInitScript(
      ({ partyData, dmUserId }) => {
        window.localStorage.setItem(
          'sparnarok_auth',
          JSON.stringify({
            id: dmUserId,
            email: 'dm@qa-audit.dnd',
            displayName: 'DM Auditor',
            token: 'jwt-qa-dm-token',
          })
        );
        window.localStorage.setItem('sparnarok_parties', JSON.stringify([partyData]));
      },
      { partyData: mockParty, dmUserId: DM_USER_ID }
    );

    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto('/');

    // 1. Mis Partys: character badge visible & close button in top-right quadrant
    await page.getByRole('button', { name: /Mis Partys|My Parties/i }).click();
    const partyDialog = page.locator('.party-manager-modal-dialog');
    await expect(partyDialog).toBeVisible();
    await expect(page.locator(`[data-testid="party-character-badge-${mockParty.id}"]`)).toContainText(
      'DM Auditor'
    );

    const partyBox = await partyDialog.boundingBox();
    const partyCloseBox = await page.locator('#close-parties-modal-btn').boundingBox();
    expect(partyBox).not.toBeNull();
    expect(partyCloseBox).not.toBeNull();
    expect(partyCloseBox!.x).toBeGreaterThan(partyBox!.x + partyBox!.width * 0.75);
    expect(partyCloseBox!.y).toBeLessThan(partyBox!.y + 90);
    await page.locator('#close-parties-modal-btn').click();

    // 2. Modo Partida en Vivo: character badge, top-right close button, and fullscreen toggle
    await page.getByRole('button', { name: /Modo Partida \(En Vivo\)|Live Session/i }).click();
    const liveDialog = page.locator('.live-session-modal-dialog');
    await expect(liveDialog).toBeVisible();
    await expect(page.locator('#user-party-character-badge')).toContainText('DM Auditor');

    const liveBox = await liveDialog.boundingBox();
    const liveCloseBox = await page.locator('#close-live-session-modal-btn').boundingBox();
    expect(liveBox).not.toBeNull();
    expect(liveCloseBox).not.toBeNull();
    expect(liveCloseBox!.x).toBeGreaterThan(liveBox!.x + liveBox!.width * 0.85);
    expect(liveCloseBox!.y).toBeLessThan(liveBox!.y + 60);

    await page.locator('#toggle-live-fullscreen-btn').click();
    await expect(liveDialog).toHaveAttribute('data-fullscreen', 'true');
    const fsBox = await liveDialog.boundingBox();
    expect(fsBox!.width).toBeGreaterThanOrEqual(1278);

    await page.locator('#toggle-live-fullscreen-btn').click();
    await expect(liveDialog).toHaveAttribute('data-fullscreen', 'false');
    await page.locator('#close-live-session-modal-btn').click();
  });

  test('Sprint 2 Responsive Audit: Campaign Journal, Custom Effects Sheet, and Stat Block have zero horizontal overflow on Mobile (390x844) and Tablet (768x1024)', async ({
    page,
  }) => {
    const creatures = [...mockCreatures];
    await setupCommonRoutes(page, creatures);

    await page.route('**/api/v1/parties/*/journal-settings', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          partyId: mockParty.id,
          allowPlayersToCreate: true,
          allowPlayersToEditOwn: true,
        }),
      });
    });

    await page.route('**/api/v1/parties/*/journal*', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([
          {
            id: 'j-resp-1',
            partyId: mockParty.id,
            authorUserId: DM_USER_ID,
            authorDisplayName: 'DM Auditor',
            title: 'Crónica de Phandalin',
            contentMarkdown: '## Resumen\nEl grupo exploró la caverna del dragón.',
            category: 'Lore',
            tags: ['Phandalin', 'Dragón'],
            isVisibleToPlayers: true,
            isPinned: true,
            sessionDate: '2026-01-10',
            createdAt: '2026-01-10T10:00:00Z',
            updatedAt: '2026-01-10T10:00:00Z',
          },
        ]),
      });
    });

    await page.route('**/api/v1/creatures/*/custom-effects*', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([
          {
            id: 'ce-resp-1',
            creatureId: mockCreatures[0].id,
            name: 'Dagas Exaltadas',
            kind: 'Exaltation',
            description: 'Daño radiante adicional durante el combate.',
            isActive: false,
            exhaustionOnEnd: 1,
            turnTrigger: 'None',
            triggerEffectType: 'None',
            triggerFormula: null,
            createdAt: '2026-01-10T10:00:00Z',
            updatedAt: '2026-01-10T10:00:00Z',
          },
        ]),
      });
    });

    await page.route('**/api/v1/parties/*/custom-effects', async (route) => {
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
    });

    await page.addInitScript(
      ({ partyData, dmUserId }) => {
        window.localStorage.setItem(
          'sparnarok_auth',
          JSON.stringify({
            id: dmUserId,
            email: 'dm@qa-audit.dnd',
            displayName: 'DM Auditor',
            token: 'jwt-qa-dm-token',
          })
        );
        window.localStorage.setItem('sparnarok_parties', JSON.stringify([partyData]));
      },
      { partyData: mockParty, dmUserId: DM_USER_ID }
    );

    const viewports = [
      { name: 'Mobile', width: 390, height: 844 },
      { name: 'Tablet', width: 768, height: 1024 },
    ];

    for (const vp of viewports) {
      await page.setViewportSize({ width: vp.width, height: vp.height });
      await page.goto('/');

      // 1. Check Bestiary + CreatureDetailModal
      const firstInspectBtn = page.locator('.btn-inspect').first();
      await expect(firstInspectBtn).toBeVisible();
      await firstInspectBtn.click();
      await expect(page.locator('.stat-block-modal')).toBeVisible();

      const detailOverflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth
      );
      expect(detailOverflow, `${vp.name} CreatureDetailModal overflow`).toBeLessThanOrEqual(2);
      await page.locator('.stat-block-modal .modal-close-btn').click();

      // 2. Open Live Session -> Journal tab
      await page.getByRole('button', { name: /Modo Partida \(En Vivo\)|Live Session/i }).click();
      await expect(page.locator('.live-session-modal-dialog')).toBeVisible();

      await page.getByRole('tab', { name: /Diario|Journal/i }).click();
      await expect(page.locator('#campaign-journal-panel')).toBeVisible();
      const journalOverflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth
      );
      expect(journalOverflow, `${vp.name} CampaignJournalPanel overflow`).toBeLessThanOrEqual(2);

      // 3. Switch to Mi Ficha (LiveCharacterSheetPanel + CustomEffects)
      await page.getByRole('tab', { name: /Mi Ficha|My Sheet|Ficha/i }).click();
      await expect(page.locator('[data-testid="live-character-sheet-panel"]')).toBeVisible();
      const sheetOverflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth
      );
      expect(sheetOverflow, `${vp.name} LiveCharacterSheetPanel overflow`).toBeLessThanOrEqual(2);

      await page.locator('#close-live-session-modal-btn').click();
    }
  });
});
