import React, { useEffect } from 'react';
import { useTranslation } from 'react-i18next';

export interface KeyboardShortcutsModalProps {
  isOpen: boolean;
  onClose: () => void;
}

interface ShortcutRow {
  keys: string[];
  descriptionKey: string;
  fallback: string;
}

const SHORTCUTS: readonly ShortcutRow[] = [
  { keys: ['?'], descriptionKey: 'app.shortcuts.toggleHelp', fallback: 'Abrir / cerrar esta guía de atajos' },
  { keys: ['Esc'], descriptionKey: 'app.shortcuts.closeModal', fallback: 'Cerrar modal activo' },
  { keys: ['N', '→'], descriptionKey: 'app.shortcuts.nextTurn', fallback: 'Siguiente turno (DM en Modo Partida)' },
  { keys: ['P', '←'], descriptionKey: 'app.shortcuts.prevTurn', fallback: 'Turno anterior (DM en Modo Partida)' },
  { keys: ['T'], descriptionKey: 'app.shortcuts.toggleTimer', fallback: 'Iniciar / pausar temporizador de turno' },
];

/**
 * Modal accesible con la referencia de atajos de teclado de Sparnarok.
 */
export const KeyboardShortcutsModal: React.FC<KeyboardShortcutsModalProps> = ({
  isOpen,
  onClose,
}) => {
  const { t } = useTranslation();

  useEffect(() => {
    if (!isOpen) return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        onClose();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [isOpen, onClose]);

  if (!isOpen) return null;

  return (
    <div
      className="modal-backdrop"
      id="keyboard-shortcuts-modal-backdrop"
      role="dialog"
      aria-modal="true"
      aria-label={t('app.shortcuts.title', 'Atajos de Teclado')}
      onClick={onClose}
    >
      <div
        className="modal-content fade-in"
        id="keyboard-shortcuts-modal"
        style={{ maxWidth: '480px', width: '94%' }}
        onClick={(e) => e.stopPropagation()}
      >
        <div className="modal-header">
          <h3 className="modal-title" style={{ margin: 0 }}>
            ⌨️ {t('app.shortcuts.title', 'Atajos de Teclado')}
          </h3>
          <button
            type="button"
            id="close-shortcuts-modal-btn"
            className="modal-close-btn"
            onClick={onClose}
            aria-label={t('common.close', 'Cerrar')}
          >
            ✕
          </button>
        </div>

        <div className="modal-body" style={{ display: 'flex', flexDirection: 'column', gap: '0.6rem' }}>
          {SHORTCUTS.map((row) => (
            <div
              key={row.descriptionKey}
              style={{
                display: 'flex',
                flexWrap: 'wrap',
                justifyContent: 'space-between',
                alignItems: 'center',
                gap: '0.5rem',
                padding: '0.5rem 0.65rem',
                borderRadius: '8px',
                background: 'rgba(255, 255, 255, 0.04)',
                border: '1px solid var(--border-subtle)',
                fontSize: '0.84rem',
              }}
            >
              <span style={{ color: 'var(--text-primary)' }}>{t(row.descriptionKey, row.fallback)}</span>
              <span style={{ display: 'inline-flex', gap: '0.3rem' }}>
                {row.keys.map((k) => (
                  <kbd
                    key={k}
                    style={{
                      padding: '0.15rem 0.45rem',
                      borderRadius: '4px',
                      background: 'var(--bg-surface)',
                      border: '1px solid var(--border-gold)',
                      color: 'var(--text-gold)',
                      fontFamily: 'var(--font-mono)',
                      fontSize: '0.78rem',
                      fontWeight: 700,
                    }}
                  >
                    {k}
                  </kbd>
                ))}
              </span>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
};
