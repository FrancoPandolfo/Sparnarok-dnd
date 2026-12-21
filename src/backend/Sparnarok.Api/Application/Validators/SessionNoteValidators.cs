using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Reglas de validación para la creación de una nota de sesión.
/// </summary>
public class CreateSessionNoteRequestValidator : AbstractValidator<CreateSessionNoteRequest>
{
    public CreateSessionNoteRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NoteTitleRequired", "El título de la nota no puede estar vacío."))
            .MaximumLength(200).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NoteTitleMaxLength", "El título no puede superar los 200 caracteres."));

        RuleFor(x => x.Content)
            .NotNull().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NoteContentNotNull", "El contenido de la nota no puede ser nulo."))
            .MaximumLength(100_000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NoteContentMaxLength", "El contenido de la nota no puede superar los 100,000 caracteres."));
    }
}

/// <summary>
/// Reglas de validación para la actualización de una nota de sesión.
/// </summary>
public class UpdateSessionNoteRequestValidator : AbstractValidator<UpdateSessionNoteRequest>
{
    public UpdateSessionNoteRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NoteTitleRequired", "El título de la nota no puede estar vacío."))
            .MaximumLength(200).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NoteTitleMaxLength", "El título no puede superar los 200 caracteres."));

        RuleFor(x => x.Content)
            .NotNull().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NoteContentNotNull", "El contenido de la nota no puede ser nulo."))
            .MaximumLength(100_000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.NoteContentMaxLength", "El contenido de la nota no puede superar los 100,000 caracteres."));
    }
}
