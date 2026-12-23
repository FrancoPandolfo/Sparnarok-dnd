import { HubConnection, HubConnectionBuilder, LogLevel, HubConnectionState } from '@microsoft/signalr';
import { apiClient, BASE_URL } from './apiClient';
import { isServerHubException } from '../utils/errorMessages';
import { safeLocalStorageSet } from '../utils/safeStorage';
import { rollDiceFormulaLocally } from '../utils/liveDiceAndRest';
import type {
  LiveCombatDmProjectionDto,
  LiveCombatPlayerProjectionDto,
  LiveCombatantDmDto,
  LiveCombatantPlayerDto,
  InitializeLiveCombatRequest,
  PartyRole,
  LiveCombatStatus,
  AddQuickCombatantRequest,
  SortMode,
  BroadcastCharacterRollRequest,
  CombatRollBroadcastDto,
  ExecutePartyRestRequest,
  PartyRestExecutedDto,
  RollAdvantageMode,
} from '../types/liveCombat';
import type { JournalRevealNotificationDto } from '../types/campaignJournal';

export type SignalRConnectionState =
  | 'connected'
  | 'reconnecting'
  | 'disconnected'
  | 'offline-local';

export interface EncounterStartedNotificationDto {
  partyId: string;
  partyName: string;
  startedAt: string;
}

/**
 * Callbacks para eventos emitidos en tiempo real por LiveCombatHub.
 */
export interface LiveCombatHubCallbacks {
  onCombatStateUpdated?: (
    state: LiveCombatDmProjectionDto | LiveCombatPlayerProjectionDto
  ) => void;
  onEncounterStarted?: (encounter: EncounterStartedNotificationDto) => void;
  onCombatRoll?: (roll: CombatRollBroadcastDto) => void;
  onPartyRestExecuted?: (rest: PartyRestExecutedDto) => void;
  onJournalReveal?: (reveal: JournalRevealNotificationDto) => void;
  onConnectionStateChange?: (state: SignalRConnectionState) => void;
  onError?: (err: unknown) => void;
}

interface RawCombatant {
  id: string;
  name: string;
  initiative: number | null;
  maxHp: number;
  currentHp: number;
  armorClass: number;
  isPlayerCharacter: boolean;
  isVisibleToPlayers: boolean;
  assignedPlayerUserId?: string | null;
  conditions?: string | null;
}

interface RawCombatState {
  partyId: string;
  partyName: string;
  status: LiveCombatStatus;
  currentRound: number;
  currentTurnIndex: number;
  combatants: RawCombatant[];
}

/**
 * Servicio cliente de SignalR para la sincronización en vivo del combate táctico y tracker de iniciativa
 * con proyecciones asimétricas diferenciadas para Dungeon Master y Jugadores.
 * Incluye fallback de sincronización local entre pestañas (BroadcastChannel) si el backend está desconectado.
 */
class LiveCombatHubService {
  private connection: HubConnection | null = null;
  private currentPartyId: string | null = null;
  private currentRole: PartyRole = 'Player';
  private callbacks: LiveCombatHubCallbacks | null = null;
  private broadcastChannel: BroadcastChannel | null = null;
  private connectionGeneration = 0;
  private connectionState: SignalRConnectionState = 'disconnected';

  constructor() {
    if (typeof window !== 'undefined') {
      if ('BroadcastChannel' in window) {
        try {
          this.broadcastChannel = new BroadcastChannel('sparnarok_live_combat_channel');
          this.broadcastChannel.onmessage = (event) => {
            if (event.data?.type === 'EncounterStarted') {
              this.callbacks?.onEncounterStarted?.(event.data.encounter);
            } else if (event.data?.type === 'CombatRoll' && event.data?.partyId === this.currentPartyId) {
              this.callbacks?.onCombatRoll?.(event.data.roll);
            } else if (event.data?.type === 'PartyRestExecuted' && event.data?.partyId === this.currentPartyId) {
              this.callbacks?.onPartyRestExecuted?.(event.data.rest);
            } else if (event.data?.type === 'JournalReveal' && event.data?.partyId === this.currentPartyId) {
              this.callbacks?.onJournalReveal?.(event.data.reveal);
            } else if (event.data?.partyId === this.currentPartyId) {
              this.emitFallbackProjection();
            }
          };
        } catch {
          // Fallback no disponible
        }
      }

      window.addEventListener('sparnarok_combat_external_update', (e: Event) => {
        const customEvent = e as CustomEvent;
        if (customEvent.detail?.partyId === this.currentPartyId) {
          this.emitFallbackProjection();
        }
      });

      window.addEventListener('storage', (e: StorageEvent) => {
        if (e.key === 'sparnarok_encounter_started' && e.newValue) {
          try {
            const enc = JSON.parse(e.newValue);
            this.callbacks?.onEncounterStarted?.(enc);
          } catch {}
        } else if (e.key?.startsWith('sparnarok_combat_')) {
          this.emitFallbackProjection();
        }
      });
    }
  }

