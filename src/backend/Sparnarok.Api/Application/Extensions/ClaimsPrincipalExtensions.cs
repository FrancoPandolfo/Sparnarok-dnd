using System.Security.Claims;
using Sparnarok.Api.Domain.Constants;

namespace Sparnarok.Api.Application.Extensions;

/// <summary>
/// Métodos de extensión sobre <see cref="ClaimsPrincipal"/> para la resolución de identidad de usuario y scopes MCP.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// Extrae el identificador de usuario <see cref="Guid"/> de los claims del token actual (JWT o PAT).
    /// </summary>
    /// <param name="principal">Identidad autenticada.</param>
    /// <returns>Guid del usuario si existe y es válido; en caso contrario, null.</returns>
    public static Guid? GetUserId(this ClaimsPrincipal? principal)
    {
        if (principal == null)
            return null;

        var claimValue = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? principal.FindFirst("sub")?.Value
            ?? principal.FindFirst("userId")?.Value;

        return Guid.TryParse(claimValue, out var userId) ? userId : null;
    }

    /// <summary>
    /// Extrae el nombre o correo visible del usuario a partir de los claims del token.
    /// </summary>
    public static string GetDisplayName(this ClaimsPrincipal? principal)
    {
        if (principal == null)
            return "Aventurero";

        return principal.FindFirst(ClaimTypes.Name)?.Value
            ?? principal.FindFirst("name")?.Value
            ?? principal.FindFirst(ClaimTypes.Email)?.Value
            ?? "Aventurero";
    }

    /// <summary>
    /// Indica si la solicitud fue autenticada mediante un Personal Access Token (PAT) en lugar de un JWT de sesión.
    /// </summary>
    public static bool IsApiTokenAuth(this ClaimsPrincipal? principal)
    {
        if (principal == null)
            return false;

        return string.Equals(
            principal.FindFirst(McpScopes.AuthMethodClaimType)?.Value,
            McpScopes.PatAuthMethod,
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Extrae el identificador del Personal Access Token usado en la solicitud, si aplica.
    /// </summary>
    public static Guid? GetApiTokenId(this ClaimsPrincipal? principal)
    {
        if (principal == null)
            return null;

        var value = principal.FindFirst(McpScopes.TokenIdClaimType)?.Value;
        return Guid.TryParse(value, out var tokenId) ? tokenId : null;
    }

    /// <summary>
    /// Retorna el conjunto de scopes MCP presentes en el principal actual.
    /// </summary>
    public static IReadOnlySet<string> GetMcpScopes(this ClaimsPrincipal? principal)
    {
        if (principal == null)
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return principal.FindAll(McpScopes.ClaimType)
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Evalúa si el principal actual tiene acceso al scope MCP indicado.
    /// Para sesiones JWT interactivas retorna true (excepto scopes Admin si no es Admin);
    /// para PATs verifica explícitamente que el token posea el scope y, si es admin-only, que el usuario siga siendo Admin.
    /// </summary>
    public static bool HasMcpScope(this ClaimsPrincipal? principal, string requiredScope)
    {
        if (principal?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(requiredScope))
            return false;

        if (McpScopes.RequiresAdmin(requiredScope) && !principal.IsInRole("Admin"))
            return false;

        if (!principal.IsApiTokenAuth())
            return true;

        return principal.GetMcpScopes().Contains(requiredScope.Trim());
    }
}
