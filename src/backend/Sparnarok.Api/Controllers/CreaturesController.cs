using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.ValueObjects;
using Action = Sparnarok.Api.Domain.Entities.Action;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Provee operaciones CRUD y gestión táctica para Criaturas de D&amp;D 5e (2024).
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Produces("application/json")]
public class CreaturesController : ControllerBase
{
    private readonly ICreatureRepository _creatureRepository;
    private readonly IWeaponMasteryRepository _masteryRepository;
    private readonly IValidator<CreateCreatureRequestDto> _createValidator;
    private readonly IValidator<UpdateCreatureRequestDto> _updateValidator;
    private readonly IValidator<CreateActionRequestDto> _actionValidator;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly Sparnarok.Api.Infrastructure.Persistence.SparnarokDbContext? _context;
    private readonly IDprBaselineService _dprBaselineService;
    private readonly ICreatureSearchService? _creatureSearchService;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="CreaturesController"/>.
    /// </summary>
    public CreaturesController(
        ICreatureRepository creatureRepository,
        IWeaponMasteryRepository masteryRepository,
        IValidator<CreateCreatureRequestDto> createValidator,
        IValidator<UpdateCreatureRequestDto> updateValidator,
        IValidator<CreateActionRequestDto> actionValidator,
        IStringLocalizer<SharedResource> localizer,
        Sparnarok.Api.Infrastructure.Persistence.SparnarokDbContext? context = null,
        IDprBaselineService? dprBaselineService = null,
        ICreatureSearchService? creatureSearchService = null)
    {
        _creatureRepository = creatureRepository;
        _masteryRepository = masteryRepository;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _actionValidator = actionValidator;
        _localizer = localizer;
        _context = context;
        _dprBaselineService = dprBaselineService ?? new Sparnarok.Api.Infrastructure.Services.DprBaselineService();
        _creatureSearchService = creatureSearchService;
    }


    /// <summary>Límite máximo de criaturas por lote en importación masiva (<c>POST /api/v1/creatures/bulk</c>).</summary>
    public const int MaxBulkCreaturesPerRequest = 200;