  getCurrentRole(): PartyRole {
    return this.currentRole;
  }

  getHubConnection(): HubConnection | null {
    return this.connection;
  }

  getConnectionState(): SignalRConnectionState {
    return this.connectionState;
  }

  private setConnectionState(next: SignalRConnectionState): void {
    this.connectionState = next;
    this.callbacks?.onConnectionStateChange?.(next);
  }

  private async invokeConnected(method: string, ...args: unknown[]): Promise<void> {
    if (!this.connection || this.connection.state !== HubConnectionState.Connected) {
      throw new Error('SignalR connection is not active.');
    }
    try {
      await this.connection.invoke(method, ...args);
    } catch (err) {
      this.callbacks?.onError?.(err);
      throw err;
    }
  }

  async reconnect(): Promise<void> {
    if (!this.currentPartyId || !this.callbacks) return;
    await this.startConnection(this.currentPartyId, this.currentRole, this.callbacks);
  }

  /**
   * Inicia o actualiza la conexión con el LiveCombatHub y se suscribe al grupo correspondiente.
   */
  async startConnection(
    partyId: string | null | undefined,
    role: PartyRole,
    callbacks: LiveCombatHubCallbacks
  ): Promise<void> {
    const resolvedPartyId = partyId || 'quick-session';
    const myGen = ++this.connectionGeneration;

    // Asegurar desconexión limpia previa si ya existía una conexión
    if (this.connection) {
      await this.stopConnection(false);
    }

    if (myGen !== this.connectionGeneration) {
      return;
    }

    this.callbacks = callbacks;
    this.currentRole = role;
    this.currentPartyId = resolvedPartyId;

    // Emitir inmediatamente la proyección local / caché para respuesta instantánea (cero latencia)
    this.emitFallbackProjection();

    const connection = new HubConnectionBuilder()
      .withUrl(`${BASE_URL}/hubs/live-combat`, {
        accessTokenFactory: () => apiClient.getAuthToken() ?? '',
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    connection.on(
      'CombatStateUpdated',
      (state: LiveCombatDmProjectionDto | LiveCombatPlayerProjectionDto) => {
        // Sincronizar caché local en vista DM para que acciones compuestas (Reset / Rest / F5) tengan el estado real del servidor
        if (this.currentRole === 'DungeonMaster' && state?.partyId && Array.isArray(state.combatants)) {
          const dmState = state as LiveCombatDmProjectionDto;
          this.saveRawState(state.partyId, {
            partyId: dmState.partyId,
            partyName: dmState.partyName,
            status: dmState.status,
            currentRound: dmState.currentRound,
            currentTurnIndex: dmState.currentTurnIndex,
            combatants: dmState.combatants.map((c, idx) => ({
              id: c.id,
              name: c.name,
              initiative: c.initiative,
              maxHp: c.maxHp,
              currentHp: c.currentHp,
              armorClass: c.armorClass,
              isPlayerCharacter: c.isPlayerCharacter,
              isVisibleToPlayers: c.isVisibleToPlayers,
              assignedPlayerUserId: c.assignedPlayerUserId ?? null,
              conditions: c.conditions ?? null,
              sortOrder: c.sortOrder ?? idx,
            })),
          });
        }
        this.callbacks?.onCombatStateUpdated?.(state);
      }
    );

    connection.on('EncounterStarted', (enc: EncounterStartedNotificationDto) => {
      this.callbacks?.onEncounterStarted?.(enc);
    });

    connection.on('ReceiveCombatRoll', (roll: CombatRollBroadcastDto) => {
      this.callbacks?.onCombatRoll?.(roll);
    });

    connection.on('PartyRestExecuted', (rest: PartyRestExecutedDto) => {
      this.callbacks?.onPartyRestExecuted?.(rest);
    });

    connection.on('ReceiveJournalReveal', (reveal: JournalRevealNotificationDto) => {
      this.callbacks?.onJournalReveal?.(reveal);
    });

    connection.onreconnecting(() => {
      if (myGen === this.connectionGeneration) {
        this.setConnectionState('reconnecting');
      }
    });

    connection.onreconnected(async () => {
      if (myGen !== this.connectionGeneration) return;
      if (this.currentPartyId) {
        try {
          await connection.invoke('JoinCombat', this.currentPartyId, this.currentRole);
          this.setConnectionState('connected');
        } catch (err) {
          console.error('[LiveCombatHub] Error al re-unirse tras reconexión:', err);
          this.setConnectionState('disconnected');
          this.callbacks?.onError?.(err);
        }
      }
    });

    connection.onclose(() => {
      if (myGen === this.connectionGeneration && this.connection === connection) {
        this.setConnectionState('disconnected');
      }
    });

    try {
      await connection.start();
      if (myGen !== this.connectionGeneration) {
        await connection.stop().catch(() => {});
        return;
      }
      await connection.invoke('JoinCombat', resolvedPartyId, role);
      if (myGen !== this.connectionGeneration) {
        await connection.invoke('LeaveCombat', resolvedPartyId).catch(() => {});
        await connection.stop().catch(() => {});
        return;
      }
      this.connection = connection;
      this.setConnectionState('connected');
    } catch {
      if (myGen !== this.connectionGeneration) {
        return;
      }
      // Si la conexión al backend no responde, se mantiene la proyección local activa
      this.setConnectionState('offline-local');
      this.emitFallbackProjection();
    }
  }

  /**
   * Abandona el canal de combate y cierra la conexión invocando hubConnection.stop().
   */
  async stopConnection(bumpGeneration = true): Promise<void> {
    if (bumpGeneration) {
      this.connectionGeneration++;
    }
    const partyToLeave = this.currentPartyId;
    const conn = this.connection;
    this.connection = null;
    this.currentPartyId = null;
    this.setConnectionState('disconnected');
    this.callbacks = null;

    if (conn) {
      if (partyToLeave && conn.state === HubConnectionState.Connected) {
        try {
          await conn.invoke('LeaveCombat', partyToLeave);
        } catch {
          // no-op
        }
      }
      try {
        await conn.stop();
      } catch {
        // no-op
      }
    }
  }

  /**
   * Inicializa un combate con una lista de combatientes (DM).
   */
  async initializeCombat(
    partyId: string,
    request: InitializeLiveCombatRequest
  ): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('InitializeCombat', partyId, request);
      return;
    }

    // Fallback local
    const rawCombatants: RawCombatant[] = request.combatants.map((c) => ({
      id: c.id,
      name: c.name,
      initiative: c.initiative ?? null,
      maxHp: c.maxHp,
      currentHp: c.maxHp,
      armorClass: c.armorClass,
      isPlayerCharacter: c.isPlayerCharacter,
      isVisibleToPlayers: c.isVisibleToPlayers ?? true,
      assignedPlayerUserId: c.assignedPlayerUserId ?? null,
      conditions: null,
    }));

    const rawState: RawCombatState = {
      partyId,
      partyName: request.partyName,
      status: 'WaitingForInitiative',
      currentRound: 1,
      currentTurnIndex: 0,
      combatants: rawCombatants,
    };

    this.saveRawState(partyId, rawState);
    this.broadcastFallbackUpdate(partyId);
  }

