import type { AbilityScoreType, MasteryProperty } from '../types/dnd';

export interface Dnd2024SubclassDef {
  id: string;
  labelEn: string;
  labelEs: string;
}

export interface Dnd2024ClassDef {
  id: string;
  labelEn: string;
  labelEs: string;
  hitDie: 'd6' | 'd8' | 'd10' | 'd12';
  primaryAbility: AbilityScoreType;
  savingThrows: [AbilityScoreType, AbilityScoreType];
  defaultDprArchetype:
    | 'Fighter 2H'
    | 'Ranger Ranged'
    | 'Paladin 2H'
    | 'Barbarian 2H'
    | 'Rogue Sneak Attack'
    | 'Warlock Eldritch Blast';
  subclasses: readonly Dnd2024SubclassDef[];
}

export interface Dnd2024SpeciesDef {
  id: string;
  labelEn: string;
  labelEs: string;
  baseSpeed: number;
}

export interface Dnd2024SkillDef {
  id: string;
  labelEn: string;
  labelEs: string;
  ability: AbilityScoreType;
}

/**
 * Catálogo oficial completo de las 12 clases base y 48 subclases del Player's Handbook D&D 5e (2024).
 */
export const DND_2024_CLASSES: readonly Dnd2024ClassDef[] = [
  {
    id: 'Barbarian',
    labelEn: 'Barbarian',
    labelEs: 'Bárbaro',
    hitDie: 'd12',
    primaryAbility: 'Strength',
    savingThrows: ['Strength', 'Constitution'],
    defaultDprArchetype: 'Barbarian 2H',
    subclasses: [
      { id: 'Path of the Berserker', labelEn: 'Path of the Berserker', labelEs: 'Senda del Berserker' },
      { id: 'Path of the Wild Heart', labelEn: 'Path of the Wild Heart', labelEs: 'Senda del Corazón Salvaje' },
      { id: 'Path of the World Tree', labelEn: 'Path of the World Tree', labelEs: 'Senda del Árbol del Mundo' },
      { id: 'Path of the Zealot', labelEn: 'Path of the Zealot', labelEs: 'Senda del Fanático' },
    ],
  },
  {
    id: 'Bard',
    labelEn: 'Bard',
    labelEs: 'Bardo',
    hitDie: 'd8',
    primaryAbility: 'Charisma',
    savingThrows: ['Dexterity', 'Charisma'],
    defaultDprArchetype: 'Warlock Eldritch Blast',
    subclasses: [
      { id: 'College of Dance', labelEn: 'College of Dance', labelEs: 'Colegio de la Danza' },
      { id: 'College of Glamour', labelEn: 'College of Glamour', labelEs: 'Colegio del Glamour' },
      { id: 'College of Lore', labelEn: 'College of Lore', labelEs: 'Colegio del Conocimiento' },
      { id: 'College of Valor', labelEn: 'College of Valor', labelEs: 'Colegio del Valor' },
    ],
  },
  {
    id: 'Cleric',
    labelEn: 'Cleric',
    labelEs: 'Clérigo',
    hitDie: 'd8',
    primaryAbility: 'Wisdom',
    savingThrows: ['Wisdom', 'Charisma'],
    defaultDprArchetype: 'Paladin 2H',
    subclasses: [
      { id: 'Life Domain', labelEn: 'Life Domain', labelEs: 'Dominio de la Vida' },
      { id: 'Light Domain', labelEn: 'Light Domain', labelEs: 'Dominio de la Luz' },
      { id: 'Trickery Domain', labelEn: 'Trickery Domain', labelEs: 'Dominio del Engaño' },
      { id: 'War Domain', labelEn: 'War Domain', labelEs: 'Dominio de la Guerra' },
    ],
  },
  {
    id: 'Druid',
    labelEn: 'Druid',
    labelEs: 'Druida',
    hitDie: 'd8',
    primaryAbility: 'Wisdom',
    savingThrows: ['Intelligence', 'Wisdom'],
    defaultDprArchetype: 'Warlock Eldritch Blast',
    subclasses: [
      { id: 'Circle of the Land', labelEn: 'Circle of the Land', labelEs: 'Círculo de la Tierra' },
      { id: 'Circle of the Moon', labelEn: 'Circle of the Moon', labelEs: 'Círculo de la Luna' },
      { id: 'Circle of the Sea', labelEn: 'Circle of the Sea', labelEs: 'Círculo del Mar' },
      { id: 'Circle of the Stars', labelEn: 'Circle of the Stars', labelEs: 'Círculo de las Estrellas' },
    ],
  },
  {
    id: 'Fighter',
    labelEn: 'Fighter',
    labelEs: 'Guerrero',
    hitDie: 'd10',
    primaryAbility: 'Strength',
    savingThrows: ['Strength', 'Constitution'],
    defaultDprArchetype: 'Fighter 2H',
    subclasses: [
      { id: 'Battle Master', labelEn: 'Battle Master', labelEs: 'Maestro de Batalla' },
      { id: 'Champion', labelEn: 'Champion', labelEs: 'Campeón' },
      { id: 'Eldritch Knight', labelEn: 'Eldritch Knight', labelEs: 'Caballero Sobrenatural' },
      { id: 'Psi Warrior', labelEn: 'Psi Warrior', labelEs: 'Guerrero Psiónico' },
    ],
  },
  {
    id: 'Monk',
    labelEn: 'Monk',
    labelEs: 'Monje',
    hitDie: 'd8',
    primaryAbility: 'Dexterity',
    savingThrows: ['Strength', 'Dexterity'],
    defaultDprArchetype: 'Rogue Sneak Attack',
    subclasses: [
      { id: 'Warrior of Mercy', labelEn: 'Warrior of Mercy', labelEs: 'Guerrero de la Misericordia' },
      { id: 'Warrior of Shadow', labelEn: 'Warrior of Shadow', labelEs: 'Guerrero de las Sombras' },
      { id: 'Warrior of the Elements', labelEn: 'Warrior of the Elements', labelEs: 'Guerrero de los Elementos' },
      { id: 'Warrior of the Open Hand', labelEn: 'Warrior of the Open Hand', labelEs: 'Guerrero de la Mano Abierta' },
    ],
  },
  {
    id: 'Paladin',
    labelEn: 'Paladin',
    labelEs: 'Paladín',
    hitDie: 'd10',
    primaryAbility: 'Strength',
    savingThrows: ['Wisdom', 'Charisma'],
    defaultDprArchetype: 'Paladin 2H',
    subclasses: [
      { id: 'Oath of Devotion', labelEn: 'Oath of Devotion', labelEs: 'Juramento de Devoción' },
      { id: 'Oath of Glory', labelEn: 'Oath of Glory', labelEs: 'Juramento de Gloria' },
      { id: 'Oath of the Ancients', labelEn: 'Oath of the Ancients', labelEs: 'Juramento de los Antiguos' },
      { id: 'Oath of Vengeance', labelEn: 'Oath of Vengeance', labelEs: 'Juramento de Venganza' },
    ],
  },
  {
    id: 'Ranger',
    labelEn: 'Ranger',
    labelEs: 'Explorador',
    hitDie: 'd10',
    primaryAbility: 'Dexterity',
    savingThrows: ['Strength', 'Dexterity'],
    defaultDprArchetype: 'Ranger Ranged',
    subclasses: [
      { id: 'Beast Master', labelEn: 'Beast Master', labelEs: 'Señor de las Bestias' },
      { id: 'Fey Wanderer', labelEn: 'Fey Wanderer', labelEs: 'Caminante Feérico' },
      { id: 'Gloom Stalker', labelEn: 'Gloom Stalker', labelEs: 'Acechador de la Penumbra' },
      { id: 'Hunter', labelEn: 'Hunter', labelEs: 'Cazador' },
    ],
  },
  {
    id: 'Rogue',
    labelEn: 'Rogue',
    labelEs: 'Pícaro',
    hitDie: 'd8',
    primaryAbility: 'Dexterity',
    savingThrows: ['Dexterity', 'Intelligence'],
    defaultDprArchetype: 'Rogue Sneak Attack',
    subclasses: [
      { id: 'Arcane Trickster', labelEn: 'Arcane Trickster', labelEs: 'Bribón Arcano' },
      { id: 'Assassin', labelEn: 'Assassin', labelEs: 'Asesino' },
      { id: 'Soulknife', labelEn: 'Soulknife', labelEs: 'Cuchillo del Alma' },
      { id: 'Thief', labelEn: 'Thief', labelEs: 'Ladrón' },
    ],
  },
  {
    id: 'Sorcerer',
    labelEn: 'Sorcerer',
    labelEs: 'Hechicero',
    hitDie: 'd6',
    primaryAbility: 'Charisma',
    savingThrows: ['Constitution', 'Charisma'],
    defaultDprArchetype: 'Warlock Eldritch Blast',
    subclasses: [
      { id: 'Aberrant Sorcery', labelEn: 'Aberrant Sorcery', labelEs: 'Hechicería Aberrante' },
      { id: 'Clockwork Sorcery', labelEn: 'Clockwork Sorcery', labelEs: 'Hechicería Mecánica' },
      { id: 'Draconic Sorcery', labelEn: 'Draconic Sorcery', labelEs: 'Hechicería Dracónica' },
      { id: 'Wild Magic Sorcery', labelEn: 'Wild Magic Sorcery', labelEs: 'Hechicería de Magia Salvaje' },
    ],
  },
  {
    id: 'Warlock',
    labelEn: 'Warlock',
    labelEs: 'Brujo',
    hitDie: 'd8',
    primaryAbility: 'Charisma',
    savingThrows: ['Wisdom', 'Charisma'],
    defaultDprArchetype: 'Warlock Eldritch Blast',
    subclasses: [
      { id: 'Archfey Patron', labelEn: 'Archfey Patron', labelEs: 'Patrón Archifata' },
      { id: 'Celestial Patron', labelEn: 'Celestial Patron', labelEs: 'Patrón Celestial' },
      { id: 'Fiend Patron', labelEn: 'Fiend Patron', labelEs: 'Patrón Infernal' },
      { id: 'Great Old One Patron', labelEn: 'Great Old One Patron', labelEs: 'Patrón Gran Antiguo' },
    ],
  },
  {
    id: 'Wizard',
    labelEn: 'Wizard',
    labelEs: 'Mago',
    hitDie: 'd6',
    primaryAbility: 'Intelligence',
    savingThrows: ['Intelligence', 'Wisdom'],
    defaultDprArchetype: 'Warlock Eldritch Blast',
    subclasses: [
      { id: 'Abjurer', labelEn: 'Abjurer', labelEs: 'Abjurador' },
      { id: 'Diviner', labelEn: 'Diviner', labelEs: 'Adivinador' },
      { id: 'Evoker', labelEn: 'Evoker', labelEs: 'Evocador' },
      { id: 'Illusionist', labelEn: 'Illusionist', labelEs: 'Ilusionista' },
    ],
  },
] as const;

