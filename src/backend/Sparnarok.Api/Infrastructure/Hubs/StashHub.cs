using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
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

    public StashHub(IServiceScopeFactory? scopeFactory = null)
    {
        _scopeFactory = scopeFactory;
    }

    /// <summary>
    /// Une la conexión actual al grupo exclusivo de la Party identificada por <paramref name="partyId"/>
    /// validando membresía cuando existe acceso al repositorio de Parties.
    /// </summary>
    public async Task JoinPartyGroup(string partyId)
    {
        if (!Guid.TryParse(partyId, out var id))
        {
            return;
        }

        if (_scopeFactory != null)
        {
            var userId = Context.User?.GetUserId();
            if (!userId.HasValue)
            {
                return;
            }

            using var scope = _scopeFactory.CreateScope();
            var partyRepo = scope.ServiceProvider.GetRequiredService<IPartyRepository>();
            var party = await partyRepo.GetByIdAsync(id);
            if (party == null)
            {
                return;
            }

            var isMember = party.OwnerUserId == userId.Value ||
                party.PartyMembers.Any(m => m.UserId == userId.Value);

            if (!isMember)
            {
                return;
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
