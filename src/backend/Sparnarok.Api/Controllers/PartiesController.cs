using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Application.Validators;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Gestiona la persistencia y operaciones CRUD de Partys de aventureros por usuario.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/[controller]")]
[Produces("application/json")]
public class PartiesController : ControllerBase
{
    private readonly IPartyRepository _partyRepository;
    private readonly ICreatureRepository _creatureRepository;
    private readonly IValidator<CreatePartyRequestDto> _partyValidator;
    private readonly IValidator<CreateStashItemRequest> _stashItemValidator;
    private readonly IValidator<UpdatePartyFundsRequest> _fundsValidator;
    private readonly IValidator<QueueCraftingItemRequest> _craftingValidator;
    private readonly IValidator<JoinPartyRequestDto> _joinPartyValidator;
    private readonly IStashNotificationService _notificationService;
    private readonly IStringLocalizer<SharedResource>? _localizer;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="PartiesController"/>.
    /// </summary>
    public PartiesController(
        IPartyRepository partyRepository,
        ICreatureRepository creatureRepository,
        IValidator<CreatePartyRequestDto> partyValidator,
        IValidator<CreateStashItemRequest> stashItemValidator,
        IValidator<UpdatePartyFundsRequest> fundsValidator,
        IValidator<QueueCraftingItemRequest> craftingValidator,
        IStashNotificationService notificationService,
        IStringLocalizer<SharedResource>? localizer = null,
        IValidator<JoinPartyRequestDto>? joinPartyValidator = null)
    {
        _partyRepository = partyRepository;
        _creatureRepository = creatureRepository;
        _partyValidator = partyValidator;
        _stashItemValidator = stashItemValidator;
        _fundsValidator = fundsValidator;
        _craftingValidator = craftingValidator;
        _notificationService = notificationService;
        _localizer = localizer;
        _joinPartyValidator = joinPartyValidator ?? new JoinPartyRequestValidator(localizer);
    }

    private string GetLocalizedMessage(string key, string fallback)
    {
        if (_localizer == null) return fallback;
        var localized = _localizer[key];
        return localized.ResourceNotFound ? fallback : localized.Value;
    }

