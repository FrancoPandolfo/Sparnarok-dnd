using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Application.Interfaces;

/// <summary>
/// Resultado de validación criptográfica y de vigencia de un Personal Access Token.
/// </summary>
public record ApiTokenValidationResult(
    bool IsValid,
    string? FailureReason = null,
    UserApiToken? Token = null,
    ApplicationUser? User = null,
    bool IsAdmin = false,
    IReadOnlyList<string>? EffectiveScopes = null);

/// <summary>
/// Resultado de creación de un Personal Access Token (incluye el secreto en texto plano por única vez).
/// </summary>
public record CreatedApiTokenResult(
    UserApiToken Token,
    string PlainTextToken);

/// <summary>
/// Servicio de aplicación para emisión, hashing SHA-256, validación en tiempo constante y revocación de Personal Access Tokens (PAT).
/// </summary>
public interface IApiTokenService
{
    /// <summary>Límite máximo de tokens activos simultáneos por usuario.</summary>
    const int MaxActiveTokensPerUser = 25;

    /// <summary>Calcula el hash SHA-256 hexadecimal canónico de un token en texto plano.</summary>
    string ComputeHash(string rawToken);

    /// <summary>Genera y persiste un nuevo PAT para el usuario especificado.</summary>
    Task<CreatedApiTokenResult> CreateTokenAsync(
        Guid userId,
        CreateApiTokenRequestDto request,
        CancellationToken ct = default);

    /// <summary>Valida un PAT recibido en un header Bearer, verifica vigencia y calcula sus scopes efectivos en tiempo real.</summary>
    Task<ApiTokenValidationResult> ValidateTokenAsync(
        string rawToken,
        CancellationToken ct = default);
}
