using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Services.Dice;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador de reglas para dar de alta una acción de combate en una criatura.
/// </summary>
public class CreateActionRequestValidator : AbstractValidator<CreateActionRequestDto>
{
    /// <summary>
    /// Configura las validaciones para la acción o ataque táctico.
    /// </summary>
    public CreateActionRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ActionNameRequired", "El nombre de la acción es obligatorio."))
            .MaximumLength(150).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ActionNameMaxLength", "El nombre de la acción no puede exceder los 150 caracteres."));

        RuleFor(x => x.Type)
            .IsInEnum().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ActionTypeInvalid", "El tipo de acción no es válido."));

        RuleFor(x => x.ReachOrRangeFeet)
            .GreaterThanOrEqualTo(0).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ReachMin", "El alcance no puede ser negativo."))
            .LessThanOrEqualTo(10_000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ReachMax", "El alcance no puede exceder 10,000 pies."));

        RuleFor(x => x.Description)
            .MaximumLength(8000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ActionDescriptionMaxLength", "La descripción de la acción no puede exceder los 8,000 caracteres."));

        RuleFor(x => x.DamageFormula)
            .MaximumLength(50).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DamageFormulaMaxLength", "La fórmula de daño no puede exceder 50 caracteres."))
            .Must((action, formula) =>
            {
                if (string.IsNullOrWhiteSpace(formula)) return true;
                var trimmed = formula.Trim();
                if (!action.IsAttack && trimmed == "0") return true;
                return DiceRoller.IsValidFormula(trimmed);
            })
            .When(x => !string.IsNullOrWhiteSpace(x.DamageFormula))
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DamageFormulaInvalid", "La fórmula de daño debe tener un formato válido de dados D&D (ej. '1d8+3', '2d6')."));

        RuleFor(x => x.DamageType)
            .IsInEnum().When(x => x.DamageType.HasValue)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DamageTypeInvalid", "El tipo de daño no es válido."));

        RuleFor(x => x.AttackModifierAbility)
            .IsInEnum().When(x => x.AttackModifierAbility.HasValue)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.AttackAbilityInvalid", "El atributo de ataque no es válido."));
    }
}
