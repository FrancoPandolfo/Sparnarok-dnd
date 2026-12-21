using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.Interfaces;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Controlador para consulta de matrices de daño esperado por ronda (Expected DPR Baselines)
/// por arquetipo y nivel de D&amp;D 5e (2024).
/// </summary>
[ApiController]
[Route("api/v1/dpr-baselines")]
[Produces("application/json")]
public class DprBaselinesController : ControllerBase
{
    private readonly IDprBaselineService _dprBaselineService;
    private readonly IStringLocalizer<SharedResource>? _localizer;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="DprBaselinesController"/>.
    /// </summary>
    public DprBaselinesController(
        IDprBaselineService dprBaselineService,
        IStringLocalizer<SharedResource>? localizer = null)
    {
        _dprBaselineService = dprBaselineService ?? throw new ArgumentNullException(nameof(dprBaselineService));
        _localizer = localizer;
    }

    /// <summary>
    /// Retorna todas las entradas del catálogo de matrices de DPR (arquetipo, nivel, DPR esperado y descripción).
    /// </summary>
    /// <response code="200">Lista completa de baselines de DPR.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<DprBaselineEntry>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<DprBaselineEntry>> GetAll()
    {
        return Ok(_dprBaselineService.GetAllBaselines());
    }

    /// <summary>
    /// Retorna la lista de nombres de arquetipos soportados (ej. 'Fighter 2H', 'Ranger Ranged', 'Paladin 2H').
    /// </summary>
    /// <response code="200">Nombres de arquetipos disponibles.</response>
    [HttpGet("archetypes")]
    [ProducesResponseType(typeof(IReadOnlyList<string>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<string>> GetArchetypes()
    {
        return Ok(_dprBaselineService.GetArchetypes());
    }

    /// <summary>
    /// Consulta el daño esperado por ronda (Expected DPR) para un arquetipo y nivel dados.
    /// </summary>
    /// <param name="archetype">Nombre del arquetipo.</param>
    /// <param name="level">Nivel del personaje (1 a 20).</param>
    /// <response code="200">DPR esperado encontrado.</response>
    /// <response code="404">Si el arquetipo o nivel no existen.</response>
    [HttpGet("calculate")]
    [ProducesResponseType(typeof(DprCalculationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public ActionResult<DprCalculationResponse> Calculate(
        [FromQuery] string? archetype,
        [FromQuery] int level)
    {
        if (string.IsNullOrWhiteSpace(archetype))
        {
            ModelState.AddModelError(nameof(archetype), _localizer.Localize("Validation.ArchetypeRequired", "El arquetipo es obligatorio."));
        }
        else if (archetype.Trim().Length > 100)
        {
            ModelState.AddModelError(nameof(archetype), _localizer.Localize("Validation.ArchetypeMaxLength", "El arquetipo no puede exceder los 100 caracteres."));
        }

        if (level < 1 || level > 20)
        {
            ModelState.AddModelError(nameof(level), _localizer.Localize("Validation.HeroLevelRange", "El nivel del héroe debe encontrarse entre 1 y 20."));
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var normalizedArchetype = archetype!.Trim();
        var dpr = _dprBaselineService.GetExpectedDpr(normalizedArchetype, level);
        if (!dpr.HasValue)
        {
            return Problem(
                title: _localizer.Localize("DprBaselineNotFoundTitle", "DPR baseline no encontrado"),
                detail: _localizer.Localize("DprBaselineNotFoundDetail", "No se encontró DPR baseline para el arquetipo '{0}' a nivel {1}.", normalizedArchetype, level),
                statusCode: StatusCodes.Status404NotFound);
        }

        return Ok(new DprCalculationResponse(normalizedArchetype, level, dpr.Value));
    }
}

/// <summary>
/// Respuesta del cálculo de DPR esperado para un arquetipo y nivel.
/// </summary>
public record DprCalculationResponse(string Archetype, int Level, double ExpectedDpr);
