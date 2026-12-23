import React, { useState, useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { LiveCombatTracker } from './LiveCombatTracker';
import { LiveCharacterSheetPanel } from './LiveCharacterSheetPanel';
import { CampaignJournalPanel } from './CampaignJournalPanel';
import { SessionNotesEditor } from './SessionNotesEditor';
import { PartyStashModal } from './PartyStashModal';
import { AppErrorBoundary } from './AppErrorBoundary';
import { liveCombatHubService, type SignalRConnectionState } from '../services/liveCombatHubService';
import { useToast } from '../context/ToastContext';
import { formatSessionSummaryMarkdown } from '../utils/sessionSummaryExport';
import { buildCampaignBackupJson, restoreCampaignBackupJson } from '../utils/campaignBackup';
import { loadSpellSlotsState } from '../utils/spellSlots';
import { applyRestToCampaignState, formatCombatRollLogMessage } from '../utils/liveDiceAndRest';
import { safeLocalStorageGet } from '../utils/safeStorage';
import type { LiveCombatLogEntry } from './LiveCombatLogPanel';
import type { PartyResponseDto, EncounterResponseDto } from '../types/partyEncounter';
import type {
  PartyRole,
  LiveCombatDmProjectionDto,
  LiveCombatPlayerProjectionDto,
  InitializeLiveCombatantRequest,
  CombatRollBroadcastDto,
  PartyRestType,
} from '../types/liveCombat';

export interface LiveSessionModalProps {
  isOpen: boolean;
  onClose: () => void;
  parties: PartyResponseDto[];
  activePartyId?: string;
  activeEncounter?: EncounterResponseDto | null;
  currentUserId?: string | null;
  initialRole?: PartyRole;
  onPartyChange?: (partyId: string) => void;
}

/**
 * Modal orquestador del "Modo Partida" (Live Session).
 * Conecta al LiveCombatHub vía SignalR según el rol del usuario,
 * gestiona las pestañas de Tracker de Iniciativa y Notas de Sesión (DM-only).
 */
export const LiveSessionModal: React.FC<LiveSessionModalProps> = ({
  isOpen,
  onClose,
  parties,
  activePartyId,
  activeEncounter,
  currentUserId,
  initialRole,
  onPartyChange,
}) => {
  const { t } = useTranslation();
  const { showToast } = useToast();

  const effectiveParties = parties;

  const [selectedPartyId, setSelectedPartyId] = useState<string>(
    activePartyId || (effectiveParties.length > 0 ? effectiveParties[0].id : 'quick-session')
  );
  const [activeTab, setActiveTab] = useState<'tracker' | 'sheet' | 'journal' | 'notes' | 'stash'>('tracker');
  const [role, setRole] = useState<PartyRole>(initialRole || 'DungeonMaster');
  const [combatState, setCombatState] = useState<
    LiveCombatDmProjectionDto | LiveCombatPlayerProjectionDto | null
  >(null);
  const [recentRolls, setRecentRolls] = useState<CombatRollBroadcastDto[]>([]);
  const [journalRefreshVersion, setJournalRefreshVersion] = useState<number>(0);
  const [connectionState, setConnectionState] = useState<SignalRConnectionState>('offline-local');
  const [copyFeedback, setCopyFeedback] = useState<boolean>(false);
  const [backupFeedback, setBackupFeedback] = useState<{ type: 'success' | 'error'; message: string } | null>(null);
  const [backupRefreshVersion, setBackupRefreshVersion] = useState<number>(0);
  const [isFullscreen, setIsFullscreen] = useState<boolean>(false);
  const modalDialogRef = useRef<HTMLDivElement | null>(null);
  const backupFileInputRef = useRef<HTMLInputElement | null>(null);
  const copyFeedbackTimerRef = useRef<number | null>(null);
  const backupFeedbackTimerRef = useRef<number | null>(null);

  useEffect(() => {
    const handleFullscreenChange = () => {
      if (typeof document !== 'undefined' && !document.fullscreenElement) {
        setIsFullscreen(false);
      }
    };
    if (typeof document !== 'undefined') {
      document.addEventListener('fullscreenchange', handleFullscreenChange);
    }
    return () => {
      if (typeof document !== 'undefined') {
        document.removeEventListener('fullscreenchange', handleFullscreenChange);
      }
    };
  }, []);

  useEffect(() => {
    if (!isOpen && isFullscreen) {
      setIsFullscreen(false);
      if (typeof document !== 'undefined' && document.fullscreenElement && typeof document.exitFullscreen === 'function') {
        void document.exitFullscreen().catch(() => {
          // El navegador puede haber salido de pantalla completa previamente
        });
      }
    }
  }, [isOpen, isFullscreen]);

  const handleToggleFullscreen = async () => {
    const next = !isFullscreen;
    setIsFullscreen(next);
    try {
      if (next) {
        const target = modalDialogRef.current ?? document.documentElement;
        if (target && typeof target.requestFullscreen === 'function' && !document.fullscreenElement) {
          await target.requestFullscreen();
        }
      } else if (typeof document !== 'undefined' && document.fullscreenElement && typeof document.exitFullscreen === 'function') {
        await document.exitFullscreen();
      }
    } catch {
      // Degradación controlada: el modo CSS full-viewport sigue activo aunque la Fullscreen API nativa no esté disponible
    }
  };

  useEffect(() => {
    return () => {
      if (copyFeedbackTimerRef.current !== null) {
        window.clearTimeout(copyFeedbackTimerRef.current);
      }
      if (backupFeedbackTimerRef.current !== null) {
        window.clearTimeout(backupFeedbackTimerRef.current);
      }
    };
  }, []);

  const isQuickMode = selectedPartyId === 'quick-session';
  const currentParty = isQuickMode
    ? {
        id: 'quick-session',
        name: t('liveCombat.quickSessionOption', 'Sin Party (Modo Rápido)'),
        ownerUserId: currentUserId || 'dm',
        createdAt: '1970-01-01T00:00:00.000Z',
        members: [],
      }
    : effectiveParties.find((p) => p.id === selectedPartyId);

  useEffect(() => {
    if (isQuickMode && (activeTab === 'stash' || activeTab === 'journal')) {
      setActiveTab('tracker');
    }
  }, [isQuickMode, activeTab]);

  const prevActivePartyIdRef = useRef(activePartyId);
  const prevIsOpenRef = useRef(isOpen);

  useEffect(() => {
    if (isOpen && !prevIsOpenRef.current) {
      // Al abrir el modal por primera vez, inicializar con activePartyId o primera party disponible
      setSelectedPartyId(activePartyId || effectiveParties[0]?.id || 'quick-session');
    } else if (activePartyId && activePartyId !== prevActivePartyIdRef.current) {
      // Si el componente padre actualiza explícitamente activePartyId, sincronizarlo
      setSelectedPartyId(activePartyId);
    } else if (
      selectedPartyId !== 'quick-session' &&
      effectiveParties.length > 0 &&
      (!selectedPartyId || !effectiveParties.some((p) => p.id === selectedPartyId))
    ) {
      setSelectedPartyId(effectiveParties[0].id);
    }
    prevIsOpenRef.current = isOpen;
    prevActivePartyIdRef.current = activePartyId;
  }, [isOpen, activePartyId, effectiveParties, selectedPartyId]);

  const resolvedUserId = currentUserId || (() => {
    try {
      const authStr = safeLocalStorageGet('sparnarok_auth');
      return authStr ? JSON.parse(authStr).id : null;
    } catch (err) {
      console.warn('[LiveSessionModal] Corrupt sparnarok_auth in storage:', err);
      return null;
    }
  })();

  // Determinar rol por defecto basado en la autoría de la Party seleccionada
  useEffect(() => {
    if (initialRole) {
      setRole(initialRole);
      return;
    }
    if (selectedPartyId === 'quick-session') {
      setRole('DungeonMaster');
      return;
    }
    const currentParty = effectiveParties.find((p) => p.id === selectedPartyId);
    if (currentParty && resolvedUserId && currentParty.ownerUserId === resolvedUserId) {
      setRole('DungeonMaster');
    } else if (currentParty && resolvedUserId && currentParty.ownerUserId !== resolvedUserId) {
      setRole('Player');
    }
  }, [selectedPartyId, effectiveParties, resolvedUserId, initialRole]);

  // Sincronización SignalR con teardown explícito antes de reconectar a nueva Party
  useEffect(() => {
    let isCancelled = false;

    // Resetear inmediatamente el estado del tracker al cambiar de Party o cerrar
    setCombatState(null);
    setRecentRolls([]);

    const appendExternalLog = (
      targetPartyId: string,
      type: 'info' | 'heal',
      message: string
    ) => {
      try {
        const key = `sparnarok_combat_log_${targetPartyId || 'quick-session'}`;
        const raw = window.sessionStorage.getItem(key);
        const existing: LiveCombatLogEntry[] = raw ? JSON.parse(raw) : [];
        const now = new Date();
        const timestamp = `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}:${String(now.getSeconds()).padStart(2, '0')}`;
        const next: LiveCombatLogEntry[] = [
          {
            id: `ext-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`,
            timestamp,
            round: 0,
            type,
            message,
          },
          ...existing.slice(0, 99),
        ];
        window.sessionStorage.setItem(key, JSON.stringify(next));
        window.dispatchEvent(
          new CustomEvent('sparnarok_combat_log_updated', { detail: { partyId: targetPartyId } })
        );
      } catch {
        // Ignorar errores de cuota de sessionStorage
      }
    };

    const initConnection = async () => {
      // Detener limpiamente conexión previa antes de conectar al nuevo PartyId
      await liveCombatHubService.stopConnection();

      if (isCancelled || !isOpen || !selectedPartyId) return;

      await liveCombatHubService.startConnection(selectedPartyId, role, {
        onCombatStateUpdated: (state) => {
          if (!isCancelled) {
            setCombatState(state);
          }
        },
        onCombatRoll: (roll) => {
          if (isCancelled) return;
          setRecentRolls((prev) => [roll, ...prev.filter((r) => r.id !== roll.id)].slice(0, 25));
          const msg = formatCombatRollLogMessage(roll);
          appendExternalLog(selectedPartyId, 'info', msg);
          if (roll.isCriticalSuccess) {
            showToast({ type: 'success', message: msg });
          } else if (roll.isCriticalFailure) {
            showToast({ type: 'warning', message: msg });
          }
        },
        onPartyRestExecuted: (rest) => {
          if (isCancelled) return;
          const restType: PartyRestType = rest.restType === 'Long' ? 'Long' : 'Short';
          const effectiveId = selectedPartyId || 'quick-session';
          const partyForSlots = effectiveParties.find((p) => p.id === selectedPartyId);
          const charKeys = (partyForSlots?.members ?? []).map(
            (pc) => `${effectiveId}_char_${pc.id}`
          );
          applyRestToCampaignState(effectiveId, restType, charKeys);
          setBackupRefreshVersion((v) => v + 1);
          const summaryMsg =
            restType === 'Long'
              ? t('liveSheet.longRestLogMessage', {
                  count: rest.restoredCombatantNames.length,
                  defaultValue: `🌙 Descanso Largo completado (+8h reloj, ranuras de conjuro restauradas, ${rest.restoredCombatantNames.length} PJ recuperados).`,
                })
              : t('liveSheet.shortRestLogMessage', {
                  count: rest.restoredCombatantNames.length,
                  defaultValue: `⛺ Descanso Corto completado (+1h reloj, Pact Magic restaurado).`,
                });
          appendExternalLog(effectiveId, 'heal', summaryMsg);
          showToast({ type: 'success', message: summaryMsg });
        },
        onJournalReveal: (reveal) => {
          if (isCancelled) return;
          setJournalRefreshVersion((v) => v + 1);
          const revealMsg = t('campaignJournal.revealedLiveToast', {
            title: reveal.title,
            defaultValue: `📖 Nuevo registro revelado en el Diario: ${reveal.title}`,
          });
          appendExternalLog(selectedPartyId, 'info', revealMsg);
          showToast({ type: 'info', message: revealMsg });
        },
        onConnectionStateChange: (nextState) => {
          if (!isCancelled) {
            setConnectionState(nextState);
          }
        },
      });
    };

    if (isOpen && selectedPartyId) {
      initConnection();
    } else {
      liveCombatHubService.stopConnection();
    }

    return () => {
      isCancelled = true;
      // Invocación explícita de hubConnection.stop() en la función de limpieza
      if (typeof liveCombatHubService.getHubConnection === 'function') {
        const hubConn = liveCombatHubService.getHubConnection();
        if (hubConn && typeof hubConn.stop === 'function') {
          hubConn.stop().catch(() => {});
        }
      }
      if (typeof liveCombatHubService.stopConnection === 'function') {
        liveCombatHubService.stopConnection().catch?.(() => {});
      }
    };
  }, [isOpen, selectedPartyId, role]);

  const handleInitializeCombat = async () => {
    try {
      if (selectedPartyId === 'quick-session') {
        await liveCombatHubService.initializeCombat('quick-session', {
          partyName: 'Partida Rápida',
          combatants: [],
        });
        return;
      }

      const party = effectiveParties.find((p) => p.id === selectedPartyId);
      if (!party) return;

      const combatants: InitializeLiveCombatantRequest[] = [];

      // Añadir Monstruos del Encuentro si existe (los jugadores no se agregan automáticamente para permitir el Lobby y división de party)
      if (activeEncounter && activeEncounter.creatures) {
        for (const monster of activeEncounter.creatures) {
          combatants.push({
            id: monster.id,
            name: monster.name,
            maxHp: monster.hitPoints.max,
            armorClass: monster.effectiveArmorClass || monster.armorClass.base,
            isPlayerCharacter: false,
            isVisibleToPlayers: false, // Inician ocultos por defecto para emboscada/anti-metagaming
          });
        }
      }

      await liveCombatHubService.initializeCombat(selectedPartyId, {
        partyName: party.name,
        combatants,
      });
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message:
          err instanceof Error
            ? err.message
            : t('errors.actionFailed', 'No se pudo completar la operación.'),
      });
    }
  };

  const handleManualReconnect = async () => {
    setConnectionState('reconnecting');
    try {
      if (typeof liveCombatHubService.reconnect === 'function') {
        await liveCombatHubService.reconnect();
      }
    } catch (err: unknown) {
      setConnectionState('disconnected');
      showToast({
        type: 'error',
        message:
          err instanceof Error
            ? err.message
            : t('errors.networkError', 'Error de red al comunicarse con el servidor.'),
      });
    }
  };

  const connectionStatusLabel =
    connectionState === 'connected'
      ? `⚡ ${t('signalr.status.connected', 'En vivo')}`
      : connectionState === 'reconnecting'
      ? `⏳ ${t('signalr.status.reconnecting', 'Reconectando...')}`
      : connectionState === 'disconnected'
      ? `🔴 ${t('signalr.status.disconnected', 'Desconectado')}`
      : `🟡 ${t('signalr.status.offlineLocal', 'Modo Local Offline')}`;

  if (!isOpen) return null;

  const currentMemberInGameName = !isQuickMode
    ? currentParty?.partyMembers?.find((m) => m.userId === resolvedUserId)?.inGameName?.trim()
    : undefined;

  const assignedUserCharacters = !isQuickMode
    ? (currentParty?.members ?? []).filter(
        (m) =>
          m.isPlayerCharacter &&
          (!resolvedUserId || !m.ownerUserId || m.ownerUserId === resolvedUserId)
      )
    : [];

  const characterBadgeLabel =
    assignedUserCharacters.length > 1
      ? t('liveCombat.charactersBadge', {
          names: assignedUserCharacters.map((c) => c.name).join(', '),
          defaultValue: `Personajes: ${assignedUserCharacters.map((c) => c.name).join(', ')}`,
        })
      : assignedUserCharacters.length === 1
      ? t('liveCombat.characterBadge', {
          name: assignedUserCharacters[0].name,
          defaultValue: `Personaje: ${assignedUserCharacters[0].name}`,
        })
      : currentMemberInGameName
      ? t('liveCombat.characterBadge', {
          name: currentMemberInGameName,
          defaultValue: `Personaje: ${currentMemberInGameName}`,
        })
      : null;

  return (
    <div
      className={`modal-backdrop live-session-modal-backdrop${isFullscreen ? ' is-fullscreen' : ''}`}
      id="live-session-modal-backdrop"
    >
      <div
        ref={modalDialogRef}
        className={`modal-content live-session-modal-dialog${isFullscreen ? ' is-fullscreen' : ''}`}
        data-fullscreen={isFullscreen ? 'true' : 'false'}
        role="dialog"
        aria-modal="true"
      >
        <button
          type="button"
          id="close-live-session-modal-btn"
          className="modal-close-btn"
          onClick={onClose}
          aria-label={t('common.close', 'Cerrar')}
        >
          ✕
        </button>

        {/* Cabecera del Modal */}
        <div className="modal-header live-session-modal-header">
          <div className="modal-header-left">
            <span className="modal-icon">🎲</span>
            <div className="modal-header-text">
              <h2 className="modal-title">{t('liveCombat.modalTitle', 'Modo Partida en Vivo')}</h2>
              <div className="role-and-sync-info">
                <span className={`role-badge role-${role.toLowerCase()}`} id="user-party-role-badge">
                  {role === 'DungeonMaster'
                    ? `👑 ${t('liveCombat.roleDm', 'Dungeon Master')}`
                    : `🛡️ ${t('liveCombat.rolePlayer', 'Jugador')}`}
                </span>
                {characterBadgeLabel && (
                  <span
                    className="character-name-badge"
                    id="user-party-character-badge"
                    data-testid="user-party-character-badge"
                  >
                    🎭 {characterBadgeLabel}
                  </span>
                )}
                <span className="signalr-status-group">
                  <span
                    id="live-signalr-status-badge"
                    data-testid="live-signalr-status-badge"
                    data-connection-state={connectionState}
                    className={`signalr-status-pill status-${connectionState}`}
                  >
                    {connectionStatusLabel}
                  </span>
                  {(connectionState === 'disconnected' || connectionState === 'offline-local') && (
                    <button
                      type="button"
                      id="live-signalr-reconnect-btn"
                      className="btn btn-outline btn-xs"
                      onClick={handleManualReconnect}
                    >
                      🔄 {t('signalr.reconnectBtn', 'Reconectar')}
                    </button>
                  )}
                </span>
              </div>
            </div>
          </div>

          <div className="modal-header-right">
            {/* Selector de Party con opción Modo Rápido */}
            <div className="party-select-wrapper">
              <label htmlFor="live-session-party-select">
                {t('liveCombat.selectParty', 'Party:')}
              </label>
              <select
                id="live-session-party-select"
                className="form-select form-select-sm"
                value={selectedPartyId}
                onChange={(e) => {
                  const val = e.target.value;
                  if (val !== selectedPartyId) {
                    setCombatState(null);
                    setSelectedPartyId(val);
                    onPartyChange?.(val);
                    if (val === 'quick-session') {
                      setRole('DungeonMaster');
                    }
                  }
                }}
              >
                <option value="quick-session">
                  {t('liveCombat.quickSessionOption', '⚡ Sin Party (Modo Rápido)')}
                </option>
                {effectiveParties.map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.name}
                  </option>
                ))}
              </select>
            </div>

            {/* Selector de Rol manual para pruebas / asimetría (solo en desarrollo) */}
            {import.meta.env.DEV && (
              <div className="role-switcher-wrapper">
                <button
                  type="button"
                  id="toggle-role-test-btn"
                  className="btn btn-outline btn-xs"
                  onClick={() => setRole((r) => (r === 'DungeonMaster' ? 'Player' : 'DungeonMaster'))}
                  title="Cambiar vista para pruebas"
                >
                  🔄 {role === 'DungeonMaster' ? 'Vista Jugador' : 'Vista DM'}
                </button>
              </div>
            )}

            {currentParty?.inviteToken && (
              <button
                type="button"
                id="copy-invite-link-btn"
                className="btn btn-outline btn-xs"
                onClick={async () => {
                  const url = `${window.location.origin}${window.location.pathname}?inviteToken=${currentParty.inviteToken}`;
                  if (!navigator.clipboard?.writeText) {
                    showToast({
                      type: 'error',
                      message: t('errors.clipboardCopyFailed', 'No se pudo copiar al portapapeles. Copiá el enlace manualmente.'),
                    });
                    return;
                  }
                  try {
                    await navigator.clipboard.writeText(url);
                    setCopyFeedback(true);
                    if (copyFeedbackTimerRef.current !== null) {
                      window.clearTimeout(copyFeedbackTimerRef.current);
                    }
                    copyFeedbackTimerRef.current = window.setTimeout(() => {
                      setCopyFeedback(false);
                      copyFeedbackTimerRef.current = null;
                    }, 3000);
                  } catch {
                    showToast({
                      type: 'error',
                      message: t('errors.clipboardCopyFailed', 'No se pudo copiar al portapapeles. Copiá el enlace manualmente.'),
                    });
                  }
                }}
                title={`Copiar enlace con token: ${currentParty.inviteToken}`}
              >
                {copyFeedback ? '✓ Enlace Copiado' : '🔗 Invitar Jugadores'}
              </button>
            )}

            <button
              type="button"
              id="export-session-summary-btn"
              className="btn btn-outline btn-xs"
              onClick={() => {
                const effectivePartyId = selectedPartyId || 'quick-session';
                let combatLog: LiveCombatLogEntry[] = [];
                try {
                  const rawLog = window.sessionStorage.getItem(`sparnarok_combat_log_${effectivePartyId}`);
                  if (rawLog) combatLog = JSON.parse(rawLog) as LiveCombatLogEntry[];
                } catch {
                  combatLog = [];
                }
                const spellSlots = loadSpellSlotsState(effectivePartyId);
                const partyName = currentParty?.name || 'Party';
                const md = formatSessionSummaryMarkdown({
                  partyName,
                  role,
                  exportedAtIso: new Date().toISOString(),
                  combatState,
                  combatLog,
                  spellSlots,
                });
                const blob = new Blob([md], { type: 'text/markdown;charset=utf-8' });
                const url = URL.createObjectURL(blob);
                const a = document.createElement('a');
                a.href = url;
                a.download = `sparnarok-session-${partyName.toLowerCase().replace(/[^a-z0-9]+/g, '-')}.md`;
                a.click();
                URL.revokeObjectURL(url);
              }}
              title={t('liveCombat.exportSessionSummaryTooltip', 'Exportar resumen de la sesión en Markdown')}
            >
              📄 {t('liveCombat.exportSessionSummaryBtn', 'Resumen .md')}
            </button>

            <button
              type="button"
              id="export-campaign-backup-btn"
              className="btn btn-outline btn-xs"
              onClick={() => {
                const effectivePartyId = selectedPartyId || 'quick-session';
                const partyName = currentParty?.name || 'Party';
                const json = buildCampaignBackupJson(effectivePartyId, partyName);
                const blob = new Blob([json], { type: 'application/json;charset=utf-8' });
                const url = URL.createObjectURL(blob);
                const a = document.createElement('a');
                a.href = url;
                a.download = `sparnarok-backup-${partyName.toLowerCase().replace(/[^a-z0-9]+/g, '-')}.json`;
                a.click();
                URL.revokeObjectURL(url);
              }}
              title={t('liveCombat.exportCampaignBackupTooltip', 'Exportar respaldo JSON completo de la campaña')}
            >
              💾 {t('liveCombat.exportCampaignBackupBtn', 'Respaldo .json')}
            </button>

            <input
              ref={backupFileInputRef}
              id="import-campaign-backup-input"
              type="file"
              accept=".json,application/json"
              style={{ display: 'none' }}
              onChange={async (e) => {
                const file = e.target.files?.[0];
                e.target.value = '';
                if (!file) return;
                try {
                  const text = await file.text();
                  const effectivePartyId = selectedPartyId || 'quick-session';
                  const res = restoreCampaignBackupJson(effectivePartyId, text);
                  if (res.error) {
                    setBackupFeedback({ type: 'error', message: res.error });
                    return;
                  }
                  setBackupRefreshVersion((v) => v + 1);
                  setBackupFeedback({
                    type: 'success',
                    message: t('liveCombat.importCampaignBackupSuccess', {
                      count: res.restoredSections.length,
                      defaultValue: 'Respaldo restaurado ({{count}} secciones actualizadas).',
                    }),
                  });
                  if (backupFeedbackTimerRef.current !== null) {
                    window.clearTimeout(backupFeedbackTimerRef.current);
                  }
                  backupFeedbackTimerRef.current = window.setTimeout(() => {
                    setBackupFeedback(null);
                    backupFeedbackTimerRef.current = null;
                  }, 5000);
                } catch {
                  setBackupFeedback({
                    type: 'error',
                    message: t('liveCombat.importCampaignBackupError', 'Error al leer el archivo de respaldo JSON.'),
                  });
                }
              }}
            />
            <button
              type="button"
              id="import-campaign-backup-btn"
              className="btn btn-outline btn-xs"
              onClick={() => backupFileInputRef.current?.click()}
              title={t('liveCombat.importCampaignBackupTooltip', 'Restaurar respaldo JSON de la campaña')}
            >
              ⬆ {t('liveCombat.importCampaignBackupBtn', 'Restaurar .json')}
            </button>

            <button
              type="button"
              id="toggle-live-fullscreen-btn"
              className="btn btn-outline btn-xs"
              onClick={() => void handleToggleFullscreen()}
              aria-pressed={isFullscreen}
              title={
                isFullscreen
                  ? t('liveCombat.exitFullscreen', 'Salir de pantalla completa')
                  : t('liveCombat.enterFullscreen', 'Pantalla completa')
              }
            >
              {isFullscreen
                ? `🗗 ${t('liveCombat.exitFullscreen', 'Salir')}`
                : `⛶ ${t('liveCombat.enterFullscreen', 'Pantalla completa')}`}
            </button>
          </div>
        </div>

        {/* Barra de Pestañas: Siempre visible para todos los roles (RLS a nivel de nota) */}
        <div className="modal-tabs-bar" role="tablist">
          <button
            type="button"
            id="tab-live-combat"
            role="tab"
            aria-selected={activeTab === 'tracker'}
            className={`modal-tab-btn ${activeTab === 'tracker' ? 'active' : ''}`}
            onClick={() => setActiveTab('tracker')}
          >
            {t('liveCombat.trackerTab', '⚔️ Tracker de Iniciativa')}
          </button>

          <button
            type="button"
            id="tab-live-sheet"
            role="tab"
            aria-selected={activeTab === 'sheet'}
            className={`modal-tab-btn ${activeTab === 'sheet' ? 'active' : ''}`}
            onClick={() => setActiveTab('sheet')}
          >
            {t('liveSheet.tabLabel', '🧙 Mi Ficha / Descanso')}
          </button>

          {!isQuickMode && (
            <button
              type="button"
              id="tab-campaign-journal"
              role="tab"
              aria-selected={activeTab === 'journal'}
              className={`modal-tab-btn ${activeTab === 'journal' ? 'active' : ''}`}
              onClick={() => setActiveTab('journal')}
            >
              {t('campaignJournal.tabLabel', '📖 Diario de Campaña')}
            </button>
          )}

          <button
            type="button"
            id="tab-session-notes"
            role="tab"
            aria-selected={activeTab === 'notes'}
            className={`modal-tab-btn ${activeTab === 'notes' ? 'active' : ''}`}
            onClick={() => setActiveTab('notes')}
          >
            {t('liveCombat.notesTab', '📜 Mis Notas Privadas')}
          </button>

          {!isQuickMode && (
            <button
              type="button"
              id="tab-session-stash"
              role="tab"
              aria-selected={activeTab === 'stash'}
              className={`modal-tab-btn ${activeTab === 'stash' ? 'active' : ''}`}
              onClick={() => setActiveTab('stash')}
            >
              {t('liveCombat.stashTab', '🪙 Botín de Grupo')}
            </button>
          )}
        </div>

        {/* Cuerpo del Modal */}
        <div className="modal-body live-session-modal-body">
          {backupFeedback && (
            <div
              id="campaign-backup-feedback"
              role="status"
              style={{
                marginBottom: '0.75rem',
                padding: '0.5rem 0.75rem',
                borderRadius: '8px',
                fontSize: '0.84rem',
                fontWeight: 600,
                background:
                  backupFeedback.type === 'error'
                    ? 'rgba(239, 68, 68, 0.18)'
                    : 'rgba(34, 197, 94, 0.18)',
                border:
                  backupFeedback.type === 'error'
                    ? '1px solid rgba(248, 113, 113, 0.5)'
                    : '1px solid rgba(74, 222, 128, 0.5)',
                color: backupFeedback.type === 'error' ? '#fecaca' : '#bbf7d0',
              }}
            >
              {backupFeedback.type === 'error' ? '⚠️ ' : '✓ '}
              {backupFeedback.message}
            </div>
          )}
          {!selectedPartyId ? (
            <div className="empty-party-alert">
              <p>{t('liveCombat.noPartySelected', 'Selecciona una Party para comenzar.')}</p>
            </div>
          ) : activeTab === 'tracker' ? (
            <div className="tracker-tab-content">
              {role === 'DungeonMaster' && (!combatState || combatState.status === 'NotStarted') && (
                <div className="init-combat-bar">
                  <button
                    type="button"
                    id="init-live-combat-btn"
                    className="btn btn-primary btn-sm primary-gold"
                    onClick={handleInitializeCombat}
                  >
                    ⚔️ {selectedPartyId === 'quick-session'
                      ? '⚡ Inicializar Combate Rápido'
                      : t('liveCombat.loadEncounterBtn', 'Inicializar Combate con la Party')}
                  </button>
                </div>
              )}
              <AppErrorBoundary sectionName="LiveCombatTracker">
                <LiveCombatTracker
                  key={`${selectedPartyId}-${backupRefreshVersion}`}
                  partyId={selectedPartyId}
                  party={currentParty}
                  role={role}
                  combatState={combatState}
                  currentUserId={resolvedUserId}
                />
              </AppErrorBoundary>
            </div>
          ) : activeTab === 'sheet' ? (
            <div className="sheet-tab-content">
              <AppErrorBoundary sectionName="LiveCharacterSheet">
                <LiveCharacterSheetPanel
                  key={`sheet-${selectedPartyId}-${backupRefreshVersion}`}
                  partyId={selectedPartyId}
                  role={role}
                  characters={
                    role === 'DungeonMaster'
                      ? (currentParty?.members ?? []).filter((m) => m.isPlayerCharacter)
                      : assignedUserCharacters
                  }
                  combatState={combatState}
                  recentRolls={recentRolls}
                  onExecuteRest={async (restType, shortRestHealingByCombatantId) => {
                    await liveCombatHubService.executePartyRest(selectedPartyId, {
                      restType,
                      shortRestHealingByCombatantId,
                    });
                  }}
                />
              </AppErrorBoundary>
            </div>
          ) : activeTab === 'journal' ? (
            <div className="journal-tab-content" id="pane-campaign-journal">
              <AppErrorBoundary sectionName="CampaignJournal">
                <CampaignJournalPanel
                  partyId={selectedPartyId}
                  role={role}
                  currentUserId={resolvedUserId}
                  refreshVersion={journalRefreshVersion}
                />
              </AppErrorBoundary>
            </div>
          ) : activeTab === 'notes' ? (
            <div className="notes-tab-content">
              <SessionNotesEditor partyId={selectedPartyId} />
            </div>
          ) : (
            <div className="stash-tab-content" id="pane-session-stash">
              <PartyStashModal
                isOpen={true}
                isEmbedded={true}
                parties={effectiveParties}
                partyId={selectedPartyId}
                partyName={currentParty?.name || 'Party'}
                role={role}
                onClose={() => setActiveTab('tracker')}
              />
            </div>
          )}
        </div>
      </div>
    </div>
  );
};
