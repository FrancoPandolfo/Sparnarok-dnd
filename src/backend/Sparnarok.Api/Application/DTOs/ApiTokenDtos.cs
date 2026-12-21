using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Application.DTOs;

/// <summary>
/// Solicitud para crear un nuevo Personal Access Token (PAT) con scopes granulares.
/// </summary>
/// <param name="Name">Nombre descriptivo del token (ej. "Antigravity Laptop").</param>
/// <param name="Scopes">Lista de scopes MCP solicitados.</param>
/// <param name="ExpiresInDays">Días hasta expiración opcional (1 a 365; nulo = sin expiración automática).</param>
public record CreateApiTokenRequestDto(
    string Name,
    IReadOnlyList<string> Scopes,
    int? ExpiresInDays = null);

/// <summary>
/// Resumen seguro de un Personal Access Token persistido (nunca incluye el secreto ni su hash).
/// </summary>
public record ApiTokenSummaryDto(
    Guid Id,
    string Name,
    string TokenPrefix,
    IReadOnlyList<string> Scopes,
    DateTime CreatedAtUtc,
    DateTime? ExpiresAtUtc,
    DateTime? LastUsedAtUtc,
    DateTime? RevokedAtUtc,
    bool IsActive)
{
    /// <summary>Proyecta una entidad <see cref="UserApiToken"/> hacia su DTO de resumen seguro.</summary>
    public static ApiTokenSummaryDto FromEntity(UserApiToken token, DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        return new ApiTokenSummaryDto(
            token.Id,
            token.Name,
            token.TokenPrefix,
            token.GetScopeList(),
            token.CreatedAtUtc,
            token.ExpiresAtUtc,
            token.LastUsedAtUtc,
            token.RevokedAtUtc,
            token.IsActive(now));
    }
}

/// <summary>
/// Respuesta emitida exclusivamente al crear un nuevo Personal Access Token.
/// El campo <see cref="PlainTextToken"/> solo se expone una única vez.
/// </summary>
public record CreateApiTokenResponseDto(
    ApiTokenSummaryDto Token,
    string PlainTextToken);

/// <summary>
/// Descriptor de un scope MCP disponible para presentar en la interfaz de usuario o clientes.
/// </summary>
public record McpScopeCatalogItemDto(
    string Scope,
    bool RequiresAdmin,
    bool Eligible);
