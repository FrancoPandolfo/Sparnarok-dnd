import type { CreateCustomHeroRequestDto, CreatureResponseDto } from '../types/dnd';
import { computeProficiencyBonusForLevel } from '../data/dnd2024CharacterCatalog';

/**
 * Sanitiza texto para codificación WinAnsi de fuentes estándar PDF (Helvetica),
 * preservando acentos latinos (áéíóúñü) y eliminando emojis/caracteres fuera de Latin-1.
 */
function sanitizePdfText(raw: string): string {
  return raw
    .replace(/\r\n/g, '\n')
    .replace(/[\u2018\u2019]/g, "'")
    .replace(/[\u201C\u201D]/g, '"')
    .replace(/[\u2013\u2014]/g, '-')
    .replace(/\u2022/g, '*')
    // Conservar caracteres imprimibles ASCII + Latin-1 (0xA0-0xFF) y saltos de línea
    .replace(/[^\x0A\x20-\x7E\xA0-\xFF]/g, '')
    .trim();
}

function wrapTextLines(text: string, maxCharsPerLine: number): string[] {
  const result: string[] = [];
  for (const paragraph of sanitizePdfText(text).split('\n')) {
    const words = paragraph.split(/\s+/).filter(Boolean);
    if (words.length === 0) {
      result.push('');
      continue;
    }
    let current = '';
    for (const word of words) {
      if (!current) {
        current = word;
      } else if (current.length + 1 + word.length <= maxCharsPerLine) {
        current = `${current} ${word}`;
      } else {
        result.push(current);
        current = word;
      }
    }
    if (current) result.push(current);
  }
  return result;
}

const fmtMod = (score: number): string => {
  const m = Math.floor((score - 10) / 2);
  return m >= 0 ? `+${m}` : `${m}`;
};

export function creatureToHeroRequest(creature: CreatureResponseDto): CreateCustomHeroRequestDto {
  const firstAttack = creature.actions?.find((a) => a.isAttack) ?? creature.actions?.[0];
  return {
    name: creature.name,
    maxHitPoints: creature.hitPoints.max,
    armorClass: creature.effectiveArmorClass,
    speedFeet: creature.speedFeet ?? 30,
    level: creature.level ?? 1,
    archetype: creature.archetype ?? undefined,
    expectedDpr: creature.expectedDpr ?? undefined,
    strength: creature.abilityScores.strength,
    dexterity: creature.abilityScores.dexterity,
    constitution: creature.abilityScores.constitution,
    intelligence: creature.abilityScores.intelligence,
    wisdom: creature.abilityScores.wisdom,
    charisma: creature.abilityScores.charisma,
    attackName: firstAttack?.name,
    damageFormula: firstAttack?.damageFormula,
    attackModifierAbility: firstAttack?.attackModifierAbility ?? 'Strength',
    characterSheet: creature.characterSheet ?? undefined,
  };
}

/**
 * Genera los bytes de un PDF limpio de hoja de personaje D&D 5e (2024) usando `pdf-lib`
 * con carga perezosa (code-splitting) para no penalizar el bundle inicial.
 */
