import React, { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  filterRulesReference,
  type RulesCategory,
} from '../utils/dnd2024RulesReference';

/**
 * Panel colapsable de Referencia Rápida D&D 5e (2024) para consulta en vivo en mesa (DM Screen).
 */
export const DmRulesReferencePanel: React.FC = () => {
  const { t, i18n } = useTranslation();
  const [isExpanded, setIsExpanded] = useState<boolean>(false);
  const [query, setQuery] = useState<string>('');
  const [category, setCategory] = useState<RulesCategory>('all');

  const isEs = (i18n.language || 'es').toLowerCase().startsWith('es');
  const entries = useMemo(() => filterRulesReference(query, category), [query, category]);

  return (
    <section
      id="dm-rules-reference-panel"
      data-testid="dm-rules-reference-panel"
      style={{
        marginTop: '0.9rem',
        padding: '0.75rem 1rem',
        borderRadius: '10px',
        background: 'var(--bg-panel)',
        border: '1px solid rgba(250, 204, 21, 0.25)',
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
          id="toggle-rules-reference-btn"
          className="btn btn-xs btn-secondary"
          onClick={() => setIsExpanded((prev) => !prev)}
          style={{ fontWeight: 600, fontSize: '0.82rem' }}
        >
          {isExpanded ? '▼' : '▶'} 📚 {t('liveCombat.rulesRefTitle', 'Referencia Rápida D&D 2024')}
        </button>

        {isExpanded && (
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.4rem', alignItems: 'center' }}>
            <input
              id="rules-ref-search-input"
              type="text"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder={t('liveCombat.rulesRefSearchPlaceholder', '🔍 Buscar regla o condición...')}
              style={{
                padding: '0.2rem 0.5rem',
                borderRadius: '6px',
                background: 'rgba(30, 41, 59, 0.9)',
                color: 'var(--text-primary)',
                border: '1px solid rgba(255,255,255,0.18)',
                fontSize: '0.78rem',
                minWidth: '170px',
                maxWidth: '100%',
              }}
            />
            <select
              id="rules-ref-category-select"
              aria-label={t('liveCombat.rulesRefCategoryLabel', 'Categoría de regla')}
              value={category}
              onChange={(e) => setCategory(e.target.value as RulesCategory)}
              style={{
                padding: '0.2rem 0.45rem',
                borderRadius: '6px',
                background: 'rgba(30, 41, 59, 0.9)',
                color: 'var(--text-primary)',
                border: '1px solid rgba(255,255,255,0.18)',
                fontSize: '0.78rem',
              }}
            >
              <option value="all">{t('liveCombat.rulesRefCatAll', 'Todas')}</option>
              <option value="condition">{t('liveCombat.rulesRefCatConditions', 'Condiciones')}</option>
              <option value="action">{t('liveCombat.rulesRefCatActions', 'Acciones')}</option>
              <option value="combat">{t('liveCombat.rulesRefCatCombat', 'Combate')}</option>
            </select>
          </div>
        )}
      </div>

      {isExpanded && (
        <div
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
            gap: '0.55rem',
            maxHeight: '240px',
            overflowY: 'auto',
          }}
        >
          {entries.length === 0 ? (
            <p style={{ margin: 0, fontSize: '0.82rem', color: '#94a3b8' }}>
              {t('liveCombat.rulesRefEmpty', 'No se encontraron reglas para esa búsqueda.')}
            </p>
          ) : (
            entries.map((entry) => (
              <article
                key={entry.id}
                style={{
                  padding: '0.55rem 0.7rem',
                  borderRadius: '8px',
                  background: 'rgba(30, 41, 59, 0.78)',
                  border: '1px solid rgba(255,255,255,0.08)',
                  fontSize: '0.78rem',
                  overflowWrap: 'anywhere',
                }}
              >
                <div style={{ fontWeight: 700, color: '#fde68a', marginBottom: '0.2rem' }}>
                  {isEs ? entry.titleEs : entry.titleEn}
                </div>
                <div style={{ color: '#cbd5e1', lineHeight: 1.4 }}>
                  {isEs ? entry.summaryEs : entry.summaryEn}
                </div>
              </article>
            ))
          )}
        </div>
      )}
    </section>
  );
};
