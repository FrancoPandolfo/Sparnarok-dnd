using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Domain.Constants;

namespace Sparnarok.Api.Middleware;

/// <summary>
/// Resultado de evaluación de acceso para solicitudes REST autenticadas mediante Personal Access Token (PAT).
/// </summary>
public readonly record struct PatRestAccessDecision(bool IsDeniedForPat, string? RequiredScope)
{
    /// <summary>Permite el acceso a cualquier PAT autenticado sin exigir un scope adicional.</summary>
    public static PatRestAccessDecision Allow { get; } = new(false, null);

    /// <summary>Deniega el acceso a cualquier PAT (endpoint exclusivo de sesión JWT interactiva).</summary>
    public static PatRestAccessDecision DenyPat { get; } = new(true, null);

    /// <summary>Exige que el PAT posea el scope especificado.</summary>
    public static PatRestAccessDecision RequireScope(string scope) => new(false, scope);
}

/// <summary>
/// Middleware de seguridad que hace cumplir los scopes granulares de los Personal Access Tokens (PAT, <c>spk_live_...</c>)
/// sobre todos los endpoints REST bajo <c>/api/*</c> con política fail-closed.
/// Las sesiones interactivas con JWT y las rutas anónimas no se ven afectadas.
/// </summary>
public sealed class PatRestScopeEnforcementMiddleware
{
    private static readonly Regex PartyNotesPathRegex = new(
        @"^/api/v1/parties/[^/]+/notes(?:/.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PartyJournalPathRegex = new(
        @"^/api/v1/parties/[^/]+/journal(?:/.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly RequestDelegate _next;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public PatRestScopeEnforcementMiddleware(
        RequestDelegate next,
        IStringLocalizer<SharedResource> localizer)
    {
        _next = next;
        _localizer = localizer;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.User.IsApiTokenAuth())
        {
            await _next(context);
            return;
        }

        var path = context.Request.Path.Value ?? string.Empty;
        if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var decision = ResolveRequiredScope(path, context.Request.Method);
        if (decision.IsDeniedForPat)
        {
            await WriteForbiddenProblemAsync(
                context,
                errorCode: "PAT_ENDPOINT_FORBIDDEN",
                titleKey: "Api.PatForbiddenTitle",
                titleFallback: "Endpoint no disponible para tokens API",
                detailKey: "Api.PatForbiddenDetail",
                detailFallback: "Este endpoint requiere una sesión interactiva (JWT) y no puede invocarse mediante un Personal Access Token (PAT).");
            return;
        }

        if (!string.IsNullOrEmpty(decision.RequiredScope) && !context.User.HasMcpScope(decision.RequiredScope))
        {
            await WriteForbiddenProblemAsync(
                context,
                errorCode: "INSUFFICIENT_SCOPE",
                titleKey: "Api.InsufficientScopeTitle",
                titleFallback: "Permiso insuficiente en el token API",
                detailKey: "Api.InsufficientScopeDetail",
                detailFallback: "El token API no posee el permiso requerido '{0}' para acceder a este endpoint.",
                decision.RequiredScope);
            return;
        }

