using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Application.Services;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Gestiona la persistencia y operaciones CRUD de Encuentros tácticos y monstruos por usuario.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/[controller]")]
[Produces("application/json")]
public class EncountersController : ControllerBase
{
    private readonly IEncounterRepository _encounterRepository;
    private readonly ICreatureRepository _creatureRepository;
    private readonly IValidator<CreateEncounterRequestDto> _encounterValidator;
    private readonly IPartyRepository? _partyRepository;
    private readonly IStringLocalizer<SharedResource>? _localizer;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="EncountersController"/>.
    /// </summary>
    public EncountersController(
        IEncounterRepository encounterRepository,
        ICreatureRepository creatureRepository,
        IValidator<CreateEncounterRequestDto> encounterValidator,
        IPartyRepository? partyRepository = null,
        IStringLocalizer<SharedResource>? localizer = null)
    {
        _encounterRepository = encounterRepository;
        _creatureRepository = creatureRepository;
        _encounterValidator = encounterValidator;
        _partyRepository = partyRepository;
        _localizer = localizer;
    }

    /// <summary>
    /// Lista todos los Encuentros guardados pertenecientes al usuario autenticado.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<EncounterResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<EncounterResponseDto>>> GetAll(CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var encounters = await _encounterRepository.GetAllByUserIdAsync(userId.Value, ct);
        var dtos = encounters.Select(EncounterResponseDto.FromEntity).ToList();
        return Ok(dtos);
    }

    /// <summary>
    /// Obtiene un Encuentro por su identificador único asegurando que pertenezca al usuario autenticado.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(EncounterResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EncounterResponseDto>> GetById(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var encounter = await _encounterRepository.GetByIdAsync(id, ct);
        if (encounter is null)
        {
            return this.NotFoundProblem(_localizer, "EncounterNotFoundTitle", "Encuentro no encontrado", "EncounterNotFoundDetail", "No se encontró el Encuentro con ID '{0}'.", id);
        }

        if (encounter.OwnerUserId != userId.Value)
        {
            return this.ForbiddenProblem(_localizer, "EncounterViewForbiddenDetail", "No tiene autorización para visualizar un Encuentro que pertenece a otro usuario.");
        }

        return Ok(EncounterResponseDto.FromEntity(encounter));
    }

    /// <summary>
    /// Crea un nuevo Encuentro táctico asignado al usuario autenticado.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(EncounterResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<EncounterResponseDto>> Create(
        [FromBody] CreateEncounterRequestDto request,
        CancellationToken ct)
    {
        var validationResult = await _encounterValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var encounter = new Encounter(Guid.NewGuid(), request.Name, userId.Value, request.DifficultyNotes);

        if (request.CreatureIds != null && request.CreatureIds.Count > 0)
        {
            foreach (var creatureId in request.CreatureIds)
            {
                var creature = await _creatureRepository.GetByIdAsync(creatureId, userId, ct);
                if (creature is null)
                {
                    return this.BadRequestProblem(
                        _localizer,
                        "CreatureNotFound", "Criatura no encontrada",
                        "EncounterCreatureNotFoundWithIdDetail", "No se encontró la criatura con ID '{0}' para agregar al Encuentro.",
                        creatureId);
                }

                encounter.AddCreature(creature);
            }
        }

        await _encounterRepository.AddAsync(encounter, ct);
        await _encounterRepository.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = encounter.Id }, EncounterResponseDto.FromEntity(encounter));
    }

    /// <summary>
    /// Actualiza un Encuentro táctico existente.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(EncounterResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EncounterResponseDto>> Update(
        Guid id,
        [FromBody] CreateEncounterRequestDto request,
        CancellationToken ct)
    {
        var validationResult = await _encounterValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var encounter = await _encounterRepository.GetByIdAsync(id, ct);
        if (encounter is null)
        {
            return this.NotFoundProblem(_localizer, "EncounterNotFoundTitle", "Encuentro no encontrado", "EncounterNotFoundDetail", "No se encontró el Encuentro con ID '{0}'.", id);
        }

        if (encounter.OwnerUserId != userId.Value)
        {
            return this.ForbiddenProblem(_localizer, "EncounterModifyForbiddenDetail", "No tiene autorización para modificar un Encuentro que pertenece a otro usuario.");
        }

        encounter.SetName(request.Name);
        encounter.SetDifficultyNotes(request.DifficultyNotes);
        encounter.ClearCreatures();

        if (request.CreatureIds != null && request.CreatureIds.Count > 0)
        {
            foreach (var creatureId in request.CreatureIds)
            {
                var creature = await _creatureRepository.GetByIdAsync(creatureId, userId, ct);
                if (creature is null)
                {
                    return this.BadRequestProblem(
                        _localizer,
                        "CreatureNotFound", "Criatura no encontrada",
                        "EncounterCreatureNotFoundWithIdDetail", "No se encontró la criatura con ID '{0}' para agregar al Encuentro.",
                        creatureId);
                }

                encounter.AddCreature(creature);
            }
        }

        await _encounterRepository.UpdateAsync(encounter, ct);
        await _encounterRepository.SaveChangesAsync(ct);

        return Ok(EncounterResponseDto.FromEntity(encounter));
    }

    /// <summary>
    /// Agrega un monstruo o criatura a un Encuentro táctico, verificando autorización a nivel de recurso.
    /// </summary>
    [HttpPost("{id:guid}/creatures/{creatureId:guid}")]
    [ProducesResponseType(typeof(EncounterResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EncounterResponseDto>> AddCreature(
        Guid id,
        Guid creatureId,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var encounter = await _encounterRepository.GetByIdAsync(id, ct);
        if (encounter is null)
        {
            return this.NotFoundProblem(_localizer, "EncounterNotFoundTitle", "Encuentro no encontrado", "EncounterNotFoundDetail", "No se encontró el Encuentro con ID '{0}'.", id);
        }

        if (encounter.OwnerUserId != userId.Value)
        {
            return this.ForbiddenProblem(_localizer, "EncounterModifyForbiddenDetail", "No tiene autorización para modificar un Encuentro que pertenece a otro usuario.");
        }

        var creature = await _creatureRepository.GetByIdAsync(creatureId, userId, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId);
        }

        encounter.AddCreature(creature);
        await _encounterRepository.SaveChangesAsync(ct);

        return Ok(EncounterResponseDto.FromEntity(encounter));
    }

    /// <summary>
    /// Remueve un monstruo de un Encuentro existente, verificando autorización a nivel de recurso.
    /// </summary>
    [HttpDelete("{id:guid}/creatures/{creatureId:guid}")]
    [ProducesResponseType(typeof(EncounterResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EncounterResponseDto>> RemoveCreature(
        Guid id,
        Guid creatureId,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var encounter = await _encounterRepository.GetByIdAsync(id, ct);
        if (encounter is null)
        {
            return this.NotFoundProblem(_localizer, "EncounterNotFoundTitle", "Encuentro no encontrado", "EncounterNotFoundDetail", "No se encontró el Encuentro con ID '{0}'.", id);
        }

        if (encounter.OwnerUserId != userId.Value)
        {
            return this.ForbiddenProblem(_localizer, "EncounterModifyForbiddenDetail", "No tiene autorización para modificar un Encuentro que pertenece a otro usuario.");
        }

        encounter.RemoveCreature(creatureId);
        await _encounterRepository.SaveChangesAsync(ct);

        return Ok(EncounterResponseDto.FromEntity(encounter));
    }

    /// <summary>
    /// Elimina un Encuentro perteneciente al usuario autenticado.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var encounter = await _encounterRepository.GetByIdAsync(id, ct);
        if (encounter is null)
        {
            return this.NotFoundProblem(_localizer, "EncounterNotFoundTitle", "Encuentro no encontrado", "EncounterNotFoundDetail", "No se encontró el Encuentro con ID '{0}'.", id);
        }

        if (encounter.OwnerUserId != userId.Value)
        {
            return this.ForbiddenProblem(_localizer, "EncounterDeleteForbiddenDetail", "No tiene autorización para eliminar un Encuentro que pertenece a otro usuario.");
        }

        await _encounterRepository.DeleteAsync(encounter, ct);
        await _encounterRepository.SaveChangesAsync(ct);

        return NoContent();
    }

    /// <summary>
    /// Lista los encuentros tácticos asociados a una Party específica.
    /// </summary>
    [HttpGet("/api/v1/parties/{partyId:guid}/encounters")]
    [ProducesResponseType(typeof(IReadOnlyList<EncounterResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<EncounterResponseDto>>> GetByPartyId(Guid partyId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        if (_partyRepository != null)
        {
            var party = await _partyRepository.GetByIdAsync(partyId, ct);
            if (party is null)
            {
                return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
            }

            var isMember = party.OwnerUserId == userId.Value ||
                party.PartyMembers.Any(m => m.UserId == userId.Value);

            if (!isMember)
            {
                return this.ForbiddenProblem(_localizer, "NotPartyMemberDetail", "No pertenece a esta Party.");
            }
        }

        var encounters = await _encounterRepository.GetAllByPartyIdAsync(partyId, ct);
        var filtered = encounters
            .Where(e => e.PartyId == partyId)
            .Select(EncounterResponseDto.FromEntity)
            .ToList();

        return Ok(filtered);
    }

    /// <summary>
    /// Crea un nuevo encuentro táctico asignado al contexto de una Party específica.
    /// </summary>
    [HttpPost("/api/v1/parties/{partyId:guid}/encounters")]
    [ProducesResponseType(typeof(EncounterResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EncounterResponseDto>> CreateForParty(
        Guid partyId,
        [FromBody] CreateEncounterRequestDto request,
        CancellationToken ct)
    {
        var validationResult = await _encounterValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        if (_partyRepository != null)
        {
            var party = await _partyRepository.GetByIdAsync(partyId, ct);
            if (party is null)
            {
                return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
            }

            var isMember = party.OwnerUserId == userId.Value ||
                party.PartyMembers.Any(m => m.UserId == userId.Value);

            if (!isMember)
            {
                return this.ForbiddenProblem(_localizer, "PartyEncounterCreateForbiddenDetail", "No tiene autorización para crear encuentros en esta Party.");
            }
        }

        var encounter = new Encounter(Guid.NewGuid(), request.Name, userId.Value, request.DifficultyNotes, partyId);

        if (request.CreatureIds != null && request.CreatureIds.Count > 0)
        {
            foreach (var creatureId in request.CreatureIds)
            {
                var creature = await _creatureRepository.GetByIdAsync(creatureId, userId, ct);
                if (creature is null)
                {
                    return this.BadRequestProblem(
                        _localizer,
                        "CreatureNotFound", "Criatura no encontrada",
                        "EncounterCreatureNotFoundWithIdDetail", "No se encontró la criatura con ID '{0}' para agregar al Encuentro.",
                        creatureId);
                }

                encounter.AddCreature(creature);
            }
        }

        await _encounterRepository.AddAsync(encounter, ct);
        await _encounterRepository.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = encounter.Id }, EncounterResponseDto.FromEntity(encounter));
    }

    /// <summary>
    /// Elimina un encuentro táctico perteneciente a una Party.
    /// </summary>
    [HttpDelete("/api/v1/parties/{partyId:guid}/encounters/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteForParty(Guid partyId, Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        if (_partyRepository != null)
        {
            var party = await _partyRepository.GetByIdAsync(partyId, ct);
            if (party is null)
            {
                return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
            }

            var isMember = party.OwnerUserId == userId.Value ||
                party.PartyMembers.Any(m => m.UserId == userId.Value);

            if (!isMember)
            {
                return this.ForbiddenProblem(_localizer, "PartyEncounterDeleteForbiddenDetail", "No tiene autorización para eliminar encuentros en esta Party.");
            }
        }

        var encounter = await _encounterRepository.GetByIdAsync(id, ct);
        if (encounter is null || encounter.PartyId != partyId)
        {
            return this.NotFoundProblem(_localizer, "EncounterNotFoundTitle", "Encuentro no encontrado", "PartyEncounterNotFoundDetail", "No se encontró el Encuentro con ID '{0}' en la Party '{1}'.", id, partyId);
        }

        if (encounter.OwnerUserId != userId.Value)
        {
            return this.ForbiddenProblem(_localizer, "EncounterDeleteForbiddenDetail", "No tiene autorización para eliminar un Encuentro que pertenece a otro usuario.");
        }

        await _encounterRepository.DeleteAsync(encounter, ct);
        await _encounterRepository.SaveChangesAsync(ct);

        return NoContent();
    }

    /// <summary>
    /// Genera un encuentro balanceado (DMG 2024) a partir de los personajes reales de una Party o una lista manual de niveles.
    /// </summary>
    [HttpPost("generate")]
    [ProducesResponseType(typeof(GeneratedEncounterResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GeneratedEncounterResponseDto>> GenerateEncounter(
        [FromBody] GenerateEncounterRequestDto request,
        [FromServices] IValidator<GenerateEncounterRequestDto> generateValidator,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var validationResult = await generateValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        string? partyName = null;
        List<int> heroLevels;

        if (request.PartyId.HasValue)
        {
            if (_partyRepository is null)
            {
                return this.BadRequestProblem(
                    _localizer,
                    "PartyRepoUnavailableTitle", "Repositorio de Partys no disponible",
                    "PartyRepoUnavailableDetail", "No se pudo consultar la Party solicitada.");
            }

            var party = await _partyRepository.GetByIdAsync(request.PartyId.Value, ct);
            if (party is null)
            {
                return this.NotFoundProblem(
                    _localizer,
                    "PartyNotFoundTitle", "Party no encontrada",
                    "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.",
                    request.PartyId.Value);
            }

            var isMember = party.OwnerUserId == userId.Value ||
                party.PartyMembers.Any(m => m.UserId == userId.Value);
            if (!isMember)
            {
                return this.ForbiddenProblem(
                    _localizer,
                    "PartyEncounterGenerateForbiddenDetail",
                    "No tiene autorización para generar encuentros para una Party a la que no pertenece.");
            }

            partyName = party.Name;
            heroLevels = party.Members
                .Select(m => m.Level ?? Math.Clamp((int)Math.Round(m.ChallengeRating), 1, 20))
                .ToList();

            if (heroLevels.Count == 0 && request.HeroLevels is { Count: > 0 })
            {
                heroLevels = request.HeroLevels.ToList();
            }

            if (heroLevels.Count == 0)
            {
                return this.BadRequestProblem(
                    _localizer,
                    "EncounterGenerateEmptyPartyTitle", "Party sin personajes asignados",
                    "EncounterGenerateEmptyPartyDetail", "La Party '{0}' no tiene personajes asignados todavía. Asigna al menos un personaje o especifica niveles manuales.",
                    party.Name);
            }
        }
        else
        {
            heroLevels = request.HeroLevels!.ToList();
        }

        var catalog = await _creatureRepository.GetAllAsync(userId.Value, ct);
        var generated = EncounterGeneratorService.Generate(
            heroLevels,
            catalog,
            request.Difficulty,
            request.CreatureType,
            request.MinChallengeRating,
            request.MaxChallengeRating,
            request.MaxMonsters,
            request.Seed);

        if (generated.Monsters.Count == 0)
        {
            return this.BadRequestProblem(
                _localizer,
                "EncounterGenerateNoMatchesTitle", "Sin monstruos compatibles",
                "EncounterGenerateNoMatchesDetail", "No se encontraron monstruos en el catálogo que coincidan con los filtros seleccionados.");
        }

        return Ok(new GeneratedEncounterResponseDto(
            request.PartyId,
            partyName,
            heroLevels.Count,
            generated.AveragePartyLevel,
            generated.NormalizedDifficulty,
            generated.TargetBudgetXp,
            generated.TotalXp,
            generated.Monsters.Select(CreatureResponseDto.FromEntity).ToList()));
    }
}
