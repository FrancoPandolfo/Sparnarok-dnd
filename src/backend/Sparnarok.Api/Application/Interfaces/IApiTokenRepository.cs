using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Application.Interfaces;

/// <summary>
/// Repositorio de persistencia para los Personal Access Tokens (<see cref="UserApiToken"/>).
/// </summary>
public interface IApiTokenRepository
{
    /// <summary>Lista todos los tokens de un usuario ordenados del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<UserApiToken>> GetByUserIdAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Obtiene un token por su identificador garantizando que pertenezca al usuario indicado.</summary>
    Task<UserApiToken?> GetByIdAndUserIdAsync(Guid tokenId, Guid userId, CancellationToken ct = default);

    /// <summary>Busca un token por su hash SHA-256 incluyendo la entidad <see cref="ApplicationUser"/> asociada.</summary>
    Task<UserApiToken?> GetByHashWithUserAsync(string tokenHash, CancellationToken ct = default);

    /// <summary>Cuenta cuántos tokens activos (no revocados y no expirados) posee el usuario actualmente.</summary>
    Task<int> CountActiveByUserIdAsync(Guid userId, DateTime utcNow, CancellationToken ct = default);

    /// <summary>Registra un nuevo token en el contexto de persistencia.</summary>
    Task AddAsync(UserApiToken token, CancellationToken ct = default);

    /// <summary>Persiste los cambios pendientes en la base de datos.</summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}
