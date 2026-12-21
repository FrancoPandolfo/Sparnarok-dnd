using Microsoft.EntityFrameworkCore;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Persistence;
using Action = Sparnarok.Api.Domain.Entities.Action;

namespace Sparnarok.Api.Infrastructure.Repositories;

/// <summary>
/// Implementación de repositorio para <see cref="Creature"/> basada en Entity Framework Core.
/// </summary>
public class CreatureRepository : ICreatureRepository
{
    private readonly SparnarokDbContext _context;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="CreatureRepository"/>.
    /// </summary>
    /// <param name="context">Contexto de base de datos EF Core.</param>
    public CreatureRepository(SparnarokDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<Creature>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return GetAllAsync(null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Creature>> GetAllAsync(Guid? currentUserId, CancellationToken cancellationToken = default)
    {
        return await _context.Creatures
            .Include(c => c.Actions)
                .ThenInclude(a => a.AssociatedMastery)
            .Include(c => c.KnownMasteries)
            .Include(c => c.EquippedArmor)
            .Include(c => c.EquippedShield)
            .Where(c => c.OwnerUserId == null || (currentUserId.HasValue && c.OwnerUserId == currentUserId.Value))
            .OrderBy(c => c.Name)
            .AsSplitQuery()
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<(IReadOnlyList<Creature> Items, int TotalCount)> GetPagedAsync(
        Guid? currentUserId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = _context.Creatures
            .AsNoTracking()
            .Where(c => c.OwnerUserId == null || (currentUserId.HasValue && c.OwnerUserId == currentUserId.Value));

        var totalCount = await baseQuery.CountAsync(cancellationToken);
        var items = await baseQuery
            .OrderBy(c => c.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(c => c.Actions)
                .ThenInclude(a => a.AssociatedMastery)
            .Include(c => c.KnownMasteries)
            .Include(c => c.EquippedArmor)
            .Include(c => c.EquippedShield)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    /// <inheritdoc />
    public Task<Creature?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return GetByIdAsync(id, null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Creature?> GetByIdAsync(Guid id, Guid? currentUserId, CancellationToken cancellationToken = default)
    {
        return await _context.Creatures
            .Include(c => c.Actions)
                .ThenInclude(a => a.AssociatedMastery)
            .Include(c => c.KnownMasteries)
            .Include(c => c.EquippedArmor)
            .Include(c => c.EquippedShield)
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == id && (c.OwnerUserId == null || (currentUserId.HasValue && c.OwnerUserId == currentUserId.Value)), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Creature?> GetByIdUnfilteredAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.Creatures
            .Include(c => c.Actions)
                .ThenInclude(a => a.AssociatedMastery)
            .Include(c => c.KnownMasteries)
            .Include(c => c.EquippedArmor)
            .Include(c => c.EquippedShield)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> ExistsByNameAsync(
        string name,
        Guid? ownerUserId,
        Guid? excludeCreatureId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var normalized = name.Trim().ToLowerInvariant();
        return await _context.Creatures
            .AsNoTracking()
            .AnyAsync(
                c => c.OwnerUserId == ownerUserId
                    && c.Name.ToLower() == normalized
                    && (!excludeCreatureId.HasValue || c.Id != excludeCreatureId.Value),
                cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Creature>> GetByNamesForOwnerAsync(
        IReadOnlyCollection<string> normalizedLowerNames,
        Guid? ownerUserId,
        CancellationToken cancellationToken = default)
    {
        if (normalizedLowerNames is null || normalizedLowerNames.Count == 0)
        {
            return Array.Empty<Creature>();
        }

        return await _context.Creatures
            .Include(c => c.Actions)
                .ThenInclude(a => a.AssociatedMastery)
            .Include(c => c.KnownMasteries)
            .Include(c => c.EquippedArmor)
            .Include(c => c.EquippedShield)
            .AsSplitQuery()
            .Where(c => c.OwnerUserId == ownerUserId && normalizedLowerNames.Contains(c.Name.ToLower()))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task AddAsync(Creature creature, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(creature);
        await _context.Creatures.AddAsync(creature, cancellationToken);
    }

    /// <inheritdoc />
    public async Task AddActionAsync(Action action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        await _context.Actions.AddAsync(action, cancellationToken);
    }

    /// <inheritdoc />
    public Task UpdateAsync(Creature creature, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(creature);
        _context.Creatures.Update(creature);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DeleteAsync(Creature creature, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(creature);
        _context.Creatures.Remove(creature);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.SaveChangesAsync(cancellationToken);
    }
}
