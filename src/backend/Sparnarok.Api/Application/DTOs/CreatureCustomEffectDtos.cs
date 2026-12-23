using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Application.DTOs;

/// <summary>
/// Representación DTO de un efecto custom de campaña asociado a una criatura/personaje.
/// </summary>
public record CreatureCustomEffectDto(
    Guid Id,
    Guid CreatureId,
    string Name,
    string Kind,
    string Description,
    bool IsActive,
    int ExhaustionOnEnd,
    string TurnTrigger,
    string TriggerEffectType,
    string? TriggerFormula,
    DateTime CreatedAt,
    DateTime UpdatedAt)
{
    public static CreatureCustomEffectDto FromEntity(CreatureCustomEffect entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return new CreatureCustomEffectDto(
            entity.Id,
            entity.CreatureId,
            entity.Name,
            entity.Kind,
            entity.Description,
            entity.IsActive,
            entity.ExhaustionOnEnd,
            entity.TurnTrigger,
            entity.TriggerEffectType,
            entity.TriggerFormula,
            entity.CreatedAt,
            entity.UpdatedAt);
    }
}

/// <summary>
/// Solicitud de creación o actualización de un efecto custom de campaña.
/// </summary>
public record UpsertCreatureCustomEffectRequestDto(
    string Name,
    string Kind,
    string Description = "",
    bool? IsActive = null,
    int ExhaustionOnEnd = 0,
    string? TurnTrigger = "None",
    string? TriggerEffectType = "None",
    string? TriggerFormula = null);

/// <summary>
/// Respuesta al finalizar un efecto custom (ej. Terminar Exaltación), incluyendo el delta de Exhaustion a sumar.
/// </summary>
public record EndCreatureCustomEffectResponseDto(
    CreatureCustomEffectDto Effect,
    int ExhaustionDeltaAdded);
