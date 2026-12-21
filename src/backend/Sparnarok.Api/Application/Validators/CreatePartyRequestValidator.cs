using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador de reglas para la creación o actualización de una Party de héroes.
/// </summary>
public class CreatePartyRequestValidator : AbstractValidator<CreatePartyRequestDto>
{
    public CreatePartyRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PartyNameRequired", "El nombre de la Party es obligatorio."))
            .MaximumLength(100).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PartyNameMaxLength", "El nombre de la Party no puede exceder los 100 caracteres."));

        RuleFor(x => x.InGameName)
            .Must(name => name!.Trim().Length <= 150)
            .When(x => !string.IsNullOrWhiteSpace(x.InGameName))
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.InGameNameMaxLength", "El nombre dentro de la partida no puede exceder los 150 caracteres."));

        RuleFor(x => x.MemberCreatureIds)
            .NotNull().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.MemberCreatureIdsNotNull", "La lista de integrantes no puede ser nula."));

        RuleForEach(x => x.MemberCreatureIds)
            .NotEmpty()
            .When(x => x.MemberCreatureIds != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CreatureIdRequired", "El identificador de la criatura no puede estar vacío."));
    }
}
