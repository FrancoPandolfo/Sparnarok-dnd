using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Application.Validators;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Endpoints de autenticación federada (Google OAuth2), autenticación convencional (Email/Contraseña)
/// y vinculación bidireccional de identidades.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class AuthController : ControllerBase
{
    private readonly IGoogleAuthService _googleAuthService;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IPasswordHasher<ApplicationUser> _passwordHasher;
    private readonly SparnarokDbContext _context;
    private readonly ILogger<AuthController> _logger;
    private readonly IStringLocalizer<SharedResource>? _localizer;
    private readonly IValidator<RegisterRequestDto> _registerValidator;
    private readonly IValidator<LoginRequestDto> _loginValidator;
    private readonly IValidator<GoogleLoginRequestDto> _googleLoginValidator;
    private readonly IValidator<SetPasswordRequestDto> _setPasswordValidator;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="AuthController"/>.
    /// </summary>
    public AuthController(
        IGoogleAuthService googleAuthService,
        IJwtTokenService jwtTokenService,
        IPasswordHasher<ApplicationUser> passwordHasher,
        SparnarokDbContext context,
        ILogger<AuthController> logger,
        IStringLocalizer<SharedResource>? localizer = null,
        IValidator<RegisterRequestDto>? registerValidator = null,
        IValidator<LoginRequestDto>? loginValidator = null,
        IValidator<GoogleLoginRequestDto>? googleLoginValidator = null,
        IValidator<SetPasswordRequestDto>? setPasswordValidator = null)
    {
        _googleAuthService = googleAuthService;
        _jwtTokenService = jwtTokenService;
        _passwordHasher = passwordHasher;
        _context = context;
        _logger = logger;
        _localizer = localizer;
        _registerValidator = registerValidator ?? new RegisterRequestValidator(localizer);
        _loginValidator = loginValidator ?? new LoginRequestValidator(localizer);
        _googleLoginValidator = googleLoginValidator ?? new GoogleLoginRequestValidator(localizer);
        _setPasswordValidator = setPasswordValidator ?? new SetPasswordRequestValidator(localizer);
    }

    /// <summary>
    /// Registra una cuenta nueva mediante Email y Contraseña convencional.
    /// Si la cuenta ya existía vía Google sin contraseña, vincula la contraseña a la cuenta existente.
    /// </summary>
    [HttpPost("register")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponseDto>> Register(
        [FromBody] RegisterRequestDto? request,
        CancellationToken ct)
    {
        if (request is null)
        {
            return this.BadRequestProblem(
                _localizer,
                "Errors.BadRequestTitle", "Solicitud inválida",
                "Errors.BadRequestDetail", "Los parámetros enviados no son válidos.");
        }

        var validationResult = await _registerValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var existingUser = await _context.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        if (existingUser != null)
        {
            var detailKey = existingUser.HasPassword
                ? "Auth.EmailAlreadyRegisteredPasswordDetail"
                : "Auth.EmailAlreadyRegisteredGoogleDetail";
            var detailFallback = existingUser.HasPassword
                ? "Ya existe una cuenta con este correo y una contraseña configurada. Inicia sesión directamente."
                : "Ya existe una cuenta vinculada a Google con este correo. Inicia sesión con Google y configura una contraseña desde tu perfil.";

            return this.ConflictProblem(
                _localizer,
                "Auth.EmailAlreadyRegisteredTitle", "Correo ya registrado",
                detailKey, detailFallback);
        }

        var dummyUser = ApplicationUser.CreateConventional(normalizedEmail, "placeholder", request.DisplayName.Trim());
        var hash = _passwordHasher.HashPassword(dummyUser, request.Password);
        var user = ApplicationUser.CreateConventional(normalizedEmail, hash, request.DisplayName.Trim());
        await _context.Users.AddAsync(user, ct);
        _logger.LogInformation("Nuevo usuario registrado convencionalmente: {Email}", user.Email);

        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException dbEx) when (ControllerLocalizationExtensions.IsUniqueConstraintViolation(dbEx))
        {
            return this.ConflictProblem(
                _localizer,
                "Auth.EmailAlreadyRegisteredTitle", "Correo ya registrado",
                "Auth.EmailAlreadyRegisteredGenericDetail", "Ya existe una cuenta registrada con este correo electrónico.");
        }

        var token = _jwtTokenService.GenerateToken(user);

        return Ok(new AuthResponseDto(
            token,
            user.Id,
            user.Email,
            user.DisplayName,
            user.AvatarUrl,
            user.HasPassword,
            user.HasGoogleLinked));
    }

    /// <summary>
    /// Inicia sesión convencionalmente mediante Email y Contraseña.
    /// </summary>
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponseDto>> Login(
        [FromBody] LoginRequestDto? request,
        CancellationToken ct)
    {
        if (request is null)
        {
            return this.BadRequestProblem(
                _localizer,
                "Errors.BadRequestTitle", "Solicitud inválida",
                "Errors.BadRequestDetail", "Los parámetros enviados no son válidos.");
        }

        var validationResult = await _loginValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        if (user == null)
        {
            return Unauthorized(new ProblemDetails
            {
                Title = _localizer.Localize("Auth.InvalidCredentialsTitle", "Credenciales incorrectas"),
                Detail = _localizer.Localize("Auth.InvalidCredentialsDetail", "El correo electrónico o la contraseña ingresados no coinciden con ningún registro."),
                Status = StatusCodes.Status401Unauthorized
            });
        }

        if (!user.HasPassword)
        {
            return Unauthorized(new ProblemDetails
            {
                Title = _localizer.Localize("Auth.GoogleAccountOnlyTitle", "Cuenta registrada con Google"),
                Detail = _localizer.Localize("Auth.GoogleAccountOnlyDetail", "Esta cuenta fue creada originalmente mediante Google. Por favor, pulsa 'Continuar con Google' para iniciar sesión o vincular una contraseña."),
                Status = StatusCodes.Status401Unauthorized
            });
        }

        var verificationResult = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash!, request.Password);
        if (verificationResult == PasswordVerificationResult.Failed)
        {
            return Unauthorized(new ProblemDetails
            {
                Title = _localizer.Localize("Auth.InvalidCredentialsTitle", "Credenciales incorrectas"),
                Detail = _localizer.Localize("Auth.InvalidCredentialsDetail", "El correo electrónico o la contraseña ingresados no coinciden con ningún registro."),
                Status = StatusCodes.Status401Unauthorized
            });
        }

        if (verificationResult == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.SetPassword(_passwordHasher.HashPassword(user, request.Password));
        }

        user.RecordLogin();
        await _context.SaveChangesAsync(ct);

        var authHeader = Request?.Headers.Authorization.ToString() ?? string.Empty;
        var currentToken = authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authHeader["Bearer ".Length..].Trim()
            : string.Empty;

        return Ok(new AuthResponseDto(
            currentToken,
            user.Id,
            user.Email,
            user.DisplayName,
            user.AvatarUrl,
            user.HasPassword,
            user.HasGoogleLinked,
            user.GlobalNickname));
    }

    /// <summary>
    /// Autentica o registra un usuario mediante un token de identidad emitido por Google OAuth2.
    /// Si ya existía un usuario registrado convencionalmente con el mismo correo, vincula automáticamente su cuenta de Google.
    /// </summary>
    [HttpPost("google")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponseDto>> LoginWithGoogle(
        [FromBody] GoogleLoginRequestDto? request,
        CancellationToken ct)
    {
        if (request is null)
        {
            return this.BadRequestProblem(
                _localizer,
                "Errors.BadRequestTitle", "Solicitud inválida",
                "Errors.BadRequestDetail", "Los parámetros enviados no son válidos.");
        }

        var validationResult = await _googleLoginValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var googlePayload = await _googleAuthService.ValidateGoogleTokenAsync(request.IdToken, ct);
        if (googlePayload is null)
        {
            _logger.LogWarning("Intento de login con token de Google inválido.");
            return Unauthorized(new ProblemDetails
            {
                Title = _localizer.Localize("Auth.GoogleAuthInvalidTitle", "Autenticación de Google inválida"),
                Detail = _localizer.Localize("Auth.GoogleAuthInvalidDetail", "El token provisto no pudo ser validado con los servidores de Google o ha expirado."),
                Status = StatusCodes.Status401Unauthorized
            });
        }

        if (!googlePayload.EmailVerified)
        {
            _logger.LogWarning("Intento de login con correo de Google no verificado: {Email}", googlePayload.Email);
            return Unauthorized(new ProblemDetails
            {
                Title = _localizer.Localize("GoogleEmailNotVerifiedTitle", "Correo de Google no verificado"),
                Detail = _localizer.Localize("GoogleEmailNotVerifiedDetail", "Tu cuenta de Google debe tener el correo electrónico verificado para iniciar sesión o vincularse."),
                Status = StatusCodes.Status401Unauthorized
            });
        }

        var normalizedEmail = googlePayload.Email.Trim().ToLowerInvariant();

        var user = await _context.Users.FirstOrDefaultAsync(
            u => u.GoogleSubjectId == googlePayload.Subject || u.Email == normalizedEmail,
            ct);

        if (user is null)
        {
            user = ApplicationUser.CreateFromGoogle(
                googlePayload.Subject,
                googlePayload.Email,
                googlePayload.Name,
                googlePayload.Picture);

            await _context.Users.AddAsync(user, ct);
            _logger.LogInformation("Nuevo usuario registrado vía Google: {Email}", user.Email);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(user.GoogleSubjectId))
            {
                user.LinkGoogle(googlePayload.Subject, googlePayload.Picture);
                _logger.LogInformation("Cuenta de Google vinculada automáticamente a usuario existente: {Email}", user.Email);
            }
            else
            {
                user.UpdateFromGoogle(googlePayload.Name, googlePayload.Picture, googlePayload.Subject);
                _logger.LogInformation("Sesión renovada para usuario existente: {Email}", user.Email);
            }
        }

        await _context.SaveChangesAsync(ct);

        var token = _jwtTokenService.GenerateToken(user);

        return Ok(new AuthResponseDto(
            token,
            user.Id,
            user.Email,
            user.DisplayName,
            user.AvatarUrl,
            user.HasPassword,
            user.HasGoogleLinked));
    }

    /// <summary>
    /// Permite al usuario autenticado configurar o actualizar una contraseña convencional.
    /// </summary>
    [Authorize]
    [HttpPost("set-password")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AuthResponseDto>> SetPassword(
        [FromBody] SetPasswordRequestDto? request,
        CancellationToken ct)
    {
        if (request is null)
        {
            return this.BadRequestProblem(
                _localizer,
                "Errors.BadRequestTitle", "Solicitud inválida",
                "Errors.BadRequestDetail", "Los parámetros enviados no son válidos.");
        }

        var validationResult = await _setPasswordValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId.Value, ct);
        if (user is null)
        {
            return this.NotFoundProblem(
                _localizer,
                "UserNotFoundTitle", "Usuario no encontrado",
                "Auth.UserNotFoundDetail", "No se encontró el registro de usuario asociado al token actual.");
        }

        if (user.HasPassword)
        {
            if (string.IsNullOrWhiteSpace(request.CurrentPassword))
            {
                ModelState.AddModelError(
                    nameof(request.CurrentPassword),
                    _localizer.Localize("CurrentPasswordRequired", "Debe ingresar su contraseña actual para cambiarla."));
                return ValidationProblem(ModelState);
            }

            var currentVerification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash!, request.CurrentPassword);
            if (currentVerification == PasswordVerificationResult.Failed)
            {
                return Unauthorized(new ProblemDetails
                {
                    Title = _localizer.Localize("CurrentPasswordInvalidTitle", "Contraseña actual incorrecta"),
                    Detail = _localizer.Localize("CurrentPasswordInvalidDetail", "La contraseña actual ingresada no es válida."),
                    Status = StatusCodes.Status401Unauthorized
                });
            }
        }

        var hash = _passwordHasher.HashPassword(user, request.NewPassword);
        user.SetPassword(hash);
        await _context.SaveChangesAsync(ct);

        _logger.LogInformation("Contraseña configurada exitosamente para el usuario: {Email}", user.Email);

        var authHeader = Request?.Headers.Authorization.ToString() ?? string.Empty;
        var currentToken = authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authHeader["Bearer ".Length..].Trim()
            : string.Empty;

        return Ok(new AuthResponseDto(
            currentToken,
            user.Id,
            user.Email,
            user.DisplayName,
            user.AvatarUrl,
            user.HasPassword,
            user.HasGoogleLinked,
            user.GlobalNickname));
    }

    /// <summary>
    /// Vincula explícitamente una cuenta de Google al usuario autenticado actualmente.
    /// </summary>
    [Authorize]
    [HttpPost("link-google")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponseDto>> LinkGoogle(
        [FromBody] GoogleLoginRequestDto? request,
        CancellationToken ct)
    {
        if (request is null)
        {
            return this.BadRequestProblem(
                _localizer,
                "Errors.BadRequestTitle", "Solicitud inválida",
                "Errors.BadRequestDetail", "Los parámetros enviados no son válidos.");
        }

        var validationResult = await _googleLoginValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId.Value, ct);
        if (user is null)
        {
            return this.NotFoundProblem(
                _localizer,
                "UserNotFoundTitle", "Usuario no encontrado",
                "Auth.UserNotFoundDetail", "No se encontró el registro de usuario asociado al token actual.");
        }

        var googlePayload = await _googleAuthService.ValidateGoogleTokenAsync(request.IdToken, ct);
        if (googlePayload is null)
        {
            return Unauthorized(new ProblemDetails
            {
                Title = _localizer.Localize("Auth.GoogleAuthInvalidTitle", "Autenticación de Google inválida"),
                Detail = _localizer.Localize("Auth.GoogleAuthInvalidDetail", "El token provisto no pudo ser validado con los servidores de Google o ha expirado."),
                Status = StatusCodes.Status401Unauthorized
            });
        }

        if (!googlePayload.EmailVerified)
        {
            _logger.LogWarning("Intento de vinculación con correo de Google no verificado: {Email}", googlePayload.Email);
            return Unauthorized(new ProblemDetails
            {
                Title = _localizer.Localize("GoogleEmailNotVerifiedTitle", "Correo de Google no verificado"),
                Detail = _localizer.Localize("GoogleEmailNotVerifiedDetail", "Tu cuenta de Google debe tener el correo electrónico verificado para iniciar sesión o vincularse."),
                Status = StatusCodes.Status401Unauthorized
            });
        }

        var otherUserWithGoogle = await _context.Users.FirstOrDefaultAsync(
            u => u.GoogleSubjectId == googlePayload.Subject && u.Id != user.Id,
            ct);

        if (otherUserWithGoogle != null)
        {
            return this.ConflictProblem(
                _localizer,
                "Auth.GoogleAlreadyLinkedTitle", "Cuenta de Google ya vinculada",
                "Auth.GoogleAlreadyLinkedDetail", "Esta cuenta de Google ya se encuentra asociada a otro perfil de Sparnarok.");
        }

        user.LinkGoogle(googlePayload.Subject, googlePayload.Picture);
        await _context.SaveChangesAsync(ct);

        var authHeader = Request?.Headers.Authorization.ToString() ?? string.Empty;
        var currentToken = authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authHeader["Bearer ".Length..].Trim()
            : string.Empty;

        return Ok(new AuthResponseDto(
            currentToken,
            user.Id,
            user.Email,
            user.DisplayName,
            user.AvatarUrl,
            user.HasPassword,
            user.HasGoogleLinked,
            user.GlobalNickname));
    }

    /// <summary>
    /// Obtiene el perfil del usuario autenticado actualmente según su token JWT.
    /// </summary>
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AuthResponseDto>> GetCurrentUser(CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId.Value, ct);
        if (user is null)
        {
            return this.NotFoundProblem(
                _localizer,
                "UserNotFoundTitle", "Usuario no encontrado",
                "Auth.UserNotFoundDetail", "No se encontró el registro de usuario asociado al token actual.");
        }

        var authHeader = Request?.Headers.Authorization.ToString() ?? string.Empty;
        var currentToken = authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authHeader["Bearer ".Length..].Trim()
            : string.Empty;

        return Ok(new AuthResponseDto(
            currentToken,
            user.Id,
            user.Email,
            user.DisplayName,
            user.AvatarUrl,
            user.HasPassword,
            user.HasGoogleLinked,
            user.GlobalNickname));
    }
}
