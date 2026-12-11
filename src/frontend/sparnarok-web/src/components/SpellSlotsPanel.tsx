import React, { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  createSpellSlotsForPreset,
  loadSpellSlotsState,
  restoreAllSpellSlots,
  restorePactSlots,
  saveSpellSlotsState,
  toggleSpellSlot,
  type CasterType,
  type SpellSlotsState,
} from '../utils/spellSlots';

export interface SpellSlotsPanelProps {
  partyId: string;
}

/**
 * Panel colapsable para rastrear Espacios de Conjuro (D&D 2024) en tiempo real.
 * Persiste automáticamente por Party en localStorage.
 */
export const SpellSlotsPanel: React.FC<SpellSlotsPanelProps> = ({ partyId }) => {
  const { t } = useTranslation();
  const [isExpanded, setIsExpanded] = useState<boolean>(false);
  const [state, setState] = useState<SpellSlotsState>(() => loadSpellSlotsState(partyId));

  useEffect(() => {
    setState(loadSpellSlotsState(partyId));
  }, [partyId]);

  const updateState = (next: SpellSlotsState) => {
    setState(next);
    saveSpellSlotsState(partyId, next);
  };

  const slotEntries = Object.entries(state.slots)
    .map(([lvl, entry]) => ({ level: Number(lvl), ...entry }))
    .sort((a, b) => a.level - b.level);

  const totalMax = slotEntries.reduce((acc, s) => acc + s.max, 0);
  const totalAvailable = slotEntries.reduce((acc, s) => acc + (s.max - s.used), 0);

  return (
    <section
      id="spell-slots-panel"
      data-testid="spell-slots-panel"
      style={{
        marginTop: '0.9rem',
        padding: '0.75rem 1rem',
        borderRadius: '10px',
        background: 'var(--bg-panel)',
        border: '1px solid rgba(167, 139, 250, 0.28)',
        display: 'flex',
        flexDirection: 'column',
        gap: '0.65rem',
      }}
    >
      <div
        style={{
          display: 'flex',
          flexWrap: 'wrap',
          justifyContent: 'space-between',
          alignItems: 'center',
          gap: '0.5rem',
        }}
      >
        <button
          type="button"
          id="toggle-spell-slots-btn"
          className="btn btn-xs btn-secondary"
          onClick={() => setIsExpanded((prev) => !prev)}
          style={{ fontWeight: 600, fontSize: '0.82rem' }}
        >
          {isExpanded ? '▼' : '▶'} ✨ {t('liveCombat.spellSlotsTitle', 'Espacios de Conjuro (2024)')} (
          {totalAvailable}/{totalMax})
        </button>

        {isExpanded && (
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.4rem', alignItems: 'center' }}>
            <select
              id="spell-caster-type-select"
              aria-label={t('liveCombat.spellCasterType', 'Tipo de Lanzador')}
              value={state.casterType}
              onChange={(e) =>
                updateState(createSpellSlotsForPreset(e.target.value as CasterType, state.level))
              }
              style={{
                padding: '0.15rem 0.4rem',
                borderRadius: '6px',
                background: 'rgba(30, 41, 59, 0.9)',
                color: 'var(--text-primary)',
                border: '1px solid rgba(255,255,255,0.18)',
                fontSize: '0.76rem',
              }}
            >
              <option value="full">{t('liveCombat.casterFull', 'Full Caster')}</option>
              <option value="half">{t('liveCombat.casterHalf', 'Half Caster (Paladín/Explorador)')}</option>
              <option value="pact">{t('liveCombat.casterPact', 'Pact Magic (Brujo)')}</option>
            </select>

            <label
              style={{
                display: 'inline-flex',
                alignItems: 'center',
                gap: '0.25rem',
                fontSize: '0.76rem',
                color: '#cbd5e1',
              }}
            >
              {t('liveCombat.spellLevelLabel', 'Nv')}:
              <input
                id="spell-caster-level-input"
                type="number"
                min={1}
                max={20}
                value={state.level}
                onChange={(e) => {
                  const lvl = Number.parseInt(e.target.value, 10);
                  if (!Number.isNaN(lvl)) {
                    updateState(createSpellSlotsForPreset(state.casterType, lvl));
                  }
                }}
                style={{
                  width: '50px',
                  padding: '0.12rem 0.3rem',
                  borderRadius: '6px',
                  background: 'rgba(30, 41, 59, 0.9)',
                  color: 'var(--text-primary)',
                  border: '1px solid rgba(255,255,255,0.18)',
                  fontSize: '0.76rem',
                }}
              />
            </label>

            {state.casterType === 'pact' && (
              <button
                type="button"
                id="restore-pact-slots-btn"
                className="btn btn-xs btn-secondary"
                onClick={() => updateState(restorePactSlots(state))}
                style={{ fontSize: '0.74rem' }}
              >
                🏕️ {t('liveCombat.restorePactBtn', 'Desc. Corto')}
              </button>
            )}

            <button
              type="button"
              id="restore-all-slots-btn"
              className="btn btn-xs btn-secondary"
              onClick={() => updateState(restoreAllSpellSlots(state))}
              style={{ fontSize: '0.74rem' }}
            >
              🌙 {t('liveCombat.restoreAllSlotsBtn', 'Restaurar Todos')}
            </button>
          </div>
        )}
      </div>

      {isExpanded && (
        <div
          style={{
            display: 'flex',
            flexWrap: 'wrap',
            gap: '0.55rem',
          }}
        >
          {slotEntries.map((entry) => (
            <div
              key={entry.level}
              data-testid={`spell-slot-level-${entry.level}`}
              style={{
                display: 'inline-flex',
                alignItems: 'center',
                gap: '0.35rem',
                padding: '0.35rem 0.55rem',
                borderRadius: '8px',
                background: 'rgba(30, 41, 59, 0.85)',
                border: '1px solid rgba(167, 139, 250, 0.25)',
                fontSize: '0.78rem',
              }}
            >
              <strong style={{ color: '#c4b5fd', minWidth: '34px' }}>
                {t('liveCombat.spellSlotLevelAbbr', { level: entry.level, defaultValue: 'Nv {{level}}' })}
              </strong>
              <div style={{ display: 'inline-flex', gap: '0.25rem' }}>
                {Array.from({ length: entry.max }).map((_, idx) => {
                  const isUsed = idx < entry.used;
                  return (
                    <button
                      key={idx}
                      type="button"
                      aria-label={`Slot ${entry.level}-${idx + 1}`}
                      aria-pressed={isUsed}
                      onClick={() => updateState(toggleSpellSlot(state, entry.level, idx))}
                      style={{
                        width: '22px',
                        height: '22px',
                        borderRadius: '5px',
                        border: isUsed
                          ? '1px solid rgba(148, 163, 184, 0.4)'
                          : '1px solid rgba(167, 139, 250, 0.8)',
                        background: isUsed
                          ? 'rgba(51, 65, 85, 0.6)'
                          : 'rgba(139, 92, 246, 0.35)',
                        color: isUsed ? '#64748b' : '#ede9fe',
                        cursor: 'pointer',
                        fontSize: '0.72rem',
                        lineHeight: 1,
                        padding: 0,
                      }}
                    >
                      {isUsed ? '◇' : '◆'}
                    </button>
                  );
                })}
              </div>
            </div>
          ))}
        </div>
      )}
    </section>
  );
};
