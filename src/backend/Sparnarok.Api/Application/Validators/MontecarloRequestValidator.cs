using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador localizado para solicitudes de simulación de combate Monte Carlo (<see cref="MontecarloRequestDto"/>).
/// Incluye protección anti-DoS de tamaño de equipos y validación de GUIDs no vacíos.
/// </summary>
public class MontecarloRequestValidator : AbstractValidator<MontecarloRequestDto>
{
    public const int MaxTeamSize = 25;

    public MontecarloRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Iterations)
            .InclusiveBetween(1, 50_000)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "SimulationIterationsRange", "El número de iteraciones debe ser entre 1 y 50,000."));

        RuleFor(x => x.TargetingStrategy)
            .IsInEnum()
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.TargetingStrategyInvalid", "La estrategia de selección de objetivos no es válida."));

        RuleFor(x => x)
            .Must(HasValidTeams)
            .WithName("Teams")
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "SimulationTeamsRequired", "Se debe especificar al menos un combatiente para el Equipo A y para el Equipo B."));

        RuleFor(x => x.TeamA)
            .Must(team => team!.Count <= MaxTeamSize)
            .When(x => x.TeamA != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.TeamMaxSize", "Cada equipo no puede superar los {0} combatientes.", MaxTeamSize));

        RuleFor(x => x.TeamB)
            .Must(team => team!.Count <= MaxTeamSize)
            .When(x => x.TeamB != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.TeamMaxSize", "Cada equipo no puede superar los {0} combatientes.", MaxTeamSize));

        RuleForEach(x => x.TeamA)
            .ChildRules(member =>
            {
                member.RuleFor(m => m.CreatureId)
                    .NotEmpty()
                    .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureIdRequired", "El identificador de la criatura no puede estar vacío."));
            })
            .When(x => x.TeamA != null);

        RuleForEach(x => x.TeamB)
            .ChildRules(member =>
            {
                member.RuleFor(m => m.CreatureId)
                    .NotEmpty()
                    .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureIdRequired", "El identificador de la criatura no puede estar vacío."));
            })
            .When(x => x.TeamB != null);
    }

    private static bool HasValidTeams(MontecarloRequestDto request)
    {
        bool hasTeamA = (request.TeamA != null && request.TeamA.Count > 0)
            || (request.CombatantAId.HasValue && request.CombatantAId.Value != Guid.Empty);
        bool hasTeamB = (request.TeamB != null && request.TeamB.Count > 0)
            || (request.CombatantBId.HasValue && request.CombatantBId.Value != Guid.Empty);
        return hasTeamA && hasTeamB;
    }
}
