using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Models;

namespace Sparnarok.Api.Infrastructure.Services;

/// <summary>
/// Implementación thread-safe de <see cref="ILiveCombatManager"/> que gestiona el estado en memoria por Party
/// con sincronización granular por sesión, uso seguro de <see cref="Random.Shared"/> y limpieza automática
/// de sesiones finalizadas para evitar crecimiento ilimitado de memoria.
/// </summary>
public class LiveCombatManager : ILiveCombatManager
{
    /// <summary>Tiempo por defecto tras finalizar un combate antes de liberar su estado en memoria.</summary>
    public static readonly TimeSpan DefaultEndedSessionTtl = TimeSpan.FromHours(2);

    private readonly ConcurrentDictionary<Guid, LiveCombatState> _states = new();
    private readonly ConcurrentDictionary<Guid, object> _partyLocks = new();
    private readonly ConcurrentDictionary<Guid, DateTime> _endedSessionsUtc = new();
    private readonly TimeSpan _endedSessionTtl;
    private readonly Func<DateTime> _utcNow;
    private readonly ILogger<LiveCombatManager>? _logger;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="LiveCombatManager"/> con la política por defecto de expiración.
    /// </summary>
    [ActivatorUtilitiesConstructor]
    public LiveCombatManager(ILogger<LiveCombatManager>? logger = null)
        : this(DefaultEndedSessionTtl, () => DateTime.UtcNow, logger)
    {
    }

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="LiveCombatManager"/> con TTL y reloj configurables (útil para pruebas).
    /// </summary>
    public LiveCombatManager(
        TimeSpan endedSessionTtl,
        Func<DateTime>? utcNowProvider = null,
        ILogger<LiveCombatManager>? logger = null)
    {
        _endedSessionTtl = endedSessionTtl < TimeSpan.Zero ? TimeSpan.Zero : endedSessionTtl;
        _utcNow = utcNowProvider ?? (() => DateTime.UtcNow);
        _logger = logger;
    }

    private object GetPartyLock(Guid partyId) => _partyLocks.GetOrAdd(partyId, _ => new object());

    /// <summary>
    /// Libera de memoria las sesiones finalizadas (<see cref="LiveCombatStatus.Ended"/>) cuyo TTL haya expirado.
    /// </summary>
    /// <returns>Cantidad de sesiones liberadas.</returns>
    public int EvictExpiredEndedSessions()
    {
        if (_endedSessionsUtc.IsEmpty)
        {
            return 0;
        }

        var now = _utcNow();
        var evicted = 0;

        foreach (var (partyId, endedAtUtc) in _endedSessionsUtc)
        {
            if (now - endedAtUtc >= _endedSessionTtl)
            {
                if (_partyLocks.TryGetValue(partyId, out var partyLock))
                {
                    lock (partyLock)
                    {
                        if (_endedSessionsUtc.TryGetValue(partyId, out var confirmedEndedAt) &&
                            now - confirmedEndedAt >= _endedSessionTtl &&
                            _states.TryGetValue(partyId, out var state) &&
                            state.Status == LiveCombatStatus.Ended)
                        {
                            _states.TryRemove(partyId, out _);
                            _endedSessionsUtc.TryRemove(partyId, out _);
                            _partyLocks.TryRemove(partyId, out _);
                            evicted++;
                        }
                    }
                }
                else
                {
                    _endedSessionsUtc.TryRemove(partyId, out _);
                }
            }
        }

        return evicted;
    }

    public LiveCombatState GetOrCreateState(Guid partyId, string partyName = "")
    {
        EvictExpiredEndedSessions();

        lock (GetPartyLock(partyId))
        {
            return GetOrCreateStateUnsafe(partyId, partyName);
        }
    }

    private LiveCombatState GetOrCreateStateUnsafe(Guid partyId, string partyName = "")
    {
        return _states.GetOrAdd(partyId, id => new LiveCombatState
        {
            PartyId = id,
            PartyName = string.IsNullOrWhiteSpace(partyName) ? "Party" : partyName.Trim(),
            Status = LiveCombatStatus.NotStarted,
            CurrentRound = 1,
            CurrentTurnIndex = 0,
            Combatants = []
        });
    }

    public LiveCombatState? GetState(Guid partyId)
    {
        lock (GetPartyLock(partyId))
        {
            return _states.TryGetValue(partyId, out var state) ? state : null;
        }
    }

