using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador de reglas para la creación o actualización de un Encuentro táctico.
/// </summary>
public class CreateEncounterRequestValidator : AbstractValidator<CreateEncounterRequestDto>
{
    public CreateEncounterRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.EncounterNameRequired", "El nombre del Encuentro es obligatorio."))
            .MaximumLength(100).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.EncounterNameMaxLength", "El nombre del Encuentro no puede exceder los 100 caracteres."));

        RuleFor(x => x.DifficultyNotes)
            .MaximumLength(500).When(x => x.DifficultyNotes != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DifficultyNotesMaxLength", "Las notas de dificultad no pueden exceder los 500 caracteres."));

        RuleFor(x => x.CreatureIds)
            .NotNull().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureIdsNotNull", "La lista de criaturas no puede ser nula."));

        RuleForEach(x => x.CreatureIds)
            .NotEmpty()
            .When(x => x.CreatureIds != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureIdRequired", "El identificador de la criatura no puede estar vacío."));
    }
}
