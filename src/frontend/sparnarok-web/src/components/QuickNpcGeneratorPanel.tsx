import React, { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  generateQuickNpc,
  loadSavedNpcs,
  saveSavedNpcs,
  type GeneratedNpc,
} from '../utils/npcGenerator';

export interface QuickNpcGeneratorPanelProps {
  partyId: string;
}

/**
 * Panel colapsable exclusivo para el DM: genera NPCs improvisados D&D 2024
 * y permite guardarlos en el elenco persistente de la Party.
 */
export const QuickNpcGeneratorPanel: React.FC<QuickNpcGeneratorPanelProps> = ({ partyId }) => {
  const { t, i18n } = useTranslation();
  const [isExpanded, setIsExpanded] = useState<boolean>(false);
  const [currentNpc, setCurrentNpc] = useState<GeneratedNpc | null>(null);
  const [savedNpcs, setSavedNpcs] = useState<GeneratedNpc[]>(() => loadSavedNpcs(partyId));

  useEffect(() => {
    setSavedNpcs(loadSavedNpcs(partyId));
    setCurrentNpc(null);
  }, [partyId]);

  const handleGenerate = () => {
    setCurrentNpc(generateQuickNpc(i18n.language || 'es'));
  };

  const handleSaveNpc = () => {
    if (!currentNpc) return;
    const next = [currentNpc, ...savedNpcs.filter((n) => n.id !== currentNpc.id)].slice(0, 20);
    setSavedNpcs(next);
    saveSavedNpcs(partyId, next);
    setCurrentNpc(null);
  };

  const handleRemoveNpc = (id: string) => {
    const next = savedNpcs.filter((n) => n.id !== id);
    setSavedNpcs(next);
    saveSavedNpcs(partyId, next);
  };

  return (
    <section
      id="quick-npc-panel"
      data-testid="quick-npc-panel"
      style={{
        marginTop: '0.9rem',
        padding: '0.75rem 1rem',
        borderRadius: '10px',
        background: 'var(--bg-panel)',
        border: '1px solid rgba(56, 189, 248, 0.28)',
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
          id="toggle-quick-npc-btn"
          className="btn btn-xs btn-secondary"
          onClick={() => setIsExpanded((prev) => !prev)}
          style={{ fontWeight: 600, fontSize: '0.82rem' }}
        >
          {isExpanded ? '▼' : '▶'} 🎭 {t('liveCombat.npcGeneratorTitle', 'Generador Rápido de NPCs (DM)')} (
          {savedNpcs.length})
        </button>

        {isExpanded && (
          <button
            type="button"
            id="generate-npc-btn"
            className="btn btn-xs btn-primary"
            onClick={handleGenerate}
          >
            🎲 {t('liveCombat.npcGenerateBtn', 'Generar NPC')}
          </button>
        )}
      </div>

      {isExpanded && currentNpc && (
        <div
          id="generated-npc-card"
          style={{
            padding: '0.65rem 0.8rem',
            borderRadius: '8px',
            background: 'rgba(30, 41, 59, 0.85)',
            border: '1px solid rgba(56, 189, 248, 0.35)',
            fontSize: '0.8rem',
            display: 'flex',
            flexDirection: 'column',
            gap: '0.3rem',
            overflowWrap: 'anywhere',
          }}
        >
          <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between', gap: '0.4rem' }}>
            <strong style={{ color: '#7dd3fc', fontSize: '0.9rem' }}>
              {currentNpc.name} — {currentNpc.species} ({currentNpc.role})
            </strong>
            <button
              type="button"
              id="save-npc-btn"
              className="btn btn-xs btn-success"
              onClick={handleSaveNpc}
            >
              💾 {t('liveCombat.npcSaveBtn', 'Guardar')}
            </button>
          </div>
          <div style={{ color: '#e2e8f0' }}>
            <strong>{t('liveCombat.npcTraitLabel', 'Rasgo')}:</strong> {currentNpc.trait}
          </div>
          <div style={{ color: '#cbd5e1' }}>
            <strong>{t('liveCombat.npcMotivationLabel', 'Motivación')}:</strong> {currentNpc.motivation}
          </div>
        </div>
      )}

      {isExpanded && savedNpcs.length > 0 && (
        <ul
          style={{
            margin: 0,
            padding: 0,
            listStyle: 'none',
            display: 'flex',
            flexDirection: 'column',
            gap: '0.4rem',
            maxHeight: '160px',
            overflowY: 'auto',
          }}
        >
          {savedNpcs.map((npc) => (
            <li
              key={npc.id}
              style={{
                display: 'flex',
                flexWrap: 'wrap',
                justifyContent: 'space-between',
                alignItems: 'center',
                gap: '0.4rem',
                padding: '0.4rem 0.6rem',
                borderRadius: '6px',
                background: 'rgba(30, 41, 59, 0.6)',
                fontSize: '0.78rem',
                color: '#e2e8f0',
              }}
            >
              <span style={{ overflowWrap: 'anywhere' }}>
                <strong>{npc.name}</strong> ({npc.species}, {npc.role}) — {npc.trait}
              </span>
              <button
                type="button"
                className="btn btn-xs btn-secondary"
                aria-label={`${t('common.delete', 'Eliminar')} ${npc.name}`}
                onClick={() => handleRemoveNpc(npc.id)}
              >
                ✕
              </button>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
};
