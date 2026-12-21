using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Application.Interfaces;

/// <summary>
/// Contrato para la generación y firma de tokens JWT propios de la API.
/// </summary>
public interface IJwtTokenService
{
    /// <summary>
    /// Genera un token JWT firmado criptográficamente para el usuario especificado.
    /// </summary>
    /// <param name="user">Entidad de usuario autenticada.</param>
    /// <returns>Cadena en formato JWT compacta (header.payload.signature).</returns>
    string GenerateToken(ApplicationUser user);

    /// <summary>
    /// Determina en tiempo real si el correo electrónico especificado pertenece a la lista de administradores configurados.
    /// </summary>
    /// <param name="email">Correo electrónico del usuario.</param>
    /// <returns><c>true</c> si posee privilegios de administrador; en caso contrario, <c>false</c>.</returns>
    bool IsAdminEmail(string? email);
}
