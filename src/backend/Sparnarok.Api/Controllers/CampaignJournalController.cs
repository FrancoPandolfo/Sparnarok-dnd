using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Localization;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Hubs;

namespace Sparnarok.Api.Controllers;

/// <summary>
/// Gestiona el Diario de Campaña compartido de cada Party (Misiones, NPCs, Lugares, Facciones, Handouts y Lore)
/// con control de visibilidad DM vs Jugadores (RLS en SQL), aportes configurables por el DM y reveal en tiempo real vía SignalR.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/parties/{partyId:guid}/journal")]
[Produces("application/json")]
public sealed class CampaignJournalController : ControllerBase
{
    private readonly IPartyRepository _partyRepository;
    private readonly ICampaignJournalRepository _journalRepository;
    private readonly IValidator<UpsertCampaignJournalEntryRequestDto> _entryValidator;
    private readonly IValidator<UpdatePartyJournalSettingsRequestDto> _settingsValidator;
    private readonly IHubContext<LiveCombatHub>? _liveCombatHub;
    private readonly IStringLocalizer<SharedResource>? _localizer;

    public CampaignJournalController(
        IPartyRepository partyRepository,
        ICampaignJournalRepository journalRepository,
        IValidator<UpsertCampaignJournalEntryRequestDto> entryValidator,
        IValidator<UpdatePartyJournalSettingsRequestDto> settingsValidator,
        IHubContext<LiveCombatHub>? liveCombatHub = null,
        IStringLocalizer<SharedResource>? localizer = null)
    {
        _partyRepository = partyRepository;
        _journalRepository = journalRepository;
        _entryValidator = entryValidator;
        _settingsValidator = settingsValidator;
        _liveCombatHub = liveCombatHub;
        _localizer = localizer;
    }

    private static bool IsDungeonMaster(Party party, Guid userId) =>
        party.OwnerUserId == userId ||
        party.PartyMembers.Any(m => m.UserId == userId && string.Equals(m.Role, "DungeonMaster", StringComparison.OrdinalIgnoreCase));

    private static bool IsPartyMember(Party party, Guid userId) =>
        party.OwnerUserId == userId || party.PartyMembers.Any(m => m.UserId == userId);

    /// <summary>
    /// Lista las entradas del Diario de Campaña con paginación y filtros.
    /// El DM ve todas las entradas; los Jugadores ven estrictamente las entradas visibles o propias (RLS en SQL).
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedCampaignJournalResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedCampaignJournalResponseDto>> GetEntries(
        Guid partyId,
        [FromQuery] string? category = null,
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
        }

