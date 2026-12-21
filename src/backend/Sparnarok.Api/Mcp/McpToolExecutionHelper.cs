using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Localization;
using ModelContextProtocol.Protocol;
using Sparnarok.Api.Application.Exceptions;
using Sparnarok.Api.Application.Extensions;

namespace Sparnarok.Api.Mcp;

/// <summary>
/// Servicio transversal de ejecución segura para todas las herramientas del Servidor MCP de Sparnarok.
/// Aplica verificación de identidad, autorización por scope MCP, mapeo uniforme de errores (ADR-0021),
/// propagación de <see cref="CancellationToken"/> y trazabilidad con <c>correlationId</c>.
/// </summary>
public interface IMcpToolExecutionHelper
{
    /// <summary>
    /// Valida el usuario autenticado y que posea el scope requerido, ejecuta la operación y devuelve un <see cref="CallToolResult"/>.
    /// </summary>
    Task<CallToolResult> ExecuteAsync<T>(
        string toolName,
        string requiredScope,
        Func<McpCallerContext, CancellationToken, Task<T>> action,
        CancellationToken ct = default);

    /// <summary>
    /// Valida el usuario autenticado y que posea al menos uno de los scopes aceptados, ejecuta la operación y devuelve un <see cref="CallToolResult"/>.
    /// </summary>
    Task<CallToolResult> ExecuteAnyScopeAsync<T>(
        string toolName,
        IReadOnlyList<string> acceptedScopes,
        Func<McpCallerContext, CancellationToken, Task<T>> action,
        CancellationToken ct = default);

    /// <summary>
    /// Valida identidad y scopes para lectura de Resources MCP (lanza <see cref="McpToolErrorException"/> si no autorizado).
    /// </summary>
    McpCallerContext AuthorizeCaller(params string[] acceptedScopes);

    /// <summary>Localiza una clave de recurso con fallback seguro.</summary>
    string Localize(string key, string fallback, params object[] args);
}

