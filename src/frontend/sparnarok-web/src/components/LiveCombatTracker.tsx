import React, { useState, useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import {
  DndContext,
  closestCenter,
  KeyboardSensor,
  PointerSensor,
  useSensor,
  useSensors,
  type DragEndEvent,
} from '@dnd-kit/core';
import {
  arrayMove,
  SortableContext,
  sortableKeyboardCoordinates,
  useSortable,
  verticalListSortingStrategy,
} from '@dnd-kit/sortable';
import { CSS } from '@dnd-kit/utilities';
import { liveCombatHubService } from '../services/liveCombatHubService';
import { useConfirm } from '../context/ConfirmContext';
import { useToast } from '../context/ToastContext';
import { apiClient } from '../services/apiClient';
import type {
  LiveCombatDmProjectionDto,
  LiveCombatPlayerProjectionDto,
  LiveCombatantDmDto,
  LiveCombatantPlayerDto,
  PartyRole,
  SortMode,
} from '../types/liveCombat';
import type { PartyResponseDto } from '../types/partyEncounter';
import type { CreatureResponseDto } from '../types/dnd';
import { LiveCombatAnalyticsPanel } from './LiveCombatAnalyticsPanel';
import { CombatantStatusBar } from './CombatantStatusBar';
import { safeLocalStorageGet } from '../utils/safeStorage';
import { CUSTOM_EFFECTS_UPDATED_EVENT } from './CreatureCustomEffectsPanel';
import { LiveTurnTimer } from './LiveTurnTimer';
import {
  LiveCombatLogPanel,
  type LiveCombatLogEntry,
  type LiveCombatLogType,
} from './LiveCombatLogPanel';
import { useDmCombatHotkeys } from '../hooks/useDmCombatHotkeys';
import { QuickDiceRoller } from './QuickDiceRoller';
import { NaturalTurnLoggerPanel } from './NaturalTurnLoggerPanel';
import { SpellSlotsPanel } from './SpellSlotsPanel';
import { evaluateCombatantActionWarnings } from '../utils/liveCombatConditions';
import { rollDiceFormulaLocally } from '../utils/liveDiceAndRest';
import type { CreatureCustomEffectDto } from '../types/customEffects';
import { DmRulesReferencePanel } from './DmRulesReferencePanel';
import { PartyXpPanel } from './PartyXpPanel';
import { QuickNpcGeneratorPanel } from './QuickNpcGeneratorPanel';
import { CampaignClockPanel } from './CampaignClockPanel';

const generateSafeId = (): string => {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
};
import {
  applyDamageWithTempHp,
  calculateConcentrationDc,
  parseCombatantStatus,
  serializeCombatantStatus,
} from '../utils/liveCombatConditions';

export interface LiveCombatTrackerProps {
  partyId?: string | null;
  party?: PartyResponseDto | null;
  role: PartyRole;
  combatState: LiveCombatDmProjectionDto | LiveCombatPlayerProjectionDto | null;
  currentUserId?: string | null;
}

interface SortableCombatantRowProps {
  combatant: LiveCombatantDmDto | LiveCombatantPlayerDto;
  index: number;
  isActive: boolean;
  isDm: boolean;
  isOwnCharacter: boolean;
  handleUpdateInitiative: (combatantId: string, val: number | string) => void;
  handleRemoveCombatant: (combatantId: string, name: string) => void;
  overrideCombatantId: string | null;
  overrideValue: number | string;
  setOverrideCombatantId: (id: string | null) => void;
  setOverrideValue: (val: number | string) => void;
  handleDmOverrideInitiative: (combatantId: string) => void;
  handleModifyHp: (combatantId: string, delta: number) => void;
  handleToggleVisibility: (combatantId: string, currentVisibility: boolean) => void;
  handleUpdateConditions: (combatantId: string, nextConditions: string | null) => void;
}

/**
 * Fila individual sortable para combatiente.
 * En la vista de Dungeon Master, incluye un Drag Handle táctil y accesible (≡).
 */
const SortableCombatantRow: React.FC<SortableCombatantRowProps> = ({
  combatant: c,
  index,
  isActive,
  isDm,
  isOwnCharacter,
  handleUpdateInitiative,
  handleRemoveCombatant,
  overrideCombatantId,
  overrideValue,
  setOverrideCombatantId,
  setOverrideValue,
  handleDmOverrideInitiative,
  handleModifyHp,
  handleToggleVisibility,
  handleUpdateConditions,
}) => {
  const { t } = useTranslation();
  const [localInitInput, setLocalInitInput] = useState<string | number>(
    c.initiative !== null && c.initiative !== undefined ? c.initiative : ''
  );

  useEffect(() => {
    setLocalInitInput(c.initiative !== null && c.initiative !== undefined ? c.initiative : '');
  }, [c.initiative]);
  const {
    attributes,
    listeners,
    setNodeRef,
    transform,
    transition,
    isDragging,
  } = useSortable({
    id: c.id,
    disabled: !isDm,
  });

  const style: React.CSSProperties = {
    transform: CSS.Transform.toString(transform),
    transition,
    opacity: isDragging ? 0.6 : 1,
    position: isDragging ? 'relative' : undefined,
    zIndex: isDragging ? 999 : undefined,
  };

  const dmCombatant = isDm ? (c as LiveCombatantDmDto) : null;
  const playerCombatant = !isDm ? (c as LiveCombatantPlayerDto) : null;

  return (
    <tr
      ref={setNodeRef}
      style={style}
      className={`combatant-row ${isActive ? 'active-turn-row' : ''} ${
        c.isPlayerCharacter ? 'hero-row' : 'monster-row'
      } ${isDragging ? 'is-dragging' : ''}`}
      id={`combatant-row-${c.id}`}
      data-testid={`combatant-row-${c.id}`}
    >
      <td className="row-index">
        <div className="row-index-container">
          {isDm && (
            <button
              type="button"
              id={`drag-handle-${c.id}`}
              data-testid={`drag-handle-${c.id}`}
              className="drag-handle-btn"
              aria-label={t('liveCombat.dragHandleAria', {
                defaultValue: 'Reordenar {{name}}',
                name: c.name,
              })}
              title={t('liveCombat.dragHandleTitle', 'Arrastrar para reordenar turno')}
              {...attributes}
              {...listeners}
            >
              ≡
            </button>
          )}
          <span className="index-number">{index + 1}</span>
        </div>
      </td>

      <td className="row-name">
        <span className="combatant-name">{c.name}</span>
        <span
          className={`combatant-badge ${
            c.isPlayerCharacter ? 'badge-hero' : 'badge-monster'
          }`}
        >
          {c.isPlayerCharacter
            ? t('liveCombat.heroBadge', 'Héroe')
            : t('liveCombat.monsterBadge', 'Monstruo')}
        </span>
        {isActive && <span className="active-turn-indicator">⭐</span>}
        {(() => {
          const rowWarnings = evaluateCombatantActionWarnings(parseCombatantStatus(c.conditions));
          return (
            <>
              {rowWarnings.hasBlockingWarning && (
                <span
                  className="combatant-blocking-pill"
                  data-testid={`blocking-pill-${c.id}`}
                  title={rowWarnings.blockingConditions.join(', ')}
                >
                  ⚠️ {rowWarnings.blockingConditions[0].toUpperCase()}
                </span>
              )}
              {rowWarnings.isExalted && (
                <span className="combatant-exalted-pill" data-testid={`exalted-pill-${c.id}`}>
                  ✨ {t('naturalTurn.exaltedOn', 'Exaltado')}
                </span>
              )}
              {rowWarnings.exhaustionLevel > 0 && (
                <span className="combatant-exh-pill" data-testid={`exh-pill-${c.id}`}>
                  😮‍💨 Exh {rowWarnings.exhaustionLevel}
                </span>
              )}
            </>
          );
        })()}
        <CombatantStatusBar
          combatantId={c.id}
          conditions={c.conditions}
          isPlayerCharacter={c.isPlayerCharacter}
          currentHp={'currentHp' in c ? c.currentHp : null}
          canEdit={isDm || isOwnCharacter}
          onUpdateConditions={handleUpdateConditions}
        />
      </td>

      {/* Iniciativa: Admite números o null/vacío sin romper la UI */}
      <td className="row-initiative">
        {isDm ? (
          overrideCombatantId === c.id ? (
            <div className="initiative-override-box">
              <input
                type="number"
                className="input-xs"
                value={overrideValue}
                onChange={(e) =>
                  setOverrideValue(e.target.value === '' ? '' : Number(e.target.value))
                }
                placeholder="-"
                aria-label={t('liveCombat.overrideInitiativeTitle', 'Modificar Iniciativa')}
              />
              <button
                type="button"
                className="btn btn-primary btn-xs"
                onClick={() => handleDmOverrideInitiative(c.id)}
              >
                ✓
              </button>
            </div>
          ) : (
            <span className="initiative-score">
              {c.initiative !== null && c.initiative !== undefined ? c.initiative : '-'}
              <button
                type="button"
                className="btn-link-icon"
                title={t('liveCombat.overrideInitiativeTitle', 'Modificar Iniciativa')}
                onClick={() => {
                  setOverrideCombatantId(c.id);
                  setOverrideValue(c.initiative !== null && c.initiative !== undefined ? c.initiative : '');
                }}
              >
                ✏️
              </button>
            </span>
          )
        ) : (
          <div className="player-initiative-input-container">
            <input
              type="number"
              id={`combatant-initiative-input-${c.id}`}
              data-testid={`combatant-initiative-input-${c.id}`}
              className={`form-input initiative-row-input ${
                isOwnCharacter ? 'initiative-row-input-active' : 'initiative-row-input-disabled'
              }`}
              disabled={!isOwnCharacter}
              min={1}
              max={40}
              placeholder="-"
              value={isOwnCharacter ? localInitInput : (c.initiative !== null && c.initiative !== undefined ? c.initiative : '')}
              onChange={(e) => {
                if (!isOwnCharacter) return;
                setLocalInitInput(e.target.value === '' ? '' : Number(e.target.value));
              }}
              onBlur={() => {
                if (!isOwnCharacter) return;
                handleUpdateInitiative(c.id, localInitInput);
              }}
              onKeyDown={(e) => {
                if (!isOwnCharacter) return;
                if (e.key === 'Enter') {
                  handleUpdateInitiative(c.id, localInitInput);
                  (e.target as HTMLInputElement).blur();
                }
              }}
              aria-label={t('liveCombat.myInitiativeInputAria', 'Editar tu tirada de iniciativa')}
              title={isOwnCharacter ? t('liveCombat.myInitiativeInputAria', 'Editar tu tirada de iniciativa') : undefined}
              style={{
                width: '60px',
                padding: '2px 6px',
                textAlign: 'center',
                background: isOwnCharacter ? 'var(--color-surface, #1e2328)' : 'transparent',
                borderColor: isOwnCharacter ? 'var(--color-gold, #c8aa6e)' : 'transparent',
                color: 'var(--color-text-primary, #f0e6d2)',
                fontWeight: isOwnCharacter ? 600 : 400,
                cursor: isOwnCharacter ? 'text' : 'not-allowed',
                opacity: isOwnCharacter ? 1 : 0.85,
              }}
            />
            <span className="sr-only">
              {c.initiative !== null && c.initiative !== undefined ? c.initiative : '-'}
            </span>
          </div>
        )}
      </td>

      {/* HP / Salud */}
      <td className="row-hp">
        {isDm && dmCombatant ? (
          <div className="hp-real-control">
            <span className="hp-value">
              {dmCombatant.currentHp} / {dmCombatant.maxHp}
            </span>
            <div className="hp-quick-buttons">
              <button
                type="button"
                className="hp-btn minus"
                onClick={() => handleModifyHp(c.id, -5)}
                title="-5 HP"
              >
                -5
              </button>
              <button
                type="button"
                className="hp-btn minus"
                onClick={() => handleModifyHp(c.id, -1)}
                title="-1 HP"
              >
                -1
              </button>
              <button
                type="button"
                className="hp-btn plus"
                onClick={() => handleModifyHp(c.id, 1)}
                title="+1 HP"
              >
                +1
              </button>
              <button
                type="button"
                className="hp-btn plus"
                onClick={() => handleModifyHp(c.id, 5)}
                title="+5 HP"
              >
                +5
              </button>
            </div>
          </div>
        ) : (
          <span
            className={`health-status-badge health-${playerCombatant?.healthStatus.toLowerCase()}`}
          >
            {playerCombatant?.isPlayerCharacter &&
            playerCombatant?.currentHp !== undefined &&
            playerCombatant.currentHp !== null
              ? `${playerCombatant.currentHp} / ${playerCombatant.maxHp}`
              : playerCombatant?.healthStatus}
          </span>
        )}
      </td>

      {/* CA (DM Only) */}
      {isDm && dmCombatant && (
        <td className="row-ac">
          <span className="ac-shield-pill">🛡️ {dmCombatant.armorClass}</span>
        </td>
      )}

      {/* Visibilidad (DM Only) */}
      {isDm && dmCombatant && (
        <td className="row-visibility">
          <button
            type="button"
            id={`toggle-visibility-${c.id}`}
            className={`visibility-toggle-btn ${
              dmCombatant.isVisibleToPlayers ? 'is-visible' : 'is-hidden'
            }`}
            onClick={() =>
              handleToggleVisibility(c.id, dmCombatant.isVisibleToPlayers)
            }
            title={t('liveCombat.toggleVisibility', 'Alternar Visibilidad')}
          >
            {dmCombatant.isVisibleToPlayers ? '👁️ Visible' : '🙈 Oculto'}
          </button>
        </td>
      )}

      {/* Acciones del DM */}
      {isDm && (
        <td className="row-actions">
          <button
            type="button"
            id={`remove-combatant-btn-${c.id}`}
            data-testid={`remove-combatant-btn-${c.id}`}
            className="btn btn-xs btn-danger combatant-remove-btn"
            title={t('liveCombat.removeCombatant', 'Eliminar combatiente')}
            aria-label={t('liveCombat.removeCombatant', 'Eliminar combatiente')}
            onClick={() => handleRemoveCombatant(c.id, c.name)}
            style={{ padding: '2px 6px', fontSize: '0.8rem', minWidth: '28px' }}
          >
            🗑️
          </button>
        </td>
      )}
    </tr>
  );
};

/**
 * Rastreador de combate e iniciativa táctica en vivo con sincronización SignalR.
 * Ofrece controles maestros para el Dungeon Master con Drag & Drop interactivo (@dnd-kit)
 * y una vista censurada anti-metagaming para Jugadores.
 */
export const LiveCombatTracker: React.FC<LiveCombatTrackerProps> = ({
  partyId,
  party,
  role,
  combatState,
  currentUserId,
}) => {
  const effectivePartyId = partyId || 'quick-session';
  const { t } = useTranslation();
  const confirm = useConfirm();
  const { showToast } = useToast();

  const notifyCombatError = (err: unknown, fallback?: string) => {
    showToast({
      type: 'error',
      message:
        err instanceof Error
          ? err.message
          : fallback || t('errors.actionFailed', 'No se pudo completar la operación.'),
    });
  };

  // Estado local para actualización optimista del ordenamiento
  const [localCombatants, setLocalCombatants] = useState<
    (LiveCombatantDmDto | LiveCombatantPlayerDto)[]
  >(combatState?.combatants ?? []);

  // Sincronizar estado local cuando SignalR actualiza el estado del servidor o se cambia de Party
  useEffect(() => {
    if (combatState?.combatants) {
      setLocalCombatants(combatState.combatants);
    } else {
      setLocalCombatants([]);
    }
  }, [combatState?.combatants, partyId]);

  // Sensores de DnD Kit
  const sensors = useSensors(
    useSensor(PointerSensor, {
      activationConstraint: {
        distance: 3,
      },
    }),
    useSensor(KeyboardSensor, {
      coordinateGetter: sortableKeyboardCoordinates,
    })
  );

  // Estado para la tirada de iniciativa individual del jugador
  const [playerSelectedCombatantId, setPlayerSelectedCombatantId] = useState<string>('');
  const [playerInitiativeValue, setPlayerInitiativeValue] = useState<number | string>(10);

  // Estado para override de iniciativa del DM (para jugadores AFK o monstruos)
  const [overrideCombatantId, setOverrideCombatantId] = useState<string | null>(null);
  const [overrideValue, setOverrideValue] = useState<number | string>(10);

  // Estado para modal ligero de Combatiente Rápido
  const [isQuickModalOpen, setIsQuickModalOpen] = useState(false);
  const [quickName, setQuickName] = useState('');
  const [quickHp, setQuickHp] = useState<number | string>(20);
  const [quickAc, setQuickAc] = useState<number | string>(12);
  const [quickIsHero, setQuickIsHero] = useState(false);
  const [quickInitiative, setQuickInitiative] = useState<number | string>('');
  const [quickError, setQuickError] = useState<string | null>(null);

  // Catálogo del bestiario y sugerencias para combobox rápido
  const [availableCreatures, setAvailableCreatures] = useState<CreatureResponseDto[]>([]);
  const [showCreatureSuggestions, setShowCreatureSuggestions] = useState(false);

  useEffect(() => {
    let isMounted = true;
    const fetchCreatures = async () => {
      try {
        const data = await apiClient.getCreatures();
        if (isMounted && data) {
          setAvailableCreatures(data);
        }
      } catch (err) {
        console.warn('[LiveCombatTracker] Error precargando criaturas del bestiario:', err);
      }
    };
    fetchCreatures();
    return () => {
      isMounted = false;
    };
  }, []);

  // Estado para el panel de miembros de party (DM)
  const [isPartyMembersOpen, setIsPartyMembersOpen] = useState(false);

  // Estado para el menú desplegable de auto-ordenamiento (DM)
  const [isSortDropdownOpen, setIsSortDropdownOpen] = useState(false);

  useEffect(() => {
    if (!isSortDropdownOpen) return;
    const handleClickOutside = (e: MouseEvent) => {
      const target = e.target as HTMLElement | null;
      if (target && !target.closest('.auto-sort-dropdown-container')) {
        setIsSortDropdownOpen(false);
      }
    };
    document.addEventListener('mousedown', handleClickOutside);
    return () => {
      document.removeEventListener('mousedown', handleClickOutside);
    };
  }, [isSortDropdownOpen]);

  // Estado para modal de unirse al combate manualmente (Jugador)
  const [isJoinModalOpen, setIsJoinModalOpen] = useState(false);
  const [joinCharName, setJoinCharName] = useState('');
  const [joinCharHp, setJoinCharHp] = useState<number | string>(20);
  const [joinInitiative, setJoinInitiative] = useState<number | string>(10);
  const [joinError, setJoinError] = useState<string | null>(null);

  const isDm = role === 'DungeonMaster';

  const effectiveUserId = currentUserId || (() => {
    try {
      const authStr = safeLocalStorageGet('sparnarok_auth');
      return authStr ? JSON.parse(authStr).id : null;
    } catch (err) {
      console.warn('[LiveCombatTracker] Corrupt sparnarok_auth in storage:', err);
      return null;
    }
  })();

  const currentMember = party?.partyMembers?.find(
    (m) => effectiveUserId && m.userId === effectiveUserId
  );

  const isCombatActive =
    Boolean(combatState) &&
    combatState!.status !== 'NotStarted' &&
    combatState!.status !== 'Ended';

  const isPlayerInCombat = localCombatants.some((c) => {
    const assignedUserId = (c as any).assignedPlayerUserId;
    if (effectiveUserId && assignedUserId && assignedUserId === effectiveUserId) return true;
    if (effectiveUserId && c.id === effectiveUserId) return true;
    if (currentMember && c.name.toLowerCase() === currentMember.inGameName?.toLowerCase()) return true;
    // Si la party no tiene registro de miembros individuales (partyMembers), cualquier PJ en combate cuenta
    if (!party?.partyMembers || party.partyMembers.length === 0) {
      if (c.isPlayerCharacter) return true;
    }
    // Fallback para tests aislados sin contexto de usuario o party
    if (!effectiveUserId && !party && c.isPlayerCharacter) return true;
    return false;
  });

  // Miembros de la party que actualmente NO están en combate (para el panel del DM)
  const unjoinedMembers: { userId: string; name: string }[] = [];
  if (party?.partyMembers && party.partyMembers.length > 0) {
    for (const m of party.partyMembers) {
      if (m.role === 'Player' || (party.ownerUserId && m.userId !== party.ownerUserId)) {
        const isJoined = localCombatants.some((c) => {
          const assignedUserId = (c as any).assignedPlayerUserId;
          return (
            (assignedUserId && assignedUserId === m.userId) ||
            c.id === m.userId ||
            c.name.toLowerCase() === m.inGameName?.toLowerCase()
          );
        });
        if (!isJoined) {
          unjoinedMembers.push({
            userId: m.userId,
            name: m.inGameName || m.userId,
          });
        }
      }
    }
  } else if (party?.members && party.members.length > 0) {
    for (const m of party.members) {
      const isJoined = localCombatants.some(
        (c) => c.id === m.id || c.name.toLowerCase() === m.name.toLowerCase()
      );
      if (!isJoined) {
        unjoinedMembers.push({
          userId: m.id,
          name: m.name,
        });
      }
    }
  }

  const handleForceAddPartyMember = async (targetUserId: string) => {
    try {
      await liveCombatHubService.forceAddPartyMemberToCombat(effectivePartyId, targetUserId);
    } catch (err) {
      console.error('[LiveCombatTracker] Error adding party member to combat:', err);
      notifyCombatError(err);
    }
  };

  const handleExecuteJoin = async (initiativeVal?: number | string) => {
    let authName = 'Héroe';
    try {
      const authStr = safeLocalStorageGet('sparnarok_auth');
      if (authStr) {
        const parsed = JSON.parse(authStr);
        authName = parsed.displayName || parsed.globalNickname || 'Héroe';
      }
    } catch (err) {
      console.warn('[LiveCombatTracker] Corrupt sparnarok_auth when joining combat:', err);
    }

    const heroName = joinCharName.trim() || currentMember?.inGameName || authName;
    const finalHp = Number(joinCharHp) || 20;
    const finalInit =
      initiativeVal !== undefined && initiativeVal !== ''
        ? Number(initiativeVal)
        : joinInitiative !== ''
        ? Number(joinInitiative)
        : 10;

    const playerDto: LiveCombatantPlayerDto = {
      id: effectiveUserId || `player-${generateSafeId()}`,
      name: heroName,
      initiative: finalInit,
      healthStatus: 'Healthy',
      isPlayerCharacter: true,
      currentHp: finalHp,
      maxHp: finalHp,
      assignedPlayerUserId: effectiveUserId,
    };

    try {
      await liveCombatHubService.joinEncounter(effectivePartyId, playerDto);
      setIsJoinModalOpen(false);
    } catch (err) {
      console.error('[LiveCombatTracker] Error joining encounter:', err);
      setJoinError(t('liveCombat.joinError', 'Error al unirse al combate'));
      notifyCombatError(err);
    }
  };

  const handleDragEnd = async (event: DragEndEvent) => {
    const { active, over } = event;
    if (!over || active.id === over.id || !isDm) return;

    const oldIndex = localCombatants.findIndex((c) => c.id === active.id);
    const newIndex = localCombatants.findIndex((c) => c.id === over.id);

    if (oldIndex !== -1 && newIndex !== -1) {
      // 1. Actualización optimista inmediata en la UI de React (con rollback en caso de error)
      const previousCombatants = localCombatants;
      const updated = arrayMove(localCombatants, oldIndex, newIndex);
      setLocalCombatants(updated);

      // 2. Notificación en tiempo real vía SignalR
      try {
        await liveCombatHubService.reorderCombatant(effectivePartyId, String(active.id), newIndex);
      } catch (err) {
        console.error('[LiveCombatTracker] Error al sincronizar reordenamiento:', err);
        setLocalCombatants(previousCombatants);
        notifyCombatError(err);
      }
    }
  };

  // Valores derivados antes de los handlers para evitar acceso en TDZ
  const currentRound = combatState?.currentRound ?? 1;
  const playerHeroes = localCombatants.filter((c) => c.isPlayerCharacter);

  const handlePlayerSubmitInitiative = async () => {
    const targetHeroId =
      playerSelectedCombatantId || (playerHeroes.length === 1 ? playerHeroes[0].id : '');
    if (!combatState || !targetHeroId) return;

    const numericInit =
      playerInitiativeValue === '' ? null : Number(playerInitiativeValue);
    try {
      await liveCombatHubService.submitInitiative(effectivePartyId, targetHeroId, numericInit);
    } catch (err) {
      console.error('[LiveCombatTracker] Error submitting initiative:', err);
      notifyCombatError(err);
    }
  };

  const handleDmOverrideInitiative = async (combatantId: string) => {
    const numericInit = overrideValue === '' ? null : Number(overrideValue);
    try {
      await liveCombatHubService.overrideInitiative(effectivePartyId, combatantId, numericInit);
      setOverrideCombatantId(null);
    } catch (err) {
      console.error('[LiveCombatTracker] Error overriding initiative:', err);
      notifyCombatError(err);
    }
  };

  const handleAutoRollMonsters = async () => {
    try {
      await liveCombatHubService.autoRollMonsters(effectivePartyId);
    } catch (err) {
      console.error('[LiveCombatTracker] Error auto-rolling monsters:', err);
      notifyCombatError(err);
    }
  };

  const handleAutoSortInitiative = async (mode: SortMode) => {
    setIsSortDropdownOpen(false);
    try {
      await liveCombatHubService.autoSortInitiative(effectivePartyId, mode);
    } catch (err) {
      console.error('[LiveCombatTracker] Error al auto-ordenar iniciativas:', err);
      notifyCombatError(err);
    }
  };

  const combatLogStorageKey = `sparnarok_combat_log_${effectivePartyId}`;
  const [combatLog, setCombatLog] = useState<LiveCombatLogEntry[]>(() => {
    try {
      const raw = window.sessionStorage.getItem(`sparnarok_combat_log_${effectivePartyId}`);
      return raw ? (JSON.parse(raw) as LiveCombatLogEntry[]) : [];
    } catch {
      return [];
    }
  });
  const [rosterFilter, setRosterFilter] = useState<'all' | 'alive' | 'enemies'>('all');
  const [partyCustomEffects, setPartyCustomEffects] = useState<CreatureCustomEffectDto[]>([]);
  const [activeTurnTriggers, setActiveTurnTriggers] = useState<
    Array<{
      key: string;
      combatantId: string;
      combatantName: string;
      effect: CreatureCustomEffectDto;
    }>
  >([]);
  const prevTurnRef = useRef<{ activeId: string | null; round: number }>({
    activeId: combatState?.activeCombatantId ?? null,
    round: combatState?.currentRound ?? 0,
  });

  // Cargar efectos custom de los miembros de la Party en 1 sola consulta batch (cero N+1)
  // y refrescar reactivamente cuando se crean/activan/terminan/eliminan efectos en "Mi Ficha".
  useEffect(() => {
    let cancelled = false;
    const isUuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(
      effectivePartyId
    );
    if (!isUuid || typeof apiClient.getPartyCustomEffects !== 'function') {
      setPartyCustomEffects([]);
      return;
    }

    const refreshEffects = () => {
      apiClient
        .getPartyCustomEffects(effectivePartyId)
        .then((list) => {
          if (!cancelled && Array.isArray(list)) {
            setPartyCustomEffects(list);
          }
        })
        .catch((err) => {
          console.warn('[LiveCombatTracker] Could not load party custom effects:', err);
        });
    };

    refreshEffects();

    const handleEffectsUpdated = () => refreshEffects();
    window.addEventListener(CUSTOM_EFFECTS_UPDATED_EVENT, handleEffectsUpdated);

    return () => {
      cancelled = true;
      window.removeEventListener(CUSTOM_EFFECTS_UPDATED_EVENT, handleEffectsUpdated);
    };
  }, [effectivePartyId]);

  // Evaluar disparadores StartOfTurn / EndOfTurn cuando cambia el turno activo
  useEffect(() => {
    const nextActiveId = combatState?.activeCombatantId ?? null;
    const nextRound = combatState?.currentRound ?? 0;
    const prev = prevTurnRef.current;

    if (
      combatState?.status === 'InProgress' &&
      partyCustomEffects.length > 0 &&
      (prev.activeId !== nextActiveId || prev.round !== nextRound)
    ) {
      const triggered: Array<{
        key: string;
        combatantId: string;
        combatantName: string;
        effect: CreatureCustomEffectDto;
      }> = [];

      if (prev.activeId && prev.activeId !== nextActiveId) {
        const prevCombatant = localCombatants.find((c) => c.id === prev.activeId);
        if (prevCombatant) {
          for (const eff of partyCustomEffects) {
            if (eff.isActive && eff.creatureId === prevCombatant.id && eff.turnTrigger === 'EndOfTurn') {
              triggered.push({
                key: `${nextRound}-end-${prevCombatant.id}-${eff.id}`,
                combatantId: prevCombatant.id,
                combatantName: prevCombatant.name,
                effect: eff,
              });
            }
          }
        }
      }

      if (nextActiveId) {
        const nextCombatant = localCombatants.find((c) => c.id === nextActiveId);
        if (nextCombatant) {
          for (const eff of partyCustomEffects) {
            if (eff.isActive && eff.creatureId === nextCombatant.id && eff.turnTrigger === 'StartOfTurn') {
              triggered.push({
                key: `${nextRound}-start-${nextCombatant.id}-${eff.id}`,
                combatantId: nextCombatant.id,
                combatantName: nextCombatant.name,
                effect: eff,
              });
            }
          }
        }
      }

      if (triggered.length > 0) {
        setActiveTurnTriggers(triggered);
      }
    }

    prevTurnRef.current = { activeId: nextActiveId, round: nextRound };
  }, [combatState?.activeCombatantId, combatState?.currentRound, combatState?.status, partyCustomEffects, localCombatants]);

  const handleApplyTurnTrigger = async (item: {
    key: string;
    combatantId: string;
    combatantName: string;
    effect: CreatureCustomEffectDto;
  }) => {
    try {
      const { effect, combatantId, combatantName } = item;
      if (effect.triggerEffectType === 'Heal' || effect.triggerEffectType === 'Damage') {
        const formula = (effect.triggerFormula || '1').trim();
        let amount = 1;
        if (/^\d+$/.test(formula)) {
          amount = Math.max(1, Number.parseInt(formula, 10));
        } else {
          const rolled = rollDiceFormulaLocally(formula, 'Normal');
          amount = Math.max(1, rolled?.total ?? 1);
        }
        const delta = effect.triggerEffectType === 'Heal' ? amount : -amount;
        await handleModifyHp(combatantId, delta);
        appendLog(
          effect.triggerEffectType === 'Heal' ? 'heal' : 'damage',
          `${effect.turnTrigger === 'StartOfTurn' ? '🌅' : '🌆'} ${combatantName} — ${effect.name}: ${delta > 0 ? `+${delta}` : delta} HP (${formula})`
        );
      } else {
        appendLog(
          'info',
          `${effect.turnTrigger === 'StartOfTurn' ? '🌅' : '🌆'} ${combatantName} — ${effect.name}: ${effect.description || 'Recordatorio de turno'}`
        );
      }
      setActiveTurnTriggers((prev) => prev.filter((x) => x.key !== item.key));
    } catch (err) {
      notifyCombatError(err);
    }
  };

  useEffect(() => {
    const syncLog = () => {
      try {
        const raw = window.sessionStorage.getItem(combatLogStorageKey);
        setCombatLog(raw ? (JSON.parse(raw) as LiveCombatLogEntry[]) : []);
      } catch {
        setCombatLog([]);
      }
    };
    syncLog();
    const handleExternalLog = (e: Event) => {
      const detail = (e as CustomEvent<{ partyId?: string }>).detail;
      if (!detail?.partyId || detail.partyId === effectivePartyId) {
        syncLog();
      }
    };
    window.addEventListener('sparnarok_combat_log_updated', handleExternalLog);
    return () => window.removeEventListener('sparnarok_combat_log_updated', handleExternalLog);
  }, [combatLogStorageKey, effectivePartyId]);

  const updateCombatLog = (updater: (prev: LiveCombatLogEntry[]) => LiveCombatLogEntry[]) => {
    setCombatLog((prev) => {
      const next = updater(prev);
      try {
        window.sessionStorage.setItem(combatLogStorageKey, JSON.stringify(next));
      } catch {
        // Ignorar errores de cuota de sessionStorage
      }
      return next;
    });
  };

  const appendLog = (type: LiveCombatLogType, message: string) => {
    const now = new Date();
    const timestamp = `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}:${String(now.getSeconds()).padStart(2, '0')}`;
    updateCombatLog((prev) => [
      { id: generateSafeId(), timestamp, round: currentRound, type, message },
      ...prev.slice(0, 99),
    ]);
  };

  const handleStartCombat = async () => {
    try {
      await liveCombatHubService.startCombat(effectivePartyId);
      appendLog('turn', t('liveCombat.logCombatStarted', 'Combate iniciado.'));
    } catch (err) {
      notifyCombatError(err);
    }
  };

  const handleNextTurn = async () => {
    try {
      await liveCombatHubService.nextTurn(effectivePartyId);
      appendLog('turn', t('liveCombat.logNextTurn', 'Avance al siguiente turno.'));
    } catch (err) {
      notifyCombatError(err);
    }
  };

  const handlePreviousTurn = async () => {
    try {
      await liveCombatHubService.previousTurn(effectivePartyId);
      appendLog('turn', t('liveCombat.logPreviousTurn', 'Retroceso al turno anterior.'));
    } catch (err) {
      notifyCombatError(err);
    }
  };

  const handleEndCombat = async () => {
    try {
      await liveCombatHubService.endCombat(effectivePartyId);
      appendLog('info', t('liveCombat.logCombatEnded', 'Combate finalizado.'));
    } catch (err) {
      notifyCombatError(err);
    }
  };

  const handleResetEncounter = async () => {
    const confirmed = await confirm({
      message: t(
        'liveCombat.confirmResetEncounter',
        '¿Reiniciar el encuentro? Se restaurarán los HP al máximo, se limpiarán las condiciones y volverá a la Ronda 1.'
      ),
      variant: 'danger',
    });
    if (!confirmed) return;

    try {
      await liveCombatHubService.resetEncounter(effectivePartyId);
      setConcentrationAlert(null);
      appendLog('info', t('liveCombat.logEncounterReset', 'Encuentro reiniciado (HP al máximo y condiciones limpiadas).'));
    } catch (err) {
      notifyCombatError(err);
    }
  };

  const handlePartyRest = async (restType: 'short' | 'long') => {
    const msg =
      restType === 'long'
        ? t(
            'liveCombat.confirmLongRest',
            '¿Aplicar Descanso Largo a la Party? Todos los héroes recuperarán 100% HP y se limpiarán sus estados.'
          )
        : t(
            'liveCombat.confirmShortRest',
            '¿Aplicar Descanso Corto a la Party? Los héroes recuperarán hasta un 50% de su HP máximo.'
          );

    const confirmed = await confirm({ message: msg, variant: 'primary' });
    if (!confirmed) return;

    try {
      await liveCombatHubService.applyPartyRest(effectivePartyId, restType);
      if (restType === 'long') {
        setConcentrationAlert(null);
      }
      appendLog(
        'heal',
        restType === 'long'
          ? t('liveCombat.logLongRest', 'Descanso Largo aplicado a la Party (100% HP y estados limpiados).')
          : t('liveCombat.logShortRest', 'Descanso Corto aplicado a la Party (+50% HP máx).')
      );
    } catch (err) {
      notifyCombatError(err);
    }
  };

  useDmCombatHotkeys({
    enabled: isDm && combatState?.status === 'InProgress',
    onNextTurn: () => {
      void handleNextTurn();
    },
    onPreviousTurn: () => {
      void handlePreviousTurn();
    },
    onToggleTimer: () => {
      window.dispatchEvent(new CustomEvent('sparnarok:toggle-turn-timer'));
    },
  });

  const [concentrationAlert, setConcentrationAlert] = useState<{
    combatantName: string;
    dc: number;
    damage: number;
  } | null>(null);

  const handleModifyHp = async (combatantId: string, delta: number) => {
    const target = localCombatants.find((c) => c.id === combatantId);
    let effectiveDelta = delta;
    let pendingLog: { type: LiveCombatLogType; message: string } | null = null;
    let pendingConcentrationAlert: { combatantName: string; dc: number; damage: number } | null = null;

    try {
      if (target) {
        if (delta < 0) {
          const damage = Math.abs(delta);
          const parsedStatus = parseCombatantStatus(target.conditions);

          if (parsedStatus.tempHp > 0) {
            const { nextTempHp, remainingDamageToHp, absorbed } = applyDamageWithTempHp(
              parsedStatus.tempHp,
              damage
            );
            const nextConditions = serializeCombatantStatus({
              ...parsedStatus,
              tempHp: nextTempHp,
            });
            await liveCombatHubService.updateCombatantConditions(
              effectivePartyId,
              combatantId,
              nextConditions
            );
            setLocalCombatants((prev) =>
              prev.map((c) => (c.id === combatantId ? { ...c, conditions: nextConditions } : c))
            );
            pendingLog = {
              type: 'damage',
              message: `${target.name} -${damage} HP (🛡️ ${absorbed} Temp HP absorbido, -${remainingDamageToHp} HP real)`,
            };
            effectiveDelta = -remainingDamageToHp;
          } else {
            pendingLog = { type: 'damage', message: `${target.name} -${damage} HP` };
          }

          if (parsedStatus.isConcentrating) {
            pendingConcentrationAlert = {
              combatantName: target.name,
              dc: calculateConcentrationDc(damage),
              damage,
            };
          }
        } else if (delta > 0) {
          pendingLog = { type: 'heal', message: `${target.name} +${delta} HP` };
        }
      }

      if (effectiveDelta !== 0) {
        await liveCombatHubService.modifyHp(effectivePartyId, combatantId, effectiveDelta);
      }

      if (pendingLog) {
        appendLog(pendingLog.type, pendingLog.message);
      }
      if (pendingConcentrationAlert) {
        setConcentrationAlert(pendingConcentrationAlert);
      }
    } catch (err) {
      notifyCombatError(err);
    }
  };

  const handleUpdateConditions = async (combatantId: string, nextConditions: string | null) => {
    const target = localCombatants.find((c) => c.id === combatantId);
    const previousCombatants = localCombatants;
    setLocalCombatants((prev) =>
      prev.map((c) => (c.id === combatantId ? { ...c, conditions: nextConditions } : c))
    );
    try {
      await liveCombatHubService.updateCombatantConditions(
        effectivePartyId,
        combatantId,
        nextConditions
      );
      if (target) {
        appendLog(
          'condition',
          `${target.name}: ${nextConditions || t('liveCombat.logConditionsCleared', 'sin estados activos')}`
        );
      }
    } catch (err) {
      setLocalCombatants(previousCombatants);
      notifyCombatError(err);
    }
  };

  const handleToggleVisibility = async (combatantId: string, currentVisibility: boolean) => {
    try {
      await liveCombatHubService.toggleVisibility(effectivePartyId, combatantId, !currentVisibility);
    } catch (err) {
      notifyCombatError(err);
    }
  };

  const isOwnCombatant = (c: LiveCombatantDmDto | LiveCombatantPlayerDto) => {
    if (isDm) return false;
    if (!c.isPlayerCharacter) return false;
    const assignedUserId = (c as any).assignedPlayerUserId;
    if (effectiveUserId && assignedUserId && assignedUserId === effectiveUserId) return true;
    if (effectiveUserId && c.id === effectiveUserId) return true;
    if (currentMember && c.name.toLowerCase() === currentMember.inGameName?.toLowerCase()) return true;
    if (
      party?.members?.some(
        (m) =>
          m.isPlayerCharacter &&
          (!effectiveUserId || !m.ownerUserId || m.ownerUserId === effectiveUserId) &&
          m.name.toLowerCase() === c.name.toLowerCase()
      )
    ) {
      return true;
    }
    if (!party?.partyMembers || party.partyMembers.length === 0) {
      return true;
    }
    return false;
  };

  const handleUpdateInitiative = async (combatantId: string, val: number | string) => {
    const numericInit = val === '' ? null : Number(val);
    try {
      await liveCombatHubService.updateCombatantInitiative(effectivePartyId, combatantId, numericInit);
    } catch (err) {
      console.error('[LiveCombatTracker] Error al actualizar iniciativa:', err);
      notifyCombatError(err);
    }
  };

  const handleRemoveCombatant = async (combatantId: string, name: string) => {
    const confirmMsg = t(
      'liveCombat.confirmRemoveCombatant',
      { name, defaultValue: `¿Estás seguro de que deseas eliminar a ${name} del combate?` }
    );
    const confirmed = await confirm({ message: confirmMsg, variant: 'danger' });
    if (!confirmed) return;

    try {
      await liveCombatHubService.removeCombatant(effectivePartyId, combatantId);
    } catch (err) {
      console.error('[LiveCombatTracker] Error al eliminar combatiente:', err);
      notifyCombatError(err);
    }
  };

  const handleQuickCombatantSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!quickName.trim()) {
      setQuickError(t('liveCombat.quickNameRequired', 'El nombre es obligatorio.'));
      return;
    }

    const hpNum = Math.max(1, Number(quickHp) || 1);
    const acNum = Math.max(0, Number(quickAc) || 10);
    const initNum = quickInitiative !== '' ? Number(quickInitiative) : null;
    const newId =
      typeof crypto !== 'undefined' && crypto.randomUUID
        ? crypto.randomUUID()
        : `quick-${Date.now()}`;

    // Actualización optimista inmediata
    const newDto: LiveCombatantDmDto = {
      id: newId,
      name: quickName.trim(),
      initiative: initNum,
      maxHp: hpNum,
      currentHp: hpNum,
      armorClass: acNum,
      isPlayerCharacter: quickIsHero,
      isVisibleToPlayers: true,
      assignedPlayerUserId: null,
      conditions: null,
      sortOrder: localCombatants.length,
    };

    const previousCombatants = localCombatants;
    setLocalCombatants((prev) => [...prev, newDto]);
    setIsQuickModalOpen(false);
    setShowCreatureSuggestions(false);
    setQuickName('');
    setQuickHp(20);
    setQuickAc(12);
    setQuickInitiative('');
    setQuickIsHero(false);
    setQuickError(null);

    try {
      await liveCombatHubService.addQuickCombatant(effectivePartyId, {
        name: newDto.name,
        maxHp: newDto.maxHp,
        armorClass: newDto.armorClass,
        isPlayerCharacter: newDto.isPlayerCharacter,
        isVisibleToPlayers: newDto.isVisibleToPlayers,
        initiative: newDto.initiative,
      });
    } catch (err) {
      console.warn('[LiveCombatTracker] Error adding quick combatant:', err);
      setLocalCombatants(previousCombatants);
      notifyCombatError(err);
    }
  };

  const renderQuickCombatantModal = () => {
    if (!isQuickModalOpen) return null;

    const filteredCreatures = quickName.trim()
      ? availableCreatures
          .filter((c) => c.name.toLowerCase().includes(quickName.trim().toLowerCase()))
          .slice(0, 8)
      : availableCreatures.slice(0, 8);

    const handleSelectCreature = (creature: CreatureResponseDto) => {
      setQuickName(creature.name);
      setQuickHp(creature.hitPoints?.max ?? 20);
      setQuickAc(creature.effectiveArmorClass || creature.armorClass?.base || 12);
      setQuickIsHero(Boolean(creature.isPlayerCharacter));
      setShowCreatureSuggestions(false);
    };

    return (
      <div className="modal-backdrop" id="quick-combatant-modal-backdrop" style={{ zIndex: 1100 }}>
        <div
          className="modal-content quick-combatant-modal-dialog"
          role="dialog"
          aria-modal="true"
          id="quick-combatant-modal"
          style={{ maxWidth: '420px', width: '90%' }}
        >
          <div className="modal-header">
            <h3 className="modal-title" style={{ fontSize: '1.15rem' }}>
              ⚡ {t('liveCombat.quickCombatantModalTitle', 'Añadir Combatiente Rápido')}
            </h3>
            <button
              type="button"
              id="quick-combatant-close-btn"
              className="modal-close-btn"
              onClick={() => {
                setIsQuickModalOpen(false);
                setShowCreatureSuggestions(false);
              }}
            >
              ✕
            </button>
          </div>
          <form onSubmit={handleQuickCombatantSubmit} className="modal-body quick-combatant-form">
            {quickError && <div className="form-error-banner">⚠️ {quickError}</div>}
            <div className="form-group" style={{ marginBottom: '12px', position: 'relative' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                <label htmlFor="quick-combatant-name">
                  {t('liveCombat.quickCombatantName', 'Nombre')} *
                </label>
                {availableCreatures.length > 0 && (
                  <span style={{ fontSize: '0.72rem', color: 'var(--color-gold, #c8aa6e)' }}>
                    📖 {t('liveCombat.bestiarySearch', 'Bestiario Open5e')}
                  </span>
                )}
              </div>
              <input
                type="text"
                id="quick-combatant-name"
                data-testid="quick-combatant-name"
                className="form-input"
                value={quickName}
                onChange={(e) => {
                  setQuickName(e.target.value);
                  setShowCreatureSuggestions(true);
                }}
                onFocus={() => setShowCreatureSuggestions(true)}
                placeholder={t('liveCombat.quickCombatantSearchPlaceholder', 'Buscar en bestiario o escribir nombre custom...')}
                required
                autoFocus
                autoComplete="off"
              />

              {showCreatureSuggestions && filteredCreatures.length > 0 && (
                <ul
                  id="creature-suggestions-list"
                  data-testid="creature-suggestions-list"
                  className="creature-suggestions-dropdown"
                  style={{
                    position: 'absolute',
                    top: '100%',
                    left: 0,
                    right: 0,
                    maxHeight: '180px',
                    overflowY: 'auto',
                    background: 'var(--color-surface-elevated, #2a2e35)',
                    border: '1px solid var(--color-gold, #c8aa6e)',
                    borderRadius: '4px',
                    margin: '4px 0 0 0',
                    padding: 0,
                    listStyle: 'none',
                    zIndex: 1200,
                    boxShadow: '0 4px 12px rgba(0,0,0,0.5)',
                  }}
                >
                  {filteredCreatures.map((creature) => (
                    <li
                      key={creature.id || creature.name}
                      id={`creature-suggestion-${creature.name.toLowerCase().replace(/[^a-z0-9]+/g, '-')}`}
                      data-testid={`creature-suggestion-${creature.name.toLowerCase().replace(/[^a-z0-9]+/g, '-')}`}
                      className="creature-suggestion-item"
                      onClick={() => handleSelectCreature(creature)}
                      style={{
                        padding: '8px 12px',
                        cursor: 'pointer',
                        display: 'flex',
                        justifyContent: 'space-between',
                        alignItems: 'center',
                        borderBottom: '1px solid var(--color-border, #3c3c41)',
                        fontSize: '0.85rem',
                      }}
                      onMouseEnter={(e) => (e.currentTarget.style.background = 'rgba(200, 170, 110, 0.15)')}
                      onMouseLeave={(e) => (e.currentTarget.style.background = 'transparent')}
                    >
                      <span style={{ fontWeight: 600, color: 'var(--color-text-primary, #f0e6d2)' }}>
                        {creature.isPlayerCharacter ? '🛡️' : '👾'} {creature.name}
                      </span>
                      <span style={{ fontSize: '0.75rem', color: 'var(--color-text-secondary, #a09b8c)' }}>
                        HP: {creature.hitPoints?.max ?? 20} | CA: {creature.effectiveArmorClass || creature.armorClass?.base || 12}
                      </span>
                    </li>
                  ))}
                </ul>
              )}
            </div>

            <div
              className="form-row-dual"
              style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '12px', marginBottom: '12px' }}
            >
              <div className="form-group">
                <label htmlFor="quick-combatant-hp">
                  {t('liveCombat.quickCombatantHp', 'Puntos de Golpe (HP)')} *
                </label>
                <input
                  type="number"
                  id="quick-combatant-hp"
                  className="form-input"
                  min={1}
                  value={quickHp}
                  onChange={(e) => setQuickHp(e.target.value === '' ? '' : Number(e.target.value))}
                  required
                />
              </div>

              <div className="form-group">
                <label htmlFor="quick-combatant-ac">
                  {t('liveCombat.quickCombatantAc', 'Clase de Armadura (CA)')} *
                </label>
                <input
                  type="number"
                  id="quick-combatant-ac"
                  className="form-input"
                  min={0}
                  value={quickAc}
                  onChange={(e) => setQuickAc(e.target.value === '' ? '' : Number(e.target.value))}
                  required
                />
              </div>
            </div>

            <div
              className="form-row-dual"
              style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '12px', marginBottom: '16px' }}
            >
              <div className="form-group">
                <label htmlFor="quick-combatant-type">
                  {t('liveCombat.quickCombatantType', 'Tipo')}
                </label>
                <select
                  id="quick-combatant-type"
                  className="form-select"
                  value={quickIsHero ? 'hero' : 'monster'}
                  onChange={(e) => setQuickIsHero(e.target.value === 'hero')}
                >
                  <option value="monster">👾 {t('liveCombat.quickCombatantMonster', 'Monstruo / NPC')}</option>
                  <option value="hero">🛡️ {t('liveCombat.quickCombatantHero', 'Héroe / PJ')}</option>
                </select>
              </div>

              <div className="form-group">
                <label htmlFor="quick-combatant-initiative">
                  {t('liveCombat.quickCombatantInitiative', 'Iniciativa')}
                </label>
                <input
                  type="number"
                  id="quick-combatant-initiative"
                  className="form-input"
                  placeholder="-"
                  value={quickInitiative}
                  onChange={(e) => setQuickInitiative(e.target.value === '' ? '' : Number(e.target.value))}
                />
              </div>
            </div>

            <div className="form-actions-right" style={{ display: 'flex', justifyContent: 'flex-end', gap: '8px' }}>
              <button
                type="button"
                id="quick-combatant-cancel-btn"
                className="btn btn-secondary btn-sm"
                onClick={() => {
                  setIsQuickModalOpen(false);
                  setShowCreatureSuggestions(false);
                }}
              >
                {t('liveCombat.quickCombatantCancel', 'Cancelar')}
              </button>
              <button
                type="submit"
                id="quick-combatant-submit-btn"
                className="btn btn-primary btn-sm primary-gold"
                disabled={!quickName.trim()}
              >
                + {t('liveCombat.quickCombatantSubmit', 'Añadir')}
              </button>
            </div>
          </form>
        </div>
      </div>
    );
  };


  const renderPlayerJoinModal = () => {
    if (!isJoinModalOpen) return null;
    return (
      <div
        className="modal-backdrop"
        id="player-join-modal"
        style={{ zIndex: 1050 }}
      >
        <div
          className="modal-content"
          style={{ maxWidth: '420px', padding: '20px', borderRadius: '8px' }}
        >
          <div
            className="modal-header"
            style={{
              marginBottom: '16px',
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
            }}
          >
            <h3 style={{ margin: 0, color: 'var(--color-gold, #c8aa6e)' }}>
              ⚔️ {t('liveCombat.joinCombatTitle', 'Unirse al Combate')}
            </h3>
            <button
              type="button"
              className="modal-close-btn"
              onClick={() => setIsJoinModalOpen(false)}
            >
              ✕
            </button>
          </div>
          {joinError && (
            <div className="alert-error" style={{ marginBottom: '12px' }}>
              {joinError}
            </div>
          )}
          <form
            onSubmit={(e) => {
              e.preventDefault();
              handleExecuteJoin();
            }}
          >
            <div className="form-group" style={{ marginBottom: '12px' }}>
              <label htmlFor="join-player-name">
                {t('liveCombat.playerName', 'Nombre de tu Personaje')}
              </label>
              <input
                type="text"
                id="join-player-name"
                className="form-input"
                value={joinCharName}
                onChange={(e) => setJoinCharName(e.target.value)}
                placeholder={currentMember?.inGameName || 'Tu Personaje'}
              />
            </div>
            <div
              className="form-row-dual"
              style={{
                display: 'grid',
                gridTemplateColumns: '1fr 1fr',
                gap: '12px',
                marginBottom: '16px',
              }}
            >
              <div className="form-group">
                <label htmlFor="join-player-hp">
                  {t('liveCombat.playerHp', 'HP Máximo')}
                </label>
                <input
                  type="number"
                  id="join-player-hp"
                  className="form-input"
                  min={1}
                  value={joinCharHp}
                  onChange={(e) =>
                    setJoinCharHp(e.target.value === '' ? '' : Number(e.target.value))
                  }
                />
              </div>
              <div className="form-group">
                <label htmlFor="join-player-initiative">
                  {t('liveCombat.playerInitiative', 'Iniciativa')}
                </label>
                <input
                  type="number"
                  id="join-player-initiative"
                  className="form-input"
                  min={1}
                  max={40}
                  value={joinInitiative}
                  onChange={(e) =>
                    setJoinInitiative(e.target.value === '' ? '' : Number(e.target.value))
                  }
                  placeholder="10"
                />
              </div>
            </div>
            <div
              style={{
                display: 'flex',
                justifyContent: 'flex-end',
                gap: '8px',
              }}
            >
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                onClick={() => setIsJoinModalOpen(false)}
              >
                {t('liveCombat.cancel', 'Cancelar')}
              </button>
              <button
                type="submit"
                id="confirm-join-combat-btn"
                className="btn btn-primary btn-sm primary-gold"
              >
                ⚔️ {t('liveCombat.confirmJoin', 'Entrar al Combate')}
              </button>
            </div>
          </form>
        </div>
      </div>
    );
  };

  const renderDmPartyMembersPanel = () => {
    if (!isDm || !isPartyMembersOpen) return null;
    return (
      <div
        className="party-members-invite-panel"
        id="party-members-invite-panel"
        style={{
          background: 'var(--color-surface-elevated, #2a2e35)',
          border: '1px solid var(--color-gold, #c8aa6e)',
          borderRadius: '6px',
          padding: '12px 16px',
          marginBottom: '16px',
        }}
      >
        <div
          style={{
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            marginBottom: '10px',
          }}
        >
          <h4 style={{ margin: 0, fontSize: '0.95rem', color: 'var(--color-gold, #c8aa6e)' }}>
            👥 {t('liveCombat.partyMembersTitle', 'Miembros de la Party')}
          </h4>
          <span style={{ fontSize: '0.8rem', color: 'var(--color-text-muted, #7c7c7c)' }}>
            {unjoinedMembers.length === 0
              ? t('liveCombat.allMembersJoined', 'Todos los miembros están en combate')
              : t('liveCombat.unjoinedCount', {
                  defaultValue: 'Sin unirse: {{count}}',
                  count: unjoinedMembers.length,
                })}
          </span>
        </div>

        {unjoinedMembers.length === 0 ? (
          <p style={{ margin: 0, fontSize: '0.85rem', color: 'var(--color-text-secondary, #a09b8c)' }}>
            {t('liveCombat.allInInitiative', 'Todos los jugadores de la party ya están en la lista de iniciativa.')}
          </p>
        ) : (
          <ul
            className="unjoined-members-list"
            style={{
              listStyle: 'none',
              margin: 0,
              padding: 0,
              display: 'flex',
              flexWrap: 'wrap',
              gap: '8px',
            }}
          >
            {unjoinedMembers.map((member) => {
              return (
                <li
                  key={member.userId}
                  className="unjoined-member-item"
                  style={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: '8px',
                    background: 'rgba(0, 0, 0, 0.25)',
                    padding: '6px 10px',
                    borderRadius: '4px',
                    border: '1px solid var(--color-border, #3c3c41)',
                  }}
                >
                  <span className="member-name" style={{ fontWeight: 500, fontSize: '0.85rem' }}>
                    🛡️ {member.name}
                  </span>
                  <button
                    type="button"
                    id={`force-add-member-btn-${member.userId}`}
                    data-testid={`force-add-member-btn-${member.userId}`}
                    className="btn btn-xs btn-primary primary-gold"
                    onClick={() => handleForceAddPartyMember(member.userId)}
                    style={{ fontSize: '0.75rem', padding: '2px 8px' }}
                  >
                    {t('liveCombat.forceAddMemberBtn', '+ Añadir al Combate')}
                  </button>
                </li>
              );
            })}
          </ul>
        )}
      </div>
    );
  };

  // Vista del Jugador - El Lobby cuando hay un combate activo pero el jugador NO está en iniciativa
  if (!isDm && isCombatActive && !isPlayerInCombat) {
    return (
      <div className="live-combat-tracker-panel" id="live-combat-tracker">
        <div
          className="live-combat-lobby-panel"
          id="player-combat-lobby"
          style={{
            textAlign: 'center',
            padding: '40px 20px',
            background: 'var(--color-surface, #1e2328)',
            borderRadius: '8px',
            border: '1px solid var(--color-border, #3c3c41)',
            marginTop: '20px',
          }}
        >
          <div style={{ fontSize: '3rem', marginBottom: '12px' }}>🛡️</div>
          <h3
            style={{
              fontSize: '1.5rem',
              marginBottom: '8px',
              color: 'var(--color-gold, #c8aa6e)',
            }}
          >
            {t('liveCombat.lobbyTitle', 'Un encuentro está en curso')}
          </h3>
          <p
            style={{
              color: 'var(--color-text-secondary, #a09b8c)',
              maxWidth: '480px',
              margin: '0 auto 24px auto',
              lineHeight: '1.5',
            }}
          >
            {t(
              'liveCombat.lobbyDesc',
              'El Dungeon Master ha iniciado el combate para esta party. Aún no estás en la lista de iniciativa. Puedes unirte al combate ahora o esperar una invitación del DM.'
            )}
          </p>

          <div style={{ display: 'flex', justifyContent: 'center', gap: '12px' }}>
            <button
              type="button"
              id="join-encounter-lobby-btn"
              className="btn btn-primary btn-lg primary-gold"
              onClick={() => setIsJoinModalOpen(true)}
              style={{ padding: '12px 28px', fontSize: '1.1rem', fontWeight: 600 }}
            >
              ⚔️ {t('liveCombat.joinCombatBtn', 'Unirse al Combate')}
            </button>
          </div>
        </div>
        {renderPlayerJoinModal()}
      </div>
    );
  }

  if (!combatState || localCombatants.length === 0) {
    return (
      <div className="live-combat-tracker-panel" id="live-combat-tracker">
        {isDm && (
          <>
            <div className="dm-master-controls-bar" id="dm-master-controls">
              <div className="dm-controls-title">👑 {t('liveCombat.roleDm', 'Dungeon Master')}</div>
              <div className="dm-buttons-group">
                <button
                  type="button"
                  id="toggle-party-members-btn"
                  className={`btn btn-sm ${isPartyMembersOpen ? 'btn-primary' : 'btn-secondary'}`}
                  onClick={() => setIsPartyMembersOpen((prev) => !prev)}
                >
                  👥 {t('liveCombat.partyMembersBtn', 'Miembros de la Party')} ({unjoinedMembers.length})
                </button>
                <button
                  type="button"
                  id="add-quick-combatant-btn"
                  className="btn btn-primary btn-sm primary-gold"
                  onClick={() => setIsQuickModalOpen(true)}
                >
                  + {t('liveCombat.addQuickCombatantBtn', 'Añadir Combatiente Rápido')}
                </button>
              </div>
            </div>
            {renderDmPartyMembersPanel()}
          </>
        )}
        <div className="live-combat-empty-state" id="live-combat-empty-state">
          <div className="empty-state-icon">⚔️</div>
          <h3>{t('liveCombat.waitingInitiative', 'Esperando Combate')}</h3>
          <p>{t('liveCombat.emptyCombatants', 'No hay combatientes en este combate activo.')}</p>
          {isDm && (
            <div style={{ marginTop: '1rem' }}>
              <button
                type="button"
                id="add-quick-combatant-empty-btn"
                className="btn btn-secondary btn-sm"
                onClick={() => setIsQuickModalOpen(true)}
              >
                + {t('liveCombat.addQuickCombatantBtn', 'Añadir Combatiente Rápido')}
              </button>
            </div>
          )}
        </div>
        {renderPlayerJoinModal()}
        {renderQuickCombatantModal()}
      </div>
    );
  }

  const { status, activeCombatantId, activeCombatantName } = combatState;

  return (
    <div className="live-combat-tracker-panel" id="live-combat-tracker">
      {/* Barra superior de Estado del Combate */}
      <div className="combat-status-header">
        <div className="status-badge-container">
          <span
            className={`status-pill status-${status.toLowerCase()}`}
            id="combat-status-badge"
          >
            {status === 'WaitingForInitiative' &&
              `⏳ ${t('liveCombat.waitingInitiative', 'Esperando Iniciativas')}`}
            {status === 'InProgress' &&
              `⚔️ ${t('liveCombat.inProgress', { round: currentRound })}`}
            {status === 'Ended' &&
              `🛑 ${t('liveCombat.combatEnded', 'Combate Finalizado')}`}
            {status === 'NotStarted' && `💤 No Iniciado`}
          </span>
          <span className="party-name-badge">🏰 {combatState.partyName}</span>
        </div>

        {/* Turno Activo */}
        {status === 'InProgress' && (
          <div className="active-turn-banner" id="active-turn-banner">
            <span className="turn-label">
              {t('liveCombat.currentTurn', {
                name: activeCombatantName || t('liveCombat.enemyTurn', 'Turno del Enemigo'),
              })}
            </span>
            <LiveTurnTimer
              turnKey={`${activeCombatantId ?? 'hidden'}-${currentRound}-${combatState?.currentTurnIndex ?? 0}`}
            />
          </div>
        )}
      </div>

      {/* Panel de Analítica en Tiempo Real */}
      <LiveCombatAnalyticsPanel
        combatants={localCombatants}
        currentRound={currentRound}
        isDm={isDm}
      />

      {/* Aviso táctico de Concentración (D&D 2024) */}
      {concentrationAlert && (
        <div
          id="concentration-check-alert"
          role="alert"
          style={{
            display: 'flex',
            flexWrap: 'wrap',
            justifyContent: 'space-between',
            alignItems: 'center',
            gap: '0.75rem',
            padding: '0.65rem 1rem',
            marginBottom: '0.85rem',
            borderRadius: '10px',
            background: 'rgba(139, 92, 246, 0.2)',
            border: '1px solid rgba(167, 139, 250, 0.55)',
            color: '#ede9fe',
            overflowWrap: 'anywhere',
          }}
        >
          <span>
            🧠{' '}
            {t('liveCombat.concentrationCheckAlert', {
              defaultValue:
                '{{name}} recibió {{damage}} de daño mientras mantiene Concentración: tirada de salvación de Constitución CD {{dc}}.',
              name: concentrationAlert.combatantName,
              damage: concentrationAlert.damage,
              dc: concentrationAlert.dc,
            })}
          </span>
          <button
            type="button"
            className="btn btn-xs btn-secondary"
            onClick={() => setConcentrationAlert(null)}
          >
            ✕
          </button>
        </div>
      )}

      {/* Controles Maestros del Dungeon Master */}
      {isDm && (
        <>
          <div className="dm-master-controls-bar" id="dm-master-controls">
            <div className="dm-controls-title">
              👑 {t('liveCombat.roleDm', 'Dungeon Master')}
              {status === 'InProgress' && (
                <span
                  style={{
                    marginLeft: '0.6rem',
                    fontSize: '0.72rem',
                    fontWeight: 400,
                    color: '#94a3b8',
                  }}
                >
                  ⌨️ {t('liveCombat.dmHotkeysHint', 'N/→ Siguiente • P/← Anterior • T Timer')}
                </span>
              )}
            </div>
            <div className="dm-buttons-group">
              <button
                type="button"
                id="toggle-party-members-btn"
                className={`btn btn-sm ${isPartyMembersOpen ? 'btn-primary' : 'btn-secondary'}`}
                onClick={() => setIsPartyMembersOpen((prev) => !prev)}
              >
                👥 {t('liveCombat.partyMembersBtn', 'Miembros de la Party')} ({unjoinedMembers.length})
              </button>
              <button
                type="button"
                id="add-quick-combatant-btn"
                className="btn btn-outline btn-sm"
                onClick={() => setIsQuickModalOpen(true)}
              >
                + {t('liveCombat.addQuickCombatantBtn', 'Añadir Combatiente Rápido')}
              </button>

              {/* Botón desplegable de Auto-Ordenamiento de Iniciativas (DM Only) */}
              <div className="auto-sort-dropdown-container" style={{ position: 'relative', display: 'inline-block' }}>
                <button
                  type="button"
                  id="auto-sort-dropdown-btn"
                  data-testid="auto-sort-dropdown-btn"
                  className="btn btn-secondary btn-sm"
                  onClick={() => setIsSortDropdownOpen((prev) => !prev)}
                  aria-expanded={isSortDropdownOpen}
                  aria-haspopup="true"
                  aria-label={t('liveCombat.autoSortAria', 'Opciones de auto-ordenamiento de iniciativa')}
                  style={{ display: 'flex', alignItems: 'center', gap: '4px' }}
                >
                  ⚡ {t('liveCombat.autoSortBtn', 'Ordenar Iniciativas')} <span style={{ fontSize: '0.7rem' }}>▼</span>
                </button>

                {isSortDropdownOpen && (
                  <div
                    id="auto-sort-dropdown-menu"
                    data-testid="auto-sort-dropdown-menu"
                    className="auto-sort-dropdown-menu"
                    style={{
                      position: 'absolute',
                      top: 'calc(100% + 4px)',
                      left: 0,
                      background: 'var(--color-surface-elevated, #2a2e35)',
                      border: '1px solid var(--color-gold, #c8aa6e)',
                      borderRadius: '4px',
                      boxShadow: '0 4px 14px rgba(0, 0, 0, 0.6)',
                      zIndex: 1200,
                      minWidth: '240px',
                      maxWidth: 'calc(100vw - 2rem)',
                      display: 'flex',
                      flexDirection: 'column',
                      padding: '4px 0',
                    }}
                  >
                    <button
                      type="button"
                      id="sort-push-nulls-bottom-btn"
                      data-testid="sort-push-nulls-bottom-btn"
                      className="btn-dropdown-option"
                      onClick={() => handleAutoSortInitiative('PushNullsToBottom')}
                      style={{
                        padding: '8px 12px',
                        textAlign: 'left',
                        background: 'transparent',
                        border: 'none',
                        color: 'var(--color-text-primary, #f0e6d2)',
                        cursor: 'pointer',
                        fontSize: '0.85rem',
                        transition: 'background 0.2s',
                        width: '100%',
                      }}
                      onMouseEnter={(e) => ((e.target as HTMLElement).style.background = 'rgba(200, 170, 110, 0.15)')}
                      onMouseLeave={(e) => ((e.target as HTMLElement).style.background = 'transparent')}
                    >
                      ⬇️ {t('liveCombat.sortPushNullsBottom', 'Ordenar (Mover vacíos al final)')}
                    </button>
                    <button
                      type="button"
                      id="sort-keep-nulls-place-btn"
                      data-testid="sort-keep-nulls-place-btn"
                      className="btn-dropdown-option"
                      onClick={() => handleAutoSortInitiative('KeepNullsInPlace')}
                      style={{
                        padding: '8px 12px',
                        textAlign: 'left',
                        background: 'transparent',
                        border: 'none',
                        color: 'var(--color-text-primary, #f0e6d2)',
                        cursor: 'pointer',
                        fontSize: '0.85rem',
                        transition: 'background 0.2s',
                        width: '100%',
                      }}
                      onMouseEnter={(e) => ((e.target as HTMLElement).style.background = 'rgba(200, 170, 110, 0.15)')}
                      onMouseLeave={(e) => ((e.target as HTMLElement).style.background = 'transparent')}
                    >
                      🎯 {t('liveCombat.sortKeepNullsPlace', 'Ordenar (Mantener vacíos en posición)')}
                    </button>
                  </div>
                )}
              </div>
              {status === 'WaitingForInitiative' && (
                <>
                  <button
                    type="button"
                    id="auto-roll-monsters-btn"
                    className="btn btn-secondary btn-sm"
                    onClick={handleAutoRollMonsters}
                  >
                    🎲 {t('liveCombat.autoRollMonstersBtn', 'Auto-Roll Monstruos')}
                  </button>
                  <button
                    type="button"
                    id="start-combat-btn"
                    className="btn btn-primary btn-sm primary-gold"
                    onClick={handleStartCombat}
                  >
                    ⚔️ {t('liveCombat.startCombatBtn', 'Iniciar Combate')}
                  </button>
                </>
              )}

              {status === 'InProgress' && (
                <>
                  <button
                    type="button"
                    id="prev-turn-btn"
                    className="btn btn-secondary btn-sm"
                    onClick={handlePreviousTurn}
                  >
                    {t('liveCombat.prevTurnBtn', '⬅️ Turno Anterior')}
                  </button>
                  <button
                    type="button"
                    id="next-turn-btn"
                    className="btn btn-primary btn-sm primary-gold"
                    onClick={handleNextTurn}
                  >
                    {t('liveCombat.nextTurnBtn', '➡️ Siguiente Turno')}
                  </button>
                  <button
                    type="button"
                    id="end-combat-btn"
                    className="btn btn-danger btn-sm"
                    onClick={handleEndCombat}
                  >
                    {t('liveCombat.endCombatBtn', '🛑 Finalizar')}
                  </button>
                </>
              )}
              {(status === 'InProgress' || status === 'Ended') && (
                <button
                  type="button"
                  id="reset-encounter-btn"
                  className="btn btn-secondary btn-sm"
                  onClick={handleResetEncounter}
                >
                  ↺ {t('liveCombat.resetEncounterBtn', 'Reiniciar')}
                </button>
              )}
              <button
                type="button"
                id="short-rest-btn"
                className="btn btn-secondary btn-sm"
                onClick={() => handlePartyRest('short')}
                title={t('liveCombat.shortRestTooltip', 'Descanso Corto (+50% HP máx a la Party)')}
              >
                🏕️ {t('liveCombat.shortRestBtn', 'Desc. Corto')}
              </button>
              <button
                type="button"
                id="long-rest-btn"
                className="btn btn-secondary btn-sm"
                onClick={() => handlePartyRest('long')}
                title={t('liveCombat.longRestTooltip', 'Descanso Largo (100% HP y limpiar estados a la Party)')}
              >
                🌙 {t('liveCombat.longRestBtn', 'Desc. Largo')}
              </button>
            </div>
          </div>
          {renderDmPartyMembersPanel()}
        </>
      )}

      {/* Panel de Carga de Iniciativa del Jugador */}
      {!isDm && status === 'WaitingForInitiative' && (
        <div className="player-initiative-bar" id="player-initiative-bar">
          <div className="player-bar-label">
            🎲 {t('liveCombat.myInitiativeLabel', 'Tu Tirada de Iniciativa:')}
          </div>
          <div className="player-bar-inputs">
            {playerHeroes.length > 1 && (
              <select
                id="player-hero-select"
                className="form-select form-select-sm"
                value={playerSelectedCombatantId}
                onChange={(e) => setPlayerSelectedCombatantId(e.target.value)}
              >
                <option value="">-- Elige tu Personaje --</option>
                {playerHeroes.map((hero) => (
                  <option key={hero.id} value={hero.id}>
                    {hero.name}
                  </option>
                ))}
              </select>
            )}

            <input
              type="number"
              id="player-initiative-input"
              className="initiative-num-input"
              min={1}
              max={40}
              value={playerInitiativeValue}
              onChange={(e) =>
                setPlayerInitiativeValue(
                  e.target.value === '' ? '' : Number(e.target.value)
                )
              }
              placeholder="-"
            />

            <button
              type="button"
              id="submit-initiative-btn"
              className="btn btn-primary btn-sm primary-gold"
              onClick={handlePlayerSubmitInitiative}
              disabled={playerHeroes.length > 1 && !playerSelectedCombatantId}
            >
              🚀 {t('liveCombat.submitInitiativeBtn', 'Enviar Iniciativa')}
            </button>
          </div>
        </div>
      )}

      {/* Filtro de Vista de la Tabla de Iniciativa (fuera del scroll horizontal) */}
      {localCombatants.length > 0 && (
        <div
          id="live-combat-roster-filter"
          style={{
            display: 'flex',
            gap: '0.35rem',
            marginBottom: '0.55rem',
            alignItems: 'center',
            flexWrap: 'wrap',
          }}
        >
          <button
            type="button"
            className={`btn btn-xs ${rosterFilter === 'all' ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => setRosterFilter('all')}
          >
            {t('liveCombat.filterAll', 'Todos')} ({localCombatants.length})
          </button>
          <button
            type="button"
            className={`btn btn-xs ${rosterFilter === 'alive' ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => setRosterFilter('alive')}
          >
            💚 {t('liveCombat.filterAlive', 'Solo Vivos')}
          </button>
          <button
            type="button"
            className={`btn btn-xs ${rosterFilter === 'enemies' ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => setRosterFilter('enemies')}
          >
            🐉 {t('liveCombat.filterEnemies', 'Solo Enemigos')}
          </button>
        </div>
      )}

      {/* Tabla de Combatientes en el Orden de Turnos con Drag & Drop */}
      {(() => {
        const filteredRoster = localCombatants
          .map((c, index) => ({ c, index }))
          .filter(({ c }) => {
            if (rosterFilter === 'enemies') return !c.isPlayerCharacter;
            if (rosterFilter === 'alive') {
              if ('currentHp' in c && typeof c.currentHp === 'number') {
                return c.currentHp > 0;
              }
              if ('healthStatus' in c) {
                const st = (c.healthStatus || '').toLowerCase();
                return !st.includes('muerto') && !st.includes('dead') && !st.includes('inconsciente') && !st.includes('down');
              }
            }
            return true;
          });

        return (
          <>
            {activeTurnTriggers.length > 0 && (
              <section
                className="turn-triggers-banner"
                role="status"
                aria-live="polite"
                data-testid="turn-trigger-banner"
              >
                {activeTurnTriggers.map((item) => (
                  <div key={item.key} className="turn-trigger-row">
                    <span className="turn-trigger-text">
                      {item.effect.turnTrigger === 'StartOfTurn' ? '🌅' : '🌆'}{' '}
                      <strong>{item.combatantName}</strong> — {item.effect.name}
                      {item.effect.triggerFormula ? ` (${item.effect.triggerEffectType}: ${item.effect.triggerFormula})` : ''}
                      {item.effect.description ? ` · ${item.effect.description}` : ''}
                    </span>
                    <div className="turn-trigger-actions">
                      {isDm && (
                        <button
                          type="button"
                          className="btn btn-gold btn-xs"
                          data-testid={`apply-turn-trigger-${item.effect.id}`}
                          onClick={() => void handleApplyTurnTrigger(item)}
                        >
                          🎲 {t('customEffects.applyTriggerBtn', 'Aplicar')}
                        </button>
                      )}
                      <button
                        type="button"
                        className="btn btn-outline btn-xs"
                        onClick={() =>
                          setActiveTurnTriggers((prev) => prev.filter((x) => x.key !== item.key))
                        }
                      >
                        {t('customEffects.dismissTriggerBtn', 'Descartar')}
                      </button>
                    </div>
                  </div>
                ))}
              </section>
            )}

            {isDm && localCombatants.length > 0 && (
              <NaturalTurnLoggerPanel
                combatants={localCombatants.map((c) => ({
                  id: c.id,
                  name: c.name,
                  isPlayerCharacter: c.isPlayerCharacter,
                  conditions: c.conditions,
                }))}
                onApplyTurn={async (targetId, hpDelta, nextConditions, summaryLog) => {
                  if (hpDelta !== 0) {
                    await handleModifyHp(targetId, hpDelta);
                  }
                  const current = localCombatants.find((c) => c.id === targetId);
                  if ((current?.conditions ?? null) !== nextConditions) {
                    await handleUpdateConditions(targetId, nextConditions);
                  }
                  appendLog(hpDelta > 0 ? 'heal' : hpDelta < 0 ? 'damage' : 'info', summaryLog);
                }}
              />
            )}
            <div className="combatants-table-container">
            <DndContext
              sensors={sensors}
              collisionDetection={closestCenter}
              onDragEnd={handleDragEnd}
            >
              <table className="combatants-table" id="initiative-order-table">
                <thead>
                  <tr>
                    <th>#</th>
                    <th>{t('liveCombat.colName', 'Combatiente')}</th>
                    <th>{t('liveCombat.colInitiative', 'Iniciativa')}</th>
                    <th>{t('liveCombat.colHp', 'PG / Salud')}</th>
                    {isDm && <th>{t('liveCombat.colAc', 'CA')}</th>}
                    {isDm && <th>{t('liveCombat.colVisibility', 'Visibilidad')}</th>}
                    {isDm && <th>{t('liveCombat.colActions', 'Acciones')}</th>}
                  </tr>
                </thead>
                <SortableContext
                  items={filteredRoster.map(({ c }) => c.id)}
                  strategy={verticalListSortingStrategy}
                >
                  <tbody>
                    {filteredRoster.length === 0 ? (
                      <tr>
                        <td
                          colSpan={isDm ? 7 : 4}
                          style={{ textAlign: 'center', padding: '1rem', color: '#94a3b8' }}
                        >
                          {t('liveCombat.filterEmpty', 'No hay combatientes que coincidan con este filtro.')}
                        </td>
                      </tr>
                    ) : (
                      filteredRoster.map(({ c, index }) => (
                        <SortableCombatantRow
                          key={c.id}
                          combatant={c}
                          index={index}
                          isActive={c.id === activeCombatantId}
                          isDm={isDm}
                          isOwnCharacter={isOwnCombatant(c)}
                          handleUpdateInitiative={handleUpdateInitiative}
                          handleRemoveCombatant={handleRemoveCombatant}
                          overrideCombatantId={overrideCombatantId}
                          overrideValue={overrideValue}
                          setOverrideCombatantId={setOverrideCombatantId}
                          setOverrideValue={setOverrideValue}
                          handleDmOverrideInitiative={handleDmOverrideInitiative}
                          handleModifyHp={handleModifyHp}
                          handleToggleVisibility={handleToggleVisibility}
                          handleUpdateConditions={handleUpdateConditions}
                        />
                      ))
                    )}
                  </tbody>
                </SortableContext>
              </table>
            </DndContext>
          </div>
          </>
        );
      })()}

      <QuickDiceRoller onRoll={isDm ? (msg) => appendLog('info', msg) : undefined} />

      <SpellSlotsPanel partyId={effectivePartyId} />

      <DmRulesReferencePanel />

      <PartyXpPanel partyId={effectivePartyId} isDm={isDm} />

      {isDm && <QuickNpcGeneratorPanel partyId={effectivePartyId} />}

      <CampaignClockPanel partyId={effectivePartyId} isDm={isDm} />

      {isDm && (
        <LiveCombatLogPanel
          entries={combatLog}
          partyName={party?.name || 'Party'}
          onClearLog={() => updateCombatLog(() => [])}
        />
      )}
      {renderPlayerJoinModal()}
      {renderQuickCombatantModal()}
    </div>
  );
};
