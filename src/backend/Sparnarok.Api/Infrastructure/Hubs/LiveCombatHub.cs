using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Application.Services;
using Sparnarok.Api.Domain.Models;

namespace Sparnarok.Api.Infrastructure.Hubs;

/// <summary>
/// Hub de SignalR para la orquestación en tiempo real de combates tácticos en vivo,
/// con emisión de proyecciones asimétricas por rol (Dungeon Master vs. Jugadores).
/// </summary>
[Authorize]
public class LiveCombatHub : Hub
{
    public static readonly Guid QuickSessionGuid = Guid.Parse("00000000-0000-0000-0000-000000000099");
    public const int MaxCombatantsPerSession = 100;

    private readonly ILiveCombatManager _combatManager;
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly ILogger<LiveCombatHub> _logger;
    private readonly IStringLocalizer<SharedResource>? _localizer;

    public LiveCombatHub(
        ILiveCombatManager combatManager,
        IServiceScopeFactory? scopeFactory = null,
        ILogger<LiveCombatHub>? logger = null,
        IStringLocalizer<SharedResource>? localizer = null)
    {
        _combatManager = combatManager;
        _scopeFactory = scopeFactory;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<LiveCombatHub>.Instance;
        _localizer = localizer;
    }

    private string GetLocalizedMessage(string key, string fallback)
    {
        if (_localizer == null) return fallback;
        var localized = _localizer[key];
        return localized.ResourceNotFound ? fallback : localized.Value;
    }

    private HubException CreateHubException(string errorCode, string resourceKey, string fallback) =>
        new($"[{errorCode}] {GetLocalizedMessage(resourceKey, fallback)}");

    private Guid ResolvePartyIdOrThrow(string? partyId)
    {
        if (!TryResolvePartyId(partyId, out var id))
        {
            throw CreateHubException("BAD_REQUEST", "InvalidPartyIdentifier", "El identificador de Party provisto no es válido.");
        }
        return id;
    }

    private async Task EnsureCallerIsDungeonMasterOrThrowAsync(Guid partyId)
    {
        if (!await IsCallerDungeonMasterAsync(partyId))
        {
            _logger.LogWarning("Acceso denegado en LiveCombatHub: se requiere rol de Dungeon Master para Party {PartyId}.", partyId);
            throw CreateHubException("FORBIDDEN", "CombatDmRequired", "Solo el Dungeon Master puede ejecutar esta acción de combate.");
        }
    }

    /// <summary>
    /// Une la conexión a los canales correspondientes según su rol verificado ('DungeonMaster' o 'Player')
    /// y le envía inmediatamente el estado proyectado.
    /// </summary>
    public async Task JoinCombat(string? partyId, string role)
    {
        var id = ResolvePartyIdOrThrow(partyId);

        var effectiveRole = role;

        if (_scopeFactory != null && id == QuickSessionGuid)
        {
            var quickUserId = Context.User?.GetUserId();
            if (!quickUserId.HasValue)
            {
                _logger.LogWarning("Conexión anónima rechazada al intentar unirse a una sesión rápida de LiveCombat.");
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }
        }

        if (_scopeFactory != null && id != QuickSessionGuid)
        {
            var currentUserId = Context.User?.GetUserId();
            if (!currentUserId.HasValue)
            {
                _logger.LogWarning("Conexión anónima rechazada al intentar unirse al combate de la Party {PartyId}", id);
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }

            Sparnarok.Api.Domain.Entities.Party? party;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var partyRepo = scope.ServiceProvider.GetRequiredService<IPartyRepository>();
                party = await partyRepo.GetByIdAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar la Party {PartyId} en JoinCombat.", id);
                throw CreateHubException("PERSISTENCE_ERROR", "CombatPersistenceFailed", "No se pudo persistir el estado del combate en vivo.");
            }

            if (party == null)
            {
                throw CreateHubException("NOT_FOUND", "PartyNotFoundTitle", "Party no encontrada.");
            }

            var isOwner = party.OwnerUserId == currentUserId.Value;
            var member = party.PartyMembers.FirstOrDefault(m => m.UserId == currentUserId.Value);
            if (!isOwner && member == null)
            {
                _logger.LogWarning("Usuario {UserId} no pertenece a la Party {PartyId}; acceso a LiveCombat denegado", currentUserId.Value, id);
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }

            var isActualDm = isOwner || string.Equals(member?.Role, "DungeonMaster", StringComparison.OrdinalIgnoreCase);
            if (!isActualDm)
            {
                // Un jugador jamás puede escalar a DungeonMaster
                effectiveRole = "Player";
            }
            else if (!string.Equals(role, "Player", StringComparison.OrdinalIgnoreCase))
            {
                effectiveRole = "DungeonMaster";
            }
        }