        if (!IsPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "JournalPartyForbiddenDetail", "Debes ser miembro de la Party para acceder al Diario de Campaña.");
        }

        var isDm = IsDungeonMaster(party, userId.Value);
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 50);

        var (items, totalCount) = await _journalRepository.GetPagedAsync(
            partyId,
            userId.Value,
            isDm,
            category,
            status,
            search,
            safePage,
            safePageSize,
            ct);

        return Ok(new PagedCampaignJournalResponseDto(
            party.Id,
            party.Name,
            isDm,
            party.AllowPlayerJournalContributions,
            party.GetAllowedPlayerJournalCategoriesList(),
            safePage,
            safePageSize,
            totalCount,
            items.Select(CampaignJournalEntryDto.FromEntity).ToList()));
    }

    /// <summary>
    /// Obtiene una entrada específica del Diario de Campaña respetando RLS estricta.
    /// </summary>
    [HttpGet("{entryId:guid}")]
    [ProducesResponseType(typeof(CampaignJournalEntryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CampaignJournalEntryDto>> GetEntryById(
        Guid partyId,
        Guid entryId,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
        }

        if (!IsPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "JournalPartyForbiddenDetail", "Debes ser miembro de la Party para acceder al Diario de Campaña.");
        }

        var entry = await _journalRepository.GetByIdAsync(entryId, ct);
        var isDm = IsDungeonMaster(party, userId.Value);
        if (entry is null || entry.PartyId != partyId || (!isDm && !entry.IsVisibleToPlayers && entry.AuthorUserId != userId.Value))
        {
            return this.NotFoundProblem(_localizer, "JournalEntryNotFoundTitle", "Entrada no encontrada", "JournalEntryNotFoundDetail", "No se encontró la entrada solicitada en el Diario de Campaña.");
        }

        return Ok(CampaignJournalEntryDto.FromEntity(entry));
    }

    /// <summary>
    /// Crea (o actualiza por título + categoría si <c>UpsertByTitle</c> es true) una entrada en el Diario de Campaña.
    /// El DM siempre puede crear; un Jugador solo si el DM habilitó contribuciones para esa categoría.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(CampaignJournalEntryDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(CampaignJournalEntryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CampaignJournalEntryDto>> CreateOrUpsertEntry(
        Guid partyId,
        [FromBody] UpsertCampaignJournalEntryRequestDto request,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var validationResult = await _entryValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
        }

        if (!IsPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "JournalPartyForbiddenDetail", "Debes ser miembro de la Party para acceder al Diario de Campaña.");
        }

        var isDm = IsDungeonMaster(party, userId.Value);
        var normalizedCategory = CampaignJournalEntry.NormalizeCategory(request.Category)!;

        if (!isDm && !party.IsJournalCategoryAllowedForPlayers(normalizedCategory))
        {
            return this.ForbiddenProblem(
                _localizer,
                "JournalPlayerContributionForbiddenDetail",
                "El Dungeon Master no ha habilitado aportes de jugadores para esta categoría en el Diario de Campaña.");
        }

        if (request.UpsertByTitle)
        {
            var existing = await _journalRepository.FindByTitleAndCategoryAsync(
                partyId, request.Title, normalizedCategory, ct);

            if (existing != null)
            {
                if (!isDm && existing.AuthorUserId != userId.Value)
                {
                    return this.ForbiddenProblem(
                        _localizer,
                        "JournalEditForbiddenDetail",
                        "Solo el Dungeon Master o el autor original pueden modificar esta entrada del Diario de Campaña.");
                }

                var wasHidden = !existing.IsVisibleToPlayers;
                existing.Update(request.Title, request.ContentMarkdown, normalizedCategory, request.Status, request.Tags);
                if (isDm && request.IsVisibleToPlayers.HasValue)
                {
                    existing.SetVisibility(request.IsVisibleToPlayers.Value);
                }

                await _journalRepository.UpdateAsync(existing, ct);
                await _journalRepository.SaveChangesAsync(ct);

                if (isDm && wasHidden && existing.IsVisibleToPlayers)
                {
                    await TryNotifyRevealAsync(partyId, existing, ct);
                }

                return Ok(CampaignJournalEntryDto.FromEntity(existing));
            }
        }

        var currentCount = await _journalRepository.CountByPartyAsync(partyId, ct);
        if (currentCount >= CampaignJournalEntry.MaxEntriesPerParty)
        {
            return this.BadRequestProblem(
                _localizer,
                "JournalLimitReachedTitle", "Límite de entradas alcanzado",
                "JournalLimitReachedDetail", "Esta Party alcanzó el límite máximo de {0} entradas en el Diario de Campaña.",
                CampaignJournalEntry.MaxEntriesPerParty);
        }

        // DM crea oculto por defecto salvo que indique lo contrario; Jugador siempre crea visible para la Party
        var initialVisibility = isDm ? (request.IsVisibleToPlayers ?? false) : true;
        var entry = new CampaignJournalEntry(
            Guid.NewGuid(),
            partyId,
            userId.Value,
            normalizedCategory,
            request.Title,
            request.ContentMarkdown,
            request.Status,
            initialVisibility,
            request.Tags);

        await _journalRepository.AddAsync(entry, ct);
        await _journalRepository.SaveChangesAsync(ct);

        if (isDm && entry.IsVisibleToPlayers)
        {
            await TryNotifyRevealAsync(partyId, entry, ct);
        }

        return CreatedAtAction(
            nameof(GetEntryById),
            new { partyId, entryId = entry.Id },
            CampaignJournalEntryDto.FromEntity(entry));
    }

    /// <summary>
    /// Actualiza una entrada existente. El DM puede editar cualquiera; un Jugador solo sus propias entradas.
    /// </summary>
    [HttpPut("{entryId:guid}")]
    [ProducesResponseType(typeof(CampaignJournalEntryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CampaignJournalEntryDto>> UpdateEntry(
        Guid partyId,
        Guid entryId,
        [FromBody] UpsertCampaignJournalEntryRequestDto request,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var validationResult = await _entryValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
        }

        if (!IsPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "JournalPartyForbiddenDetail", "Debes ser miembro de la Party para acceder al Diario de Campaña.");
        }

        var entry = await _journalRepository.GetByIdAsync(entryId, ct);
        if (entry is null || entry.PartyId != partyId)
        {
            return this.NotFoundProblem(_localizer, "JournalEntryNotFoundTitle", "Entrada no encontrada", "JournalEntryNotFoundDetail", "No se encontró la entrada solicitada en el Diario de Campaña.");
        }

        var isDm = IsDungeonMaster(party, userId.Value);
        if (!isDm && entry.AuthorUserId != userId.Value)
        {
            return this.ForbiddenProblem(
                _localizer,
                "JournalEditForbiddenDetail",
                "Solo el Dungeon Master o el autor original pueden modificar esta entrada del Diario de Campaña.");
        }

        var normalizedCategory = CampaignJournalEntry.NormalizeCategory(request.Category)!;
        if (!isDm && !party.IsJournalCategoryAllowedForPlayers(normalizedCategory))
        {
            return this.ForbiddenProblem(
                _localizer,
                "JournalPlayerContributionForbiddenDetail",
                "El Dungeon Master no ha habilitado aportes de jugadores para esta categoría en el Diario de Campaña.");
        }

        var wasHidden = !entry.IsVisibleToPlayers;
        entry.Update(request.Title, request.ContentMarkdown, normalizedCategory, request.Status, request.Tags);
        if (isDm && request.IsVisibleToPlayers.HasValue)
        {
            entry.SetVisibility(request.IsVisibleToPlayers.Value);
        }

        await _journalRepository.UpdateAsync(entry, ct);
        await _journalRepository.SaveChangesAsync(ct);

        if (isDm && wasHidden && entry.IsVisibleToPlayers)
        {
            await TryNotifyRevealAsync(partyId, entry, ct);
        }

        return Ok(CampaignJournalEntryDto.FromEntity(entry));
    }

    /// <summary>
    /// Revela u oculta una entrada del Diario de Campaña para los Jugadores (acción exclusiva del DM).
    /// Al revelar, emite una notificación en tiempo real 'ReceiveJournalReveal' a la Party por SignalR.
    /// </summary>
    [HttpPatch("{entryId:guid}/visibility")]
    [ProducesResponseType(typeof(CampaignJournalEntryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CampaignJournalEntryDto>> SetVisibility(
        Guid partyId,
        Guid entryId,
        [FromBody] UpdateCampaignJournalVisibilityRequestDto request,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
        }

        if (!IsDungeonMaster(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "JournalDmOnlyForbiddenDetail", "Solo el Dungeon Master puede realizar esta acción en el Diario de Campaña.");
        }

        var entry = await _journalRepository.GetByIdAsync(entryId, ct);
        if (entry is null || entry.PartyId != partyId)
        {
            return this.NotFoundProblem(_localizer, "JournalEntryNotFoundTitle", "Entrada no encontrada", "JournalEntryNotFoundDetail", "No se encontró la entrada solicitada en el Diario de Campaña.");
        }

        var wasHidden = !entry.IsVisibleToPlayers;
        entry.SetVisibility(request.IsVisibleToPlayers);

        await _journalRepository.UpdateAsync(entry, ct);
        await _journalRepository.SaveChangesAsync(ct);

        if (wasHidden && entry.IsVisibleToPlayers)
        {
            await TryNotifyRevealAsync(partyId, entry, ct);
        }

        return Ok(CampaignJournalEntryDto.FromEntity(entry));
    }

    /// <summary>
    /// Elimina una entrada del Diario de Campaña. El DM puede borrar cualquiera; un Jugador solo sus propias entradas.
    /// </summary>
    [HttpDelete("{entryId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteEntry(
        Guid partyId,
        Guid entryId,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
        }

        if (!IsPartyMember(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "JournalPartyForbiddenDetail", "Debes ser miembro de la Party para acceder al Diario de Campaña.");
        }

        var entry = await _journalRepository.GetByIdAsync(entryId, ct);
        if (entry is null || entry.PartyId != partyId)
        {
            return this.NotFoundProblem(_localizer, "JournalEntryNotFoundTitle", "Entrada no encontrada", "JournalEntryNotFoundDetail", "No se encontró la entrada solicitada en el Diario de Campaña.");
        }

        var isDm = IsDungeonMaster(party, userId.Value);
        if (!isDm && entry.AuthorUserId != userId.Value)
        {
            return this.ForbiddenProblem(
                _localizer,
                "JournalDeleteForbiddenDetail",
                "Solo el Dungeon Master o el autor original pueden eliminar esta entrada del Diario de Campaña.");
        }

        await _journalRepository.DeleteAsync(entry, ct);
        await _journalRepository.SaveChangesAsync(ct);

        return NoContent();
    }

    /// <summary>
    /// Configura si los Jugadores pueden aportar entradas al Diario de Campaña y en qué categorías (acción exclusiva del DM).
    /// </summary>
    [HttpPatch("/api/v1/parties/{partyId:guid}/journal-settings")]
    [ProducesResponseType(typeof(PartyJournalSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PartyJournalSettingsDto>> UpdateJournalSettings(
        Guid partyId,
        [FromBody] UpdatePartyJournalSettingsRequestDto request,
        CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue) return this.UnauthorizedProblem(_localizer);

        var validationResult = await _settingsValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var party = await _partyRepository.GetByIdAsync(partyId, ct);
        if (party is null)
        {
            return this.NotFoundProblem(_localizer, "PartyNotFoundTitle", "Party no encontrada", "PartyNotFoundDetail", "No se encontró la Party con ID '{0}'.", partyId);
        }

        if (!IsDungeonMaster(party, userId.Value))
        {
            return this.ForbiddenProblem(_localizer, "JournalDmOnlyForbiddenDetail", "Solo el Dungeon Master puede realizar esta acción en el Diario de Campaña.");
        }

        party.UpdateJournalSettings(request.AllowPlayerJournalContributions, request.AllowedPlayerJournalCategories);
        await _partyRepository.UpdateAsync(party, ct);
        await _partyRepository.SaveChangesAsync(ct);

        return Ok(new PartyJournalSettingsDto(
            party.Id,
            party.AllowPlayerJournalContributions,
            party.GetAllowedPlayerJournalCategoriesList()));
    }

    private async Task TryNotifyRevealAsync(Guid partyId, CampaignJournalEntry entry, CancellationToken ct)
    {
        if (_liveCombatHub == null) return;
        try
        {
            var payload = new JournalRevealNotificationDto(
                partyId,
                entry.Id,
                entry.Category,
                entry.Title,
                DateTime.UtcNow);
            await _liveCombatHub.Clients
                .Group(LiveCombatHub.GetPartyGroupName(partyId))
                .SendAsync("ReceiveJournalReveal", payload, ct);
        }
        catch
        {
            // No bloquear la persistencia HTTP si falla la difusión SignalR efímera
        }
    }
}
