using System.ComponentModel;
using FluentValidation;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;

namespace Sparnarok.Api.Mcp.Tools;

/// <summary>
/// Herramientas MCP para gestión de Encuentros, Alijo Compartido (Party Stash + Fondos con SignalR)
/// y Simulación Táctica de Combate de Montecarlo.
/// </summary>
[McpServerToolType]
public sealed class PartyAndSimulationMcpTools
{
    private const int MaxMcpMontecarloIterations = 5_000;

    private readonly IMcpToolExecutionHelper _mcp;
    private readonly IPartyRepository _partyRepository;
    private readonly IEncounterRepository _encounterRepository;
    private readonly ICreatureRepository _creatureRepository;
    private readonly IStashNotificationService _stashNotifications;
    private readonly IMontecarloSimulationService _montecarloService;
    private readonly IValidator<CreateEncounterRequestDto> _createEncounterValidator;
    private readonly IValidator<CreateStashItemRequest> _createStashItemValidator;
    private readonly IValidator<UpdatePartyFundsRequest> _updateFundsValidator;
    private readonly IValidator<MontecarloRequestDto> _montecarloValidator;

    public PartyAndSimulationMcpTools(
        IMcpToolExecutionHelper mcp,
        IPartyRepository partyRepository,
        IEncounterRepository encounterRepository,
        ICreatureRepository creatureRepository,
        IStashNotificationService stashNotifications,
        IMontecarloSimulationService montecarloService,
        IValidator<CreateEncounterRequestDto> createEncounterValidator,
        IValidator<CreateStashItemRequest> createStashItemValidator,
        IValidator<UpdatePartyFundsRequest> updateFundsValidator,
        IValidator<MontecarloRequestDto> montecarloValidator)
    {
        _mcp = mcp;
        _partyRepository = partyRepository;
        _encounterRepository = encounterRepository;
        _creatureRepository = creatureRepository;
        _stashNotifications = stashNotifications;
        _montecarloService = montecarloService;
        _createEncounterValidator = createEncounterValidator;
        _createStashItemValidator = createStashItemValidator;
        _updateFundsValidator = updateFundsValidator;
        _montecarloValidator = montecarloValidator;
    }

    private static bool IsPartyMember(Party party, Guid userId) =>
        party.OwnerUserId == userId || party.PartyMembers.Any(m => m.UserId == userId);

    private static bool IsPartyDm(Party party, Guid userId) =>
        party.OwnerUserId == userId ||
        party.PartyMembers.Any(m => m.UserId == userId && string.Equals(m.Role, "DungeonMaster", StringComparison.OrdinalIgnoreCase));

