using System.ComponentModel;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.ValueObjects;
using Sparnarok.Api.Infrastructure.Persistence;
using Action = Sparnarok.Api.Domain.Entities.Action;

namespace Sparnarok.Api.Mcp.Tools;

/// <summary>
/// Herramientas MCP para consultar, crear, equipar y realizar carga masiva de criaturas y héroes en el Bestiario de Sparnarok.
/// </summary>
[McpServerToolType]
public sealed class BestiaryMcpTools
{
    private const int MaxSearchLimit = 100;
    private const int MaxBulkCreaturesPerBatch = 100;

    private readonly IMcpToolExecutionHelper _mcp;
    private readonly ICreatureRepository _creatureRepository;
    private readonly IWeaponMasteryRepository _masteryRepository;
    private readonly ICreatureSearchService _creatureSearchService;
    private readonly IDprBaselineService _dprBaselineService;
    private readonly SparnarokDbContext _context;
    private readonly IValidator<CreateCreatureRequestDto> _createCreatureValidator;
    private readonly IValidator<CreateActionRequestDto> _createActionValidator;
    private readonly IValidator<CreateCustomHeroRequestDto> _createCustomHeroValidator;

    public BestiaryMcpTools(
        IMcpToolExecutionHelper mcp,
        ICreatureRepository creatureRepository,
        IWeaponMasteryRepository masteryRepository,
        ICreatureSearchService creatureSearchService,
        IDprBaselineService dprBaselineService,
        SparnarokDbContext context,
        IValidator<CreateCreatureRequestDto> createCreatureValidator,
        IValidator<CreateActionRequestDto> createActionValidator,
        IValidator<CreateCustomHeroRequestDto> createCustomHeroValidator)
    {
        _mcp = mcp;
        _creatureRepository = creatureRepository;
        _masteryRepository = masteryRepository;
        _creatureSearchService = creatureSearchService;
        _dprBaselineService = dprBaselineService;
        _context = context;
        _createCreatureValidator = createCreatureValidator;
        _createActionValidator = createActionValidator;
        _createCustomHeroValidator = createCustomHeroValidator;
    }

