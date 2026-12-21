using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Validators;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Endpoints para la gestión del perfil global e identidad del usuario (Fase 3.7).
/// </summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
[Produces("application/json")]
public class UsersController : ControllerBase
{
    private readonly SparnarokDbContext _context;
    private readonly IStringLocalizer<SharedResource>? _localizer;
    private readonly IValidator<UpdateUserProfileRequestDto> _updateProfileValidator;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="UsersController"/>.
    /// </summary>
    public UsersController(
        SparnarokDbContext context,
        IStringLocalizer<SharedResource>? localizer = null,
        IValidator<UpdateUserProfileRequestDto>? updateProfileValidator = null)
    {
        _context = context;
        _localizer = localizer;
        _updateProfileValidator = updateProfileValidator ?? new UpdateUserProfileRequestValidator(localizer);
    }

    /// <summary>
    /// Obtiene el perfil global del usuario autenticado actualmente.
    /// </summary>
    [HttpGet("profile")]
    [ProducesResponseType(typeof(UserProfileResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserProfileResponseDto>> GetProfile(CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId.Value, ct);
        if (user is null)
        {
            return this.NotFoundProblem(
                _localizer,
                "UserNotFoundTitle", "Usuario no encontrado",
                "UserProfileNotFoundDetail", "No se encontró el registro del usuario autenticado.");
        }

        return Ok(new UserProfileResponseDto(
            user.Id,
            user.Email,
            user.DisplayName,
            user.GlobalNickname,
            user.AvatarUrl,
            user.HasPassword,
            user.HasGoogleLinked
        ));
    }

    /// <summary>
    /// Actualiza el apodo o alias global del usuario en el ecosistema Sparnarok (Fase 3.7).
    /// </summary>
    /// <param name="request">Datos de actualización de perfil.</param>
    /// <param name="ct">Token de cancelación.</param>
    [HttpPut("profile")]
    [ProducesResponseType(typeof(UserProfileResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserProfileResponseDto>> UpdateProfile(
        [FromBody] UpdateUserProfileRequestDto? request,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        if (request is null)
        {
            return this.BadRequestProblem(
                _localizer,
                "Errors.BadRequestTitle", "Solicitud inválida",
                "Errors.BadRequestDetail", "Los parámetros enviados no son válidos.");
        }

        var validationResult = await _updateProfileValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId.Value, ct);
        if (user is null)
        {
            return this.NotFoundProblem(
                _localizer,
                "UserNotFoundTitle", "Usuario no encontrado",
                "UserProfileUpdateNotFoundDetail", "No se encontró el registro del usuario para actualizar su perfil.");
        }

        user.SetGlobalNickname(request.GlobalNickname);
        await _context.SaveChangesAsync(ct);

        return Ok(new UserProfileResponseDto(
            user.Id,
            user.Email,
            user.DisplayName,
            user.GlobalNickname,
            user.AvatarUrl,
            user.HasPassword,
            user.HasGoogleLinked
        ));
    }
}
