using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Gestiona los efectos custom de campaña de cada criatura/personaje:
/// Exaltaciones (con suma automática de Exhaustion al finalizar), Lingering Injuries,
/// Estados Custom y Efectos de Ítem con disparadores StartOfTurn / EndOfTurn.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/creatures/{creatureId:guid}/custom-effects")]
[Produces("application/json")]
public sealed class CreatureCustomEffectsController : ControllerBase
{
    private readonly ICreatureRepository _creatureRepository;
    private readonly IPartyRepository _partyRepository;
    private readonly ICreatureCustomEffectRepository _effectRepository;
    private readonly IValidator<UpsertCreatureCustomEffectRequestDto> _validator;
    private readonly IStringLocalizer<SharedResource>? _localizer;

    public CreatureCustomEffectsController(
        ICreatureRepository creatureRepository,
        IPartyRepository partyRepository,
        ICreatureCustomEffectRepository effectRepository,
        IValidator<UpsertCreatureCustomEffectRequestDto> validator,
        IStringLocalizer<SharedResource>? localizer = null)
    {
        _creatureRepository = creatureRepository;
        _partyRepository = partyRepository;
        _effectRepository = effectRepository;
        _validator = validator;
        _localizer = localizer;
    }

    private async Task<bool> CanAccessCreatureEffectsAsync(Creature creature, Guid userId, bool isAdmin, bool requireWrite, CancellationToken ct)
    {
        if (isAdmin) return true;
        if (creature.OwnerUserId.HasValue && creature.OwnerUserId.Value == userId) return true;
        if (!requireWrite && !creature.OwnerUserId.HasValue) return true; // lectura de monstruo público

        // Permitir al DM de una Party donde participa el personaje/criatura
        var userParties = await _partyRepository.GetAllByUserIdAsync(userId, ct);
        foreach (var party in userParties)
        {
            var isDm = party.OwnerUserId == userId ||
                party.PartyMembers.Any(m => m.UserId == userId && string.Equals(m.Role, "DungeonMaster", StringComparison.OrdinalIgnoreCase));
            if (isDm && party.Members.Any(m => m.Id == creature.Id))
            {
                return true;
            }
            if (!requireWrite && party.Members.Any(m => m.Id == creature.Id))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Lista todos los efectos custom asociados a una criatura/personaje.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CreatureCustomEffectDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<CreatureCustomEffectDto>>> GetByCreature(
        Guid creatureId,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFoundTitle", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId);
        }

        if (!await CanAccessCreatureEffectsAsync(creature, userId.Value, User.IsInRole("Admin"), requireWrite: false, ct))
        {
            return this.ForbiddenProblem(_localizer, "CustomEffectForbiddenDetail", "No tienes autorización para ver o modificar efectos custom de esta criatura.");
        }

        var effects = await _effectRepository.GetByCreatureIdAsync(creatureId, ct);
        return Ok(effects.Select(CreatureCustomEffectDto.FromEntity).ToList());
    }

    /// <summary>
    /// Obtiene en una sola consulta batch todos los efectos custom de los miembros de una Party (cero N+1 para Live Combat).
    /// </summary>
    [HttpGet("/api/v1/parties/{partyId:guid}/custom-effects")]
    [ProducesResponseType(typeof(IReadOnlyList<CreatureCustomEffectDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<CreatureCustomEffectDto>>> GetByParty(
        Guid partyId,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
        }

        var isMember = party.OwnerUserId == userId.Value || party.PartyMembers.Any(m => m.UserId == userId.Value);
        if (!isMember && !User.IsInRole("Admin"))
        {
            return this.ForbiddenProblem(_localizer, "NotPartyMemberDetail", "No pertenece a esta Party.");
        }

        var memberIds = party.Members.Select(m => m.Id).Distinct().ToList();
        var effects = await _effectRepository.GetByCreatureIdsAsync(memberIds, ct);
        return Ok(effects.Select(CreatureCustomEffectDto.FromEntity).ToList());
    }

    /// <summary>
    /// Crea un nuevo efecto custom de campaña en la criatura (máx. 30 por criatura).
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(CreatureCustomEffectDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CreatureCustomEffectDto>> Create(
        Guid creatureId,
        [FromBody] UpsertCreatureCustomEffectRequestDto request,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var validation = await _validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        }

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFoundTitle", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId);
        }

        if (!await CanAccessCreatureEffectsAsync(creature, userId.Value, User.IsInRole("Admin"), requireWrite: true, ct))
        {
            return this.ForbiddenProblem(_localizer, "CustomEffectForbiddenDetail", "No tienes autorización para ver o modificar efectos custom de esta criatura.");
        }

        var count = await _effectRepository.CountByCreatureAsync(creatureId, ct);
        if (count >= CreatureCustomEffect.MaxEffectsPerCreature)
        {
            return this.BadRequestProblem(
                _localizer,
                "CustomEffectLimitTitle", "Límite de efectos alcanzado",
                "CustomEffectLimitDetail", "Esta criatura alcanzó el máximo de {0} efectos custom.",
                CreatureCustomEffect.MaxEffectsPerCreature);
        }

        var normalizedKind = CreatureCustomEffect.NormalizeKind(request.Kind)!;
        var defaultActive = !string.Equals(normalizedKind, "Exaltation", StringComparison.OrdinalIgnoreCase);

        var effect = new CreatureCustomEffect(
            Guid.NewGuid(),
            creatureId,
            request.Name,
            normalizedKind,
            request.Description ?? string.Empty,
            request.IsActive ?? defaultActive,
            request.ExhaustionOnEnd,
            request.TurnTrigger,
            request.TriggerEffectType,
            request.TriggerFormula);

        await _effectRepository.AddAsync(effect, ct);
        await _effectRepository.SaveChangesAsync(ct);

        var dto = CreatureCustomEffectDto.FromEntity(effect);
        return CreatedAtAction(nameof(GetByCreature), new { creatureId }, dto);
    }

    /// <summary>
    /// Actualiza un efecto custom existente.
    /// </summary>
    [HttpPut("{effectId:guid}")]
    [ProducesResponseType(typeof(CreatureCustomEffectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CreatureCustomEffectDto>> Update(
        Guid creatureId,
        Guid effectId,
        [FromBody] UpsertCreatureCustomEffectRequestDto request,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var validation = await _validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        }

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFoundTitle", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId);
        }

        if (!await CanAccessCreatureEffectsAsync(creature, userId.Value, User.IsInRole("Admin"), requireWrite: true, ct))
        {
            return this.ForbiddenProblem(_localizer, "CustomEffectForbiddenDetail", "No tienes autorización para ver o modificar efectos custom de esta criatura.");
        }

        var effect = await _effectRepository.GetByIdAsync(effectId, ct);
        if (effect is null || effect.CreatureId != creatureId)
        {
            return this.NotFoundProblem(_localizer, "CustomEffectNotFoundTitle", "Efecto no encontrado", "CustomEffectNotFoundDetail", "No se encontró el efecto custom solicitado.");
        }

        effect.Update(
            request.Name,
            request.Kind,
            request.Description ?? string.Empty,
            request.ExhaustionOnEnd,
            request.TurnTrigger,
            request.TriggerEffectType,
            request.TriggerFormula);

        if (request.IsActive.HasValue)
        {
            if (request.IsActive.Value) effect.Activate();
            else effect.End();
        }

        await _effectRepository.UpdateAsync(effect, ct);
        await _effectRepository.SaveChangesAsync(ct);

        return Ok(CreatureCustomEffectDto.FromEntity(effect));
    }

    /// <summary>
    /// Activa un efecto custom (ej. activar Exaltación de un arma).
    /// </summary>
    [HttpPost("{effectId:guid}/activate")]
    [ProducesResponseType(typeof(CreatureCustomEffectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CreatureCustomEffectDto>> Activate(
        Guid creatureId,
        Guid effectId,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFoundTitle", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId);
        }

        if (!await CanAccessCreatureEffectsAsync(creature, userId.Value, User.IsInRole("Admin"), requireWrite: true, ct))
        {
            return this.ForbiddenProblem(_localizer, "CustomEffectForbiddenDetail", "No tienes autorización para ver o modificar efectos custom de esta criatura.");
        }

        var effect = await _effectRepository.GetByIdAsync(effectId, ct);
        if (effect is null || effect.CreatureId != creatureId)
        {
            return this.NotFoundProblem(_localizer, "CustomEffectNotFoundTitle", "Efecto no encontrado", "CustomEffectNotFoundDetail", "No se encontró el efecto custom solicitado.");
        }

        effect.Activate();
        await _effectRepository.UpdateAsync(effect, ct);
        await _effectRepository.SaveChangesAsync(ct);

        return Ok(CreatureCustomEffectDto.FromEntity(effect));
    }

    /// <summary>
    /// Finaliza/desactiva un efecto custom y devuelve el delta de Exhaustion que corresponde aplicar.
    /// </summary>
    [HttpPost("{effectId:guid}/end")]
    [ProducesResponseType(typeof(EndCreatureCustomEffectResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EndCreatureCustomEffectResponseDto>> End(
        Guid creatureId,
        Guid effectId,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFoundTitle", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId);
        }

        if (!await CanAccessCreatureEffectsAsync(creature, userId.Value, User.IsInRole("Admin"), requireWrite: true, ct))
        {
            return this.ForbiddenProblem(_localizer, "CustomEffectForbiddenDetail", "No tienes autorización para ver o modificar efectos custom de esta criatura.");
        }

        var effect = await _effectRepository.GetByIdAsync(effectId, ct);
        if (effect is null || effect.CreatureId != creatureId)
        {
            return this.NotFoundProblem(_localizer, "CustomEffectNotFoundTitle", "Efecto no encontrado", "CustomEffectNotFoundDetail", "No se encontró el efecto custom solicitado.");
        }

        var exhaustionDelta = effect.End();
        await _effectRepository.UpdateAsync(effect, ct);
        await _effectRepository.SaveChangesAsync(ct);

        return Ok(new EndCreatureCustomEffectResponseDto(
            CreatureCustomEffectDto.FromEntity(effect),
            exhaustionDelta));
    }

    /// <summary>
    /// Elimina permanentemente un efecto custom de la criatura.
    /// </summary>
    [HttpDelete("{effectId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid creatureId,
        Guid effectId,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFoundTitle", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId);
        }

        if (!await CanAccessCreatureEffectsAsync(creature, userId.Value, User.IsInRole("Admin"), requireWrite: true, ct))
        {
            return this.ForbiddenProblem(_localizer, "CustomEffectForbiddenDetail", "No tienes autorización para ver o modificar efectos custom de esta criatura.");
        }

        var effect = await _effectRepository.GetByIdAsync(effectId, ct);
        if (effect is null || effect.CreatureId != creatureId)
        {
            return this.NotFoundProblem(_localizer, "CustomEffectNotFoundTitle", "Efecto no encontrado", "CustomEffectNotFoundDetail", "No se encontró el efecto custom solicitado.");
        }

        await _effectRepository.DeleteAsync(effect, ct);
        await _effectRepository.SaveChangesAsync(ct);
        return NoContent();
    }
}
