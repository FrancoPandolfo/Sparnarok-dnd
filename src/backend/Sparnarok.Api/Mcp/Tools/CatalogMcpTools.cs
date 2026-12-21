using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.Api.Mcp.Tools;

/// <summary>
/// Herramientas MCP para consultar e ingerir el catálogo global de armas, armaduras, maestrías 2024 y sincronización Open5e.
/// </summary>
[McpServerToolType]
public sealed class CatalogMcpTools
{
    private const int MaxListLimit = 200;
    private const int MaxUpsertBatchSize = 200;
    private const int MaxOpen5eSyncLimit = 100;

    private readonly IMcpToolExecutionHelper _mcp;
    private readonly SparnarokDbContext _context;
    private readonly IWeaponMasteryRepository _masteryRepository;
    private readonly IOpen5eSyncService _open5eSyncService;

    public CatalogMcpTools(
        IMcpToolExecutionHelper mcp,
        SparnarokDbContext context,
        IWeaponMasteryRepository masteryRepository,
        IOpen5eSyncService open5eSyncService)
    {
        _mcp = mcp;
        _context = context;
        _masteryRepository = masteryRepository;
        _open5eSyncService = open5eSyncService;
    }

    [McpServerTool(Name = "list_weapons")]
    [Description("Lists weapons in the Sparnarok Codex with optional case-insensitive name search. Requires scope 'codex:read'.")]
    public Task<CallToolResult> ListWeaponsAsync(
        [Description("Optional name filter.")] string? search = null,
        [Description("Maximum results to return (1 to 200, default 50).")] int limit = 50,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("list_weapons", McpScopes.CodexRead, async (_, token) =>
        {
            var safeLimit = Math.Clamp(limit, 1, MaxListLimit);
            var query = _context.Weapons.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                query = query.Where(w => w.Name.ToLower().Contains(term));
            }

            var items = await query
                .OrderBy(w => w.Name)
                .Take(safeLimit)
                .Select(w => new
                {
                    w.Id,
                    w.Name,
                    w.Damage,
                    DamageType = w.DamageType.ToString(),
                    w.Properties,
                    w.Weight,
                    w.Cost
                })
                .ToListAsync(token);

            return new { count = items.Count, items };
        }, ct);
    }

    [McpServerTool(Name = "list_armors")]
    [Description("Lists armors and shields in the Sparnarok Codex with optional name search and category filter (Light, Medium, Heavy, Shield). Requires scope 'codex:read'.")]
    public Task<CallToolResult> ListArmorsAsync(
        [Description("Optional name filter.")] string? search = null,
        [Description("Optional ArmorCategory filter (Light, Medium, Heavy, Shield).")] string? category = null,
        [Description("Maximum results to return (1 to 200, default 50).")] int limit = 50,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("list_armors", McpScopes.CodexRead, async (caller, token) =>
        {
            ArmorCategory? parsedCategory = null;
            if (!string.IsNullOrWhiteSpace(category))
            {
                if (!Enum.TryParse<ArmorCategory>(category.Trim(), ignoreCase: true, out var parsed))
                {
                    throw new McpToolErrorException(
                        "VALIDATION_ERROR",
                        _mcp.Localize("Mcp.InvalidEnumValue", "Valor '{0}' no válido para el parámetro '{1}'.", category, nameof(category)),
                        caller.CorrelationId);
                }
                parsedCategory = parsed;
            }

            var safeLimit = Math.Clamp(limit, 1, MaxListLimit);
            var query = _context.Armors.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                query = query.Where(a => a.Name.ToLower().Contains(term));
            }

            if (parsedCategory.HasValue)
            {
                query = query.Where(a => a.Category == parsedCategory.Value);
            }

            var items = await query
                .OrderBy(a => a.Category)
                .ThenBy(a => a.BaseArmorClass)
                .ThenBy(a => a.Name)
                .Take(safeLimit)
                .Select(a => new
                {
                    a.Id,
                    a.Name,
                    Category = a.Category.ToString(),
                    a.RawArmorClass,
                    a.BaseArmorClass,
                    a.ShieldBonus,
                    a.AllowsDexterityModifier,
                    a.MaxDexterityModifier,
                    a.StrengthRequirement,
                    a.StealthDisadvantage,
                    a.Weight,
                    a.Cost
                })
                .ToListAsync(token);

            return new { count = items.Count, items };
        }, ct);
    }

    [McpServerTool(Name = "list_weapon_masteries")]
    [Description("Lists all D&D 5e (2024) Weapon Mastery properties available in the Codex. Requires scope 'codex:read'.")]
    public Task<CallToolResult> ListWeaponMasteriesAsync(CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("list_weapon_masteries", McpScopes.CodexRead, async (_, token) =>
        {
            var masteries = await _masteryRepository.GetAllAsync(token);
            var items = masteries.Select(WeaponMasteryResponseDto.FromEntity).ToList();
            return new { count = items.Count, items };
        }, ct);
    }

    [McpServerTool(Name = "upsert_weapons")]
    [Description("Inserts or updates weapons in the global catalog by name (case-insensitive, up to 200 items per call). Admin only; requires scope 'catalog:admin'.")]
    public Task<CallToolResult> UpsertWeaponsAsync(
        [Description("Array of weapons to insert or update.")] IReadOnlyList<McpUpsertWeaponItemDto> weapons,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("upsert_weapons", McpScopes.CatalogAdmin, async (caller, token) =>
        {
            if (weapons is null || weapons.Count == 0)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.BatchEmpty", "La lista de elementos a procesar no puede estar vacía."),
                    caller.CorrelationId);
            }

            if (weapons.Count > MaxUpsertBatchSize)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.BatchLimitExceeded", "El lote excede el máximo permitido de {0} elementos por invocación.", MaxUpsertBatchSize),
                    caller.CorrelationId);
            }

            var errors = new List<string>();
            var validRecords = new List<(McpUpsertWeaponItemDto Item, DamageType DamageType)>();

            for (int i = 0; i < weapons.Count; i++)
            {
                var item = weapons[i];
                if (string.IsNullOrWhiteSpace(item.Name))
                {
                    errors.Add($"Item {i + 1}: Weapon name is required.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(item.Damage))
                {
                    errors.Add($"Item {i + 1} ('{item.Name}'): Damage formula is required.");
                    continue;
                }

                if (!Enum.TryParse<DamageType>(item.DamageType?.Trim(), ignoreCase: true, out var dmgType))
                {
                    errors.Add($"Item {i + 1} ('{item.Name}'): Invalid DamageType '{item.DamageType}'.");
                    continue;
                }

                if (item.Weight < 0)
                {
                    errors.Add($"Item {i + 1} ('{item.Name}'): Weight cannot be negative ({item.Weight}).");
                    continue;
                }

                validRecords.Add((item, dmgType));
            }

            if (validRecords.Count == 0)
            {
                return new McpBulkUpsertResultDto(weapons.Count, 0, 0, errors, Array.Empty<Guid>());
            }

            var candidateNames = validRecords.Select(r => r.Item.Name.Trim().ToLowerInvariant()).Distinct().ToList();
            var existingWeapons = await _context.Weapons
                .Where(w => candidateNames.Contains(w.Name.ToLower()))
                .ToListAsync(token);

            var lookup = new Dictionary<string, Weapon>(StringComparer.OrdinalIgnoreCase);
            foreach (var existing in existingWeapons)
            {
                lookup.TryAdd(existing.Name.Trim(), existing);
            }

            int inserted = 0;
            int updated = 0;
            var affectedIds = new List<Guid>();

            foreach (var (item, dmgType) in validRecords)
            {
                var trimmedName = item.Name.Trim();
                var props = (item.Properties ?? string.Empty).Trim();
                if (props == "-") props = string.Empty;
                var cost = (item.Cost ?? string.Empty).Trim();

                if (lookup.TryGetValue(trimmedName, out var existing))
                {
                    existing.Update(item.Damage.Trim(), dmgType, props, item.Weight, cost);
                    updated++;
                    affectedIds.Add(existing.Id);
                }
                else
                {
                    var created = new Weapon(trimmedName, item.Damage.Trim(), dmgType, props, item.Weight, cost);
                    await _context.Weapons.AddAsync(created, token);
                    lookup[trimmedName] = created;
                    inserted++;
                    affectedIds.Add(created.Id);
                }
            }

            await _context.SaveChangesAsync(token);
            return new McpBulkUpsertResultDto(weapons.Count, inserted, updated, errors, affectedIds);
        }, ct);
    }

    [McpServerTool(Name = "upsert_armors")]
    [Description("Inserts or updates armors and shields in the global catalog by name (case-insensitive, up to 200 items per call). Admin only; requires scope 'catalog:admin'.")]
    public Task<CallToolResult> UpsertArmorsAsync(
        [Description("Array of armors/shields to insert or update.")] IReadOnlyList<McpUpsertArmorItemDto> armors,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("upsert_armors", McpScopes.CatalogAdmin, async (caller, token) =>
        {
            if (armors is null || armors.Count == 0)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.BatchEmpty", "La lista de elementos a procesar no puede estar vacía."),
                    caller.CorrelationId);
            }

            if (armors.Count > MaxUpsertBatchSize)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.BatchLimitExceeded", "El lote excede el máximo permitido de {0} elementos por invocación.", MaxUpsertBatchSize),
                    caller.CorrelationId);
            }

            var errors = new List<string>();
            var validRecords = new List<(McpUpsertArmorItemDto Item, ArmorCategory Category)>();

            for (int i = 0; i < armors.Count; i++)
            {
                var item = armors[i];
                if (string.IsNullOrWhiteSpace(item.Name))
                {
                    errors.Add($"Item {i + 1}: Armor name is required.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(item.ArmorClass))
                {
                    errors.Add($"Item {i + 1} ('{item.Name}'): ArmorClass formula is required.");
                    continue;
                }

                if (!Enum.TryParse<ArmorCategory>(item.Category?.Trim(), ignoreCase: true, out var category))
                {
                    errors.Add($"Item {i + 1} ('{item.Name}'): Invalid ArmorCategory '{item.Category}' (valid: Light, Medium, Heavy, Shield).");
                    continue;
                }

                if (item.Weight < 0)
                {
                    errors.Add($"Item {i + 1} ('{item.Name}'): Weight cannot be negative ({item.Weight}).");
                    continue;
                }

                validRecords.Add((item, category));
            }

            if (validRecords.Count == 0)
            {
                return new McpBulkUpsertResultDto(armors.Count, 0, 0, errors, Array.Empty<Guid>());
            }

            var candidateNames = validRecords.Select(r => r.Item.Name.Trim().ToLowerInvariant()).Distinct().ToList();
            var existingArmors = await _context.Armors
                .Where(a => candidateNames.Contains(a.Name.ToLower()))
                .ToListAsync(token);

            var lookup = new Dictionary<string, Armor>(StringComparer.OrdinalIgnoreCase);
            foreach (var existing in existingArmors)
            {
                lookup.TryAdd(existing.Name.Trim(), existing);
            }

            int inserted = 0;
            int updated = 0;
            var affectedIds = new List<Guid>();

            foreach (var (item, category) in validRecords)
            {
                var trimmedName = item.Name.Trim();
                var cost = (item.Cost ?? string.Empty).Trim();
                if (cost == "-") cost = string.Empty;

                if (lookup.TryGetValue(trimmedName, out var existing))
                {
                    existing.Update(category, item.ArmorClass.Trim(), item.StrengthRequirement, item.StealthDisadvantage, item.Weight, cost);
                    updated++;
                    affectedIds.Add(existing.Id);
                }
                else
                {
                    var created = new Armor(trimmedName, category, item.ArmorClass.Trim(), item.StrengthRequirement, item.StealthDisadvantage, item.Weight, cost);
                    await _context.Armors.AddAsync(created, token);
                    lookup[trimmedName] = created;
                    inserted++;
                    affectedIds.Add(created.Id);
                }
            }

            await _context.SaveChangesAsync(token);
            return new McpBulkUpsertResultDto(armors.Count, inserted, updated, errors, affectedIds);
        }, ct);
    }

    [McpServerTool(Name = "sync_open5e_catalog")]
    [Description("Triggers a controlled synchronization of monsters from Open5e SRD into the local Bestiary (1 to 100 monsters). Admin only; requires scope 'catalog:admin'.")]
    public Task<CallToolResult> SyncOpen5eCatalogAsync(
        [Description("Number of monsters to synchronize (1 to 100, default 25).")] int limit = 25,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("sync_open5e_catalog", McpScopes.CatalogAdmin, async (caller, token) =>
        {
            if (limit is < 1 or > MaxOpen5eSyncLimit)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.Open5eSyncLimitRange", "El límite de sincronización Open5e debe estar entre 1 y {0}.", MaxOpen5eSyncLimit),
                    caller.CorrelationId);
            }

            return await _open5eSyncService.SyncMonstersAsync(limit, token);
        }, ct);
    }
}