/// <summary>
/// Implementación estándar de <see cref="IMcpToolExecutionHelper"/>.
/// </summary>
public sealed class McpToolExecutionHelper : IMcpToolExecutionHelper
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IStringLocalizer<SharedResource>? _localizer;
    private readonly ILogger<McpToolExecutionHelper> _logger;

    public McpToolExecutionHelper(
        IHttpContextAccessor httpContextAccessor,
        ILogger<McpToolExecutionHelper> logger,
        IStringLocalizer<SharedResource>? localizer = null)
    {
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
        _localizer = localizer;
    }

    /// <inheritdoc />
    public string Localize(string key, string fallback, params object[] args)
    {
        if (_localizer is not null)
        {
            var localized = args.Length > 0 ? _localizer[key, args] : _localizer[key];
            if (!localized.ResourceNotFound && !string.IsNullOrWhiteSpace(localized.Value))
            {
                return localized.Value;
            }
        }

        return args.Length > 0
            ? string.Format(CultureInfo.CurrentCulture, fallback, args)
            : fallback;
    }

    /// <inheritdoc />
    public Task<CallToolResult> ExecuteAsync<T>(
        string toolName,
        string requiredScope,
        Func<McpCallerContext, CancellationToken, Task<T>> action,
        CancellationToken ct = default) =>
        ExecuteAnyScopeAsync(toolName, new[] { requiredScope }, action, ct);

    /// <inheritdoc />
    public McpCallerContext AuthorizeCaller(params string[] acceptedScopes)
    {
        var httpContext = _httpContextAccessor.HttpContext;
        var correlationId = httpContext?.TraceIdentifier;
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString("N");
        }

        var principal = httpContext?.User;
        var userId = principal.GetUserId();

        if (principal?.Identity?.IsAuthenticated != true || !userId.HasValue)
        {
            throw new McpToolErrorException(
                "UNAUTHORIZED",
                Localize("Mcp.Unauthorized", "Autenticación requerida para invocar herramientas MCP."),
                correlationId);
        }

        if (acceptedScopes.Length > 0 && !acceptedScopes.Any(scope => principal.HasMcpScope(scope)))
        {
            var message = acceptedScopes.Length == 1
                ? Localize("Mcp.InsufficientScope", "El token no posee el permiso requerido '{0}' para ejecutar esta herramienta.", acceptedScopes[0])
                : Localize("Mcp.InsufficientAnyScope", "El token requiere al menos uno de los siguientes permisos: {0}.", string.Join(", ", acceptedScopes));

            throw new McpToolErrorException("FORBIDDEN", message, correlationId);
        }

        return new McpCallerContext(
            userId.Value,
            principal.IsInRole("Admin"),
            correlationId,
            principal);
    }

    /// <inheritdoc />
    public async Task<CallToolResult> ExecuteAnyScopeAsync<T>(
        string toolName,
        IReadOnlyList<string> acceptedScopes,
        Func<McpCallerContext, CancellationToken, Task<T>> action,
        CancellationToken ct = default)
    {
        var httpContext = _httpContextAccessor.HttpContext;
        var correlationId = httpContext?.TraceIdentifier;
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString("N");
        }

        var stopwatch = Stopwatch.StartNew();
        Guid? userId = null;
        Guid? tokenId = null;

        try
        {
            tokenId = httpContext?.User.GetApiTokenId();
            var caller = AuthorizeCaller(acceptedScopes.ToArray());
            userId = caller.UserId;
            correlationId = caller.CorrelationId;

            var payload = await action(caller, ct);
            stopwatch.Stop();

            _logger.LogInformation(
                "MCP tool {ToolName} ejecutada exitosamente por usuario {UserId} (TokenId={TokenId}, CorrelationId={CorrelationId}) en {ElapsedMs}ms.",
                toolName,
                userId,
                tokenId,
                correlationId,
                stopwatch.ElapsedMilliseconds);

            var serialized = JsonSerializer.Serialize(payload, JsonOptions);
            return new CallToolResult
            {
                IsError = false,
                Content = [new TextContentBlock { Text = serialized }]
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (McpToolErrorException ex)
        {
            stopwatch.Stop();
            var effectiveCorrelationId = ex.CorrelationId ?? correlationId;

            _logger.LogWarning(
                "MCP tool {ToolName} rechazada con código {ErrorCode} para usuario {UserId} (TokenId={TokenId}, CorrelationId={CorrelationId}) en {ElapsedMs}ms: {Message}",
                toolName,
                ex.Code,
                userId,
                tokenId,
                effectiveCorrelationId,
                stopwatch.ElapsedMilliseconds,
                ex.Message);

            return CreateErrorResult(ex.Code, ex.Message, effectiveCorrelationId, ex.ValidationErrors);
        }
        catch (UpstreamServiceException ex)
        {
            stopwatch.Stop();
            _logger.LogError(
                ex,
                "Fallo de servicio externo {ServiceName} ejecutando MCP tool {ToolName} (CorrelationId={CorrelationId}).",
                ex.ServiceName,
                toolName,
                correlationId);

            return CreateErrorResult(
                "UPSTREAM_UNAVAILABLE",
                Localize("Mcp.UpstreamUnavailable", "El servicio externo '{0}' no está disponible en este momento.", ex.ServiceName),
                correlationId);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(
                ex,
                "Error inesperado ejecutando MCP tool {ToolName} para usuario {UserId} (TokenId={TokenId}, CorrelationId={CorrelationId}).",
                toolName,
                userId,
                tokenId,
                correlationId);

            return CreateErrorResult(
                "INTERNAL_ERROR",
                Localize("Mcp.InternalError", "Ocurrió un error interno procesando la herramienta MCP."),
                correlationId);
        }
    }

    private static CallToolResult CreateErrorResult(
        string code,
        string message,
        string correlationId,
        IDictionary<string, string[]>? validationErrors = null)
    {
        var envelope = new McpErrorEnvelope(code, message, correlationId, validationErrors);
        var serialized = JsonSerializer.Serialize(envelope, JsonOptions);
        return new CallToolResult
        {
            IsError = true,
            Content = [new TextContentBlock { Text = serialized }]
        };
    }
}
