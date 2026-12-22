using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador para alta/actualización de entradas del Diario de Campaña.
/// </summary>
public class UpsertCampaignJournalEntryValidator : AbstractValidator<UpsertCampaignJournalEntryRequestDto>
{
    public UpsertCampaignJournalEntryValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Category)
            .NotEmpty()
            .Must(c => CampaignJournalEntry.NormalizeCategory(c) != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.JournalCategoryInvalid",
                "La categoría debe ser Quest, Npc, Location, Faction, Handout o Lore."));

        RuleFor(x => x.Title)
            .NotEmpty().WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.JournalTitleRequired",
                "El título de la entrada del diario es obligatorio."))
            .MaximumLength(CampaignJournalEntry.MaxTitleLength).WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.JournalTitleMaxLength",
                "El título no puede exceder los 150 caracteres."));

        RuleFor(x => x.ContentMarkdown)
            .NotNull().WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.JournalContentNotNull",
                "El contenido de la entrada no puede ser nulo."))
            .MaximumLength(CampaignJournalEntry.MaxContentLength).WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.JournalContentMaxLength",
                "El contenido no puede exceder los 10.000 caracteres."));

        RuleFor(x => x.Status)
            .Must(s => string.IsNullOrWhiteSpace(s) || CampaignJournalEntry.NormalizeStatus(s) != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.JournalStatusInvalid",
                "El estado debe ser Active, Completed, Failed o Hidden."));

        RuleFor(x => x.Tags)
            .MaximumLength(CampaignJournalEntry.MaxTagsLength)
            .When(x => x.Tags != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.JournalTagsMaxLength",
                "Las etiquetas no pueden exceder los 250 caracteres."));
    }
}

/// <summary>
/// Validador para configuración de permisos de contribución de jugadores al Diario de Campaña.
/// </summary>
public class UpdatePartyJournalSettingsValidator : AbstractValidator<UpdatePartyJournalSettingsRequestDto>
{
    public UpdatePartyJournalSettingsValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleForEach(x => x.AllowedPlayerJournalCategories)
            .Must(c => CampaignJournalEntry.NormalizeCategory(c) != null)
            .When(x => x.AllowedPlayerJournalCategories != null)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.JournalCategoryInvalid",
                "La categoría debe ser Quest, Npc, Location, Faction, Handout o Lore."));
    }
}
