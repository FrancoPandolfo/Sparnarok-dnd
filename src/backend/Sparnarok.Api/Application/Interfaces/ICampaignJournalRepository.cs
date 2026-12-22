using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Application.Interfaces;

/// <summary>
/// Repositorio de persistencia para el Diario de Campaña compartido de cada Party.
/// Aplica aislamiento RLS en SQL cuando el consultante no es Dungeon Master.
/// </summary>
public interface ICampaignJournalRepository
{
    Task<(IReadOnlyList<CampaignJournalEntry> Items, int TotalCount)> GetPagedAsync(
        Guid partyId,
        Guid callerUserId,
        bool callerIsDm,
        string? category = null,
        string? status = null,
        string? search = null,
        int page = 1,
        int pageSize = 25,
        CancellationToken ct = default);

    Task<CampaignJournalEntry?> GetByIdAsync(Guid entryId, CancellationToken ct = default);

    Task<CampaignJournalEntry?> FindByTitleAndCategoryAsync(
        Guid partyId,
        string title,
        string category,
        CancellationToken ct = default);

    Task<int> CountByPartyAsync(Guid partyId, CancellationToken ct = default);

    Task AddAsync(CampaignJournalEntry entry, CancellationToken ct = default);

    Task UpdateAsync(CampaignJournalEntry entry, CancellationToken ct = default);

    Task DeleteAsync(CampaignJournalEntry entry, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
