using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Constants;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador localizado para la creación de Personal Access Tokens (<see cref="CreateApiTokenRequestDto"/>).
/// </summary>
public class CreateApiTokenRequestValidator : AbstractValidator<CreateApiTokenRequestDto>
{
    public CreateApiTokenRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.ApiTokenNameRequired",
                "El nombre del token es obligatorio."))
            .Must(name =>
            {
                var trimmed = name.Trim();
                return trimmed.Length >= 2 && trimmed.Length <= 100;
            })
            .When(x => !string.IsNullOrWhiteSpace(x.Name), ApplyConditionTo.CurrentValidator)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.ApiTokenNameLength",
                "El nombre del token debe tener entre 2 y 100 caracteres."));

        RuleFor(x => x.Scopes)
            .NotNull()
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.ApiTokenScopesRequired",
                "Debes seleccionar al menos un permiso (scope) para el token."))
            .Must(scopes => scopes is { Count: > 0 })
            .When(x => x.Scopes is not null, ApplyConditionTo.CurrentValidator)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.ApiTokenScopesRequired",
                "Debes seleccionar al menos un permiso (scope) para el token."));

        RuleForEach(x => x.Scopes)
            .Must(McpScopes.IsValid)
            .When(x => x.Scopes is not null)
            .WithMessage((_, scope) => ValidatorLocalizer.Localize(
                localizer,
                "Validation.ApiTokenScopeInvalid",
                "El scope '{0}' no es un permiso MCP válido.",
                scope ?? string.Empty));

        RuleFor(x => x.ExpiresInDays)
            .InclusiveBetween(1, 365)
            .When(x => x.ExpiresInDays.HasValue)
            .WithMessage(_ => ValidatorLocalizer.Localize(
                localizer,
                "Validation.ApiTokenExpiresInDaysRange",
                "La expiración del token debe estar entre 1 y 365 días."));
    }
}