    [McpServerTool(Name = "list_encounters")]
    [Description("Lists saved tactical encounters owned by the user, or all encounters scoped to a specific Party. Requires scope 'parties:read'.")]
    public Task<CallToolResult> ListEncountersAsync(
        [Description("Optional Party GUID to list encounters scoped to that Party.")] Guid? partyId = null,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("list_encounters", McpScopes.PartiesRead, async (caller, token) =>
        {
            IReadOnlyList<Encounter> encounters;
            if (partyId.HasValue)
            {
                var party = await _partyRepository.GetByIdAsync(partyId.Value, token);
                if (party is null)
                {
                    throw new McpToolErrorException(
                        "NOT_FOUND",
                        _mcp.Localize("PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId.Value),
                        caller.CorrelationId);
                }
                if (!IsPartyMember(party, caller.UserId))
                {
                    throw new McpToolErrorException(
                        "FORBIDDEN",
                        _mcp.Localize("NotPartyMemberDetail", "No pertenece a esta Party."),
                        caller.CorrelationId);
                }
                encounters = await _encounterRepository.GetAllByPartyIdAsync(partyId.Value, token);
            }
            else
            {
                encounters = await _encounterRepository.GetAllByUserIdAsync(caller.UserId, token);
            }

            var items = encounters.Select(EncounterResponseDto.FromEntity).ToList();
            return new { count = items.Count, items };
        }, ct);
    }

    [McpServerTool(Name = "create_encounter")]
    [Description("Creates and saves a tactical encounter with one or more creatures from the Bestiary, optionally linked to a Party. Requires scope 'parties:write'.")]
    public Task<CallToolResult> CreateEncounterAsync(
        [Description("Encounter name (e.g. 'Hobgoblin Ambush at the Bridge').")] string name,
        [Description("List of creature GUIDs participating in the encounter.")] IReadOnlyList<Guid> creatureIds,
        [Description("Optional tactical or difficulty notes.")] string? difficultyNotes = null,
        [Description("Optional Party GUID to attach the encounter to.")] Guid? partyId = null,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("create_encounter", McpScopes.PartiesWrite, async (caller, token) =>
        {
            var request = new CreateEncounterRequestDto(
                name,
                difficultyNotes,
                creatureIds?.ToList() ?? new List<Guid>());

            var validation = await _createEncounterValidator.ValidateAsync(request, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            if (partyId.HasValue)
            {
                var party = await _partyRepository.GetByIdAsync(partyId.Value, token);
                if (party is null)
                {
                    throw new McpToolErrorException(
                        "NOT_FOUND",
                        _mcp.Localize("PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId.Value),
                        caller.CorrelationId);
                }
                if (!IsPartyMember(party, caller.UserId))
                {
                    throw new McpToolErrorException(
                        "FORBIDDEN",
                        _mcp.Localize("NotPartyMemberDetail", "No pertenece a esta Party."),
                        caller.CorrelationId);
                }
            }

            var encounter = new Encounter(Guid.NewGuid(), request.Name, caller.UserId, request.DifficultyNotes, partyId);
            foreach (var creatureId in request.CreatureIds.Distinct())
            {
                var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, token);
                if (creature is null || (creature.OwnerUserId.HasValue && creature.OwnerUserId.Value != caller.UserId && !caller.IsAdmin))
                {
                    throw new McpToolErrorException(
                        "NOT_FOUND",
                        _mcp.Localize("CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId),
                        caller.CorrelationId);
                }
                encounter.AddCreature(creature);
            }

            await _encounterRepository.AddAsync(encounter, token);
            await _encounterRepository.SaveChangesAsync(token);

            return EncounterResponseDto.FromEntity(encounter);
        }, ct);
    }

    [McpServerTool(Name = "get_party_stash")]
    [Description("Retrieves a Party's shared Stash inventory, total weight, group funds (CP/SP/EP/GP/PP), and downtime crafting queue. Requires scope 'parties:read'.")]
    public Task<CallToolResult> GetPartyStashAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("get_party_stash", McpScopes.PartiesRead, async (caller, token) =>
        {
            var party = await _partyRepository.GetByIdWithDetailsAsync(partyId, token);
            if (party is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId),
                    caller.CorrelationId);
            }

            if (!IsPartyMember(party, caller.UserId))
            {
                throw new McpToolErrorException(
                    "FORBIDDEN",
                    _mcp.Localize("NotPartyMemberDetail", "No pertenece a esta Party."),
                    caller.CorrelationId);
            }

            var items = party.StashItems.Select(StashItemResponseDto.FromEntity).ToList();
            var funds = PartyFundDto.FromEntity(party);
            var craftingQueue = (await _partyRepository.GetCraftingQueueAsync(partyId, token))
                .Select(CraftingQueueItemDto.FromEntity)
                .ToList();

            return new PartyStashResponseDto(party.Id, party.Name, party.TotalStashWeight, items, funds, craftingQueue);
        }, ct);
    }

