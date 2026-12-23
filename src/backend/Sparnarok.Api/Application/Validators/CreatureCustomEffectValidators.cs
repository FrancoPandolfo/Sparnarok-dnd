using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador localizado para creación/actualización de efectos custom de campaña (Exaltaciones, Lingering Injuries, Turn Triggers).
/// Incluye protección anti-DoS sobre fórmulas de dados (máx. 20 dados, máx. d100, bono [-100, +100]).
/// </summary>
public class UpsertCreatureCustomEffectValidator : AbstractValidator<UpsertCreatureCustomEffectRequestDto>
{
    private static readonly Regex BoundedFormulaRegex = new(
        @"^(?:(?<count>\d{1,2})d(?<sides>\d{1,3})(?<mod>[+-]\d{1,3})?|(?<flat>\d{1,3}))$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public UpsertCreatureCustomEffectValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.CustomEffectNameRequired",
                "El nombre del efecto custom es obligatorio."))
            .MaximumLength(CreatureCustomEffect.MaxNameLength).WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.CustomEffectNameMaxLength",
                "El nombre del efecto custom no puede exceder los 120 caracteres."));

        RuleFor(x => x.Kind)
            .NotEmpty()
            .Must(k => CreatureCustomEffect.NormalizeKind(k) != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.CustomEffectKindInvalid",
                "El tipo debe ser Exaltation, LingeringInjury, CustomStatus o ItemEffect."));

        RuleFor(x => x.Description)
            .MaximumLength(CreatureCustomEffect.MaxDescriptionLength)
            .When(x => x.Description != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.CustomEffectDescMaxLength",
                "La descripción del efecto no puede exceder los 1,000 caracteres."));

        RuleFor(x => x.ExhaustionOnEnd)
            .InclusiveBetween(0, CreatureCustomEffect.MaxExhaustionOnEnd)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.CustomEffectExhaustionRange",
                "El costo de Exhaustion debe estar entre 0 y 6."));

        RuleFor(x => x.TurnTrigger)
            .Must(t => string.IsNullOrWhiteSpace(t) || CreatureCustomEffect.NormalizeTurnTrigger(t) != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.CustomEffectTriggerInvalid",
                "El momento de disparo debe ser None, StartOfTurn o EndOfTurn."));

        RuleFor(x => x.TriggerEffectType)
            .Must(t => string.IsNullOrWhiteSpace(t) || CreatureCustomEffect.NormalizeTriggerEffectType(t) != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.CustomEffectTriggerTypeInvalid",
                "El tipo de efecto debe ser None, Heal, Damage o Reminder."));

        RuleFor(x => x.TriggerFormula)
            .MaximumLength(CreatureCustomEffect.MaxFormulaLength)
            .Must(IsSafeBoundedFormula)
            .When(x => !string.IsNullOrWhiteSpace(x.TriggerFormula))
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.CustomEffectFormulaInvalid",
                "La fórmula debe ser un entero o dados acotados válidos (máx. 20d100, bono ±100, ej. '1d6+2' o '5')."));
    }

    /// <summary>Valida fórmulas de dados acotadas para prevenir CPU exhaustion o desbordamientos numéricos.</summary>
    public static bool IsSafeBoundedFormula(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return true;
        var compact = raw.Replace(" ", string.Empty).Trim();
        var match = BoundedFormulaRegex.Match(compact);
        if (!match.Success) return false;

        if (match.Groups["flat"].Success)
        {
            return int.TryParse(match.Groups["flat"].Value, out var flat) && flat is >= 1 and <= 500;
        }

        if (!int.TryParse(match.Groups["count"].Value, out var count) || count is < 1 or > 20)
            return false;

        if (!int.TryParse(match.Groups["sides"].Value, out var sides) || sides is < 2 or > 100)
            return false;

        if (match.Groups["mod"].Success)
        {
            if (!int.TryParse(match.Groups["mod"].Value, out var mod) || mod is < -100 or > 100)
                return false;
        }

        return true;
    }
}