    [McpServerTool(Name = "search_creatures")]
    [Description("Searches creatures in the Sparnarok Codex Bestiary (including Open5e Lazy Ingestion when query is provided) with optional filters by type, size, and CR range. Requires scope 'codex:read'.")]
    public Task<CallToolResult> SearchCreaturesAsync(
        [Description("Optional search term by creature name (max 100 chars).")] string? query = null,
        [Description("Optional creature type filter (e.g. Humanoid, Dragon, Undead, Beast, Fiend).")] string? type = null,
        [Description("Optional creature size filter (Tiny, Small, Medium, Large, Huge, Gargantuan).")] string? size = null,
        [Description("Optional minimum Challenge Rating (0 to 30).")] double? minCr = null,
        [Description("Optional maximum Challenge Rating (0 to 30).")] double? maxCr = null,
        [Description("Maximum number of results to return (1 to 100, default 25).")] int limit = 25,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("search_creatures", McpScopes.CodexRead, async (caller, token) =>
        {
            if (!string.IsNullOrEmpty(query) && query.Trim().Length > 100)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Validation.SearchQueryMaxLength", "El término de búsqueda no puede exceder los 100 caracteres."),
                    caller.CorrelationId);
            }

            CreatureType? parsedType = null;
            if (!string.IsNullOrWhiteSpace(type))
            {
                if (!Enum.TryParse<CreatureType>(type.Trim(), ignoreCase: true, out var parsed))
                {
                    throw new McpToolErrorException(
                        "VALIDATION_ERROR",
                        _mcp.Localize("Mcp.InvalidEnumValue", "Valor '{0}' no válido para el parámetro '{1}'.", type, nameof(type)),
                        caller.CorrelationId);
                }
                parsedType = parsed;
            }

            CreatureSize? parsedSize = null;
            if (!string.IsNullOrWhiteSpace(size))
            {
                if (!Enum.TryParse<CreatureSize>(size.Trim(), ignoreCase: true, out var parsed))
                {
                    throw new McpToolErrorException(
                        "VALIDATION_ERROR",
                        _mcp.Localize("Mcp.InvalidEnumValue", "Valor '{0}' no válido para el parámetro '{1}'.", size, nameof(size)),
                        caller.CorrelationId);
                }
                parsedSize = parsed;
            }

            var safeLimit = Math.Clamp(limit, 1, MaxSearchLimit);

            IReadOnlyList<CreatureResponseDto> creatures = !string.IsNullOrWhiteSpace(query)
                ? await _creatureSearchService.SearchCreaturesAsync(query.Trim(), caller.UserId, token)
                : (await _creatureRepository.GetAllAsync(caller.UserId, token))
                    .Select(CreatureResponseDto.FromEntity)
                    .ToList();

            var filtered = creatures.AsEnumerable();
            if (parsedType.HasValue) filtered = filtered.Where(c => c.Type == parsedType.Value);
            if (parsedSize.HasValue) filtered = filtered.Where(c => c.Size == parsedSize.Value);
            if (minCr.HasValue) filtered = filtered.Where(c => c.ChallengeRating >= minCr.Value);
            if (maxCr.HasValue) filtered = filtered.Where(c => c.ChallengeRating <= maxCr.Value);

            var items = filtered
                .Take(safeLimit)
                .ToList();

            return new { count = items.Count, items };
        }, ct);
    }

    [McpServerTool(Name = "get_creature")]
    [Description("Retrieves full tactical details for a single creature by ID (stats, effective AC, HP, actions, masteries, equipment). Requires scope 'codex:read'.")]
    public Task<CallToolResult> GetCreatureAsync(
        [Description("Unique GUID of the creature.")] Guid creatureId,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("get_creature", McpScopes.CodexRead, async (caller, token) =>
        {
            var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, token);
            if (creature is null || (creature.OwnerUserId.HasValue && creature.OwnerUserId.Value != caller.UserId && !caller.IsAdmin))
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId),
                    caller.CorrelationId);
            }

            return CreatureResponseDto.FromEntity(creature);
        }, ct);
    }

    [McpServerTool(Name = "create_creature")]
    [Description("Creates a new creature in the Bestiary. By default owned by the caller; set isGlobal=true to publish to the global catalog (requires Admin role and 'catalog:admin' scope). Requires scope 'bestiary:write'.")]
    public Task<CallToolResult> CreateCreatureAsync(
        [Description("Creature name.")] string name,
        [Description("Creature size (Tiny, Small, Medium, Large, Huge, Gargantuan).")] string size,
        [Description("Creature type (Humanoid, Dragon, Undead, Beast, Fiend, Construct, Aberration, Celestial, Elemental, Fey, Giant, Monstrosity, Ooze, Plant).")] string type,
        [Description("Alignment (e.g. 'Chaotic Evil', 'Unaligned').")] string alignment = "Unaligned",
        [Description("Challenge Rating (0 to 30).")] double challengeRating = 0,
        [Description("Base speed in feet.")] int speedFeet = 30,
        [Description("Strength score (1-30).")] int strength = 10,
        [Description("Dexterity score (1-30).")] int dexterity = 10,
        [Description("Constitution score (1-30).")] int constitution = 10,
        [Description("Intelligence score (1-30).")] int intelligence = 10,
        [Description("Wisdom score (1-30).")] int wisdom = 10,
        [Description("Charisma score (1-30).")] int charisma = 10,
        [Description("Maximum hit points (> 0).")] int maxHitPoints = 10,
        [Description("Base Armor Class (>= 1).")] int armorClassBase = 10,
        [Description("Shield bonus (default 0).")] int shieldBonus = 0,
        [Description("Whether Dexterity modifier applies to AC.")] bool allowsDexterityModifier = true,
        [Description("Optional Dexterity modifier cap for medium armor.")] int? maxDexterityModifier = null,
        [Description("If true, inserts into the global catalog (Admin + 'catalog:admin' scope required).")] bool isGlobal = false,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("create_creature", McpScopes.BestiaryWrite, async (caller, token) =>
        {
            if (isGlobal && !caller.Principal.HasMcpScope(McpScopes.CatalogAdmin))
            {
                throw new McpToolErrorException(
                    "FORBIDDEN",
                    _mcp.Localize("Mcp.InsufficientScope", "El token no posee el permiso requerido '{0}' para ejecutar esta herramienta.", McpScopes.CatalogAdmin),
                    caller.CorrelationId);
            }

            var parsedSize = ParseEnumOrThrow<CreatureSize>(size, nameof(size), caller.CorrelationId);
            var parsedType = ParseEnumOrThrow<CreatureType>(type, nameof(type), caller.CorrelationId);

            var dto = new CreateCreatureRequestDto(
                name,
                parsedSize,
                parsedType,
                alignment,
                challengeRating,
                speedFeet,
                strength,
                dexterity,
                constitution,
                intelligence,
                wisdom,
                charisma,
                maxHitPoints,
                armorClassBase,
                shieldBonus,
                allowsDexterityModifier,
                maxDexterityModifier);

            var validation = await _createCreatureValidator.ValidateAsync(dto, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            var targetOwnerId = isGlobal ? (Guid?)null : caller.UserId;
            if (await _creatureRepository.ExistsByNameAsync(dto.Name, targetOwnerId, excludeCreatureId: null, token))
            {
                throw new McpToolErrorException(
                    "DUPLICATE_CONFLICT",
                    _mcp.Localize("CreatureDuplicateDetail", "Ya existe una criatura llamada '{0}' en este Bestiario.", dto.Name.Trim()),
                    caller.CorrelationId);
            }

            var creature = BuildCreatureEntity(dto, ownerUserId: targetOwnerId);
            await _creatureRepository.AddAsync(creature, token);
            await _creatureRepository.SaveChangesAsync(token);

            return CreatureResponseDto.FromEntity(creature);
        }, ct);
    }

    [McpServerTool(Name = "bulk_upsert_creatures")]
    [Description("Bulk inserts or updates global Bestiary creatures by name (case-insensitive, up to 100 per call). Admin only; requires scope 'catalog:admin'.")]
    public Task<CallToolResult> BulkUpsertCreaturesAsync(
        [Description("Array of creatures to insert or update in the global catalog (1 to 100 items).")] IReadOnlyList<McpBulkCreatureItemDto> creatures,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("bulk_upsert_creatures", McpScopes.CatalogAdmin, async (caller, token) =>
        {
            if (creatures is null || creatures.Count == 0)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.BatchEmpty", "La lista de elementos a procesar no puede estar vacía."),
                    caller.CorrelationId);
            }

            if (creatures.Count > MaxBulkCreaturesPerBatch)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.BatchLimitExceeded", "El lote excede el máximo permitido de {0} elementos por invocación.", MaxBulkCreaturesPerBatch),
                    caller.CorrelationId);
            }

            var errors = new List<string>();
            var validDtos = new List<CreateCreatureRequestDto>();

            for (int i = 0; i < creatures.Count; i++)
            {
                var item = creatures[i];
                if (!Enum.TryParse<CreatureSize>(item.Size?.Trim(), ignoreCase: true, out var parsedSize))
                {
                    errors.Add($"Item {i + 1} ('{item.Name}'): Invalid Size '{item.Size}'.");
                    continue;
                }

                if (!Enum.TryParse<CreatureType>(item.Type?.Trim(), ignoreCase: true, out var parsedType))
                {
                    errors.Add($"Item {i + 1} ('{item.Name}'): Invalid Type '{item.Type}'.");
                    continue;
                }

                List<CreateActionRequestDto>? parsedActions = null;
                if (item.Actions is { Count: > 0 })
                {
                    parsedActions = [];
                    foreach (var a in item.Actions)
                    {
                        var actionType = Enum.TryParse<ActionType>(a.Type?.Trim(), ignoreCase: true, out var at)
                            ? at
                            : ActionType.Action;
                        DamageType? dmgType = Enum.TryParse<DamageType>(a.DamageType?.Trim(), ignoreCase: true, out var dt)
                            ? dt
                            : null;
                        AbilityScoreType? atkAbility = Enum.TryParse<AbilityScoreType>(a.AttackModifierAbility?.Trim(), ignoreCase: true, out var ab)
                            ? ab
                            : null;
                        parsedActions.Add(new CreateActionRequestDto(
                            a.Name,
                            actionType,
                            a.Description ?? string.Empty,
                            a.IsAttack,
                            Math.Max(0, a.ReachOrRangeFeet),
                            a.DamageFormula ?? string.Empty,
                            dmgType,
                            atkAbility));
                    }
                }

                static List<DamageType>? ParseDamageTypes(IReadOnlyList<string>? raw)
                {
                    if (raw is null) return null;
                    var list = new List<DamageType>();
                    foreach (var s in raw)
                    {
                        if (Enum.TryParse<DamageType>(s?.Trim(), ignoreCase: true, out var dt) && !list.Contains(dt))
                        {
                            list.Add(dt);
                        }
                    }
                    return list;
                }

                var dto = new CreateCreatureRequestDto(
                    item.Name,
                    parsedSize,
                    parsedType,
                    item.Alignment,
                    item.ChallengeRating,
                    item.SpeedFeet,
                    item.Strength,
                    item.Dexterity,
                    item.Constitution,
                    item.Intelligence,
                    item.Wisdom,
                    item.Charisma,
                    item.MaxHitPoints,
                    item.ArmorClassBase,
                    item.ShieldBonus,
                    item.AllowsDexterityModifier,
                    item.MaxDexterityModifier,
                    parsedActions,
                    ParseDamageTypes(item.DamageResistances),
                    ParseDamageTypes(item.DamageVulnerabilities),
                    ParseDamageTypes(item.DamageImmunities),
                    item.AttacksPerTurn);

                var validation = await _createCreatureValidator.ValidateAsync(dto, token);
                if (!validation.IsValid)
                {
                    var joined = string.Join("; ", validation.Errors.Select(e => e.ErrorMessage));
                    errors.Add($"Item {i + 1} ('{item.Name}'): {joined}");
                    continue;
                }

                validDtos.Add(dto);
            }

            if (validDtos.Count == 0)
            {
                return new McpBulkUpsertResultDto(creatures.Count, 0, 0, errors, Array.Empty<Guid>());
            }

            var candidateNames = validDtos.Select(d => d.Name.Trim().ToLowerInvariant()).Distinct().ToList();
            var existingGlobal = await _context.Creatures
                .Include(c => c.Actions)
                .Where(c => c.OwnerUserId == null && candidateNames.Contains(c.Name.ToLower()))
                .ToListAsync(token);

            var lookup = new Dictionary<string, Creature>(StringComparer.OrdinalIgnoreCase);
            foreach (var existing in existingGlobal)
            {
                lookup.TryAdd(existing.Name.Trim(), existing);
            }

            int inserted = 0;
            int updated = 0;
            var affectedIds = new List<Guid>();

            foreach (var dto in validDtos)
            {
                var trimmedName = dto.Name.Trim();
                var abilities = new AbilityScores(dto.Strength, dto.Dexterity, dto.Constitution, dto.Intelligence, dto.Wisdom, dto.Charisma);
                var hp = new HitPoints(dto.MaxHitPoints);
                var ac = new ArmorClass(dto.ArmorClassBase, dto.ShieldBonus, dto.AllowsDexterityModifier, dto.MaxDexterityModifier);

                if (lookup.TryGetValue(trimmedName, out var existing))
                {
                    existing.UpdateStatistics(
                        trimmedName,
                        dto.Size,
                        dto.Type,
                        dto.Alignment,
                        dto.ChallengeRating,
                        dto.SpeedFeet,
                        abilities,
                        hp,
                        ac);
                    ApplyDefensesAndActions(existing, dto, replaceActions: dto.Actions is { Count: > 0 });
                    updated++;
                    affectedIds.Add(existing.Id);
                }
                else
                {
                    var created = BuildCreatureEntity(dto, ownerUserId: null);
                    ApplyDefensesAndActions(created, dto, replaceActions: false);
                    await _context.Creatures.AddAsync(created, token);
                    lookup[trimmedName] = created;
                    inserted++;
                    affectedIds.Add(created.Id);
                }
            }

            await _context.SaveChangesAsync(token);
            return new McpBulkUpsertResultDto(creatures.Count, inserted, updated, errors, affectedIds);
        }, ct);
    }

    [McpServerTool(Name = "add_creature_action")]
    [Description("Adds an attack, bonus action, or reaction to an existing creature (caller must own the creature, or be Admin with 'catalog:admin' for global creatures). Requires scope 'bestiary:write'.")]
    public Task<CallToolResult> AddCreatureActionAsync(
        [Description("Target creature GUID.")] Guid creatureId,
        [Description("Action name (e.g. 'Longsword', 'Fire Breath').")] string name,
        [Description("Action economy type (Action, BonusAction, Reaction, FreeAction, LegendaryAction, Special, LairAction).")] string type = "Action",
        [Description("Tactical description of the action.")] string description = "",
        [Description("Whether the action makes an attack roll against AC.")] bool isAttack = true,
        [Description("Reach or range in feet.")] int reachOrRangeFeet = 5,
        [Description("Damage dice formula (e.g. '1d8+3', '2d6').")] string damageFormula = "",
        [Description("Optional damage type (Slashing, Piercing, Bludgeoning, Fire, Cold, Lightning, Poison, Acid, Necrotic, Radiant, Force, Psychic, Thunder).")] string? damageType = null,
        [Description("Optional governing ability score for attack rolls (Strength, Dexterity, Constitution, Intelligence, Wisdom, Charisma).")] string? attackModifierAbility = null,
        [Description("Optional Weapon Mastery GUID to link.")] Guid? associatedMasteryId = null,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("add_creature_action", McpScopes.BestiaryWrite, async (caller, token) =>
        {
            var parsedActionType = ParseEnumOrThrow<ActionType>(type, nameof(type), caller.CorrelationId);
            DamageType? parsedDamageType = string.IsNullOrWhiteSpace(damageType)
                ? null
                : ParseEnumOrThrow<DamageType>(damageType, nameof(damageType), caller.CorrelationId);
            AbilityScoreType? parsedAbility = string.IsNullOrWhiteSpace(attackModifierAbility)
                ? null
                : ParseEnumOrThrow<AbilityScoreType>(attackModifierAbility, nameof(attackModifierAbility), caller.CorrelationId);

            var request = new CreateActionRequestDto(
                name,
                parsedActionType,
                description,
                isAttack,
                reachOrRangeFeet,
                damageFormula,
                parsedDamageType,
                parsedAbility,
                associatedMasteryId);

            var validation = await _createActionValidator.ValidateAsync(request, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, token);
            if (creature is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId),
                    caller.CorrelationId);
            }

            EnsureCanMutateCreature(creature, caller);

            var trimmedActionName = request.Name.Trim();
            if (creature.Actions.Any(a => string.Equals(a.Name.Trim(), trimmedActionName, StringComparison.OrdinalIgnoreCase)))
            {
                throw new McpToolErrorException(
                    "DUPLICATE_CONFLICT",
                    _mcp.Localize("ActionDuplicateDetail", "La criatura ya posee una acción llamada '{0}'.", trimmedActionName),
                    caller.CorrelationId);
            }

            WeaponMastery? mastery = null;
            if (associatedMasteryId.HasValue)
            {
                mastery = await _masteryRepository.GetByIdAsync(associatedMasteryId.Value, token);
                if (mastery is null)
                {
                    throw new McpToolErrorException(
                        "NOT_FOUND",
                        _mcp.Localize("MasteryNotFoundDetail", "No se encontró la maestría con id '{0}'.", associatedMasteryId.Value),
                        caller.CorrelationId);
                }
            }

            var action = new Action(
                creature.Id,
                request.Name,
                request.Type,
                request.Description,
                request.IsAttack,
                request.ReachOrRangeFeet,
                request.DamageFormula,
                request.DamageType,
                request.AttackModifierAbility,
                mastery);

            creature.AddAction(action);
            await _creatureRepository.AddActionAsync(action, token);
            await _creatureRepository.SaveChangesAsync(token);

            return ActionResponseDto.FromEntity(action);
        }, ct);
    }

    [McpServerTool(Name = "clone_creature_actions")]
    [Description("Clones all or selected actions, traits, legendary/lair actions from a source Bestiary creature (by GUID or natural ES/EN name) into a target creature owned by the caller. Anti-IDOR enforced; max 40 actions per creature. Requires scope 'bestiary:write'.")]
    public Task<CallToolResult> CloneCreatureActionsAsync(
        [Description("Source creature GUID or natural name (ES/EN, e.g. 'Adult Black Dragon', 'Dragon adulto negro').")] string sourceCreatureIdOrName,
        [Description("Target creature GUID (must be owned by caller, or Admin with 'catalog:admin' for global creatures).")] Guid targetCreatureId,
        [Description("Optional list of specific action names to clone (case-insensitive). If omitted or empty, clones all source actions.")] IReadOnlyList<string>? actionNames = null,
        [Description("If true, replaces existing actions on the target creature before cloning; if false (default), appends non-duplicate actions.")] bool replaceExisting = false,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("clone_creature_actions", McpScopes.BestiaryWrite, async (caller, token) =>
        {
            if (string.IsNullOrWhiteSpace(sourceCreatureIdOrName))
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.CloneSourceNotFound", "No se encontró la criatura origen '{0}' para clonar acciones.", string.Empty),
                    caller.CorrelationId);
            }

            // 1. Validar existencia y permisos sobre criatura destino (anti-IDOR estricto)
            var target = await _creatureRepository.GetByIdUnfilteredAsync(targetCreatureId, token);
            if (target is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", targetCreatureId),
                    caller.CorrelationId);
            }
            EnsureCanMutateCreature(target, caller);

            // 2. Resolver criatura origen SOLO entre criaturas visibles para el usuario (públicas o propias -> anti-IDOR)
            var visibleCreatures = await _creatureRepository.GetAllAsync(caller.UserId, token);

            var resolution = CreatureNameResolver.Resolve(sourceCreatureIdOrName, visibleCreatures);
            if (resolution.Match is null)
            {
                var hints = resolution.Suggestions.Count > 0
                    ? new Dictionary<string, string[]> { ["suggestions"] = resolution.Suggestions.ToArray() }
                    : null;
                throw new McpToolErrorException(
                    resolution.IsAmbiguous ? "AMBIGUOUS_CREATURE" : "NOT_FOUND",
                    _mcp.Localize("Mcp.CloneSourceNotFound", "No se encontró la criatura origen '{0}' para clonar acciones.", sourceCreatureIdOrName.Trim()),
                    caller.CorrelationId,
                    hints);
            }

            var source = await _creatureRepository.GetByIdUnfilteredAsync(resolution.Match.Id, token);
            if (source is null || (source.OwnerUserId.HasValue && source.OwnerUserId.Value != caller.UserId && !caller.IsAdmin))
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("Mcp.CloneSourceNotFound", "No se encontró la criatura origen '{0}' para clonar acciones.", sourceCreatureIdOrName.Trim()),
                    caller.CorrelationId);
            }

            // 3. Filtrar acciones solicitadas
            IEnumerable<Sparnarok.Api.Domain.Entities.Action> toClone = source.Actions;
            if (actionNames is { Count: > 0 })
            {
                var wanted = new HashSet<string>(
                    actionNames.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()),
                    StringComparer.OrdinalIgnoreCase);
                toClone = toClone.Where(a => wanted.Contains(a.Name.Trim()));
            }

            var sourceList = toClone.ToList();
            if (sourceList.Count == 0)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.CloneNoMatchingActions", "La criatura origen no contiene acciones que coincidan con el filtro solicitado."),
                    caller.CorrelationId);
            }

            if (replaceExisting)
            {
                target.ClearActions();
            }

            var existingNames = new HashSet<string>(
                target.Actions.Select(a => a.Name.Trim()),
                StringComparer.OrdinalIgnoreCase);

            var clonedNames = new List<string>();
            var skippedDuplicates = new List<string>();

            foreach (var srcAction in sourceList)
            {
                if (existingNames.Contains(srcAction.Name.Trim()))
                {
                    skippedDuplicates.Add(srcAction.Name);
                    continue;
                }

                if (target.Actions.Count >= 40)
                {
                    throw new McpToolErrorException(
                        "VALIDATION_ERROR",
                        _mcp.Localize("Validation.CreatureActionsMaxCount", "Una criatura no puede superar las 40 acciones importadas."),
                        caller.CorrelationId);
                }

                var cloned = new Sparnarok.Api.Domain.Entities.Action(
                    creatureId: target.Id,
                    name: srcAction.Name,
                    type: srcAction.Type,
                    description: srcAction.Description,
                    isAttack: srcAction.IsAttack,
                    reachOrRangeFeet: srcAction.ReachOrRangeFeet,
                    damageFormula: srcAction.DamageFormula,
                    damageType: srcAction.DamageType,
                    attackModifierAbility: srcAction.AttackModifierAbility,
                    associatedMastery: srcAction.AssociatedMastery);

                target.AddAction(cloned);
                existingNames.Add(cloned.Name.Trim());
                clonedNames.Add(cloned.Name);
            }

            await _creatureRepository.SaveChangesAsync(token);

            return new
            {
                sourceCreatureId = source.Id,
                sourceCreatureName = source.Name,
                targetCreatureId = target.Id,
                targetCreatureName = target.Name,
                clonedCount = clonedNames.Count,
                clonedActions = clonedNames,
                skippedDuplicates,
                totalTargetActions = target.Actions.Count
            };
        }, ct);
    }

    [McpServerTool(Name = "equip_creature")]
    [Description("Equips or unequips body armor and/or a shield on a creature and recalculates its effective AC. Pass empty GUID (00000000-0000-0000-0000-000000000000) to unequip. Requires scope 'bestiary:write'.")]
    public Task<CallToolResult> EquipCreatureAsync(
        [Description("Target creature GUID.")] Guid creatureId,
        [Description("Optional armor GUID to equip (or empty GUID to unequip).")] Guid? armorId = null,
        [Description("Optional shield GUID to equip (or empty GUID to unequip).")] Guid? shieldId = null,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("equip_creature", McpScopes.BestiaryWrite, async (caller, token) =>
        {
            var creature = await _context.Creatures
                .Include(c => c.Actions).ThenInclude(a => a.AssociatedMastery)
                .Include(c => c.KnownMasteries)
                .Include(c => c.EquippedArmor)
                .Include(c => c.EquippedShield)
                .FirstOrDefaultAsync(c => c.Id == creatureId, token);

            if (creature is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId),
                    caller.CorrelationId);
            }

            EnsureCanMutateCreature(creature, caller);

            if (armorId.HasValue)
            {
                if (armorId.Value == Guid.Empty)
                {
                    creature.UnequipArmor();
                }
                else
                {
                    var armor = await _context.Armors.FirstOrDefaultAsync(a => a.Id == armorId.Value, token);
                    if (armor is null)
                    {
                        throw new McpToolErrorException(
                            "NOT_FOUND",
                            _mcp.Localize("ArmorNotFoundDetail", "No se encontró la armadura con id '{0}'.", armorId.Value),
                            caller.CorrelationId);
                    }
                    creature.EquipArmor(armor);
                }
            }

            if (shieldId.HasValue)
            {
                if (shieldId.Value == Guid.Empty)
                {
                    creature.UnequipShield();
                }
                else
                {
                    var shield = await _context.Armors.FirstOrDefaultAsync(a => a.Id == shieldId.Value, token);
                    if (shield is null)
                    {
                        throw new McpToolErrorException(
                            "NOT_FOUND",
                            _mcp.Localize("ShieldNotFoundDetail", "No se encontró el escudo con id '{0}'.", shieldId.Value),
                            caller.CorrelationId);
                    }
                    creature.EquipShield(shield);
                }
            }

            await _context.SaveChangesAsync(token);
            return CreatureResponseDto.FromEntity(creature);
        }, ct);
    }

    [McpServerTool(Name = "create_custom_hero")]
    [Description("Creates a custom Player Character (Hero) with direct final stats, archetype, and optional DPR baseline. Owned by the authenticated caller. Requires scope 'bestiary:write'.")]
    public Task<CallToolResult> CreateCustomHeroAsync(
        [Description("Hero name.")] string name,
        [Description("Final maximum HP.")] int maxHitPoints = 30,
        [Description("Final effective Armor Class.")] int armorClass = 15,
        [Description("Character level (1 to 20).")] int level = 1,
        [Description("Optional archetype name (e.g. 'Fighter 2H', 'Ranger Ranged', 'Rogue Sneak Attack', 'Warlock Eldritch Blast').")] string? archetype = null,
        [Description("Optional expected DPR; computed from archetype and level if omitted.")] double? expectedDpr = null,
        [Description("Strength score (1-30).")] int strength = 10,
        [Description("Dexterity score (1-30).")] int dexterity = 10,
        [Description("Constitution score (1-30).")] int constitution = 10,
        [Description("Intelligence score (1-30).")] int intelligence = 10,
        [Description("Wisdom score (1-30).")] int wisdom = 10,
        [Description("Charisma score (1-30).")] int charisma = 10,
        [Description("Speed in feet (default 30).")] int speedFeet = 30,
        [Description("Primary attack name.")] string? attackName = null,
        [Description("Primary attack damage formula (e.g. '1d8+3').")] string? damageFormula = null,
        [Description("Governing ability score for primary attack (default Strength).")] string attackModifierAbility = "Strength",
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("create_custom_hero", McpScopes.BestiaryWrite, async (caller, token) =>
        {
            var parsedAbility = ParseEnumOrThrow<AbilityScoreType>(attackModifierAbility, nameof(attackModifierAbility), caller.CorrelationId);

            var request = new CreateCustomHeroRequestDto
            {
                Name = name,
                MaxHitPoints = maxHitPoints,
                ArmorClass = armorClass,
                Level = level,
                Archetype = archetype,
                ExpectedDpr = expectedDpr,
                Strength = strength,
                Dexterity = dexterity,
                Constitution = constitution,
                Intelligence = intelligence,
                Wisdom = wisdom,
                Charisma = charisma,
                SpeedFeet = speedFeet,
                AttackName = string.IsNullOrWhiteSpace(attackName) ? "Ataque Principal" : attackName,
                DamageFormula = string.IsNullOrWhiteSpace(damageFormula) ? "1d8" : damageFormula,
                AttackModifierAbility = parsedAbility
            };

            var validation = await _createCustomHeroValidator.ValidateAsync(request, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            if (await _creatureRepository.ExistsByNameAsync(request.Name, caller.UserId, excludeCreatureId: null, token))
            {
                throw new McpToolErrorException(
                    "DUPLICATE_CONFLICT",
                    _mcp.Localize("CreatureDuplicateDetail", "Ya existe una criatura llamada '{0}' en este Bestiario.", request.Name.Trim()),
                    caller.CorrelationId);
            }

            var safeLevel = request.Level is >= 1 and <= 20 ? request.Level : 1;
            var resolvedDpr = request.ExpectedDpr;
            if (!resolvedDpr.HasValue && !string.IsNullOrWhiteSpace(request.Archetype))
            {
                resolvedDpr = _dprBaselineService.GetExpectedDpr(request.Archetype, safeLevel);
            }

            var creature = new Creature(
                request.Name,
                CreatureSize.Medium,
                CreatureType.Humanoid,
                "Heroic",
                challengeRating: 1,
                speedFeet: request.SpeedFeet > 0 ? request.SpeedFeet : 30,
                abilityScores: new AbilityScores(request.Strength, request.Dexterity, request.Constitution, request.Intelligence, request.Wisdom, request.Charisma),
                hitPoints: new HitPoints(request.MaxHitPoints, request.MaxHitPoints),
                armorClass: new ArmorClass(request.ArmorClass, shieldBonus: 0, allowsDexterityModifier: false),
                isPlayerCharacter: true,
                level: safeLevel,
                expectedDpr: resolvedDpr,
                archetype: request.Archetype,
                ownerUserId: caller.UserId);

            var resolvedAttackName = string.IsNullOrWhiteSpace(attackName)
                ? (!string.IsNullOrWhiteSpace(request.Archetype) ? $"Ataque de {request.Archetype}" : "Ataque Principal")
                : attackName.Trim();
            var resolvedDamage = string.IsNullOrWhiteSpace(request.DamageFormula) ? "1d8" : request.DamageFormula.Trim();

            var primaryAttack = new Action(
                creature.Id,
                resolvedAttackName,
                ActionType.Action,
                $"Ataque estándar del héroe {creature.Name}.",
                isAttack: true,
                reachOrRangeFeet: 5,
                damageFormula: resolvedDamage,
                damageType: DamageType.Slashing,
                attackModifierAbility: request.AttackModifierAbility);

            creature.AddAction(primaryAttack);

            await _creatureRepository.AddAsync(creature, token);
            await _creatureRepository.SaveChangesAsync(token);

            return CreatureResponseDto.FromEntity(creature);
        }, ct);
    }

    [McpServerTool(Name = "upsert_custom_hero")]
    [Description("Creates or updates (upserts) a custom Player Character (Hero) owned by the caller, matched case-insensitively by name, preserving its ID and Party links. Requires scope 'bestiary:write'.")]
    public Task<CallToolResult> UpsertCustomHeroAsync(
        [Description("Hero name.")] string name,
        [Description("Maximum hit points (> 0).")] int maxHitPoints,
        [Description("Final effective Armor Class (>= 1).")] int armorClass,
        [Description("Character level (1 to 20).")] int level = 1,
        [Description("Optional archetype for DPR baseline (e.g. 'Fighter 2H', 'Paladin 2H', 'Rogue Sneak Attack', 'Ranger Ranged', 'Barbarian 2H', 'Warlock Eldritch Blast').")] string? archetype = null,
        [Description("Optional explicit expected DPR override.")] double? expectedDpr = null,
        [Description("Strength score (1-30).")] int strength = 10,
        [Description("Dexterity score (1-30).")] int dexterity = 10,
        [Description("Constitution score (1-30).")] int constitution = 10,
        [Description("Intelligence score (1-30).")] int intelligence = 10,
        [Description("Wisdom score (1-30).")] int wisdom = 10,
        [Description("Charisma score (1-30).")] int charisma = 10,
        [Description("Speed in feet (default 30).")] int speedFeet = 30,
        [Description("Primary attack name.")] string? attackName = null,
        [Description("Primary attack damage formula (e.g. '1d8+3').")] string? damageFormula = null,
        [Description("Governing ability score for primary attack (default Strength).")] string attackModifierAbility = "Strength",
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("upsert_custom_hero", McpScopes.BestiaryWrite, async (caller, token) =>
        {
            var parsedAbility = ParseEnumOrThrow<AbilityScoreType>(attackModifierAbility, nameof(attackModifierAbility), caller.CorrelationId);

            var request = new CreateCustomHeroRequestDto
            {
                Name = name,
                MaxHitPoints = maxHitPoints,
                ArmorClass = armorClass,
                Level = level,
                Archetype = archetype,
                ExpectedDpr = expectedDpr,
                Strength = strength,
                Dexterity = dexterity,
                Constitution = constitution,
                Intelligence = intelligence,
                Wisdom = wisdom,
                Charisma = charisma,
                SpeedFeet = speedFeet,
                AttackName = string.IsNullOrWhiteSpace(attackName) ? "Ataque Principal" : attackName,
                DamageFormula = string.IsNullOrWhiteSpace(damageFormula) ? "1d8" : damageFormula,
                AttackModifierAbility = parsedAbility
            };

            var validation = await _createCustomHeroValidator.ValidateAsync(request, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            var trimmedName = request.Name.Trim();
            var matchingOwned = await _creatureRepository.GetByNamesForOwnerAsync(
                new[] { trimmedName.ToLowerInvariant() },
                caller.UserId,
                token) ?? Array.Empty<Creature>();

            var safeLevel = request.Level is >= 1 and <= 20 ? request.Level : 1;
            var safeSpeed = request.SpeedFeet > 0 ? request.SpeedFeet : 30;
            var resolvedDpr = request.ExpectedDpr;
            if (!resolvedDpr.HasValue && !string.IsNullOrWhiteSpace(request.Archetype))
            {
                resolvedDpr = _dprBaselineService.GetExpectedDpr(request.Archetype, safeLevel);
            }

            var abilities = new AbilityScores(request.Strength, request.Dexterity, request.Constitution, request.Intelligence, request.Wisdom, request.Charisma);
            var existingHero = matchingOwned.FirstOrDefault(c => c.IsPlayerCharacter);

            if (existingHero is not null)
            {
                existingHero.UpdateCustomHeroProfile(
                    trimmedName,
                    request.MaxHitPoints,
                    request.ArmorClass,
                    safeSpeed,
                    abilities,
                    safeLevel,
                    resolvedDpr,
                    request.Archetype);

                await _creatureRepository.SaveChangesAsync(token);
                return new UpsertCustomHeroResponseDto("updated", CreatureResponseDto.FromEntity(existingHero));
            }

            if (matchingOwned.Count > 0)
            {
                throw new McpToolErrorException(
                    "DUPLICATE_CONFLICT",
                    _mcp.Localize("CreatureDuplicateDetail", "Ya existe una criatura llamada '{0}' en este Bestiario.", trimmedName),
                    caller.CorrelationId);
            }

            var creature = new Creature(
                trimmedName,
                CreatureSize.Medium,
                CreatureType.Humanoid,
                "Heroic",
                challengeRating: 1,
                speedFeet: safeSpeed,
                abilityScores: abilities,
                hitPoints: new HitPoints(request.MaxHitPoints, request.MaxHitPoints),
                armorClass: new ArmorClass(request.ArmorClass, shieldBonus: 0, allowsDexterityModifier: false),
                isPlayerCharacter: true,
                level: safeLevel,
                expectedDpr: resolvedDpr,
                archetype: request.Archetype,
                ownerUserId: caller.UserId);

            var resolvedAttackName = string.IsNullOrWhiteSpace(attackName)
                ? (!string.IsNullOrWhiteSpace(request.Archetype) ? $"Ataque de {request.Archetype}" : "Ataque Principal")
                : attackName.Trim();
            var resolvedDamage = string.IsNullOrWhiteSpace(request.DamageFormula) ? "1d8" : request.DamageFormula.Trim();

            var primaryAttack = new Action(
                creature.Id,
                resolvedAttackName,
                ActionType.Action,
                $"Ataque estándar del héroe {creature.Name}.",
                isAttack: true,
                reachOrRangeFeet: 5,
                damageFormula: resolvedDamage,
                damageType: DamageType.Slashing,
                attackModifierAbility: request.AttackModifierAbility);

            creature.AddAction(primaryAttack);

            await _creatureRepository.AddAsync(creature, token);
            await _creatureRepository.SaveChangesAsync(token);

            return new UpsertCustomHeroResponseDto("created", CreatureResponseDto.FromEntity(creature));
        }, ct);
    }

    private void EnsureCanMutateCreature(Creature creature, McpCallerContext caller)
    {
        if (!creature.OwnerUserId.HasValue)
        {
            if (!caller.Principal.HasMcpScope(McpScopes.CatalogAdmin))
            {
                throw new McpToolErrorException(
                    "FORBIDDEN",
                    _mcp.Localize("GlobalCreatureModifyForbidden", "Las criaturas del catálogo global solo pueden ser modificadas por un administrador."),
                    caller.CorrelationId);
            }
            return;
        }

        if (creature.OwnerUserId.Value != caller.UserId && !caller.IsAdmin)
        {
            throw new McpToolErrorException(
                "FORBIDDEN",
                _mcp.Localize("CreatureModifyForbidden", "No tienes permisos para modificar una criatura perteneciente a otro usuario."),
                caller.CorrelationId);
        }
    }

    private TEnum ParseEnumOrThrow<TEnum>(string? value, string paramName, string correlationId)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value) || !Enum.TryParse<TEnum>(value.Trim(), ignoreCase: true, out var parsed))
        {
            throw new McpToolErrorException(
                "VALIDATION_ERROR",
                _mcp.Localize("Mcp.InvalidEnumValue", "Valor '{0}' no válido para el parámetro '{1}'.", value ?? string.Empty, paramName),
                correlationId);
        }
        return parsed;
    }

    private static Creature BuildCreatureEntity(CreateCreatureRequestDto dto, Guid? ownerUserId)
    {
        return new Creature(
            dto.Name,
            dto.Size,
            dto.Type,
            dto.Alignment,
            dto.ChallengeRating,
            dto.SpeedFeet,
            new AbilityScores(dto.Strength, dto.Dexterity, dto.Constitution, dto.Intelligence, dto.Wisdom, dto.Charisma),
            new HitPoints(dto.MaxHitPoints),
            new ArmorClass(dto.ArmorClassBase, dto.ShieldBonus, dto.AllowsDexterityModifier, dto.MaxDexterityModifier),
            ownerUserId: ownerUserId);
    }

    private static void ApplyDefensesAndActions(
        Creature creature,
        CreateCreatureRequestDto dto,
        bool replaceActions)
    {
        if (dto.DamageResistances != null || dto.DamageVulnerabilities != null || dto.DamageImmunities != null)
        {
            creature.ConfigureDamageDefenses(
                dto.DamageResistances,
                dto.DamageVulnerabilities,
                dto.DamageImmunities);
        }

        if (dto.AttacksPerTurn is >= 1 and <= 10)
        {
            creature.SetAttacksPerTurn(dto.AttacksPerTurn);
        }

        if (dto.Actions is { Count: > 0 })
        {
            if (replaceActions)
            {
                creature.ClearActions();
            }

            foreach (var actionReq in dto.Actions)
            {
                var formula = string.IsNullOrWhiteSpace(actionReq.DamageFormula)
                    ? string.Empty
                    : (!actionReq.IsAttack && actionReq.DamageFormula.Trim() == "0" ? string.Empty : actionReq.DamageFormula.Trim());

                var action = new Action(
                    creatureId: creature.Id,
                    name: actionReq.Name.Trim(),
                    type: actionReq.Type,
                    description: actionReq.Description ?? string.Empty,
                    isAttack: actionReq.IsAttack,
                    reachOrRangeFeet: Math.Max(0, actionReq.ReachOrRangeFeet),
                    damageFormula: formula,
                    damageType: string.IsNullOrEmpty(formula) ? null : actionReq.DamageType,
                    attackModifierAbility: actionReq.IsAttack ? actionReq.AttackModifierAbility : null);

                creature.AddAction(action);
            }
        }
    }
}
