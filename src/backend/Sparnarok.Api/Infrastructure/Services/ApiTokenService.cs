using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Infrastructure.Services;

/// <summary>
/// Implementación segura de <see cref="IApiTokenService"/> usando entropía criptográfica (256 bits),
/// hash SHA-256 y comparación en tiempo constante (<see cref="CryptographicOperations.FixedTimeEquals"/>).
/// </summary>
public class ApiTokenService : IApiTokenService
{
    private const int SecretByteLength = 32;
    private const int VisiblePrefixLength = 16;
    private static readonly TimeSpan LastUsedUpdateThrottle = TimeSpan.FromMinutes(1);

    private readonly IApiTokenRepository _repository;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ApiTokenService> _logger;

    public ApiTokenService(
        IApiTokenRepository repository,
        IJwtTokenService jwtTokenService,
        ILogger<ApiTokenService> logger,
        TimeProvider? timeProvider = null)
    {
        _repository = repository;
        _jwtTokenService = jwtTokenService;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public string ComputeHash(string rawToken)
    {
        if (string.IsNullOrEmpty(rawToken))
        {
            return string.Empty;
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <inheritdoc />
    public async Task<CreatedApiTokenResult> CreateTokenAsync(
        Guid userId,
        CreateApiTokenRequestDto request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var randomBytes = RandomNumberGenerator.GetBytes(SecretByteLength);
        var encodedSecret = WebEncoders.Base64UrlEncode(randomBytes);
        var plainTextToken = $"{McpScopes.TokenPrefix}{encodedSecret}";
        var tokenPrefix = plainTextToken.Length > VisiblePrefixLength
            ? plainTextToken[..VisiblePrefixLength]
            : plainTextToken;
        var tokenHash = ComputeHash(plainTextToken);

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        DateTime? expiresAtUtc = request.ExpiresInDays.HasValue
            ? now.AddDays(request.ExpiresInDays.Value)
            : null;

        var entity = UserApiToken.Create(
            userId: userId,
            name: request.Name,
            tokenPrefix: tokenPrefix,
            tokenHash: tokenHash,
            scopes: request.Scopes,
            expiresAtUtc: expiresAtUtc,
            createdAtUtc: now);

        await _repository.AddAsync(entity, ct);
        await _repository.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Personal Access Token {TokenId} ({TokenPrefix}...) creado para usuario {UserId} con scopes [{Scopes}].",
            entity.Id,
            entity.TokenPrefix,
            userId,
            entity.Scopes);

        return new CreatedApiTokenResult(entity, plainTextToken);
    }

    /// <inheritdoc />
    public async Task<ApiTokenValidationResult> ValidateTokenAsync(
        string rawToken,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawToken) ||
            !rawToken.StartsWith(McpScopes.TokenPrefix, StringComparison.Ordinal) ||
            rawToken.Length < McpScopes.TokenPrefix.Length + 16)
        {
            return new ApiTokenValidationResult(false, "MalformedToken");
        }

        var computedHash = ComputeHash(rawToken);
        var token = await _repository.GetByHashWithUserAsync(computedHash, ct);
        if (token is null || token.User is null)
        {
            return new ApiTokenValidationResult(false, "TokenNotFound");
        }

        // Comparación en tiempo constante del hash hexadecimal para defensa en profundidad
        var storedHashBytes = Encoding.ASCII.GetBytes(token.TokenHash);
        var computedHashBytes = Encoding.ASCII.GetBytes(computedHash);
        if (storedHashBytes.Length != computedHashBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(storedHashBytes, computedHashBytes))
        {
            return new ApiTokenValidationResult(false, "HashMismatch");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (token.RevokedAtUtc.HasValue)
        {
            return new ApiTokenValidationResult(false, "TokenRevoked");
        }

        if (token.ExpiresAtUtc.HasValue && token.ExpiresAtUtc.Value <= now)
        {
            return new ApiTokenValidationResult(false, "TokenExpired");
        }

        // Actualizar LastUsedAtUtc de forma amortiguada para evitar contención de escrituras bajo alta concurrencia
        if (!token.LastUsedAtUtc.HasValue || now - token.LastUsedAtUtc.Value >= LastUsedUpdateThrottle)
        {
            token.MarkUsed(now);
            try
            {
                await _repository.SaveChangesAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "No se pudo actualizar LastUsedAtUtc para el token {TokenId}.", token.Id);
            }
        }

        var isAdmin = _jwtTokenService.IsAdminEmail(token.User.Email);
        var effectiveScopes = token.GetScopeList()
            .Where(scope => !McpScopes.RequiresAdmin(scope) || isAdmin)
            .ToList();

        return new ApiTokenValidationResult(
            IsValid: true,
            FailureReason: null,
            Token: token,
            User: token.User,
            IsAdmin: isAdmin,
            EffectiveScopes: effectiveScopes);
    }
}
