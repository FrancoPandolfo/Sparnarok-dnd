import React, { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { liveCombatHubService } from '../services/liveCombatHubService';
import { useConfirm } from '../context/ConfirmContext';
import { useToast } from '../context/ToastContext';
import { SpellSlotsPanel } from './SpellSlotsPanel';
import { CreatureCustomEffectsPanel } from './CreatureCustomEffectsPanel';
import {
  evaluateCombatantActionWarnings,
  parseCombatantStatus,
  serializeCombatantStatus,
} from '../utils/liveCombatConditions';
import {
  formatCombatRollLogMessage,
  formatSignedModifier,
  getAbilityModifier,
  getProficiencyBonusForLevel,
  rollDiceFormulaLocally,
} from '../utils/liveDiceAndRest';
import type { CreatureResponseDto } from '../types/dnd';
import type {
  CombatRollBroadcastDto,
  LiveCombatDmProjectionDto,
  LiveCombatPlayerProjectionDto,
  PartyRestType,
  PartyRole,
  RollAdvantageMode,
} from '../types/liveCombat';

export interface LiveCharacterSheetPanelProps {
  partyId: string;
  role: PartyRole;
  characters: CreatureResponseDto[];
  combatState: LiveCombatDmProjectionDto | LiveCombatPlayerProjectionDto | null;
  recentRolls: CombatRollBroadcastDto[];
  onExecuteRest: (
    restType: PartyRestType,
    shortRestHealingByCombatantId?: Record<string, number>
  ) => Promise<void>;
}

const ABILITY_META = [
  { key: 'strength', short: 'STR', labelKey: 'abilities.strength', fallback: 'Fuerza' },
  { key: 'dexterity', short: 'DEX', labelKey: 'abilities.dexterity', fallback: 'Destreza' },
  { key: 'constitution', short: 'CON', labelKey: 'abilities.constitution', fallback: 'Constitución' },
  { key: 'intelligence', short: 'INT', labelKey: 'abilities.intelligence', fallback: 'Inteligencia' },
  { key: 'wisdom', short: 'WIS', labelKey: 'abilities.wisdom', fallback: 'Sabiduría' },
  { key: 'charisma', short: 'CHA', labelKey: 'abilities.charisma', fallback: 'Carisma' },
] as const;

/**
 * Hoja de Personaje Interactiva en Vivo + Control de Descanso Corto / Largo.
 * Permite al jugador (y al DM) cambiar entre sus personajes asignados a la Party,
 * ajustar HP / HP Temporal, lanzar pruebas, salvaciones y ataques directamente al Combat Log vía SignalR,
 * gestionar ranuras de conjuros por personaje y disparar Descansos Cortos / Largos.
 */
export const LiveCharacterSheetPanel: React.FC<LiveCharacterSheetPanelProps> = ({
  partyId,
  role,
  characters,
  combatState,
  recentRolls,
  onExecuteRest,
}) => {
  const { t } = useTranslation();
  const confirm = useConfirm();
  const { showToast } = useToast();

  const [selectedCharId, setSelectedCharId] = useState<string>(characters[0]?.id ?? '');
  const [advantageMode, setAdvantageMode] = useState<RollAdvantageMode>('Normal');
  const [tempHpByChar, setTempHpByChar] = useState<Record<string, number>>({});
  const [hitDiceUsedByChar, setHitDiceUsedByChar] = useState<Record<string, number>>({});
  const [isRolling, setIsRolling] = useState(false);
  const [isResting, setIsResting] = useState(false);

  const activeHero = useMemo(() => {
    if (characters.length === 0) return null;
    return characters.find((c) => c.id === selectedCharId) ?? characters[0];
  }, [characters, selectedCharId]);

  const activeCombatant = useMemo(() => {
    if (!activeHero || !combatState?.combatants) return null;
    return (
      combatState.combatants.find(
        (c) =>
          c.isPlayerCharacter &&
          (c.id === activeHero.id || c.name.toLowerCase() === activeHero.name.toLowerCase())
      ) ?? null
    );
  }, [activeHero, combatState]);

  const heroLevel = useMemo(() => {
    if (!activeHero) return 1;
    return Math.min(20, Math.max(1, activeHero.level ?? Math.round(activeHero.challengeRating || 1)));
  }, [activeHero]);

  const profBonus = useMemo(
    () => activeHero?.proficiencyBonus ?? getProficiencyBonusForLevel(heroLevel),
    [activeHero, heroLevel]
  );

  const currentHp =
    activeCombatant && typeof activeCombatant.currentHp === 'number'
      ? activeCombatant.currentHp
      : activeHero?.hitPoints.current ?? activeHero?.hitPoints.max ?? 0;

  const maxHp =
    activeCombatant && typeof activeCombatant.maxHp === 'number'
      ? activeCombatant.maxHp
      : activeHero?.hitPoints.max ?? 0;

  const tempHp = activeHero ? tempHpByChar[activeHero.id] ?? 0 : 0;
  const hitDiceUsed = activeHero ? hitDiceUsedByChar[activeHero.id] ?? 0 : 0;
  const hitDiceRemaining = Math.max(0, heroLevel - hitDiceUsed);

  const combatantStatus = useMemo(
    () => parseCombatantStatus(activeCombatant?.conditions),
    [activeCombatant?.conditions]
  );

  const actionWarnings = useMemo(
    () => evaluateCombatantActionWarnings(combatantStatus),
    [combatantStatus]
  );

  const applyExhaustionPenaltyToFormula = (
    formula: string,
    rollType: 'Attack' | 'Damage' | 'Save' | 'Check' | 'HitDice'
  ): string => {
    if (
      actionWarnings.exhaustionD20Penalty === 0 ||
      rollType === 'Damage' ||
      rollType === 'HitDice'
    ) {
      return formula;
    }
    // Reemplazar o adjuntar el penalizador -2*N de Exhaustion D&D 2024 a fórmulas 1d20[+/-X]
    const match = formula.trim().match(/^1d20([+-]\d+)?$/i);
    if (!match) return formula;
    const baseBonus = match[1] ? Number.parseInt(match[1], 10) : 0;
    const adjusted = baseBonus + actionWarnings.exhaustionD20Penalty;
    return `1d20${adjusted === 0 ? '' : formatSignedModifier(adjusted)}`;
  };

  const handleRoll = async (
    label: string,
    formula: string,
    rollType: 'Attack' | 'Damage' | 'Save' | 'Check' | 'HitDice',
    modeOverride?: RollAdvantageMode
  ) => {
    if (!activeHero) return;

    if (
      actionWarnings.hasBlockingWarning &&
      (rollType === 'Attack' || rollType === 'Check')
    ) {
      const condList = actionWarnings.blockingConditions.join(', ').toUpperCase();
      const proceed = await confirm({
        title: t('liveSheet.blockingRollTitle', {
          conditions: condList,
          defaultValue: `⚠️ ¡ESTÁ ${condList}!`,
        }),
        message: t('liveSheet.blockingRollConfirm', {
          name: activeHero.name,
          conditions: condList,
          defaultValue: `${activeHero.name} está afectado por ${condList} y normalmente no puede realizar acciones ni ataques. ¿Querés tirar igual?`,
        }),
        variant: 'danger',
      });
      if (!proceed) return;
    }

    const effectiveFormula = applyExhaustionPenaltyToFormula(formula, rollType);
    const effectiveLabel =
      actionWarnings.exhaustionD20Penalty !== 0 &&
      (rollType === 'Attack' || rollType === 'Check' || rollType === 'Save')
        ? `${label} (Exh ${actionWarnings.exhaustionD20Penalty})`
        : label;

    setIsRolling(true);
    try {
      await liveCombatHubService.broadcastCharacterRoll(partyId, {
        characterName: activeHero.name,
        label: effectiveLabel,
        formula: effectiveFormula,
        rollType,
        advantageMode: modeOverride ?? (rollType === 'Damage' || rollType === 'HitDice' ? 'Normal' : advantageMode),
        creatureId: activeHero.id,
      });
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message:
          err instanceof Error
            ? err.message
            : t('liveSheet.rollError', 'No se pudo enviar la tirada al registro de combate.'),
      });
    } finally {
      setIsRolling(false);
    }
  };

  const handleAdjustHp = async (delta: number) => {
    if (!activeHero) return;
    if (!activeCombatant) {
      showToast({
        type: 'info',
        message: t(
          'liveSheet.notInCombatHint',
          'Iniciá o unite al combate en la pestaña Tracker para sincronizar el HP en vivo.'
        ),
      });
      return;
    }

    try {
      if (role === 'DungeonMaster') {
        await liveCombatHubService.modifyHp(partyId, activeCombatant.id, delta);
      } else {
        await liveCombatHubService.updateOwnCharacterHp(partyId, activeCombatant.id, delta);
      }
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message:
          err instanceof Error
            ? err.message
            : t('liveSheet.hpUpdateError', 'No se pudo actualizar el HP del personaje.'),
      });
    }
  };

  const handleSpendHitDie = async () => {
    if (!activeHero || hitDiceRemaining <= 0) return;
    const conMod = getAbilityModifier(activeHero.abilityScores.constitution);
    const dieFormula = `1d10${conMod === 0 ? '' : formatSignedModifier(conMod)}`;
    const rolled = rollDiceFormulaLocally(dieFormula, 'Normal');
    const healAmount = Math.max(1, rolled?.total ?? 5);

    setIsResting(true);
    try {
      setHitDiceUsedByChar((prev) => ({
        ...prev,
        [activeHero.id]: (prev[activeHero.id] ?? 0) + 1,
      }));
      await liveCombatHubService.broadcastCharacterRoll(partyId, {
        characterName: activeHero.name,
        label: t('liveSheet.hitDieRollLabel', 'Dado de Golpe (Descanso Corto)'),
        formula: dieFormula,
        rollType: 'HitDice',
        advantageMode: 'Normal',
        creatureId: activeHero.id,
      });

      const healMap = activeCombatant ? { [activeCombatant.id]: healAmount } : undefined;
      await onExecuteRest('Short', healMap);
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message:
          err instanceof Error
            ? err.message
            : t('liveSheet.restError', 'No se pudo completar el descanso.'),
      });
    } finally {
      setIsResting(false);
    }
  };

  const handleTriggerPartyRest = async (restType: PartyRestType) => {
    const confirmed = await confirm({
      message:
        restType === 'Long'
          ? t(
              'liveSheet.longRestConfirm',
              '¿Ejecutar un Descanso Largo? Restaurará HP al máximo de los PJ, limpiará condiciones temporales, recuperará ranuras de conjuro y avanzará el reloj 8 horas.'
            )
          : t(
              'liveSheet.shortRestConfirm',
              '¿Ejecutar un Descanso Corto? Avanzará el reloj 1 hora y restaurará ranuras de Pact Magic.'
            ),
      variant: 'primary',
    });
    if (!confirmed) return;

    setIsResting(true);
    try {
      await onExecuteRest(restType);
      if (restType === 'Long') {
        setTempHpByChar({});
        setHitDiceUsedByChar({});
      }
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message:
          err instanceof Error
            ? err.message
            : t('liveSheet.restError', 'No se pudo completar el descanso.'),
      });
    } finally {
      setIsResting(false);
    }
  };

  const actionsToRender = useMemo(() => {
    if (!activeHero) return [];
    if (activeHero.actions && activeHero.actions.length > 0) {
      return activeHero.actions;
    }
    const strMod = getAbilityModifier(activeHero.abilityScores.strength);
    const dexMod = getAbilityModifier(activeHero.abilityScores.dexterity);
    const bestMod = Math.max(strMod, dexMod);
    return [
      {
        id: 'default-strike',
        creatureId: activeHero.id,
        name: t('liveSheet.defaultAttackName', 'Ataque Principal'),
        type: 'Action' as const,
        description: '',
        isAttack: true,
        attackBonus: bestMod + profBonus,
        reachOrRangeFeet: 5,
        damageFormula: `1d8${bestMod === 0 ? '' : formatSignedModifier(bestMod)}`,
        damageType: 'Slashing' as const,
        attackModifierAbility: strMod >= dexMod ? ('Strength' as const) : ('Dexterity' as const),
        associatedMasteryId: null,
      },
    ];
  }, [activeHero, profBonus, t]);

  return (
    <div className="live-sheet-container fade-in" data-testid="live-character-sheet-panel">
      {/* Barra superior: Descanso Corto / Largo + Modo Ventaja */}
      <div className="live-sheet-top-bar" data-testid="party-rest-bar">
        <div className="live-sheet-advantage-toggle" role="group" aria-label={t('liveSheet.advantageGroup', 'Modo de tirada')}>
          {(['Disadvantage', 'Normal', 'Advantage'] as const).map((mode) => (
            <button
              key={mode}
              type="button"
              data-testid={`roll-mode-${mode.toLowerCase()}`}
              className={`btn btn-xs ${advantageMode === mode ? 'btn-primary primary-gold' : 'btn-outline'}`}
              onClick={() => setAdvantageMode(mode)}
            >
              {mode === 'Advantage'
                ? `▲ ${t('liveSheet.advantage', 'Ventaja')}`
                : mode === 'Disadvantage'
                ? `▼ ${t('liveSheet.disadvantage', 'Desventaja')}`
                : t('liveSheet.normal', 'Normal')}
            </button>
          ))}
        </div>

        <div className="live-sheet-rest-actions">
          <button
            type="button"
            id="short-rest-btn"
            data-testid="short-rest-btn"
            className="btn btn-secondary btn-xs"
            onClick={() => void handleTriggerPartyRest('Short')}
            disabled={isResting}
            title={t('liveSheet.shortRestTooltip', 'Avanza el reloj 1 hora y restaura Pact Magic')}
          >
            ⛺ {t('liveSheet.shortRestBtn', 'Descanso Corto (+1h)')}
          </button>
          {role === 'DungeonMaster' && (
            <button
              type="button"
              id="long-rest-btn"
              data-testid="long-rest-btn"
              className="btn btn-gold btn-xs"
              onClick={() => void handleTriggerPartyRest('Long')}
              disabled={isResting}
              title={t('liveSheet.longRestTooltip', 'Restaura HP máximo, limpia condiciones, recupera conjuros y avanza 8h')}
            >
              🌙 {t('liveSheet.longRestBtn', 'Descanso Largo (+8h)')}
            </button>
          )}
        </div>
      </div>

      {/* Selector multi-personaje */}
      {characters.length > 1 && (
        <div className="live-sheet-hero-switcher" data-testid="live-sheet-hero-switcher">
          {characters.map((hero) => (
            <button
              key={hero.id}
              type="button"
              data-testid={`sheet-hero-tab-${hero.id}`}
              className={`btn btn-xs ${activeHero?.id === hero.id ? 'btn-primary primary-gold' : 'btn-outline'}`}
              onClick={() => setSelectedCharId(hero.id)}
            >
              🧙 {hero.name}
            </button>
          ))}
        </div>
      )}

      {!activeHero ? (
        <div className="live-sheet-empty" data-testid="live-sheet-empty">
          <p>
            {t(
              'liveSheet.noAssignedCharacters',
              'No tenés personajes asignados a esta Party todavía. Andá a «Mis Personajes» para crear o asignar uno.'
            )}
          </p>
        </div>
      ) : (
        <>
          {/* Alertas de Condiciones Activas y Exhaustion D&D 2024 */}
          {(actionWarnings.hasBlockingWarning ||
            actionWarnings.hasDisadvantageWarning ||
            actionWarnings.exhaustionLevel > 0 ||
            actionWarnings.isExalted) && (
            <div className="live-sheet-warnings-stack">
              {actionWarnings.hasBlockingWarning && (
                <div
                  className="live-sheet-warning-banner blocking"
                  role="alert"
                  data-testid="sheet-blocking-warning"
                >
                  <span>
                    ⚠️{' '}
                    {t('liveSheet.blockingBannerText', {
                      conditions: actionWarnings.blockingConditions.join(', ').toUpperCase(),
                      defaultValue: `¡ESTÁ ${actionWarnings.blockingConditions.join(', ').toUpperCase()}! No puede realizar acciones ni reacciones.`,
                    })}
                  </span>
                </div>
              )}

              {actionWarnings.hasDisadvantageWarning && (
                <div
                  className="live-sheet-warning-banner disadvantage"
                  role="status"
                  data-testid="sheet-disadvantage-warning"
                >
                  <span>
                    ⚠️{' '}
                    {t('liveSheet.disadvantageBannerText', {
                      conditions: actionWarnings.disadvantageConditions.join(', '),
                      defaultValue: `Desventaja en tiradas de ataque (${actionWarnings.disadvantageConditions.join(', ')}).`,
                    })}
                  </span>
                  {advantageMode !== 'Disadvantage' && (
                    <button
                      type="button"
                      className="btn btn-outline btn-xs"
                      data-testid="apply-disadvantage-shortcut-btn"
                      onClick={() => setAdvantageMode('Disadvantage')}
                    >
                      ▼ {t('liveSheet.enableDisadvantageBtn', 'Activar Desventaja')}
                    </button>
                  )}
                </div>
              )}

              {actionWarnings.exhaustionLevel > 0 && (
                <div
                  className="live-sheet-warning-banner exhaustion"
                  role="status"
                  data-testid="sheet-exhaustion-banner"
                >
                  <span>
                    😮‍💨{' '}
                    {t('liveSheet.exhaustionBannerText', {
                      level: actionWarnings.exhaustionLevel,
                      d20Penalty: actionWarnings.exhaustionD20Penalty,
                      speedPenalty: actionWarnings.exhaustionSpeedPenaltyFeet,
                      defaultValue: `Agotamiento Nivel ${actionWarnings.exhaustionLevel}: ${actionWarnings.exhaustionD20Penalty} a pruebas d20 · ${actionWarnings.exhaustionSpeedPenaltyFeet} ft velocidad`,
                    })}
                  </span>
                </div>
              )}

              {actionWarnings.isExalted && (
                <div
                  className="live-sheet-warning-banner exalted"
                  role="status"
                  data-testid="sheet-exalted-badge"
                >
                  <span>✨ {t('liveSheet.exaltedBannerText', 'EXALTADO — Poder de campaña activo')}</span>
                </div>
              )}
            </div>
          )}

          <div className="live-sheet-grid">
          {/* Columna izquierda: Vitals, HP, Atributos y Salvaciones */}
          <div className="live-sheet-main-col">
            <div className="live-sheet-hero-header">
              <div>
                <h3 className="live-sheet-hero-name" data-testid="live-sheet-active-hero-name">
                  🧙 {activeHero.name}
                </h3>
                <span className="live-sheet-hero-meta">
                  {t('liveSheet.levelMeta', {
                    level: heroLevel,
                    archetype: activeHero.archetype || activeHero.type,
                    defaultValue: `Nivel ${heroLevel} · ${activeHero.archetype || activeHero.type}`,
                  })}
                </span>
              </div>
              <div className="live-sheet-vitals-pills">
                <span>🛡️ CA {activeHero.effectiveArmorClass || activeHero.armorClass.base}</span>
                <span>⚡ {activeHero.speedFeet} ft</span>
                <span>⭐ PB {formatSignedModifier(profBonus)}</span>
              </div>
            </div>

            {/* Control de HP, HP Temporal y Dados de Golpe */}
            <div className="live-sheet-hp-box" data-testid="live-sheet-hp-box">
              <div className="live-sheet-hp-display">
                <strong>
                  ❤️ HP: <span data-testid="live-sheet-current-hp">{currentHp}</span> / {maxHp}
                </strong>
                {tempHp > 0 && <span className="live-sheet-temp-hp-pill">🛡️ +{tempHp} Temp</span>}
              </div>

              <div className="live-sheet-hp-controls">
                {[-5, -1, 1, 5].map((delta) => (
                  <button
                    key={delta}
                    type="button"
                    data-testid={`sheet-hp-delta-${delta}`}
                    className={`btn btn-xs ${delta < 0 ? 'btn-danger' : 'btn-secondary'}`}
                    onClick={() => void handleAdjustHp(delta)}
                  >
                    {delta > 0 ? `+${delta}` : delta}
                  </button>
                ))}
                <label className="live-sheet-temp-input-wrap">
                  <span>{t('liveSheet.tempHpLabel', 'Temp')}:</span>
                  <input
                    type="number"
                    min={0}
                    max={200}
                    className="form-input live-sheet-temp-input"
                    value={tempHp}
                    onChange={(e) =>
                      setTempHpByChar((prev) => ({
                        ...prev,
                        [activeHero.id]: Math.max(0, Math.min(200, Number(e.target.value) || 0)),
                      }))
                    }
                  />
                </label>
                <button
                  type="button"
                  data-testid="spend-hit-die-btn"
                  className="btn btn-outline btn-xs"
                  onClick={() => void handleSpendHitDie()}
                  disabled={isResting || hitDiceRemaining <= 0}
                  title={t('liveSheet.hitDieTooltip', 'Gastar 1 Dado de Golpe (1d10+CON) para curarte en Descanso Corto')}
                >
                  🩹 {t('liveSheet.hitDiceBtn', { remaining: hitDiceRemaining, total: heroLevel, defaultValue: `Dado de Golpe (${hitDiceRemaining}/${heroLevel})` })}
                </button>
              </div>
            </div>

            {/* Grid de 6 Atributos con botones de Prueba y Salvación */}
            <div className="live-sheet-abilities-grid" data-testid="live-sheet-abilities-grid">
              {ABILITY_META.map((ab) => {
                const score = activeHero.abilityScores[ab.key];
                const mod = getAbilityModifier(score);
                const saveMod = mod + profBonus;
                const checkFormula = `1d20${mod === 0 ? '' : formatSignedModifier(mod)}`;
                const saveFormula = `1d20${saveMod === 0 ? '' : formatSignedModifier(saveMod)}`;
                return (
                  <div key={ab.key} className="live-sheet-ability-card">
                    <div className="live-sheet-ability-top">
                      <span className="live-sheet-ability-code">{ab.short}</span>
                      <span className="live-sheet-ability-score">{score}</span>
                    </div>
                    <div className="live-sheet-ability-mod">{formatSignedModifier(mod)}</div>
                    <div className="live-sheet-ability-actions">
                      <button
                        type="button"
                        data-testid={`roll-check-${ab.short.toLowerCase()}`}
                        className="btn btn-outline btn-xs"
                        disabled={isRolling}
                        onClick={() =>
                          void handleRoll(
                            `${t('liveSheet.checkPrefix', 'Prueba')} ${ab.short}`,
                            checkFormula,
                            'Check'
                          )
                        }
                      >
                        🎲 {formatSignedModifier(mod)}
                      </button>
                      <button
                        type="button"
                        data-testid={`roll-save-${ab.short.toLowerCase()}`}
                        className="btn btn-secondary btn-xs"
                        disabled={isRolling}
                        onClick={() =>
                          void handleRoll(
                            `${t('liveSheet.savePrefix', 'Salvación')} ${ab.short}`,
                            saveFormula,
                            'Save'
                          )
                        }
                        title={t('liveSheet.saveTooltip', 'Tirada de salvación con competencia')}
                      >
                        🛡️ {formatSignedModifier(saveMod)}
                      </button>
                    </div>
                  </div>
                );
              })}
            </div>

            {/* Acciones y Ataques clickeables */}
            <div className="live-sheet-actions-box" data-testid="live-sheet-actions-box">
              <h4 className="live-sheet-section-title">
                ⚔️ {t('liveSheet.attacksTitle', 'Ataques y Acciones Rápidas')}
              </h4>
              <div className="live-sheet-actions-list">
                {actionsToRender.map((action) => {
                  const atkBonus = action.attackBonus ?? profBonus + getAbilityModifier(activeHero.abilityScores.strength);
                  const atkFormula = `1d20${atkBonus === 0 ? '' : formatSignedModifier(atkBonus)}`;
                  const dmgFormula = action.damageFormula || '1d8+3';
                  return (
                    <div key={action.id} className="live-sheet-action-row">
                      <div className="live-sheet-action-info">
                        <strong>{action.name}</strong>
                        <span>
                          {formatSignedModifier(atkBonus)} · {dmgFormula}
                        </span>
                      </div>
                      <div className="live-sheet-action-btns">
                        <button
                          type="button"
                          data-testid={`roll-attack-${action.id}`}
                          className="btn btn-primary btn-xs"
                          disabled={isRolling}
                          onClick={() =>
                            void handleRoll(`${action.name} (${t('liveSheet.attackLabel', 'Ataque')})`, atkFormula, 'Attack')
                          }
                        >
                          🎯 {t('liveSheet.attackLabel', 'Ataque')} ({formatSignedModifier(atkBonus)})
                        </button>
                        <button
                          type="button"
                          data-testid={`roll-damage-${action.id}`}
                          className="btn btn-outline btn-xs"
                          disabled={isRolling}
                          onClick={() =>
                            void handleRoll(`${action.name} (${t('liveSheet.damageLabel', 'Daño')})`, dmgFormula, 'Damage')
                          }
                        >
                          💥 {dmgFormula}
                        </button>
                      </div>
                    </div>
                  );
                })}
              </div>
            </div>
          </div>

          {/* Columna derecha: Efectos Custom + Ranuras de Conjuros por Personaje + Últimas Tiradas */}
          <div className="live-sheet-side-col">
            <CreatureCustomEffectsPanel
              creatureId={activeHero.id}
              creatureName={activeHero.name}
              onCombatEffectSync={async ({ hasActiveExaltation, exhaustionDeltaAdded }) => {
                if (!activeCombatant) return;
                const current = parseCombatantStatus(activeCombatant.conditions);
                const nextExhaustion = Math.min(
                  6,
                  Math.max(0, (current.exhaustionLevel ?? 0) + exhaustionDeltaAdded)
                );
                const serialized = serializeCombatantStatus({
                  ...current,
                  isExalted: hasActiveExaltation,
                  exhaustionLevel: nextExhaustion,
                });
                await liveCombatHubService.updateCombatantConditions(
                  partyId,
                  activeCombatant.id,
                  serialized
                );
              }}
            />

            <SpellSlotsPanel partyId={`${partyId}_char_${activeHero.id}`} />

            <div className="live-sheet-rolls-feed" data-testid="live-sheet-recent-rolls">
              <h4 className="live-sheet-section-title">
                🎲 {t('liveSheet.recentRollsTitle', 'Últimas Tiradas en Vivo')} ({recentRolls.length})
              </h4>
              {recentRolls.length === 0 ? (
                <p className="live-sheet-empty-rolls">
                  {t('liveSheet.noRollsYet', 'Hacé clic en cualquier atributo o ataque para tirar al registro en vivo.')}
                </p>
              ) : (
                <ul className="live-sheet-rolls-list">
                  {recentRolls.slice(0, 8).map((r) => (
                    <li
                      key={r.id}
                      className={`live-sheet-roll-item${
                        r.isCriticalSuccess ? ' is-crit' : r.isCriticalFailure ? ' is-fumble' : ''
                      }`}
                    >
                      {formatCombatRollLogMessage(r)}
                    </li>
                  ))}
                </ul>
              )}
            </div>
          </div>
        </div>
        </>
      )}
    </div>
  );
};
