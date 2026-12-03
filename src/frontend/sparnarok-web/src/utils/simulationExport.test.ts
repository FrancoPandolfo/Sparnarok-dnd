import { describe, it, expect } from 'vitest';
import type { MontecarloResultDto } from '../types/dnd';
import { formatSimulationAsJson, formatSimulationAsMarkdown } from './simulationExport';

const SAMPLE_RESULT: MontecarloResultDto = {
  combatantAName: 'La Guardia de Invierno',
  weaponAName: 'Longsword',
  combatantBName: 'Gorgon Vanguard',
  weaponBName: 'Halberd',
  totalIterations: 10000,
  combatantAWins: 7200,
  combatantBWins: 2700,
  draws: 100,
  combatantAWinRate: 72,
  combatantBWinRate: 27,
  drawRate: 1,
  averageRounds: 4.5,
  averageDamagePerRoundA: 34.2,
  averageDamagePerRoundB: 19.8,
  teamASurvivalRate: 85.5,
  executionTimeMs: 42,
};

describe('simulationExport utilities', () => {
  it('formats simulation result as valid JSON with exportedAtUtc', () => {
    const json = formatSimulationAsJson(SAMPLE_RESULT);
    const parsed = JSON.parse(json);

    expect(parsed.combatantAName).toBe('La Guardia de Invierno');
    expect(parsed.totalIterations).toBe(10000);
    expect(parsed.teamASurvivalRate).toBe(85.5);
    expect(typeof parsed.exportedAtUtc).toBe('string');
  });

  it('formats simulation result as a Markdown tactical report', () => {
    const md = formatSimulationAsMarkdown(SAMPLE_RESULT);

    expect(md).toContain('# Sparnarok — Reporte de Simulación Táctica (Montecarlo)');
    expect(md).toContain('La Guardia de Invierno');
    expect(md).toContain('Gorgon Vanguard');
    expect(md).toContain('72%');
    expect(md).toContain('85.5%');
    expect(md).toContain('4.5');
  });
});
