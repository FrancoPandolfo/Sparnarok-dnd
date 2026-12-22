using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador para la generación balanceada de encuentros tácticos D&amp;D 5e (2024).
/// </summary>
public class GenerateEncounterRequestValidator : AbstractValidator<GenerateEncounterRequestDto>
{
    private static readonly HashSet<string> ValidDifficulties = new(StringComparer.OrdinalIgnoreCase)
    {
        "Low",
        "Moderate",
        "High",
        "Deadly",
    };

    public GenerateEncounterRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x)
            .Must(x => x.PartyId.HasValue || (x.HeroLevels != null && x.HeroLevels.Count > 0))
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.EncounterGeneratePartyOrLevelsRequired",
                "Debes indicar una Party o al menos un nivel de héroe para generar un encuentro."));

        RuleFor(x => x.HeroLevels)
            .Must(levels => levels == null || levels.Count <= 12)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.EncounterGenerateMaxHeroes",
                "Se admiten como máximo 12 niveles de héroes por encuentro."));

        RuleForEach(x => x.HeroLevels)
            .InclusiveBetween(1, 20)
            .When(x => x.HeroLevels != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.EncounterGenerateHeroLevelRange",
                "Cada nivel de héroe debe estar entre 1 y 20."));

        RuleFor(x => x.Difficulty)
            .Must(d => string.IsNullOrWhiteSpace(d) || ValidDifficulties.Contains(d.Trim()))
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.EncounterGenerateDifficultyInvalid",
                "La dificultad debe ser Low, Moderate, High o Deadly."));

        RuleFor(x => x.MaxMonsters)
            .InclusiveBetween(1, 12)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.EncounterGenerateMaxMonstersRange",
                "El máximo de monstruos debe estar entre 1 y 12."));

        RuleFor(x => x.MinChallengeRating)
            .InclusiveBetween(0, 30)
            .When(x => x.MinChallengeRating.HasValue)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.EncounterGenerateCrRange",
                "El Challenge Rating (CR) debe estar entre 0 y 30."));

        RuleFor(x => x.MaxChallengeRating)
            .InclusiveBetween(0, 30)
            .When(x => x.MaxChallengeRating.HasValue)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.EncounterGenerateCrRange",
                "El Challenge Rating (CR) debe estar entre 0 y 30."));

        RuleFor(x => x)
            .Must(x => !x.MinChallengeRating.HasValue || !x.MaxChallengeRating.HasValue || x.MinChallengeRating <= x.MaxChallengeRating)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.EncounterGenerateCrOrder",
                "El CR mínimo no puede ser mayor que el CR máximo."));
    }
}
