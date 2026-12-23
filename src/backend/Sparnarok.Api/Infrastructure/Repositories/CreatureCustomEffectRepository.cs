using Microsoft.EntityFrameworkCore;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.Api.Infrastructure.Repositories;

/// <summary>
/// Implementación EF Core del repositorio de efectos custom de campaña por criatura.
/// </summary>
public sealed class CreatureCustomEffectRepository : ICreatureCustomEffectRepository
{
    private readonly SparnarokDbContext _context;

    public CreatureCustomEffectRepository(SparnarokDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<CreatureCustomEffect>> GetByCreatureIdAsync(
        Guid creatureId,
        CancellationToken ct = default)
    {
        return await _context.CreatureCustomEffects
            .AsNoTracking()
            .Where(e => e.CreatureId == creatureId)
            .OrderByDescending(e => e.IsActive)
            .ThenBy(e => e.Kind)
            .ThenBy(e => e.Name)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CreatureCustomEffect>> GetByCreatureIdsAsync(
        IReadOnlyCollection<Guid> creatureIds,
        CancellationToken ct = default)
    {
        if (creatureIds.Count == 0) return Array.Empty<CreatureCustomEffect>();
        return await _context.CreatureCustomEffects
            .AsNoTracking()
            .Where(e => creatureIds.Contains(e.CreatureId))
            .OrderByDescending(e => e.IsActive)
            .ThenBy(e => e.Name)
            .ToListAsync(ct);
    }

    public Task<CreatureCustomEffect?> GetByIdAsync(Guid effectId, CancellationToken ct = default) =>
        _context.CreatureCustomEffects.FirstOrDefaultAsync(e => e.Id == effectId, ct);

    public Task<int> CountByCreatureAsync(Guid creatureId, CancellationToken ct = default) =>
        _context.CreatureCustomEffects.CountAsync(e => e.CreatureId == creatureId, ct);

    public async Task AddAsync(CreatureCustomEffect effect, CancellationToken ct = default)
    {
        await _context.CreatureCustomEffects.AddAsync(effect, ct);
    }

    public Task UpdateAsync(CreatureCustomEffect effect, CancellationToken ct = default)
    {
        _context.CreatureCustomEffects.Update(effect);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(CreatureCustomEffect effect, CancellationToken ct = default)
    {
        _context.CreatureCustomEffects.Remove(effect);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        _context.SaveChangesAsync(ct);
}
