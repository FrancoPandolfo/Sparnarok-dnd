using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador de reglas para encolar un objeto en la cola de fabricación (Downtime Crafting).
/// </summary>
public class QueueCraftingItemRequestValidator : AbstractValidator<QueueCraftingItemRequest>
{
    public const int MaxDowntimeDays = 3650;
    public const decimal MaxGoldCost = 10_000_000m;
    public const decimal MaxWeight = 100_000m;

    public QueueCraftingItemRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.ItemName)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CraftingItemNameRequired", "El nombre del objeto a fabricar es obligatorio."))
            .MaximumLength(200).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ItemNameMaxLength", "El nombre del objeto no puede exceder los 200 caracteres."));

        RuleFor(x => x.DaysRequired)
            .GreaterThanOrEqualTo(1).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DowntimeDaysMin", "Los días de downtime requeridos deben ser al menos 1."))
            .LessThanOrEqualTo(MaxDowntimeDays).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DowntimeDaysMax", "Los días de downtime no pueden exceder {0}.", MaxDowntimeDays));

        RuleFor(x => x.GoldCost)
            .GreaterThanOrEqualTo(0m).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.GoldCostMin", "El costo en oro no puede ser negativo."))
            .LessThanOrEqualTo(MaxGoldCost).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.GoldCostMax", "El costo en oro no puede exceder {0}.", MaxGoldCost));

        RuleFor(x => x.Weight)
            .GreaterThanOrEqualTo(0m).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.WeightMin", "El peso estimado no puede ser negativo."))
            .LessThanOrEqualTo(MaxWeight).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.WeightMax", "El peso no puede exceder {0}.", MaxWeight));

        RuleFor(x => x.Description)
            .MaximumLength(2000).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DescriptionMaxLength2000", "La descripción no puede exceder los 2000 caracteres."))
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

        RuleFor(x => x.CrafterName)
            .MaximumLength(150).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CrafterNameMaxLength", "El nombre del artesano no puede exceder los 150 caracteres."))
            .When(x => !string.IsNullOrEmpty(x.CrafterName));
    }
}

/// <summary>
/// Validador para la actualización de fondos del Party Fund.
/// </summary>
public class UpdatePartyFundsRequestValidator : AbstractValidator<UpdatePartyFundsRequest>
{
    public const decimal MaxCoins = 100_000_000m;

    public UpdatePartyFundsRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.CopperPieces)
            .GreaterThanOrEqualTo(0m).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CopperMin", "Las piezas de cobre no pueden ser negativas."))
            .LessThanOrEqualTo(MaxCoins).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CoinsMax", "La cantidad de monedas no puede exceder {0}.", MaxCoins));

        RuleFor(x => x.SilverPieces)
            .GreaterThanOrEqualTo(0m).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.SilverMin", "Las piezas de plata no pueden ser negativas."))
            .LessThanOrEqualTo(MaxCoins).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CoinsMax", "La cantidad de monedas no puede exceder {0}.", MaxCoins));

        RuleFor(x => x.ElectrumPieces)
            .GreaterThanOrEqualTo(0m).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.ElectrumMin", "Las piezas de electro no pueden ser negativas."))
            .LessThanOrEqualTo(MaxCoins).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CoinsMax", "La cantidad de monedas no puede exceder {0}.", MaxCoins));

        RuleFor(x => x.GoldPieces)
            .GreaterThanOrEqualTo(0m).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.GoldMin", "Las piezas de oro no pueden ser negativas."))
            .LessThanOrEqualTo(MaxCoins).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CoinsMax", "La cantidad de monedas no puede exceder {0}.", MaxCoins));

        RuleFor(x => x.PlatinumPieces)
            .GreaterThanOrEqualTo(0m).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PlatinumMin", "Las piezas de platino no pueden ser negativas."))
            .LessThanOrEqualTo(MaxCoins).WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.CoinsMax", "La cantidad de monedas no puede exceder {0}.", MaxCoins));
    }
}
