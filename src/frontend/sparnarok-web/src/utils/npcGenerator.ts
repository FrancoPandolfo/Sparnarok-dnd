export interface GeneratedNpc {
  id: string;
  name: string;
  species: string;
  role: string;
  trait: string;
  motivation: string;
}

const FIRST_NAMES = [
  'Aelar', 'Bryn', 'Caelum', 'Daria', 'Eldrin', 'Fiora', 'Garrick', 'Helena',
  'Ivor', 'Jora', 'Kaelen', 'Lyra', 'Marek', 'Nadia', 'Orin', 'Petra',
  'Quin', 'Rowan', 'Soren', 'Talia', 'Ulric', 'Vesper', 'Wren', 'Yara',
] as const;

const SURNAMES = [
  'Ashford', 'Blackwood', 'Copperkettle', 'Dawnstrider', 'Emberfall', 'Frostbeard',
  'Goldleaf', 'Hawthorne', 'Ironfoot', 'Mistwalker', 'Nightbreeze', 'Oakenshield',
  'Ravencrest', 'Silverbrook', 'Stormwind', 'Thornhill',
] as const;

// Especies oficiales del Player's Handbook D&D 2024
const SPECIES_ES = [
  'Humano', 'Elfo', 'Enano', 'Mediano', 'Dracónido', 'Gnomo', 'Goliat', 'Orco', 'Tiefling', 'Aasimar',
] as const;

const SPECIES_EN = [
  'Human', 'Elf', 'Dwarf', 'Halfling', 'Dragonborn', 'Gnome', 'Goliath', 'Orc', 'Tiefling', 'Aasimar',
] as const;

const ROLES_ES = [
  'Tabernero', 'Herrero', 'Mercader ambulante', 'Capitán de la guardia',
  'Erudito arcano', 'Herbolaria', 'Contrabandista', 'Sacerdote local',
  'Cazarrecompensas', 'Cartógrafo', 'Alquimista', 'Posadero retirado',
] as const;

const ROLES_EN = [
  'Tavernkeeper', 'Blacksmith', 'Traveling Merchant', 'Guard Captain',
  'Arcane Scholar', 'Herbalist', 'Smuggler', 'Local Priest',
  'Bounty Hunter', 'Cartographer', 'Alchemist', 'Retired Innkeeper',
] as const;

const TRAITS_ES = [
  'Habla en susurros y mira constantemente por encima del hombro',
  'Tiene una cicatriz plateada en la mejilla y ríe con facilidad',
  'Siempre está afilando una pequeña daga de hueso',
  'Usa un monóculo agrietado y cita proverbios antiguos',
  'Lleva un cuervo domesticado en el hombro',
  'Nunca olvida un favor ni una deuda',
] as const;

const TRAITS_EN = [
  'Speaks in whispers and constantly glances over their shoulder',
  'Bears a silver scar across the cheek and laughs easily',
  'Always sharpening a small bone dagger',
  'Wears a cracked monocle and quotes ancient proverbs',
  'Keeps a tame raven perched on their shoulder',
  'Never forgets a favor or a debt',
] as const;

const MOTIVATIONS_ES = [
  'Busca financiar una expedición a ruinas olvidadas',
  'Protege en secreto a un familiar perseguido por un gremio',
  'Quiere recuperar una reliquia robada hace diez años',
  'Intenta pagar una deuda imposible con un noble local',
  'Colecciona rumores sobre dragones y cultos ocultos',
  'Desea retirarse en paz lejos de la política de la ciudad',
] as const;

const MOTIVATIONS_EN = [
  'Seeking funds for an expedition into forgotten ruins',
  'Secretly protecting a relative hunted by a guild',
  'Wants to recover a family relic stolen ten years ago',
  'Trying to pay off an impossible debt to a local noble',
  'Collects rumors about dragons and hidden cults',
  'Hopes to retire in peace far from city politics',
] as const;

type RngFn = () => number;

function pick<T>(list: readonly T[], rngFn: RngFn): T {
  const idx = Math.min(list.length - 1, Math.floor(Math.max(0, rngFn()) * list.length));
  return list[idx];
}

/**
 * Genera un NPC improvisado con especie oficial D&D 2024, rol, rasgo y motivación.
 */
export function generateQuickNpc(lang: string = 'es', rngFn: RngFn = Math.random): GeneratedNpc {
  const isEs = lang.toLowerCase().startsWith('es');
  const first = pick(FIRST_NAMES, rngFn);
  const last = pick(SURNAMES, rngFn);

  return {
    id: `npc-${Date.now()}-${Math.floor(rngFn() * 100000)}`,
    name: `${first} ${last}`,
    species: pick(isEs ? SPECIES_ES : SPECIES_EN, rngFn),
    role: pick(isEs ? ROLES_ES : ROLES_EN, rngFn),
    trait: pick(isEs ? TRAITS_ES : TRAITS_EN, rngFn),
    motivation: pick(isEs ? MOTIVATIONS_ES : MOTIVATIONS_EN, rngFn),
  };
}

export function loadSavedNpcs(partyId: string): GeneratedNpc[] {
  const key = `sparnarok_party_npcs_${partyId || 'quick-session'}`;
  try {
    const raw = window.localStorage.getItem(key);
    if (raw) {
      const parsed = JSON.parse(raw);
      if (Array.isArray(parsed)) return parsed as GeneratedNpc[];
    }
  } catch {
    // Fallback limpio
  }
  return [];
}

export function saveSavedNpcs(partyId: string, npcs: GeneratedNpc[]): void {
  const key = `sparnarok_party_npcs_${partyId || 'quick-session'}`;
  try {
    window.localStorage.setItem(key, JSON.stringify(npcs));
  } catch {
    // Ignorar errores de cuota
  }
}
