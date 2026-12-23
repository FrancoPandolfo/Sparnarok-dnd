/**
 * Tipos válidos de efectos custom de campaña por criatura/personaje.
 */
export type CustomEffectKind = 'Exaltation' | 'LingeringInjury' | 'CustomStatus' | 'ItemEffect';

/**
 * Momento de disparo de un efecto durante el flujo de turnos de combate.
 */
export type TurnTriggerTiming = 'None' | 'StartOfTurn' | 'EndOfTurn';

/**
 * Acción automática o recordatorio asociado a un disparador de turno.
 */
export type TurnTriggerEffectType = 'None' | 'Heal' | 'Damage' | 'Reminder';

/**
 * Representación DTO de un efecto custom persistido en una criatura/personaje.
 */
export interface CreatureCustomEffectDto {
  id: string;
  creatureId: string;
  name: string;
  kind: CustomEffectKind;
  description: string;
  isActive: boolean;
  exhaustionOnEnd: number;
  turnTrigger: TurnTriggerTiming;
  triggerEffectType: TurnTriggerEffectType;
  triggerFormula: string | null;
  createdAt: string;
  updatedAt: string;
}

/**
 * Payload de creación o edición de un efecto custom de campaña.
 */
export interface UpsertCreatureCustomEffectRequestDto {
  name: string;
  kind: CustomEffectKind;
  description?: string;
  isActive?: boolean | null;
  exhaustionOnEnd?: number;
  turnTrigger?: TurnTriggerTiming;
  triggerEffectType?: TurnTriggerEffectType;
  triggerFormula?: string | null;
}

/**
 * Respuesta al finalizar un efecto custom (ej. Terminar Exaltación).
 */
export interface EndCreatureCustomEffectResponseDto {
  effect: CreatureCustomEffectDto;
  exhaustionDeltaAdded: number;
}
