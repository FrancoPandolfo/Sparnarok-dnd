using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;

namespace Sparnarok.Api.Infrastructure.Hubs;

/// <summary>
/// Hub de SignalR para la sincronización en tiempo real del alijo de la Party,
/// fondos monetarios, cola de fabricación de downtime y registros de auditoría.
/// </summary>
[Authorize]
public class StashHub : Hub
{
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly ILogger<StashHub> _logger;
    private readonly IStringLocalizer<SharedResource>? _localizer;

    public StashHub(
        IServiceScopeFactory? scopeFactory = null,
        ILogger<StashHub>? logger = null,
        IStringLocalizer<SharedResource>? localizer = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<StashHub>.Instance;
        _localizer = localizer;
    }

    private HubException CreateHubException(string errorCode, string resourceKey, string fallback)
    {
        var message = fallback;
        if (_localizer != null)
        {
            var localized = _localizer[resourceKey];
            if (!localized.ResourceNotFound && !string.IsNullOrWhiteSpace(localized.Value))
            {
                message = localized.Value;
            }
        }
        return new HubException($"[{errorCode}] {message}");
    }

    /// <summary>
    /// Une la conexión actual al grupo exclusivo de la Party identificada por <paramref name="partyId"/>
    /// validando membresía cuando existe acceso al repositorio de Parties.
    /// </summary>
    public async Task JoinPartyGroup(string partyId)
    {
        if (!Guid.TryParse(partyId, out var id) || id == Guid.Empty)
        {
            throw CreateHubException("BAD_REQUEST", "InvalidPartyIdentifier", "El identificador de Party provisto no es válido.");
        }

        if (_scopeFactory != null)
        {
            var userId = Context.User?.GetUserId();
            if (!userId.HasValue)
            {
                _logger.LogWarning("Conexión anónima rechazada en StashHub para Party {PartyId}.", id);
                throw CreateHubException("FORBIDDEN", "StashAccessDenied", "No tienes autorización para acceder al alijo de esta Party.");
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
                _logger.LogError(ex, "Error de persistencia al consultar la Party {PartyId} en StashHub.", id);
                throw CreateHubException("PERSISTENCE_ERROR", "StashPersistenceFailed", "No se pudo consultar la Party para conectarse al alijo en tiempo real.");
            }

            if (party == null)
            {
                throw CreateHubException("NOT_FOUND", "PartyNotFoundTitle", "Party no encontrada.");
            }

            var isMember = party.OwnerUserId == userId.Value ||
                party.PartyMembers.Any(m => m.UserId == userId.Value);

            if (!isMember)
            {
                _logger.LogWarning("Usuario {UserId} no pertenece a la Party {PartyId}; acceso a StashHub denegado.", userId.Value, id);
                throw CreateHubException("FORBIDDEN", "StashAccessDenied", "No tienes autorización para acceder al alijo de esta Party.");
            }
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetGroupName(id));
    }

    /// <summary>
    /// Alias de compatibilidad para unirse al grupo de Stash de la Party.
    /// </summary>
    public async Task JoinPartyStash(string partyId)
    {
        await JoinPartyGroup(partyId);
    }

    /// <summary>
    /// Remueve la conexión actual del grupo exclusivo de la Party.
    /// </summary>
    public async Task LeavePartyGroup(string partyId)
    {
        if (Guid.TryParse(partyId, out var id))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetGroupName(id));
        }
    }

    /// <summary>
    /// Alias de compatibilidad para abandonar el grupo de Stash de la Party.
    /// </summary>
    public async Task LeavePartyStash(string partyId)
    {
        await LeavePartyGroup(partyId);
    }

    /// <summary>
    /// Obtiene el nombre del grupo de SignalR para una party dada.
    /// </summary>
    public static string GetGroupName(Guid partyId) => $"party_{partyId}";
}