export async function buildHeroSheetPdfBytes(hero: CreateCustomHeroRequestDto): Promise<Uint8Array> {
  const { PDFDocument, StandardFonts, rgb } = await import('pdf-lib');

  const pdfDoc = await PDFDocument.create();
  pdfDoc.setTitle(`${sanitizePdfText(hero.name)} - Sparnarok D&D 5e 2024 Character Sheet`);
  pdfDoc.setAuthor("Sparnarok: The Architect's Codex");

  const fontRegular = await pdfDoc.embedFont(StandardFonts.Helvetica);
  const fontBold = await pdfDoc.embedFont(StandardFonts.HelveticaBold);

  const pageWidth = 595.28; // A4
  const pageHeight = 841.89;
  const margin = 42;
  const contentWidth = pageWidth - margin * 2;

  let page = pdfDoc.addPage([pageWidth, pageHeight]);
  let y = pageHeight - margin;

  const ensureSpace = (needed: number) => {
    if (y - needed < margin) {
      page = pdfDoc.addPage([pageWidth, pageHeight]);
      y = pageHeight - margin;
    }
  };

  const drawDivider = () => {
    page.drawLine({
      start: { x: margin, y },
      end: { x: pageWidth - margin, y },
      thickness: 1,
      color: rgb(0.76, 0.62, 0.31),
    });
    y -= 14;
  };

  const drawSectionHeading = (title: string) => {
    ensureSpace(34);
    page.drawText(sanitizePdfText(title.toUpperCase()), {
      x: margin,
      y,
      size: 10.5,
      font: fontBold,
      color: rgb(0.55, 0.14, 0.16),
    });
    y -= 6;
    drawDivider();
  };

  const drawParagraph = (label: string, value?: string | null) => {
    if (!value || !value.trim()) return;
    const lines = wrapTextLines(value, 86);
    ensureSpace(18 + lines.length * 13);
    page.drawText(`${sanitizePdfText(label)}:`, {
      x: margin,
      y,
      size: 9.5,
      font: fontBold,
      color: rgb(0.15, 0.15, 0.18),
    });
    y -= 13;
    for (const line of lines) {
      ensureSpace(14);
      page.drawText(line, {
        x: margin + 8,
        y,
        size: 9,
        font: fontRegular,
        color: rgb(0.2, 0.2, 0.22),
      });
      y -= 12.5;
    }
    y -= 4;
  };

  const sheet = hero.characterSheet ?? {};
  const level = hero.level ?? 1;
  const pb = computeProficiencyBonusForLevel(level);
  const str = hero.strength ?? 10;
  const dex = hero.dexterity ?? 10;
  const con = hero.constitution ?? 10;
  const intScore = hero.intelligence ?? 10;
  const wis = hero.wisdom ?? 10;
  const cha = hero.charisma ?? 10;
  const initBonus =
    typeof sheet.initiativeBonus === 'number' ? sheet.initiativeBonus : Math.floor((dex - 10) / 2);

  // Header banner
  page.drawRectangle({
    x: margin,
    y: y - 54,
    width: contentWidth,
    height: 58,
    color: rgb(0.12, 0.15, 0.2),
  });

  page.drawText(sanitizePdfText(hero.name || 'Unnamed Hero'), {
    x: margin + 14,
    y: y - 22,
    size: 18,
    font: fontBold,
    color: rgb(0.96, 0.85, 0.56),
  });

  const subtitleParts: string[] = [`Level ${level}`];
  if (sheet.characterClass) {
    subtitleParts.push(
      sheet.subclass ? `${sheet.characterClass} (${sheet.subclass})` : sheet.characterClass
    );
  } else if (hero.archetype) {
    subtitleParts.push(hero.archetype);
  }
  if (sheet.species) subtitleParts.push(sheet.species);
  if (sheet.background) subtitleParts.push(sheet.background);
  if (sheet.alignment) subtitleParts.push(sheet.alignment);

  page.drawText(sanitizePdfText(subtitleParts.join('  |  ')), {
    x: margin + 14,
    y: y - 42,
    size: 9.5,
    font: fontRegular,
    color: rgb(0.88, 0.9, 0.94),
  });

  y -= 72;

  // Core Combat Vitals Box
  drawSectionHeading('Core Combat Statistics (D&D 5e 2024)');
  const vitals: Array<[string, string]> = [
    ['Armor Class', String(hero.armorClass)],
    ['Max HP', String(hero.maxHitPoints)],
    ['Speed', `${hero.speedFeet ?? 30} ft`],
    ['Proficiency', `+${pb}`],
    ['Initiative', initBonus >= 0 ? `+${initBonus}` : String(initBonus)],
    ['Hit Dice', sheet.hitDice || `${level}d10`],
  ];

  const colW = contentWidth / vitals.length;
  vitals.forEach(([label, val], idx) => {
    const x = margin + idx * colW;
    page.drawRectangle({
      x: x + 2,
      y: y - 34,
      width: colW - 4,
      height: 38,
      borderColor: rgb(0.75, 0.75, 0.78),
      borderWidth: 0.75,
      color: rgb(0.97, 0.97, 0.98),
    });
    page.drawText(sanitizePdfText(label), {
      x: x + 7,
      y: y - 10,
      size: 7.5,
      font: fontBold,
      color: rgb(0.4, 0.4, 0.45),
    });
    page.drawText(sanitizePdfText(val), {
      x: x + 7,
      y: y - 26,
      size: 12,
      font: fontBold,
      color: rgb(0.1, 0.12, 0.16),
    });
  });
  y -= 50;

  // 6 Ability Scores
  drawSectionHeading('Ability Scores & Modifiers');
  const abilities: Array<[string, number]> = [
    ['STR', str],
    ['DEX', dex],
    ['CON', con],
    ['INT', intScore],
    ['WIS', wis],
    ['CHA', cha],
  ];
  const abW = contentWidth / 6;
  abilities.forEach(([label, score], idx) => {
    const x = margin + idx * abW;
    page.drawRectangle({
      x: x + 2,
      y: y - 36,
      width: abW - 4,
      height: 40,
      borderColor: rgb(0.76, 0.62, 0.31),
      borderWidth: 0.75,
      color: rgb(0.99, 0.98, 0.95),
    });
    page.drawText(label, {
      x: x + 8,
      y: y - 10,
      size: 8,
      font: fontBold,
      color: rgb(0.55, 0.14, 0.16),
    });
    page.drawText(`${score} (${fmtMod(score)})`, {
      x: x + 8,
      y: y - 27,
      size: 11,
      font: fontBold,
      color: rgb(0.1, 0.12, 0.16),
    });
  });
  y -= 54;

  // Offense & Tactical Profile
  drawSectionHeading('Offense, Proficiencies & Masteries');
  drawParagraph(
    'Primary Attack',
    `${hero.attackName || 'Primary Attack'} — Damage: ${hero.damageFormula || '1d8'} (${hero.attackModifierAbility || 'Strength'})${
      typeof hero.expectedDpr === 'number' ? ` | Expected DPR: ${hero.expectedDpr.toFixed(1)}` : ''
    }${hero.archetype ? ` | Baseline: ${hero.archetype}` : ''}`
  );
  if (sheet.savingThrowProficiencies?.length) {
    drawParagraph('Saving Throw Proficiencies', sheet.savingThrowProficiencies.join(', '));
  }
  if (sheet.skillProficiencies?.length) {
    drawParagraph('Skill Proficiencies', sheet.skillProficiencies.join(', '));
  }
  if (sheet.weaponMasteries?.length) {
    drawParagraph('Weapon Masteries (2024)', sheet.weaponMasteries.join(', '));
  }
  if (typeof sheet.passivePerception === 'number') {
    drawParagraph('Passive Perception', String(sheet.passivePerception));
  }
  drawParagraph('Senses', sheet.senses);
  drawParagraph('Languages', sheet.languages);

  // Extended Sheet Sections (optional)
  if (sheet.equipmentNotes || sheet.featuresAndTraits || sheet.spellsNotes || sheet.backstoryNotes) {
    drawSectionHeading('Equipment, Features, Spells & Backstory');
    drawParagraph('Equipment & Inventory', sheet.equipmentNotes);
    drawParagraph('Features & Traits', sheet.featuresAndTraits);
    drawParagraph('Spells & Spellcasting', sheet.spellsNotes);
    drawParagraph('Backstory & Notes', sheet.backstoryNotes);
  }

  // Footer
  page.drawText("Generated by Sparnarok: The Architect's Codex (D&D 5e 2024)", {
    x: margin,
    y: 20,
    size: 8,
    font: fontRegular,
    color: rgb(0.45, 0.45, 0.5),
  });

  return pdfDoc.save();
}

/**
 * Genera y descarga el archivo PDF de la hoja de personaje en el navegador.
 */
export async function downloadHeroPdfFile(
  filename: string,
  hero: CreateCustomHeroRequestDto
): Promise<void> {
  const bytes = await buildHeroSheetPdfBytes(hero);
  const blob = new Blob([bytes.buffer as ArrayBuffer], { type: 'application/pdf' });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = filename.endsWith('.pdf') ? filename : `${filename}.pdf`;
  link.click();
  URL.revokeObjectURL(url);
}
