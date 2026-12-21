using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador de reglas para la creación o agregado de un objeto al alijo de la Party (Collaborative Party Stash).
/// </summary>
public class CreateStashItemRequestValidator : AbstractValidator<CreateStashItemRequest>
{
    public const int MaxQuantity = 100_000;
    public const decimal MaxWeight = 100_000m;

    public CreateStashItemRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ItemNameRequired", "El nombre del objeto es obligatorio."))
            .MaximumLength(200).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ItemNameMaxLength", "El nombre del objeto no puede exceder los 200 caracteres."));

        RuleFor(x => x.Quantity)
            .GreaterThanOrEqualTo(1).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.QuantityMin", "La cantidad de objetos debe ser al menos 1."))
            .LessThanOrEqualTo(MaxQuantity).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.QuantityMax", "La cantidad de objetos no puede exceder {0}.", MaxQuantity));

        RuleFor(x => x.Weight)
            .GreaterThanOrEqualTo(0m).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.WeightMin", "El peso unitario no puede ser negativo."))
            .LessThanOrEqualTo(MaxWeight).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.WeightMax", "El peso no puede exceder {0}.", MaxWeight));

        RuleFor(x => x.Description)
            .MaximumLength(4000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DescriptionMaxLength4000", "La descripción no puede exceder los 4000 caracteres."))
            .When(x => !string.IsNullOrEmpty(x.Description));

        RuleFor(x => x.Rarity)
            .MaximumLength(50).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.RarityMaxLength", "La rareza no puede exceder los 50 caracteres."))
            .When(x => !string.IsNullOrEmpty(x.Rarity));

        RuleFor(x => x.ItemType)
            .MaximumLength(100).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ItemTypeMaxLength", "El tipo de objeto no puede exceder los 100 caracteres."))
            .When(x => !string.IsNullOrEmpty(x.ItemType));

        RuleFor(x => x.ReferenceIndex)
            .MaximumLength(100).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ReferenceIndexMaxLength", "El índice de referencia no puede exceder los 100 caracteres."))
            .When(x => !string.IsNullOrEmpty(x.ReferenceIndex));
    }
}