/**
 * Las 10 especies oficiales del Player's Handbook D&D 5e (2024).
 */
export const DND_2024_SPECIES: readonly Dnd2024SpeciesDef[] = [
  { id: 'Aasimar', labelEn: 'Aasimar', labelEs: 'Aasimar', baseSpeed: 30 },
  { id: 'Dragonborn', labelEn: 'Dragonborn', labelEs: 'Dracónido', baseSpeed: 30 },
  { id: 'Dwarf', labelEn: 'Dwarf', labelEs: 'Enano', baseSpeed: 30 },
  { id: 'Elf', labelEn: 'Elf', labelEs: 'Elfo', baseSpeed: 30 },
  { id: 'Gnome', labelEn: 'Gnome', labelEs: 'Gnomo', baseSpeed: 30 },
  { id: 'Goliath', labelEn: 'Goliath', labelEs: 'Goliat', baseSpeed: 35 },
  { id: 'Halfling', labelEn: 'Halfling', labelEs: 'Mediano', baseSpeed: 30 },
  { id: 'Human', labelEn: 'Human', labelEs: 'Humano', baseSpeed: 30 },
  { id: 'Orc', labelEn: 'Orc', labelEs: 'Orco', baseSpeed: 30 },
  { id: 'Tiefling', labelEn: 'Tiefling', labelEs: 'Tiefling', baseSpeed: 30 },
] as const;

