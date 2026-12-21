using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Infrastructure.External.Dnd5eApi;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Endpoint proxy para consultar el compendio oficial de equipamiento y objetos mágicos del SRD de D&amp;D 5e.
/// Integra caché en memoria para optimizar tiempos de respuesta y resiliencia ante límites de tasa de la API externa.
/// </summary>
[ApiController]
[Route("api/v1/reference/equipment")]
[Produces("application/json")]
public class ReferenceEquipmentController : ControllerBase
{
    private static readonly Regex ValidSlugRegex = new("^[a-z0-9-]+$", RegexOptions.Compiled);
    private readonly IDnd5eApiClient _dnd5eApiClient;
    private readonly IStringLocalizer<SharedResource>? _localizer;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="ReferenceEquipmentController"/>.
    /// </summary>
    public ReferenceEquipmentController(
        IDnd5eApiClient dnd5eApiClient,
        IStringLocalizer<SharedResource>? localizer = null)
    {
        _dnd5eApiClient = dnd5eApiClient ?? throw new ArgumentNullException(nameof(dnd5eApiClient));
        _localizer = localizer;
    }

    /// <summary>
    /// Busca equipamiento u objetos mágicos en el compendio oficial de D&amp;D 5e a partir de un término de búsqueda.
    /// </summary>
    /// <param name="name">Término de búsqueda para filtrar por nombre del objeto (opcional).</param>
    /// <param name="cancellationToken">Token de cancelación cooperativa.</param>
    /// <response code="200">Retorna la lista de objetos coincidentes en formato simplificado (Index, Name, Url).</response>
    /// <response code="400">Si el término de búsqueda excede el límite máximo permitido.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ReferenceItemSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<ReferenceItemSummaryDto>>> SearchEquipment(
        [FromQuery] string? name,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(name) && name.Trim().Length > 100)
        {
            ModelState.AddModelError(nameof(name), _localizer.Localize("Validation.SearchQueryMaxLength", "El término de búsqueda no puede exceder los 100 caracteres."));
            return ValidationProblem(ModelState);
        }

        var items = await _dnd5eApiClient.SearchEquipmentAsync(name ?? string.Empty, cancellationToken);
        return Ok(items);
    }

    /// <summary>
    /// Obtiene los detalles completos de un objeto del SRD mapeados a un formato compatible con StashItem.
    /// </summary>
    /// <param name="index">Identificador único o slug del objeto en el SRD (ej. 'bag-of-holding', 'dagger').</param>
    /// <param name="cancellationToken">Token de cancelación cooperativa.</param>
    /// <response code="200">Retorna los detalles completos del objeto con peso normalizado, descripción, rareza y tipo.</response>
    /// <response code="400">Si el slug provisto no tiene un formato válido.</response>
    /// <response code="404">Si el objeto no fue encontrado en el catálogo de equipamiento ni objetos mágicos.</response>
    [HttpGet("{index}")]
    [ProducesResponseType(typeof(ReferenceEquipmentDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReferenceEquipmentDetailDto>> GetEquipmentByIndex(
        [FromRoute] string index,
        CancellationToken cancellationToken)
    {
        var normalizedIndex = index?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedIndex) || normalizedIndex.Length > 100 || !ValidSlugRegex.IsMatch(normalizedIndex))
        {
            ModelState.AddModelError(nameof(index), _localizer.Localize("Validation.EquipmentSlugInvalid", "El identificador de equipamiento debe contener únicamente letras minúsculas, números y guiones."));
            return ValidationProblem(ModelState);
        }

        var detail = await _dnd5eApiClient.GetEquipmentByIndexAsync(normalizedIndex, cancellationToken);
        if (detail is null)
        {
            return this.NotFoundProblem(
                _localizer,
                "ReferenceEquipmentNotFoundTitle", "Objeto no encontrado",
                "ReferenceEquipmentNotFoundDetail", "No se encontró ningún objeto con el índice '{0}' en el compendio oficial de D&D 5e.",
                normalizedIndex);
        }

        return Ok(detail);
    }
}
