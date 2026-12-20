using Google.Apis.Auth;
using Microsoft.AspNetCore.Http;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Exceptions;
using Sparnarok.Api.Application.Interfaces;

namespace Sparnarok.Api.Infrastructure.Services;

/// <summary>
/// Implementación de <see cref="IGoogleAuthService"/> que valida tokens de identidad emitidos por Google OAuth2.
/// </summary>
public class GoogleAuthService : IGoogleAuthService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<GoogleAuthService> _logger;
    private readonly IHostEnvironment? _environment;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="GoogleAuthService"/>.
    /// </summary>
    public GoogleAuthService(
        IConfiguration configuration,
        ILogger<GoogleAuthService> logger,
        IHostEnvironment? environment = null)
    {
        _configuration = configuration;
        _logger = logger;
        _environment = environment;
    }

    /// <inheritdoc />
    public async Task<GoogleTokenPayload?> ValidateGoogleTokenAsync(string idToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idToken))
        {
            return null;
        }

        // Soporte determinista únicamente para entornos de prueba, desarrollo local o habilitación explícita
        if (idToken.StartsWith("mock-google-token") || idToken.StartsWith("test-token-"))
        {
            var allowMockTokens =
                _environment?.IsDevelopment() == true ||
                _environment?.IsEnvironment("Testing") == true ||
                _configuration.GetValue<bool>("Authentication:AllowMockGoogleTokens");

            if (!allowMockTokens)
            {
                _logger.LogWarning("Rechazado token mock de Google en entorno {Environment}.", _environment?.EnvironmentName ?? "Unknown");
                return null;
            }

            var isUnverifiedMock = idToken.StartsWith("mock-google-token-unverified:", StringComparison.Ordinal);
            var parts = idToken.Split(':', 5);
            var email = parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]) ? parts[1] : "architect@sparnarok.dnd";
            var name = parts.Length > 2 && !string.IsNullOrWhiteSpace(parts[2]) ? parts[2] : "Sparnarok Architect";
            var sub = parts.Length > 3 && !string.IsNullOrWhiteSpace(parts[3]) ? parts[3] : $"google-sub-{Math.Abs(email.GetHashCode())}";
            var picture = parts.Length > 4 && !string.IsNullOrWhiteSpace(parts[4]) ? parts[4] : "https://lh3.googleusercontent.com/a/default-avatar=s96-c";

            return new GoogleTokenPayload(sub, email, name, picture, EmailVerified: !isUnverifiedMock);
        }

        var configuredClientId = _configuration["Authentication:Google:ClientId"];
        var hasValidClientId = !string.IsNullOrWhiteSpace(configuredClientId) &&
            !configuredClientId.StartsWith("mock-", StringComparison.OrdinalIgnoreCase);

        var isLocalDevOrTesting = _environment?.IsDevelopment() == true || _environment?.IsEnvironment("Testing") == true;
        if (!hasValidClientId && !isLocalDevOrTesting)
        {
            _logger.LogCritical("Authentication:Google:ClientId no está configurado correctamente para el entorno {Environment}. Se rechaza el token de Google.", _environment?.EnvironmentName ?? "Unknown");
            return null;
        }

        var validationSettings = new GoogleJsonWebSignature.ValidationSettings();

        if (hasValidClientId)
        {
            validationSettings.Audience = new[] { configuredClientId };
        }

        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken, validationSettings);
            if (payload == null)
            {
                return null;
            }

            if (!payload.EmailVerified)
            {
                _logger.LogWarning("Token de Google rechazado porque el correo {Email} no está verificado.", payload.Email);
            }

            return new GoogleTokenPayload(
                payload.Subject,
                payload.Email,
                payload.Name ?? payload.Email,
                payload.Picture,
                EmailVerified: payload.EmailVerified);
        }
        catch (InvalidJwtException ex)
        {
            _logger.LogWarning(ex, "Token de Google rechazado por firma o expiración inválida.");
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "Timeout al contactar los servidores de validación de Google.");
            throw new UpstreamServiceException(
                "GoogleOAuth",
                "Timeout al contactar los servidores de validación de Google.",
                StatusCodes.Status503ServiceUnavailable,
                ex);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Error de red al contactar los servidores de validación de Google.");
            throw new UpstreamServiceException(
                "GoogleOAuth",
                "No se pudo contactar a los servidores de validación de Google.",
                StatusCodes.Status502BadGateway,
                ex);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error inesperado al contactar los servidores de validación de Google.");
            throw new UpstreamServiceException(
                "GoogleOAuth",
                "Error inesperado al validar identidad con Google.",
                StatusCodes.Status502BadGateway,
                ex);
        }
    }
}