/**
 * Los 16 trasfondos oficiales del Player's Handbook D&D 5e (2024).
 */
export const DND_2024_BACKGROUNDS: readonly { id: string; labelEn: string; labelEs: string }[] = [
  { id: 'Acolyte', labelEn: 'Acolyte', labelEs: 'Acólito' },
  { id: 'Artisan', labelEn: 'Artisan', labelEs: 'Artesano' },
  { id: 'Charlatan', labelEn: 'Charlatan', labelEs: 'Charlatán' },
  { id: 'Criminal', labelEn: 'Criminal', labelEs: 'Criminal' },
  { id: 'Entertainer', labelEn: 'Entertainer', labelEs: 'Artista' },
  { id: 'Farmer', labelEn: 'Farmer', labelEs: 'Granjero' },
  { id: 'Guard', labelEn: 'Guard', labelEs: 'Guardia' },
  { id: 'Guide', labelEn: 'Guide', labelEs: 'Guía' },
  { id: 'Hermit', labelEn: 'Hermit', labelEs: 'Ermitaño' },
  { id: 'Merchant', labelEn: 'Merchant', labelEs: 'Mercader' },
  { id: 'Noble', labelEn: 'Noble', labelEs: 'Noble' },
  { id: 'Sage', labelEn: 'Sage', labelEs: 'Sabio' },
  { id: 'Sailor', labelEn: 'Sailor', labelEs: 'Marinero' },
  { id: 'Scribe', labelEn: 'Scribe', labelEs: 'Escriba' },
  { id: 'Soldier', labelEn: 'Soldier', labelEs: 'Soldado' },
  { id: 'Wayfarer', labelEn: 'Wayfarer', labelEs: 'Caminante' },
] as const;

