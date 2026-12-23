using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Services.Dice;
using Sparnarok.Api.Domain.ValueObjects;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador de reglas de negocio para <see cref="CreateCustomHeroRequestDto"/>.
/// </summary>
public class CreateCustomHeroRequestValidator : AbstractValidator<CreateCustomHeroRequestDto>
{
    public CreateCustomHeroRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.HeroNameRequired", "El nombre del héroe es obligatorio."))
            .MaximumLength(150).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NameMaxLength150", "El nombre no puede exceder los 150 caracteres."));

        RuleFor(x => x.MaxHitPoints)
            .GreaterThan(0).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.HeroHitPointsMin", "Los puntos de golpe deben ser mayores a 0."))
            .LessThanOrEqualTo(1000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.HeroHitPointsMax", "Los puntos de golpe no pueden exceder 1,000."));

        RuleFor(x => x.ArmorClass)
            .GreaterThan(0).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.HeroAcMin", "La Clase de Armadura debe ser mayor a 0."))
            .LessThanOrEqualTo(40).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.HeroAcMax", "La Clase de Armadura no puede exceder 40."));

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

        RuleFor(x => x.SpeedFeet)
            .InclusiveBetween(0, 1000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.SpeedRange", "La velocidad debe encontrarse entre 0 y 1,000 pies."));

        RuleFor(x => x.Level)
            .InclusiveBetween(1, 20).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.HeroLevelRange", "El nivel del héroe debe encontrarse entre 1 y 20."));

        RuleFor(x => x.Archetype)
            .MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Archetype))
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ArchetypeMaxLength", "El arquetipo no puede exceder los 100 caracteres."));

        RuleFor(x => x.ExpectedDpr)
            .GreaterThanOrEqualTo(0).When(x => x.ExpectedDpr.HasValue)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ExpectedDprMin", "El DPR esperado debe ser mayor o igual a 0."));

        RuleFor(x => x.AttackName)
            .MaximumLength(100).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AttackNameMaxLength", "El nombre del ataque no puede exceder los 100 caracteres."));

        RuleFor(x => x.DamageFormula)
            .MaximumLength(50).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DamageFormulaMaxLength", "La fórmula de daño no puede exceder 50 caracteres."))
            .Must(formula => DiceRoller.IsValidFormula(formula))
            .When(x => !x.ExpectedDpr.HasValue && !string.IsNullOrWhiteSpace(x.DamageFormula))
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DamageFormulaInvalid", "La fórmula de daño debe tener un formato válido de dados D&D (ej. '1d8+3', '2d6')."));

        RuleFor(x => x.AttackModifierAbility)
            .IsInEnum().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AttackAbilityInvalid", "El atributo de ataque no es válido."));

        When(x => x.CharacterSheet is not null, () =>
        {
            RuleFor(x => x.CharacterSheet)
                .Must(sheet =>
                {
                    var serialized = CharacterSheetProfileDto.Serialize(sheet);
                    return serialized is null || serialized.Length <= CharacterSheetProfileDto.MaxSerializedLength;
                })
                .WithMessage(_ => ValidatorLocalizer.Localize(
                    localizer,
                    "Validation.CharacterSheetTooLarge",
                    "Los datos extendidos de la hoja de personaje exceden el tamaño máximo permitido (16 KB)."));
        });
    }
}
