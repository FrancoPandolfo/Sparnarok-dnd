using System.Globalization;
using Microsoft.Extensions.Localization;

namespace Sparnarok.Api.Application.Validators;

/// <summary>
/// Helper interno para resolver mensajes localizados en validadores FluentValidation
/// de forma perezosa en tiempo de validación (respetando la cultura actual de cada solicitud).
/// </summary>
internal static class ValidatorLocalizer
{
    public static string Localize(
        IStringLocalizer<SharedResource>? localizer,
        string key,
        string fallback,
        params object[] args)
    {
        if (localizer is not null)
        {
            var localized = args.Length > 0 ? localizer[key, args] : localizer[key];
            if (!localized.ResourceNotFound && !string.IsNullOrWhiteSpace(localized.Value))
            {
                return localized.Value;
            }
        }

        return args.Length > 0
            ? string.Format(CultureInfo.CurrentCulture, fallback, args)
            : fallback;
    }
}
