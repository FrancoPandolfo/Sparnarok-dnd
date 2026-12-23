import { test, expect, type Page } from '@playwright/test';

const USER_ID = '11111111-1111-1111-1111-111111111111';
const PARTY_ID = 'party-multi-hero-e2e';

interface MockHero {
  id: string;
  name: string;
  size: string;
  type: string;
  alignment: string;
  challengeRating: number;
  speedFeet: number;
  proficiencyBonus: number;
  effectiveArmorClass: number;
  abilityScores: {
    strength: number;
    strengthModifier: number;
    dexterity: number;
    dexterityModifier: number;
    constitution: number;
    constitutionModifier: number;
    intelligence: number;
    intelligenceModifier: number;
    wisdom: number;
    wisdomModifier: number;
    charisma: number;
    charismaModifier: number;
  };
  hitPoints: { max: number; current: number; temporary: number };
  armorClass: {
    base: number;
    shieldBonus: number;
    allowsDexterityModifier: boolean;
    maxDexterityModifier: number | null;
  };
  actions: Array<{
    id: string;
    creatureId: string;
    name: string;
    type: string;
    description: string;
    isAttack: boolean;
    attackBonus: number;
    reachOrRangeFeet: number;
    damageFormula: string;
    damageType: string;
    attackModifierAbility: string;
    associatedMasteryId: string | null;
  }>;
  knownMasteries: unknown[];
  isPlayerCharacter: boolean;
  ownerUserId: string;
  level: number;
  archetype: string;
}

async function setupMultiHeroMocks(page: Page) {
  let heroes: MockHero[] = [];
  const party = {
    id: PARTY_ID,
    name: 'Compañía del Dragón',
    ownerUserId: USER_ID,
    inviteToken: 'invite-multi-hero',
    createdAt: '2026-01-01T00:00:00Z',
    members: [] as MockHero[],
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
  };

  await page.addInitScript((uid) => {
    window.localStorage.setItem(
      'sparnarok_auth',
      JSON.stringify({
        id: uid,
        email: 'franco@sparnarok.dnd',
        displayName: 'Franco',
        token: 'mock-jwt-token',
      })
    );
    window.localStorage.setItem('i18nextLng', 'es');
  }, USER_ID);

  await page.route('**/api/v1/creatures/custom/upsert', async (route) => {
    if (route.request().method() !== 'POST') return route.fallback();
    const body = route.request().postDataJSON();
    const existingIdx = heroes.findIndex(
      (h) => h.name.toLowerCase() === String(body.name || '').toLowerCase()
    );
    const id = existingIdx >= 0 ? heroes[existingIdx].id : `hero-${heroes.length + 1}`;
    const level = Number(body.level || 5);
    const str = Number(body.strength || 16);
    const dex = Number(body.dexterity || 12);
    const con = Number(body.constitution || 14);
    const int = Number(body.intelligence || 10);
    const wis = Number(body.wisdom || 10);
    const cha = Number(body.charisma || 10);
    const mod = (v: number) => Math.floor((v - 10) / 2);
    const maxHp = Number(body.maxHitPoints || 40);
    const saved: MockHero = {
      id,
      name: body.name,
      size: 'Medium',
      type: 'Humanoid',
      alignment: 'Neutral Good',
      challengeRating: level,
      speedFeet: Number(body.speedFeet || 30),
      proficiencyBonus: Math.ceil(level / 4) + 1,
      effectiveArmorClass: Number(body.armorClass || 16),
      abilityScores: {
        strength: str,
        strengthModifier: mod(str),
        dexterity: dex,
        dexterityModifier: mod(dex),
        constitution: con,
        constitutionModifier: mod(con),
        intelligence: int,
        intelligenceModifier: mod(int),
        wisdom: wis,
        wisdomModifier: mod(wis),
        charisma: cha,
        charismaModifier: mod(cha),
      },
      hitPoints: { max: maxHp, current: maxHp, temporary: 0 },
      armorClass: {
        base: Number(body.armorClass || 16),
        shieldBonus: 0,
        allowsDexterityModifier: false,
        maxDexterityModifier: null,
      },
      actions: [
        {
          id: `act-${id}`,
          creatureId: id,
          name: body.primaryWeaponName || 'Espada Larga',
          type: 'Action',
          description: 'Ataque',
          isAttack: true,
          attackBonus: 6,
          reachOrRangeFeet: 5,
          damageFormula: body.damageFormula || '1d8+4',
          damageType: 'Slashing',
          attackModifierAbility: 'Strength',
          associatedMasteryId: null,
        },
      ],
      knownMasteries: [],
      isPlayerCharacter: true,
      ownerUserId: USER_ID,
      level,
      archetype: body.className || 'Fighter',
    };

    if (existingIdx >= 0) {
      heroes[existingIdx] = saved;
      party.members = party.members.map((m) => (m.id === saved.id ? saved : m));
    } else {
      heroes = [saved, ...heroes];
    }

    await route.fulfill({
      status: existingIdx >= 0 ? 200 : 201,
      contentType: 'application/json',
      body: JSON.stringify({
        creature: saved,
        status: existingIdx >= 0 ? 'Updated' : 'Created',
      }),
    });
  });

  await page.route('**/api/v1/creatures', async (route) => {
    if (route.request().method() === 'GET') {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(heroes),
      });
      return;
    }
    await route.fallback();
  });

  await page.route(`**/api/v1/parties/${PARTY_ID}/characters/*`, async (route) => {
    const url = route.request().url();
    const creatureId = url.split('/').pop()!;
    if (route.request().method() === 'POST') {
      const hero = heroes.find((h) => h.id === creatureId);
      if (hero && !party.members.some((m) => m.id === creatureId)) {
        party.members.push(hero);
      }
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(party),
      });
      return;
    }
    if (route.request().method() === 'DELETE') {
      party.members = party.members.filter((m) => m.id !== creatureId);
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(party),
      });
      return;
    }
    await route.fallback();
  });

  await page.route('**/api/v1/parties', async (route) => {
    if (route.request().method() === 'GET') {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([party]),
      });
      return;
    }
    await route.fallback();
  });

  await page.route('**/api/auth/me', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: USER_ID,
        userId: USER_ID,
        email: 'franco@sparnarok.dnd',
        displayName: 'Franco',
      }),
    });
  });

  await page.route('**/api/ingestion/**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
  });

  await page.route('**/api/v1/weapons**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
  });

  await page.route('**/api/v1/weaponmasteries**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
  });

  await page.route('**/api/v1/encounters**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
  });

  await page.route('**/health**', async (route) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: '{"status":"Healthy"}' });
  });
}

