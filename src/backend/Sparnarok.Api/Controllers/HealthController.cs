using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Endpoint de observabilidad y diagnóstico de salud para balanceadores de carga y monitoreo.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Produces("application/json")]
[AllowAnonymous]
public class HealthController : ControllerBase
{
    private readonly SparnarokDbContext _dbContext;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<HealthController>? _logger;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="HealthController"/>.
    /// </summary>
    /// <param name="dbContext">Contexto de base de datos para verificar conectividad.</param>
    /// <param name="environment">Entorno de ejecución ASP.NET Core.</param>
    /// <param name="logger">Logger opcional para registrar fallos de conectividad.</param>
    public HealthController(
        SparnarokDbContext dbContext,
        IWebHostEnvironment environment,
        ILogger<HealthController>? logger = null)
    {
        _dbContext = dbContext;
        _environment = environment;
        _logger = logger;
    }

    /// <summary>
    /// Verifica el estado operativo del servicio y la conectividad con PostgreSQL.
    /// </summary>
    /// <param name="cancellationToken">Token de cancelación de la petición.</param>
    /// <response code="200">El servicio y la base de datos están operativos.</response>
    /// <response code="503">El servicio responde pero la base de datos no es accesible.</response>
    [HttpGet]
    [ProducesResponseType(typeof(HealthDiagnosticsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(HealthDiagnosticsResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<HealthDiagnosticsResponse>> GetHealth(CancellationToken cancellationToken)
    {
        bool dbConnected;
        try
        {
            dbConnected = await _dbContext.Database.CanConnectAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Health check degradado: no se pudo verificar la conectividad con la base de datos.");
            dbConnected = false;
        }

        var response = new HealthDiagnosticsResponse(
            Status: dbConnected ? "Healthy" : "Degraded",
            Service: "Sparnarok.Api",
            Environment: _environment.EnvironmentName,
            DatabaseConnected: dbConnected,
            TimestampUtc: DateTime.UtcNow
        );

        return dbConnected
            ? Ok(response)
            : StatusCode(StatusCodes.Status503ServiceUnavailable, response);
    }
}

/// <summary>
/// DTO de diagnóstico de salud del servicio.
/// </summary>
/// <param name="Status">Estado general ("Healthy" o "Degraded").</param>
/// <param name="Service">Nombre del servicio.</param>
/// <param name="Environment">Entorno activo (Development, Production, etc.).</param>
/// <param name="DatabaseConnected">Indica si la base de datos respondió correctamente.</param>
/// <param name="TimestampUtc">Marca temporal UTC de la comprobación.</param>
public record HealthDiagnosticsResponse(
    string Status,
    string Service,
    string Environment,
    bool DatabaseConnected,
    DateTime TimestampUtc
);
