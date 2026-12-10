export type LiveCombatLogType = 'damage' | 'heal' | 'condition' | 'turn' | 'info';

export interface LiveCombatLogEntry {
  id: string;
  timestamp: string;
  round: number;
  type: LiveCombatLogType;
  message: string;
}

/**
 * Formatea las entradas del Registro de Combate en Vivo a formato Markdown.
 */
export function formatLiveCombatLogMarkdown(
  entries: readonly LiveCombatLogEntry[],
  partyName: string
): string {
  const lines = [
    `# Registro de Combate en Vivo — ${partyName}`,
    '',
    `Total de eventos: ${entries.length}`,
    '',
    ...entries.map((e) => `- **[${e.timestamp}] (Ronda ${e.round})** ${e.message}`),
    '',
  ];
  return lines.join('\n');
}
