using System.ComponentModel;
using FluentValidation;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Mcp.Tools;

/// <summary>
/// Herramientas MCP para gestionar mecánicas custom de campaña por criatura/personaje:
/// Exaltaciones (con costo de Exhaustion al terminar), Lingering Injuries, Estados Custom y Turn Triggers (StartOfTurn / EndOfTurn).
/// </summary>
[McpServerToolType]
public sealed class CustomEffectsMcpTools
{
    private readonly IMcpToolExecutionHelper _mcp;
    private readonly ICreatureRepository _creatureRepository;
    private readonly IPartyRepository _partyRepository;
    private readonly ICreatureCustomEffectRepository _effectRepository;
    private readonly IValidator<UpsertCreatureCustomEffectRequestDto> _validator;

    public CustomEffectsMcpTools(
        IMcpToolExecutionHelper mcp,
        ICreatureRepository creatureRepository,
        IPartyRepository partyRepository,
        ICreatureCustomEffectRepository effectRepository,
        IValidator<UpsertCreatureCustomEffectRequestDto> validator)
    {
        _mcp = mcp;
        _creatureRepository = creatureRepository;
        _partyRepository = partyRepository;
        _effectRepository = effectRepository;
        _validator = validator;
    }

    private async Task<Creature> ResolveAccessibleCreatureAsync(
        string creatureIdOrName,
        McpCallerContext caller,
        bool requireWrite,
        CancellationToken ct)
    {
        Creature? creature = null;
        if (Guid.TryParse(creatureIdOrName?.Trim(), out var parsedId))
        {
            creature = await _creatureRepository.GetByIdUnfilteredAsync(parsedId, ct);
        }
        else
        {
            var visible = await _creatureRepository.GetAllAsync(caller.UserId, ct);
            var res = CreatureNameResolver.Resolve(creatureIdOrName, visible);
            creature = res.Match;
        }

        if (creature is null)
        {
            throw new McpToolErrorException(
                "NOT_FOUND",
                _mcp.Localize("CreatureNotFoundDetail", "No se encontró la criatura '{0}'.", creatureIdOrName ?? string.Empty),
                caller.CorrelationId);
        }

        if (caller.IsAdmin) return creature;
        if (creature.OwnerUserId.HasValue && creature.OwnerUserId.Value == caller.UserId) return creature;
        if (!requireWrite && !creature.OwnerUserId.HasValue) return creature;

        var parties = await _partyRepository.GetAllByUserIdAsync(caller.UserId, ct);
        foreach (var party in parties)
        {
            var isDm = party.OwnerUserId == caller.UserId ||
                party.PartyMembers.Any(m => m.UserId == caller.UserId && string.Equals(m.Role, "DungeonMaster", StringComparison.OrdinalIgnoreCase));
            if (isDm && party.Members.Any(m => m.Id == creature.Id)) return creature;
            if (!requireWrite && party.Members.Any(m => m.Id == creature.Id)) return creature;
        }

        throw new McpToolErrorException(
            "FORBIDDEN",
            _mcp.Localize("CustomEffectForbiddenDetail", "No tienes autorización para ver o modificar efectos custom de esta criatura."),
            caller.CorrelationId);
    }

    [McpServerTool(Name = "list_creature_custom_effects")]
    [Description("Lists custom campaign effects (Exaltations, Lingering Injuries, Custom Statuses, Start/End of Turn item triggers) on a creature or hero. Requires scope 'codex:read'.")]
    public Task<CallToolResult> ListCustomEffectsAsync(
        [Description("Creature GUID or name (e.g. 'Judope').")] string creatureIdOrName,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("list_creature_custom_effects", McpScopes.CodexRead, async (caller, token) =>
        {
            var creature = await ResolveAccessibleCreatureAsync(creatureIdOrName, caller, requireWrite: false, token);
            var effects = await _effectRepository.GetByCreatureIdAsync(creature.Id, token);
            return new
            {
                creatureId = creature.Id,
                creatureName = creature.Name,
                count = effects.Count,
                items = effects.Select(CreatureCustomEffectDto.FromEntity).ToList()
            };
        }, ct);
    }

