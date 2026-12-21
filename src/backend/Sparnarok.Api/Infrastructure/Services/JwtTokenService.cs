using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Infrastructure.Services;

/// <summary>
/// Implementación de <see cref="IJwtTokenService"/> para la emisión de tokens JWT simétricos.
/// </summary>
public class JwtTokenService : IJwtTokenService
{
    private readonly IConfiguration _configuration;
    private readonly byte[] _keyBytes;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _expiryDays;
    private readonly HashSet<string> _adminEmails;

    /// <summary>
    /// Longitud mínima obligatoria en bytes para claves simétricas HMAC-SHA256 (256 bits).
    /// </summary>
    public const int MinimumKeyLengthBytes = 32;

    /// <summary>
    /// Clave predeterminada de desarrollo seguro para entornos locales sin archivo de configuración.
    /// </summary>
    public const string DefaultDevKey = "Sparnarok_Super_Secret_Key_For_Jwt_Token_Signing_2026_Minimum_256_Bits!";
    public const string DefaultIssuer = "SparnarokApi";
    public const string DefaultAudience = "SparnarokWeb";

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="JwtTokenService"/>.
    /// </summary>
    public JwtTokenService(IConfiguration configuration)
    {
        _configuration = configuration;

        var configuredKey = _configuration["Authentication:Jwt:Key"];
        var keyString = string.IsNullOrWhiteSpace(configuredKey) ? DefaultDevKey : configuredKey;
        _keyBytes = Encoding.UTF8.GetBytes(keyString);
        if (_keyBytes.Length < MinimumKeyLengthBytes)
        {
            throw new InvalidOperationException(
                $"La clave JWT (Authentication:Jwt:Key) debe tener al menos {MinimumKeyLengthBytes} bytes (256 bits).");
        }

        _issuer = _configuration["Authentication:Jwt:Issuer"] ?? DefaultIssuer;
        _audience = _configuration["Authentication:Jwt:Audience"] ?? DefaultAudience;

        if (!int.TryParse(_configuration["Authentication:Jwt:ExpiryDays"], out _expiryDays))
        {
            _expiryDays = 7;
        }

        _adminEmails = ParseAdminEmails(_configuration);
    }

    private static HashSet<string> ParseAdminEmails(IConfiguration configuration)
    {
        var admins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var rawList = configuration["Authentication:AdminEmails"];
        if (!string.IsNullOrWhiteSpace(rawList))
        {
            foreach (var email in rawList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                admins.Add(email);
            }
        }

        var arraySection = configuration.GetSection("Authentication:AdminEmails").Get<string[]>();
        if (arraySection is { Length: > 0 })
        {
            foreach (var email in arraySection)
            {
                if (!string.IsNullOrWhiteSpace(email))
                {
                    admins.Add(email.Trim());
                }
            }
        }

        return admins;
    }

    /// <inheritdoc />
    public string GenerateToken(ApplicationUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var tokenHandler = new JwtSecurityTokenHandler();
        var key = new SymmetricSecurityKey(_keyBytes);
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256Signature);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.DisplayName),
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (IsAdminEmail(user.Email))
        {
            claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        }

        if (!string.IsNullOrWhiteSpace(user.AvatarUrl))
        {
            claims.Add(new Claim("picture", user.AvatarUrl));
        }

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddDays(_expiryDays),
            Issuer = _issuer,
            Audience = _audience,
            SigningCredentials = credentials
        };

        var token = tokenHandler.CreateToken(tokenDescriptor);
        return tokenHandler.WriteToken(token);
    }

    /// <inheritdoc />
    public bool IsAdminEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && _adminEmails.Contains(email.Trim());
}
