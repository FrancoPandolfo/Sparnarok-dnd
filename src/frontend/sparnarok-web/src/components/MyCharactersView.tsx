import React, { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { apiClient, ApiHttpError } from '../services/apiClient';
import { useConfirm } from '../context/ConfirmContext';
import { useToast } from '../context/ToastContext';
import { CustomHeroModal } from './CustomHeroModal';
import { buildHeroTemplateJson, downloadHeroJsonFile, exportHeroToJson } from '../utils/characterImport';
import { creatureToHeroRequest, downloadHeroPdfFile } from '../utils/heroPdfExport';
import type { CreatureResponseDto } from '../types/dnd';
import type { PartyResponseDto } from '../types/partyEncounter';

export interface MyCharactersViewProps {
  creatures: CreatureResponseDto[];
  parties: PartyResponseDto[];
  currentUserId?: string | null;
  onHeroSaved: (hero: CreatureResponseDto) => void;
  onDeleteHero: (id: string, name: string) => Promise<void>;
  onPartyUpdated: (party: PartyResponseDto) => void;
}

/**
 * Vista dedicada "Mis Personajes": agrupa los personajes propios (PCs) por Party
 * más un bloque independiente "Sin Party asignada", permitiendo crear/editar/importar
 * personajes sin Party obligatoria y asignarlos o desvincularlos en cualquier momento.
 */
export const MyCharactersView: React.FC<MyCharactersViewProps> = ({
  creatures,
  parties,
  currentUserId,
  onHeroSaved,
  onDeleteHero,
  onPartyUpdated,
}) => {
  const { t } = useTranslation();
  const confirm = useConfirm();
  const { showToast } = useToast();

  const [isHeroModalOpen, setIsHeroModalOpen] = useState(false);
  const [editingHero, setEditingHero] = useState<CreatureResponseDto | null>(null);
  const [prefillLinkPartyId, setPrefillLinkPartyId] = useState<string | null>(null);
  const [prefillHeroName, setPrefillHeroName] = useState<string | null>(null);
  const [assignSelection, setAssignSelection] = useState<Record<string, string>>({});
  const [busyKey, setBusyKey] = useState<string | null>(null);

  const myHeroes = useMemo(() => {
    return creatures
      .filter((c) => c.isPlayerCharacter && (!currentUserId || !c.ownerUserId || c.ownerUserId === currentUserId))
      .sort((a, b) => a.name.localeCompare(b.name));
  }, [creatures, currentUserId]);

  const myHeroById = useMemo(() => {
    const map = new Map<string, CreatureResponseDto>();
    for (const h of myHeroes) {
      map.set(h.id, h);
    }
    return map;
  }, [myHeroes]);

  const { partyGroups, unassignedHeroes } = useMemo(() => {
    const assignedHeroIds = new Set<string>();
    const groups: Array<{ party: PartyResponseDto; heroes: CreatureResponseDto[] }> = [];

    for (const party of parties) {
      const partyHeroes: CreatureResponseDto[] = [];
      for (const m of party.members ?? []) {
        const owned = myHeroById.get(m.id);
        if (owned) {
          partyHeroes.push(owned);
          assignedHeroIds.add(owned.id);
        }
      }
      if (partyHeroes.length > 0) {
        groups.push({ party, heroes: partyHeroes });
      }
    }

    const unassigned = myHeroes.filter((h) => !assignedHeroIds.has(h.id));
    return { partyGroups: groups, unassignedHeroes: unassigned };
  }, [myHeroes, myHeroById, parties]);

  // Partys donde el usuario se unió solo por nombre (inGameName) y todavía no vinculó ninguna ficha propia
  const pendingPartySlots = useMemo(() => {
    if (!currentUserId) return [];
    const slots: Array<{ party: PartyResponseDto; inGameName: string }> = [];
    for (const party of parties) {
      const membership = party.partyMembers?.find((pm) => pm.userId === currentUserId);
      const inGameName = membership?.inGameName?.trim() || '';
      if (!inGameName) continue;
      const hasAnyOwnedHero = (party.members ?? []).some((m) => myHeroById.has(m.id));
      if (!hasAnyOwnedHero) {
        slots.push({ party, inGameName });
      }
    }
    return slots;
  }, [parties, currentUserId, myHeroById]);

  const handleAssignToParty = async (hero: CreatureResponseDto, partyId: string) => {
    if (!partyId) return;
    const key = `assign:${hero.id}:${partyId}`;
    setBusyKey(key);
    try {
      const updatedParty = await apiClient.assignCharacterToParty(partyId, hero.id);
      onPartyUpdated(updatedParty);
      setAssignSelection((prev) => ({ ...prev, [hero.id]: '' }));
      showToast({
        type: 'success',
        message: t('myCharacters.assignedSuccess', {
          hero: hero.name,
          party: updatedParty.name,
          defaultValue: `${hero.name} asignado a "${updatedParty.name}".`,
        }),
      });
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message:
          err instanceof Error
            ? err.message
            : t('myCharacters.assignError', 'No se pudo asignar el personaje a la Party.'),
        correlationId: err instanceof ApiHttpError ? err.correlationId : undefined,
      });
    } finally {
      setBusyKey(null);
    }
  };

  const handleRemoveFromParty = async (party: PartyResponseDto, hero: CreatureResponseDto) => {
    const confirmed = await confirm({
      message: t('myCharacters.confirmUnassign', {
        hero: hero.name,
        party: party.name,
        defaultValue: `¿Quitar a "${hero.name}" de la Party "${party.name}"? El personaje no se eliminará.`,
      }),
    });
    if (!confirmed) return;

    const key = `remove:${party.id}:${hero.id}`;
    setBusyKey(key);
    try {
      const updatedParty = await apiClient.removeCharacterFromParty(party.id, hero.id);
      onPartyUpdated(updatedParty);
      showToast({
        type: 'success',
        message: t('myCharacters.unassignedSuccess', {
          hero: hero.name,
          party: party.name,
          defaultValue: `${hero.name} desvinculado de "${party.name}".`,
        }),
      });
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message:
          err instanceof Error
            ? err.message
            : t('myCharacters.unassignError', 'No se pudo desvincular el personaje de la Party.'),
        correlationId: err instanceof ApiHttpError ? err.correlationId : undefined,
      });
    } finally {
      setBusyKey(null);
    }
  };

  const handleDeleteHeroWithConfirm = async (hero: CreatureResponseDto) => {
    const confirmed = await confirm({
      message: t('myCharacters.confirmDelete', {
        name: hero.name,
        defaultValue: `¿Eliminar permanentemente el personaje "${hero.name}"?`,
      }),
      variant: 'danger',
    });
    if (!confirmed) return;

    const key = `delete:${hero.id}`;
    setBusyKey(key);
    try {
      await onDeleteHero(hero.id, hero.name);
    } catch (err: unknown) {
      showToast({
        type: 'error',
        message:
          err instanceof Error
            ? err.message
            : t('errors.actionFailed', 'No se pudo completar la operación.'),
        correlationId: err instanceof ApiHttpError ? err.correlationId : undefined,
      });
    } finally {
      setBusyKey(null);
    }
  };

  const renderHeroCard = (hero: CreatureResponseDto, partyContext?: PartyResponseDto) => {
    const availableParties = parties.filter(
      (p) => !(p.members ?? []).some((m) => m.id === hero.id)
    );
    const selectedPartyId = assignSelection[hero.id] ?? availableParties[0]?.id ?? '';

    return (
      <article
        key={`${partyContext?.id ?? 'unassigned'}-${hero.id}`}
        className="creature-card my-character-card"
        data-testid={`my-character-card-${hero.id}`}
      >
        <div className="my-character-card-header">
          <div>
            <h4 className="creature-name">{hero.name}</h4>
            <p className="my-character-subtitle">
              {hero.characterSheet?.characterClass
                ? `Nv. ${hero.level ?? 1} · ${hero.characterSheet.characterClass}${
                    hero.characterSheet.subclass ? ` (${hero.characterSheet.subclass})` : ''
                  }${hero.characterSheet.species ? ` · ${hero.characterSheet.species}` : ''}`
                : t('myCharacters.levelArchetype', {
                    level: hero.level ?? 1,
                    archetype: hero.archetype || t('myCharacters.customArchetype', 'Aventurero'),
                    defaultValue: `Nivel ${hero.level ?? 1} · ${hero.archetype || 'Aventurero'}`,
                  })}
            </p>
          </div>
          {partyContext && (
            <button
              type="button"
              className="btn btn-outline btn-xs"
              data-testid={`unassign-hero-${partyContext.id}-${hero.id}`}
              disabled={busyKey === `remove:${partyContext.id}:${hero.id}`}
              onClick={() => void handleRemoveFromParty(partyContext, hero)}
              title={t('myCharacters.removeFromPartyTooltip', 'Quitar de esta Party sin eliminar el personaje')}
            >
              ✕ {t('myCharacters.removeFromParty', 'Quitar de Party')}
            </button>
          )}
        </div>

        <div className="card-vitals">
          <span>🛡️ CA {hero.effectiveArmorClass}</span>
          <span>❤️ HP {hero.hitPoints.max}</span>
          <span>⚡ {hero.speedFeet} ft</span>
          {typeof hero.expectedDpr === 'number' && <span>⚔️ {hero.expectedDpr.toFixed(1)} DPR</span>}
        </div>

        <div className="my-character-stats-strip">
          <span>STR {hero.abilityScores.strength}</span>
          <span>DEX {hero.abilityScores.dexterity}</span>
          <span>CON {hero.abilityScores.constitution}</span>
          <span>INT {hero.abilityScores.intelligence}</span>
          <span>WIS {hero.abilityScores.wisdom}</span>
          <span>CHA {hero.abilityScores.charisma}</span>
        </div>

        {availableParties.length > 0 && (
          <div className="my-character-assign-row">
            <select
              className="form-select form-select-sm"
              aria-label={t('myCharacters.selectPartyToAssign', 'Seleccionar Party para asignar')}
              data-testid={`assign-party-select-${hero.id}`}
              value={selectedPartyId}
              onChange={(e) =>
                setAssignSelection((prev) => ({ ...prev, [hero.id]: e.target.value }))
              }
            >
              {availableParties.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </select>
            <button
              type="button"
              className="btn btn-secondary btn-xs"
              data-testid={`assign-party-btn-${hero.id}`}
              disabled={!selectedPartyId || busyKey === `assign:${hero.id}:${selectedPartyId}`}
              onClick={() => void handleAssignToParty(hero, selectedPartyId)}
            >
              🛡️ {t('myCharacters.assignToPartyBtn', 'Asignar a Party')}
            </button>
          </div>
        )}

        <div className="my-character-actions">
          <button
            type="button"
            className="btn btn-outline btn-xs"
            data-testid={`edit-hero-btn-${hero.id}`}
            onClick={() => {
              setEditingHero(hero);
              setIsHeroModalOpen(true);
            }}
          >
            ✏️ {t('common.edit', 'Editar')}
          </button>
          <button
            type="button"
            className="btn btn-outline btn-xs"
            data-testid={`export-hero-json-${hero.id}`}
            onClick={() => {
              const slug = hero.name.toLowerCase().replace(/[^a-z0-9]+/g, '-');
              downloadHeroJsonFile(`sparnarok-hero-${slug}.json`, exportHeroToJson(hero));
            }}
          >
            ⬇ {t('heroImport.exportJsonBtn', 'Exportar .json')}
          </button>
          <button
            type="button"
            className="btn btn-outline btn-xs"
            data-testid={`export-hero-pdf-${hero.id}`}
            onClick={() => {
              const slug = hero.name.toLowerCase().replace(/[^a-z0-9]+/g, '-');
              void downloadHeroPdfFile(`sparnarok-hero-${slug}.pdf`, creatureToHeroRequest(hero)).catch(
                (err: unknown) => {
                  showToast({
                    type: 'error',
                    message:
                      err instanceof Error
                        ? err.message
                        : t('heroImport.exportPdfError', 'No se pudo generar el PDF de la hoja de personaje.'),
                  });
                }
              );
            }}
          >
            📕 {t('heroImport.exportPdfBtn', 'Exportar .pdf')}
          </button>
          <button
            type="button"
            className="btn btn-danger btn-xs"
            disabled={busyKey === `delete:${hero.id}`}
            onClick={() => void handleDeleteHeroWithConfirm(hero)}
          >
            🗑️ {t('common.delete', 'Eliminar')}
          </button>
        </div>
      </article>
    );
  };

  return (
    <section className="my-characters-view fade-in" data-testid="my-characters-view">
      <div className="my-characters-header">
        <div>
          <h2 className="section-title">🧙 {t('myCharacters.title', 'Mis Personajes')}</h2>
          <p className="my-characters-subtitle">
            {t(
              'myCharacters.subtitle',
              'Creá o importá tus personajes (D&D Beyond PDF/JSON o JSON genérico), organizalos por Party o guardalos libres para asignar después.'
            )}
          </p>
        </div>
        <div className="my-characters-header-actions">
          <button
            type="button"
            id="my-characters-template-btn"
            className="btn btn-outline btn-sm"
            onClick={() =>
              downloadHeroJsonFile('sparnarok-hero-template.json', buildHeroTemplateJson())
            }
          >
            📄 {t('heroImport.templateBtn', 'Plantilla .json')}
          </button>
          <button
            type="button"
            id="my-characters-create-btn"
            className="btn btn-primary primary-gold"
            onClick={() => {
              setEditingHero(null);
              setPrefillLinkPartyId(null);
              setPrefillHeroName(null);
              setIsHeroModalOpen(true);
            }}
          >
            + {t('myCharacters.createOrImportBtn', 'Nuevo / Importar Personaje')}
          </button>
        </div>
      </div>

      {pendingPartySlots.length > 0 && (
        <div className="pending-party-slots-banner" data-testid="pending-party-slots-banner">
          <div className="pending-party-slots-title">
            🔗 {t('heroImport.pendingSlotBannerTitle', 'Personajes en Party sin ficha vinculada')}
          </div>
          <div className="pending-party-slots-list">
            {pendingPartySlots.map(({ party, inGameName }) => (
              <div key={party.id} className="pending-party-slot-row">
                <span>
                  {t('heroImport.pendingSlotText', {
                    party: party.name,
                    name: inGameName,
                    defaultValue: `En "${party.name}" estás registrado solo por nombre como "${inGameName}".`,
                  })}
                </span>
                <button
                  type="button"
                  className="btn btn-gold btn-xs"
                  data-testid={`create-sheet-for-slot-${party.id}`}
                  onClick={() => {
                    setEditingHero(null);
                    setPrefillLinkPartyId(party.id);
                    setPrefillHeroName(inGameName);
                    setIsHeroModalOpen(true);
                  }}
                >
                  ✨{' '}
                  {t('heroImport.createSheetForSlotBtn', {
                    name: inGameName,
                    defaultValue: `Crear ficha para "${inGameName}"`,
                  })}
                </button>
              </div>
            ))}
          </div>
        </div>
      )}

      {myHeroes.length === 0 ? (
        <div className="empty-state-box" data-testid="my-characters-empty">
          <p>
            {t(
              'myCharacters.emptyState',
              'Todavía no creaste ningún personaje. Podés armarlo manualmente en detalle o importar tu hoja de D&D Beyond / JSON.'
            )}
          </p>
          <button
            type="button"
            className="btn btn-primary primary-gold"
            onClick={() => {
              setEditingHero(null);
              setIsHeroModalOpen(true);
            }}
          >
            + {t('myCharacters.createOrImportBtn', 'Nuevo / Importar Personaje')}
          </button>
        </div>
      ) : (
        <div className="my-characters-groups">
          {partyGroups.map(({ party, heroes }) => (
            <div
              key={party.id}
              className="my-characters-group-block"
              data-testid={`characters-group-party-${party.id}`}
            >
              <h3 className="my-characters-group-title">
                🛡️ {party.name}{' '}
                <span className="my-characters-group-count">({heroes.length})</span>
              </h3>
              <div className="creatures-grid">
                {heroes.map((hero) => renderHeroCard(hero, party))}
              </div>
            </div>
          ))}

          <div
            className="my-characters-group-block"
            data-testid="unassigned-characters-section"
          >
            <h3 className="my-characters-group-title">
              🎒 {t('myCharacters.unassignedGroupTitle', 'Sin Party asignada')}{' '}
              <span className="my-characters-group-count">({unassignedHeroes.length})</span>
            </h3>
            {unassignedHeroes.length === 0 ? (
              <p className="my-characters-empty-group">
                {t(
                  'myCharacters.noUnassigned',
                  'Todos tus personajes están asignados a al menos una Party.'
                )}
              </p>
            ) : (
              <div className="creatures-grid">
                {unassignedHeroes.map((hero) => renderHeroCard(hero))}
              </div>
            )}
          </div>
        </div>
      )}

      <CustomHeroModal
        isOpen={isHeroModalOpen}
        onClose={() => {
          setIsHeroModalOpen(false);
          setEditingHero(null);
          setPrefillLinkPartyId(null);
          setPrefillHeroName(null);
        }}
        initialHero={editingHero}
        existingHeroes={myHeroes}
        parties={parties}
        currentUserId={currentUserId}
        initialLinkPartyId={prefillLinkPartyId}
        initialHeroName={prefillHeroName}
        onLinkHeroToParty={async (partyId, hero) => {
          await handleAssignToParty(hero, partyId);
        }}
        onSaveHero={apiClient.createCustomHero}
        onUpsertHero={(req) => apiClient.upsertCustomHero(req)}
        onHeroSaved={onHeroSaved}
      />
    </section>
  );
};
