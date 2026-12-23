import React, { useState, useEffect, useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { apiClient, ApiHttpError } from '../services/apiClient';
import { useConfirm } from '../context/ConfirmContext';
import { useToast } from '../context/ToastContext';
import { useDebounce } from '../hooks/useDebounce';
import { getLocalizedErrorMessage } from '../utils/errorMessages';
import type { PartyRole } from '../types/liveCombat';
import {
  JOURNAL_CATEGORIES,
  JOURNAL_STATUSES,
  type CampaignJournalEntryDto,
  type JournalCategory,
  type JournalStatus,
  type PagedCampaignJournalResponseDto,
} from '../types/campaignJournal';

export interface CampaignJournalPanelProps {
  /** ID de la Party activa (GUID). */
  partyId: string;
  /** Rol actual del usuario en la sesión en vivo. */
  role: PartyRole;
  /** ID del usuario autenticado para determinar autoría de entradas de jugador. */
  currentUserId?: string | null;
  /** Contador incremental disparado cuando llega un evento SignalR ReceiveJournalReveal. */
  refreshVersion?: number;
}

const CATEGORY_ICONS: Record<JournalCategory, string> = {
  Quest: '🧭',
  Npc: '🧙',
  Location: '🏰',
  Faction: '🛡️',
  Handout: '📜',
  Lore: '📖',
};

const PAGE_SIZE = 20;

/**
 * Panel colaborativo del Diario de Campaña compartido por Party (Misiones, NPCs, Lugares, Facciones, Handouts y Lore).
 * Respeta visibilidad controlada por el DM (RLS), aportes configurables de jugadores y actualización en tiempo real.
 */
export const CampaignJournalPanel: React.FC<CampaignJournalPanelProps> = ({
  partyId,
  role,
  currentUserId,
  refreshVersion = 0,
}) => {
  const { t } = useTranslation();
  const confirm = useConfirm();
  const { showToast } = useToast();

  // Estado de consulta y filtros
  const [categoryFilter, setCategoryFilter] = useState<JournalCategory | ''>('');
  const [statusFilter, setStatusFilter] = useState<JournalStatus | ''>('');
  const [searchInput, setSearchInput] = useState<string>('');
  const debouncedSearch = useDebounce(searchInput, 250);
  const [page, setPage] = useState<number>(1);

  // Datos cargados desde el backend
  const [journalData, setJournalData] = useState<PagedCampaignJournalResponseDto | null>(null);
  const [isLoading, setIsLoading] = useState<boolean>(false);
  const [loadError, setLoadError] = useState<string | null>(null);

  // Selección y modo de vista/edición
  const [selectedEntryId, setSelectedEntryId] = useState<string | null>(null);
  const [editorMode, setEditorMode] = useState<'view' | 'create' | 'edit'>('view');
  const [isSubmitting, setIsSubmitting] = useState<boolean>(false);

  // Campos del formulario de entrada
  const [formCategory, setFormCategory] = useState<JournalCategory>('Lore');
  const [formStatus, setFormStatus] = useState<JournalStatus>('Active');
  const [formTitle, setFormTitle] = useState<string>('');
  const [formTags, setFormTags] = useState<string>('');
  const [formContent, setFormContent] = useState<string>('');
  const [formVisibleToPlayers, setFormVisibleToPlayers] = useState<boolean>(false);
  const [formPreviewMode, setFormPreviewMode] = useState<boolean>(false);

  // Panel de configuración de aportes de jugadores (exclusivo DM)
  const [showSettingsPanel, setShowSettingsPanel] = useState<boolean>(false);
  const [settingsAllowPlayers, setSettingsAllowPlayers] = useState<boolean>(false);
  const [settingsCategories, setSettingsCategories] = useState<JournalCategory[]>([
    'Npc',
    'Location',
    'Quest',
    'Lore',
  ]);
  const [isSavingSettings, setIsSavingSettings] = useState<boolean>(false);

  const isDm = journalData ? journalData.isDungeonMaster : role === 'DungeonMaster';
  const allowPlayerContributions = journalData?.allowPlayerJournalContributions ?? false;
  const allowedPlayerCategories = journalData?.allowedPlayerJournalCategories ?? [];
  const entries = journalData?.items ?? [];
  const totalCount = journalData?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE));

  const canPlayerCreate =
    !isDm && allowPlayerContributions && allowedPlayerCategories.length > 0;
  const canCreateEntry = isDm || canPlayerCreate;

  const selectedEntry: CampaignJournalEntryDto | null =
    entries.find((e) => e.id === selectedEntryId) ?? null;

  const canModifyEntry = (entry: CampaignJournalEntryDto): boolean => {
    if (isDm) return true;
    if (!currentUserId || entry.authorUserId !== currentUserId) return false;
    return allowPlayerContributions && allowedPlayerCategories.includes(entry.category);
  };

  const getCategoryLabel = (cat: JournalCategory): string =>
    t(`campaignJournal.categories.${cat}`, cat);

  const getStatusLabel = (status: JournalStatus): string =>
    t(`campaignJournal.statuses.${status}`, status);

  const loadJournal = useCallback(async () => {
    if (!partyId || partyId === 'quick-session') return;
    setIsLoading(true);
    setLoadError(null);
    try {
      const response = await apiClient.getCampaignJournal(partyId, {
        category: categoryFilter,
        status: statusFilter,
        search: debouncedSearch,
        page,
        pageSize: PAGE_SIZE,
      });
      setJournalData(response);
      setSettingsAllowPlayers(response.allowPlayerJournalContributions);
      setSettingsCategories(
        response.allowedPlayerJournalCategories.length > 0
          ? response.allowedPlayerJournalCategories
          : ['Npc', 'Location', 'Quest', 'Lore']
      );
      setSelectedEntryId((prev) => {
        if (prev && response.items.some((item) => item.id === prev)) {
          return prev;
        }
        return response.items.length > 0 ? response.items[0].id : null;
      });
    } catch (err) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'campaignJournal.loadError'
      );
      setLoadError(resolved.message);
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId:
          resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setIsLoading(false);
    }
  }, [partyId, categoryFilter, statusFilter, debouncedSearch, page, showToast, t]);

  useEffect(() => {
    void loadJournal();
  }, [loadJournal, refreshVersion]);

  useEffect(() => {
    setPage(1);
  }, [partyId, categoryFilter, statusFilter, debouncedSearch]);

  const openCreateForm = () => {
    const defaultCategory: JournalCategory = isDm
      ? (categoryFilter || 'Lore')
      : (allowedPlayerCategories[0] || 'Lore');
    setFormCategory(defaultCategory);
    setFormStatus('Active');
    setFormTitle('');
    setFormTags('');
    setFormContent('');
    setFormVisibleToPlayers(!isDm);
    setFormPreviewMode(false);
    setEditorMode('create');
  };

  const openEditForm = (entry: CampaignJournalEntryDto) => {
    setFormCategory(entry.category);
    setFormStatus(entry.status);
    setFormTitle(entry.title);
    setFormTags(entry.tags ?? '');
    setFormContent(entry.contentMarkdown);
    setFormVisibleToPlayers(entry.isVisibleToPlayers);
    setFormPreviewMode(false);
    setEditorMode('edit');
  };

  const handleSaveEntry = async (e: React.FormEvent) => {
    e.preventDefault();
    const trimmedTitle = formTitle.trim();
    if (!trimmedTitle) {
      showToast({
        type: 'warning',
        message: t('campaignJournal.titleRequired', 'El título de la entrada es obligatorio.'),
      });
      return;
    }

    setIsSubmitting(true);
    try {
      const payload = {
        category: formCategory,
        title: trimmedTitle,
        contentMarkdown: formContent.trim(),
        status: formStatus,
        tags: formTags.trim() ? formTags.trim() : null,
        ...(isDm ? { isVisibleToPlayers: formVisibleToPlayers } : {}),
      };

      let saved: CampaignJournalEntryDto;
      if (editorMode === 'edit' && selectedEntry) {
        saved = await apiClient.updateCampaignJournalEntry(partyId, selectedEntry.id, payload);
        showToast({
          type: 'success',
          message: t('campaignJournal.entryUpdated', 'Entrada del diario actualizada.'),
        });
      } else {
        saved = await apiClient.createCampaignJournalEntry(partyId, payload);
        showToast({
          type: 'success',
          message: t('campaignJournal.entryCreated', 'Entrada creada en el Diario de Campaña.'),
        });
      }

      setEditorMode('view');
      setSelectedEntryId(saved.id);
      await loadJournal();
    } catch (err) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'campaignJournal.saveError'
      );
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId:
          resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleToggleVisibility = async (entry: CampaignJournalEntryDto) => {
    if (!isDm) return;
    setIsSubmitting(true);
    try {
      const nextVisible = !entry.isVisibleToPlayers;
      await apiClient.setCampaignJournalVisibility(partyId, entry.id, nextVisible);
      showToast({
        type: 'success',
        message: nextVisible
          ? t('campaignJournal.entryRevealedToast', 'Entrada revelada a los jugadores.')
          : t('campaignJournal.entryHiddenToast', 'Entrada ocultada para los jugadores.'),
      });
      await loadJournal();
    } catch (err) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'campaignJournal.visibilityError'
      );
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId:
          resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleDeleteEntry = async (entry: CampaignJournalEntryDto) => {
    const confirmed = await confirm({
      title: t('campaignJournal.deleteConfirmTitle', 'Eliminar entrada del diario'),
      message: t('campaignJournal.deleteConfirmMessage', {
        title: entry.title,
        defaultValue: `¿Eliminar permanentemente "${entry.title}" del Diario de Campaña?`,
      }),
      variant: 'danger',
    });
    if (!confirmed) return;

    setIsSubmitting(true);
    try {
      await apiClient.deleteCampaignJournalEntry(partyId, entry.id);
      showToast({
        type: 'success',
        message: t('campaignJournal.entryDeleted', 'Entrada eliminada del Diario de Campaña.'),
      });
      if (selectedEntryId === entry.id) {
        setSelectedEntryId(null);
        setEditorMode('view');
      }
      await loadJournal();
    } catch (err) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'campaignJournal.deleteError'
      );
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId:
          resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleToggleSettingsCategory = (cat: JournalCategory) => {
    setSettingsCategories((prev) =>
      prev.includes(cat) ? prev.filter((c) => c !== cat) : [...prev, cat]
    );
  };

  const handleSaveSettings = async () => {
    if (!isDm) return;
    setIsSavingSettings(true);
    try {
      const updated = await apiClient.updatePartyJournalSettings(partyId, {
        allowPlayerJournalContributions: settingsAllowPlayers,
        allowedPlayerJournalCategories: settingsCategories,
      });
      setJournalData((prev) =>
        prev
          ? {
              ...prev,
              allowPlayerJournalContributions: updated.allowPlayerJournalContributions,
              allowedPlayerJournalCategories: updated.allowedPlayerJournalCategories,
            }
          : prev
      );
      showToast({
        type: 'success',
        message: t(
          'campaignJournal.settingsSaved',
          'Permisos del Diario de Campaña actualizados.'
        ),
      });
      setShowSettingsPanel(false);
    } catch (err) {
      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'campaignJournal.settingsError'
      );
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId:
          resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      setIsSavingSettings(false);
    }
  };

  const renderMarkdown = (text: string) => {
    if (!text.trim()) {
      return (
        <p className="journal-empty-markdown">
          {t('campaignJournal.emptyContent', 'Sin contenido aún.')}
        </p>
      );
    }

    return text.split('\n').map((line, idx) => {
      const trimmed = line.trim();
      if (trimmed.startsWith('### ')) {
        return (
          <h3 key={idx} className="md-h3">
            {trimmed.slice(4)}
          </h3>
        );
      }
      if (trimmed.startsWith('## ')) {
        return (
          <h2 key={idx} className="md-h2">
            {trimmed.slice(3)}
          </h2>
        );
      }
      if (trimmed.startsWith('# ')) {
        return (
          <h1 key={idx} className="md-h1">
            {trimmed.slice(2)}
          </h1>
        );
      }
      if (trimmed.startsWith('- ') || trimmed.startsWith('* ')) {
        return (
          <li key={idx} className="md-li">
            {trimmed.slice(2)}
          </li>
        );
      }
      if (trimmed.startsWith('> ')) {
        return (
          <blockquote key={idx} className="md-blockquote">
            {trimmed.slice(2)}
          </blockquote>
        );
      }
      if (trimmed === '') {
        return <div key={idx} className="md-spacer" />;
      }
      return (
        <p key={idx} className="md-p">
          {trimmed}
        </p>
      );
    });
  };

  const selectableCategories: readonly JournalCategory[] = isDm
    ? JOURNAL_CATEGORIES
    : allowedPlayerCategories;

  return (
    <div className="campaign-journal-panel" id="campaign-journal-panel">
      {/* Cabecera y controles principales */}
      <div className="journal-toolbar">
        <div className="journal-toolbar-heading">
          <h3 className="journal-title">
            📖 {t('campaignJournal.title', 'Diario de Campaña')}
          </h3>
          <span className="journal-count-badge" data-testid="journal-total-count">
            {t('campaignJournal.entriesCount', {
              count: totalCount,
              defaultValue: `${totalCount} entradas`,
            })}
          </span>
        </div>

        <div className="journal-toolbar-actions">
          {isDm && (
            <button
              type="button"
              id="journal-settings-toggle-btn"
              className={`btn btn-sm ${showSettingsPanel ? 'btn-gold' : 'btn-outline'}`}
              onClick={() => setShowSettingsPanel((v) => !v)}
              aria-expanded={showSettingsPanel}
            >
              ⚙️ {t('campaignJournal.playerPermissionsBtn', 'Permisos de Jugadores')}
            </button>
          )}
          {canCreateEntry && (
            <button
              type="button"
              id="journal-new-entry-btn"
              className="btn btn-primary btn-sm"
              onClick={openCreateForm}
            >
              + {t('campaignJournal.newEntryBtn', 'Nueva Entrada')}
            </button>
          )}
        </div>
      </div>

      {/* Panel colapsable de permisos de jugadores (DM-only) */}
      {isDm && showSettingsPanel && (
        <section
          className="journal-settings-card"
          id="journal-settings-panel"
          aria-label={t('campaignJournal.playerPermissionsTitle', 'Permisos de Aporte de Jugadores')}
        >
          <div className="journal-settings-header">
            <strong>
              👑 {t('campaignJournal.playerPermissionsTitle', 'Permisos de Aporte de Jugadores')}
            </strong>
            <p className="journal-settings-hint">
              {t(
                'campaignJournal.playerPermissionsHint',
                'Habilita si los jugadores pueden crear y editar sus propias entradas en categorías seleccionadas.'
              )}
            </p>
          </div>

          <label className="journal-checkbox-row" htmlFor="journal-allow-players-checkbox">
            <input
              id="journal-allow-players-checkbox"
              type="checkbox"
              checked={settingsAllowPlayers}
              onChange={(e) => setSettingsAllowPlayers(e.target.checked)}
            />
            <span>
              {t(
                'campaignJournal.allowPlayerContributionsLabel',
                'Permitir que los jugadores agreguen entradas al Diario'
              )}
            </span>
          </label>

          {settingsAllowPlayers && (
            <div className="journal-settings-categories">
              <span className="journal-settings-subtitle">
                {t('campaignJournal.allowedCategoriesLabel', 'Categorías permitidas:')}
              </span>
              <div className="journal-category-checkboxes">
                {JOURNAL_CATEGORIES.map((cat) => (
                  <label key={cat} className="journal-cat-check">
                    <input
                      type="checkbox"
                      checked={settingsCategories.includes(cat)}
                      onChange={() => handleToggleSettingsCategory(cat)}
                    />
                    <span>
                      {CATEGORY_ICONS[cat]} {getCategoryLabel(cat)}
                    </span>
                  </label>
                ))}
              </div>
            </div>
          )}

          <div className="form-actions-footer journal-settings-footer">
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              onClick={() => setShowSettingsPanel(false)}
            >
              {t('common.cancel', 'Cancelar')}
            </button>
            <button
              type="button"
              id="journal-save-settings-btn"
              className="btn btn-primary btn-sm"
              disabled={isSavingSettings}
              onClick={() => void handleSaveSettings()}
            >
              {isSavingSettings
                ? t('common.saving', 'Guardando...')
                : t('campaignJournal.savePermissionsBtn', 'Guardar Permisos')}
            </button>
          </div>
        </section>
      )}

      {/* Filtros: búsqueda, categoría y estado */}
      <div className="journal-filters-bar">
        <input
          type="text"
          id="journal-search-input"
          className="form-input journal-search-input"
          placeholder={t('campaignJournal.searchPlaceholder', '🔍 Buscar por título, contenido o etiqueta...')}
          value={searchInput}
          onChange={(e) => setSearchInput(e.target.value)}
        />

        <select
          id="journal-status-filter"
          className="form-select journal-status-select"
          aria-label={t('campaignJournal.statusFilterLabel', 'Filtrar por estado')}
          value={statusFilter}
          onChange={(e) => setStatusFilter(e.target.value as JournalStatus | '')}
        >
          <option value="">{t('campaignJournal.allStatuses', 'Todos los estados')}</option>
          {JOURNAL_STATUSES.map((st) => (
            <option key={st} value={st}>
              {getStatusLabel(st)}
            </option>
          ))}
        </select>
      </div>

      <div className="journal-category-chips" role="group" aria-label={t('campaignJournal.categoryFilterLabel', 'Filtrar por categoría')}>
        <button
          type="button"
          className={`btn btn-xs ${categoryFilter === '' ? 'btn-primary' : 'btn-outline'}`}
          onClick={() => setCategoryFilter('')}
        >
          {t('campaignJournal.allCategories', 'Todas')}
        </button>
        {JOURNAL_CATEGORIES.map((cat) => (
          <button
            key={cat}
            type="button"
            className={`btn btn-xs ${categoryFilter === cat ? 'btn-primary' : 'btn-outline'}`}
            onClick={() => setCategoryFilter(cat)}
          >
            {CATEGORY_ICONS[cat]} {getCategoryLabel(cat)}
          </button>
        ))}
      </div>

      {/* Estado de error inline con Reintentar */}
      {loadError && (
        <div className="form-error-banner journal-error-banner" role="alert" data-testid="journal-load-error">
          <span>⚠️ {loadError}</span>
          <button
            type="button"
            id="journal-retry-btn"
            className="btn btn-secondary btn-xs"
            onClick={() => void loadJournal()}
          >
            🔄 {t('errors.retry', 'Reintentar')}
          </button>
        </div>
      )}

      {/* Layout Maestro-Detalle responsivo */}
      <div className="journal-master-detail">
        {/* Lista izquierda */}
        <aside className="journal-list-pane" aria-label={t('campaignJournal.entriesListLabel', 'Lista de entradas')}>
          {isLoading && entries.length === 0 ? (
            <p className="journal-muted-state">
              {t('campaignJournal.loading', 'Cargando Diario de Campaña...')}
            </p>
          ) : entries.length === 0 ? (
            <div className="journal-empty-state" data-testid="journal-empty-state">
              <p>
                {t(
                  'campaignJournal.emptyList',
                  'No hay entradas en el Diario de Campaña con los filtros actuales.'
                )}
              </p>
              {!isDm && !allowPlayerContributions && (
                <p className="journal-hint-text">
                  {t(
                    'campaignJournal.playerWaitingRevealHint',
                    'Cuando el Dungeon Master revele misiones, NPCs o pistas, aparecerán aquí.'
                  )}
                </p>
              )}
            </div>
          ) : (
            <>
              <ul className="journal-entry-list">
                {entries.map((entry) => {
                  const isSelected = selectedEntryId === entry.id && editorMode === 'view';
                  return (
                    <li key={entry.id}>
                      <button
                        type="button"
                        className={`journal-entry-card ${isSelected ? 'selected' : ''}`}
                        onClick={() => {
                          setSelectedEntryId(entry.id);
                          setEditorMode('view');
                        }}
                      >
                        <div className="journal-entry-card-top">
                          <span className="journal-cat-badge">
                            {CATEGORY_ICONS[entry.category]} {getCategoryLabel(entry.category)}
                          </span>
                          {isDm && (
                            <span
                              className={`journal-vis-badge ${
                                entry.isVisibleToPlayers ? 'visible' : 'hidden'
                              }`}
                            >
                              {entry.isVisibleToPlayers
                                ? `👁️ ${t('campaignJournal.visibleBadge', 'Visible')}`
                                : `🔒 ${t('campaignJournal.hiddenBadge', 'Solo DM')}`}
                            </span>
                          )}
                        </div>
                        <div className="journal-entry-card-title">{entry.title}</div>
                        <div className="journal-entry-card-meta">
                          <span className={`journal-status-pill status-${entry.status.toLowerCase()}`}>
                            {getStatusLabel(entry.status)}
                          </span>
                          {entry.tags && (
                            <span className="journal-tags-inline">{entry.tags}</span>
                          )}
                        </div>
                      </button>
                    </li>
                  );
                })}
              </ul>

              {totalPages > 1 && (
                <div className="journal-pagination">
                  <button
                    type="button"
                    className="btn btn-outline btn-xs"
                    disabled={page <= 1}
                    onClick={() => setPage((p) => Math.max(1, p - 1))}
                  >
                    ← {t('campaignJournal.prevPage', 'Anterior')}
                  </button>
                  <span className="journal-page-indicator">
                    {page} / {totalPages}
                  </span>
                  <button
                    type="button"
                    className="btn btn-outline btn-xs"
                    disabled={page >= totalPages}
                    onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                  >
                    {t('campaignJournal.nextPage', 'Siguiente')} →
                  </button>
                </div>
              )}
            </>
          )}
        </aside>

        {/* Panel derecho: Detalle o Formulario */}
        <section className="journal-detail-pane">
          {editorMode === 'create' || editorMode === 'edit' ? (
            <form
              className="journal-editor-form"
              id="journal-entry-form"
              onSubmit={(e) => void handleSaveEntry(e)}
            >
              <div className="journal-editor-header">
                <h4>
                  {editorMode === 'create'
                    ? t('campaignJournal.createFormTitle', 'Nueva Entrada del Diario')
                    : t('campaignJournal.editFormTitle', 'Editar Entrada del Diario')}
                </h4>
                <button
                  type="button"
                  className="btn btn-outline btn-xs"
                  onClick={() => setFormPreviewMode((v) => !v)}
                >
                  {formPreviewMode
                    ? `✏️ ${t('campaignJournal.editTab', 'Editar')}`
                    : `👁️ ${t('campaignJournal.previewTab', 'Vista Previa')}`}
                </button>
              </div>

              <div className="journal-form-grid">
                <label className="journal-field">
                  <span>{t('campaignJournal.categoryLabel', 'Categoría')}</span>
                  <select
                    id="journal-form-category"
                    className="form-select"
                    value={formCategory}
                    onChange={(e) => setFormCategory(e.target.value as JournalCategory)}
                  >
                    {selectableCategories.map((cat) => (
                      <option key={cat} value={cat}>
                        {CATEGORY_ICONS[cat]} {getCategoryLabel(cat)}
                      </option>
                    ))}
                  </select>
                </label>

                <label className="journal-field">
                  <span>{t('campaignJournal.statusLabel', 'Estado')}</span>
                  <select
                    id="journal-form-status"
                    className="form-select"
                    value={formStatus}
                    onChange={(e) => setFormStatus(e.target.value as JournalStatus)}
                  >
                    {JOURNAL_STATUSES.map((st) => (
                      <option key={st} value={st}>
                        {getStatusLabel(st)}
                      </option>
                    ))}
                  </select>
                </label>
              </div>

              <label className="journal-field">
                <span>{t('campaignJournal.titleLabel', 'Título')}</span>
                <input
                  id="journal-form-title"
                  type="text"
                  className="form-input"
                  maxLength={150}
                  required
                  value={formTitle}
                  onChange={(e) => setFormTitle(e.target.value)}
                  placeholder={t('campaignJournal.titlePlaceholder', 'Ej. El Secreto de la Torre de Obsidiana')}
                />
              </label>

              <label className="journal-field">
                <span>{t('campaignJournal.tagsLabel', 'Etiquetas (opcional, separadas por coma)')}</span>
                <input
                  id="journal-form-tags"
                  type="text"
                  className="form-input"
                  maxLength={250}
                  value={formTags}
                  onChange={(e) => setFormTags(e.target.value)}
                  placeholder={t('campaignJournal.tagsPlaceholder', 'acto-1, faccion, pista')}
                />
              </label>

              {isDm && (
                <label className="journal-checkbox-row" htmlFor="journal-form-visible">
                  <input
                    id="journal-form-visible"
                    type="checkbox"
                    checked={formVisibleToPlayers}
                    onChange={(e) => setFormVisibleToPlayers(e.target.checked)}
                  />
                  <span>
                    {t(
                      'campaignJournal.visibleToPlayersCheckbox',
                      'Visible inmediatamente para los jugadores (emite notificación en vivo)'
                    )}
                  </span>
                </label>
              )}

              <div className="journal-field">
                <span>{t('campaignJournal.contentLabel', 'Contenido (Markdown)')}</span>
                {formPreviewMode ? (
                  <div className="journal-markdown-preview" data-testid="journal-form-preview">
                    {renderMarkdown(formContent)}
                  </div>
                ) : (
                  <textarea
                    id="journal-form-content"
                    className="form-textarea journal-content-textarea"
                    rows={10}
                    maxLength={10000}
                    value={formContent}
                    onChange={(e) => setFormContent(e.target.value)}
                    placeholder={t(
                      'campaignJournal.contentPlaceholder',
                      'Describe pistas, NPCs, rumores, recompensas o lore usando Markdown (# títulos, - listas, > citas)...'
                    )}
                  />
                )}
              </div>

              <div className="form-actions-footer">
                <button
                  type="button"
                  id="journal-cancel-form-btn"
                  className="btn btn-secondary btn-sm"
                  onClick={() => setEditorMode('view')}
                >
                  {t('common.cancel', 'Cancelar')}
                </button>
                <button
                  type="submit"
                  id="journal-save-entry-btn"
                  className="btn btn-primary btn-sm"
                  disabled={isSubmitting || !formTitle.trim()}
                >
                  {isSubmitting
                    ? t('common.saving', 'Guardando...')
                    : t('campaignJournal.saveEntryBtn', 'Guardar Entrada')}
                </button>
              </div>
            </form>
          ) : selectedEntry ? (
            <article className="journal-detail-article" data-testid="journal-entry-detail">
              <div className="journal-detail-header">
                <div className="journal-detail-badges">
                  <span className="journal-cat-badge">
                    {CATEGORY_ICONS[selectedEntry.category]} {getCategoryLabel(selectedEntry.category)}
                  </span>
                  <span className={`journal-status-pill status-${selectedEntry.status.toLowerCase()}`}>
                    {getStatusLabel(selectedEntry.status)}
                  </span>
                  {isDm && (
                    <span
                      className={`journal-vis-badge ${
                        selectedEntry.isVisibleToPlayers ? 'visible' : 'hidden'
                      }`}
                    >
                      {selectedEntry.isVisibleToPlayers
                        ? `👁️ ${t('campaignJournal.visibleBadge', 'Visible')}`
                        : `🔒 ${t('campaignJournal.hiddenBadge', 'Solo DM')}`}
                    </span>
                  )}
                </div>

                <div className="journal-detail-actions">
                  {isDm && (
                    <button
                      type="button"
                      id="journal-toggle-visibility-btn"
                      className={`btn btn-xs ${
                        selectedEntry.isVisibleToPlayers ? 'btn-outline' : 'btn-gold'
                      }`}
                      disabled={isSubmitting}
                      onClick={() => void handleToggleVisibility(selectedEntry)}
                    >
                      {selectedEntry.isVisibleToPlayers
                        ? `🔒 ${t('campaignJournal.hideFromPlayersBtn', 'Ocultar')}`
                        : `👁️ ${t('campaignJournal.revealToPlayersBtn', 'Revelar a Jugadores')}`}
                    </button>
                  )}
                  {canModifyEntry(selectedEntry) && (
                    <>
                      <button
                        type="button"
                        id="journal-edit-entry-btn"
                        className="btn btn-secondary btn-xs"
                        disabled={isSubmitting}
                        onClick={() => openEditForm(selectedEntry)}
                      >
                        ✏️ {t('common.edit', 'Editar')}
                      </button>
                      <button
                        type="button"
                        id="journal-delete-entry-btn"
                        className="btn btn-danger btn-xs"
                        disabled={isSubmitting}
                        onClick={() => void handleDeleteEntry(selectedEntry)}
                      >
                        🗑️ {t('common.delete', 'Eliminar')}
                      </button>
                    </>
                  )}
                </div>
              </div>

              <h3 className="journal-detail-title">{selectedEntry.title}</h3>

              {selectedEntry.tags && (
                <div className="journal-detail-tags">
                  {selectedEntry.tags
                    .split(',')
                    .map((tag) => tag.trim())
                    .filter(Boolean)
                    .map((tag) => (
                      <span key={tag} className="journal-tag-pill">
                        #{tag}
                      </span>
                    ))}
                </div>
              )}

              <div className="journal-markdown-body">
                {renderMarkdown(selectedEntry.contentMarkdown)}
              </div>
            </article>
          ) : (
            <div className="journal-detail-placeholder">
              <p>
                {t(
                  'campaignJournal.selectEntryPrompt',
                  'Selecciona una entrada del diario para leerla o crea una nueva.'
                )}
              </p>
            </div>
          )}
        </section>
      </div>
    </div>
  );
};