  /**
   * Registra la iniciativa de un jugador (o limpia el valor si es null).
   */
  async submitInitiative(
    partyId: string,
    combatantId: string,
    initiative: number | null
  ): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('SubmitInitiative', partyId, combatantId, initiative);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state) return;

    const combatant = state.combatants.find((c) => c.id === combatantId);
    if (combatant) {
      combatant.initiative = initiative;
      this.saveRawState(partyId, state);
      this.broadcastFallbackUpdate(partyId);
    }
  }

  /**
   * Sobreescribe la iniciativa de cualquier combatiente (DM).
   */
  async overrideInitiative(
    partyId: string,
    combatantId: string,
    initiative: number | null
  ): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('OverrideInitiative', partyId, combatantId, initiative);
      return;
    }

    await this.submitInitiative(partyId, combatantId, initiative);
  }

  /**
   * Actualiza la iniciativa de un combatiente específico.
   * Si es llamado por un Jugador, solo puede actualizar la suya; si es el DM, cualquiera.
   */
  async updateCombatantInitiative(
    partyId: string,
    combatantId: string,
    newInitiative: number | null
  ): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('UpdateCombatantInitiative', partyId, combatantId, newInitiative);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state) return;

    const combatant = state.combatants.find((c) => c.id === combatantId);
    if (combatant) {
      combatant.initiative = newInitiative;
      this.saveRawState(partyId, state);
      this.broadcastFallbackUpdate(partyId);
    }
  }

  /**
   * Actualiza las condiciones, estado de concentración y death saves serializados de un combatiente.
   */
  async updateCombatantConditions(
    partyId: string,
    combatantId: string,
    conditions: string | null
  ): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      try {
        await this.invokeConnected('UpdateCombatantConditions', partyId, combatantId, conditions);
        return;
      } catch (err) {
        if (isServerHubException(err)) {
          throw err;
        }
        // Fallback local si el servidor aún no implementa UpdateCombatantConditions
      }
    }

    const state = this.getRawState(partyId);
    if (!state) return;

    const combatant = state.combatants.find((c) => c.id === combatantId);
    if (combatant) {
      combatant.conditions = conditions;
      this.saveRawState(partyId, state);
      this.broadcastFallbackUpdate(partyId);
    }
  }

  /**
   * Elimina un combatiente del encuentro activo y recalcula el orden posicional (exclusivo DM).
   */
  async removeCombatant(
    partyId: string,
    combatantId: string
  ): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('RemoveCombatant', partyId, combatantId);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state) return;

    const initialLen = state.combatants.length;
    state.combatants = state.combatants.filter((c) => c.id !== combatantId);
    if (state.combatants.length !== initialLen) {
      if (state.combatants.length === 0) {
        state.currentTurnIndex = 0;
        state.status = 'WaitingForInitiative';
      } else {
        state.currentTurnIndex = Math.min(state.currentTurnIndex, state.combatants.length - 1);
      }
      this.saveRawState(partyId, state);
      this.broadcastFallbackUpdate(partyId);
    }
  }

  /**
   * Auto-ordena los combatientes en la lista de iniciativa según el modo especificado (DM).
   */
  async autoSortInitiative(partyId: string, mode: SortMode): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('AutoSortInitiative', partyId, mode);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state || state.combatants.length === 0) return;

    if (mode === 'PushNullsToBottom') {
      const withInitiative = state.combatants
        .filter((c) => c.initiative !== null && c.initiative !== undefined)
        .sort((a, b) => (b.initiative ?? 0) - (a.initiative ?? 0));
      const withoutInitiative = state.combatants.filter(
        (c) => c.initiative === null || c.initiative === undefined
      );
      state.combatants = [...withInitiative, ...withoutInitiative];
    } else if (mode === 'KeepNullsInPlace') {
      const sortedNumerics = state.combatants
        .filter((c) => c.initiative !== null && c.initiative !== undefined)
        .sort((a, b) => (b.initiative ?? 0) - (a.initiative ?? 0));

      const result: RawCombatant[] = [];
      let numericIdx = 0;

      for (let i = 0; i < state.combatants.length; i++) {
        const current = state.combatants[i];
        if (current.initiative === null || current.initiative === undefined) {
          result.push(current);
        } else {
          result.push(sortedNumerics[numericIdx++]);
        }
      }
      state.combatants = result;
    }

    this.saveRawState(partyId, state);
    this.broadcastFallbackUpdate(partyId);
  }

  /**
   * Tira la iniciativa automáticamente para todos los monstruos (DM).
   */
  async autoRollMonsters(partyId: string): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('AutoRollMonsters', partyId);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state) return;

    for (const combatant of state.combatants) {
      if (!combatant.isPlayerCharacter) {
        combatant.initiative = Math.floor(Math.random() * 20) + 1;
      }
    }

    this.saveRawState(partyId, state);
    this.broadcastFallbackUpdate(partyId);
  }

  /**
   * Reordena un combatiente moviéndolo a una nueva posición en la lista (Drag & Drop en vivo).
   */
  async reorderCombatant(
    partyId: string,
    combatantId: string,
    newIndex: number
  ): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('ReorderCombatant', combatantId, newIndex);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state || state.combatants.length === 0) return;

    const oldIndex = state.combatants.findIndex((c) => c.id === combatantId);
    if (oldIndex === -1) return;

    const clampedIndex = Math.max(0, Math.min(newIndex, state.combatants.length - 1));
    const [moved] = state.combatants.splice(oldIndex, 1);
    state.combatants.splice(clampedIndex, 0, moved);

    this.saveRawState(partyId, state);
    this.broadcastFallbackUpdate(partyId);
  }

  /**
   * Añade un combatiente rápido en caliente directamente a la iniciativa activa (DM).
   */
  async addQuickCombatant(
    partyId: string,
    request: AddQuickCombatantRequest
  ): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('AddQuickCombatant', partyId, request);
      return;
    }

    let state = this.getRawState(partyId);
    if (!state) {
      state = {
        partyId,
        partyName: partyId === 'quick-session' ? 'Partida Rápida' : 'Combate en Vivo',
        status: 'WaitingForInitiative',
        currentRound: 1,
        currentTurnIndex: 0,
        combatants: [],
      };
    }

    const newCombatant: RawCombatant = {
      id: typeof crypto !== 'undefined' && crypto.randomUUID
        ? crypto.randomUUID()
        : `quick-${Date.now()}-${Math.random().toString(36).substring(2, 7)}`,
      name: request.name.trim(),
      initiative: request.initiative ?? null,
      maxHp: Math.max(1, request.maxHp),
      currentHp: Math.max(1, request.maxHp),
      armorClass: Math.max(0, request.armorClass),
      isPlayerCharacter: request.isPlayerCharacter ?? false,
      isVisibleToPlayers: request.isVisibleToPlayers ?? true,
      assignedPlayerUserId: null,
      conditions: null,
    };

    state.combatants.push(newCombatant);
    this.saveRawState(partyId, state);
    this.broadcastFallbackUpdate(partyId);
  }

  /**
   * Permite al Dungeon Master incorporar directamente a un miembro de la Party al combate activo
   * sin requerir confirmación previa ni invitación.
   */
  async forceAddPartyMemberToCombat(partyId: string, partyMemberUserId: string): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('ForceAddPartyMemberToCombat', partyId, partyMemberUserId);
      return;
    }

    // Fallback local: recuperar datos de la party y del miembro
    let memberName = 'Héroe';
    let hp = 20;
    let ac = 14;

    if (typeof window !== 'undefined') {
      try {
        const storedParties = window.localStorage.getItem('sparnarok_parties');
        if (storedParties) {
          const parties = JSON.parse(storedParties);
          const currentParty = parties.find((p: any) => p.id === partyId);
          if (currentParty) {
            const member = currentParty.partyMembers?.find(
              (m: any) => m.userId === partyMemberUserId || m.id === partyMemberUserId
            );
            if (member) {
              memberName = member.inGameName || memberName;
              const creature = currentParty.members?.find(
                (c: any) => c.name?.toLowerCase() === member.inGameName?.toLowerCase()
              );
              if (creature) {
                hp = creature.hitPoints?.max || hp;
                ac = creature.effectiveArmorClass || creature.armorClass?.base || ac;
              }
            }
          }
        }
      } catch {}
    }

    const raw = this.getRawState(partyId) || {
      partyId,
      partyName: 'Encuentro en Vivo',
      status: 'InProgress' as LiveCombatStatus,
      currentRound: 1,
      currentTurnIndex: 0,
      combatants: [],
    };

    const existingIdx = raw.combatants.findIndex(
      (c) => c.assignedPlayerUserId === partyMemberUserId || c.name.toLowerCase() === memberName.toLowerCase()
    );

    if (existingIdx < 0) {
      const newCombatant: RawCombatant = {
        id: `char-${Date.now()}`,
        name: memberName,
        initiative: null,
        maxHp: hp,
        currentHp: hp,
        armorClass: ac,
        isPlayerCharacter: true,
        isVisibleToPlayers: true,
        assignedPlayerUserId: partyMemberUserId,
        conditions: null,
      };
      raw.combatants.push(newCombatant);
      this.saveRawState(partyId, raw);
      this.broadcastFallbackUpdate(partyId);
    }
  }

  /**
   * Permite que un jugador se incorpore activamente a la lista de iniciativa (Lobby).
   */
  async joinEncounter(partyId: string, playerStats: LiveCombatantPlayerDto): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('JoinEncounter', partyId, playerStats);
      return;
    }

    // Fallback local
    const raw = this.getRawState(partyId) || {
      partyId,
      partyName: 'Encuentro en Vivo',
      status: 'InProgress' as LiveCombatStatus,
      currentRound: 1,
      currentTurnIndex: 0,
      combatants: [],
    };

    const newCombatant: RawCombatant = {
      id: playerStats.id || `char-${Date.now()}`,
      name: playerStats.name,
      initiative: playerStats.initiative ?? null,
      maxHp: playerStats.maxHp ?? 10,
      currentHp: playerStats.currentHp ?? playerStats.maxHp ?? 10,
      armorClass: 14,
      isPlayerCharacter: true,
      isVisibleToPlayers: true,
      assignedPlayerUserId: playerStats.assignedPlayerUserId ?? null,
      conditions: playerStats.conditions ?? null,
    };

    const existingIdx = raw.combatants.findIndex(
      (c) => c.id === newCombatant.id || (newCombatant.assignedPlayerUserId && c.assignedPlayerUserId === newCombatant.assignedPlayerUserId)
    );
    if (existingIdx >= 0) {
      raw.combatants[existingIdx] = { ...raw.combatants[existingIdx], ...newCombatant };
    } else {
      raw.combatants.push(newCombatant);
    }

    this.saveRawState(partyId, raw);
    this.broadcastFallbackUpdate(partyId);
  }

  /**
   * Inicia el combate formalmente respetando el orden posicional establecido (DM).
   */
  async startCombat(partyId: string): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('StartCombat', partyId);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state || state.combatants.length === 0) return;

    // Preservar el orden posicional establecido por el DM; la iniciativa numérica es opcional
    state.status = 'InProgress';
    state.currentRound = 1;
    state.currentTurnIndex = 0;

    this.saveRawState(partyId, state);
    this.broadcastFallbackUpdate(partyId);

    if (this.broadcastChannel) {
      try {
        this.broadcastChannel.postMessage({
          type: 'EncounterStarted',
          encounter: { partyId, partyName: state.partyName, startedAt: new Date().toISOString() },
        });
      } catch {}
    }
    if (typeof window !== 'undefined') {
      safeLocalStorageSet(
        'sparnarok_encounter_started',
        JSON.stringify({ partyId, partyName: state.partyName, startedAt: new Date().toISOString() })
      );
    }
  }

  /**
   * Pasa al siguiente turno (DM).
   */
  async nextTurn(partyId: string): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('NextTurn', partyId);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state || state.status !== 'InProgress' || state.combatants.length === 0) return;

    state.currentTurnIndex++;
    if (state.currentTurnIndex >= state.combatants.length) {
      state.currentTurnIndex = 0;
      state.currentRound++;
    }

    this.saveRawState(partyId, state);
    this.broadcastFallbackUpdate(partyId);
  }

  /**
   * Regresa al turno anterior (DM).
   */
  async previousTurn(partyId: string): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('PreviousTurn', partyId);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state || state.status !== 'InProgress' || state.combatants.length === 0) return;

    state.currentTurnIndex--;
    if (state.currentTurnIndex < 0) {
      state.currentTurnIndex = state.combatants.length - 1;
      state.currentRound = Math.max(1, state.currentRound - 1);
    }

    this.saveRawState(partyId, state);
    this.broadcastFallbackUpdate(partyId);
  }

  /**
   * Modifica los puntos de vida de un combatiente (DM).
   */
  async modifyHp(partyId: string, combatantId: string, deltaHp: number): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('ModifyHp', partyId, combatantId, deltaHp);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state) return;

    const combatant = state.combatants.find((c) => c.id === combatantId);
    if (combatant) {
      combatant.currentHp = Math.max(0, Math.min(combatant.maxHp, combatant.currentHp + deltaHp));
      this.saveRawState(partyId, state);
      this.broadcastFallbackUpdate(partyId);
    }
  }

  /**
   * Alterna la visibilidad de un combatiente ante los jugadores (DM).
   */
  async toggleVisibility(
    partyId: string,
    combatantId: string,
    isVisible: boolean
  ): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('ToggleVisibility', partyId, combatantId, isVisible);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state) return;

    const combatant = state.combatants.find((c) => c.id === combatantId);
    if (combatant) {
      combatant.isVisibleToPlayers = isVisible;
      this.saveRawState(partyId, state);
      this.broadcastFallbackUpdate(partyId);
    }
  }

  /**
   * Finaliza el combate activo (DM).
   */
  async endCombat(partyId: string): Promise<void> {
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('EndCombat', partyId);
      return;
    }

    const state = this.getRawState(partyId);
    if (!state) return;

    state.status = 'Ended';
    this.saveRawState(partyId, state);
    this.broadcastFallbackUpdate(partyId);
  }

  /**
   * Reinicia el encuentro actual: restaura HP al máximo, limpia condiciones y vuelve a Ronda 1 (DM).
   */
  async resetEncounter(partyId: string): Promise<void> {
    const state = this.getRawState(partyId);
    if (!state) return;

    state.status = 'WaitingForInitiative';
    state.currentRound = 1;
    state.currentTurnIndex = 0;
    state.combatants = state.combatants.map((c) => ({
      ...c,
      currentHp: c.maxHp,
      conditions: null,
    }));

    this.saveRawState(partyId, state);

    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      await this.invokeConnected('InitializeCombat', partyId, {
        partyName: state.partyName,
        combatants: state.combatants.map((c) => ({
          id: c.id,
          name: c.name,
          maxHp: c.maxHp,
          armorClass: c.armorClass,
          isPlayerCharacter: c.isPlayerCharacter,
          isVisibleToPlayers: c.isVisibleToPlayers,
          assignedPlayerUserId: c.assignedPlayerUserId ?? null,
          initiative: c.initiative,
        })),
      });
      return;
    }

    this.broadcastFallbackUpdate(partyId);
  }

  /**
   * Aplica un Descanso Corto (recupera 50% de HP máximo) o Descanso Largo (100% HP y limpia condiciones)
   * únicamente a los héroes de la Party (DM).
   */
  async applyPartyRest(partyId: string, restType: 'short' | 'long'): Promise<void> {
    const state = this.getRawState(partyId);
    if (!state) return;

    const isConnected = this.connection && this.connection.state === HubConnectionState.Connected;

    for (const c of state.combatants) {
      if (!c.isPlayerCharacter) continue;

      const healAmount =
        restType === 'long'
          ? Math.max(0, c.maxHp - c.currentHp)
          : Math.min(Math.max(0, c.maxHp - c.currentHp), Math.ceil(c.maxHp * 0.5));

      c.currentHp = Math.min(c.maxHp, c.currentHp + healAmount);
      if (restType === 'long') {
        c.conditions = null;
      }

      if (isConnected && this.connection) {
        if (healAmount > 0) {
          await this.invokeConnected('ModifyHp', partyId, c.id, healAmount);
        }
        if (restType === 'long') {
          try {
            await this.invokeConnected('UpdateCombatantConditions', partyId, c.id, null);
          } catch (err) {
            if (isServerHubException(err)) {
              throw err;
            }
          }
        }
      }
    }

    this.saveRawState(partyId, state);
    if (!isConnected) {
      this.broadcastFallbackUpdate(partyId);
    }
  }

  // --- Fallback & Proyección en Memoria / LocalStorage ---

  private getRawState(partyId: string): RawCombatState | null {
    if (typeof window === 'undefined') return null;
    try {
      const raw = window.localStorage.getItem(`sparnarok_combat_${partyId}`);
      return raw ? JSON.parse(raw) : null;
    } catch {
      return null;
    }
  }

  private saveRawState(partyId: string, state: RawCombatState): void {
    safeLocalStorageSet(`sparnarok_combat_${partyId}`, JSON.stringify(state));
  }

  private broadcastFallbackUpdate(partyId: string): void {
    this.emitFallbackProjection();
    if (this.broadcastChannel) {
      try {
        this.broadcastChannel.postMessage({ partyId });
      } catch {
        // no-op
      }
    }
    if (typeof window !== 'undefined' && typeof (window as any).__syncCombatState === 'function') {
      try {
        const raw = this.getRawState(partyId);
        (window as any).__syncCombatState(partyId, raw);
      } catch {
        // no-op
      }
    }
  }

  /**
   * Ajusta el HP de un Personaje Jugador propio desde la Hoja Interactiva en Vivo.
   */
  async updateOwnCharacterHp(
    partyId: string | null | undefined,
    combatantId: string,
    deltaHp: number
  ): Promise<void> {
    const resolvedId = partyId || this.currentPartyId || 'quick-session';
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      try {
        await this.invokeConnected('UpdateOwnCharacterHp', resolvedId, combatantId, deltaHp);
        return;
      } catch (err) {
        if (isServerHubException(err)) throw err;
      }
    }

    // Fallback offline-local
    const raw = this.getRawState(resolvedId);
    if (!raw) return;
    const target = raw.combatants.find((c) => c.id === combatantId);
    if (!target) return;
    target.currentHp = Math.min(target.maxHp, Math.max(0, target.currentHp + deltaHp));
    this.saveRawState(resolvedId, raw);
    this.broadcastFallbackUpdate(resolvedId);
  }

  /**
   * Evalúa y difunde una tirada de dado desde la Hoja de Personaje en Vivo al Registro de Combate.
   */
  async broadcastCharacterRoll(
    partyId: string | null | undefined,
    request: BroadcastCharacterRollRequest
  ): Promise<CombatRollBroadcastDto | null> {
    const resolvedId = partyId || this.currentPartyId || 'quick-session';
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      try {
        await this.invokeConnected('BroadcastCharacterRoll', resolvedId, request);
        return null;
      } catch (err) {
        if (isServerHubException(err)) throw err;
      }
    }

    // Fallback offline-local
    const rolled = rollDiceFormulaLocally(
      request.formula,
      (request.advantageMode as RollAdvantageMode) || 'Normal'
    );
    if (!rolled) {
      throw new Error('Fórmula de dado inválida.');
    }

    const dto: CombatRollBroadcastDto = {
      id: `roll-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`,
      partyId: resolvedId,
      userId: null,
      characterName: request.characterName.trim(),
      label: request.label.trim(),
      rollType: request.rollType || 'Check',
      formula: rolled.formula,
      advantageMode: rolled.advantageMode,
      rolls: rolled.rolls,
      modifier: rolled.modifier,
      total: rolled.total,
      isCriticalSuccess: rolled.isCriticalSuccess,
      isCriticalFailure: rolled.isCriticalFailure,
      timestampUtc: new Date().toISOString(),
    };

    this.callbacks?.onCombatRoll?.(dto);
    this.broadcastChannel?.postMessage({ type: 'CombatRoll', partyId: resolvedId, roll: dto });
    return dto;
  }

  /**
   * Ejecuta un Descanso Corto (Short) o Descanso Largo (Long) en la Party.
   */
  async executePartyRest(
    partyId: string | null | undefined,
    request: ExecutePartyRestRequest
  ): Promise<PartyRestExecutedDto | null> {
    const resolvedId = partyId || this.currentPartyId || 'quick-session';
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      try {
        await this.invokeConnected('ExecutePartyRest', resolvedId, request);
        return null;
      } catch (err) {
        if (isServerHubException(err)) throw err;
      }
    }

    // Fallback offline-local
    const isLong = request.restType === 'Long';
    const raw = this.getRawState(resolvedId);
    const restoredNames: string[] = [];

    if (raw) {
      for (const c of raw.combatants) {
        if (!c.isPlayerCharacter) continue;
        if (isLong) {
          c.currentHp = c.maxHp;
          c.conditions = null;
          restoredNames.push(c.name);
        } else if (request.shortRestHealingByCombatantId?.[c.id]) {
          const heal = Math.min(500, Math.max(0, request.shortRestHealingByCombatantId[c.id]));
          c.currentHp = Math.min(c.maxHp, c.currentHp + heal);
          restoredNames.push(c.name);
        }
      }
      this.saveRawState(resolvedId, raw);
      this.broadcastFallbackUpdate(resolvedId);
    }

    const dto: PartyRestExecutedDto = {
      partyId: resolvedId,
      restType: request.restType,
      clockMinutesAdvanced: isLong ? 480 : 60,
      resetSpellSlots: isLong,
      restoredCombatantNames: restoredNames,
      timestampUtc: new Date().toISOString(),
    };

    this.callbacks?.onPartyRestExecuted?.(dto);
    this.broadcastChannel?.postMessage({ type: 'PartyRestExecuted', partyId: resolvedId, rest: dto });
    return dto;
  }

  private emitFallbackProjection(): void {
    if (!this.currentPartyId || !this.callbacks?.onCombatStateUpdated) return;

    const raw = this.getRawState(this.currentPartyId);
    if (!raw) return;

    const activeCombatant =
      raw.combatants.length > 0 && raw.currentTurnIndex < raw.combatants.length
        ? raw.combatants[raw.currentTurnIndex]
        : null;

    if (this.currentRole === 'DungeonMaster') {
      const dmCombatants: LiveCombatantDmDto[] = raw.combatants.map((c) => ({
        id: c.id,
        name: c.name,
        initiative: c.initiative,
        maxHp: c.maxHp,
        currentHp: c.currentHp,
        armorClass: c.armorClass,
        isPlayerCharacter: c.isPlayerCharacter,
        isVisibleToPlayers: c.isVisibleToPlayers,
        assignedPlayerUserId: c.assignedPlayerUserId,
        conditions: c.conditions,
      }));

      const dmProjection: LiveCombatDmProjectionDto = {
        partyId: raw.partyId,
        partyName: raw.partyName,
        status: raw.status,
        currentRound: raw.currentRound,
        currentTurnIndex: raw.currentTurnIndex,
        activeCombatantId: activeCombatant?.id ?? null,
        activeCombatantName: activeCombatant?.name ?? null,
        combatants: dmCombatants,
      };

      this.callbacks.onCombatStateUpdated(dmProjection);
    } else {
      // Proyección censurada para Jugadores
      const isVisibleMonsterOrHero = (c: RawCombatant) => c.isPlayerCharacter || c.isVisibleToPlayers;

      const playerCombatants: LiveCombatantPlayerDto[] = raw.combatants
        .filter(isVisibleMonsterOrHero)
        .map((c) => {
          const hp = c.isPlayerCharacter ? c.currentHp : null;
          const maxHp = c.isPlayerCharacter ? c.maxHp : null;
          const healthStatus =
            c.currentHp <= 0 ? 'Down' : c.currentHp <= c.maxHp / 2 ? 'Bloodied' : 'Healthy';

          return {
            id: c.id,
            name: c.name,
            initiative: c.initiative,
            isPlayerCharacter: c.isPlayerCharacter,
            currentHp: hp,
            maxHp: maxHp,
            healthStatus,
            assignedPlayerUserId: c.assignedPlayerUserId ?? null,
            conditions: c.conditions,
          };
        });

      let activeName = activeCombatant?.name ?? null;
      let activeId = activeCombatant?.id ?? null;

      if (activeCombatant && !activeCombatant.isPlayerCharacter && !activeCombatant.isVisibleToPlayers) {
        activeName = 'Turno del Enemigo';
        activeId = null;
      }

      const playerProjection: LiveCombatPlayerProjectionDto = {
        partyId: raw.partyId,
        partyName: raw.partyName,
        status: raw.status,
        currentRound: raw.currentRound,
        currentTurnIndex: raw.currentTurnIndex,
        activeCombatantId: activeId,
        activeCombatantName: activeName,
        combatants: playerCombatants,
      };

      this.callbacks.onCombatStateUpdated(playerProjection);
    }
  }
}

export const liveCombatHubService = new LiveCombatHubService();

if (typeof window !== 'undefined') {
  (window as any).__liveCombatHubService = liveCombatHubService;
}