export const DND_2024_ALIGNMENTS: readonly { id: string; labelEn: string; labelEs: string }[] = [
  { id: 'Lawful Good', labelEn: 'Lawful Good', labelEs: 'Legal Bueno' },
  { id: 'Neutral Good', labelEn: 'Neutral Good', labelEs: 'Neutral Bueno' },
  { id: 'Chaotic Good', labelEn: 'Chaotic Good', labelEs: 'Caótico Bueno' },
  { id: 'Lawful Neutral', labelEn: 'Lawful Neutral', labelEs: 'Legal Neutral' },
  { id: 'True Neutral', labelEn: 'True Neutral', labelEs: 'Neutral Auténtico' },
  { id: 'Chaotic Neutral', labelEn: 'Chaotic Neutral', labelEs: 'Caótico Neutral' },
  { id: 'Lawful Evil', labelEn: 'Lawful Evil', labelEs: 'Legal Maligno' },
  { id: 'Neutral Evil', labelEn: 'Neutral Evil', labelEs: 'Neutral Maligno' },
  { id: 'Chaotic Evil', labelEn: 'Chaotic Evil', labelEs: 'Caótico Maligno' },
  { id: 'Unaligned', labelEn: 'Unaligned', labelEs: 'Sin Alineamiento' },
] as const;

export const DND_2024_SKILLS: readonly Dnd2024SkillDef[] = [
  { id: 'Acrobatics', labelEn: 'Acrobatics', labelEs: 'Acrobacias', ability: 'Dexterity' },
  { id: 'Animal Handling', labelEn: 'Animal Handling', labelEs: 'Trato con Animales', ability: 'Wisdom' },
  { id: 'Arcana', labelEn: 'Arcana', labelEs: 'Conocimiento Arcano', ability: 'Intelligence' },
  { id: 'Athletics', labelEn: 'Athletics', labelEs: 'Atletismo', ability: 'Strength' },
  { id: 'Deception', labelEn: 'Deception', labelEs: 'Engaño', ability: 'Charisma' },
  { id: 'History', labelEn: 'History', labelEs: 'Historia', ability: 'Intelligence' },
  { id: 'Insight', labelEn: 'Insight', labelEs: 'Perspicacia', ability: 'Wisdom' },
  { id: 'Intimidation', labelEn: 'Intimidation', labelEs: 'Intimidación', ability: 'Charisma' },
  { id: 'Investigation', labelEn: 'Investigation', labelEs: 'Investigación', ability: 'Intelligence' },
  { id: 'Medicine', labelEn: 'Medicine', labelEs: 'Medicina', ability: 'Wisdom' },
  { id: 'Nature', labelEn: 'Nature', labelEs: 'Naturaleza', ability: 'Intelligence' },
  { id: 'Perception', labelEn: 'Perception', labelEs: 'Percepción', ability: 'Wisdom' },
  { id: 'Performance', labelEn: 'Performance', labelEs: 'Interpretación', ability: 'Charisma' },
  { id: 'Persuasion', labelEn: 'Persuasion', labelEs: 'Persuasión', ability: 'Charisma' },
  { id: 'Religion', labelEn: 'Religion', labelEs: 'Religión', ability: 'Intelligence' },
  { id: 'Sleight of Hand', labelEn: 'Sleight of Hand', labelEs: 'Juego de Manos', ability: 'Dexterity' },
  { id: 'Stealth', labelEn: 'Stealth', labelEs: 'Sigilo', ability: 'Dexterity' },
  { id: 'Survival', labelEn: 'Survival', labelEs: 'Supervivencia', ability: 'Wisdom' },
] as const;

export const DND_2024_WEAPON_MASTERIES: readonly MasteryProperty[] = [
  'Cleave',
  'Graze',
  'Nick',
  'Push',
  'Sap',
  'Slow',
  'Topple',
  'Vex',
] as const;

export function findDnd2024Class(classId?: string | null): Dnd2024ClassDef | undefined {
  if (!classId) return undefined;
  const normalized = classId.trim().toLowerCase();
  return DND_2024_CLASSES.find(
    (c) => c.id.toLowerCase() === normalized || c.labelEs.toLowerCase() === normalized
  );
}

export function computeProficiencyBonusForLevel(level: number): number {
  const clamped = Math.min(20, Math.max(1, Math.round(level || 1)));
  return Math.floor((clamped - 1) / 4) + 2;
}
