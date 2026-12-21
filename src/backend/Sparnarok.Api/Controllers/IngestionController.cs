using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Exceptions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Provee capacidades de ingesta masiva y streaming de datos de reglas D&amp;D 5e mediante archivos delimitados (CSV).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Route("api/v1/[controller]")]
[Produces("application/json")]
public class IngestionController : ControllerBase
{
    private readonly IWeaponIngestionService _weaponIngestionService;
    private readonly IArmorIngestionService _armorIngestionService;
    private readonly IOpen5eSyncService _open5eSyncService;
    private readonly SparnarokDbContext _context;
    private readonly IStringLocalizer<SharedResource> _localizer;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="IngestionController"/>.
    /// </summary>
    public IngestionController(
        IWeaponIngestionService weaponIngestionService,
        IArmorIngestionService armorIngestionService,
        IOpen5eSyncService open5eSyncService,
        SparnarokDbContext context,
        IStringLocalizer<SharedResource> localizer)
    {
        _weaponIngestionService = weaponIngestionService;
        _armorIngestionService = armorIngestionService;
        _open5eSyncService = open5eSyncService;
        _context = context;
        _localizer = localizer;
    }

    /// <summary>
    /// Ingiere masivamente un catálogo de armas a través de un archivo CSV con soporte de inserción y actualización idempotente (Bulk Upsert).
    /// </summary>
    /// <remarks>
    /// Columnas requeridas en la cabecera del archivo CSV:
    /// - `Name`: Nombre canónico del arma (ej. "Longsword", "Dagger").
    /// - `Damage`: Fórmula de dados de daño (ej. "1d8", "1d4").
    /// - `DamageType`: Tipo de daño válido (ej. "Slashing", "Piercing", "Bludgeoning").
    /// 
    /// Columnas opcionales:
    /// - `Properties`: Propiedades tácticas (ej. "Versatile (1d10), Martial").
    /// - `Weight`: Peso en libras (numérico).
    /// - `Cost`: Costo comercial en piezas de oro/plata (ej. "15 gp").
    /// </remarks>
    /// <param name="file">Archivo CSV subido mediante multipart/form-data.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Retorna las métricas del procesamiento (registros procesados, insertados, actualizados y errores).</response>
    /// <response code="400">Si el archivo no fue provisto, está vacío o no posee extensión .csv.</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    /// <response code="403">Si el usuario no posee privilegios de administrador para modificar el catálogo global.</response>
    [Authorize(Policy = "AdminOnly")]
    [EnableRateLimiting("BulkImportPerUser")]
    [HttpPost("weapons")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    [ProducesResponseType(typeof(IngestionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IngestionResultDto>> IngestWeapons(
        IFormFile file,
        CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return this.BadRequestProblem(
                _localizer,
                "InvalidCsvFile", "Archivo CSV inválido",
                "CsvFileEmptyDetail", "No se ha recibido ningún archivo o el archivo enviado tiene tamaño 0 bytes.");
        }

        var extension = Path.GetExtension(file.FileName);
        if (!string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
        {
            return this.BadRequestProblem(
                _localizer,
                "InvalidCsvFile", "Archivo CSV inválido",
                "CsvFileInvalidExtensionDetail", "El archivo '{0}' no posee una extensión .csv válida.",
                file.FileName);
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await _weaponIngestionService.IngestWeaponsAsync(stream, ct);
            return Ok(result);
        }
        catch (CsvRowLimitExceededException ex)
        {
            return this.BadRequestProblem(
                _localizer,
                "Import.CsvRowLimitTitle", "Límite de filas CSV excedido",
                "Import.CsvRowLimitDetail", "El archivo CSV supera el límite máximo permitido de {0} filas.",
                ex.MaxRows);
        }
    }

    /// <summary>
    /// Obtiene el catálogo completo de armas actualmente persistidas en el Códice.
    /// </summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Lista completa de armas registradas.</response>
    [HttpGet("weapons")]
    [ProducesResponseType(typeof(IReadOnlyList<Weapon>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<Weapon>>> GetWeapons(CancellationToken ct)
    {
        var weapons = await _context.Weapons
            .AsNoTracking()
            .OrderBy(w => w.Name)
            .ToListAsync(ct);

        return Ok(weapons);
    }

    /// <summary>
    /// Ingiere masivamente un catálogo de armaduras y escudos a través de un archivo CSV con soporte de inserción y actualización idempotente (Bulk Upsert).
    /// </summary>
    /// <remarks>
    /// Columnas requeridas en la cabecera del archivo CSV:
    /// - `Name`: Nombre de la armadura o escudo (ej. "Chain Mail", "Half Plate Armor", "Shield").
    /// - `Category`: Categoría de armadura (Light, Medium, Heavy, Shield).
    /// - `ArmorClass`: Fórmula de CA (ej. "11 + Dex modifier", "15 + Dex modifier (max 2)", "18", "+2").
    /// 
    /// Columnas opcionales:
    /// - `Strength`: Requisito mínimo de Fuerza (ej. "Str 13", "Str 15", "-").
    /// - `Stealth`: Efecto de sigilo (ej. "Disadvantage", "-").
    /// - `Weight`: Peso en libras (ej. "8 lb.", "40 lb.").
    /// - `Cost`: Costo comercial (ej. "750 GP", "10 GP").
    /// </remarks>
    /// <param name="file">Archivo CSV subido mediante multipart/form-data.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Retorna las métricas del procesamiento (registros procesados, insertados, actualizados y errores).</response>
    /// <response code="400">Si el archivo no fue provisto, está vacío o no posee extensión .csv.</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    /// <response code="403">Si el usuario no posee privilegios de administrador para modificar el catálogo global.</response>
    [Authorize(Policy = "AdminOnly")]
    [EnableRateLimiting("BulkImportPerUser")]
    [HttpPost("armors")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    [ProducesResponseType(typeof(IngestionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IngestionResultDto>> IngestArmors(
        IFormFile file,
        CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return this.BadRequestProblem(
                _localizer,
                "InvalidCsvFile", "Archivo CSV inválido",
                "CsvFileEmptyDetail", "No se ha recibido ningún archivo o el archivo enviado tiene tamaño 0 bytes.");
        }

        var extension = Path.GetExtension(file.FileName);
        if (!string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
        {
            return this.BadRequestProblem(
                _localizer,
                "InvalidCsvFile", "Archivo CSV inválido",
                "CsvFileInvalidExtensionDetail", "El archivo '{0}' no posee una extensión .csv válida.",
                file.FileName);
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await _armorIngestionService.IngestArmorsAsync(stream, ct);
            return Ok(result);
        }
        catch (CsvRowLimitExceededException ex)
        {
            return this.BadRequestProblem(
                _localizer,
                "Import.CsvRowLimitTitle", "Límite de filas CSV excedido",
                "Import.CsvRowLimitDetail", "El archivo CSV supera el límite máximo permitido de {0} filas.",
                ex.MaxRows);
        }
    }

    /// <summary>
    /// Obtiene el catálogo completo de armaduras y escudos actualmente persistidos en el Códice.
    /// </summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Lista completa de armaduras registradas.</response>
    [HttpGet("armors")]
    [ProducesResponseType(typeof(IReadOnlyList<Armor>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<Armor>>> GetArmors(CancellationToken ct)
    {
        var armors = await _context.Armors
            .AsNoTracking()
            .OrderBy(a => a.Name)
            .ToListAsync(ct);

        return Ok(armors);
    }

    /// <summary>
    /// Sincroniza e ingesta un lote de criaturas desde el Bestiario de la API externa de Open5e v1 hacia la base de datos de Sparnarok.
    /// </summary>
    /// <param name="limit">Cantidad máxima de criaturas a sincronizar de la primera página (por defecto 50).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Resumen con las métricas del procesamiento (registros procesados, insertados, actualizados y errores).</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    /// <response code="403">Si el usuario no posee privilegios de administrador para sincronizar el catálogo global.</response>
    [Authorize(Policy = "AdminOnly")]
    [EnableRateLimiting("BulkImportPerUser")]
    [HttpPost("open5e/monsters/sync")]
    [ProducesResponseType(typeof(IngestionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<IngestionResultDto>> SyncOpen5eMonsters(
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        if (limit < 1 || limit > 200)
        {
            ModelState.AddModelError(nameof(limit), _localizer["Open5eLimitOutOfRange"]);
            return ValidationProblem(ModelState);
        }

        var result = await _open5eSyncService.SyncMonstersAsync(limit, ct);
        return Ok(result);
    }
}