    [McpServerTool(Name = "upsert_creature_custom_effect")]
    [Description("Creates or updates (by name) a custom campaign effect on a character/creature: Exaltation (with exhaustionOnEnd), LingeringInjury, CustomStatus, or ItemEffect with StartOfTurn/EndOfTurn triggers (e.g. Heal 1d6+2). Requires scope 'bestiary:write'.")]
    public Task<CallToolResult> UpsertCustomEffectAsync(
        [Description("Creature GUID or name.")] string creatureIdOrName,
        [Description("Effect name (e.g. 'Dagas Exaltadas', 'Costilla Rota', 'Anillo de Regeneración').")] string name,
        [Description("Kind: Exaltation, LingeringInjury, CustomStatus, or ItemEffect.")] string kind,
        [Description("Rules or narrative description.")] string description = "",
        [Description("Exhaustion levels (0-6) automatically gained when ending an active Exaltation.")] int exhaustionOnEnd = 0,
        [Description("Turn trigger timing: None, StartOfTurn, or EndOfTurn.")] string turnTrigger = "None",
        [Description("Trigger effect type: None, Heal, Damage, or Reminder.")] string triggerEffectType = "None",
        [Description("Optional bounded dice/flat formula (e.g. '1d6+2', '5').")] string? triggerFormula = null,
        [Description("Optional active state override.")] bool? isActive = null,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("upsert_creature_custom_effect", McpScopes.BestiaryWrite, async (caller, token) =>
        {
            var req = new UpsertCreatureCustomEffectRequestDto(
                name,
                kind,
                description,
                isActive,
                exhaustionOnEnd,
                turnTrigger,
                triggerEffectType,
                triggerFormula);

            var validation = await _validator.ValidateAsync(req, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            var creature = await ResolveAccessibleCreatureAsync(creatureIdOrName, caller, requireWrite: true, token);
            var existingList = await _effectRepository.GetByCreatureIdAsync(creature.Id, token);
            var existingMatch = existingList.FirstOrDefault(e => string.Equals(e.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

            if (existingMatch != null)
            {
                var tracked = await _effectRepository.GetByIdAsync(existingMatch.Id, token);
                if (tracked != null)
                {
                    tracked.Update(req.Name, req.Kind, req.Description, req.ExhaustionOnEnd, req.TurnTrigger, req.TriggerEffectType, req.TriggerFormula);
                    if (req.IsActive.HasValue)
                    {
                        if (req.IsActive.Value) tracked.Activate();
                        else tracked.End();
                    }
                    await _effectRepository.UpdateAsync(tracked, token);
                    await _effectRepository.SaveChangesAsync(token);
                    return new { action = "updated", effect = CreatureCustomEffectDto.FromEntity(tracked) };
                }
            }

            if (existingList.Count >= CreatureCustomEffect.MaxEffectsPerCreature)
            {
                throw new McpToolErrorException(
                    "LIMIT_EXCEEDED",
                    _mcp.Localize("CustomEffectLimitDetail", "Esta criatura alcanzó el máximo de {0} efectos custom.", CreatureCustomEffect.MaxEffectsPerCreature),
                    caller.CorrelationId);
            }

            var normalizedKind = CreatureCustomEffect.NormalizeKind(req.Kind)!;
            var defaultActive = !string.Equals(normalizedKind, "Exaltation", StringComparison.OrdinalIgnoreCase);
            var created = new CreatureCustomEffect(
                Guid.NewGuid(),
                creature.Id,
                req.Name,
                normalizedKind,
                req.Description,
                req.IsActive ?? defaultActive,
                req.ExhaustionOnEnd,
                req.TurnTrigger,
                req.TriggerEffectType,
                req.TriggerFormula);

            await _effectRepository.AddAsync(created, token);
            await _effectRepository.SaveChangesAsync(token);
            return new { action = "created", effect = CreatureCustomEffectDto.FromEntity(created) };
        }, ct);
    }

    [McpServerTool(Name = "toggle_creature_custom_effect")]
    [Description("Activates or ends a custom effect (e.g. activate/end an Exaltation, returning exhaustionDeltaAdded). Requires scope 'bestiary:write'.")]
    public Task<CallToolResult> ToggleCustomEffectAsync(
        [Description("Creature GUID or name.")] string creatureIdOrName,
        [Description("Effect GUID or exact name.")] string effectIdOrName,
        [Description("True to activate, false to end/deactivate (returns exhaustionDeltaAdded if active).")] bool activate,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("toggle_creature_custom_effect", McpScopes.BestiaryWrite, async (caller, token) =>
        {
            var creature = await ResolveAccessibleCreatureAsync(creatureIdOrName, caller, requireWrite: true, token);
            var effects = await _effectRepository.GetByCreatureIdAsync(creature.Id, token);

            CreatureCustomEffect? matchedSummary = Guid.TryParse(effectIdOrName?.Trim(), out var eid)
                ? effects.FirstOrDefault(e => e.Id == eid)
                : effects.FirstOrDefault(e => string.Equals(e.Name.Trim(), effectIdOrName?.Trim(), StringComparison.OrdinalIgnoreCase));

            if (matchedSummary is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("CustomEffectNotFoundDetail", "No se encontró el efecto custom solicitado."),
                    caller.CorrelationId);
            }

            var tracked = await _effectRepository.GetByIdAsync(matchedSummary.Id, token);
            if (tracked is null)
            {
                throw new McpToolErrorException(
                    "NOT_FOUND",
                    _mcp.Localize("CustomEffectNotFoundDetail", "No se encontró el efecto custom solicitado."),
                    caller.CorrelationId);
            }

            int exhaustionDelta = 0;
            if (activate) tracked.Activate();
            else exhaustionDelta = tracked.End();

            await _effectRepository.UpdateAsync(tracked, token);
            await _effectRepository.SaveChangesAsync(token);

            return new EndCreatureCustomEffectResponseDto(CreatureCustomEffectDto.FromEntity(tracked), exhaustionDelta);
        }, ct);
    }
}