    /// <summary>
    /// Lista todas las criaturas registradas en el Códice o ejecuta búsqueda bajo demanda con Lazy Ingestion desde Open5e.
    /// Soporta paginación opcional mediante <paramref name="page"/> y <paramref name="pageSize"/> (exponiendo <c>X-Total-Count</c>).
    /// </summary>
    /// <param name="search">Término de búsqueda opcional (ej. 'dragon', 'goblin', 'beholder').</param>
    /// <param name="page">Número de página opcional (1-based).</param>
    /// <param name="pageSize">Cantidad de resultados por página opcional (1 a 500, por defecto 100 si se especifica page).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Retorna la lista de criaturas.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CreatureResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<CreatureResponseDto>>> GetAll(
        [FromQuery] string? search,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(search) && search.Trim().Length > 100)
        {
            ModelState.AddModelError(nameof(search), _localizer.Localize("Validation.SearchQueryMaxLength", "El término de búsqueda no puede exceder los 100 caracteres."));
            return ValidationProblem(ModelState);
        }

        if (page.HasValue && page.Value < 1)
        {
            ModelState.AddModelError(nameof(page), _localizer.Localize("Validation.PageOutOfRange", "El número de página debe ser mayor o igual a 1."));
            return ValidationProblem(ModelState);
        }

        if (pageSize.HasValue && (pageSize.Value < 1 || pageSize.Value > 500))
        {
            ModelState.AddModelError(nameof(pageSize), _localizer.Localize("Validation.PageSizeOutOfRange", "El tamaño de página debe estar entre 1 y 500."));
            return ValidationProblem(ModelState);
        }

        var currentUserId = User.GetUserId();

        if (!string.IsNullOrWhiteSpace(search) && _creatureSearchService != null)
        {
            var searchResults = await _creatureSearchService.SearchCreaturesAsync(search, currentUserId, ct);
            return Ok(searchResults);
        }

        if (page.HasValue || pageSize.HasValue)
        {
            var effectivePage = page ?? 1;
            var effectivePageSize = pageSize ?? 100;
            var (pagedCreatures, totalCount) = await _creatureRepository.GetPagedAsync(currentUserId, effectivePage, effectivePageSize, ct);
            Response.Headers["X-Total-Count"] = totalCount.ToString();
            return Ok(pagedCreatures.Select(CreatureResponseDto.FromEntity).ToList());
        }

        var creatures = await _creatureRepository.GetAllAsync(currentUserId, ct);
        var dtos = creatures.Select(CreatureResponseDto.FromEntity).ToList();
        return Ok(dtos);
    }

    /// <summary>
    /// Obtiene una criatura por su identificador único.
    /// </summary>
    /// <param name="id">Identificador único de la criatura.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Retorna la criatura solicitada.</response>
    /// <response code="404">Si la criatura no existe.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(CreatureResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CreatureResponseDto>> GetById(Guid id, CancellationToken ct)
    {
        var currentUserId = User.GetUserId();
        var creature = await _creatureRepository.GetByIdAsync(id, currentUserId, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", id);
        }

        return Ok(CreatureResponseDto.FromEntity(creature));
    }

    /// <summary>
    /// Registra una nueva criatura en el Códice de Sparnarok.
    /// </summary>
    /// <param name="request">Datos de creación de la criatura.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="201">Retorna la criatura creada exitosamente con su cabecera Location.</response>
    /// <response code="400">Si los datos provistos violan las reglas canónicas de D&amp;D 5e.</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    [Authorize]
    [HttpPost]
    [ProducesResponseType(typeof(CreatureResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CreatureResponseDto>> Create(
        [FromBody] CreateCreatureRequestDto request,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var validationResult = await _createValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        if (await _creatureRepository.ExistsByNameAsync(request.Name, userId.Value, excludeCreatureId: null, ct))
        {
            return this.ConflictProblem(
                _localizer,
                "CreatureDuplicateTitle", "Criatura duplicada",
                "CreatureDuplicateDetail", "Ya existe una criatura llamada '{0}' en este Bestiario.",
                request.Name.Trim());
        }

        var abilityScores = new AbilityScores(
            request.Strength,
            request.Dexterity,
            request.Constitution,
            request.Intelligence,
            request.Wisdom,
            request.Charisma);

        var hitPoints = new HitPoints(request.MaxHitPoints);

        var armorClass = new ArmorClass(
            request.ArmorClassBase,
            request.ShieldBonus,
            request.AllowsDexterityModifier,
            request.MaxDexterityModifier);

        var creature = new Creature(
            request.Name,
            request.Size,
            request.Type,
            request.Alignment,
            request.ChallengeRating,
            request.SpeedFeet,
            abilityScores,
            hitPoints,
            armorClass,
            ownerUserId: userId.Value);

        ApplyDefensesAndActions(creature, request, replaceActions: false);

        await _creatureRepository.AddAsync(creature, ct);
        await _creatureRepository.SaveChangesAsync(ct);

        var responseDto = CreatureResponseDto.FromEntity(creature);
        return CreatedAtAction(nameof(GetById), new { id = creature.Id }, responseDto);
    }

    /// <summary>
    /// Importa un lote de criaturas propias en una sola transacción (máx. 200 por solicitud),
    /// validando cada ítem de forma independiente para tolerar errores parciales y protegido por rate limiting.
    /// </summary>
    [Authorize]
    [EnableRateLimiting("BulkImportPerUser")]
    [RequestSizeLimit(2 * 1024 * 1024)]
    [HttpPost("bulk")]
    [ProducesResponseType(typeof(BulkImportCreaturesResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<BulkImportCreaturesResponseDto>> CreateBulk(
        [FromBody] BulkImportCreaturesRequestDto? request,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        if (request?.Creatures is null || request.Creatures.Count == 0)
        {
            return this.BadRequestProblem(
                _localizer,
                "Import.BatchEmptyTitle", "Lote de importación vacío",
                "Import.BatchEmptyDetail", "Debes incluir al menos una criatura en el lote a importar.");
        }

        if (request.Creatures.Count > MaxBulkCreaturesPerRequest)
        {
            return this.BadRequestProblem(
                _localizer,
                "Import.BatchLimitExceededTitle", "Límite de lote excedido",
                "Import.BatchLimitExceededDetail", "Cada solicitud admite como máximo {0} criaturas. Divide el archivo en lotes más pequeños.",
                MaxBulkCreaturesPerRequest);
        }

        var errors = new List<string>();
        var validItems = new List<CreateCreatureRequestDto>();

        for (int i = 0; i < request.Creatures.Count; i++)
        {
            var item = request.Creatures[i];
            if (item is null)
            {
                errors.Add($"#{i + 1}: Registro nulo.");
                continue;
            }

            var validation = await _createValidator.ValidateAsync(item, ct);
            if (!validation.IsValid)
            {
                var joined = string.Join("; ", validation.Errors.Select(e => e.ErrorMessage));
                errors.Add($"#{i + 1} ('{item.Name}'): {joined}");
                continue;
            }

            validItems.Add(item);
        }

        if (validItems.Count == 0)
        {
            return Ok(new BulkImportCreaturesResponseDto(
                Processed: request.Creatures.Count,
                Inserted: 0,
                Failed: errors.Count,
                Errors: errors,
                Creatures: Array.Empty<CreatureResponseDto>(),
                Updated: 0));
        }

        var candidateNames = validItems
            .Select(v => v.Name.Trim().ToLowerInvariant())
            .Distinct()
            .ToList();

        var existingCreatures = await _creatureRepository.GetByNamesForOwnerAsync(candidateNames, userId.Value, ct)
            ?? Array.Empty<Creature>();
        var lookup = new Dictionary<string, Creature>(StringComparer.OrdinalIgnoreCase);
        foreach (var existing in existingCreatures)
        {
            lookup.TryAdd(existing.Name.Trim(), existing);
        }

        int insertedCount = 0;
        int updatedCount = 0;
        var affectedById = new Dictionary<Guid, Creature>();

        foreach (var item in validItems)
        {
            var trimmedName = item.Name.Trim();
            var abilities = new AbilityScores(item.Strength, item.Dexterity, item.Constitution, item.Intelligence, item.Wisdom, item.Charisma);
            var hp = new HitPoints(item.MaxHitPoints);
            var ac = new ArmorClass(item.ArmorClassBase, item.ShieldBonus, item.AllowsDexterityModifier, item.MaxDexterityModifier);

            if (lookup.TryGetValue(trimmedName, out var existing))
            {
                existing.UpdateStatistics(
                    trimmedName,
                    item.Size,
                    item.Type,
                    item.Alignment,
                    item.ChallengeRating,
                    item.SpeedFeet,
                    abilities,
                    hp,
                    ac);
                ApplyDefensesAndActions(existing, item, replaceActions: item.Actions is { Count: > 0 });
                updatedCount++;
                affectedById[existing.Id] = existing;
            }
            else
            {
                var creature = new Creature(
                    trimmedName,
                    item.Size,
                    item.Type,
                    item.Alignment,
                    item.ChallengeRating,
                    item.SpeedFeet,
                    abilities,
                    hp,
                    ac,
                    ownerUserId: userId.Value);

                ApplyDefensesAndActions(creature, item, replaceActions: false);

                await _creatureRepository.AddAsync(creature, ct);
                lookup[trimmedName] = creature;
                insertedCount++;
                affectedById[creature.Id] = creature;
            }
        }

        if (insertedCount > 0 || updatedCount > 0)
        {
            await _creatureRepository.SaveChangesAsync(ct);
        }

        var response = new BulkImportCreaturesResponseDto(
            Processed: request.Creatures.Count,
            Inserted: insertedCount,
            Failed: errors.Count,
            Errors: errors,
            Creatures: affectedById.Values.Select(CreatureResponseDto.FromEntity).ToList(),
            Updated: updatedCount);

        return Ok(response);
    }

    private static void ApplyDefensesAndActions(
        Creature creature,
        CreateCreatureRequestDto request,
        bool replaceActions)
    {
        if (request.DamageResistances != null || request.DamageVulnerabilities != null || request.DamageImmunities != null)
        {
            creature.ConfigureDamageDefenses(
                request.DamageResistances,
                request.DamageVulnerabilities,
                request.DamageImmunities);
        }

        if (request.AttacksPerTurn is >= 1 and <= 10)
        {
            creature.SetAttacksPerTurn(request.AttacksPerTurn);
        }

        if (request.Actions is { Count: > 0 })
        {
            if (replaceActions)
            {
                creature.ClearActions();
            }

            foreach (var actionReq in request.Actions)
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

    /// <summary>
    /// Registra un nuevo perfil de combatiente customizado (Personaje de Jugador / Héroe)
    /// utilizando estadísticas finales directas sin requerir un motor completo de creación de personajes.
    /// </summary>
    /// <param name="request">Estadísticas finales del héroe (Nombre, HP, CA final y atributos).</param>
    /// <param name="customValidator">Validador de reglas para perfil de héroe custom.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="201">Retorna el héroe creado con IsPlayerCharacter = true.</response>
    /// <response code="400">Si los datos provistos violan las validaciones del perfil.</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    [Authorize]
    [HttpPost("custom")]
    [ProducesResponseType(typeof(CreatureResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CreatureResponseDto>> CreateCustomHero(
        [FromBody] CreateCustomHeroRequestDto request,
        [FromServices] IValidator<CreateCustomHeroRequestDto> customValidator,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var validationResult = await customValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        if (await _creatureRepository.ExistsByNameAsync(request.Name, userId.Value, excludeCreatureId: null, ct))
        {
            return this.ConflictProblem(
                _localizer,
                "CreatureDuplicateTitle", "Criatura duplicada",
                "CreatureDuplicateDetail", "Ya existe una criatura llamada '{0}' en este Bestiario.",
                request.Name.Trim());
        }

        var abilityScores = new AbilityScores(
            request.Strength,
            request.Dexterity,
            request.Constitution,
            request.Intelligence,
            request.Wisdom,
            request.Charisma);

        var hitPoints = new HitPoints(request.MaxHitPoints, request.MaxHitPoints);

        // La CA provista es la CA final calculada del héroe
        var armorClass = new ArmorClass(
            request.ArmorClass,
            shieldBonus: 0,
            allowsDexterityModifier: false);

        int level = request.Level is >= 1 and <= 20 ? request.Level : 1;
        double? expectedDpr = request.ExpectedDpr;
        if (!expectedDpr.HasValue && !string.IsNullOrWhiteSpace(request.Archetype))
        {
            expectedDpr = _dprBaselineService.GetExpectedDpr(request.Archetype, level);
        }

        var creature = new Creature(
            request.Name,
            CreatureSize.Medium,
            CreatureType.Humanoid,
            "Heroic",
            challengeRating: 1,
            speedFeet: request.SpeedFeet > 0 ? request.SpeedFeet : 30,
            abilityScores: abilityScores,
            hitPoints: hitPoints,
            armorClass: armorClass,
            isPlayerCharacter: true,
            level: level,
            expectedDpr: expectedDpr,
            archetype: request.Archetype,
            ownerUserId: userId.Value);

        creature.SetCharacterSheetJson(CharacterSheetProfileDto.Serialize(request.CharacterSheet));

        // Acción de ataque principal del héroe
        var attackName = string.IsNullOrWhiteSpace(request.AttackName)
            ? (!string.IsNullOrWhiteSpace(request.Archetype) ? $"Ataque de {request.Archetype}" : "Ataque Principal")
            : request.AttackName.Trim();
        var damageFormula = string.IsNullOrWhiteSpace(request.DamageFormula) ? "1d8" : request.DamageFormula.Trim();

        var primaryAttack = new Action(
            creature.Id,
            attackName,
            ActionType.Action,
            $"Ataque estándar del héroe {creature.Name}.",
            isAttack: true,
            reachOrRangeFeet: 5,
            damageFormula: damageFormula,
            damageType: DamageType.Slashing,
            attackModifierAbility: request.AttackModifierAbility);

        creature.AddAction(primaryAttack);


        await _creatureRepository.AddAsync(creature, ct);
        await _creatureRepository.SaveChangesAsync(ct);

        var responseDto = CreatureResponseDto.FromEntity(creature);
        return CreatedAtAction(nameof(GetById), new { id = creature.Id }, responseDto);
    }

    /// <summary>
    /// Crea o actualiza (upsert) un perfil de Héroe Custom (PC) del usuario autenticado buscando por nombre
    /// (insensible a mayúsculas). Accesible para cualquier usuario autenticado en la app web y vía PAT (<c>bestiary:write</c>).
    /// </summary>
    [Authorize]
    [HttpPost("custom/upsert")]
    [ProducesResponseType(typeof(UpsertCustomHeroResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(UpsertCustomHeroResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UpsertCustomHeroResponseDto>> UpsertCustomHero(
        [FromBody] CreateCustomHeroRequestDto request,
        [FromServices] IValidator<CreateCustomHeroRequestDto> customValidator,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var validationResult = await customValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var trimmedName = request.Name.Trim();
        var normalizedLower = trimmedName.ToLowerInvariant();
        var matchingOwned = await _creatureRepository.GetByNamesForOwnerAsync(new[] { normalizedLower }, userId.Value, ct)
            ?? Array.Empty<Creature>();

        var abilityScores = new AbilityScores(
            request.Strength,
            request.Dexterity,
            request.Constitution,
            request.Intelligence,
            request.Wisdom,
            request.Charisma);

        int level = request.Level is >= 1 and <= 20 ? request.Level : 1;
        int speedFeet = request.SpeedFeet > 0 ? request.SpeedFeet : 30;
        double? expectedDpr = request.ExpectedDpr;
        if (!expectedDpr.HasValue && !string.IsNullOrWhiteSpace(request.Archetype))
        {
            expectedDpr = _dprBaselineService.GetExpectedDpr(request.Archetype, level);
        }

        var existingHero = matchingOwned.FirstOrDefault(c => c.IsPlayerCharacter);
        if (existingHero is not null)
        {
            existingHero.UpdateCustomHeroProfile(
                trimmedName,
                request.MaxHitPoints,
                request.ArmorClass,
                speedFeet,
                abilityScores,
                level,
                expectedDpr,
                request.Archetype);

            if (request.CharacterSheet is not null)
            {
                existingHero.SetCharacterSheetJson(CharacterSheetProfileDto.Serialize(request.CharacterSheet));
            }

            if (existingHero.Actions.Count == 0)
            {
                var attackName = string.IsNullOrWhiteSpace(request.AttackName)
                    ? (!string.IsNullOrWhiteSpace(request.Archetype) ? $"Ataque de {request.Archetype}" : "Ataque Principal")
                    : request.AttackName.Trim();
                var damageFormula = string.IsNullOrWhiteSpace(request.DamageFormula) ? "1d8" : request.DamageFormula.Trim();

                var primaryAttack = new Action(
                    existingHero.Id,
                    attackName,
                    ActionType.Action,
                    $"Ataque estándar del héroe {existingHero.Name}.",
                    isAttack: true,
                    reachOrRangeFeet: 5,
                    damageFormula: damageFormula,
                    damageType: DamageType.Slashing,
                    attackModifierAbility: request.AttackModifierAbility);

                existingHero.AddAction(primaryAttack);
                await _creatureRepository.AddActionAsync(primaryAttack, ct);
            }

            await _creatureRepository.SaveChangesAsync(ct);
            return Ok(new UpsertCustomHeroResponseDto("updated", CreatureResponseDto.FromEntity(existingHero)));
        }

        if (matchingOwned.Count > 0)
        {
            return this.ConflictProblem(
                _localizer,
                "CreatureDuplicateTitle", "Criatura duplicada",
                "CreatureDuplicateDetail", "Ya existe una criatura llamada '{0}' en este Bestiario.",
                trimmedName);
        }

        var creature = new Creature(
            trimmedName,
            CreatureSize.Medium,
            CreatureType.Humanoid,
            "Heroic",
            challengeRating: 1,
            speedFeet: speedFeet,
            abilityScores: abilityScores,
            hitPoints: new HitPoints(request.MaxHitPoints, request.MaxHitPoints),
            armorClass: new ArmorClass(request.ArmorClass, shieldBonus: 0, allowsDexterityModifier: false),
            isPlayerCharacter: true,
            level: level,
            expectedDpr: expectedDpr,
            archetype: request.Archetype,
            ownerUserId: userId.Value);

        creature.SetCharacterSheetJson(CharacterSheetProfileDto.Serialize(request.CharacterSheet));

        var newAttackName = string.IsNullOrWhiteSpace(request.AttackName)
            ? (!string.IsNullOrWhiteSpace(request.Archetype) ? $"Ataque de {request.Archetype}" : "Ataque Principal")
            : request.AttackName.Trim();
        var newDamageFormula = string.IsNullOrWhiteSpace(request.DamageFormula) ? "1d8" : request.DamageFormula.Trim();

        var newPrimaryAttack = new Action(
            creature.Id,
            newAttackName,
            ActionType.Action,
            $"Ataque estándar del héroe {creature.Name}.",
            isAttack: true,
            reachOrRangeFeet: 5,
            damageFormula: newDamageFormula,
            damageType: DamageType.Slashing,
            attackModifierAbility: request.AttackModifierAbility);

        creature.AddAction(newPrimaryAttack);

        await _creatureRepository.AddAsync(creature, ct);
        await _creatureRepository.SaveChangesAsync(ct);

        return StatusCode(
            StatusCodes.Status201Created,
            new UpsertCustomHeroResponseDto("created", CreatureResponseDto.FromEntity(creature)));
    }

    /// <summary>
    /// Actualiza los atributos base, salud y armadura de una criatura existente.
    /// </summary>
    /// <param name="id">Identificador único de la criatura.</param>
    /// <param name="request">Datos a actualizar.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Retorna la criatura con sus datos actualizados.</response>
    /// <response code="400">Si los datos no son válidos.</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    /// <response code="403">Si la criatura pertenece a otro usuario.</response>
    /// <response code="404">Si la criatura no existe.</response>
    [Authorize]
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(CreatureResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CreatureResponseDto>> Update(
        Guid id,
        [FromBody] UpdateCreatureRequestDto request,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var validationResult = await _updateValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(id, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", id);
        }

        var forbiddenResult = ValidateCreatureMutationAccess(creature, userId.Value, "Modify");
        if (forbiddenResult is not null)
        {
            return forbiddenResult;
        }

        if (await _creatureRepository.ExistsByNameAsync(request.Name, creature.OwnerUserId, excludeCreatureId: creature.Id, ct))
        {
            return this.ConflictProblem(
                _localizer,
                "CreatureDuplicateTitle", "Criatura duplicada",
                "CreatureDuplicateDetail", "Ya existe una criatura llamada '{0}' en este Bestiario.",
                request.Name.Trim());
        }

        var newAbilities = new AbilityScores(
            request.Strength,
            request.Dexterity,
            request.Constitution,
            request.Intelligence,
            request.Wisdom,
            request.Charisma);

        var newHp = new HitPoints(request.MaxHitPoints, Math.Min(creature.HitPoints.Current, request.MaxHitPoints));

        var newAc = new ArmorClass(
            request.ArmorClassBase,
            request.ShieldBonus,
            request.AllowsDexterityModifier,
            request.MaxDexterityModifier);

        creature.UpdateStatistics(
            request.Name,
            request.Size,
            request.Type,
            request.Alignment,
            request.ChallengeRating,
            request.SpeedFeet,
            newAbilities,
            newHp,
            newAc);

        await _creatureRepository.SaveChangesAsync(ct);

        return Ok(CreatureResponseDto.FromEntity(creature));
    }

    /// <summary>
    /// Elimina una criatura y sus acciones asociadas del Códice.
    /// </summary>
    /// <param name="id">Identificador único de la criatura.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="204">Criatura eliminada exitosamente.</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    /// <response code="403">Si la criatura pertenece a otro usuario.</response>
    /// <response code="404">Si la criatura no existe.</response>
    [Authorize]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(id, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", id);
        }

        var forbiddenResult = ValidateCreatureMutationAccess(creature, userId.Value, "Delete");
        if (forbiddenResult is not null)
        {
            return forbiddenResult;
        }

        await _creatureRepository.DeleteAsync(creature, ct);
        await _creatureRepository.SaveChangesAsync(ct);

        return NoContent();
    }

    /// <summary>
    /// Agrega una acción o ataque táctico a la criatura especificada.
    /// </summary>
    /// <param name="id">Identificador de la criatura.</param>
    /// <param name="request">Datos de la acción a incorporar.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="201">Acción creada e incorporada exitosamente.</response>
    /// <response code="400">Si los datos de la acción no son válidos.</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    /// <response code="403">Si la criatura pertenece a otro usuario.</response>
    /// <response code="404">Si la criatura o la maestría asociada no existen.</response>
    [Authorize]
    [HttpPost("{id:guid}/actions")]
    [ProducesResponseType(typeof(ActionResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ActionResponseDto>> AddAction(
        Guid id,
        [FromBody] CreateActionRequestDto request,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var validationResult = await _actionValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(id, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", id);
        }

        var forbiddenResult = ValidateCreatureMutationAccess(creature, userId.Value, "Modify");
        if (forbiddenResult is not null)
        {
            return forbiddenResult;
        }

        var trimmedActionName = request.Name.Trim();
        if (creature.Actions.Any(a => string.Equals(a.Name.Trim(), trimmedActionName, StringComparison.OrdinalIgnoreCase)))
        {
            return this.ConflictProblem(
                _localizer,
                "ActionDuplicateTitle", "Acción duplicada",
                "ActionDuplicateDetail", "La criatura ya posee una acción llamada '{0}'.",
                trimmedActionName);
        }

        WeaponMastery? associatedMastery = null;
        if (request.AssociatedMasteryId.HasValue)
        {
            associatedMastery = await _masteryRepository.GetByIdAsync(request.AssociatedMasteryId.Value, ct);
            if (associatedMastery is null)
            {
                return this.NotFoundProblem(_localizer, "MasteryNotFound", "Maestría no encontrada", "MasteryNotFoundDetail", "No se encontró la maestría con id '{0}'.", request.AssociatedMasteryId.Value);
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
            associatedMastery);

        creature.AddAction(action);
        await _creatureRepository.AddActionAsync(action, ct);
        await _creatureRepository.SaveChangesAsync(ct);

        return StatusCode(StatusCodes.Status201Created, ActionResponseDto.FromEntity(action));
    }

    /// <summary>
    /// Elimina una acción específica de la criatura.
    /// </summary>
    /// <param name="id">Identificador de la criatura.</param>
    /// <param name="actionId">Identificador de la acción a remover.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="204">Acción eliminada exitosamente.</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    /// <response code="403">Si la criatura pertenece a otro usuario.</response>
    /// <response code="404">Si la criatura no existe.</response>
    [Authorize]
    [HttpDelete("{id:guid}/actions/{actionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveAction(Guid id, Guid actionId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(id, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", id);
        }

        var forbiddenResult = ValidateCreatureMutationAccess(creature, userId.Value, "Modify");
        if (forbiddenResult is not null)
        {
            return forbiddenResult;
        }

        creature.RemoveAction(actionId);
        await _creatureRepository.SaveChangesAsync(ct);

        return NoContent();
    }

    /// <summary>
    /// Enseña una propiedad de maestría de armas (Weapon Mastery 2024) a la criatura.
    /// </summary>
    /// <param name="id">Identificador de la criatura.</param>
    /// <param name="masteryId">Identificador de la maestría.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Maestría aprendida exitosamente.</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    /// <response code="403">Si la criatura pertenece a otro usuario.</response>
    /// <response code="404">Si la criatura o la maestría no existen.</response>
    [Authorize]
    [HttpPost("{id:guid}/masteries/{masteryId:guid}")]
    [ProducesResponseType(typeof(CreatureResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CreatureResponseDto>> LearnMastery(Guid id, Guid masteryId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(id, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", id);
        }

        var forbiddenResult = ValidateCreatureMutationAccess(creature, userId.Value, "Modify");
        if (forbiddenResult is not null)
        {
            return forbiddenResult;
        }

        var mastery = await _masteryRepository.GetByIdAsync(masteryId, ct);
        if (mastery is null)
        {
            return this.NotFoundProblem(_localizer, "MasteryNotFound", "Maestría no encontrada", "MasteryNotFoundDetail", "No se encontró la maestría con id '{0}'.", masteryId);
        }

        creature.LearnWeaponMastery(mastery);
        await _creatureRepository.SaveChangesAsync(ct);

        return Ok(CreatureResponseDto.FromEntity(creature));
    }

    /// <summary>
    /// Equipa o desequipa una armadura corporal y/o un escudo en una criatura existente, recalculando su CA dinámica.
    /// </summary>
    /// <param name="id">Identificador único de la criatura.</param>
    /// <param name="armorId">ID de la armadura a equipar (o Guid.Empty / null para desequipar o no modificar).</param>
    /// <param name="shieldId">ID del escudo a equipar (o Guid.Empty / null para desequipar o no modificar).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Criatura con el equipamiento actualizado y su CA dinámica calculada.</response>
    /// <response code="401">Si el usuario no está autenticado.</response>
    /// <response code="403">Si la criatura pertenece a otro usuario.</response>
    /// <response code="404">Si la criatura, armadura o escudo no existen.</response>
    [Authorize]
    [HttpPost("{id:guid}/equip")]
    [ProducesResponseType(typeof(CreatureResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CreatureResponseDto>> Equip(
        Guid id,
        [FromQuery] Guid? armorId,
        [FromQuery] Guid? shieldId,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        if (_context == null)
        {
            return StatusCode(StatusCodes.Status501NotImplemented, new ProblemDetails
            {
                Title = _localizer.Localize("Errors.NotImplementedTitle", "Operación no soportada"),
                Detail = _localizer.Localize("Errors.DatabaseContextNotConfiguredDetail", "Contexto de base de datos no configurado."),
                Status = StatusCodes.Status501NotImplemented
            });
        }

        var creature = await _context.Creatures
            .Include(c => c.Actions).ThenInclude(a => a.AssociatedMastery)
            .Include(c => c.KnownMasteries)
            .Include(c => c.EquippedArmor)
            .Include(c => c.EquippedShield)
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", id);
        }

        var forbiddenResult = ValidateCreatureMutationAccess(creature, userId.Value, "Equip");
        if (forbiddenResult is not null)
        {
            return forbiddenResult;
        }

        if (armorId.HasValue)
        {
            if (armorId.Value == Guid.Empty)
            {
                creature.UnequipArmor();
            }
            else
            {
                var armor = await _context.Armors.FirstOrDefaultAsync(a => a.Id == armorId.Value, ct);
                if (armor is null)
                {
                    return this.NotFoundProblem(_localizer, "ArmorNotFound", "Armadura no encontrada", "ArmorNotFoundDetail", "No se encontró la armadura con id '{0}'.", armorId.Value);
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
                var shield = await _context.Armors.FirstOrDefaultAsync(a => a.Id == shieldId.Value, ct);
                if (shield is null)
                {
                    return this.NotFoundProblem(_localizer, "ShieldNotFound", "Escudo no encontrado", "ShieldNotFoundDetail", "No se encontró el escudo con id '{0}'.", shieldId.Value);
                }
                creature.EquipShield(shield);
            }
        }

        await _context.SaveChangesAsync(ct);
        return Ok(CreatureResponseDto.FromEntity(creature));
    }

    private ObjectResult? ValidateCreatureMutationAccess(Creature creature, Guid userId, string actionKind)
    {
        if (User.IsInRole("Admin"))
        {
            return null;
        }

        if (!creature.OwnerUserId.HasValue)
        {
            var globalKey = actionKind switch
            {
                "Delete" => "GlobalCreatureDeleteForbidden",
                "Equip" => "GlobalCreatureEquipForbidden",
                _ => "GlobalCreatureModifyForbidden"
            };

            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = _localizer["AccessDeniedTitle"],
                Status = StatusCodes.Status403Forbidden,
                Detail = _localizer[globalKey]
            });
        }

        if (creature.OwnerUserId.Value != userId)
        {
            var ownerKey = actionKind switch
            {
                "Delete" => "CreatureDeleteForbidden",
                "Equip" => "CreatureEquipForbidden",
                _ => "CreatureModifyForbidden"
            };

            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = _localizer["AccessDeniedTitle"],
                Status = StatusCodes.Status403Forbidden,
                Detail = _localizer[ownerKey]
            });
        }

        return null;
    }
}
