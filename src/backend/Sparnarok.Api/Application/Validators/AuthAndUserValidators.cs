using System.Net.Mail;
using FluentValidation;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Validador localizado para el registro convencional de usuarios (<see cref="RegisterRequestDto"/>).
/// </summary>
public class RegisterRequestValidator : AbstractValidator<RegisterRequestDto>
{
    public RegisterRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.EmailRequired", "El correo electrónico es obligatorio."))
            .Must(email => email.Trim().Length <= 256)
            .When(x => !string.IsNullOrWhiteSpace(x.Email), ApplyConditionTo.CurrentValidator)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.EmailMaxLength", "El correo electrónico no puede exceder los 256 caracteres."))
            .Must(IsValidEmail)
            .When(x => !string.IsNullOrWhiteSpace(x.Email) && x.Email.Trim().Length <= 256, ApplyConditionTo.CurrentValidator)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.EmailInvalid", "El formato del correo electrónico no es válido."));

        RuleFor(x => x.Password)
            .NotEmpty()
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PasswordMinLength", "La contraseña debe tener al menos 6 caracteres."))
            .MinimumLength(6)
            .When(x => !string.IsNullOrEmpty(x.Password), ApplyConditionTo.CurrentValidator)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PasswordMinLength", "La contraseña debe tener al menos 6 caracteres."))
            .MaximumLength(128)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PasswordMaxLength", "La contraseña no puede exceder los 128 caracteres."));

        RuleFor(x => x.DisplayName)
            .NotEmpty()
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DisplayNameRequired", "El nombre de usuario es obligatorio."))
            .Must(name => name.Trim().Length <= 150)
            .When(x => !string.IsNullOrWhiteSpace(x.DisplayName), ApplyConditionTo.CurrentValidator)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.DisplayNameMaxLength", "El nombre de usuario no puede exceder los 150 caracteres."));
    }

    private static bool IsValidEmail(string email)
    {
        var trimmed = email.Trim();
        return MailAddress.TryCreate(trimmed, out var parsed)
            && string.Equals(parsed.Address, trimmed, StringComparison.OrdinalIgnoreCase)
            && trimmed.Contains('.');
    }
}

/// <summary>
/// Validador localizado para el inicio de sesión convencional (<see cref="LoginRequestDto"/>).
/// </summary>
public class LoginRequestValidator : AbstractValidator<LoginRequestDto>
{
    public LoginRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.EmailRequired", "El correo electrónico es obligatorio."))
            .MaximumLength(256)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.EmailMaxLength", "El correo electrónico no puede exceder los 256 caracteres."));

        RuleFor(x => x.Password)
            .NotEmpty()
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PasswordRequired", "La contraseña es obligatoria."))
            .MaximumLength(128)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PasswordMaxLength", "La contraseña no puede exceder los 128 caracteres."));
    }
}

/// <summary>
/// Validador localizado para autenticación o vinculación con Google (<see cref="GoogleLoginRequestDto"/>).
/// </summary>
public class GoogleLoginRequestValidator : AbstractValidator<GoogleLoginRequestDto>
{
    public GoogleLoginRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.IdToken)
            .NotEmpty()
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.GoogleTokenRequired", "El token de Google es obligatorio."))
            .MaximumLength(4096)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.GoogleTokenMaxLength", "El token de Google excede la longitud máxima permitida."));
    }
}

/// <summary>
/// Validador localizado para configurar o actualizar contraseña (<see cref="SetPasswordRequestDto"/>).
/// </summary>
public class SetPasswordRequestValidator : AbstractValidator<SetPasswordRequestDto>
{
    public SetPasswordRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PasswordMinLength", "La contraseña debe tener al menos 6 caracteres."))
            .MinimumLength(6)
            .When(x => !string.IsNullOrEmpty(x.NewPassword), ApplyConditionTo.CurrentValidator)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PasswordMinLength", "La contraseña debe tener al menos 6 caracteres."))
            .MaximumLength(128)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PasswordMaxLength", "La contraseña no puede exceder los 128 caracteres."));

        RuleFor(x => x.CurrentPassword)
            .MaximumLength(128)
            .When(x => !string.IsNullOrEmpty(x.CurrentPassword))
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.PasswordMaxLength", "La contraseña no puede exceder los 128 caracteres."));
    }
}

/// <summary>
/// Validador localizado para la actualización del perfil global del usuario (<see cref="UpdateUserProfileRequestDto"/>).
/// </summary>
public class UpdateUserProfileRequestValidator : AbstractValidator<UpdateUserProfileRequestDto>
{
    public UpdateUserProfileRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.GlobalNickname)
            .Must(nick => nick!.Trim().Length <= 100)
            .When(x => !string.IsNullOrWhiteSpace(x.GlobalNickname))
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.GlobalNicknameMaxLength", "El apodo global no puede exceder los 100 caracteres."));
    }
}

/// <summary>
/// Validador localizado para unirse a una Party mediante token de invitación (<see cref="JoinPartyRequestDto"/>).
/// </summary>
public class JoinPartyRequestValidator : AbstractValidator<JoinPartyRequestDto>
{
    public JoinPartyRequestValidator(IStringLocalizer<SharedResource>? localizer = null)
    {
        RuleFor(x => x.InGameName)
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.InGameNameRequired", "El nombre dentro de la partida (InGameName) es obligatorio."))
            .Must(name => name.Trim().Length <= 150)
            .When(x => !string.IsNullOrWhiteSpace(x.InGameName), ApplyConditionTo.CurrentValidator)
            .WithMessage(_ => ValidatorLocalizer.Localize(localizer, "Validation.InGameNameMaxLength", "El nombre dentro de la partida no puede exceder los 150 caracteres."));
    }
}
