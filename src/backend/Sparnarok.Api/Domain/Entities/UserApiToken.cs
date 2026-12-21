using Sparnarok.Api.Domain.Constants;

namespace Sparnarok.Api.Domain.Entities;

/// <summary>
/// Personal Access Token (PAT) emitido para un usuario autenticado con scopes granulares
/// para consumo seguro del Servidor MCP de Sparnarok y clientes automatizados.
/// Nunca persiste el secreto en texto plano: únicamente almacena el prefijo visual y el hash SHA-256.
/// </summary>
public class UserApiToken
{
    /// <summary>Identificador único del token.</summary>
    public Guid Id { get; private set; }

    /// <summary>Identificador del usuario propietario del token.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Nombre descriptivo asignado por el usuario (ej. "Antigravity Laptop").</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Prefijo visible del token para identificación en la interfaz (ej. "spk_live_aBcDeFg").</summary>
    public string TokenPrefix { get; private set; } = string.Empty;

    /// <summary>Hash SHA-256 en formato hexadecimal en minúsculas del token en texto plano.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>Scopes otorgados serializados en formato canónico delimitado por espacios.</summary>
    public string Scopes { get; private set; } = string.Empty;

    /// <summary>Fecha y hora UTC de creación del token.</summary>
    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>Fecha y hora UTC de expiración opcional (nulo significa sin vencimiento automático).</summary>
    public DateTime? ExpiresAtUtc { get; private set; }

    /// <summary>Fecha y hora UTC del último uso exitoso registrado del token.</summary>
    public DateTime? LastUsedAtUtc { get; private set; }

    /// <summary>Fecha y hora UTC de revocación manual (nulo si el token no fue revocado).</summary>
    public DateTime? RevokedAtUtc { get; private set; }

    /// <summary>Navegación al usuario propietario del token.</summary>
    public virtual ApplicationUser? User { get; private set; }

    /// <summary>Constructor protegido requerido por Entity Framework Core.</summary>
    protected UserApiToken() { }

    /// <summary>
    /// Crea una nueva instancia de <see cref="UserApiToken"/> lista para persistirse.
    /// </summary>
    public static UserApiToken Create(
        Guid userId,
        string name,
        string tokenPrefix,
        string tokenHash,
        IEnumerable<string> scopes,
        DateTime? expiresAtUtc = null,
        DateTime? createdAtUtc = null,
        Guid? id = null)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("El identificador de usuario no puede estar vacío.", nameof(userId));

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("El nombre del token no puede estar vacío.", nameof(name));

        if (string.IsNullOrWhiteSpace(tokenPrefix))
            throw new ArgumentException("El prefijo del token no puede estar vacío.", nameof(tokenPrefix));

        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new ArgumentException("El hash del token no puede estar vacío.", nameof(tokenHash));

        var normalizedScopes = McpScopes.NormalizeScopes(scopes);
        if (normalizedScopes.Count == 0)
            throw new ArgumentException("El token debe incluir al menos un scope válido.", nameof(scopes));

        if (normalizedScopes.Any(s => !McpScopes.IsValid(s)))
            throw new ArgumentException("Se especificó al menos un scope desconocido.", nameof(scopes));

        var now = createdAtUtc ?? DateTime.UtcNow;
        if (expiresAtUtc.HasValue && expiresAtUtc.Value <= now)
            throw new ArgumentException("La fecha de expiración debe ser posterior a la fecha de creación.", nameof(expiresAtUtc));

        return new UserApiToken
        {
            Id = id ?? Guid.NewGuid(),
            UserId = userId,
            Name = name.Trim(),
            TokenPrefix = tokenPrefix.Trim(),
            TokenHash = tokenHash.Trim().ToLowerInvariant(),
            Scopes = McpScopes.SerializeScopes(normalizedScopes),
            CreatedAtUtc = now,
            ExpiresAtUtc = expiresAtUtc
        };
    }

    /// <summary>Retorna la lista ordenada de scopes otorgados al token.</summary>
    public IReadOnlyList<string> GetScopeList() => McpScopes.ParseScopes(Scopes);

    /// <summary>Determina si el token incluye el scope especificado.</summary>
    public bool HasScope(string scope) =>
        !string.IsNullOrWhiteSpace(scope) &&
        GetScopeList().Contains(scope.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Determina si el token está activo (no revocado y no expirado) en el instante UTC indicado.</summary>
    public bool IsActive(DateTime utcNow) =>
        RevokedAtUtc is null && (!ExpiresAtUtc.HasValue || ExpiresAtUtc.Value > utcNow);

    /// <summary>Actualiza la marca temporal del último uso del token.</summary>
    public void MarkUsed(DateTime utcNow)
    {
        LastUsedAtUtc = utcNow;
    }

    /// <summary>Revoca el token de forma permanente (idempotente).</summary>
    public void Revoke(DateTime? utcNow = null)
    {
        RevokedAtUtc ??= utcNow ?? DateTime.UtcNow;
    }
}
