using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.ValueObjects;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador de reglas de negocio para <see cref="CreateCreatureRequestDto"/>.
/// </summary>
public class CreateCreatureRequestValidator : AbstractValidator<CreateCreatureRequestDto>
{
    public CreateCreatureRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureNameRequired", "El nombre de la criatura es obligatorio."))
            .MaximumLength(150).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NameMaxLength150", "El nombre no puede exceder los 150 caracteres."));

        RuleFor(x => x.Size)
            .IsInEnum().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureSizeInvalid", "El tamaño especificado no es válido."));

        RuleFor(x => x.Type)
            .IsInEnum().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureTypeInvalid", "El tipo de criatura no es válido."));

        RuleFor(x => x.Alignment)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AlignmentRequired", "El alineamiento es obligatorio."))
            .MaximumLength(100).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AlignmentMaxLength", "El alineamiento no puede exceder los 100 caracteres."));

        RuleFor(x => x.ChallengeRating)
            .InclusiveBetween(0, 30).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ChallengeRatingRange", "El Challenge Rating debe encontrarse entre 0 y 30."));

        RuleFor(x => x.SpeedFeet)
            .InclusiveBetween(0, 1000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.SpeedRange", "La velocidad debe encontrarse entre 0 y 1,000 pies."));

        RuleFor(x => x.Strength)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Strength", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.Dexterity)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Dexterity", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.Constitution)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Constitution", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.Intelligence)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Intelligence", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.Wisdom)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Wisdom", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.Charisma)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Charisma", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.MaxHitPoints)
            .InclusiveBetween(1, 10_000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.MaxHitPointsRange", "Los puntos de golpe máximos deben estar entre 1 y 10,000."));

        RuleFor(x => x.ArmorClassBase)
            .InclusiveBetween(1, 50).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ArmorClassBaseRange", "La Clase de Armadura base debe estar entre 1 y 50."));

        RuleFor(x => x.ShieldBonus)
            .InclusiveBetween(0, 20).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ShieldBonusRange", "El bono de escudo debe estar entre 0 y 20."));

        RuleFor(x => x.MaxDexterityModifier)
            .GreaterThanOrEqualTo(0).When(x => x.MaxDexterityModifier.HasValue)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.MaxDexModifierMin", "El límite de modificador de Destreza no puede ser negativo."));

        RuleFor(x => x.AttacksPerTurn)
            .InclusiveBetween(1, 10)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AttacksPerTurnRange", "La cantidad de ataques por turno debe estar entre 1 y 10."));

        RuleFor(x => x.Actions)
            .Must(actions => actions == null || actions.Count <= 40)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureActionsMaxCount", "Una criatura no puede superar las 40 acciones importadas."));

        var actionValidator = new CreateActionRequestValidator(localizer);
        RuleForEach(x => x.Actions)
            .SetValidator(actionValidator)
            .When(x => x.Actions != null);

        RuleForEach(x => x.DamageResistances)
            .IsInEnum()
            .When(x => x.DamageResistances != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DamageTypeInvalid", "El tipo de daño no es válido."));

        RuleForEach(x => x.DamageVulnerabilities)
            .IsInEnum()
            .When(x => x.DamageVulnerabilities != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DamageTypeInvalid", "El tipo de daño no es válido."));

        RuleForEach(x => x.DamageImmunities)
            .IsInEnum()
            .When(x => x.DamageImmunities != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DamageTypeInvalid", "El tipo de daño no es válido."));
    }
}

/// <summary>
/// Validador de reglas de negocio para <see cref="UpdateCreatureRequestDto"/>.
/// </summary>
public class UpdateCreatureRequestValidator : AbstractValidator<UpdateCreatureRequestDto>
{
    public UpdateCreatureRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureNameRequired", "El nombre de la criatura es obligatorio."))
            .MaximumLength(150).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NameMaxLength150", "El nombre no puede exceder los 150 caracteres."));

        RuleFor(x => x.Size)
            .IsInEnum().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureSizeInvalid", "El tamaño especificado no es válido."));

        RuleFor(x => x.Type)
            .IsInEnum().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureTypeInvalid", "El tipo de criatura no es válido."));

        RuleFor(x => x.Alignment)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AlignmentRequired", "El alineamiento es obligatorio."))
            .MaximumLength(100).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AlignmentMaxLength", "El alineamiento no puede exceder los 100 caracteres."));

        RuleFor(x => x.ChallengeRating)
            .InclusiveBetween(0, 30).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ChallengeRatingRange", "El Challenge Rating debe encontrarse entre 0 y 30."));

        RuleFor(x => x.SpeedFeet)
            .InclusiveBetween(0, 1000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.SpeedRange", "La velocidad debe encontrarse entre 0 y 1,000 pies."));

        RuleFor(x => x.Strength)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Strength", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.Dexterity)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Dexterity", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.Constitution)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Constitution", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.Intelligence)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Intelligence", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.Wisdom)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Wisdom", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.Charisma)
            .InclusiveBetween(AbilityScores.MinScore, AbilityScores.MaxScore)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AbilityScoreRange", "La puntuación de {0} debe estar entre {1} y {2}.", "Charisma", AbilityScores.MinScore, AbilityScores.MaxScore));

        RuleFor(x => x.MaxHitPoints)
            .InclusiveBetween(1, 10_000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.MaxHitPointsRange", "Los puntos de golpe máximos deben estar entre 1 y 10,000."));

        RuleFor(x => x.ArmorClassBase)
            .InclusiveBetween(1, 50).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ArmorClassBaseRange", "La Clase de Armadura base debe estar entre 1 y 50."));

        RuleFor(x => x.ShieldBonus)
            .InclusiveBetween(0, 20).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ShieldBonusRange", "El bono de escudo debe estar entre 0 y 20."));

        RuleFor(x => x.MaxDexterityModifier)
            .GreaterThanOrEqualTo(0).When(x => x.MaxDexterityModifier.HasValue)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.MaxDexModifierMin", "El límite de modificador de Destreza no puede ser negativo."));
    }
}
