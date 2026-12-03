import type { MontecarloResultDto } from '../types/dnd';

/**
 * Serializa los resultados de una simulación de Montecarlo a JSON formateado.
 */
export function formatSimulationAsJson(result: MontecarloResultDto): string {
  return JSON.stringify(
    {
      exportedAtUtc: new Date().toISOString(),
      ...result,
    },
    null,
    2
  );
}

/**
 * Genera un reporte táctico en formato Markdown con las métricas clave de la simulación.
 */
export function formatSimulationAsMarkdown(result: MontecarloResultDto): string {
  const survival =
    result.teamASurvivalRate != null ? `${result.teamASurvivalRate}%` : `${result.combatantAWinRate}%`;

  const lines = [
    `# Sparnarok — Reporte de Simulación Táctica (Montecarlo)`,
    ``,
    `- **Enfrentamiento:** ${result.combatantAName} (${result.weaponAName}) vs ${result.combatantBName} (${result.weaponBName})`,
    `- **Iteraciones:** ${result.totalIterations.toLocaleString()}`,
    `- **Tiempo de ejecución:** ${result.executionTimeMs} ms`,
    ``,
    `## Métricas de Victoria`,
    ``,
    `| Bando | Win Rate | Victorias | DPR Promedio |`,
    `| :--- | :---: | :---: | :---: |`,
    `| **${result.combatantAName}** | ${result.combatantAWinRate}% | ${result.combatantAWins.toLocaleString()} | ${result.averageDamagePerRoundA} |`,
    `| **${result.combatantBName}** | ${result.combatantBWinRate}% | ${result.combatantBWins.toLocaleString()} | ${result.averageDamagePerRoundB} |`,
    ``,
    `## Supervivencia y Duración`,
    ``,
    `- **Empates:** ${result.drawRate}% (${result.draws.toLocaleString()})`,
    `- **Tasa de Supervivencia (Equipo A):** ${survival}`,
    `- **Rondas Promedio:** ${result.averageRounds}`,
    ``,
  ];

  return lines.join('\n');
}

/**
 * Descarga un archivo de texto en el navegador usando un Blob temporal.
 */
export function downloadTextFile(filename: string, content: string, mimeType: string): void {
  const blob = new Blob([content], { type: mimeType });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  URL.revokeObjectURL(url);
}