    [McpServerTool(Name = "add_stash_item")]
    [Description("Adds a loot or equipment item to a Party's shared Stash and broadcasts the update in real time via SignalR. Requires scope 'parties:write'.")]
    public Task<CallToolResult> AddStashItemAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Item name (e.g. 'Potion of Healing', 'Bag of Holding').")] string name,
        [Description("Quantity (>= 1).")] int quantity = 1,
        [Description("Unit weight in pounds (>= 0).")] decimal weight = 0,
        [Description("Optional item description or magical properties.")] string? description = null,
        [Description("Item rarity (Common, Uncommon, Rare, Very Rare, Legendary, Artifact, None).")] string? rarity = "Common",
        [Description("Item type (Weapon, Armor, Wondrous Item, Potion, Adventuring Gear, etc.).")] string? itemType = "Adventuring Gear",
        [Description("Whether the item is identified (default true).")] bool isIdentified = true,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("add_stash_item", McpScopes.PartiesWrite, async (caller, token) =>
        {
            var request = new CreateStashItemRequest(
                name,
                quantity,
                weight,
                description,
                rarity,
                itemType,
                IsOfficialSrd: false,
                ReferenceIndex: null,
                AssignedCreatureId: null,
                IsIdentified: isIdentified);

            var validation = await _createStashItemValidator.ValidateAsync(request, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            var party = await _partyRepository.GetByIdWithDetailsAsync(partyId, token);
            if (party is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId),
                    caller.CorrelationId);
            }

            if (!IsPartyMember(party, caller.UserId))
            {
                throw new McpToolErrorException(
                    "FORBIDDEN",
                    _mcp.Localize("NotPartyMemberDetail", "No pertenece a esta Party."),
                    caller.CorrelationId);
            }

            var item = new StashItem(
                Guid.NewGuid(),
                party.Id,
                request.Name,
                request.Quantity,
                request.Weight,
                request.Description ?? string.Empty,
                request.Rarity ?? "Common",
                request.ItemType ?? "Adventuring Gear",
                request.IsOfficialSrd,
                request.ReferenceIndex,
                request.AssignedCreatureId,
                request.IsIdentified);

            await _partyRepository.AddStashItemAsync(item, token);

            var log = new StashActivityLog(
                Guid.NewGuid(),
                party.Id,
                caller.UserId,
                caller.Principal.GetDisplayName(),
                "ItemAdded",
                $"Añadido {item.Quantity}x {item.Name} al alijo (vía MCP).");

            await _partyRepository.AddActivityLogAsync(log, token);
            await _partyRepository.SaveChangesAsync(token);

            var dto = StashItemResponseDto.FromEntity(item);
            await _stashNotifications.NotifyItemAddedAsync(party.Id, dto, token);
            await _stashNotifications.NotifyActivityLoggedAsync(party.Id, StashActivityLogDto.FromEntity(log), token);

            return dto;
        }, ct);
    }

    [McpServerTool(Name = "update_party_funds")]
    [Description("Updates the Party's shared coin pouch (CP, SP, EP, GP, PP) and broadcasts the update in real time via SignalR. Restricted to the Party's Dungeon Master. Requires scope 'parties:write'.")]
    public Task<CallToolResult> UpdatePartyFundsAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Copper pieces (>= 0).")] int copperPieces = 0,
        [Description("Silver pieces (>= 0).")] int silverPieces = 0,
        [Description("Electrum pieces (>= 0).")] int electrumPieces = 0,
        [Description("Gold pieces (>= 0).")] int goldPieces = 0,
        [Description("Platinum pieces (>= 0).")] int platinumPieces = 0,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("update_party_funds", McpScopes.PartiesWrite, async (caller, token) =>
        {
            var request = new UpdatePartyFundsRequest(copperPieces, silverPieces, electrumPieces, goldPieces, platinumPieces);
            var validation = await _updateFundsValidator.ValidateAsync(request, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            var party = await _partyRepository.GetByIdWithDetailsAsync(partyId, token);
            if (party is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId),
                    caller.CorrelationId);
            }

            if (!IsPartyDm(party, caller.UserId))
            {
                throw new McpToolErrorException(
                    "FORBIDDEN",
                    _mcp.Localize("Mcp.PartyDmRequired", "Solo el Dungeon Master de la Party puede ejecutar esta acción."),
                    caller.CorrelationId);
            }

            party.UpdateFunds(copperPieces, silverPieces, electrumPieces, goldPieces, platinumPieces);
            await _partyRepository.UpdateAsync(party, token);

            var log = new StashActivityLog(
                Guid.NewGuid(),
                party.Id,
                caller.UserId,
                caller.Principal.GetDisplayName(),
                "FundsUpdated",
                $"Fondos actualizados vía MCP: {platinumPieces} PP, {goldPieces} GP, {electrumPieces} EP, {silverPieces} SP, {copperPieces} CP.");

            await _partyRepository.AddActivityLogAsync(log, token);
            await _partyRepository.SaveChangesAsync(token);

            var dto = PartyFundDto.FromEntity(party);
            await _stashNotifications.NotifyFundsUpdatedAsync(party.Id, dto, token);
            await _stashNotifications.NotifyActivityLoggedAsync(party.Id, StashActivityLogDto.FromEntity(log), token);

            return dto;
        }, ct);
    }

    [McpServerTool(Name = "run_montecarlo_simulation")]
    [Description("Runs a Monte Carlo tactical combat simulation (Party Team A vs Encounter Team B) and returns Win Rate, average rounds, DPR, and Party survival rate. Capped at 5,000 iterations via MCP. Requires scope 'simulation:run'.")]
    public Task<CallToolResult> RunMontecarloSimulationAsync(
        [Description("Team A combatants (the Party). Each item has creatureId and optional weaponId.")] IReadOnlyList<CombatantRequestDto> teamA,
        [Description("Team B combatants (the Monsters). Each item has creatureId and optional weaponId.")] IReadOnlyList<CombatantRequestDto> teamB,
        [Description("Number of iterations to simulate (1 to 5,000, default 1,000).")] int iterations = 1000,
        [Description("Targeting AI strategy: LowestHp or Random (default LowestHp).")] string targetingStrategy = "LowestHp",
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("run_montecarlo_simulation", McpScopes.SimulationRun, async (caller, token) =>
        {
            if (iterations is < 1 or > MaxMcpMontecarloIterations)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.MontecarloIterationsCapExceeded", "Las iteraciones vía MCP deben estar entre 1 y {0}.", MaxMcpMontecarloIterations),
                    caller.CorrelationId);
            }

            if (!Enum.TryParse<TargetingStrategy>(targetingStrategy?.Trim(), ignoreCase: true, out var parsedStrategy))
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.InvalidEnumValue", "Valor '{0}' no válido para el parámetro '{1}'.", targetingStrategy ?? string.Empty, nameof(targetingStrategy)),
                    caller.CorrelationId);
            }

            var request = new MontecarloRequestDto(
                Iterations: iterations,
                TeamA: teamA?.ToList(),
                TeamB: teamB?.ToList(),
                TargetingStrategy: parsedStrategy);

            var validation = await _montecarloValidator.ValidateAsync(request, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            try
            {
                return await _montecarloService.SimulateAsync(request, caller.UserId, token);
            }
            catch (KeyNotFoundException ex)
            {
                throw new McpToolErrorException("NOT_FOUND", ex.Message, caller.CorrelationId);
            }
            catch (ArgumentException ex)
            {
                throw new McpToolErrorException("VALIDATION_ERROR", ex.Message, caller.CorrelationId);
            }
        }, ct);
    }

    [McpServerTool(Name = "assign_hero_to_party")]
    [Description("Assigns a Player Character (Hero) to a Party. Each user may assign multiple characters (up to 10) to the same Party. Requires scope 'parties:write'.")]
    public Task<CallToolResult> AssignHeroToPartyAsync(
        [Description("Target Party GUID.")] Guid partyId,
        [Description("Player Character (Hero) GUID to assign.")] Guid creatureId,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("assign_hero_to_party", McpScopes.PartiesWrite, async (caller, token) =>
        {
            var party = await _partyRepository.GetByIdAsync(partyId, token);
            if (party is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId),
                    caller.CorrelationId);
            }

            if (!IsPartyMember(party, caller.UserId))
            {
                throw new McpToolErrorException(
                    "FORBIDDEN",
                    _mcp.Localize("PartyCharacterForbiddenDetail", "Debes ser miembro de la Party para asignar personajes."),
                    caller.CorrelationId);
            }

            var isDm = IsPartyDm(party, caller.UserId);
            var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, token);
            if (creature is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId),
                    caller.CorrelationId);
            }

            if (!creature.IsPlayerCharacter)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("PartyMemberNotPcDetail", "La criatura '{0}' no es un Personaje de Jugador (PC). Solo los héroes pueden conformar una Party.", creature.Name),
                    caller.CorrelationId);
            }

            if (creature.OwnerUserId != caller.UserId && !isDm)
            {
                throw new McpToolErrorException(
                    "FORBIDDEN",
                    _mcp.Localize("PartyCharacterOwnerForbiddenDetail", "Solo puedes asignar tus propios personajes a la Party (o ser Dungeon Master)."),
                    caller.CorrelationId);
            }

            if (party.Members.Any(m => m.Id == creature.Id))
            {
                throw new McpToolErrorException(
                    "DUPLICATE_CONFLICT",
                    _mcp.Localize("PartyHeroAlreadyAssignedDetail", "El personaje '{0}' ya forma parte de esta Party.", creature.Name),
                    caller.CorrelationId);
            }

            if (creature.OwnerUserId.HasValue && party.Members.Count(m => m.OwnerUserId == creature.OwnerUserId.Value) >= Sparnarok.Api.Controllers.PartiesController.MaxCharactersPerUserInParty)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("PartyCharacterLimitDetail", "Cada usuario puede asignar como máximo {0} personajes a una misma Party.", Sparnarok.Api.Controllers.PartiesController.MaxCharactersPerUserInParty),
                    caller.CorrelationId);
            }

            party.AddMember(creature);
            await _partyRepository.UpdateAsync(party, token);
            await _partyRepository.SaveChangesAsync(token);

            return PartyResponseDto.FromEntity(party);
        }, ct);
    }

    [McpServerTool(Name = "remove_hero_from_party")]
    [Description("Removes a Player Character (Hero) from a Party. Allowed for the character owner or Party DM. Requires scope 'parties:write'.")]
    public Task<CallToolResult> RemoveHeroFromPartyAsync(
        [Description("Target Party GUID.")] Guid partyId,
        [Description("Player Character (Hero) GUID to remove.")] Guid creatureId,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("remove_hero_from_party", McpScopes.PartiesWrite, async (caller, token) =>
        {
            var party = await _partyRepository.GetByIdAsync(partyId, token);
            if (party is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId),
                    caller.CorrelationId);
            }

            var isDm = IsPartyDm(party, caller.UserId);
            var existing = party.Members.FirstOrDefault(m => m.Id == creatureId);
            if (existing is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("PartyHeroNotFoundDetail", "El personaje con ID '{0}' no está asignado a esta Party.", creatureId),
                    caller.CorrelationId);
            }

            if (existing.OwnerUserId != caller.UserId && !isDm)
            {
                throw new McpToolErrorException(
                    "FORBIDDEN",
                    _mcp.Localize("PartyCharacterRemoveForbiddenDetail", "Solo el dueño del personaje o el Dungeon Master puede desvincularlo de la Party."),
                    caller.CorrelationId);
            }

            party.RemoveMember(creatureId);
            await _partyRepository.UpdateAsync(party, token);
            await _partyRepository.SaveChangesAsync(token);

            return PartyResponseDto.FromEntity(party);
        }, ct);
    }
}
