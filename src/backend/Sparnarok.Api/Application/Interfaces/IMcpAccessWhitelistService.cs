namespace Sparnarok.Api.Application.Interfaces;

/// <summary>
/// Evalúa si un usuario está habilitado en la whitelist para generar y utilizar Personal Access Tokens
/// (MCP y API REST programática). Los usuarios con rol Admin siempre tienen acceso.
/// </summary>
public interface IMcpAccessWhitelistService
{
    /// <summary>Indica si la restricción de whitelist está activa en la configuración actual.</summary>
    bool IsWhitelistActive { get; }

    /// <summary>Determina si el usuario con el correo y rol indicados puede acceder al MCP y generar PATs.</summary>
    bool IsAllowed(string? email, bool isAdmin);
}
