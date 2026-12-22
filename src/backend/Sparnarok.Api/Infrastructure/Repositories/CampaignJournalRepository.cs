using Microsoft.EntityFrameworkCore;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.Api.Infrastructure.Repositories;

/// <summary>
/// Implementación EF Core de <see cref="ICampaignJournalRepository"/> con consultas indexadas,
/// paginación y filtrado RLS en SQL para entradas ocultas.
/// </summary>
public sealed class CampaignJournalRepository : ICampaignJournalRepository
{
    private readonly SparnarokDbContext _context;

    public CampaignJournalRepository(SparnarokDbContext context)
    {
        _context = context;
    }

    public async Task<(IReadOnlyList<CampaignJournalEntry> Items, int TotalCount)> GetPagedAsync(
        Guid partyId,
        Guid callerUserId,
        bool callerIsDm,
        string? category = null,
        string? status = null,
        string? search = null,
        int page = 1,
        int pageSize = 25,
        CancellationToken ct = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 50);

        IQueryable<CampaignJournalEntry> query = _context.CampaignJournalEntries
            .AsNoTracking()
            .Where(e => e.PartyId == partyId);

        // RLS estricta a nivel de consulta SQL: los jugadores jamás ven entradas ocultas de otros autores
        if (!callerIsDm)
        {
            query = query.Where(e => e.IsVisibleToPlayers || e.AuthorUserId == callerUserId);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var normalizedCat = CampaignJournalEntry.NormalizeCategory(category);
            if (normalizedCat != null)
            {
                query = query.Where(e => e.Category == normalizedCat);
            }
            else
            {
                return (Array.Empty<CampaignJournalEntry>(), 0);
            }
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedStatus = CampaignJournalEntry.NormalizeStatus(status);
            if (normalizedStatus != null)
            {
                query = query.Where(e => e.Status == normalizedStatus);
            }
            else
            {
                return (Array.Empty<CampaignJournalEntry>(), 0);
            }
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(e =>
                e.Title.ToLower().Contains(term) ||
                e.ContentMarkdown.ToLower().Contains(term) ||
                (e.Tags != null && e.Tags.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(e => e.UpdatedAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(ct);

        return (items, totalCount);
    }

    public Task<CampaignJournalEntry?> GetByIdAsync(Guid entryId, CancellationToken ct = default) =>
        _context.CampaignJournalEntries.FirstOrDefaultAsync(e => e.Id == entryId, ct);

    public Task<CampaignJournalEntry?> FindByTitleAndCategoryAsync(
        Guid partyId,
        string title,
        string category,
        CancellationToken ct = default)
    {
        var lowerTitle = title.Trim().ToLowerInvariant();
        var normalizedCat = CampaignJournalEntry.NormalizeCategory(category) ?? category.Trim();
        return _context.CampaignJournalEntries.FirstOrDefaultAsync(
            e => e.PartyId == partyId &&
                 e.Category == normalizedCat &&
                 e.Title.ToLower() == lowerTitle,
            ct);
    }

    public Task<int> CountByPartyAsync(Guid partyId, CancellationToken ct = default) =>
        _context.CampaignJournalEntries.CountAsync(e => e.PartyId == partyId, ct);

    public async Task AddAsync(CampaignJournalEntry entry, CancellationToken ct = default)
    {
        await _context.CampaignJournalEntries.AddAsync(entry, ct);
    }

    public Task UpdateAsync(CampaignJournalEntry entry, CancellationToken ct = default)
    {
        _context.CampaignJournalEntries.Update(entry);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(CampaignJournalEntry entry, CancellationToken ct = default)
    {
        _context.CampaignJournalEntries.Remove(entry);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        _context.SaveChangesAsync(ct);
}
