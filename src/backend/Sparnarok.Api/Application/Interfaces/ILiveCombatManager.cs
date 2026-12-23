using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Models;

namespace Sparnarok.Api.Application.Interfaces;

/// <summary>
/// Gestor de estado en memoria para combates activos en vivo por Party,
/// con soporte para proyecciones asimétricas por rol (DM vs Jugador).
/// </summary>
public interface ILiveCombatManager
{
    /// <summary>
    /// Obtiene o inicializa el estado de combate en memoria para la Party especificada.
    /// </summary>
    LiveCombatState GetOrCreateState(Guid partyId, string partyName = "");

    /// <summary>
    /// Obtiene el estado actual de combate si existe.
    /// </summary>
    LiveCombatState? GetState(Guid partyId);

    /// <summary>
    /// Inicializa un nuevo combate con la lista de combatientes dada en estado WaitingForInitiative.
    /// </summary>
    LiveCombatState InitializeCombat(Guid partyId, string partyName, IEnumerable<LiveCombatant> combatants);

    /// <summary>
    /// Asigna la iniciativa de un combatiente específico (opcional, puede ser nula).
    /// </summary>
    bool SetInitiative(Guid partyId, Guid combatantId, decimal? initiative);

    /// <summary>
    /// Reordena un combatiente moviéndolo a una nueva posición en la lista (Drag and Drop en vivo).
    /// </summary>
    bool ReorderCombatant(Guid partyId, Guid combatantId, int newIndex);

    /// <summary>
    /// Adjunta un nuevo combatiente al final de la lista respetando el orden posicional existente.
    /// </summary>
    LiveCombatant AddCombatant(Guid partyId, LiveCombatant combatant);

    /// <summary>
    /// Inserta o actualiza de forma segura y sincronizada el combatiente de un jugador que se une al encuentro.
    /// Impide sobrescribir monstruos o combatientes pertenecientes a otros jugadores cuando el llamador no es DM.
    /// </summary>
    /// <returns><c>true</c> si se aplicó el alta o actualización; <c>false</c> si el llamador no posee permisos sobre el combatiente objetivo.</returns>
    bool UpsertPlayerCombatant(Guid partyId, Guid? callerUserId, bool callerIsDm, LiveCombatant incomingCombatant);

    /// <summary>
    /// Incorpora directamente a un miembro de la Party al combate activo con iniciativa nula (null)
    /// y asignándole el SortOrder al final de la lista posicional.
    /// </summary>
    LiveCombatant ForceAddPartyMember(Guid partyId, Guid? assignedUserId, string name, int maxHp, int armorClass, int? currentHp = null);

    /// <summary>
    /// Remueve un combatiente del estado activo y recalcula el SortOrder posicional de los combatientes restantes.
    /// </summary>
    bool RemoveCombatant(Guid partyId, Guid combatantId);

    /// <summary>
    /// Auto-ordena los combatientes de acuerdo al modo especificado (PushNullsToBottom o KeepNullsInPlace)
    /// y recalcula el SortOrder posicional.
    /// </summary>
    bool AutoSortInitiative(Guid partyId, SortMode mode);

    /// <summary>
    /// Tira automáticamente la iniciativa para todos los monstruos/NPCs que aún no tengan valor asignado.
    /// </summary>
    void AutoRollMonsters(Guid partyId, Func<int>? d20Roller = null);

    /// <summary>
    /// Inicia formalmente el combate respetando el orden posicional de los combatientes y fijando la ronda en 1.
    /// </summary>
    bool StartCombat(Guid partyId);

    /// <summary>
    /// Avanza al siguiente turno de combate, incrementando la ronda si se completa el ciclo.
    /// </summary>
    bool NextTurn(Guid partyId);

    /// <summary>
    /// Retrocede al turno de combate anterior.
    /// </summary>
    bool PreviousTurn(Guid partyId);

    /// <summary>
    /// Modifica los puntos de golpe (HP) de un combatiente mediante un delta (positivo para curación, negativo para daño).
    /// </summary>
    bool ModifyCombatantHp(Guid partyId, Guid combatantId, int deltaHp);

    /// <summary>
    /// Conmuta o establece la visibilidad de un combatiente ante los jugadores.
    /// </summary>
    bool SetCombatantVisibility(Guid partyId, Guid combatantId, bool isVisible);

    /// <summary>
    /// Actualiza las condiciones, concentración y death saves serializados de un combatiente.
    /// </summary>
    bool SetCombatantConditions(Guid partyId, Guid combatantId, string? conditions);

    /// <summary>
    /// Aplica los efectos de un Descanso Corto (curación por Dados de Golpe) o Descanso Largo
    /// (restaura HP al máximo y limpia condiciones temporales) sobre los Personajes Jugadores (PCs) elegibles.
    /// </summary>
    IReadOnlyList<string> ApplyPartyRest(
        Guid partyId,
        bool isLongRest,
        IReadOnlyDictionary<Guid, int>? shortRestHealingByCombatantId = null,
        IReadOnlySet<Guid>? allowedCombatantIds = null);

    /// <summary>
    /// Finaliza el combate activo.
    /// </summary>
    bool EndCombat(Guid partyId);

    /// <summary>
    /// Genera la proyección completa del estado para el Dungeon Master.
    /// </summary>
    LiveCombatDmProjectionDto CreateDmProjection(Guid partyId);

    /// <summary>
    /// Genera la proyección censurada del estado para los Jugadores (sin monstruos ocultos ni CA/HP exactos).
    /// </summary>
    LiveCombatPlayerProjectionDto CreatePlayerProjection(Guid partyId);

    /// <summary>
    /// Serializa el estado de combate activo a formato JSON para su persistencia en la entidad Party.
    /// </summary>
    string? SerializeState(Guid partyId);

    /// <summary>
    /// Rehidrata el estado de combate en memoria a partir de una representación serializada en JSON.
    /// </summary>
    LiveCombatState? RehydrateState(Guid partyId, string stateJson);

    /// <summary>
    /// Limpia el estado de combate en memoria para la Party especificada.
    /// </summary>
    void ClearState(Guid partyId);

    /// <summary>
    /// Purga de memoria los estados de combate finalizados cuyo TTL ya expiró.
    /// </summary>
    /// <returns>Cantidad de sesiones finalizadas eliminadas de memoria.</returns>
    int EvictExpiredEndedSessions();
}
