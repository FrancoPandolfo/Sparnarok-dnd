import type {
  LiveCombatDmProjectionDto,
  LiveCombatPlayerProjectionDto,
  PartyRole,
} from '../types/liveCombat';
import type { LiveCombatLogEntry } from '../components/LiveCombatLogPanel';
import type { SpellSlotsState } from './spellSlots';

export interface SessionSummaryInput {
  partyName: string;
  role: PartyRole;
  exportedAtIso: string;
  combatState: LiveCombatDmProjectionDto | LiveCombatPlayerProjectionDto | null;
  combatLog: readonly LiveCombatLogEntry[];
  spellSlots: SpellSlotsState | null;
}

/**
 * Formatea un resumen consolidado de la sesión de juego en Markdown,
 * respetando estrictamente la proyección por rol (anti-metagaming para Jugadores).
 */
export function formatSessionSummaryMarkdown(input: SessionSummaryInput): string {
  const { partyName, role, exportedAtIso, combatState, combatLog, spellSlots } = input;
  const isDm = role === 'DungeonMaster';

  const lines: string[] = [
    `# Resumen de Sesión — ${partyName}`,
    '',
    `- **Fecha:** ${exportedAtIso}`,
    `- **Vista:** ${isDm ? 'Dungeon Master' : 'Jugador'}`,
  ];

  if (combatState) {
    lines.push(`- **Estado del Combate:** ${combatState.status} (Ronda ${combatState.currentRound})`);
    lines.push('');
    lines.push('## Orden de Iniciativa');
    lines.push('');

    if (combatState.combatants.length === 0) {
      lines.push('_Sin combatientes registrados._');
    } else if (isDm) {
      lines.push('| # | Combatiente | Iniciativa | HP | CA | Visibilidad |');
      lines.push('|---|-------------|------------|----|----|-------------|');
      combatState.combatants.forEach((c, idx) => {
        const dmC = c as LiveCombatDmProjectionDto['combatants'][number];
        lines.push(
          `| ${idx + 1} | ${dmC.name} | ${dmC.initiative ?? '-'} | ${dmC.currentHp}/${dmC.maxHp} | ${dmC.armorClass} | ${dmC.isVisibleToPlayers ? 'Visible' : 'Oculto'} |`
        );
      });
    } else {
      lines.push('| # | Combatiente | Iniciativa | Salud |');
      lines.push('|---|-------------|------------|-------|');
      combatState.combatants.forEach((c, idx) => {
        const plC = c as LiveCombatPlayerProjectionDto['combatants'][number];
        const health =
          plC.isPlayerCharacter && plC.currentHp !== undefined && plC.currentHp !== null
            ? `${plC.currentHp}/${plC.maxHp}`
            : plC.healthStatus;
        lines.push(`| ${idx + 1} | ${plC.name} | ${plC.initiative ?? '-'} | ${health} |`);
      });
    }
  } else {
    lines.push('- **Estado del Combate:** Sin combate activo');
  }

  if (spellSlots && Object.keys(spellSlots.slots).length > 0) {
    lines.push('');
    lines.push(`## Espacios de Conjuro (${spellSlots.casterType} — Nv ${spellSlots.level})`);
    lines.push('');
    const sorted = Object.entries(spellSlots.slots).sort((a, b) => Number(a[0]) - Number(b[0]));
    for (const [lvl, entry] of sorted) {
      const remaining = Math.max(0, entry.max - entry.used);
      lines.push(`- **Nivel ${lvl}:** ${remaining}/${entry.max} disponibles`);
    }
  }

  if (isDm && combatLog.length > 0) {
    lines.push('');
    lines.push(`## Registro de Combate (${combatLog.length} eventos)`);
    lines.push('');
    for (const entry of combatLog) {
      lines.push(`- **[${entry.timestamp}] (Ronda ${entry.round})** ${entry.message}`);
    }
  }

  lines.push('');
  return lines.join('\n');
}
