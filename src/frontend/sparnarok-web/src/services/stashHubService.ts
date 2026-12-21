import { HubConnection, HubConnectionBuilder, LogLevel, HubConnectionState } from '@microsoft/signalr';
import { apiClient, BASE_URL } from './apiClient';
import type {
  StashItemDto,
  PartyFundDto,
  CraftingQueueItemDto,
  StashActivityLogDto,
  DowntimeAdvanceResultDto,
  PartyStashDto,
} from '../types/stash';

import type { SignalRConnectionState } from './liveCombatHubService';

/**
 * Callbacks para los eventos emitidos en tiempo real por el StashHub.
 */
export interface StashHubCallbacks {
  onItemAdded?: (item: StashItemDto) => void;
  onItemDeleted?: (itemId: string) => void;
  onFundsUpdated?: (funds: PartyFundDto) => void;
  onCraftingQueueUpdated?: (queue: CraftingQueueItemDto[]) => void;
  onActivityLogged?: (log: StashActivityLogDto) => void;
  onDowntimeAdvanced?: (result: DowntimeAdvanceResultDto) => void;
  onStashUpdated?: (stash: PartyStashDto) => void;
  onConnectionStateChange?: (state: SignalRConnectionState) => void;
  onError?: (err: unknown) => void;
}

/**
 * Servicio cliente de SignalR para la sincronización en vivo del alijo colaborativo,
 * Party Fund, cola de fabricación de Downtime y auditoría de transacciones.
 */
class StashHubService {
  private connection: HubConnection | null = null;
  private currentPartyId: string | null = null;
  private callbacks: StashHubCallbacks | null = null;
  private connectionGeneration = 0;
  private connectionState: SignalRConnectionState = 'disconnected';

  getConnectionState(): SignalRConnectionState {
    return this.connectionState;
  }

  private setConnectionState(next: SignalRConnectionState): void {
    this.connectionState = next;
    this.callbacks?.onConnectionStateChange?.(next);
  }

  async reconnect(): Promise<void> {
    if (!this.currentPartyId || !this.callbacks) return;
    await this.startConnection(this.currentPartyId, this.callbacks);
  }

  constructor() {
    if (typeof window !== 'undefined') {
      window.addEventListener('sparnarok_stash_external_event', (e: Event) => {
        const customEvent = e as CustomEvent;
        const { partyId, type, payload } = customEvent.detail || {};
        if (partyId && this.currentPartyId && partyId !== this.currentPartyId) return;
        if (type === 'ItemAdded' || type === 'ItemUpdated') {
          this.callbacks?.onItemAdded?.(payload);
        } else if (type === 'ItemDeleted') {
          this.callbacks?.onItemDeleted?.(payload);
        } else if (type === 'FundsUpdated' || type === 'FundChanged') {
          this.callbacks?.onFundsUpdated?.(payload);
        } else if (type === 'CraftingQueueUpdated') {
          this.callbacks?.onCraftingQueueUpdated?.(payload);
        } else if (type === 'ActivityLogged') {
          this.callbacks?.onActivityLogged?.(payload);
        } else if (type === 'DowntimeAdvanced') {
          this.callbacks?.onDowntimeAdvanced?.(payload);
        } else if (type === 'StashUpdated') {
          this.callbacks?.onStashUpdated?.(payload);
        }
      });
    }
  }

  /**
   * Inicia la conexión con el StashHub y se une al grupo de la Party seleccionada.
   */
  async startConnection(partyId: string, callbacks: StashHubCallbacks): Promise<void> {
    const myGen = ++this.connectionGeneration;
    this.callbacks = callbacks;

    // Si ya existe una conexión activa, cambiar de grupo
    if (this.connection && this.connection.state === HubConnectionState.Connected) {
      const activeConn = this.connection;
      if (this.currentPartyId && this.currentPartyId !== partyId) {
        try {
          await activeConn.invoke('LeavePartyGroup', this.currentPartyId);
        } catch (err) {
          console.warn('[StashHub] Error al abandonar grupo previo:', err);
          this.callbacks?.onError?.(err);
        }
      }
      if (myGen !== this.connectionGeneration) return;
      this.currentPartyId = partyId;
      try {
        await activeConn.invoke('JoinPartyGroup', partyId);
        this.setConnectionState('connected');
      } catch (err) {
        console.warn('[StashHub] Error al unirse al nuevo grupo de party:', err);
        this.setConnectionState('disconnected');
        this.callbacks?.onError?.(err);
      }
      return;
    }

    if (this.connection) {
      const prevConn = this.connection;
      this.connection = null;
      try {
        await prevConn.stop();
      } catch {
        // no-op
      }
      if (myGen !== this.connectionGeneration) return;
    }

    this.currentPartyId = partyId;

    const connection = new HubConnectionBuilder()
      .withUrl(`${BASE_URL}/hubs/stash`, {
        accessTokenFactory: () => apiClient.getAuthToken() ?? '',
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    connection.on('ItemAdded', (item: StashItemDto) => {
      this.callbacks?.onItemAdded?.(item);
    });

    connection.on('ItemDeleted', (itemId: string) => {
      this.callbacks?.onItemDeleted?.(itemId);
    });

    connection.on('FundsUpdated', (funds: PartyFundDto) => {
      this.callbacks?.onFundsUpdated?.(funds);
    });

    connection.on('FundChanged', (funds: PartyFundDto) => {
      this.callbacks?.onFundsUpdated?.(funds);
    });

    connection.on('ItemUpdated', (item: StashItemDto) => {
      this.callbacks?.onItemAdded?.(item);
    });

    connection.on('CraftingQueueUpdated', (queue: CraftingQueueItemDto[]) => {
      this.callbacks?.onCraftingQueueUpdated?.(queue);
    });

    connection.on('ActivityLogged', (log: StashActivityLogDto) => {
      this.callbacks?.onActivityLogged?.(log);
    });

    connection.on('DowntimeAdvanced', (result: DowntimeAdvanceResultDto) => {
      this.callbacks?.onDowntimeAdvanced?.(result);
    });

    connection.on('StashUpdated', (stash: PartyStashDto) => {
      this.callbacks?.onStashUpdated?.(stash);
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
          await connection.invoke('JoinPartyGroup', this.currentPartyId);
          this.setConnectionState('connected');
        } catch (err) {
          console.error('[StashHub] Error reconectando al grupo:', err);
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
      await connection.invoke('JoinPartyGroup', partyId);
      if (myGen !== this.connectionGeneration) {
        await connection.invoke('LeavePartyGroup', partyId).catch(() => {});
        await connection.stop().catch(() => {});
        return;
      }
      this.connection = connection;
      this.setConnectionState('connected');
    } catch (err) {
      if (myGen !== this.connectionGeneration) return;
      console.warn('[StashHub] Conexión SignalR no disponible (ejecución offline o fallback mock):', err);
      this.connection = null;
      this.setConnectionState('offline-local');
    }
  }

  /**
   * Desconecta del hub de SignalR y remueve los listeners.
   */
  async stopConnection(): Promise<void> {
    this.connectionGeneration++;
    const partyToLeave = this.currentPartyId;
    const conn = this.connection;
    this.connection = null;
    this.currentPartyId = null;
    this.setConnectionState('disconnected');
    this.callbacks = null;

    if (conn) {
      if (partyToLeave && conn.state === HubConnectionState.Connected) {
        try {
          await conn.invoke('LeavePartyGroup', partyToLeave);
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
}

export const stashHubService = new StashHubService();
