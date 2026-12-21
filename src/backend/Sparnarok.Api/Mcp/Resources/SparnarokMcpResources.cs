using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.Api.Mcp.Resources;

/// <summary>
/// Resources MCP de solo lectura que exponen contexto estructurado de Sparnarok (perfil, partys, notas, stash y resumen del bestiario).
/// </summary>
[McpServerResourceType]
public sealed class SparnarokMcpResources
{
    private readonly IMcpToolExecutionHelper _mcp;
    private readonly IPartyRepository _partyRepository;
    private readonly ISessionNoteRepository _noteRepository;
    private readonly SparnarokDbContext _context;

    public SparnarokMcpResources(
        IMcpToolExecutionHelper mcp,
        IPartyRepository partyRepository,
        ISessionNoteRepository noteRepository,
        SparnarokDbContext context)
    {
        _mcp = mcp;
        _partyRepository = partyRepository;
        _noteRepository = noteRepository;
        _context = context;
    }

    [McpServerResource(UriTemplate = "sparnarok://me", Name = "Current User Profile", MimeType = "application/json")]
    [Description("Returns the authenticated user's ID, email, display name, Admin flag, auth method, and active MCP scopes.")]
    public string GetCurrentUserProfile()
    {
        var caller = _mcp.AuthorizeCaller();
        var payload = new
        {
            userId = caller.UserId,
            email = caller.Principal.FindFirstValue(ClaimTypes.Email),
            displayName = caller.Principal.GetDisplayName(),
            isAdmin = caller.IsAdmin,
            authMethod = caller.Principal.IsApiTokenAuth() ? McpScopes.PatAuthMethod : "jwt",
            tokenId = caller.Principal.GetApiTokenId(),
            scopes = caller.Principal.IsApiTokenAuth()
                ? caller.Principal.GetMcpScopes().OrderBy(s => s, StringComparer.Ordinal).ToArray()
                : McpScopes.OrderedAll.Where(s => !McpScopes.RequiresAdmin(s) || caller.IsAdmin).ToArray()
        };

        return JsonSerializer.Serialize(payload, McpToolExecutionHelper.JsonOptions);
    }

    [McpServerResource(UriTemplate = "sparnarok://parties", Name = "My Parties", MimeType = "application/json")]
    [Description("Lists all Parties the authenticated user belongs to.")]
    public async Task<string> GetMyPartiesAsync(CancellationToken ct = default)
    {
        var caller = _mcp.AuthorizeCaller(McpScopes.PartiesRead, McpScopes.NotesRead);
        var parties = await _partyRepository.GetAllByUserIdAsync(caller.UserId, ct);
        var payload = parties.Select(p => new
        {
            p.Id,
            p.Name,
            IsOwner = p.OwnerUserId == caller.UserId,
            MemberCount = p.Members.Count,
            p.CreatedAt
        }).ToList();

        return JsonSerializer.Serialize(new { count = payload.Count, items = payload }, McpToolExecutionHelper.JsonOptions);
    }

    [McpServerResource(UriTemplate = "sparnarok://party/{partyId}/notes", Name = "Party Private Session Notes Index", MimeType = "application/json")]
    [Description("Returns an index of the caller's private session notes for the specified Party.")]
    public async Task<string> GetPartyNotesIndexAsync(Guid partyId, CancellationToken ct = default)
    {
        var caller = _mcp.AuthorizeCaller(McpScopes.NotesRead);
        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            throw new McpToolErrorException("NOT_FOUND", _mcp.Localize("PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId), caller.CorrelationId);
        }

        var isMember = party.OwnerUserId == caller.UserId || party.PartyMembers.Any(m => m.UserId == caller.UserId);
        if (!isMember)
        {
            throw new McpToolErrorException("FORBIDDEN", _mcp.Localize("NotPartyMemberDetail", "No pertenece a esta Party."), caller.CorrelationId);
        }

        var notes = await _noteRepository.GetAllByPartyAndOwnerAsync(partyId, caller.UserId, ct);
        var payload = notes.Select(n => new { n.Id, n.Title, n.CreatedAt, n.UpdatedAt }).ToList();

        return JsonSerializer.Serialize(new { partyId, partyName = party.Name, count = payload.Count, items = payload }, McpToolExecutionHelper.JsonOptions);
    }

    [McpServerResource(UriTemplate = "sparnarok://party/{partyId}/stash", Name = "Party Stash Snapshot", MimeType = "application/json")]
    [Description("Returns a live snapshot of a Party's shared Stash, total weight, and funds.")]
    public async Task<string> GetPartyStashSnapshotAsync(Guid partyId, CancellationToken ct = default)
    {
        var caller = _mcp.AuthorizeCaller(McpScopes.PartiesRead);
        var party = await _partyRepository.GetByIdWithDetailsAsync(partyId, ct);
        if (party is null)
        {
            throw new McpToolErrorException("NOT_FOUND", _mcp.Localize("PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId), caller.CorrelationId);
        }

        var isMember = party.OwnerUserId == caller.UserId || party.PartyMembers.Any(m => m.UserId == caller.UserId);
        if (!isMember)
        {
            throw new McpToolErrorException("FORBIDDEN", _mcp.Localize("NotPartyMemberDetail", "No pertenece a esta Party."), caller.CorrelationId);
        }

        var dto = new PartyStashResponseDto(
            party.Id,
            party.Name,
            party.TotalStashWeight,
            party.StashItems.Select(StashItemResponseDto.FromEntity).ToList(),
            PartyFundDto.FromEntity(party));

        return JsonSerializer.Serialize(dto, McpToolExecutionHelper.JsonOptions);
    }

    [McpServerResource(UriTemplate = "sparnarok://bestiary/summary", Name = "Bestiary Summary", MimeType = "application/json")]
    [Description("Returns summary counts of creatures, weapons, armors, and masteries available to the caller in the Sparnarok Codex.")]
    public async Task<string> GetBestiarySummaryAsync(CancellationToken ct = default)
    {
        var caller = _mcp.AuthorizeCaller(McpScopes.CodexRead);

        var visibleCreatures = await _context.Creatures
            .AsNoTracking()
            .Where(c => c.OwnerUserId == null || c.OwnerUserId == caller.UserId)
            .GroupBy(c => c.Type)
            .Select(g => new { Type = g.Key.ToString(), Count = g.Count() })
            .ToListAsync(ct);

        var weaponCount = await _context.Weapons.AsNoTracking().CountAsync(ct);
        var armorCount = await _context.Armors.AsNoTracking().CountAsync(ct);
        var masteryCount = await _context.WeaponMasteries.AsNoTracking().CountAsync(ct);

        var payload = new
        {
            totalCreatures = visibleCreatures.Sum(x => x.Count),
            creaturesByType = visibleCreatures,
            weaponsCount = weaponCount,
            armorsCount = armorCount,
            weaponMasteriesCount = masteryCount
        };

        return JsonSerializer.Serialize(payload, McpToolExecutionHelper.JsonOptions);
    }
}
