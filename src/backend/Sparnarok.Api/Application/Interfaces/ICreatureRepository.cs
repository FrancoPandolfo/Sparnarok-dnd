using Sparnarok.Api.Domain.Entities;
using Action = Sparnarok.Api.Domain.Entities.Action;

namespace Sparnarok.Api.Application.Interfaces;

/// <summary>
/// Contrato de repositorio para la gestión y persistencia del agregado <see cref="Creature"/>.
/// </summary>
public interface ICreatureRepository
{
    /// <summary>
    /// Obtiene todas las criaturas registradas con sus acciones y maestrías.
    /// </summary>
    Task<IReadOnlyList<Creature>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtiene las criaturas visibles para el usuario actual (públicas del bestiario y héroes custom propios).
    /// </summary>
    Task<IReadOnlyList<Creature>> GetAllAsync(Guid? currentUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtiene una página de criaturas visibles para el usuario actual junto con el total disponible.
    /// </summary>
    Task<(IReadOnlyList<Creature> Items, int TotalCount)> GetPagedAsync(
        Guid? currentUserId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtiene una criatura por su identificador único incluyendo sus acciones y maestrías asociadas.
    /// </summary>
    Task<Creature?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtiene una criatura por su identificador único asegurando que sea pública o pertenezca al usuario actual.
    /// </summary>
    Task<Creature?> GetByIdAsync(Guid id, Guid? currentUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtiene una criatura por su identificador único sin aplicar filtros de propiedad,
    /// permitiendo distinguir entre recurso inexistente (404) y acceso denegado (403) en operaciones mutantes.
    /// </summary>
    Task<Creature?> GetByIdUnfilteredAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifica si ya existe una criatura con el mismo nombre (sin distinguir mayúsculas) para el dueño indicado
    /// (o en el catálogo global si <paramref name="ownerUserId"/> es <c>null</c>).
    /// </summary>
    Task<bool> ExistsByNameAsync(
        string name,
        Guid? ownerUserId,
        Guid? excludeCreatureId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtiene las criaturas rastreadas del dueño indicado cuyos nombres normalizados (minúsculas) coincidan con la lista provista.
    /// </summary>
    Task<IReadOnlyList<Creature>> GetByNamesForOwnerAsync(
        IReadOnlyCollection<string> normalizedLowerNames,
        Guid? ownerUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Agrega una nueva criatura al almacén de persistencia.
    /// </summary>
    Task AddAsync(Creature creature, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registra una nueva acción táctica para una criatura en el almacén de persistencia.
    /// </summary>
    Task AddActionAsync(Action action, CancellationToken cancellationToken = default);

    /// <summary>
    /// Actualiza el estado persistido de una criatura.
    /// </summary>
    Task UpdateAsync(Creature creature, CancellationToken cancellationToken = default);

    /// <summary>
    /// Elimina una criatura del almacén de persistencia.
    /// </summary>
    Task DeleteAsync(Creature creature, CancellationToken cancellationToken = default);

    /// <summary>
    /// Guarda los cambios pendientes en el contexto de persistencia.
    /// </summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