        await _next(context);
    }

    /// <summary>
    /// Determina de forma determinística y fail-closed qué scope requiere un PAT para una ruta <c>/api/*</c> y verbo HTTP.
    /// </summary>
    public static PatRestAccessDecision ResolveRequiredScope(string path, string httpMethod)
    {
        var normalizedPath = (path ?? string.Empty).Trim().TrimEnd('/');
        var isRead = HttpMethods.IsGet(httpMethod) || HttpMethods.IsHead(httpMethod);

        // 1. Endpoints explícitamente prohibidos para PAT (evitar auto-escalación o mutación de credenciales)
        if (normalizedPath.Equals("/api/v1/tokens", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith("/api/v1/tokens/", StringComparison.OrdinalIgnoreCase))
        {
            return PatRestAccessDecision.DenyPat;
        }

        if (normalizedPath.Equals("/api/auth/me", StringComparison.OrdinalIgnoreCase) && isRead)
        {
            return PatRestAccessDecision.Allow;
        }

        if (normalizedPath.StartsWith("/api/auth/", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.Equals("/api/auth", StringComparison.OrdinalIgnoreCase))
        {
            return PatRestAccessDecision.DenyPat;
        }

        if (normalizedPath.Equals("/api/users/profile", StringComparison.OrdinalIgnoreCase))
        {
            return isRead ? PatRestAccessDecision.Allow : PatRestAccessDecision.DenyPat;
        }

        // 2. Estado / salud
        if (isRead && (normalizedPath.Equals("/api/v1/codexstatus", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.Equals("/api/v1/health", StringComparison.OrdinalIgnoreCase)))
        {
            return PatRestAccessDecision.Allow;
        }

        // 3. Notas privadas de sesión y Diario de Campaña (evaluar antes que /api/v1/parties)
        if (PartyNotesPathRegex.IsMatch(normalizedPath) || PartyJournalPathRegex.IsMatch(normalizedPath))
        {
            return PatRestAccessDecision.RequireScope(isRead ? McpScopes.NotesRead : McpScopes.NotesWrite);
        }

        // 4. Bestiario y criaturas
        if (normalizedPath.Equals("/api/v1/creatures", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith("/api/v1/creatures/", StringComparison.OrdinalIgnoreCase))
        {
            return PatRestAccessDecision.RequireScope(isRead ? McpScopes.CodexRead : McpScopes.BestiaryWrite);
        }

        // 5. Catálogo de solo lectura (maestrías, DPR baselines, equipamiento SRD)
        if (normalizedPath.Equals("/api/v1/weaponmasteries", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith("/api/v1/weaponmasteries/", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.Equals("/api/v1/dpr-baselines", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith("/api/v1/dpr-baselines/", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.Equals("/api/v1/reference/equipment", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith("/api/v1/reference/equipment/", StringComparison.OrdinalIgnoreCase))
        {
            return isRead ? PatRestAccessDecision.RequireScope(McpScopes.CodexRead) : PatRestAccessDecision.DenyPat;
        }

        // 6. Ingesta de catálogo (armas, armaduras, Open5e)
        if (normalizedPath.Equals("/api/ingestion", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith("/api/ingestion/", StringComparison.OrdinalIgnoreCase))
        {
            return PatRestAccessDecision.RequireScope(isRead ? McpScopes.CodexRead : McpScopes.CatalogAdmin);
        }

        // 7. Partys, invitaciones, Stash, fondos, crafting y encuentros
        if (normalizedPath.Equals("/api/v1/encounters/generate", StringComparison.OrdinalIgnoreCase))
        {
            return PatRestAccessDecision.RequireScope(McpScopes.PartiesRead);
        }

        if (normalizedPath.Equals("/api/v1/parties", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith("/api/v1/parties/", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith("/api/parties/join/", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.Equals("/api/v1/encounters", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith("/api/v1/encounters/", StringComparison.OrdinalIgnoreCase))
        {
            return PatRestAccessDecision.RequireScope(isRead ? McpScopes.PartiesRead : McpScopes.PartiesWrite);
        }

        // 8. Simulaciones de Montecarlo
        if (normalizedPath.Equals("/api/simulation", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith("/api/simulation/", StringComparison.OrdinalIgnoreCase))
        {
            return PatRestAccessDecision.RequireScope(McpScopes.SimulationRun);
        }

        // Fail-closed por defecto para rutas /api/* no mapeadas explícitamente
        return PatRestAccessDecision.DenyPat;
    }

    private async Task WriteForbiddenProblemAsync(
        HttpContext context,
        string errorCode,
        string titleKey,
        string titleFallback,
        string detailKey,
        string detailFallback,
        params object[] detailArgs)
    {
        var titleRes = _localizer[titleKey];
        var title = titleRes.ResourceNotFound ? titleFallback : titleRes.Value;

        var detailRes = detailArgs.Length > 0 ? _localizer[detailKey, detailArgs] : _localizer[detailKey];
        var detail = detailRes.ResourceNotFound
            ? (detailArgs.Length > 0 ? string.Format(detailFallback, detailArgs) : detailFallback)
            : detailRes.Value;

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Type = "https://tools.ietf.org/html/rfc9110#section-15.5.4",
            Title = title,
            Detail = detail,
            Instance = context.Request.Path
        };

        problem.Extensions["correlationId"] = context.TraceIdentifier;
        problem.Extensions["errorCode"] = errorCode;

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: context.RequestAborted);
    }
}
