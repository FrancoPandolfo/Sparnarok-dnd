using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Application.DTOs;

public record CampaignJournalEntryDto(
    Guid Id,
    Guid PartyId,
    Guid AuthorUserId,
    string Category,
    string Title,
    string ContentMarkdown,
    string Status,
    bool IsVisibleToPlayers,
    string? Tags,
    DateTime CreatedAt,
    DateTime UpdatedAt
)
{
    public static CampaignJournalEntryDto FromEntity(CampaignJournalEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new CampaignJournalEntryDto(
            entry.Id,
            entry.PartyId,
            entry.AuthorUserId,
            entry.Category,
            entry.Title,
            entry.ContentMarkdown,
            entry.Status,
            entry.IsVisibleToPlayers,
            entry.Tags,
            entry.CreatedAt,
            entry.UpdatedAt);
    }
}

public record PagedCampaignJournalResponseDto(
    Guid PartyId,
    string PartyName,
    bool IsDungeonMaster,
    bool AllowPlayerJournalContributions,
    IReadOnlyList<string> AllowedPlayerJournalCategories,
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<CampaignJournalEntryDto> Items
);

public record UpsertCampaignJournalEntryRequestDto(
    string Category,
    string Title,
    string ContentMarkdown,
    string? Status = "Active",
    bool? IsVisibleToPlayers = null,
    string? Tags = null,
    bool UpsertByTitle = false
);

public record UpdateCampaignJournalVisibilityRequestDto(
    bool IsVisibleToPlayers
);

public record UpdatePartyJournalSettingsRequestDto(
    bool AllowPlayerJournalContributions,
    List<string>? AllowedPlayerJournalCategories = null
);

public record PartyJournalSettingsDto(
    Guid PartyId,
    bool AllowPlayerJournalContributions,
    IReadOnlyList<string> AllowedPlayerJournalCategories
);

public record JournalRevealNotificationDto(
    Guid PartyId,
    Guid EntryId,
    string Category,
    string Title,
    DateTime RevealedAtUtc
);
