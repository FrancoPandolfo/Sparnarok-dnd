using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.SignalR;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Hubs;

namespace Sparnarok.Api.Mcp.Tools;

/// <summary>
/// Herramientas MCP para gestionar el Diario de Campaña compartido de una Party (Misiones, NPCs, Lugares, Facciones, Handouts y Lore)
/// con RLS estricta, permisos DM/Jugador y upsert sin duplicados.
/// </summary>
[McpServerToolType]
public sealed class CampaignJournalMcpTools
{
    private readonly IMcpToolExecutionHelper _mcp;
    private readonly IPartyRepository _partyRepository;
    private readonly ICampaignJournalRepository _journalRepository;
    private readonly IValidator<UpsertCampaignJournalEntryRequestDto> _entryValidator;
    private readonly IHubContext<LiveCombatHub>? _liveCombatHub;

    public CampaignJournalMcpTools(
        IMcpToolExecutionHelper mcp,
        IPartyRepository partyRepository,
        ICampaignJournalRepository journalRepository,
        IValidator<UpsertCampaignJournalEntryRequestDto> entryValidator,
        IHubContext<LiveCombatHub>? liveCombatHub = null)
    {
        _mcp = mcp;
        _partyRepository = partyRepository;
        _journalRepository = journalRepository;
        _entryValidator = entryValidator;
        _liveCombatHub = liveCombatHub;
    }

    private static bool IsPartyMember(Party party, Guid userId) =>
        party.OwnerUserId == userId || party.PartyMembers.Any(m => m.UserId == userId);

    private static bool IsDungeonMaster(Party party, Guid userId) =>
        party.OwnerUserId == userId ||
        party.PartyMembers.Any(m => m.UserId == userId && string.Equals(m.Role, "DungeonMaster", StringComparison.OrdinalIgnoreCase));

