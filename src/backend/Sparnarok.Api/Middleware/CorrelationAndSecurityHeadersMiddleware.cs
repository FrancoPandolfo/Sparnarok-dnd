namespace Sparnarok.Api.Middleware;

/// <summary>
/// Middleware de observabilidad y seguridad HTTP:
/// garantiza un header <c>X-Correlation-ID</c> en cada respuesta y aplica cabeceras defensivas estándar.
/// </summary>
public class CorrelationAndSecurityHeadersMiddleware
{
    public const string CorrelationIdHeaderName = "X-Correlation-ID";
    private readonly RequestDelegate _next;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="CorrelationAndSecurityHeadersMiddleware"/>.
    /// </summary>
    public CorrelationAndSecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// Procesa la petición HTTP inyectando el Correlation ID y cabeceras de seguridad.
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers.TryGetValue(CorrelationIdHeaderName, out var incoming)
            && !string.IsNullOrWhiteSpace(incoming.ToString())
            ? incoming.ToString().Trim()
            : Guid.NewGuid().ToString("N");

        context.TraceIdentifier = correlationId;
        context.Response.Headers[CorrelationIdHeaderName] = correlationId;
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

        await _next(context);
    }
}
