import { useEffect } from 'react';

export interface UseDmCombatHotkeysOptions {
  enabled: boolean;
  onNextTurn: () => void;
  onPreviousTurn: () => void;
  onToggleTimer?: () => void;
}

function isEditableTarget(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  const tag = target.tagName;
  return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || target.isContentEditable;
}

/**
 * Atajos de teclado exclusivos para el Dungeon Master durante un combate InProgress:
 * - N / ArrowRight: Siguiente turno
 * - P / ArrowLeft: Turno anterior
 * - T: Iniciar/Pausar temporizador de turno
 */
export function useDmCombatHotkeys({
  enabled,
  onNextTurn,
  onPreviousTurn,
  onToggleTimer,
}: UseDmCombatHotkeysOptions): void {
  useEffect(() => {
    if (!enabled) return;

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.ctrlKey || event.altKey || event.metaKey) return;
      if (isEditableTarget(event.target)) return;

      const key = event.key.toLowerCase();
      if (key === 'n' || event.key === 'ArrowRight') {
        event.preventDefault();
        onNextTurn();
      } else if (key === 'p' || event.key === 'ArrowLeft') {
        event.preventDefault();
        onPreviousTurn();
      } else if (key === 't' && onToggleTimer) {
        event.preventDefault();
        onToggleTimer();
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [enabled, onNextTurn, onPreviousTurn, onToggleTimer]);
}
