using System.Text.RegularExpressions;

namespace Sparnarok.Api.Middleware;

/// <summary>
/// Middleware de observabilidad y seguridad HTTP:
/// garantiza un header <c>X-Correlation-ID</c> sanitizado en cada respuesta y aplica cabeceras defensivas estándar.
/// </summary>
public class CorrelationAndSecurityHeadersMiddleware
{
    public const string CorrelationIdHeaderName = "X-Correlation-ID";
    private static readonly Regex SafeCorrelationIdRegex = new(
        @"^[a-zA-Z0-9._-]{1,64}$",
        RegexOptions.Compiled);

    private readonly RequestDelegate _next;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="CorrelationAndSecurityHeadersMiddleware"/>.
    /// </summary>
    public CorrelationAndSecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// Procesa la petición HTTP inyectando el Correlation ID sanitizado y cabeceras de seguridad.
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        string correlationId;
        if (context.Request.Headers.TryGetValue(CorrelationIdHeaderName, out var incoming))
        {
            var candidate = incoming.ToString().Trim();
            correlationId = SafeCorrelationIdRegex.IsMatch(candidate)
                ? candidate
                : Guid.NewGuid().ToString("N");
        }
        else
        {
            correlationId = Guid.NewGuid().ToString("N");
        }

        context.TraceIdentifier = correlationId;
        context.Response.Headers[CorrelationIdHeaderName] = correlationId;
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

        await _next(context);
    }
}
