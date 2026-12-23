using System.Security.Claims;

namespace Sparnarok.Api.Mcp;

/// <summary>
/// Contexto autenticado del invocador de una herramienta MCP.
/// </summary>
public sealed record McpCallerContext(
    Guid UserId,
    bool IsAdmin,
    string CorrelationId,
    ClaimsPrincipal Principal);

/// <summary>
/// Sobre estructurado de error devuelto en <c>CallToolResult</c> con <c>IsError = true</c> (ADR-0021 / ADR-0022).
/// </summary>
public sealed record McpErrorEnvelope(
    string Code,
    string Message,
    string CorrelationId,
    IDictionary<string, string[]>? ValidationErrors = null);

/// <summary>
/// Excepción controlada lanzada por herramientas MCP para producir errores estructurados sin filtrar detalles internos.
/// </summary>
public sealed class McpToolErrorException : Exception
{
    public string Code { get; }
    public string? CorrelationId { get; }
    public IDictionary<string, string[]>? ValidationErrors { get; }

    public McpToolErrorException(
        string code,
        string message,
        string? correlationId = null,
        IDictionary<string, string[]>? validationErrors = null)
        : base(message)
    {
        Code = code;
        CorrelationId = correlationId;
        ValidationErrors = validationErrors;
    }
}

/// <summary>
/// Resultado estandarizado para operaciones de carga masiva (Bulk Upsert) vía MCP.
/// </summary>
public sealed record McpBulkUpsertResultDto(
    int Processed,
    int Inserted,
    int Updated,
    IReadOnlyList<string> Errors,
    IReadOnlyList<Guid> AffectedIds);

/// <summary>
/// Elemento de entrada para crear o actualizar armas en lote desde herramientas MCP (<c>upsert_weapons</c>).
/// </summary>
public sealed record McpUpsertWeaponItemDto(
    string Name,
    string Damage,
    string DamageType,
    string? Properties = null,
    double Weight = 0,
    string? Cost = null);

/// <summary>
/// Elemento de entrada para crear o actualizar armaduras/escudos en lote desde herramientas MCP (<c>upsert_armors</c>).
/// </summary>
public sealed record McpUpsertArmorItemDto(
    string Name,
    string Category,
    string ArmorClass,
    int? StrengthRequirement = null,
    bool StealthDisadvantage = false,
    double Weight = 0,
    string? Cost = null);

/// <summary>
/// Acción o rasgo de una criatura para carga masiva vía MCP (<c>bulk_upsert_creatures</c>).
/// </summary>
public sealed record McpBulkActionItemDto(
    string Name,
    string Type = "Action",
    string Description = "",
    bool IsAttack = false,
    int ReachOrRangeFeet = 0,
    string DamageFormula = "",
    string? DamageType = null,
    string? AttackModifierAbility = null);

/// <summary>
/// Elemento de entrada para carga masiva de criaturas al catálogo global desde <c>bulk_upsert_creatures</c>.
/// </summary>
public sealed record McpBulkCreatureItemDto(
    string Name,
    string Size,
    string Type,
    string Alignment = "Unaligned",
    double ChallengeRating = 0,
    int SpeedFeet = 30,
    int Strength = 10,
    int Dexterity = 10,
    int Constitution = 10,
    int Intelligence = 10,
    int Wisdom = 10,
    int Charisma = 10,
    int MaxHitPoints = 10,
    int ArmorClassBase = 10,
    int ShieldBonus = 0,
    bool AllowsDexterityModifier = true,
    int? MaxDexterityModifier = null,
    IReadOnlyList<McpBulkActionItemDto>? Actions = null,
    IReadOnlyList<string>? DamageResistances = null,
    IReadOnlyList<string>? DamageVulnerabilities = null,
    IReadOnlyList<string>? DamageImmunities = null,
    int AttacksPerTurn = 1);

/// <summary>
/// Especificación de enemigo por nombre natural (ES/EN) o GUID y cantidad para <c>build_and_launch_combat</c>.
/// </summary>
public sealed record McpCombatEnemySpecDto(
    string Name,
    int Quantity = 1,
    bool VisibleToPlayers = false);
