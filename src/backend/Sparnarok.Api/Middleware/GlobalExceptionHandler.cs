using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Npgsql;
using Sparnarok.Api.Application.Exceptions;

namespace Sparnarok.Api.Middleware;

/// <summary>
/// Manejador global de excepciones conforme a RFC 7807 (<see cref="ProblemDetails"/>).
/// Garantiza un mapeo determinista y localizado de errores, incluye <c>correlationId</c> y <c>errorCode</c>,
/// y evita filtrar trazas internas o detalles sensibles en Producción.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly IHostEnvironment _environment;
    private readonly IProblemDetailsService? _problemDetailsService;

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger,
        IStringLocalizer<SharedResource> localizer,
        IHostEnvironment environment,
        IProblemDetailsService? problemDetailsService = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _problemDetailsService = problemDetailsService;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var correlationId = ResolveCorrelationId(httpContext);
        var (statusCode, errorCode, title, detail) = MapException(exception);

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(
                exception,
                "Excepción no controlada [{ErrorCode}] en {Method} {Path} (CorrelationId={CorrelationId})",
                errorCode,
                httpContext.Request.Method,
                httpContext.Request.Path,
                correlationId);
        }
        else
        {
            _logger.LogWarning(
                exception,
                "Solicitud rechazada [{ErrorCode}] ({StatusCode}) en {Method} {Path} (CorrelationId={CorrelationId})",
                errorCode,
                statusCode,
                httpContext.Request.Method,
                httpContext.Request.Path,
                correlationId);
        }

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path.Value,
            Type = $"https://httpstatuses.io/{statusCode}"
        };

        problemDetails.Extensions["correlationId"] = correlationId;
        problemDetails.Extensions["errorCode"] = errorCode;

        httpContext.Response.StatusCode = statusCode;
        httpContext.Response.Headers[CorrelationAndSecurityHeadersMiddleware.CorrelationIdHeaderName] = correlationId;

        if (_problemDetailsService is not null)
        {
            var written = await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = problemDetails,
                Exception = exception
            });

            if (written)
            {
                return true;
            }
        }

        httpContext.Response.ContentType = "application/problem+json; charset=utf-8";
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }

    private (int StatusCode, string ErrorCode, string Title, string Detail) MapException(Exception exception)
    {
        switch (exception)
        {
            case ArgumentException or FormatException:
                return (
                    StatusCodes.Status400BadRequest,
                    "BAD_REQUEST",
                    LocalizeOrDefault("Errors.BadRequestTitle", "Solicitud inválida"),
                    string.IsNullOrWhiteSpace(exception.Message)
                        ? LocalizeOrDefault("Errors.BadRequestDetail", "Los parámetros enviados no son válidos.")
                        : exception.Message
                );

            case UnauthorizedAccessException:
                return (
                    StatusCodes.Status403Forbidden,
                    "FORBIDDEN",
                    LocalizeOrDefault("AccessDeniedTitle", "Acceso denegado"),
                    LocalizeOrDefault("Errors.ForbiddenDetail", "No tienes autorización para realizar esta operación.")
                );

            case KeyNotFoundException:
                return (
                    StatusCodes.Status404NotFound,
                    "NOT_FOUND",
                    LocalizeOrDefault("Errors.NotFoundTitle", "Recurso no encontrado"),
                    string.IsNullOrWhiteSpace(exception.Message)
                        ? LocalizeOrDefault("Errors.NotFoundDetail", "El recurso solicitado no existe.")
                        : exception.Message
                );

            case DbUpdateConcurrencyException:
                return (
                    StatusCodes.Status409Conflict,
                    "CONCURRENCY_CONFLICT",
                    LocalizeOrDefault("ConcurrencyConflictTitle", "Conflicto de concurrencia"),
                    LocalizeOrDefault("ConcurrencyConflictDetail", "El recurso fue modificado simultáneamente por otra operación. Por favor, reintenta la acción.")
                );

            case DbUpdateException dbEx when IsUniqueConstraintViolation(dbEx):
                return (
                    StatusCodes.Status409Conflict,
                    "DUPLICATE_CONFLICT",
                    LocalizeOrDefault("Errors.DuplicateConflictTitle", "Conflicto de duplicidad"),
                    LocalizeOrDefault("Errors.DuplicateConflictDetail", "Ya existe un registro con el mismo identificador único.")
                );

            case UpstreamServiceException upstreamEx:
                return (
                    upstreamEx.StatusCode,
                    upstreamEx.StatusCode == StatusCodes.Status503ServiceUnavailable
                        ? "UPSTREAM_TIMEOUT"
                        : "UPSTREAM_UNAVAILABLE",
                    LocalizeOrDefault("Errors.UpstreamUnavailableTitle", "Servicio externo no disponible"),
                    _environment.IsDevelopment()
                        ? upstreamEx.Message
                        : LocalizeOrDefault("Errors.UpstreamUnavailableDetail", "El servicio externo no respondió correctamente. Intenta nuevamente en unos momentos.")
                );

            case BadHttpRequestException badReq:
                var isTooLarge = badReq.StatusCode == StatusCodes.Status413PayloadTooLarge;
                return (
                    badReq.StatusCode,
                    isTooLarge ? "PAYLOAD_TOO_LARGE" : "BAD_REQUEST",
                    isTooLarge
                        ? LocalizeOrDefault("Errors.PayloadTooLargeTitle", "Archivo o solicitud demasiado grande")
                        : LocalizeOrDefault("Errors.BadRequestTitle", "Solicitud inválida"),
                    isTooLarge
                        ? LocalizeOrDefault("Errors.PayloadTooLargeDetail", "El tamaño de la solicitud supera el límite máximo permitido.")
                        : LocalizeOrDefault("Errors.BadRequestDetail", "El cuerpo de la solicitud es inválido o está malformado.")
                );

            default:
                var detail = _environment.IsDevelopment()
                    ? exception.Message
                    : LocalizeOrDefault("Errors.InternalServerErrorDetail", "Ocurrió un error inesperado al procesar la solicitud. Usa el correlationId para diagnóstico.");
                return (
                    StatusCodes.Status500InternalServerError,
                    "INTERNAL_ERROR",
                    LocalizeOrDefault("Errors.InternalServerErrorTitle", "Error interno del servidor"),
                    detail
                );
        }
    }

    private string LocalizeOrDefault(string key, string fallback)
    {
        var localized = _localizer[key];
        return localized.ResourceNotFound || string.IsNullOrWhiteSpace(localized.Value)
            ? fallback
            : localized.Value;
    }

    private static string ResolveCorrelationId(HttpContext httpContext)
    {
        if (httpContext.Response.Headers.TryGetValue(
                CorrelationAndSecurityHeadersMiddleware.CorrelationIdHeaderName,
                out var headerVal) &&
            !string.IsNullOrWhiteSpace(headerVal.ToString()))
        {
            return headerVal.ToString().Trim();
        }

        return string.IsNullOrWhiteSpace(httpContext.TraceIdentifier)
            ? Guid.NewGuid().ToString("N")
            : httpContext.TraceIdentifier;
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        var inner = ex.InnerException;
        while (inner is not null)
        {
            if (inner is PostgresException pgEx && pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return true;
            }

            // Soporte defensivo para SQLite (tests de integración)
            if (inner.GetType().Name == "SqliteException" &&
                inner.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            inner = inner.InnerException;
        }

        return false;
    }
}
