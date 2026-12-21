using Microsoft.Extensions.Configuration;
using Sparnarok.Api.Application.Interfaces;

namespace Sparnarok.Api.Infrastructure.Services;

/// <summary>
/// Implementación basada en configuración (<c>Mcp:AllowedEmails</c> y <c>Mcp:RequireWhitelist</c>)
/// para controlar qué cuentas pueden generar y utilizar Personal Access Tokens (PAT) en MCP y REST.
/// </summary>
public sealed class McpAccessWhitelistService : IMcpAccessWhitelistService
{
    private readonly HashSet<string> _allowedEmails;
    private readonly bool _requireWhitelist;

    public McpAccessWhitelistService(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var rawEmails = configuration["Mcp:AllowedEmails"];
        _allowedEmails = ParseEmails(rawEmails);
        _requireWhitelist = configuration.GetValue<bool>("Mcp:RequireWhitelist", false);
    }

    /// <inheritdoc />
    public bool IsWhitelistActive => _requireWhitelist || _allowedEmails.Count > 0;

    /// <inheritdoc />
    public bool IsAllowed(string? email, bool isAdmin)
    {
        if (isAdmin)
        {
            return true;
        }

        if (!IsWhitelistActive)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(email) && _allowedEmails.Contains(email.Trim());
    }

    private static HashSet<string> ParseEmails(string? raw)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return set;
        }

        var parts = raw.Split(new[] { ',', ';', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            if (!string.IsNullOrWhiteSpace(part))
            {
                set.Add(part);
            }
        }

        return set;
    }
}