    [McpServerTool(Name = "list_campaign_journal")]
    [Description("Lists shared Campaign Journal entries (Quest, Npc, Location, Faction, Handout, Lore) for a Party. DMs see all entries; Players only see entries revealed to players or authored by themselves. Requires scope 'notes:read'.")]
    public Task<CallToolResult> ListCampaignJournalAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Optional category filter: Quest, Npc, Location, Faction, Handout, or Lore.")] string? category = null,
        [Description("Optional status filter: Active, Completed, Failed, or Hidden.")] string? status = null,
        [Description("Optional search term across title, content, and tags.")] string? search = null,
        [Description("1-based page number (default 1).")] int page = 1,
        [Description("Page size between 1 and 50 (default 25).")] int pageSize = 25,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("list_campaign_journal", McpScopes.NotesRead, async (caller, token) =>
        {
            var party = await _partyRepository.GetByIdAsync(partyId, token)
                ?? throw new McpToolErrorException("NOT_FOUND", $"Party '{partyId}' was not found.");

            if (!IsPartyMember(party, caller.UserId))
            {
                throw new McpToolErrorException("FORBIDDEN", "You must be a member of the Party to access its Campaign Journal.");
            }

            var isDm = IsDungeonMaster(party, caller.UserId);
            var (items, totalCount) = await _journalRepository.GetPagedAsync(
                party.Id,
                caller.UserId,
                isDm,
                category,
                status,
                search,
                page,
                pageSize,
                token);

            return new
            {
                partyId = party.Id,
                partyName = party.Name,
                isDungeonMaster = isDm,
                allowPlayerJournalContributions = party.AllowPlayerJournalContributions,
                allowedPlayerJournalCategories = party.GetAllowedPlayerJournalCategoriesList(),
                page = Math.Max(1, page),
                pageSize = Math.Clamp(pageSize, 1, 50),
                totalCount,
                items = items.Select(CampaignJournalEntryDto.FromEntity).ToList()
            };
        }, ct);
    }

    [McpServerTool(Name = "upsert_campaign_journal_entry")]
    [Description("Creates or updates (by title + category) a Campaign Journal entry in a Party. DMs can always upsert and control visibility; Players can only contribute when enabled by the DM for that category and cannot overwrite another author's entry. Requires scope 'notes:write'.")]
    public Task<CallToolResult> UpsertCampaignJournalEntryAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Entry category: Quest, Npc, Location, Faction, Handout, or Lore.")] string category,
        [Description("Entry title (max 150 chars). Used with category for idempotent upsert.")] string title,
        [Description("Markdown body content (max 10,000 chars).")] string contentMarkdown,
        [Description("Optional status: Active, Completed, Failed, or Hidden (default Active).")] string? status = "Active",
        [Description("Optional visibility for players (DM only; defaults to false for DM, always true for Players).")] bool? isVisibleToPlayers = null,
        [Description("Optional comma-separated tags (max 250 chars).")] string? tags = null,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("upsert_campaign_journal_entry", McpScopes.NotesWrite, async (caller, token) =>
        {
            var dto = new UpsertCampaignJournalEntryRequestDto(
                category,
                title,
                contentMarkdown,
                status,
                isVisibleToPlayers,
                tags,
                UpsertByTitle: true);

            var validation = await _entryValidator.ValidateAsync(dto, token);
            if (!validation.IsValid)
            {
                var firstErr = validation.Errors.FirstOrDefault()?.ErrorMessage ?? "Validation failed.";
                throw new McpToolErrorException("VALIDATION_ERROR", firstErr);
            }

            var party = await _partyRepository.GetByIdAsync(partyId, token)
                ?? throw new McpToolErrorException("NOT_FOUND", $"Party '{partyId}' was not found.");

            if (!IsPartyMember(party, caller.UserId))
            {
                throw new McpToolErrorException("FORBIDDEN", "You must be a member of the Party to contribute to its Campaign Journal.");
            }

            var isDm = IsDungeonMaster(party, caller.UserId);
            var normalizedCategory = CampaignJournalEntry.NormalizeCategory(category)!;

            if (!isDm && !party.IsJournalCategoryAllowedForPlayers(normalizedCategory))
            {
                throw new McpToolErrorException("FORBIDDEN", "The Dungeon Master has not enabled player contributions for this category.");
            }

            var existing = await _journalRepository.FindByTitleAndCategoryAsync(party.Id, title, normalizedCategory, token);
            if (existing != null)
            {
                if (!isDm && existing.AuthorUserId != caller.UserId)
                {
                    throw new McpToolErrorException("FORBIDDEN", "Only the Dungeon Master or original author can update this entry.");
                }

                var wasHidden = !existing.IsVisibleToPlayers;
                existing.Update(title, contentMarkdown, normalizedCategory, status, tags);
                if (isDm && isVisibleToPlayers.HasValue)
                {
                    existing.SetVisibility(isVisibleToPlayers.Value);
                }

                await _journalRepository.UpdateAsync(existing, token);
                await _journalRepository.SaveChangesAsync(token);

                if (isDm && wasHidden && existing.IsVisibleToPlayers)
                {
                    await TryNotifyRevealAsync(party.Id, existing, token);
                }

                return new { status = "updated", entry = CampaignJournalEntryDto.FromEntity(existing) };
            }

            var currentCount = await _journalRepository.CountByPartyAsync(party.Id, token);
            if (currentCount >= CampaignJournalEntry.MaxEntriesPerParty)
            {
                throw new McpToolErrorException("LIMIT_EXCEEDED", $"Maximum limit of {CampaignJournalEntry.MaxEntriesPerParty} journal entries reached for this Party.");
            }

            var initialVisibility = isDm ? (isVisibleToPlayers ?? false) : true;
            var created = new CampaignJournalEntry(
                Guid.NewGuid(),
                party.Id,
                caller.UserId,
                normalizedCategory,
                title,
                contentMarkdown,
                status,
                initialVisibility,
                tags);

            await _journalRepository.AddAsync(created, token);
            await _journalRepository.SaveChangesAsync(token);

            if (isDm && created.IsVisibleToPlayers)
            {
                await TryNotifyRevealAsync(party.Id, created, token);
            }

            return new { status = "created", entry = CampaignJournalEntryDto.FromEntity(created) };
        }, ct);
    }

    [McpServerTool(Name = "set_journal_entry_visibility")]
    [Description("Reveals or hides a Campaign Journal entry for players in a Party (Dungeon Master only). Revealing triggers a live notification. Requires scope 'notes:write'.")]
    public Task<CallToolResult> SetJournalEntryVisibilityAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Unique GUID of the Campaign Journal entry.")] Guid entryId,
        [Description("True to reveal to players, false to hide from players.")] bool isVisibleToPlayers,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("set_journal_entry_visibility", McpScopes.NotesWrite, async (caller, token) =>
        {
            var party = await _partyRepository.GetByIdAsync(partyId, token)
                ?? throw new McpToolErrorException("NOT_FOUND", $"Party '{partyId}' was not found.");

            if (!IsDungeonMaster(party, caller.UserId))
            {
                throw new McpToolErrorException("FORBIDDEN", "Only the Party's Dungeon Master can reveal or hide journal entries.");
            }

            var entry = await _journalRepository.GetByIdAsync(entryId, token);
            if (entry == null || entry.PartyId != party.Id)
            {
                throw new McpToolErrorException("NOT_FOUND", $"Journal entry '{entryId}' was not found in Party '{partyId}'.");
            }

            var wasHidden = !entry.IsVisibleToPlayers;
            entry.SetVisibility(isVisibleToPlayers);

            await _journalRepository.UpdateAsync(entry, token);
            await _journalRepository.SaveChangesAsync(token);

            if (wasHidden && entry.IsVisibleToPlayers)
            {
                await TryNotifyRevealAsync(party.Id, entry, token);
            }

            return new { entry = CampaignJournalEntryDto.FromEntity(entry) };
        }, ct);
    }

    private async Task TryNotifyRevealAsync(Guid partyId, CampaignJournalEntry entry, CancellationToken ct)
    {
        if (_liveCombatHub == null) return;
        try
        {
            await _liveCombatHub.Clients
                .Group(LiveCombatHub.GetPartyGroupName(partyId))
                .SendAsync(
                    "ReceiveJournalReveal",
                    new JournalRevealNotificationDto(partyId, entry.Id, entry.Category, entry.Title, DateTime.UtcNow),
                    ct);
        }
        catch
        {
            // No bloquear la herramienta MCP si falla la notificación efímera SignalR
        }
    }
}