    /// <summary>
    /// Lista todas las Partys guardadas pertenecientes al usuario autenticado.
    /// </summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Retorna la lista de partys del usuario.</response>
    /// <response code="401">Si no está autenticado.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PartyResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<PartyResponseDto>>> GetAll(CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var parties = await _partyRepository.GetAllByUserIdAsync(userId.Value, ct);
        var dtos = parties.Select(PartyResponseDto.FromEntity).ToList();
        return Ok(dtos);
    }

    /// <summary>
    /// Obtiene una Party por su identificador único asegurando que pertenezca al usuario autenticado.
    /// </summary>
    /// <param name="id">Identificador único de la Party.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Retorna la Party encontrada con sus integrantes.</response>
    /// <response code="403">Si la Party pertenece a otro usuario.</response>
    /// <response code="404">Si la Party no existe.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PartyResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PartyResponseDto>> GetById(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (party.OwnerUserId != userId.Value && !party.PartyMembers.Any(pm => pm.UserId == userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyViewForbiddenDetail", "No tiene autorización para visualizar una Party que pertenece a otro usuario.");
        }

        return Ok(PartyResponseDto.FromEntity(party));
    }

    /// <summary>
    /// Crea una nueva Party de héroes asignada al usuario autenticado.
    /// </summary>
    /// <param name="request">Datos de la Party y lista de IDs de héroes integrantes.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="201">Retorna la Party creada exitosamente.</response>
    /// <response code="400">Si los datos o integrantes no son válidos (ej. no son PCs).</response>
    [HttpPost]
    [ProducesResponseType(typeof(PartyResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PartyResponseDto>> Create(
        [FromBody] CreatePartyRequestDto request,
        CancellationToken ct)
    {
        var validationResult = await _partyValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = new Party(Guid.NewGuid(), request.Name, userId.Value);

        // Registrar membresía inicial del creador de la Party con rol exclusivo de DungeonMaster
        const string creatorRole = "DungeonMaster";
        var creatorName = string.IsNullOrWhiteSpace(request.InGameName)
            ? (User.GetDisplayName() ?? "Dungeon Master")
            : request.InGameName.Trim();
        party.AddPartyMember(new PartyMember(Guid.NewGuid(), party.Id, userId.Value, creatorRole, creatorName));

        if (request.MemberCreatureIds != null && request.MemberCreatureIds.Count > 0)
        {
            foreach (var creatureId in request.MemberCreatureIds)
            {
                var creature = await _creatureRepository.GetByIdAsync(creatureId, userId, ct);
                if (creature is null)
                {
                    return this.BadRequestProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "PartyCreatureNotFoundDetail", "No se encontró la criatura con ID '{0}' para agregar a la Party.", creatureId);
                }

                if (!creature.IsPlayerCharacter)
                {
                    return this.BadRequestProblem(_localizer, "PartyInvalidMemberTitle", "Integrante no válido", "PartyMemberNotPcDetail", "La criatura '{0}' no es un Personaje de Jugador (PC). Solo los héroes pueden conformar una Party.", creature.Name);
                }

                party.AddMember(creature);
            }
        }

        await _partyRepository.AddAsync(party, ct);
        await _partyRepository.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = party.Id }, PartyResponseDto.FromEntity(party));
    }

    /// <summary>
    /// Obtiene los detalles previos de invitación a una Party mediante su token para onboarding.
    /// </summary>
    /// <param name="token">Token único de invitación.</param>
    /// <param name="ct">Token de cancelación.</param>
    [HttpGet("/api/parties/join/{token}")]
    [HttpGet("join/{token}")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthPerIp")]
    [ProducesResponseType(typeof(PartyInviteDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PartyInviteDetailsDto>> GetInviteDetails(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return this.NotFoundProblem(_localizer, "PartyInviteInvalidTitle", "Invitación no válida", "PartyInviteTokenEmptyDetail", "El token de invitación no puede estar vacío.");
        }

        var party = await _partyRepository.GetByInviteTokenAsync(token.Trim(), ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyInviteNotFoundTitle", "Invitación no encontrada", "PartyInviteNotFoundDetail", "No se encontró ninguna Party asociada al enlace o token de invitación proporcionado.");
        }

        return Ok(new PartyInviteDetailsDto(
            party.Id,
            party.Name,
            party.InviteToken,
            party.PartyMembers.Count
        ));
    }

    /// <summary>
    /// Une al usuario autenticado a una Party mediante un token de invitación válido,
    /// requiriendo la definición de su rol contextual y nombre en partida (Fase 3.7 Onboarding).
    /// </summary>
    /// <param name="token">Token único de invitación.</param>
    /// <param name="request">Rol y nombre dentro de la partida.</param>
    /// <param name="ct">Token de cancelación.</param>
    [HttpPost("/api/parties/join/{token}")]
    [HttpPost("join/{token}")]
    [ProducesResponseType(typeof(PartyResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PartyResponseDto>> JoinByToken(
        string token,
        [FromBody] JoinPartyRequestDto request,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        if (string.IsNullOrWhiteSpace(token))
        {
            return this.NotFoundProblem(_localizer, "PartyInviteInvalidTitle", "Invitación no válida", "PartyInviteTokenEmptyDetail", "El token de invitación no puede estar vacío.");
        }

        if (request is null)
        {
            return this.BadRequestProblem(_localizer, "Errors.BadRequestTitle", "Solicitud inválida", "Errors.BadRequestDetail", "Los parámetros enviados no son válidos.");
        }

        var joinValidation = await _joinPartyValidator.ValidateAsync(request, ct);
        if (!joinValidation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(joinValidation.ToDictionary()));
        }

        var party = await _partyRepository.GetByInviteTokenAsync(token.Trim(), ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyInviteExpiredTitle", "Invitación no encontrada o expirada", "PartyInviteExpiredDetail", "No se encontró ninguna Party activa asociada a este token de invitación.");
        }

        // Asegurar que un usuario no pueda unirse dos veces a la misma party
        var existingMember = party.PartyMembers.FirstOrDefault(m => m.UserId == userId.Value);
        if (existingMember != null)
        {
            return this.ConflictProblem(_localizer, "PartyMemberAlreadyExistsTitle", "Usuario ya registrado", "PartyMemberAlreadyExistsDetail", "El usuario ya es miembro de esta Party.");
        }

        // El rol asignado a miembros invitados por token es siempre 'Player'
        const string assignedRole = "Player";
        var newMember = new PartyMember(
            Guid.NewGuid(),
            party.Id,
            userId.Value,
            assignedRole,
            request.InGameName.Trim()
        );
        party.AddPartyMember(newMember);
        await _partyRepository.AddPartyMemberAsync(newMember, ct);

        try
        {
            await _partyRepository.SaveChangesAsync(ct);
        }
        catch (DbUpdateException dbEx) when (ControllerLocalizationExtensions.IsUniqueConstraintViolation(dbEx))
        {
            return this.ConflictProblem(_localizer, "PartyMemberAlreadyExistsTitle", "Usuario ya registrado", "PartyMemberAlreadyExistsDetail", "El usuario ya es miembro de esta Party.");
        }

        return Ok(PartyResponseDto.FromEntity(party));
    }

    /// <summary>
    /// Actualiza el nombre y miembros de una Party existente.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(PartyResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PartyResponseDto>> Update(
        Guid id,
        [FromBody] CreatePartyRequestDto request,
        CancellationToken ct)
    {
        var validationResult = await _partyValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (party.OwnerUserId != userId.Value)
        {
            return this.ForbiddenProblem(_localizer, "PartyModifyForbiddenDetail", "No tiene autorización para modificar una Party que pertenece a otro usuario.");
        }

        party.SetName(request.Name);
        party.ClearMembers();

        if (request.MemberCreatureIds != null && request.MemberCreatureIds.Count > 0)
        {
            foreach (var creatureId in request.MemberCreatureIds)
            {
                var creature = await _creatureRepository.GetByIdAsync(creatureId, userId, ct);
                if (creature is null)
                {
                    return this.BadRequestProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "PartyCreatureNotFoundDetail", "No se encontró la criatura con ID '{0}' para agregar a la Party.", creatureId);
                }

                if (!creature.IsPlayerCharacter)
                {
                    return this.BadRequestProblem(_localizer, "PartyInvalidMemberTitle", "Integrante no válido", "PartyMemberNotPcDetail", "La criatura '{0}' no es un Personaje de Jugador (PC). Solo los héroes pueden conformar una Party.", creature.Name);
                }

                party.AddMember(creature);
            }
        }

        await _partyRepository.UpdateAsync(party, ct);
        await _partyRepository.SaveChangesAsync(ct);

        return Ok(PartyResponseDto.FromEntity(party));
    }

    /// <summary>Límite máximo de personajes propios que un mismo usuario puede vincular a una Party.</summary>
    public const int MaxCharactersPerUserInParty = 10;

    /// <summary>
    /// Vincula un personaje (Héroe Custom / PC) a una Party. Permite que cada usuario tenga múltiples personajes en la misma Party.
    /// </summary>
    [HttpPost("{partyId:guid}/characters/{creatureId:guid}")]
    [ProducesResponseType(typeof(PartyResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PartyResponseDto>> AssignCharacterToParty(
        Guid partyId,
        Guid creatureId,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
        }

        var isDm = party.OwnerUserId == userId.Value
            || party.PartyMembers.Any(pm => pm.UserId == userId.Value && pm.Role == "DungeonMaster");
        var isMember = isDm || party.PartyMembers.Any(pm => pm.UserId == userId.Value);
        if (!isMember)
        {
            return this.ForbiddenProblem(_localizer, "PartyCharacterForbiddenDetail", "Debes ser miembro de la Party para asignar personajes.");
        }

        var creature = await _creatureRepository.GetByIdUnfilteredAsync(creatureId, ct);
        if (creature is null)
        {
            return this.NotFoundProblem(_localizer, "CreatureNotFound", "Criatura no encontrada", "CreatureNotFoundDetail", "No se encontró la criatura con id '{0}'.", creatureId);
        }

        if (!creature.IsPlayerCharacter)
        {
            return this.BadRequestProblem(_localizer, "PartyInvalidMemberTitle", "Integrante no válido", "PartyMemberNotPcDetail", "La criatura '{0}' no es un Personaje de Jugador (PC). Solo los héroes pueden conformar una Party.", creature.Name);
        }

        var creatureBelongsToPartyMember = creature.OwnerUserId.HasValue
            && (party.OwnerUserId == creature.OwnerUserId.Value
                || party.PartyMembers.Any(pm => pm.UserId == creature.OwnerUserId.Value));

        if (creature.OwnerUserId != userId.Value && !(isDm && creatureBelongsToPartyMember))
        {
            return this.ForbiddenProblem(_localizer, "PartyCharacterOwnerForbiddenDetail", "Solo puedes asignar tus propios personajes a la Party (o ser Dungeon Master de un miembro de la Party).");
        }

        if (party.Members.Any(m => m.Id == creature.Id))
        {
            return this.ConflictProblem(_localizer, "PartyHeroAlreadyAssignedTitle", "Personaje ya asignado", "PartyHeroAlreadyAssignedDetail", "El personaje '{0}' ya forma parte de esta Party.", creature.Name);
        }

        var targetOwnerId = creature.OwnerUserId;
        if (targetOwnerId.HasValue)
        {
            var ownedCountInParty = party.Members.Count(m => m.OwnerUserId == targetOwnerId.Value);
            if (ownedCountInParty >= MaxCharactersPerUserInParty)
            {
                return this.BadRequestProblem(
                    _localizer,
                    "PartyCharacterLimitTitle", "Límite de personajes alcanzado",
                    "PartyCharacterLimitDetail", "Cada usuario puede asignar como máximo {0} personajes a una misma Party.",
                    MaxCharactersPerUserInParty);
            }
        }

        party.AddMember(creature);
        await _partyRepository.UpdateAsync(party, ct);
        await _partyRepository.SaveChangesAsync(ct);

        return Ok(PartyResponseDto.FromEntity(party));
    }

    /// <summary>
    /// Desvincula un personaje (Héroe Custom / PC) de una Party. Puede hacerlo el dueño del personaje o el Dungeon Master.
    /// </summary>
    [HttpDelete("{partyId:guid}/characters/{creatureId:guid}")]
    [ProducesResponseType(typeof(PartyResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PartyResponseDto>> RemoveCharacterFromParty(
        Guid partyId,
        Guid creatureId,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
        }

        var isDm = party.OwnerUserId == userId.Value
            || party.PartyMembers.Any(pm => pm.UserId == userId.Value && pm.Role == "DungeonMaster");
        var existingMember = party.Members.FirstOrDefault(m => m.Id == creatureId);
        if (existingMember is null)
        {
            return this.NotFoundProblem(_localizer, "PartyHeroNotFoundTitle", "Personaje no encontrado en la Party", "PartyHeroNotFoundDetail", "El personaje con ID '{0}' no está asignado a esta Party.", creatureId);
        }

        if (existingMember.OwnerUserId != userId.Value && !isDm)
        {
            return this.ForbiddenProblem(_localizer, "PartyCharacterRemoveForbiddenDetail", "Solo el dueño del personaje o el Dungeon Master puede desvincularlo de la Party.");
        }

        party.RemoveMember(creatureId);
        await _partyRepository.UpdateAsync(party, ct);
        await _partyRepository.SaveChangesAsync(ct);

        return Ok(PartyResponseDto.FromEntity(party));
    }

    /// <summary>
    /// Elimina una Party perteneciente al usuario autenticado.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (party.OwnerUserId != userId.Value)
        {
            return this.ForbiddenProblem(_localizer, "PartyDeleteForbiddenDetail", "No tiene autorización para eliminar una Party que pertenece a otro usuario.");
        }

        await _partyRepository.DeleteAsync(party, ct);
        await _partyRepository.SaveChangesAsync(ct);

        return NoContent();
    }

    /// <summary>
    /// Consulta el inventario, fondos monetarios y peso total del alijo compartido (Collaborative Party Stash) de la Party.
    /// </summary>
    /// <param name="id">Identificador único de la Party.</param>
    /// <param name="ct">Token de cancelación cooperativa.</param>
    /// <response code="200">Retorna los ítems del alijo, fondos y peso acumulado.</response>
    /// <response code="401">Si no está autenticado.</response>
    /// <response code="403">Si la Party pertenece a otro usuario.</response>
    /// <response code="404">Si la Party no existe.</response>
    [HttpGet("{id:guid}/stash")]
    [ProducesResponseType(typeof(PartyStashResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PartyStashResponseDto>> GetStash(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (!IsUserPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyStashViewForbiddenDetail", "No tiene autorización para consultar el Stash de una Party a la que no pertenece.");
        }

        var stashItemsDto = party.StashItems.Select(StashItemResponseDto.FromEntity).ToList();
        var fundsDto = PartyFundDto.FromEntity(party);
        var craftingQueue = (await _partyRepository.GetCraftingQueueAsync(id, ct))
            .Select(CraftingQueueItemDto.FromEntity)
            .ToList();

        return Ok(new PartyStashResponseDto(party.Id, party.Name, party.TotalStashWeight, stashItemsDto, fundsDto, craftingQueue));
    }

    /// <summary>
    /// Añade un nuevo objeto al alijo compartido de la Party y emite un evento en tiempo real.
    /// </summary>
    /// <param name="id">Identificador único de la Party.</param>
    /// <param name="request">Datos del objeto a agregar (oficial SRD o Homebrew).</param>
    /// <param name="ct">Token de cancelación cooperativa.</param>
    /// <response code="201">Retorna el objeto creado con su ID asignado.</response>
    /// <response code="400">Si los datos de validación fallan.</response>
    /// <response code="401">Si no está autenticado.</response>
    /// <response code="403">Si la Party pertenece a otro usuario.</response>
    /// <response code="404">Si la Party no existe.</response>
    [HttpPost("{id:guid}/stash")]
    [ProducesResponseType(typeof(StashItemResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StashItemResponseDto>> AddStashItem(
        Guid id,
        [FromBody] CreateStashItemRequest request,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var validationResult = await _stashItemValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (!IsUserPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyStashModifyForbiddenDetail", "No tiene autorización para modificar el Stash de una Party a la que no pertenece.");
        }

        if (request.AssignedCreatureId.HasValue &&
            !party.Members.Any(m => m.Id == request.AssignedCreatureId.Value))
        {
            return BadRequest(new ProblemDetails
            {
                Title = _localizer?["Errors.BadRequestTitle"] ?? "Solicitud inválida",
                Status = StatusCodes.Status400BadRequest,
                Detail = _localizer?["AssignedCreatureNotInParty"] ?? "La criatura asignada no existe o no pertenece a esta Party."
            });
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
            request.IsIdentified
        );

        await _partyRepository.AddStashItemAsync(item, ct);

        var log = new StashActivityLog(
            Guid.NewGuid(),
            party.Id,
            userId.Value,
            User.GetDisplayName() ?? "Usuario",
            "ItemAdded",
            $"Añadido {item.Quantity}x {item.Name} al alijo compartido."
        );
        await _partyRepository.AddActivityLogAsync(log, ct);

        try
        {
            await _partyRepository.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails
            {
                Title = GetLocalizedMessage("ConcurrencyConflictTitle", "Conflicto de concurrencia"),
                Status = StatusCodes.Status409Conflict,
                Detail = GetLocalizedMessage("ConcurrencyConflictDetail", "El recurso fue modificado simultáneamente por otra operación. Por favor, reintenta la acción.")
            });
        }

        var dto = StashItemResponseDto.FromEntity(item);
        await _notificationService.NotifyItemAddedAsync(party.Id, dto, ct);
        await _notificationService.NotifyActivityLoggedAsync(party.Id, StashActivityLogDto.FromEntity(log), ct);

        return CreatedAtAction(nameof(GetStash), new { id = party.Id }, dto);
    }

    /// <summary>
    /// Elimina un objeto del alijo compartido de la Party y emite un evento en tiempo real.
    /// </summary>
    /// <param name="id">Identificador único de la Party.</param>
    /// <param name="itemId">Identificador del objeto a remover.</param>
    /// <param name="ct">Token de cancelación cooperativa.</param>
    /// <response code="204">Si el objeto fue eliminado exitosamente.</response>
    /// <response code="401">Si no está autenticado.</response>
    /// <response code="403">Si la Party pertenece a otro usuario.</response>
    /// <response code="404">Si la Party o el objeto no existen.</response>
    [HttpDelete("{id:guid}/stash/{itemId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteStashItem(Guid id, Guid itemId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (!IsUserPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyStashModifyForbiddenDetail", "No tiene autorización para modificar el Stash de una Party a la que no pertenece.");
        }

        var item = party.StashItems.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return this.NotFoundProblem(_localizer, "StashItemNotFoundTitle", "Objeto no encontrado", "StashItemNotFoundDetail", "No se encontró el objeto con ID '{0}' en el alijo de la Party.", itemId);
        }

        await _partyRepository.RemoveStashItemAsync(item, ct);

        var log = new StashActivityLog(
            Guid.NewGuid(),
            party.Id,
            userId.Value,
            User.GetDisplayName() ?? "Usuario",
            "ItemDeleted",
            $"Eliminado {item.Name} del alijo compartido."
        );
        await _partyRepository.AddActivityLogAsync(log, ct);

        try
        {
            await _partyRepository.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails
            {
                Title = GetLocalizedMessage("ConcurrencyConflictTitle", "Conflicto de concurrencia"),
                Status = StatusCodes.Status409Conflict,
                Detail = GetLocalizedMessage("ConcurrencyConflictDetail", "El recurso fue modificado simultáneamente por otra operación. Por favor, reintenta la acción.")
            });
        }

        await _notificationService.NotifyItemDeletedAsync(party.Id, itemId, ct);
        await _notificationService.NotifyActivityLoggedAsync(party.Id, StashActivityLogDto.FromEntity(log), ct);

        return NoContent();
    }

    /// <summary>
    /// Identifica un objeto del alijo revelando sus propiedades mágicas. Acción exclusiva del Dungeon Master.
    /// </summary>
    /// <param name="id">Identificador único de la Party.</param>
    /// <param name="itemId">Identificador del objeto a identificar.</param>
    /// <param name="ct">Token de cancelación cooperativa.</param>
    /// <response code="200">Retorna el objeto con su estado identificado actualizado.</response>
    /// <response code="401">Si no está autenticado.</response>
    /// <response code="403">Si el usuario no pertenece a la Party o no tiene rol de Dungeon Master.</response>
    /// <response code="404">Si la Party o el objeto no existen.</response>
    [HttpPost("{id:guid}/stash/{itemId:guid}/identify")]
    [ProducesResponseType(typeof(StashItemResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StashItemResponseDto>> IdentifyItem(Guid id, Guid itemId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (!IsUserPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyStashModifyForbiddenDetail", "No tiene autorización para modificar el Stash de una Party a la que no pertenece.");
        }

        if (!IsUserPartyDm(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyStashIdentifyDmOnlyDetail", "Solo el Dungeon Master tiene autorización para identificar objetos mágicos en el Stash.");
        }

        var item = party.StashItems.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return this.NotFoundProblem(_localizer, "StashItemNotFoundTitle", "Objeto no encontrado", "StashItemNotFoundDetail", "No se encontró el objeto con ID '{0}' en el alijo de la Party.", itemId);
        }

        item.Identify();
        await _partyRepository.UpdateAsync(party, ct);

        var log = new StashActivityLog(
            Guid.NewGuid(),
            party.Id,
            userId.Value,
            User.GetDisplayName() ?? "DM",
            "ItemIdentified",
            $"Objeto identificado por el Dungeon Master: '{item.Name}'."
        );
        await _partyRepository.AddActivityLogAsync(log, ct);

        try
        {
            await _partyRepository.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails
            {
                Title = GetLocalizedMessage("ConcurrencyConflictTitle", "Conflicto de concurrencia"),
                Status = StatusCodes.Status409Conflict,
                Detail = GetLocalizedMessage("ConcurrencyConflictDetail", "El recurso fue modificado simultáneamente por otra operación. Por favor, reintenta la acción.")
            });
        }

        var dto = StashItemResponseDto.FromEntity(item);
        var craftingQueue = await _partyRepository.GetCraftingQueueAsync(party.Id, ct) ?? Array.Empty<CraftingQueueItem>();
        var fullStashResponse = new PartyStashResponseDto(
            party.Id,
            party.Name,
            party.TotalStashWeight,
            party.StashItems.Select(StashItemResponseDto.FromEntity).ToList(),
            PartyFundDto.FromEntity(party),
            craftingQueue.Select(CraftingQueueItemDto.FromEntity).ToList()
        );
        await _notificationService.NotifyStashUpdatedAsync(party.Id, fullStashResponse, ct);
        await _notificationService.NotifyActivityLoggedAsync(party.Id, StashActivityLogDto.FromEntity(log), ct);

        return Ok(dto);
    }

    /// <summary>
    /// Consulta los fondos monetarios (Party Fund) de la Party.
    /// </summary>
    [HttpGet("{id:guid}/funds")]
    [ProducesResponseType(typeof(PartyFundDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PartyFundDto>> GetFunds(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (!IsUserPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyFundsViewForbiddenDetail", "No tiene autorización para ver los fondos de una Party a la que no pertenece.");
        }

        return Ok(PartyFundDto.FromEntity(party));
    }

    /// <summary>
    /// Actualiza las monedas del tesoro compartido (Party Fund) de la Party y emite un evento en tiempo real.
    /// </summary>
    [HttpPut("{id:guid}/funds")]
    [ProducesResponseType(typeof(PartyFundDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PartyFundDto>> UpdateFunds(
        Guid id,
        [FromBody] UpdatePartyFundsRequest request,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var validationResult = await _fundsValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (!IsUserPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyFundsModifyForbiddenDetail", "No tiene autorización para modificar los fondos de una Party a la que no pertenece.");
        }

        party.UpdateFunds(request.CopperPieces, request.SilverPieces, request.ElectrumPieces, request.GoldPieces, request.PlatinumPieces);
        await _partyRepository.UpdateAsync(party, ct);

        var log = new StashActivityLog(
            Guid.NewGuid(),
            party.Id,
            userId.Value,
            User.GetDisplayName() ?? "Usuario",
            "FundsUpdated",
            $"Fondos actualizados: {party.GoldPieces} PO, {party.SilverPieces} PP, {party.CopperPieces} PC. Total: {party.TotalGoldEquivalent:F1} PO."
        );
        await _partyRepository.AddActivityLogAsync(log, ct);

        try
        {
            await _partyRepository.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails
            {
                Title = GetLocalizedMessage("ConcurrencyConflictTitle", "Conflicto de concurrencia"),
                Status = StatusCodes.Status409Conflict,
                Detail = GetLocalizedMessage("ConcurrencyConflictDetail", "El recurso fue modificado simultáneamente por otra operación. Por favor, reintenta la acción.")
            });
        }

        var dto = PartyFundDto.FromEntity(party);
        await _notificationService.NotifyFundsUpdatedAsync(party.Id, dto, ct);
        await _notificationService.NotifyActivityLoggedAsync(party.Id, StashActivityLogDto.FromEntity(log), ct);

        return Ok(dto);
    }

    /// <summary>
    /// Consulta la cola de fabricación (Downtime Crafting) de la Party.
    /// </summary>
    [HttpGet("{id:guid}/crafting")]
    [ProducesResponseType(typeof(IReadOnlyList<CraftingQueueItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<CraftingQueueItemDto>>> GetCraftingQueue(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (!IsUserPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyCraftingViewForbiddenDetail", "No tiene autorización para consultar la cola de fabricación de una Party a la que no pertenece.");
        }

        var queue = await _partyRepository.GetCraftingQueueAsync(id, ct);
        return Ok(queue.Select(CraftingQueueItemDto.FromEntity).ToList());
    }

    /// <summary>
    /// Encola un nuevo objeto para su fabricación en downtime, descontando automáticamente el oro del Party Fund.
    /// </summary>
    [HttpPost("{id:guid}/crafting")]
    [ProducesResponseType(typeof(CraftingQueueItemDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CraftingQueueItemDto>> QueueCraftingItem(
        Guid id,
        [FromBody] QueueCraftingItemRequest request,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var validationResult = await _craftingValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (!IsUserPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyCraftingQueueForbiddenDetail", "No tiene autorización para encolar fabricación en una Party a la que no pertenece.");
        }

        if (party.GoldPieces < request.GoldCost)
        {
            return this.BadRequestProblem(_localizer, "PartyInsufficientFundsTitle", "Fondos insuficientes", "PartyInsufficientFundsDetail", "El alijo cuenta con {0:F1} PO pero la fabricación requiere {1:F1} PO.", party.GoldPieces, request.GoldCost);
        }

        // Descontar oro del Party Fund
        party.DeductGold(request.GoldCost);
        await _partyRepository.UpdateAsync(party, ct);

        var item = new CraftingQueueItem(
            Guid.NewGuid(),
            party.Id,
            request.ItemName,
            request.ItemType ?? "Adventuring Gear",
            request.Rarity ?? "Common",
            request.GoldCost,
            request.DaysRequired,
            request.Weight,
            request.Description ?? string.Empty,
            request.IsOfficialSrd,
            request.ReferenceIndex,
            request.CrafterName
        );

        await _partyRepository.AddCraftingItemAsync(item, ct);

        var log = new StashActivityLog(
            Guid.NewGuid(),
            party.Id,
            userId.Value,
            User.GetDisplayName() ?? "Usuario",
            "CraftingStarted",
            $"Iniciada fabricación de '{item.ItemName}' ({item.DaysRequired} días, -{item.GoldCost:F1} PO)."
        );
        await _partyRepository.AddActivityLogAsync(log, ct);

        try
        {
            await _partyRepository.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails
            {
                Title = GetLocalizedMessage("ConcurrencyConflictTitle", "Conflicto de concurrencia"),
                Status = StatusCodes.Status409Conflict,
                Detail = GetLocalizedMessage("ConcurrencyConflictDetail", "El recurso fue modificado simultáneamente por otra operación. Por favor, reintenta la acción.")
            });
        }

        var itemDto = CraftingQueueItemDto.FromEntity(item);
        var fundsDto = PartyFundDto.FromEntity(party);

        var updatedQueue = (await _partyRepository.GetCraftingQueueAsync(id, ct)).Select(CraftingQueueItemDto.FromEntity).ToList();
        await _notificationService.NotifyCraftingQueueUpdatedAsync(party.Id, updatedQueue, ct);
        await _notificationService.NotifyFundsUpdatedAsync(party.Id, fundsDto, ct);
        await _notificationService.NotifyActivityLoggedAsync(party.Id, StashActivityLogDto.FromEntity(log), ct);

        return CreatedAtAction(nameof(GetCraftingQueue), new { id = party.Id }, itemDto);
    }

    /// <summary>
    /// Acción exclusiva del DM: Avanza 1 día de Downtime en todos los proyectos de fabricación activos.
    /// Al alcanzar 0 días restantes, el objeto se transfiere automáticamente al alijo principal.
    /// </summary>
    [HttpPost("{id:guid}/crafting/advance-day")]
    [ProducesResponseType(typeof(DowntimeAdvanceResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DowntimeAdvanceResultDto>> AdvanceDowntimeDay(Guid id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (!IsUserPartyDm(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyDowntimeDmOnlyDetail", "Solo el Dungeon Master tiene autorización para avanzar el Downtime de esta Party.");
        }

        var queue = await _partyRepository.GetCraftingQueueAsync(id, ct);
        var activeItems = queue.Where(i => i.Status == "InProgress").ToList();

        var completedNames = new List<string>();

        foreach (var activeItem in activeItems)
        {
            var completed = activeItem.AdvanceDay();
            if (completed)
            {
                var stashItem = activeItem.ToStashItem();
                await _partyRepository.AddStashItemAsync(stashItem, ct);
                completedNames.Add(stashItem.Name);

                var compLog = new StashActivityLog(
                    Guid.NewGuid(),
                    party.Id,
                    userId.Value,
                    User.GetDisplayName() ?? "DM",
                    "CraftingCompleted",
                    $"¡Fabricación completada! '{stashItem.Name}' ha sido agregado al alijo principal."
                );
                await _partyRepository.AddActivityLogAsync(compLog, ct);
            }
        }

        var advanceLog = new StashActivityLog(
            Guid.NewGuid(),
            party.Id,
            userId.Value,
            User.GetDisplayName() ?? "DM",
            "DowntimeAdvanced",
            $"Avanzado 1 día de Downtime. {completedNames.Count} objeto(s) completado(s)."
        );
        await _partyRepository.AddActivityLogAsync(advanceLog, ct);
        try
        {
            await _partyRepository.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return this.ConflictProblem(
                _localizer,
                "ConcurrencyConflictTitle", "Conflicto de concurrencia",
                "ConcurrencyConflictDetail", "El recurso fue modificado simultáneamente por otra operación. Por favor, reintenta la acción.");
        }

        var updatedQueueEntities = await _partyRepository.GetCraftingQueueAsync(id, ct);
        var updatedQueueDto = updatedQueueEntities.Select(CraftingQueueItemDto.FromEntity).ToList();

        var reloadedParty = await _partyRepository.GetByIdAsync(id, ct);
        var updatedStashDto = (reloadedParty?.StashItems ?? party.StashItems).Select(StashItemResponseDto.FromEntity).ToList();

        var result = new DowntimeAdvanceResultDto(
            DaysAdvanced: 1,
            CompletedItemsCount: completedNames.Count,
            ActiveItemsCount: updatedQueueEntities.Count(i => i.Status == "InProgress"),
            CompletedItemNames: completedNames,
            UpdatedQueue: updatedQueueDto,
            UpdatedStash: updatedStashDto
        );

        await _notificationService.NotifyDowntimeAdvancedAsync(party.Id, result, ct);
        await _notificationService.NotifyCraftingQueueUpdatedAsync(party.Id, updatedQueueDto, ct);
        await _notificationService.NotifyActivityLoggedAsync(party.Id, StashActivityLogDto.FromEntity(advanceLog), ct);

        if (completedNames.Count > 0)
        {
            var fullStashResponse = new PartyStashResponseDto(
                party.Id,
                party.Name,
                reloadedParty?.TotalStashWeight ?? party.TotalStashWeight,
                updatedStashDto,
                PartyFundDto.FromEntity(reloadedParty ?? party),
                updatedQueueDto
            );
            await _notificationService.NotifyStashUpdatedAsync(party.Id, fullStashResponse, ct);
        }

        return Ok(result);
    }

    /// <summary>
    /// Consulta el historial de actividad y transacciones (Audit Log) del alijo y tesoro de la Party.
    /// </summary>
    [HttpGet("{id:guid}/stash/logs")]
    [ProducesResponseType(typeof(IReadOnlyList<StashActivityLogDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<StashActivityLogDto>>> GetActivityLogs(
        Guid id,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return this.UnauthorizedProblem(_localizer);
        }

        var party = await _partyRepository.GetByIdAsync(id, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", id);
        }

        if (!IsUserPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "PartyAuditLogsForbiddenDetail", "No tiene autorización para consultar los registros de auditoría de una Party a la que no pertenece.");
        }

        var logs = await _partyRepository.GetActivityLogsAsync(id, Math.Clamp(limit, 1, 100), ct);
        return Ok(logs.Select(StashActivityLogDto.FromEntity).ToList());
    }

    private static bool IsUserPartyMember(Party party, Guid userId)
    {
        return party.OwnerUserId == userId || party.PartyMembers.Any(pm => pm.UserId == userId);
    }

    private static bool IsUserPartyDm(Party party, Guid userId)
    {
        if (party.OwnerUserId == userId)
        {
            return true;
        }

        return party.PartyMembers.Any(pm => pm.UserId == userId && pm.Role == "DungeonMaster");
    }
}
