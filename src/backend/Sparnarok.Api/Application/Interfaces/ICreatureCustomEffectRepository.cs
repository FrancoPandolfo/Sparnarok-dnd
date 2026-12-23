using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Application.Interfaces;

/// <summary>
/// Repositorio para la gestión de efectos custom de campaña asociados a criaturas y personajes.
/// </summary>
public interface ICreatureCustomEffectRepository
{
    Task<IReadOnlyList<CreatureCustomEffect>> GetByCreatureIdAsync(Guid creatureId, CancellationToken ct = default);
    Task<IReadOnlyList<CreatureCustomEffect>> GetByCreatureIdsAsync(IReadOnlyCollection<Guid> creatureIds, CancellationToken ct = default);
    Task<CreatureCustomEffect?> GetByIdAsync(Guid effectId, CancellationToken ct = default);
    Task<int> CountByCreatureAsync(Guid creatureId, CancellationToken ct = default);
    Task AddAsync(CreatureCustomEffect effect, CancellationToken ct = default);
    Task UpdateAsync(CreatureCustomEffect effect, CancellationToken ct = default);
    Task DeleteAsync(CreatureCustomEffect effect, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
