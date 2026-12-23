import React, { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { CreatureResponseDto } from '../types/dnd';

export interface CreatureCompareModalProps {
  isOpen: boolean;
  creatures: CreatureResponseDto[];
  onClose: () => void;
}

interface ComparisonRow {
  label: string;
  valA: number;
  valB: number;
  suffix?: string;
}

export const CreatureCompareModal: React.FC<CreatureCompareModalProps> = ({
  isOpen,
  creatures,
  onClose,
}) => {
  const { t } = useTranslation();
  const [leftId, setLeftId] = useState<string>('');
  const [rightId, setRightId] = useState<string>('');

  if (!isOpen) return null;

  const creatureA = creatures.find((c) => c.id === leftId) ?? creatures[0] ?? null;
  const fallbackRight = creatures.find((c) => c.id !== creatureA?.id) ?? creatures[0] ?? null;
  const creatureB = creatures.find((c) => c.id === rightId) ?? fallbackRight;

  const rows: ComparisonRow[] =
    creatureA && creatureB
      ? [
          { label: 'CR', valA: creatureA.challengeRating, valB: creatureB.challengeRating },
          { label: 'HP', valA: creatureA.hitPoints.max, valB: creatureB.hitPoints.max },
          { label: t('bestiary.stats.ac', 'CA'), valA: creatureA.effectiveArmorClass, valB: creatureB.effectiveArmorClass },
          { label: t('bestiary.stats.speed', 'Velocidad'), valA: creatureA.speedFeet, valB: creatureB.speedFeet, suffix: ' ft' },
          { label: 'STR', valA: creatureA.abilityScores.strength, valB: creatureB.abilityScores.strength },
          { label: 'DEX', valA: creatureA.abilityScores.dexterity, valB: creatureB.abilityScores.dexterity },
          { label: 'CON', valA: creatureA.abilityScores.constitution, valB: creatureB.abilityScores.constitution },
          { label: 'INT', valA: creatureA.abilityScores.intelligence, valB: creatureB.abilityScores.intelligence },
          { label: 'WIS', valA: creatureA.abilityScores.wisdom, valB: creatureB.abilityScores.wisdom },
          { label: 'CHA', valA: creatureA.abilityScores.charisma, valB: creatureB.abilityScores.charisma },
          { label: t('bestiary.compareActions', 'Acciones'), valA: creatureA.actions.length, valB: creatureB.actions.length },
        ]
      : [];

  return (
    <div
      className="modal-backdrop"
      id="creature-compare-modal-backdrop"
      data-testid="creature-compare-modal"
      role="dialog"
      aria-modal="true"
      onClick={onClose}
    >
      <div
        className="modal-content creature-compare-modal fade-in"
        style={{ maxWidth: '680px', width: '95%' }}
        onClick={(e) => e.stopPropagation()}
      >
        <div className="modal-header">
          <h3>⚖️ {t('bestiary.compareTitle', 'Comparador de Criaturas')}</h3>
          <button
            type="button"
            className="modal-close-btn"
            onClick={onClose}
            aria-label={t('common.close', 'Cerrar')}
          >
            ✕
          </button>
        </div>

        <div className="modal-body" style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          <div
            className="compare-selectors-grid"
            style={{
              display: 'grid',
              gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
              gap: '0.75rem',
            }}
          >
            <select
              aria-label={t('bestiary.compareCreatureA', 'Criatura A')}
              className="filter-select"
              style={{ width: '100%', minWidth: 0 }}
              value={creatureA?.id ?? ''}
              onChange={(e) => setLeftId(e.target.value)}
            >
              {creatures.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name} (CR {c.challengeRating})
                </option>
              ))}
            </select>

            <select
              aria-label={t('bestiary.compareCreatureB', 'Criatura B')}
              className="filter-select"
              style={{ width: '100%', minWidth: 0 }}
              value={creatureB?.id ?? ''}
              onChange={(e) => setRightId(e.target.value)}
            >
              {creatures.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name} (CR {c.challengeRating})
                </option>
              ))}
            </select>
          </div>

          {creatureA && creatureB && (
            <div className="table-responsive">
              <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.88rem' }}>
                <thead>
                  <tr style={{ borderBottom: '1px solid rgba(255,255,255,0.14)', color: '#94a3b8' }}>
                    <th style={{ padding: '0.45rem', textAlign: 'left' }}>{t('bestiary.compareStat', 'Atributo')}</th>
                    <th style={{ padding: '0.45rem', textAlign: 'center', color: 'var(--text-primary)', overflowWrap: 'anywhere' }}>{creatureA.name}</th>
                    <th style={{ padding: '0.45rem', textAlign: 'center', color: 'var(--text-primary)', overflowWrap: 'anywhere' }}>{creatureB.name}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((row) => {
                    const aWins = row.valA > row.valB;
                    const bWins = row.valB > row.valA;
                    return (
                      <tr key={row.label} style={{ borderBottom: '1px solid rgba(255,255,255,0.06)' }}>
                        <td style={{ padding: '0.4rem 0.5rem', color: '#cbd5e1', fontWeight: 600 }}>
                          {row.label}
                        </td>
                        <td
                          style={{
                            padding: '0.4rem 0.5rem',
                            textAlign: 'center',
                            fontWeight: aWins ? 700 : 400,
                            color: aWins ? '#4ade80' : '#e2e8f0',
                          }}
                        >
                          {row.valA}
                          {row.suffix ?? ''}
                        </td>
                        <td
                          style={{
                            padding: '0.4rem 0.5rem',
                            textAlign: 'center',
                            fontWeight: bWins ? 700 : 400,
                            color: bWins ? '#4ade80' : '#e2e8f0',
                          }}
                        >
                          {row.valB}
                          {row.suffix ?? ''}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>
    </div>
  );
};
