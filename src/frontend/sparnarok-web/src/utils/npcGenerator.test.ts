import { describe, it, expect } from 'vitest';
import { generateQuickNpc } from './npcGenerator';

describe('generateQuickNpc', () => {
  it('generates deterministic Spanish and English NPCs with D&D 2024 species', () => {
    const esNpc = generateQuickNpc('es', () => 0);
    expect(esNpc.name).toBe('Aelar Ashford');
    expect(esNpc.species).toBe('Humano');
    expect(esNpc.role).toBe('Tabernero');
    expect(esNpc.trait.length).toBeGreaterThan(5);
    expect(esNpc.motivation.length).toBeGreaterThan(5);

    const enNpc = generateQuickNpc('en', () => 0.99);
    expect(enNpc.species).toBe('Aasimar');
    expect(enNpc.role).toBe('Retired Innkeeper');
  });
});
