import type { LiveCombatantDmDto, LiveCombatantPlayerDto } from '../types/liveCombat';

export type LiveCombatantView = LiveCombatantDmDto | LiveCombatantPlayerDto;

export interface LiveCombatAnalytics {
  totalCombatants: number;
  heroesTotal: number;
  heroesAlive: number;
  heroSurvivalRate: number;
  heroHpCurrent: number;
  heroHpMax: number;
  heroHpPercent: number;
  enemiesTotal: number;
  enemiesAlive: number;
  enemiesBloodied: number;
  enemiesDown: number;
  enemyHpCurrent: number | null;
  enemyHpMax: number | null;
  enemyHpPercent: number | null;
  hiddenEnemiesCount: number;
}

function isCombatantDown(c: LiveCombatantView): boolean {
  if (typeof c.currentHp === 'number') {
    return c.currentHp <= 0;
  }
  if ('healthStatus' in c && typeof c.healthStatus === 'string') {
    return c.healthStatus.toLowerCase() === 'down';
  }
  return false;
}

function isCombatantBloodied(c: LiveCombatantView): boolean {
  if (isCombatantDown(c)) return false;
  if (typeof c.currentHp === 'number' && typeof c.maxHp === 'number' && c.maxHp > 0) {
    return c.currentHp <= c.maxHp / 2;
  }
  if ('healthStatus' in c && typeof c.healthStatus === 'string') {
    return c.healthStatus.toLowerCase() === 'bloodied';
  }
  return false;
}

/**
 * Calcula métricas tácticas en tiempo real respetando la proyección asimétrica DM vs Jugador.
 */
export function computeLiveCombatAnalytics(
  combatants: LiveCombatantView[],
  isDm: boolean
): LiveCombatAnalytics {
  const heroes = combatants.filter((c) => c.isPlayerCharacter);
  const enemies = combatants.filter((c) => !c.isPlayerCharacter);

  const heroesAlive = heroes.filter((h) => !isCombatantDown(h)).length;
  const heroSurvivalRate = heroes.length > 0 ? Math.round((heroesAlive / heroes.length) * 100) : 0;

  let heroHpCurrent = 0;
  let heroHpMax = 0;
  for (const h of heroes) {
    if (typeof h.currentHp === 'number' && typeof h.maxHp === 'number' && h.maxHp > 0) {
      heroHpCurrent += Math.max(0, h.currentHp);
      heroHpMax += h.maxHp;
    }
  }
  const heroHpPercent = heroHpMax > 0 ? Math.round((heroHpCurrent / heroHpMax) * 100) : 0;

  const enemiesDown = enemies.filter((e) => isCombatantDown(e)).length;
  const enemiesAlive = enemies.length - enemiesDown;
  const enemiesBloodied = enemies.filter((e) => isCombatantBloodied(e)).length;

  let enemyHpCurrent: number | null = null;
  let enemyHpMax: number | null = null;
  let enemyHpPercent: number | null = null;
  let hiddenEnemiesCount = 0;

  if (isDm) {
    let cur = 0;
    let max = 0;
    for (const e of enemies) {
      if (typeof e.currentHp === 'number' && typeof e.maxHp === 'number' && e.maxHp > 0) {
        cur += Math.max(0, e.currentHp);
        max += e.maxHp;
      }
      if ('isVisibleToPlayers' in e && !e.isVisibleToPlayers) {
        hiddenEnemiesCount++;
      }
    }
    enemyHpCurrent = cur;
    enemyHpMax = max;
    enemyHpPercent = max > 0 ? Math.round((cur / max) * 100) : 0;
  }

  return {
    totalCombatants: combatants.length,
    heroesTotal: heroes.length,
    heroesAlive,
    heroSurvivalRate,
    heroHpCurrent,
    heroHpMax,
    heroHpPercent,
    enemiesTotal: enemies.length,
    enemiesAlive,
    enemiesBloodied,
    enemiesDown,
    enemyHpCurrent,
    enemyHpMax,
    enemyHpPercent,
    hiddenEnemiesCount,
  };
}