    public LiveCombatState InitializeCombat(Guid partyId, string partyName, IEnumerable<LiveCombatant> combatants)
    {
        EvictExpiredEndedSessions();

        lock (GetPartyLock(partyId))
        {
            var list = combatants.ToList();
            for (int i = 0; i < list.Count; i++)
            {
                list[i].SortOrder = i;
            }

            var state = new LiveCombatState
            {
                PartyId = partyId,
                PartyName = string.IsNullOrWhiteSpace(partyName) ? "Party" : partyName.Trim(),
                Status = LiveCombatStatus.WaitingForInitiative,
                CurrentRound = 1,
                CurrentTurnIndex = 0,
                Combatants = list
            };

            _states[partyId] = state;
            _endedSessionsUtc.TryRemove(partyId, out _);
            return state;
        }
    }

    public bool SetInitiative(Guid partyId, Guid combatantId, decimal? initiative)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state))
            {
                return false;
            }

            var combatant = state.Combatants.FirstOrDefault(c => c.Id == combatantId);
            if (combatant == null)
            {
                return false;
            }

            combatant.Initiative = initiative;
            return true;
        }
    }

    public bool ReorderCombatant(Guid partyId, Guid combatantId, int newIndex)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state) || state.Combatants.Count == 0)
            {
                return false;
            }

            var oldIndex = state.Combatants.FindIndex(c => c.Id == combatantId);
            if (oldIndex < 0)
            {
                return false;
            }

            var clampedIndex = Math.Clamp(newIndex, 0, state.Combatants.Count - 1);
            if (oldIndex == clampedIndex)
            {
                return true;
            }

            var activeCombatant = state.GetCurrentCombatant();
            var combatant = state.Combatants[oldIndex];
            state.Combatants.RemoveAt(oldIndex);
            state.Combatants.Insert(clampedIndex, combatant);

            for (int i = 0; i < state.Combatants.Count; i++)
            {
                state.Combatants[i].SortOrder = i;
            }

            if (activeCombatant != null)
            {
                var newActiveIndex = state.Combatants.IndexOf(activeCombatant);
                if (newActiveIndex >= 0)
                {
                    state.CurrentTurnIndex = newActiveIndex;
                }
            }

            return true;
        }
    }

    public LiveCombatant AddCombatant(Guid partyId, LiveCombatant combatant)
    {
        lock (GetPartyLock(partyId))
        {
            var state = GetOrCreateStateUnsafe(partyId);
            combatant.SortOrder = state.Combatants.Count;
            state.Combatants.Add(combatant);
            return combatant;
        }
    }

    public LiveCombatant ForceAddPartyMember(Guid partyId, Guid? assignedUserId, string name, int maxHp, int armorClass, int? currentHp = null)
    {
        lock (GetPartyLock(partyId))
        {
            var state = GetOrCreateStateUnsafe(partyId);
            var existing = state.Combatants.FirstOrDefault(c =>
                (assignedUserId.HasValue && c.AssignedPlayerUserId == assignedUserId.Value) ||
                c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                return existing;
            }

            var combatant = new LiveCombatant(
                Guid.NewGuid(),
                name,
                Math.Max(1, maxHp),
                Math.Max(0, armorClass),
                isPlayerCharacter: true,
                isVisibleToPlayers: true,
                assignedPlayerUserId: assignedUserId,
                initiative: null
            )
            {
                CurrentHp = Math.Clamp(currentHp ?? maxHp, 0, Math.Max(1, maxHp)),
                SortOrder = state.Combatants.Count
            };

            state.Combatants.Add(combatant);
            return combatant;
        }
    }

    public bool RemoveCombatant(Guid partyId, Guid combatantId)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state) || state.Combatants.Count == 0)
            {
                return false;
            }

            var index = state.Combatants.FindIndex(c => c.Id == combatantId);
            if (index < 0)
            {
                return false;
            }

            var activeCombatant = state.GetCurrentCombatant();
            state.Combatants.RemoveAt(index);

            for (int i = 0; i < state.Combatants.Count; i++)
            {
                state.Combatants[i].SortOrder = i;
            }

            if (state.Combatants.Count == 0)
            {
                state.CurrentTurnIndex = 0;
                state.Status = LiveCombatStatus.WaitingForInitiative;
            }
            else if (activeCombatant != null && activeCombatant.Id != combatantId)
            {
                var newActiveIndex = state.Combatants.IndexOf(activeCombatant);
                state.CurrentTurnIndex = newActiveIndex >= 0 ? newActiveIndex : Math.Clamp(state.CurrentTurnIndex, 0, state.Combatants.Count - 1);
            }
            else
            {
                state.CurrentTurnIndex = Math.Clamp(state.CurrentTurnIndex, 0, state.Combatants.Count - 1);
            }

            return true;
        }
    }

    public bool AutoSortInitiative(Guid partyId, SortMode mode)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state) || state.Combatants.Count == 0)
            {
                return false;
            }

            var activeCombatant = state.GetCurrentCombatant();

            if (mode == SortMode.PushNullsToBottom)
            {
                var withInitiative = state.Combatants
                    .Where(c => c.Initiative.HasValue)
                    .OrderByDescending(c => c.Initiative!.Value)
                    .ThenBy(c => c.SortOrder)
                    .ToList();

                var withoutInitiative = state.Combatants
                    .Where(c => !c.Initiative.HasValue)
                    .OrderBy(c => c.SortOrder)
                    .ToList();

                state.Combatants = withInitiative.Concat(withoutInitiative).ToList();
            }
            else if (mode == SortMode.KeepNullsInPlace)
            {
                var sortedNumerics = state.Combatants
                    .Where(c => c.Initiative.HasValue)
                    .OrderByDescending(c => c.Initiative!.Value)
                    .ThenBy(c => c.SortOrder)
                    .ToList();

                var result = new List<LiveCombatant>(state.Combatants.Count);
                int numericIdx = 0;

                for (int i = 0; i < state.Combatants.Count; i++)
                {
                    var current = state.Combatants[i];
                    if (!current.Initiative.HasValue)
                    {
                        result.Add(current);
                    }
                    else
                    {
                        result.Add(sortedNumerics[numericIdx++]);
                    }
                }

                state.Combatants = result;
            }

            for (int i = 0; i < state.Combatants.Count; i++)
            {
                state.Combatants[i].SortOrder = i;
            }

            if (activeCombatant != null)
            {
                var newActiveIndex = state.Combatants.IndexOf(activeCombatant);
                if (newActiveIndex >= 0)
                {
                    state.CurrentTurnIndex = newActiveIndex;
                }
            }

            return true;
        }
    }

    public void AutoRollMonsters(Guid partyId, Func<int>? d20Roller = null)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state))
            {
                return;
            }

            var roll = d20Roller ?? (() => Random.Shared.Next(1, 21));

            foreach (var combatant in state.Combatants.Where(c => !c.IsPlayerCharacter))
            {
                combatant.Initiative = roll();
            }
        }
    }

    public bool StartCombat(Guid partyId)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state) || state.Combatants.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < state.Combatants.Count; i++)
            {
                state.Combatants[i].SortOrder = i;
            }

            state.Status = LiveCombatStatus.Active;
            state.CurrentRound = 1;
            state.CurrentTurnIndex = 0;
            _endedSessionsUtc.TryRemove(partyId, out _);
            return true;
        }
    }

    public bool NextTurn(Guid partyId)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state) || state.Status != LiveCombatStatus.Active || state.Combatants.Count == 0)
            {
                return false;
            }

            state.CurrentTurnIndex++;
            if (state.CurrentTurnIndex >= state.Combatants.Count)
            {
                state.CurrentTurnIndex = 0;
                state.CurrentRound++;
            }

            return true;
        }
    }

    public bool PreviousTurn(Guid partyId)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state) || state.Status != LiveCombatStatus.Active || state.Combatants.Count == 0)
            {
                return false;
            }

            state.CurrentTurnIndex--;
            if (state.CurrentTurnIndex < 0)
            {
                state.CurrentTurnIndex = state.Combatants.Count - 1;
                state.CurrentRound = Math.Max(1, state.CurrentRound - 1);
            }

            return true;
        }
    }

    public bool ModifyCombatantHp(Guid partyId, Guid combatantId, int deltaHp)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state))
            {
                return false;
            }

            var combatant = state.Combatants.FirstOrDefault(c => c.Id == combatantId);
            if (combatant == null)
            {
                return false;
            }

            combatant.CurrentHp = Math.Clamp(combatant.CurrentHp + deltaHp, 0, combatant.MaxHp);
            return true;
        }
    }

    public bool SetCombatantVisibility(Guid partyId, Guid combatantId, bool isVisible)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state))
            {
                return false;
            }

            var combatant = state.Combatants.FirstOrDefault(c => c.Id == combatantId);
            if (combatant == null)
            {
                return false;
            }

            combatant.IsVisibleToPlayers = isVisible;
            return true;
        }
    }

    public bool SetCombatantConditions(Guid partyId, Guid combatantId, string? conditions)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state))
            {
                return false;
            }

            var combatant = state.Combatants.FirstOrDefault(c => c.Id == combatantId);
            if (combatant == null)
            {
                return false;
            }

            var normalized = string.IsNullOrWhiteSpace(conditions) ? null : conditions.Trim();
            if (normalized != null && normalized.Length > 500)
            {
                normalized = normalized[..500];
            }

            combatant.Conditions = normalized;
            return true;
        }
    }

    public IReadOnlyList<string> ApplyPartyRest(
        Guid partyId,
        bool isLongRest,
        IReadOnlyDictionary<Guid, int>? shortRestHealingByCombatantId = null,
        IReadOnlySet<Guid>? allowedCombatantIds = null)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state) || state.Combatants.Count == 0)
            {
                return Array.Empty<string>();
            }

            var restoredNames = new List<string>();

            foreach (var c in state.Combatants)
            {
                if (!c.IsPlayerCharacter) continue;
                if (allowedCombatantIds != null && !allowedCombatantIds.Contains(c.Id)) continue;

                if (isLongRest)
                {
                    c.CurrentHp = c.MaxHp;
                    c.Conditions = null;
                    restoredNames.Add(c.Name);
                }
                else if (shortRestHealingByCombatantId != null &&
                         shortRestHealingByCombatantId.TryGetValue(c.Id, out var healAmount) &&
                         healAmount > 0)
                {
                    var clampedHeal = Math.Clamp(healAmount, 0, 500);
                    c.CurrentHp = Math.Clamp(c.CurrentHp + clampedHeal, 0, c.MaxHp);
                    restoredNames.Add(c.Name);
                }
            }

            return restoredNames;
        }
    }

    public bool EndCombat(Guid partyId)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state))
            {
                return false;
            }

            state.Status = LiveCombatStatus.Ended;
            _endedSessionsUtc[partyId] = _utcNow();
            return true;
        }
    }

    public LiveCombatDmProjectionDto CreateDmProjection(Guid partyId)
    {
        lock (GetPartyLock(partyId))
        {
            var state = GetOrCreateStateUnsafe(partyId);
            var active = state.GetCurrentCombatant();

            var dmCombatants = state.Combatants.Select(c => new LiveCombatantDmDto(
                c.Id,
                c.Name,
                c.Initiative,
                c.MaxHp,
                c.CurrentHp,
                c.ArmorClass,
                c.IsPlayerCharacter,
                c.IsVisibleToPlayers,
                c.AssignedPlayerUserId,
                c.Conditions,
                c.SortOrder
            )).ToList();

            return new LiveCombatDmProjectionDto(
                state.PartyId,
                state.PartyName,
                state.Status.ToString(),
                state.CurrentRound,
                state.CurrentTurnIndex,
                active?.Id,
                active?.Name,
                dmCombatants
            );
        }
    }

    public bool UpsertPlayerCombatant(Guid partyId, Guid? callerUserId, bool callerIsDm, LiveCombatant incomingCombatant)
    {
        ArgumentNullException.ThrowIfNull(incomingCombatant);

        lock (GetPartyLock(partyId))
        {
            var state = GetOrCreateStateUnsafe(partyId);

            // 1. Verificar si el ID provisto colisiona con un combatiente existente
            if (incomingCombatant.Id != Guid.Empty)
            {
                var existingById = state.Combatants.FirstOrDefault(c => c.Id == incomingCombatant.Id);
                if (existingById != null)
                {
                    var isOwnedByCaller = existingById.IsPlayerCharacter && callerUserId.HasValue &&
                        (existingById.AssignedPlayerUserId == callerUserId.Value || existingById.Id == callerUserId.Value);

                    if (!callerIsDm && !isOwnedByCaller)
                    {
                        return false;
                    }

                    existingById.Initiative = incomingCombatant.Initiative ?? existingById.Initiative;
                    existingById.CurrentHp = Math.Clamp(incomingCombatant.CurrentHp, 0, existingById.MaxHp);
                    existingById.Name = incomingCombatant.Name;
                    return true;
                }
            }

            // 2. Si el jugador ya tiene un personaje asignado en la sesión, actualizar únicamente el suyo
            if (callerUserId.HasValue)
            {
                var existingByUser = state.Combatants.FirstOrDefault(c =>
                    c.IsPlayerCharacter && c.AssignedPlayerUserId == callerUserId.Value);

                if (existingByUser != null)
                {
                    existingByUser.Initiative = incomingCombatant.Initiative ?? existingByUser.Initiative;
                    existingByUser.CurrentHp = Math.Clamp(incomingCombatant.CurrentHp, 0, existingByUser.MaxHp);
                    existingByUser.Name = incomingCombatant.Name;
                    return true;
                }
            }

            incomingCombatant.SortOrder = state.Combatants.Count;
            state.Combatants.Add(incomingCombatant);
            return true;
        }
    }

    public LiveCombatPlayerProjectionDto CreatePlayerProjection(Guid partyId)
    {
        lock (GetPartyLock(partyId))
        {
            var state = GetOrCreateStateUnsafe(partyId);
            var active = state.GetCurrentCombatant();

            // Los jugadores SOLO ven combatientes que sean PCs o monstruos con IsVisibleToPlayers == true
            var playerCombatants = state.Combatants
                .Where(c => c.IsPlayerCharacter || c.IsVisibleToPlayers)
                .Select((c, visibleIndex) =>
                {
                    int? hp = c.IsPlayerCharacter ? c.CurrentHp : null;
                    int? maxHp = c.IsPlayerCharacter ? c.MaxHp : null;
                    string healthStatus = c.CurrentHp <= 0 ? "Down"
                        : c.CurrentHp <= c.MaxHp / 2 ? "Bloodied"
                        : "Healthy";

                    return new LiveCombatantPlayerDto(
                        c.Id,
                        c.Name,
                        c.Initiative,
                        c.IsPlayerCharacter,
                        hp,
                        maxHp,
                        healthStatus,
                        c.Conditions,
                        visibleIndex,
                        c.AssignedPlayerUserId
                    );
                }).ToList();

            // Si el combatiente de turno es un monstruo oculto, no revelar su nombre, ID ni posición relativa
            Guid? activeId = null;
            string? activeName = null;

            if (active != null)
            {
                if (active.IsPlayerCharacter || active.IsVisibleToPlayers)
                {
                    activeId = active.Id;
                    activeName = active.Name;
                }
                else
                {
                    activeId = null;
                    activeName = "Turno del Enemigo";
                }
            }

            var playerTurnIndex = state.Status != LiveCombatStatus.Active
                ? 0
                : (activeId.HasValue ? playerCombatants.FindIndex(c => c.Id == activeId.Value) : -1);

            return new LiveCombatPlayerProjectionDto(
                state.PartyId,
                state.PartyName,
                state.Status.ToString(),
                state.CurrentRound,
                playerTurnIndex,
                activeId,
                activeName,
                playerCombatants
            );
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };

    public string? SerializeState(Guid partyId)
    {
        lock (GetPartyLock(partyId))
        {
            if (!_states.TryGetValue(partyId, out var state))
            {
                return null;
            }

            return JsonSerializer.Serialize(state, JsonOptions);
        }
    }

    public LiveCombatState? RehydrateState(Guid partyId, string stateJson)
    {
        if (string.IsNullOrWhiteSpace(stateJson))
        {
            return null;
        }

        lock (GetPartyLock(partyId))
        {
            try
            {
                var state = JsonSerializer.Deserialize<LiveCombatState>(stateJson, JsonOptions);
                if (state == null)
                {
                    return null;
                }

                state.PartyId = partyId;
                _states[partyId] = state;

                if (state.Status == LiveCombatStatus.Ended)
                {
                    _endedSessionsUtc[partyId] = _utcNow();
                }
                else
                {
                    _endedSessionsUtc.TryRemove(partyId, out _);
                }

                return state;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo deserializar el estado persistido de combate en vivo para Party {PartyId}.", partyId);
                return null;
            }
        }
    }

    public void ClearState(Guid partyId)
    {
        lock (GetPartyLock(partyId))
        {
            _states.TryRemove(partyId, out _);
            _endedSessionsUtc.TryRemove(partyId, out _);
        }
    }
}
