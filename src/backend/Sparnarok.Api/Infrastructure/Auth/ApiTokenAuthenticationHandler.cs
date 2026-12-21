using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Constants;

namespace Sparnarok.Api.Infrastructure.Auth;

/// <summary>
/// Manejador de autenticación para Personal Access Tokens (<c>Authorization: Bearer spk_live_...</c>).
/// Coexiste con <c>JwtBearer</c> mediante un Policy Scheme para habilitar autenticación dual sin afectar JWT ni SignalR.
/// </summary>
public class ApiTokenAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    /// <summary>Nombre del esquema de autenticación por Personal Access Token.</summary>
    public const string SchemeName = "ApiToken";

    /// <summary>Nombre del Policy Scheme compuesto que enruta dinámicamente entre JWT y PAT.</summary>
    public const string DualPolicyScheme = "JwtOrApiToken";

    private readonly IApiTokenService _apiTokenService;
    private readonly IMcpAccessWhitelistService? _whitelistService;

    public ApiTokenAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IApiTokenService apiTokenService,
        IMcpAccessWhitelistService? whitelistService = null)
        : base(options, logger, encoder)
    {
        _apiTokenService = apiTokenService;
        _whitelistService = whitelistService;
    }

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var authHeader = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(authHeader) ||
            !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var rawToken = authHeader["Bearer ".Length..].Trim();
        if (!rawToken.StartsWith(McpScopes.TokenPrefix, StringComparison.Ordinal))
        {
            return AuthenticateResult.NoResult();
        }

        var validation = await _apiTokenService.ValidateTokenAsync(rawToken, Context.RequestAborted);
        if (!validation.IsValid || validation.Token is null || validation.User is null)
        {
            Logger.LogWarning("Autenticación PAT rechazada ({Reason}).", validation.FailureReason ?? "Unknown");
            return AuthenticateResult.Fail($"Invalid API token: {validation.FailureReason ?? "Unknown"}");
        }

        var user = validation.User;
        var token = validation.Token;

        if (_whitelistService is not null && !_whitelistService.IsAllowed(user.Email, validation.IsAdmin))
        {
            Logger.LogWarning("Autenticación PAT rechazada: usuario '{Email}' no se encuentra en la whitelist MCP.", user.Email);
            return AuthenticateResult.Fail("API token owner is not authorized in the MCP whitelist.");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.DisplayName),
            new(McpScopes.TokenIdClaimType, token.Id.ToString()),
            new(McpScopes.AuthMethodClaimType, McpScopes.PatAuthMethod)
        };

        if (validation.IsAdmin)
        {
            claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        }

        if (!string.IsNullOrWhiteSpace(user.AvatarUrl))
        {
            claims.Add(new Claim("picture", user.AvatarUrl));
        }

        if (validation.EffectiveScopes is not null)
        {
            foreach (var scope in validation.EffectiveScopes)
            {
                claims.Add(new Claim(McpScopes.ClaimType, scope));
            }
        }

        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);

        return AuthenticateResult.Success(ticket);
    }
}
