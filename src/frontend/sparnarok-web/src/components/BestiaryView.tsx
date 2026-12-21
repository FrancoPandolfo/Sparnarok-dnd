import React, { useState, useMemo, useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import type {
  ArmorDto,
  CreatureResponseDto,
  CreatureSize,
  CreatureType,
  EquipItemsRequestDto,
  WeaponMasteryResponseDto,
  CreateCreatureRequestDto,
  CreateActionRequestDto,
} from '../types/dnd';
import { CreatureCard } from './CreatureCard';
import { CreatureDetailModal } from './CreatureDetailModal';
import { CreatureFormModal } from './CreatureFormModal';
import { ActionFormModal } from './ActionFormModal';
import { CreatureCompareModal } from './CreatureCompareModal';
import { useDebounce } from '../hooks/useDebounce';
import { apiClient, ApiHttpError } from '../services/apiClient';
import { useConfirm } from '../context/ConfirmContext';
import { useToast } from '../context/ToastContext';
import { getLocalizedErrorMessage } from '../utils/errorMessages';
import {
  parseBestiaryImportJson,
  MAX_BESTIARY_IMPORT_FILE_BYTES,
  MAX_BESTIARY_IMPORT_CREATURES,
  BESTIARY_IMPORT_CHUNK_SIZE,
} from '../utils/bestiaryImport';

const CREATURES_PAGE_SIZE = 48;

export interface BestiaryViewProps {
  creatures: CreatureResponseDto[];
  allMasteries: WeaponMasteryResponseDto[];
  isCreateModalOpen: boolean;
  onCloseCreateModal: () => void;
  onCreateCreature: (data: CreateCreatureRequestDto) => Promise<void>;
  onDeleteCreature: (id: string, name: string) => Promise<void>;
  onAddAction: (creatureId: string, data: CreateActionRequestDto) => Promise<void>;
  onLearnMastery: (creatureId: string, masteryId: string) => Promise<void>;
  onCreatureUpdated?: (updated: CreatureResponseDto) => void;
  onCreaturesImported?: (created: CreatureResponseDto[]) => void;
}

const CREATURE_SIZES: CreatureSize[] = ['Tiny', 'Small', 'Medium', 'Large', 'Huge', 'Gargantuan'];

const CREATURE_TYPES: CreatureType[] = [
  'Aberration',
  'Beast',
  'Celestial',
  'Construct',
  'Dragon',
  'Elemental',
  'Fey',
  'Fiend',
  'Giant',
  'Humanoid',
  'Monstrosity',
  'Ooze',
  'Plant',
  'Undead',
];

/**
 * Vista principal del Bestiario: listado, filtrado multidimensional y modales tácticos.
 */
export const BestiaryView: React.FC<BestiaryViewProps> = ({
  creatures,
  allMasteries,
  isCreateModalOpen,
  onCloseCreateModal,
  onCreateCreature,
  onDeleteCreature,
  onAddAction,
  onLearnMastery,
  onCreatureUpdated,
  onCreaturesImported,
}) => {
  const { t } = useTranslation();
  const confirm = useConfirm();
  const { showToast } = useToast();

  const [armors, setArmors] = useState<ArmorDto[]>([]);
  const [searchTerm, setSearchTerm] = useState('');
  const debouncedSearchTerm = useDebounce(searchTerm, 300);
  const [selectedSize, setSelectedSize] = useState<string>('');
  const [selectedType, setSelectedType] = useState<string>('');
  const [selectedCrRange, setSelectedCrRange] = useState<string>('');
  const [sortBy, setSortBy] = useState<string>('name-asc');
  const [isCompareModalOpen, setIsCompareModalOpen] = useState<boolean>(false);
  const [isImportingJson, setIsImportingJson] = useState<boolean>(false);
  const [importProgress, setImportProgress] = useState<{
    currentBatch: number;
    totalBatches: number;
    importedSoFar: number;
  } | null>(null);
  const [importFeedback, setImportFeedback] = useState<{ type: 'success' | 'error'; message: string } | null>(null);
  const importFileInputRef = useRef<HTMLInputElement | null>(null);
  const importAbortRef = useRef<AbortController | null>(null);
  const [currentPage, setCurrentPage] = useState<number>(1);

  const [searchResults, setSearchResults] = useState<CreatureResponseDto[] | null>(null);
  const [isSearching, setIsSearching] = useState<boolean>(false);
  const [searchError, setSearchError] = useState<string | null>(null);
  const [searchRetryTick, setSearchRetryTick] = useState<number>(0);

  const [selectedCreatureId, setSelectedCreatureId] = useState<string | null>(null);
  const [selectedCreatureSnapshot, setSelectedCreatureSnapshot] = useState<CreatureResponseDto | null>(null);
  const [actionModalCreature, setActionModalCreature] = useState<CreatureResponseDto | null>(null);

  const selectedCreature = useMemo(() => {
    if (!selectedCreatureId) return null;
    return (
      creatures.find((c) => c.id === selectedCreatureId) ??
      searchResults?.find((c) => c.id === selectedCreatureId) ??
      selectedCreatureSnapshot
    );
  }, [selectedCreatureId, creatures, searchResults, selectedCreatureSnapshot]);

  const setSelectedCreature = (creature: CreatureResponseDto | null) => {
    setSelectedCreatureId(creature ? creature.id : null);
    setSelectedCreatureSnapshot(creature);
  };

  useEffect(() => {
    if (typeof apiClient.getArmors !== 'function') return;
    const controller = new AbortController();
    apiClient
      .getArmors(controller.signal)
      .then((list) => setArmors(list))
      .catch(() => {
        // Fallback silencioso si falla la carga inicial de armaduras
      });
    return () => controller.abort();
  }, []);

  const handleEquipCreature = async (creatureId: string, request: EquipItemsRequestDto) => {
    const updated = await apiClient.equipCreature(creatureId, request);
    if (updated) {
      setSelectedCreatureSnapshot(updated);
      setSearchResults((prev) =>
        prev ? prev.map((c) => (c.id === updated.id ? updated : c)) : prev
      );
      onCreatureUpdated?.(updated);
    }
  };

  // Efecto reactivo de búsqueda asíncrona con Lazy Ingestion y debounce de ~300ms
  useEffect(() => {
    const trimmed = debouncedSearchTerm.trim();
    if (!trimmed) {
      setSearchResults(null);
      setSearchError(null);
      setIsSearching(false);
      return;
    }

    const controller = new AbortController();
    setIsSearching(true);
    setSearchError(null);

    apiClient
      .searchCreatures(trimmed, controller.signal)
      .then((data) => {
        if (!controller.signal.aborted) {
          setSearchResults(data);
        }
      })
      .catch((err) => {
        if (!controller.signal.aborted && err?.name !== 'AbortError') {
          console.error('Error buscando criaturas:', err);
          setSearchResults(null);
          setSearchError(
            getLocalizedErrorMessage(
              err,
              (key, fallback) => t(key, { defaultValue: fallback }),
              'errors.loadFailed'
            ).message
          );
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setIsSearching(false);
        }
      });

    return () => {
      controller.abort();
    };
  }, [debouncedSearchTerm, searchRetryTick, t]);

  // Normalizador de texto tolerante a tildes y mayúsculas
  const normalize = (val: string | undefined | null) =>
    (val || '')
      .toLowerCase()
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .trim();

  // Filtrado reactivo conectando la respuesta de la API con los filtros de tamaño y tipo
  const filteredCreatures = useMemo(() => {
    const term = normalize(searchTerm);
    const targetSize = normalize(selectedSize);
    const targetType = normalize(selectedType);

    const baseList = searchResults !== null ? searchResults : creatures;

    const filtered = baseList.filter((c) => {
      const nameMatch = normalize(c.name).includes(term);
      const typeTextMatch = normalize(c.type).includes(term);
      const alignmentMatch = normalize(c.alignment).includes(term);
      const actionMatch = c.actions?.some((a) => normalize(a.name).includes(term));
      const matchesSearch = !term || nameMatch || typeTextMatch || alignmentMatch || actionMatch;

      const matchesSize = !targetSize || normalize(c.size) === targetSize;
      const matchesType = !targetType || normalize(c.type) === targetType;

      let matchesCr = true;
      if (selectedCrRange === '0-1') matchesCr = c.challengeRating <= 1;
      else if (selectedCrRange === '2-4') matchesCr = c.challengeRating >= 2 && c.challengeRating <= 4;
      else if (selectedCrRange === '5-10') matchesCr = c.challengeRating >= 5 && c.challengeRating <= 10;
      else if (selectedCrRange === '11+') matchesCr = c.challengeRating >= 11;

      return matchesSearch && matchesSize && matchesType && matchesCr;
    });

    return [...filtered].sort((a, b) => {
      switch (sortBy) {
        case 'cr-asc':
          return a.challengeRating - b.challengeRating || a.name.localeCompare(b.name);
        case 'cr-desc':
          return b.challengeRating - a.challengeRating || a.name.localeCompare(b.name);
        case 'hp-desc':
          return b.hitPoints.max - a.hitPoints.max || a.name.localeCompare(b.name);
        case 'ac-desc':
          return b.effectiveArmorClass - a.effectiveArmorClass || a.name.localeCompare(b.name);
        case 'name-asc':
        default:
          return a.name.localeCompare(b.name);
      }
    });
  }, [creatures, searchResults, searchTerm, selectedSize, selectedType, selectedCrRange, sortBy]);

  const handleClearFilters = () => {
    setSearchTerm('');
    setSelectedSize('');
    setSelectedType('');
    setSelectedCrRange('');
    setSortBy('name-asc');
  };

  const handleDeleteWithConfirm = async (id: string, name: string) => {
    const confirmed = await confirm({
      message: t('bestiary.confirmDelete', { name }),
      variant: 'danger',
    });
    if (!confirmed) return;

    try {
      await onDeleteCreature(id, name);
      setSearchResults((prev) => (prev ? prev.filter((c) => c.id !== id) : null));
      if (selectedCreature?.id === id) {
        setSelectedCreature(null);
      }
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message: err instanceof Error ? err.message : t('errors.actionFailed', 'No se pudo completar la operación.'),
        correlationId: err instanceof ApiHttpError ? err.correlationId : undefined,
      });
    }
  };

  const handleOpenAddActionFromDetail = (creature: CreatureResponseDto) => {
    setActionModalCreature(creature);
  };

  const handleActionSubmit = async (creatureId: string, data: CreateActionRequestDto) => {
    try {
      await onAddAction(creatureId, data);
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message: err instanceof Error ? err.message : t('errors.actionFailed', 'No se pudo completar la operación.'),
        correlationId: err instanceof ApiHttpError ? err.correlationId : undefined,
      });
      throw err;
    }
  };

  const handleLearnMasteryAndSync = async (creatureId: string, masteryId: string) => {
    try {
      await onLearnMastery(creatureId, masteryId);
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message: err instanceof Error ? err.message : t('errors.actionFailed', 'No se pudo completar la operación.'),
        correlationId: err instanceof ApiHttpError ? err.correlationId : undefined,
      });
    }
  };

  const handleImportBestiaryJson = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;

    if (file.size > MAX_BESTIARY_IMPORT_FILE_BYTES) {
      const msg = t('bestiary.importFileTooLarge', {
        maxMb: Math.round(MAX_BESTIARY_IMPORT_FILE_BYTES / (1024 * 1024)),
        defaultValue: 'El archivo supera el límite máximo de 5 MB.',
      });
      setImportFeedback({ type: 'error', message: msg });
      showToast({ type: 'error', message: msg });
      return;
    }

    const controller = new AbortController();
    importAbortRef.current = controller;
    setIsImportingJson(true);
    setImportFeedback(null);
    setImportProgress(null);

    let importedCount = 0;
    let updatedCount = 0;
    let failedCount = 0;

    try {
      const text = await file.text();
      const parsed = parseBestiaryImportJson(text);
      if (parsed.errorCode === 'MAX_CREATURES_EXCEEDED') {
        const msg = t('bestiary.importTooManyCreatures', {
          max: MAX_BESTIARY_IMPORT_CREATURES,
          defaultValue: `El archivo supera el límite máximo de ${MAX_BESTIARY_IMPORT_CREATURES} criaturas por importación.`,
        });
        setImportFeedback({ type: 'error', message: msg });
        showToast({ type: 'error', message: msg });
        return;
      }

      if (parsed.error || parsed.creatures.length === 0) {
        setImportFeedback({
          type: 'error',
          message: parsed.error || t('bestiary.importJsonError', 'No se pudo importar el archivo JSON.'),
        });
        return;
      }

      const useBulkEndpoint =
        typeof onCreaturesImported === 'function' &&
        typeof apiClient.bulkImportCreatures === 'function';

      if (useBulkEndpoint) {
        const totalBatches = Math.ceil(parsed.creatures.length / BESTIARY_IMPORT_CHUNK_SIZE);
        for (let batchIdx = 0; batchIdx < totalBatches; batchIdx += 1) {
          if (controller.signal.aborted) break;
          setImportProgress({
            currentBatch: batchIdx + 1,
            totalBatches,
            importedSoFar: importedCount + updatedCount,
          });

          const chunk = parsed.creatures.slice(
            batchIdx * BESTIARY_IMPORT_CHUNK_SIZE,
            (batchIdx + 1) * BESTIARY_IMPORT_CHUNK_SIZE
          );
          const batchResult = await apiClient.bulkImportCreatures(chunk, controller.signal);
          importedCount += batchResult.inserted;
          updatedCount += batchResult.updated ?? 0;
          failedCount += batchResult.failed;
          if (batchResult.creatures.length > 0) {
            onCreaturesImported(batchResult.creatures);
          }
        }
      } else {
        for (let idx = 0; idx < parsed.creatures.length; idx += 1) {
          if (controller.signal.aborted) break;
          await onCreateCreature(parsed.creatures[idx]);
          importedCount += 1;
        }
      }

      setSearchTerm('');
      setSearchResults(null);
      setCurrentPage(1);

      const totalSaved = importedCount + updatedCount;
      if (controller.signal.aborted) {
        setImportFeedback({
          type: 'error',
          message: t('bestiary.importCancelled', {
            imported: totalSaved,
            defaultValue: 'Importación cancelada ({{imported}} criatura(s) guardadas).',
          }),
        });
        return;
      }

      const totalNotImported = parsed.skipped + failedCount;
      setImportFeedback({
        type: failedCount > 0 && totalSaved === 0 ? 'error' : 'success',
        message:
          failedCount > 0
            ? t('bestiary.importPartialSummary', {
                imported: totalSaved,
                failed: failedCount,
                defaultValue: 'Se importaron {{imported}} criatura(s) con {{failed}} error(es).',
              })
            : updatedCount > 0
            ? t('bestiary.importUpsertSummary', {
                inserted: importedCount,
                updated: updatedCount,
                defaultValue: 'Se importaron {{inserted}} criatura(s) nueva(s) y se actualizaron {{updated}} existente(s).',
              })
            : totalNotImported > 0
            ? t('bestiary.importJsonSuccessSkipped', {
                imported: importedCount,
                skipped: totalNotImported,
                defaultValue: 'Se importaron {{imported}} criatura(s) ({{skipped}} omitidas).',
              })
            : t('bestiary.importJsonSuccess', {
                imported: importedCount,
                defaultValue: 'Se importaron {{imported}} criatura(s) al Bestiario.',
              }),
      });
    } catch (err: unknown) {
      if (controller.signal.aborted || (err instanceof Error && err.name === 'AbortError')) {
        setImportFeedback({
          type: 'error',
          message: t('bestiary.importCancelled', {
            imported: importedCount,
            defaultValue: 'Importación cancelada ({{imported}} criatura(s) guardadas).',
          }),
        });
        return;
      }

      const resolved = getLocalizedErrorMessage(
        err,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'bestiary.importJsonError'
      );
      setImportFeedback({ type: 'error', message: resolved.message });
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId: resolved.correlationId ?? (err instanceof ApiHttpError ? err.correlationId : undefined),
      });
    } finally {
      importAbortRef.current = null;
      setIsImportingJson(false);
      setImportProgress(null);
    }
  };

  const totalPages = Math.max(1, Math.ceil(filteredCreatures.length / CREATURES_PAGE_SIZE));
  const safePage = Math.min(currentPage, totalPages);
  const pageStartIndex = (safePage - 1) * CREATURES_PAGE_SIZE;
  const paginatedCreatures = filteredCreatures.slice(
    pageStartIndex,
    pageStartIndex + CREATURES_PAGE_SIZE
  );

  return (
    <section className="bestiary-section">
      {/* Barra de Búsqueda y Filtros */}
      <div className="bestiary-controls">
        <div className="search-bar-wrapper">
          <span className="search-icon">🔍</span>
          <input
            id="creature-search-input"
            type="text"
            className="search-input"
            placeholder={t('bestiary.searchPlaceholder')}
            value={searchTerm}
            onChange={(e) => {
              setSearchTerm(e.target.value);
              setCurrentPage(1);
            }}
          />
          {isSearching && (
            <span
              id="creature-search-spinner"
              className="spinner-inline search-spinner"
              style={{ marginRight: '8px' }}
              title={t('bestiary.searchingSrd', 'Buscando e ingiriendo desde Open5e SRD...')}
              aria-label={t('bestiary.searchingCreatures', 'Buscando criaturas...')}
            />
          )}
          {searchTerm && !isSearching && (
            <button
              type="button"
              className="clear-search-btn"
              onClick={() => setSearchTerm('')}
            >
              ✕
            </button>
          )}
        </div>

        <div className="filter-dropdowns">
          <select
            id="filter-type-select"
            className="filter-select"
            value={selectedType}
            onChange={(e) => setSelectedType(e.target.value)}
          >
            <option value="">{t('bestiary.filterType')}</option>
            {CREATURE_TYPES.map((type) => (
              <option key={type} value={type}>{type}</option>
            ))}
          </select>

          <select
            id="filter-size-select"
            className="filter-select"
            value={selectedSize}
            onChange={(e) => setSelectedSize(e.target.value)}
          >
            <option value="">{t('bestiary.filterSize')}</option>
            {CREATURE_SIZES.map((size) => (
              <option key={size} value={size}>{size}</option>
            ))}
          </select>

          <select
            id="filter-cr-select"
            className="filter-select"
            aria-label={t('bestiary.filterCr', 'Todos los CR')}
            value={selectedCrRange}
            onChange={(e) => setSelectedCrRange(e.target.value)}
          >
            <option value="">{t('bestiary.filterCr', 'Todos los CR')}</option>
            <option value="0-1">CR 0 – 1</option>
            <option value="2-4">CR 2 – 4</option>
            <option value="5-10">CR 5 – 10</option>
            <option value="11+">CR 11+</option>
          </select>

          <select
            id="sort-creatures-select"
            className="filter-select"
            aria-label={t('bestiary.sortBy', 'Ordenar por')}
            value={sortBy}
            onChange={(e) => setSortBy(e.target.value)}
          >
            <option value="name-asc">{t('bestiary.sortNameAsc', 'Nombre (A–Z)')}</option>
            <option value="cr-asc">{t('bestiary.sortCrAsc', 'CR (Menor a Mayor)')}</option>
            <option value="cr-desc">{t('bestiary.sortCrDesc', 'CR (Mayor a Menor)')}</option>
            <option value="hp-desc">{t('bestiary.sortHpDesc', 'HP (Mayor a Menor)')}</option>
            <option value="ac-desc">{t('bestiary.sortAcDesc', 'CA (Mayor a Menor)')}</option>
          </select>

          {creatures.length >= 2 && (
            <button
              type="button"
              id="open-compare-creatures-btn"
              className="btn btn-secondary btn-sm"
              onClick={() => setIsCompareModalOpen(true)}
            >
              ⚖️ {t('bestiary.compareBtn', 'Comparar')}
            </button>
          )}

          {filteredCreatures.length > 0 && (
            <button
              type="button"
              id="export-bestiary-json-btn"
              className="btn btn-secondary btn-sm"
              onClick={() => {
                const payload = JSON.stringify(
                  {
                    exportedAt: new Date().toISOString(),
                    count: filteredCreatures.length,
                    creatures: filteredCreatures,
                  },
                  null,
                  2
                );
                const blob = new Blob([payload], { type: 'application/json;charset=utf-8' });
                const url = URL.createObjectURL(blob);
                const a = document.createElement('a');
                a.href = url;
                a.download = `sparnarok-bestiary-${filteredCreatures.length}.json`;
                a.click();
                URL.revokeObjectURL(url);
              }}
            >
              ⬇ {t('bestiary.exportJsonBtn', 'Exportar JSON')}
            </button>
          )}

          <input
            ref={importFileInputRef}
            id="import-bestiary-json-input"
            type="file"
            accept=".json,application/json"
            style={{ display: 'none' }}
            onChange={handleImportBestiaryJson}
          />
          <button
            type="button"
            id="import-bestiary-json-btn"
            className="btn btn-secondary btn-sm"
            disabled={isImportingJson}
            onClick={() => importFileInputRef.current?.click()}
          >
            ⬆ {isImportingJson ? t('common.saving', 'Importando...') : t('bestiary.importJsonBtn', 'Importar JSON')}
          </button>

          {(searchTerm || selectedSize || selectedType || selectedCrRange || sortBy !== 'name-asc') && (
            <button
              type="button"
              id="clear-filters-btn"
              className="btn btn-outline btn-sm btn-clear-filters"
              onClick={handleClearFilters}
            >
              {t('bestiary.clearFilters')}
            </button>
          )}
        </div>
      </div>

      <div className="bestiary-count-bar">
        <span>{t('bestiary.totalCount', { count: filteredCreatures.length })}</span>
        {importFeedback && (
          <span
            id="bestiary-import-feedback"
            role="status"
            style={{
              marginLeft: '12px',
              fontSize: '0.85rem',
              color: importFeedback.type === 'error' ? '#f87171' : '#4ade80',
              fontWeight: 600,
            }}
          >
            {importFeedback.type === 'error' ? '⚠️ ' : '✓ '}
            {importFeedback.message}
          </span>
        )}
        {importProgress && (
          <span className="bestiary-import-progress" data-testid="bestiary-import-progress" role="status">
            <span className="spinner-inline" style={{ width: '0.75rem', height: '0.75rem' }} />
            {t('bestiary.importProgress', {
              current: importProgress.currentBatch,
              total: importProgress.totalBatches,
              imported: importProgress.importedSoFar,
              defaultValue: 'Importando lote {{current}} de {{total}} ({{imported}} cargadas)...',
            })}
            <button
              type="button"
              id="cancel-bestiary-import-btn"
              className="btn btn-outline btn-xs"
              onClick={() => importAbortRef.current?.abort()}
            >
              {t('bestiary.cancelImport', 'Cancelar')}
            </button>
          </span>
        )}
        {isSearching && (
          <span className="search-loading-indicator" style={{ marginLeft: '12px', fontSize: '0.85rem', color: 'var(--color-gold)' }}>
            <span className="spinner-inline" style={{ width: '0.75rem', height: '0.75rem', marginRight: '6px' }} />
            {t('bestiary.searchingSrd', 'Buscando e ingiriendo criaturas desde Open5e SRD...')}
          </span>
        )}
      </div>

      {searchError && (
        <div
          className="form-error-banner"
          role="alert"
          data-testid="bestiary-search-error"
          style={{
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'space-between',
            gap: '0.75rem',
            marginBottom: '1rem',
          }}
        >
          <span>⚠️ {searchError}</span>
          <button
            type="button"
            id="bestiary-search-retry-btn"
            className="btn btn-secondary btn-sm"
            onClick={() => setSearchRetryTick((prev) => prev + 1)}
          >
            {t('common.retry', 'Reintentar')}
          </button>
        </div>
      )}

      {/* Grid de Criaturas */}
      {isSearching && filteredCreatures.length === 0 ? (
        <div className="empty-state-box" id="creatures-loading-box">
          <span className="spinner-inline" style={{ width: '2.5rem', height: '2.5rem', marginBottom: '1rem' }} />
          <p className="empty-title">{t('bestiary.searchingCodex', 'Consultando Códice y traduciendo criaturas de Open5e SRD...')}</p>
        </div>
      ) : filteredCreatures.length === 0 ? (
        <div className="empty-state-box">
          <div className="empty-icon">📜</div>
          <p className="empty-title">{t('bestiary.emptyState')}</p>
        </div>
      ) : (
        <>
          <div className="creatures-grid">
            {paginatedCreatures.map((creature) => (
              <CreatureCard
                key={creature.id}
                creature={creature}
                onSelect={(c) => setSelectedCreature(c)}
                onDelete={handleDeleteWithConfirm}
              />
            ))}
          </div>

          {totalPages > 1 && (
            <nav
              className="bestiary-pagination"
              data-testid="bestiary-pagination"
              aria-label={t('app.nav.bestiary', 'Bestiario')}
            >
              <button
                type="button"
                id="bestiary-prev-page-btn"
                className="btn btn-secondary btn-sm"
                disabled={safePage <= 1}
                onClick={() => setCurrentPage((p) => Math.max(1, p - 1))}
              >
                {t('bestiary.paginationPrev', '← Anterior')}
              </button>
              <span className="bestiary-pagination-status" data-testid="bestiary-pagination-status">
                {t('bestiary.paginationStatus', {
                  page: safePage,
                  totalPages,
                  from: pageStartIndex + 1,
                  to: Math.min(pageStartIndex + CREATURES_PAGE_SIZE, filteredCreatures.length),
                  total: filteredCreatures.length,
                  defaultValue: 'Página {{page}} de {{totalPages}} (mostrando {{from}}–{{to}} de {{total}})',
                })}
              </span>
              <button
                type="button"
                id="bestiary-next-page-btn"
                className="btn btn-secondary btn-sm"
                disabled={safePage >= totalPages}
                onClick={() => setCurrentPage((p) => Math.min(totalPages, p + 1))}
              >
                {t('bestiary.paginationNext', 'Siguiente →')}
              </button>
            </nav>
          )}
        </>
      )}

      {/* Modal Ficha Táctica Detallada */}
      <CreatureDetailModal
        creature={selectedCreature}
        allMasteries={allMasteries}
        armors={armors}
        onClose={() => setSelectedCreature(null)}
        onOpenAddAction={handleOpenAddActionFromDetail}
        onDuplicateCreature={async (source) => {
          await onCreateCreature({
            name: `${source.name} (${t('bestiary.copySuffix', 'Copia')})`,
            size: source.size,
            type: source.type,
            alignment: source.alignment,
            challengeRating: source.challengeRating,
            speedFeet: source.speedFeet,
            maxHitPoints: source.hitPoints.max,
            armorClassBase: source.armorClass.base,
            shieldBonus: source.armorClass.shieldBonus,
            allowsDexterityModifier: source.armorClass.allowsDexterityModifier,
            maxDexterityModifier: source.armorClass.maxDexterityModifier,
            strength: source.abilityScores.strength,
            dexterity: source.abilityScores.dexterity,
            constitution: source.abilityScores.constitution,
            intelligence: source.abilityScores.intelligence,
            wisdom: source.abilityScores.wisdom,
            charisma: source.abilityScores.charisma,
          });
          if (searchResults !== null) {
            setSearchTerm('');
            setSearchResults(null);
          }
          setSelectedCreature(null);
        }}
        onLearnMastery={handleLearnMasteryAndSync}
        onEquipCreature={handleEquipCreature}
      />

      {/* Modal de Creación de Criatura */}
      <CreatureFormModal
        isOpen={isCreateModalOpen}
        onClose={onCloseCreateModal}
        onSubmit={onCreateCreature}
      />

      {/* Modal para Añadir Acción */}
      <ActionFormModal
        creature={actionModalCreature}
        allMasteries={allMasteries}
        isOpen={actionModalCreature !== null}
        onClose={() => setActionModalCreature(null)}
        onSubmit={handleActionSubmit}
      />

      {/* Modal Comparador de Criaturas */}
      <CreatureCompareModal
        isOpen={isCompareModalOpen}
        creatures={
          searchResults !== null
            ? Array.from(new Map([...creatures, ...searchResults].map((c) => [c.id, c])).values())
            : creatures
        }
        onClose={() => setIsCompareModalOpen(false)}
      />
    </section>
  );
};
