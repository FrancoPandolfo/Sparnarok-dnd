using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Constants;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Gestiona el ciclo de vida de los Personal Access Tokens (PAT) con scopes granulares
/// para el Servidor MCP de Sparnarok (ADR-0022).
/// Por seguridad, las operaciones de listado, creación y revocación requieren una sesión JWT interactiva
/// (no pueden invocarse usando otro PAT).
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/tokens")]
[Produces("application/json")]
public class ApiTokensController : ControllerBase
{
    private readonly IApiTokenRepository _tokenRepository;
    private readonly IApiTokenService _tokenService;
    private readonly IValidator<CreateApiTokenRequestDto> _createValidator;
    private readonly IStringLocalizer<SharedResource>? _localizer;
    private readonly IMcpAccessWhitelistService? _whitelistService;

    public ApiTokensController(
        IApiTokenRepository tokenRepository,
        IApiTokenService tokenService,
        IValidator<CreateApiTokenRequestDto> createValidator,
        IStringLocalizer<SharedResource>? localizer = null,
        IMcpAccessWhitelistService? whitelistService = null)
    {
        _tokenRepository = tokenRepository;
        _tokenService = tokenService;
        _createValidator = createValidator;
        _localizer = localizer;
        _whitelistService = whitelistService;
    }

    private ObjectResult? EnsureWhitelistedOrForbidden()
    {
        if (_whitelistService is null)
        {
            return null;
        }

        var email = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
            ?? User.FindFirst("email")?.Value;
        var isAdmin = User.IsInRole("Admin");

        if (_whitelistService.IsAllowed(email, isAdmin))
        {
            return null;
        }

        return this.ForbiddenProblem(
            _localizer,
            "Mcp.AccessNotWhitelistedDetail",
            "El acceso al Servidor MCP y Personal Access Tokens está restringido por whitelist. Solicita autorización al administrador.");
    }

    /// <summary>
    /// Retorna el catálogo oficial de scopes MCP indicando cuáles requieren rol Admin y si el usuario actual es elegible.
    /// </summary>
    [HttpGet("scopes")]
    [ProducesResponseType(typeof(IReadOnlyList<McpScopeCatalogItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public ActionResult<IReadOnlyList<McpScopeCatalogItemDto>> GetAvailableScopes()
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var forbidden = EnsureWhitelistedOrForbidden();
        if (forbidden is not null) return forbidden;

        var isAdmin = User.IsInRole("Admin");
        var catalog = McpScopes.OrderedAll
            .Select(scope =>
            {
                var requiresAdmin = McpScopes.RequiresAdmin(scope);
                return new McpScopeCatalogItemDto(scope, requiresAdmin, !requiresAdmin || isAdmin);
            })
            .ToList();

        return Ok(catalog);
    }

    /// <summary>
    /// Lista todos los Personal Access Tokens del usuario autenticado (metadatos seguros sin secretos).
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ApiTokenSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ApiTokenSummaryDto>>> GetMyTokens(CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        if (User.IsApiTokenAuth())
        {
            return this.ForbiddenProblem(
                _localizer,
                "ApiTokens.JwtSessionRequiredDetail",
                "La gestión de Personal Access Tokens requiere una sesión interactiva (JWT) y no puede ejecutarse desde otro API Token.");
        }

        var forbidden = EnsureWhitelistedOrForbidden();
        if (forbidden is not null) return forbidden;

        var tokens = await _tokenRepository.GetByUserIdAsync(userId.Value, ct);
        var now = DateTime.UtcNow;
        var result = tokens.Select(t => ApiTokenSummaryDto.FromEntity(t, now)).ToList();
        return Ok(result);
    }

    /// <summary>
    /// Emite un nuevo Personal Access Token con los scopes solicitados y devuelve el secreto en texto plano por única vez.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(CreateApiTokenResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CreateApiTokenResponseDto>> CreateToken(
        [FromBody] CreateApiTokenRequestDto request,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        if (User.IsApiTokenAuth())
        {
            return this.ForbiddenProblem(
                _localizer,
                "ApiTokens.JwtSessionRequiredDetail",
                "La gestión de Personal Access Tokens requiere una sesión interactiva (JWT) y no puede ejecutarse desde otro API Token.");
        }

        var forbidden = EnsureWhitelistedOrForbidden();
        if (forbidden is not null) return forbidden;

        var validation = await _createValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }
            return ValidationProblem(ModelState);
        }

        var normalizedScopes = McpScopes.NormalizeScopes(request.Scopes);
        if (normalizedScopes.Any(McpScopes.RequiresAdmin) && !User.IsInRole("Admin"))
        {
            return this.ForbiddenProblem(
                _localizer,
                "ApiTokens.AdminScopeForbiddenDetail",
                "El scope administrativo 'catalog:admin' solo puede ser otorgado por usuarios con rol Administrador.");
        }

        var activeCount = await _tokenRepository.CountActiveByUserIdAsync(userId.Value, DateTime.UtcNow, ct);
        if (activeCount >= IApiTokenService.MaxActiveTokensPerUser)
        {
            return this.BadRequestProblem(
                _localizer,
                "ApiTokens.MaxTokensReachedTitle",
                "Límite de tokens activos alcanzado",
                "ApiTokens.MaxTokensReachedDetail",
                "Alcanzaste el límite máximo de {0} Personal Access Tokens activos. Revoca uno existente antes de crear otro.",
                IApiTokenService.MaxActiveTokensPerUser);
        }

        var created = await _tokenService.CreateTokenAsync(
            userId.Value,
            request with { Scopes = normalizedScopes },
            ct);

        var response = new CreateApiTokenResponseDto(
            ApiTokenSummaryDto.FromEntity(created.Token),
            created.PlainTextToken);

        return CreatedAtAction(nameof(GetMyTokens), new { id = created.Token.Id }, response);
    }

    /// <summary>
    /// Revoca de forma permanente e inmediata un Personal Access Token perteneciente al usuario autenticado.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeToken(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        if (User.IsApiTokenAuth())
        {
            return this.ForbiddenProblem(
                _localizer,
                "ApiTokens.JwtSessionRequiredDetail",
                "La gestión de Personal Access Tokens requiere una sesión interactiva (JWT) y no puede ejecutarse desde otro API Token.");
        }

        var token = await _tokenRepository.GetByIdAndUserIdAsync(id, userId.Value, ct);
        if (token is null)
        {
            return this.NotFoundProblem(
                _localizer,
                "ApiTokens.NotFoundTitle",
                "Token no encontrado",
                "ApiTokens.NotFoundDetail",
                "No se encontró el Personal Access Token con ID '{0}'.",
                id);
        }

        if (!token.RevokedAtUtc.HasValue)
        {
            token.Revoke(DateTime.UtcNow);
            await _tokenRepository.SaveChangesAsync(ct);
        }

        return NoContent();
    }
}
