import React, { useState, useMemo, useEffect } from 'react';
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
import { useDebounce } from '../hooks/useDebounce';
import { apiClient } from '../services/apiClient';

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
}) => {
  const { t } = useTranslation();

  const [armors, setArmors] = useState<ArmorDto[]>([]);
  const [searchTerm, setSearchTerm] = useState('');
  const debouncedSearchTerm = useDebounce(searchTerm, 300);
  const [selectedSize, setSelectedSize] = useState<string>('');
  const [selectedType, setSelectedType] = useState<string>('');

  const [searchResults, setSearchResults] = useState<CreatureResponseDto[] | null>(null);
  const [isSearching, setIsSearching] = useState<boolean>(false);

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
      setIsSearching(false);
      return;
    }

    const controller = new AbortController();
    setIsSearching(true);

    apiClient
      .searchCreatures(trimmed, controller.signal)
      .then((data) => {
        setSearchResults(data);
      })
      .catch((err) => {
        if (err?.name !== 'AbortError') {
          console.error('Error buscando criaturas:', err);
        }
      })
      .finally(() => {
        setIsSearching(false);
      });

    return () => {
      controller.abort();
    };
  }, [debouncedSearchTerm]);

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

    return baseList.filter((c) => {
      const nameMatch = normalize(c.name).includes(term);
      const typeTextMatch = normalize(c.type).includes(term);
      const alignmentMatch = normalize(c.alignment).includes(term);
      const actionMatch = c.actions?.some((a) => normalize(a.name).includes(term));
      const matchesSearch = !term || nameMatch || typeTextMatch || alignmentMatch || actionMatch;

      const matchesSize = !targetSize || normalize(c.size) === targetSize;
      const matchesType = !targetType || normalize(c.type) === targetType;

      return matchesSearch && matchesSize && matchesType;
    });
  }, [creatures, searchResults, searchTerm, selectedSize, selectedType]);

  const handleClearFilters = () => {
    setSearchTerm('');
    setSelectedSize('');
    setSelectedType('');
  };

  const handleDeleteWithConfirm = async (id: string, name: string) => {
    if (window.confirm(t('bestiary.confirmDelete', { name }))) {
      await onDeleteCreature(id, name);
      setSearchResults((prev) => (prev ? prev.filter((c) => c.id !== id) : null));
      if (selectedCreature?.id === id) {
        setSelectedCreature(null);
      }
    }
  };

  const handleOpenAddActionFromDetail = (creature: CreatureResponseDto) => {
    setActionModalCreature(creature);
  };

  const handleActionSubmit = async (creatureId: string, data: CreateActionRequestDto) => {
    await onAddAction(creatureId, data);
  };

  const handleLearnMasteryAndSync = async (creatureId: string, masteryId: string) => {
    await onLearnMastery(creatureId, masteryId);
  };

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
            onChange={(e) => setSearchTerm(e.target.value)}
          />
          {isSearching && (
            <span
              id="creature-search-spinner"
              className="spinner-inline search-spinner"
              style={{ marginRight: '8px' }}
              title="Buscando e ingiriendo desde Open5e SRD..."
              aria-label="Buscando criaturas..."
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

          {(searchTerm || selectedSize || selectedType) && (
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
        {isSearching && (
          <span className="search-loading-indicator" style={{ marginLeft: '12px', fontSize: '0.85rem', color: 'var(--color-gold)' }}>
            <span className="spinner-inline" style={{ width: '0.75rem', height: '0.75rem', marginRight: '6px' }} />
            Buscando e ingiriendo criaturas desde Open5e SRD...
          </span>
        )}
      </div>

      {/* Grid de Criaturas */}
      {isSearching && filteredCreatures.length === 0 ? (
        <div className="empty-state-box" id="creatures-loading-box">
          <span className="spinner-inline" style={{ width: '2.5rem', height: '2.5rem', marginBottom: '1rem' }} />
          <p className="empty-title">Consultando Códice y traduciendo criaturas de Open5e SRD...</p>
        </div>
      ) : filteredCreatures.length === 0 ? (
        <div className="empty-state-box">
          <div className="empty-icon">📜</div>
          <p className="empty-title">{t('bestiary.emptyState')}</p>
        </div>
      ) : (
        <div className="creatures-grid">
          {filteredCreatures.map((creature) => (
            <CreatureCard
              key={creature.id}
              creature={creature}
              onSelect={(c) => setSelectedCreature(c)}
              onDelete={handleDeleteWithConfirm}
            />
          ))}
        </div>
      )}

      {/* Modal Ficha Táctica Detallada */}
      <CreatureDetailModal
        creature={selectedCreature}
        allMasteries={allMasteries}
        armors={armors}
        onClose={() => setSelectedCreature(null)}
        onOpenAddAction={handleOpenAddActionFromDetail}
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
    </section>
  );
};
