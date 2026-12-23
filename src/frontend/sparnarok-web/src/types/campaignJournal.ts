/**
 * Categorías válidas para una entrada del Diario de Campaña.
 */
export type JournalCategory = 'Quest' | 'Npc' | 'Location' | 'Faction' | 'Handout' | 'Lore';

/**
 * Estados válidos para una entrada del Diario de Campaña.
 */
export type JournalStatus = 'Active' | 'Completed' | 'Failed' | 'Hidden';

/**
 * Lista ordenada de categorías soportadas por el Diario de Campaña.
 */
export const JOURNAL_CATEGORIES: readonly JournalCategory[] = [
  'Quest',
  'Npc',
  'Location',
  'Faction',
  'Handout',
  'Lore',
] as const;

/**
 * Lista ordenada de estados soportados por el Diario de Campaña.
 */
export const JOURNAL_STATUSES: readonly JournalStatus[] = [
  'Active',
  'Completed',
  'Failed',
  'Hidden',
] as const;

/**
 * Representación de una entrada del Diario de Campaña.
 */
export interface CampaignJournalEntryDto {
  id: string;
  partyId: string;
  authorUserId: string;
  category: JournalCategory;
  title: string;
  contentMarkdown: string;
  status: JournalStatus;
  isVisibleToPlayers: boolean;
  tags: string | null;
  createdAt: string;
  updatedAt: string;
}

/**
 * Respuesta paginada del Diario de Campaña con contexto de permisos de la Party.
 */
export interface PagedCampaignJournalResponseDto {
  partyId: string;
  partyName: string;
  isDungeonMaster: boolean;
  allowPlayerJournalContributions: boolean;
  allowedPlayerJournalCategories: JournalCategory[];
  page: number;
  pageSize: number;
  totalCount: number;
  items: CampaignJournalEntryDto[];
}

/**
 * Parámetros de consulta para filtrar y paginar el Diario de Campaña.
 */
export interface CampaignJournalQueryParams {
  category?: JournalCategory | '';
  status?: JournalStatus | '';
  search?: string;
  page?: number;
  pageSize?: number;
}

/**
 * Solicitud para crear o actualizar una entrada del Diario de Campaña.
 */
export interface UpsertCampaignJournalEntryRequestDto {
  category: JournalCategory;
  title: string;
  contentMarkdown: string;
  status?: JournalStatus;
  isVisibleToPlayers?: boolean | null;
  tags?: string | null;
  upsertByTitle?: boolean;
}

/**
 * Solicitud para revelar u ocultar una entrada del Diario de Campaña (acción DM).
 */
export interface UpdateCampaignJournalVisibilityRequestDto {
  isVisibleToPlayers: boolean;
}

/**
 * Solicitud para configurar los permisos de aporte de jugadores en la Party (acción DM).
 */
export interface UpdatePartyJournalSettingsRequestDto {
  allowPlayerJournalContributions: boolean;
  allowedPlayerJournalCategories?: JournalCategory[];
}

/**
 * Respuesta con la configuración vigente de aportes de jugadores al Diario de Campaña.
 */
export interface PartyJournalSettingsDto {
  partyId: string;
  allowPlayerJournalContributions: boolean;
  allowedPlayerJournalCategories: JournalCategory[];
}

/**
 * Evento en tiempo real emitido por SignalR ('ReceiveJournalReveal') cuando el DM revela una entrada.
 */
export interface JournalRevealNotificationDto {
  partyId: string;
  entryId: string;
  category: JournalCategory;
  title: string;
  revealedAtUtc: string;
}
