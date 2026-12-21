using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Application.Validators;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Controlador de la API de simulación matemática y análisis probabilístico de combate D&amp;D 5e (2024).
/// </summary>
[ApiController]
[Route("api/simulation")]
[Produces("application/json")]
public class SimulationController : ControllerBase
{
    private readonly IMontecarloSimulationService _montecarloService;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly ILogger<SimulationController> _logger;
    private readonly IValidator<MontecarloRequestDto> _requestValidator;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="SimulationController"/>.
    /// </summary>
    public SimulationController(
        IMontecarloSimulationService montecarloService,
        IStringLocalizer<SharedResource> localizer,
        ILogger<SimulationController> logger,
        IValidator<MontecarloRequestDto>? requestValidator = null)
    {
        _montecarloService = montecarloService;
        _localizer = localizer;
        _logger = logger;
        _requestValidator = requestValidator ?? new MontecarloRequestValidator(localizer);
    }

    /// <summary>
    /// Ejecuta una simulación de combate masiva mediante el método de Monte Carlo entre dos criaturas armadas.
    /// </summary>
    /// <param name="request">Identificadores de combatientes, armas e iteraciones solicitadas (hasta 50,000).</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns>Distribución probabilística de Win Rates, promedio de turnos y daño por ronda (DPR).</returns>
    /// <response code="200">Simulación completada con éxito y resultados consolidados.</response>
    /// <response code="400">Parámetros inválidos o iteraciones fuera de rango permitido.</response>
    /// <response code="404">Criatura o arma especificada no encontrada en la base de datos.</response>
    [Authorize]
    [HttpPost("montecarlo")]
    [ProducesResponseType(typeof(MontecarloResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MontecarloResultDto>> RunMontecarlo(
        [FromBody] MontecarloRequestDto? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return this.BadRequestProblem(
                _localizer,
                "Errors.BadRequestTitle", "Solicitud inválida",
                "Errors.BadRequestDetail", "Los parámetros enviados no son válidos.");
        }

        var validationResult = await _requestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var currentUserId = User.GetUserId();
        _logger.LogDebug("Ejecutando simulación Monte Carlo ({Iterations} iteraciones) para usuario {UserId}.", request.Iterations, currentUserId);
        var result = await _montecarloService.SimulateAsync(request, currentUserId, cancellationToken);
        return Ok(result);
    }
}
