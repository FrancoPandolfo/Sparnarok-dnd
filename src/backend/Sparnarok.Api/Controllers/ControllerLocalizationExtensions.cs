using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Npgsql;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Extensiones internas para construir respuestas RFC 7807 (<see cref="ProblemDetails"/>)
/// consistentes y localizadas en todos los controladores de la API.
/// </summary>
internal static class ControllerLocalizationExtensions
{
    public static string Localize(
        this IStringLocalizer<SharedResource>? localizer,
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

    public static UnauthorizedObjectResult UnauthorizedProblem(
        this ControllerBase controller,
        IStringLocalizer<SharedResource>? localizer)
    {
        return controller.Unauthorized(new ProblemDetails
        {
            Title = localizer.Localize("Errors.UnauthorizedTitle", "No autorizado"),
            Detail = localizer.Localize("Errors.UnauthorizedDetail", "No se pudo identificar al usuario en el token de autorización."),
            Status = StatusCodes.Status401Unauthorized
        });
    }

    public static ObjectResult ForbiddenProblem(
        this ControllerBase controller,
        IStringLocalizer<SharedResource>? localizer,
        string detailKey,
        string detailFallback,
        params object[] args)
    {
        return controller.StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
        {
            Title = localizer.Localize("AccessDeniedTitle", "Acceso denegado"),
            Detail = localizer.Localize(detailKey, detailFallback, args),
            Status = StatusCodes.Status403Forbidden
        });
    }

    public static NotFoundObjectResult NotFoundProblem(
        this ControllerBase controller,
        IStringLocalizer<SharedResource>? localizer,
        string titleKey,
        string titleFallback,
        string detailKey,
        string detailFallback,
        params object[] args)
    {
        return controller.NotFound(new ProblemDetails
        {
            Title = localizer.Localize(titleKey, titleFallback),
            Detail = localizer.Localize(detailKey, detailFallback, args),
            Status = StatusCodes.Status404NotFound
        });
    }

    public static BadRequestObjectResult BadRequestProblem(
        this ControllerBase controller,
        IStringLocalizer<SharedResource>? localizer,
        string titleKey,
        string titleFallback,
        string detailKey,
        string detailFallback,
        params object[] args)
    {
        return controller.BadRequest(new ProblemDetails
        {
            Title = localizer.Localize(titleKey, titleFallback),
            Detail = localizer.Localize(detailKey, detailFallback, args),
            Status = StatusCodes.Status400BadRequest
        });
    }

    public static ConflictObjectResult ConflictProblem(
        this ControllerBase controller,
        IStringLocalizer<SharedResource>? localizer,
        string titleKey,
        string titleFallback,
        string detailKey,
        string detailFallback,
        params object[] args)
    {
        return controller.Conflict(new ProblemDetails
        {
            Title = localizer.Localize(titleKey, titleFallback),
            Detail = localizer.Localize(detailKey, detailFallback, args),
            Status = StatusCodes.Status409Conflict
        });
    }

    public static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        var inner = ex.InnerException;
        while (inner is not null)
        {
            if (inner is PostgresException pgEx && pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return true;
            }

            if (inner.GetType().Name == "SqliteException" &&
                inner.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            inner = inner.InnerException;
        }

        return false;
    }
}