test.describe('Character Import, My Characters View & Multi-Hero Party', () => {
  test('imports Sparnarok JSON and D&D Beyond JSON, handles invalid file, assigns 2 heroes to same Party, and displays both in Live Session', async ({ page }) => {
    await setupMultiHeroMocks(page);
    await page.goto('/');

    // 1. Ir a la pestaña Mis Personajes
    await page.locator('#tab-characters-btn').click();
    await expect(page.getByTestId('my-characters-view')).toBeVisible();

    // 2. Abrir modal y probar archivo inválido -> debe mostrar error inline
    await page.locator('#my-characters-create-btn').click();
    await expect(page.getByRole('dialog')).toBeVisible();

    await page.locator('#import-hero-file-input').setInputFiles({
      name: 'bad.json',
      mimeType: 'application/json',
      buffer: Buffer.from('{ invalid json', 'utf-8'),
    });
    await expect(page.getByRole('alert')).toContainText(/JSON/i);

    // 3. Importar personaje en formato Sparnarok JSON v1 (sin Party)
    const sparnarokHeroJson = JSON.stringify({
      schema: 'sparnarok-character-v1',
      name: 'Thalion',
      className: 'Paladin',
      level: 5,
      maxHitPoints: 44,
      armorClass: 18,
      speedFeet: 30,
      abilities: { str: 16, dex: 10, con: 14, int: 10, wis: 12, cha: 16 },
      primaryAttack: { name: 'Espada Larga', damageFormula: '1d8+4', ability: 'STR' },
    });

    await page.locator('#import-hero-file-input').setInputFiles({
      name: 'thalion.json',
      mimeType: 'application/json',
      buffer: Buffer.from(sparnarokHeroJson, 'utf-8'),
    });
    await expect(page.getByTestId('hero-import-status')).toBeVisible();
    await page.locator('#save-custom-hero-btn').click();

    // Verificar que Thalion aparece en "Sin Party asignada"
    const unassignedSection = page.getByTestId('unassigned-characters-section');
    await expect(unassignedSection.getByText('Thalion')).toBeVisible();

    // 4. Importar un segundo personaje en formato D&D Beyond JSON
    const ddbHeroJson = JSON.stringify({
      name: 'Lyra Moonwhisper',
      classes: [{ level: 4, definition: { name: 'Wizard' } }],
      baseHitPoints: 26,
      stats: [
        { id: 1, value: 8 },
        { id: 2, value: 14 },
        { id: 3, value: 12 },
        { id: 4, value: 18 },
        { id: 5, value: 12 },
        { id: 6, value: 10 },
      ],
    });

    await page.locator('#my-characters-create-btn').click();
    await page.locator('#import-hero-file-input').setInputFiles({
      name: 'lyra-ddb.json',
      mimeType: 'application/json',
      buffer: Buffer.from(ddbHeroJson, 'utf-8'),
    });
    await expect(page.getByTestId('hero-import-status')).toBeVisible();
    await page.locator('#save-custom-hero-btn').click();
    await expect(unassignedSection.getByText('Lyra Moonwhisper')).toBeVisible();

    // 5. Asignar ambos personajes a la misma Party
    await page.getByTestId('assign-party-select-hero-1').selectOption(PARTY_ID);
    await page.getByTestId('assign-party-btn-hero-1').click();

    await page.getByTestId('assign-party-select-hero-2').selectOption(PARTY_ID);
    await page.getByTestId('assign-party-btn-hero-2').click();

    const partyGroup = page.getByTestId(`characters-group-party-${PARTY_ID}`);
    await expect(partyGroup.getByText('Thalion')).toBeVisible();
    await expect(partyGroup.getByText('Lyra Moonwhisper')).toBeVisible();

    // 6. Abrir Modo Partida en Vivo y verificar que ambos personajes figuran en el badge
    await page.locator('#nav-open-live-session-btn').click();
    const charBadge = page.getByTestId('user-party-character-badge');
    await expect(charBadge).toContainText('Thalion');
    await expect(charBadge).toContainText('Lyra Moonwhisper');

    // Cerrar Modo Partida y desvincular a Lyra sin eliminarla
    await page.locator('#close-live-session-modal-btn').click();
    await page.getByTestId(`unassign-hero-${PARTY_ID}-hero-2`).click();
    await page.locator('#confirm-dialog-confirm-btn').click();
    await expect(unassignedSection.getByText('Lyra Moonwhisper')).toBeVisible();
    await expect(partyGroup.getByText('Thalion')).toBeVisible();

    // 7. Re-importar Thalion a Nivel 6 -> debe detectar upsert y actualizar sin duplicar
    const thalionLv6Json = JSON.stringify({
      schema: 'sparnarok-character-v1',
      name: 'Thalion',
      className: 'Paladin',
      level: 6,
      maxHitPoints: 54,
      armorClass: 19,
      speedFeet: 30,
      abilities: { str: 18, dex: 10, con: 14, int: 10, wis: 12, cha: 16 },
      primaryAttack: { name: 'Espada Larga +1', damageFormula: '1d8+5', ability: 'STR' },
    });
    await page.locator('#my-characters-create-btn').click();
    await page.locator('#import-hero-file-input').setInputFiles({
      name: 'thalion-lv6.json',
      mimeType: 'application/json',
      buffer: Buffer.from(thalionLv6Json, 'utf-8'),
    });
    await expect(page.getByTestId('hero-upsert-notice')).toBeVisible();
    await page.locator('#save-custom-hero-btn').click();

    // Thalion sigue en la Party, actualizado a HP 54 y sin duplicarse
    await expect(partyGroup.getByText('Thalion')).toHaveCount(1);
    await expect(partyGroup.getByText(/HP 54/)).toBeVisible();
  });

  test('2024 Fullscreen Character Sheet: toggles fullscreen, selects 2024 class/subclass, exports PDF/JSON/template, and has zero overflow on Mobile & Tablet', async ({
    page,
  }) => {
    await setupMultiHeroMocks(page);

    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto('/');

    // Ir a Mis Personajes y abrir el modal de creación
    await page.locator('#tab-characters-btn').click();
    await expect(page.getByTestId('my-characters-view')).toBeVisible();
    await page.locator('#my-characters-create-btn').click();

    const modal = page.locator('#custom-hero-modal');
    await expect(modal).toBeVisible();
    await expect(modal).toHaveAttribute('data-fullscreen', 'false');

    // Activar pantalla completa (auto-expande detalles opcionales 2024)
    await page.locator('#toggle-custom-hero-fullscreen-btn').click();
    await expect(modal).toHaveAttribute('data-fullscreen', 'true');
    await expect(page.getByTestId('hero-extended-sheet-panel')).toBeVisible();

    // Seleccionar clase oficial 2024 y subclase 2024
    await page.locator('#hero-name-input').fill('Elara Starweaver');
    await page.locator('#hero-class-select').selectOption('Wizard');
    await page.locator('#hero-subclass-select').selectOption('Evoker');
    await page.locator('#hero-species-select').selectOption('Elf');
    await page.locator('#hero-background-select').selectOption('Sage');
    await page.locator('#hero-equipment-textarea').fill('Spellbook, Arcane Focus, Robes');

    // Verificar descargas reales: Plantilla JSON, JSON del personaje y PDF del personaje
    const [templateDownload] = await Promise.all([
      page.waitForEvent('download'),
      page.locator('#download-hero-template-btn').click(),
    ]);
    expect(templateDownload.suggestedFilename()).toBe('sparnarok-hero-template.json');

    const [jsonDownload] = await Promise.all([
      page.waitForEvent('download'),
      page.locator('#export-hero-json-btn').click(),
    ]);
    expect(jsonDownload.suggestedFilename()).toBe('sparnarok-hero-elara-starweaver.json');

    const [pdfDownload] = await Promise.all([
      page.waitForEvent('download'),
      page.locator('#export-hero-pdf-btn').click(),
    ]);
    expect(pdfDownload.suggestedFilename()).toBe('sparnarok-hero-elara-starweaver.pdf');

    // Auditoría responsive en pantalla completa: Mobile (390x844) y Tablet (768x1024)
    for (const vp of [
      { width: 390, height: 844 },
      { width: 768, height: 1024 },
    ]) {
      await page.setViewportSize(vp);
      const info = await page.evaluate(() => {
        const docOverflow = document.documentElement.scrollWidth - document.documentElement.clientWidth;
        const modalEl = document.getElementById('custom-hero-modal');
        const modalOverflow = modalEl ? modalEl.scrollWidth - modalEl.clientWidth : 0;
        const wide = Array.from(document.querySelectorAll('*'))
          .filter((el) => el.getBoundingClientRect().right > window.innerWidth + 2)
          .slice(0, 5)
          .map((el) => `${el.tagName}.${el.className}#${el.id} (${Math.round(el.getBoundingClientRect().right)}>${window.innerWidth})`);
        return { docOverflow, modalOverflow, wide };
      });
      expect(info.modalOverflow, `Modal overflow at ${vp.width}px: ${JSON.stringify(info)}`).toBeLessThanOrEqual(2);
      expect(info.docOverflow, `Doc overflow at ${vp.width}px: ${JSON.stringify(info)}`).toBeLessThanOrEqual(2);
    }

    await page.locator('#close-custom-hero-modal-btn').click();
    await expect(modal).toBeHidden();
  });

  test('Name-only Party slot linking: creates sheet from pending Party slot, links automatically, and still allows extra heroes', async ({
    page,
  }) => {
    await setupMultiHeroMocks(page);

    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto('/');

    await page.locator('#tab-characters-btn').click();
    await expect(page.getByTestId('my-characters-view')).toBeVisible();

    // El usuario está en PARTY_ID solo por nombre (inGameName en setupMultiHeroMocks) sin ficha aún
    const pendingBanner = page.getByTestId('pending-party-slots-banner');
    await expect(pendingBanner).toBeVisible();

    // Clic en "Crear ficha para ..." -> prellena nombre y party a vincular
    await page.getByTestId(`create-sheet-for-slot-${PARTY_ID}`).click();
    const modal = page.locator('#custom-hero-modal');
    await expect(modal).toBeVisible();

    const prefilledName = await page.locator('#hero-name-input').inputValue();
    expect(prefilledName.trim().length).toBeGreaterThan(0);
    await expect(page.locator('#hero-link-party-select')).toHaveValue(PARTY_ID);

    // Guardar -> se crea la ficha y se vincula automáticamente a la Party
    await page.locator('#save-custom-hero-btn').click();
    await expect(modal).toBeHidden();

    const partyGroup = page.getByTestId(`characters-group-party-${PARTY_ID}`);
    await expect(partyGroup).toBeVisible();
    await expect(partyGroup.getByText(prefilledName)).toBeVisible();
    await expect(pendingBanner).toHaveCount(0);

    // Aún puede crear y vincular un personaje extra a la misma Party directamente desde el modal
    await page.locator('#my-characters-create-btn').click();
    await page.locator('#hero-name-input').fill('Kaelen Extra');
    await page.locator('#hero-link-party-select').selectOption(PARTY_ID);
    await page.locator('#save-custom-hero-btn').click();

    await expect(partyGroup.getByText('Kaelen Extra')).toBeVisible();
  });
});
