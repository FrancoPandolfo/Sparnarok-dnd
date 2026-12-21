namespace Sparnarok.Api.Domain.Constants;

/// <summary>
/// Catálogo canónico de scopes granulares y constantes de claims para Personal Access Tokens (PAT)
/// y herramientas del Servidor MCP de Sparnarok (ADR-0022).
/// </summary>
public static class McpScopes
{
    /// <summary>Prefijo identificable de todos los Personal Access Tokens de Sparnarok.</summary>
    public const string TokenPrefix = "spk_live_";

    /// <summary>Tipo de claim utilizado para inyectar cada scope efectivo en el ClaimsPrincipal.</summary>
    public const string ClaimType = "mcp_scope";

    /// <summary>Tipo de claim con el ID del Personal Access Token utilizado en la solicitud.</summary>
    public const string TokenIdClaimType = "api_token_id";

    /// <summary>Tipo de claim que indica el método de autenticación de la solicitud.</summary>
    public const string AuthMethodClaimType = "auth_method";

    /// <summary>Valor del claim <see cref="AuthMethodClaimType"/> cuando se autenticó mediante PAT.</summary>
    public const string PatAuthMethod = "pat";

    /// <summary>Lectura del bestiario, armas, armaduras, maestrías y baselines de DPR.</summary>
    public const string CodexRead = "codex:read";

    /// <summary>Creación y edición de criaturas propias, acciones, equipamiento y héroes custom.</summary>
    public const string BestiaryWrite = "bestiary:write";

    /// <summary>Operaciones administrativas sobre el catálogo global (bulk upsert de armas, armaduras, bestias globales y sync Open5e). Exclusivo Admin.</summary>
    public const string CatalogAdmin = "catalog:admin";

    /// <summary>Lectura y búsqueda de notas privadas de sesión del usuario autenticado.</summary>
    public const string NotesRead = "notes:read";

    /// <summary>Creación, edición, anexado y eliminación de notas privadas de sesión del usuario autenticado.</summary>
    public const string NotesWrite = "notes:write";

    /// <summary>Lectura de Partys, miembros, encuentros, alijo compartido (Stash), fondos y cola de crafting.</summary>
    public const string PartiesRead = "parties:read";

    /// <summary>Creación/edición de encuentros, agregado de ítems al Stash y actualización de fondos (según rol en la Party).</summary>
    public const string PartiesWrite = "parties:write";

    /// <summary>Ejecución de simulaciones de combate de Montecarlo y evaluación de dificultad.</summary>
    public const string SimulationRun = "simulation:run";

    /// <summary>Conjunto completo de scopes válidos soportados por el sistema.</summary>
    public static readonly IReadOnlyList<string> OrderedAll = new[]
    {
        CodexRead,
        BestiaryWrite,
        CatalogAdmin,
        NotesRead,
        NotesWrite,
        PartiesRead,
        PartiesWrite,
        SimulationRun
    };

    /// <summary>Conjunto rápido de búsqueda de scopes válidos (insensible a mayúsculas).</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(OrderedAll, StringComparer.OrdinalIgnoreCase);

    /// <summary>Scopes que requieren obligatoriamente que el usuario posea el rol Admin.</summary>
    public static readonly IReadOnlySet<string> AdminOnlyScopes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        CatalogAdmin
    };

    /// <summary>Determina si un nombre de scope pertenece al catálogo oficial.</summary>
    public static bool IsValid(string? scope) =>
        !string.IsNullOrWhiteSpace(scope) && All.Contains(scope.Trim());

    /// <summary>Determina si el scope requiere privilegios de administrador.</summary>
    public static bool RequiresAdmin(string? scope) =>
        !string.IsNullOrWhiteSpace(scope) && AdminOnlyScopes.Contains(scope.Trim());

    /// <summary>Normaliza, deduplica y ordena una colección de scopes válidos en formato canónico en minúsculas.</summary>
    public static IReadOnlyList<string> NormalizeScopes(IEnumerable<string> scopes)
    {
        ArgumentNullException.ThrowIfNull(scopes);

        return scopes
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Serializa una lista de scopes en formato delimitado por espacios para persistencia.</summary>
    public static string SerializeScopes(IEnumerable<string> scopes) =>
        string.Join(' ', NormalizeScopes(scopes));

    /// <summary>Deserializa la cadena de scopes persistida en una lista ordenada.</summary>
    public static IReadOnlyList<string> ParseScopes(string? serialized)
    {
        if (string.IsNullOrWhiteSpace(serialized))
        {
            return Array.Empty<string>();
        }

        return serialized
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();
    }
}