        Context.Items["PartyId"] = id;
        Context.Items["Role"] = effectiveRole;

        // Intentar restaurar (rehidratar) el estado desde la base de datos si la memoria está vacía
        if (id != QuickSessionGuid)
        {
            var currentState = _combatManager.GetState(id);
            if (currentState == null || currentState.Status == LiveCombatStatus.NotStarted)
            {
                await TryRehydrateFromDatabaseAsync(id);
            }
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetPartyGroupName(id));

        var isDm = string.Equals(effectiveRole, "DungeonMaster", StringComparison.OrdinalIgnoreCase);

        if (isDm)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetPlayerGroupName(id));
            await Groups.AddToGroupAsync(Context.ConnectionId, GetDmGroupName(id));
            var dmProjection = _combatManager.CreateDmProjection(id);
            await Clients.Caller.SendAsync("CombatStateUpdated", dmProjection);
        }
        else
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetDmGroupName(id));
            await Groups.AddToGroupAsync(Context.ConnectionId, GetPlayerGroupName(id));
            var playerProjection = _combatManager.CreatePlayerProjection(id);
            await Clients.Caller.SendAsync("CombatStateUpdated", playerProjection);
        }
    }

    /// <summary>
    /// Remueve la conexión de los canales de combate de la Party.
    /// </summary>
    public async Task LeaveCombat(string? partyId)
    {
        if (!TryResolvePartyId(partyId, out var id))
        {
            return;
        }

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetDmGroupName(id));
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetPlayerGroupName(id));
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetPartyGroupName(id));
    }

    /// <summary>
    /// Inicializa un combate con la lista de combatientes provista (Acción del DM).
    /// </summary>
    public async Task InitializeCombat(string? partyId, InitializeLiveCombatRequest? request)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        if (request is null || request.Combatants is null)
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatRequest", "La solicitud de combate en vivo no es válida.");
        }
        if (request.Combatants.Count > MaxCombatantsPerSession)
        {
            throw CreateHubException("BAD_REQUEST", "CombatMaxCombatantsExceeded", "El número de combatientes excede el límite máximo permitido por sesión.");
        }
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        var combatants = new List<LiveCombatant>(request.Combatants.Count);
        foreach (var c in request.Combatants)
        {
            if (c is null || string.IsNullOrWhiteSpace(c.Name) || c.Name.Trim().Length > 150)
            {
                throw CreateHubException("BAD_REQUEST", "InvalidCombatantName", "Cada combatiente debe tener un nombre válido de hasta 150 caracteres.");
            }

            combatants.Add(new LiveCombatant(
                c.Id == Guid.Empty ? Guid.NewGuid() : c.Id,
                c.Name.Trim(),
                Math.Max(1, c.MaxHp),
                Math.Max(0, c.ArmorClass),
                c.IsPlayerCharacter,
                c.IsVisibleToPlayers,
                c.AssignedPlayerUserId,
                c.Initiative
            ));
        }

        var partyName = string.IsNullOrWhiteSpace(request.PartyName) ? "Encuentro en Vivo" : request.PartyName.Trim();
        _combatManager.InitializeCombat(id, partyName, combatants);
        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);

        var encounterStartedPayload = new
        {
            PartyId = id.ToString(),
            PartyName = partyName,
            StartedAt = DateTime.UtcNow
        };
        await Clients.Group(GetPartyGroupName(id)).SendAsync("EncounterStarted", encounterStartedPayload);
    }

    /// <summary>
    /// Registra la iniciativa ingresada por un Jugador o por el DM (opcional, puede ser nula).
    /// </summary>
    public async Task SubmitInitiative(string? partyId, Guid combatantId, decimal? initiative)
    {
        var id = ResolvePartyIdOrThrow(partyId);

        if (!await IsCallerDungeonMasterAsync(id))
        {
            var state = _combatManager.GetState(id);
            var target = state?.Combatants.FirstOrDefault(c => c.Id == combatantId);
            var currentUserId = Context.User?.GetUserId();
            var isOwn = target != null && currentUserId.HasValue &&
                (target.AssignedPlayerUserId == currentUserId.Value || target.Id == currentUserId.Value);

            if (!isOwn)
            {
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }
        }

        if (!_combatManager.SetInitiative(id, combatantId, initiative))
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Permite al DM forzar/sobreescribir la iniciativa de cualquier combatiente.
    /// </summary>
    public async Task OverrideInitiative(string? partyId, Guid combatantId, decimal? initiative)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        if (!_combatManager.SetInitiative(id, combatantId, initiative))
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Actualiza la iniciativa de un combatiente.
    /// Si el usuario tiene el rol de 'Player', solo puede actualizar la iniciativa de su propio combatiente.
    /// El Dungeon Master puede actualizar la iniciativa de cualquier combatiente.
    /// </summary>
    public async Task UpdateCombatantInitiative(string? partyId, string combatantId, decimal? newInitiative)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        if (string.IsNullOrWhiteSpace(combatantId) || !Guid.TryParse(combatantId.Trim(), out var parsedCombatantId))
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatRequest", "La solicitud de combate en vivo no es válida.");
        }

        var state = _combatManager.GetState(id);
        if (state == null)
        {
            throw CreateHubException("NOT_FOUND", "Errors.NotFoundDetail", "El recurso solicitado no existe.");
        }

        var targetCombatant = state.Combatants.FirstOrDefault(c => c.Id == parsedCombatantId);
        if (targetCombatant == null)
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        var isDm = await IsCallerDungeonMasterAsync(id);

        if (!isDm)
        {
            var currentUserId = Context.User?.GetUserId();
            var isOwnCombatant = false;

            if (currentUserId.HasValue)
            {
                if (targetCombatant.AssignedPlayerUserId.HasValue && targetCombatant.AssignedPlayerUserId.Value == currentUserId.Value)
                {
                    isOwnCombatant = true;
                }
                else if (targetCombatant.Id == currentUserId.Value)
                {
                    isOwnCombatant = true;
                }
            }

            if (!isOwnCombatant)
            {
                _logger.LogWarning("Acceso no autorizado: El usuario {UserId} intentó modificar la iniciativa del combatiente {CombatantId} ajeno", currentUserId, combatantId);
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }
        }

        if (!_combatManager.SetInitiative(id, parsedCombatantId, newInitiative))
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Actualiza las condiciones D&amp;D 2024, estado de concentración y death saves de un combatiente.
    /// El DM puede actualizar cualquier combatiente; un Jugador solo puede actualizar su propio personaje.
    /// </summary>
    public async Task UpdateCombatantConditions(string? partyId, string combatantId, string? conditions)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        if (string.IsNullOrWhiteSpace(combatantId) || !Guid.TryParse(combatantId.Trim(), out var parsedCombatantId))
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatRequest", "La solicitud de combate en vivo no es válida.");
        }

        var state = _combatManager.GetState(id);
        if (state == null)
        {
            throw CreateHubException("NOT_FOUND", "Errors.NotFoundDetail", "El recurso solicitado no existe.");
        }

        var targetCombatant = state.Combatants.FirstOrDefault(c => c.Id == parsedCombatantId);
        if (targetCombatant == null)
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        var isDm = await IsCallerDungeonMasterAsync(id);
        if (!isDm)
        {
            var currentUserId = Context.User?.GetUserId();
            var isOwnCombatant = currentUserId.HasValue && (
                (targetCombatant.AssignedPlayerUserId.HasValue && targetCombatant.AssignedPlayerUserId.Value == currentUserId.Value) ||
                targetCombatant.Id == currentUserId.Value
            );

            if (!isOwnCombatant)
            {
                _logger.LogWarning("Acceso no autorizado: El usuario {UserId} intentó modificar las condiciones del combatiente {CombatantId} ajeno", currentUserId, combatantId);
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }
        }

        if (!_combatManager.SetCombatantConditions(id, parsedCombatantId, conditions))
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Elimina un combatiente del combate activo y recalcula el SortOrder del resto de la lista (Acción exclusiva del DM).
    /// Emite el broadcast estándar 'CombatStateUpdated' a todos los clientes de ese PartyId.
    /// </summary>
    public async Task RemoveCombatant(string? partyId, string combatantId)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        if (string.IsNullOrWhiteSpace(combatantId) || !Guid.TryParse(combatantId.Trim(), out var parsedCombatantId))
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatRequest", "La solicitud de combate en vivo no es válida.");
        }

        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        if (!_combatManager.RemoveCombatant(id, parsedCombatantId))
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Auto-ordena los combatientes de acuerdo a la estrategia de SortMode especificada (Acción exclusiva del DM).
    /// Emite el broadcast estándar 'CombatStateUpdated' a todos los clientes de ese PartyId.
    /// </summary>
    public async Task AutoSortInitiative(string? partyId, SortMode mode)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        if (!_combatManager.AutoSortInitiative(id, mode))
        {
            throw CreateHubException("NOT_FOUND", "CombatNotInitialized", "El combate no ha sido inicializado para esta Party.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    private async Task<bool> IsCallerDungeonMasterAsync(Guid partyId)
    {
        var currentUserId = Context.User?.GetUserId();
        if (_scopeFactory != null && partyId != QuickSessionGuid)
        {
            if (!currentUserId.HasValue)
            {
                return false;
            }

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var partyRepo = scope.ServiceProvider.GetRequiredService<IPartyRepository>();
                var party = await partyRepo.GetByIdAsync(partyId);
                if (party == null)
                {
                    return false;
                }

                return party.OwnerUserId == currentUserId.Value ||
                    party.PartyMembers.Any(m => m.UserId == currentUserId.Value && string.Equals(m.Role, "DungeonMaster", StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al verificar rol de DM para la Party {PartyId}", partyId);
                return false;
            }
        }

        if (Context.Items.TryGetValue("Role", out var roleObj) && roleObj is string r)
        {
            return string.Equals(r, "DungeonMaster", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    /// <summary>
    /// Reordena un combatiente en la lista posicional mediante Drag and Drop (Acción exclusiva del DM).
    /// Infiere la Party desde el contexto de conexión activo asignado en JoinCombat.
    /// </summary>
    public async Task ReorderCombatant(string combatantId, int newIndex)
    {
        Guid? partyId = null;
        if (Context.Items.TryGetValue("PartyId", out var val))
        {
            if (val is Guid g)
            {
                partyId = g;
            }
            else if (val is string s && TryResolvePartyId(s, out var parsed))
            {
                partyId = parsed;
            }
        }

        if (!partyId.HasValue || !Guid.TryParse(combatantId, out var cId))
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatRequest", "La solicitud de combate en vivo no es válida.");
        }

        await EnsureCallerIsDungeonMasterOrThrowAsync(partyId.Value);

        if (!_combatManager.ReorderCombatant(partyId.Value, cId, newIndex))
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        await PersistCombatStateAsync(partyId.Value);
        await BroadcastCombatStateAsync(partyId.Value);
    }

    /// <summary>
    /// Reordena un combatiente especificando explícitamente el identificador de la Party (Acción exclusiva del DM).
    /// </summary>
    public async Task ReorderCombatantInParty(string? partyId, string combatantId, int newIndex)
    {
        var pId = ResolvePartyIdOrThrow(partyId);
        if (!Guid.TryParse(combatantId, out var cId))
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatRequest", "La solicitud de combate en vivo no es válida.");
        }

        await EnsureCallerIsDungeonMasterOrThrowAsync(pId);

        if (!_combatManager.ReorderCombatant(pId, cId, newIndex))
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        await PersistCombatStateAsync(pId);
        await BroadcastCombatStateAsync(pId);
    }

    /// <summary>
    /// Añade un nuevo combatiente rápido en caliente directamente al combate activo (Acción del DM).
    /// No requiere persistencia previa en la base de datos ni pertenencia a una Party formal.
    /// </summary>
    public async Task AddQuickCombatant(string? partyId, AddQuickCombatantRequest request)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);
        if (request is null || string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 150)
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatantName", "Cada combatiente debe tener un nombre válido de hasta 150 caracteres.");
        }

        var combatant = new LiveCombatant(
            Guid.NewGuid(),
            request.Name.Trim(),
            Math.Max(1, request.MaxHp),
            Math.Max(0, request.ArmorClass),
            request.IsPlayerCharacter,
            request.IsVisibleToPlayers,
            null,
            request.Initiative
        );

        _combatManager.AddCombatant(id, combatant);
        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Tira automáticamente la iniciativa para todos los monstruos/NPCs del combate (Acción del DM).
    /// </summary>
    public async Task AutoRollMonsters(string? partyId)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        _combatManager.AutoRollMonsters(id);
        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Inicia formalmente el combate, ordenando los combatientes por iniciativa y fijando la ronda 1 (Acción del DM).
    /// </summary>
    public async Task StartCombat(string? partyId)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        if (!_combatManager.StartCombat(id))
        {
            throw CreateHubException("NOT_FOUND", "CombatNotInitialized", "El combate no ha sido inicializado para esta Party.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);

        var state = _combatManager.GetState(id);
        var encounterStartedPayload = new
        {
            PartyId = id.ToString(),
            PartyName = state?.PartyName ?? "Encuentro en Vivo",
            StartedAt = DateTime.UtcNow
        };
        await Clients.Group(GetPartyGroupName(id)).SendAsync("EncounterStarted", encounterStartedPayload);
    }

    /// <summary>
    /// Permite al Dungeon Master incorporar directamente a un miembro de la Party al combate activo
    /// sin requerir confirmación previa ni invitación.
    /// Busca los datos del jugador (HP, CA, Nombre) en la base de datos de la Party,
    /// asigna una iniciativa nula (null), y lo agrega al estado en memoria al final de la lista con su SortOrder correspondiente.
    /// Finalmente, emite el broadcast estándar 'CombatStateUpdated' a todos los clientes de ese PartyId.
    /// </summary>
    public async Task ForceAddPartyMemberToCombat(string? partyId, string partyMemberUserId)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);
        if (string.IsNullOrWhiteSpace(partyMemberUserId))
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatRequest", "La solicitud de combate en vivo no es válida.");
        }

        Guid.TryParse(partyMemberUserId.Trim(), out var memberUserId);

        string name = "Héroe";
        int maxHp = 20;
        int currentHp = 20;
        int armorClass = 14;

        if (_scopeFactory != null && id == QuickSessionGuid)
        {
            var quickUserId = Context.User?.GetUserId();
            if (!quickUserId.HasValue)
            {
                _logger.LogWarning("Conexión anónima rechazada al intentar agregar un miembro a una sesión rápida de LiveCombat.");
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }
        }

        if (_scopeFactory != null && id != QuickSessionGuid)
        {
            Sparnarok.Api.Domain.Entities.Party? party;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var partyRepo = scope.ServiceProvider.GetRequiredService<IPartyRepository>();
                party = await partyRepo.GetByIdAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar la Party {PartyId} para el miembro {PartyMemberUserId}", id, partyMemberUserId);
                throw CreateHubException("PERSISTENCE_ERROR", "CombatPersistenceFailed", "No se pudo persistir el estado del combate en vivo.");
            }

            if (party != null)
            {
                var partyMember = party.PartyMembers.FirstOrDefault(pm =>
                    (memberUserId != Guid.Empty && (pm.UserId == memberUserId || pm.Id == memberUserId)) ||
                    pm.UserId.ToString().Equals(partyMemberUserId.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    pm.Id.ToString().Equals(partyMemberUserId.Trim(), StringComparison.OrdinalIgnoreCase));

                if (partyMember != null)
                {
                    name = !string.IsNullOrWhiteSpace(partyMember.InGameName) ? partyMember.InGameName.Trim() : name;

                    var creature = party.Members.FirstOrDefault(m =>
                        m.Name.Equals(partyMember.InGameName, StringComparison.OrdinalIgnoreCase) ||
                        (partyMember.Id != Guid.Empty && m.Id == partyMember.Id));

                    if (creature != null)
                    {
                        name = creature.Name;
                        maxHp = creature.HitPoints.Max;
                        currentHp = creature.HitPoints.Current;
                        armorClass = creature.EffectiveArmorClass;
                    }
                }
            }
        }

        _combatManager.ForceAddPartyMember(
            id,
            memberUserId != Guid.Empty ? memberUserId : null,
            name,
            maxHp,
            armorClass,
            currentHp
        );

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Permite que un Jugador miembro verificado de la Party se agregue voluntariamente a la lista de iniciativa del combate activo (Fase Lobby).
    /// </summary>
    public async Task JoinEncounter(string? partyId, LiveCombatantPlayerDto? playerStats)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        if (playerStats == null)
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatRequest", "La solicitud de combate en vivo no es válida.");
        }

        var userId = Context.User?.GetUserId();
        var isDm = false;

        if (_scopeFactory != null && id != QuickSessionGuid)
        {
            if (!userId.HasValue)
            {
                _logger.LogWarning("Conexión anónima rechazada en JoinEncounter para la Party {PartyId}", id);
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }

            Sparnarok.Api.Domain.Entities.Party? party;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var partyRepo = scope.ServiceProvider.GetRequiredService<IPartyRepository>();
                party = await partyRepo.GetByIdAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar la Party {PartyId} en JoinEncounter.", id);
                throw CreateHubException("PERSISTENCE_ERROR", "CombatPersistenceFailed", "No se pudo persistir el estado del combate en vivo.");
            }

            if (party == null)
            {
                throw CreateHubException("NOT_FOUND", "PartyNotFoundTitle", "Party no encontrada.");
            }

            var isOwner = party.OwnerUserId == userId.Value;
            var member = party.PartyMembers.FirstOrDefault(m => m.UserId == userId.Value);
            if (!isOwner && member == null)
            {
                _logger.LogWarning("Usuario {UserId} no pertenece a la Party {PartyId}; JoinEncounter denegado.", userId.Value, id);
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }

            isDm = isOwner || string.Equals(member?.Role, "DungeonMaster", StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            if (_scopeFactory != null && !userId.HasValue)
            {
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }

            isDm = await IsCallerDungeonMasterAsync(id);
        }

        var displayName = Context.User?.GetDisplayName() ?? "Héroe";
        var name = !string.IsNullOrWhiteSpace(playerStats.Name) ? playerStats.Name.Trim() : displayName;
        if (name.Length > 150)
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatantName", "Cada combatiente debe tener un nombre válido de hasta 150 caracteres.");
        }

        var maxHp = Math.Max(1, playerStats.MaxHp ?? 10);
        var currentHp = playerStats.CurrentHp ?? maxHp;

        var combatant = new LiveCombatant(
            playerStats.Id == Guid.Empty ? Guid.NewGuid() : playerStats.Id,
            name,
            maxHp,
            10,
            true,
            true,
            userId,
            playerStats.Initiative
        );
        combatant.CurrentHp = Math.Clamp(currentHp, 0, combatant.MaxHp);

        if (!_combatManager.UpsertPlayerCombatant(id, userId, isDm, combatant))
        {
            _logger.LogWarning("Usuario {UserId} intentó sobrescribir un combatiente ajeno ({CombatantId}) en JoinEncounter para Party {PartyId}.", userId, playerStats.Id, id);
            throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Avanza al siguiente turno de combate (Acción del DM).
    /// </summary>
    public async Task NextTurn(string? partyId)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        if (!_combatManager.NextTurn(id))
        {
            throw CreateHubException("NOT_FOUND", "CombatNotActive", "El combate no está activo o no tiene combatientes.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Retrocede al turno de combate anterior (Acción del DM).
    /// </summary>
    public async Task PreviousTurn(string? partyId)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        if (!_combatManager.PreviousTurn(id))
        {
            throw CreateHubException("NOT_FOUND", "CombatNotActive", "El combate no está activo o no tiene combatientes.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Modifica los puntos de golpe (HP) de un combatiente mediante un delta (Acción del DM).
    /// </summary>
    public async Task ModifyHp(string? partyId, Guid combatantId, int deltaHp)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        if (!_combatManager.ModifyCombatantHp(id, combatantId, deltaHp))
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Conmuta la visibilidad de un combatiente ante los jugadores (Acción del DM).
    /// </summary>
    public async Task ToggleVisibility(string? partyId, Guid combatantId, bool isVisible)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        if (!_combatManager.SetCombatantVisibility(id, combatantId, isVisible))
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Permite a un Jugador ajustar el HP de su propio Personaje Jugador (o al DM ajustar cualquier combatiente)
    /// directamente desde la Hoja de Personaje en Vivo.
    /// </summary>
    public async Task UpdateOwnCharacterHp(string? partyId, Guid combatantId, int deltaHp)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        if (Math.Abs(deltaHp) > 1000)
        {
            throw CreateHubException("BAD_REQUEST", "InvalidCombatRequest", "La solicitud de combate en vivo no es válida.");
        }

        var state = _combatManager.GetState(id);
        var target = state?.Combatants.FirstOrDefault(c => c.Id == combatantId);
        if (target == null)
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        var isDm = await IsCallerDungeonMasterAsync(id);
        if (!isDm)
        {
            var currentUserId = Context.User?.GetUserId();
            var isOwnPc = target.IsPlayerCharacter && currentUserId.HasValue && (
                (target.AssignedPlayerUserId.HasValue && target.AssignedPlayerUserId.Value == currentUserId.Value) ||
                target.Id == currentUserId.Value
            );

            if (!isOwnPc)
            {
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }
        }

        if (!_combatManager.ModifyCombatantHp(id, combatantId, deltaHp))
        {
            throw CreateHubException("NOT_FOUND", "CombatantNotFound", "El combatiente especificado no existe en este combate.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Evalúa de forma segura en servidor una tirada de dado desde la Hoja Interactiva en Vivo
    /// y la emite a todos los miembros conectados de la Party ('ReceiveCombatRoll').
    /// </summary>
    public async Task BroadcastCharacterRoll(string? partyId, BroadcastCharacterRollRequest? request)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        if (request == null ||
            string.IsNullOrWhiteSpace(request.CharacterName) ||
            string.IsNullOrWhiteSpace(request.Label) ||
            string.IsNullOrWhiteSpace(request.Formula))
        {
            throw CreateHubException("BAD_REQUEST", "InvalidRollRequest", "La solicitud de tirada de dado no es válida.");
        }

        var characterName = request.CharacterName.Trim();
        var label = request.Label.Trim();
        if (characterName.Length > 100 || label.Length > 120)
        {
            throw CreateHubException("BAD_REQUEST", "InvalidRollRequest", "La solicitud de tirada de dado no es válida.");
        }

        var userId = await EnsureCallerIsPartyMemberOrThrowAsync(id);

        // Throttling liviano anti-spam por conexión (máx. 15 tiradas cada 5 segundos)
        var now = DateTime.UtcNow;
        var rollTimestamps = Context.Items.TryGetValue("RollTimestamps", out var tsObj) && tsObj is Queue<DateTime> q
            ? q
            : new Queue<DateTime>();
        while (rollTimestamps.Count > 0 && (now - rollTimestamps.Peek()).TotalSeconds > 5)
        {
            rollTimestamps.Dequeue();
        }
        if (rollTimestamps.Count >= 15)
        {
            throw CreateHubException("RATE_LIMITED", "CombatRollRateLimited", "Demasiadas tiradas seguidas. Espera unos segundos antes de volver a tirar.");
        }
        rollTimestamps.Enqueue(now);
        Context.Items["RollTimestamps"] = rollTimestamps;

        if (!SafeDiceRoller.TryRoll(request.Formula, request.AdvantageMode, out var rolled) || rolled == null)
        {
            throw CreateHubException("BAD_REQUEST", "InvalidDiceFormula", "La fórmula de dado no es válida (ejemplo: 1d20+5, 2d6+3; máx. 20 dados de hasta 100 caras).");
        }

        var allowedRollTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Attack", "Damage", "Save", "Check", "HitDice" };
        var rollType = allowedRollTypes.Contains(request.RollType?.Trim() ?? string.Empty)
            ? request.RollType!.Trim()
            : "Check";

        var broadcastDto = new CombatRollBroadcastDto(
            Guid.NewGuid(),
            id,
            userId,
            characterName,
            label,
            rollType,
            rolled.NormalizedFormula,
            rolled.AdvantageMode,
            rolled.Rolls,
            rolled.Modifier,
            rolled.Total,
            rolled.IsCriticalSuccess,
            rolled.IsCriticalFailure,
            now);

        await Clients.Group(GetPartyGroupName(id)).SendAsync("ReceiveCombatRoll", broadcastDto);
    }

    /// <summary>
    /// Ejecuta un Descanso Corto (Short) o Descanso Largo (Long) en la Party.
    /// El Descanso Largo es exclusivo del DM; el Descanso Corto puede ser invocado por el DM (toda la Party)
    /// o por un Jugador únicamente sobre sus propios Personajes Jugadores.
    /// </summary>
    public async Task ExecutePartyRest(string? partyId, ExecutePartyRestRequest? request)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        if (request == null || string.IsNullOrWhiteSpace(request.RestType))
        {
            throw CreateHubException("BAD_REQUEST", "InvalidRestRequest", "Debes especificar un tipo de descanso válido (Short o Long).");
        }

        var trimmedType = request.RestType.Trim();
        var isLongRest = trimmedType.Equals("Long", StringComparison.OrdinalIgnoreCase);
        var isShortRest = trimmedType.Equals("Short", StringComparison.OrdinalIgnoreCase);
        if (!isLongRest && !isShortRest)
        {
            throw CreateHubException("BAD_REQUEST", "InvalidRestRequest", "Debes especificar un tipo de descanso válido (Short o Long).");
        }

        var normalizedRestType = isLongRest ? "Long" : "Short";
        var isDm = await IsCallerDungeonMasterAsync(id);
        HashSet<Guid>? allowedCombatantIds = null;

        if (isLongRest)
        {
            if (!isDm)
            {
                throw CreateHubException("FORBIDDEN", "CombatDmRequired", "Solo el Dungeon Master puede ejecutar esta acción de combate.");
            }
        }
        else if (!isDm)
        {
            var callerUserId = await EnsureCallerIsPartyMemberOrThrowAsync(id);
            var state = _combatManager.GetState(id);
            allowedCombatantIds = new HashSet<Guid>();
            if (state != null && callerUserId.HasValue)
            {
                foreach (var c in state.Combatants)
                {
                    if (c.IsPlayerCharacter &&
                        ((c.AssignedPlayerUserId.HasValue && c.AssignedPlayerUserId.Value == callerUserId.Value) ||
                         c.Id == callerUserId.Value))
                    {
                        allowedCombatantIds.Add(c.Id);
                    }
                }
            }

            if (request.ShortRestHealingByCombatantId != null &&
                request.ShortRestHealingByCombatantId.Keys.Any(cid => !allowedCombatantIds.Contains(cid)))
            {
                throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
            }
        }

        var restoredNames = _combatManager.ApplyPartyRest(
            id,
            isLongRest,
            request.ShortRestHealingByCombatantId,
            allowedCombatantIds);

        if (_combatManager.GetState(id) != null)
        {
            await PersistCombatStateAsync(id);
            await BroadcastCombatStateAsync(id);
        }

        var restEvent = new PartyRestExecutedDto(
            id,
            normalizedRestType,
            ClockMinutesAdvanced: isLongRest ? 480 : 60,
            ResetSpellSlots: isLongRest,
            RestoredCombatantNames: restoredNames,
            TimestampUtc: DateTime.UtcNow);

        await Clients.Group(GetPartyGroupName(id)).SendAsync("PartyRestExecuted", restEvent);
    }

    private async Task<Guid?> EnsureCallerIsPartyMemberOrThrowAsync(Guid partyId)
    {
        var currentUserId = Context.User?.GetUserId();
        if (_scopeFactory == null)
        {
            return currentUserId;
        }

        if (!currentUserId.HasValue)
        {
            throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
        }

        if (partyId == QuickSessionGuid)
        {
            return currentUserId;
        }

        Sparnarok.Api.Domain.Entities.Party? party;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var partyRepo = scope.ServiceProvider.GetRequiredService<IPartyRepository>();
            party = await partyRepo.GetByIdAsync(partyId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al verificar pertenencia a Party {PartyId}.", partyId);
            throw CreateHubException("PERSISTENCE_ERROR", "CombatPersistenceFailed", "No se pudo persistir el estado del combate en vivo.");
        }

        if (party == null)
        {
            throw CreateHubException("NOT_FOUND", "PartyNotFoundTitle", "Party no encontrada.");
        }

        var isMember = party.OwnerUserId == currentUserId.Value ||
            party.PartyMembers.Any(m => m.UserId == currentUserId.Value);
        if (!isMember)
        {
            throw CreateHubException("FORBIDDEN", "CombatAccessDenied", "No tienes autorización para acceder o modificar este combate en vivo.");
        }

        return currentUserId;
    }

    /// <summary>
    /// Finaliza el combate activo (Acción del DM).
    /// </summary>
    public async Task EndCombat(string? partyId)
    {
        var id = ResolvePartyIdOrThrow(partyId);
        await EnsureCallerIsDungeonMasterOrThrowAsync(id);

        if (!_combatManager.EndCombat(id))
        {
            throw CreateHubException("NOT_FOUND", "CombatNotInitialized", "El combate no ha sido inicializado para esta Party.");
        }

        await PersistCombatStateAsync(id);
        await BroadcastCombatStateAsync(id);
    }

    /// <summary>
    /// Emite proyecciones asimétricas diferenciadas: completa para el DM y censurada para Jugadores.
    /// Método interno/privado para evitar invocación directa desde clientes SignalR.
    /// </summary>
    private async Task BroadcastCombatStateAsync(Guid partyId)
    {
        var dmProjection = _combatManager.CreateDmProjection(partyId);
        var playerProjection = _combatManager.CreatePlayerProjection(partyId);

        await Clients.Group(GetDmGroupName(partyId))
            .SendAsync("CombatStateUpdated", dmProjection);

        await Clients.Group(GetPlayerGroupName(partyId))
            .SendAsync("CombatStateUpdated", playerProjection);
    }

    public static string GetDmGroupName(Guid partyId) => $"combat_{partyId}_dm";
    public static string GetPlayerGroupName(Guid partyId) => $"combat_{partyId}_player";
    public static string GetPartyGroupName(Guid partyId) => $"combat_{partyId}_party";

    /// <summary>
    /// Intenta restaurar el estado de combate persistido en la base de datos de la Party.
    /// </summary>
    private async Task TryRehydrateFromDatabaseAsync(Guid partyId)
    {
        if (_scopeFactory == null || partyId == Guid.Empty || partyId == QuickSessionGuid)
        {
            return;
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var partyRepo = scope.ServiceProvider.GetRequiredService<IPartyRepository>();
            var party = await partyRepo.GetByIdAsync(partyId);
            if (party != null && !string.IsNullOrWhiteSpace(party.CurrentCombatState))
            {
                _combatManager.RehydrateState(partyId, party.CurrentCombatState);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al rehidratar el estado de combate para la Party {PartyId}", partyId);
        }
    }

    /// <summary>
    /// Serializa y guarda el estado actual del combate en la entidad Party si no es una sala efímera.
    /// </summary>
    private async Task PersistCombatStateAsync(Guid partyId)
    {
        if (_scopeFactory == null || partyId == Guid.Empty || partyId == QuickSessionGuid)
        {
            return;
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var partyRepo = scope.ServiceProvider.GetRequiredService<IPartyRepository>();
            var party = await partyRepo.GetByIdAsync(partyId);
            if (party != null)
            {
                var serialized = _combatManager.SerializeState(partyId);
                party.SetCurrentCombatState(serialized);
                await partyRepo.UpdateAsync(party);
                await partyRepo.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al persistir el estado de combate para la Party {PartyId}", partyId);
            throw CreateHubException("PERSISTENCE_ERROR", "CombatPersistenceFailed", "No se pudo persistir el estado del combate en vivo.");
        }
    }

    /// <summary>
    /// Resuelve un identificador de Party válido (GUID no vacío) o el modo explícito de sesión rápida (<c>null</c> / <c>"quick-session"</c>).
    /// Rechaza cadenas arbitrarias, <c>"null"</c>, <c>"undefined"</c> o vacías para evitar colisiones silenciosas.
    /// </summary>
    public static bool TryResolvePartyId(string? partyId, out Guid id)
    {
        if (partyId is null)
        {
            id = QuickSessionGuid;
            return true;
        }

        var trimmed = partyId.Trim();
        if (string.Equals(trimmed, "quick-session", StringComparison.OrdinalIgnoreCase))
        {
            id = QuickSessionGuid;
            return true;
        }

        if (Guid.TryParse(trimmed, out id) && id != Guid.Empty)
        {
            return true;
        }

        id = Guid.Empty;
        return false;
    }
}
