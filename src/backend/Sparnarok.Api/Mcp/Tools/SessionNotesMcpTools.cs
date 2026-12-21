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
/// Herramientas MCP para consultar las Partys del usuario y gestionar sus notas privadas de sesión en Markdown
/// con aislamiento estricto por usuario (<c>OwnerUserId == CurrentUserId</c>).
/// </summary>
[McpServerToolType]
public sealed class SessionNotesMcpTools
{
    private const int MaxNoteContentLength = 100_000;

    private readonly IMcpToolExecutionHelper _mcp;
    private readonly IPartyRepository _partyRepository;
    private readonly ISessionNoteRepository _noteRepository;
    private readonly IValidator<CreateSessionNoteRequest> _createValidator;
    private readonly IValidator<UpdateSessionNoteRequest> _updateValidator;

    public SessionNotesMcpTools(
        IMcpToolExecutionHelper mcp,
        IPartyRepository partyRepository,
        ISessionNoteRepository noteRepository,
        IValidator<CreateSessionNoteRequest> createValidator,
        IValidator<UpdateSessionNoteRequest> updateValidator)
    {
        _mcp = mcp;
        _partyRepository = partyRepository;
        _noteRepository = noteRepository;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }

    private static bool IsPartyMember(Party party, Guid userId) =>
        party.OwnerUserId == userId || party.PartyMembers.Any(m => m.UserId == userId);

    [McpServerTool(Name = "list_my_parties")]
    [Description("Lists all Parties the authenticated user belongs to, including party IDs, names, and the user's role in each Party. Requires scope 'parties:read' or 'notes:read'.")]
    public Task<CallToolResult> ListMyPartiesAsync(CancellationToken ct = default)
    {
        return _mcp.ExecuteAnyScopeAsync(
            "list_my_parties",
            new[] { McpScopes.PartiesRead, McpScopes.NotesRead },
            async (caller, token) =>
            {
                var parties = await _partyRepository.GetAllByUserIdAsync(caller.UserId, token);
                var items = parties.Select(p =>
                {
                    var membership = p.PartyMembers.FirstOrDefault(m => m.UserId == caller.UserId);
                    var role = p.OwnerUserId == caller.UserId
                        ? (membership?.Role.ToString() ?? "DungeonMaster")
                        : (membership?.Role.ToString() ?? "Player");

                    return new
                    {
                        p.Id,
                        p.Name,
                        Role = role,
                        IsOwner = p.OwnerUserId == caller.UserId,
                        InGameName = membership?.InGameName,
                        MemberCount = p.Members.Count,
                        p.CreatedAt
                    };
                }).ToList();

                return new { count = items.Count, items };
            },
            ct);
    }

    [McpServerTool(Name = "list_session_notes")]
    [Description("Lists the authenticated user's private session notes for a Party, with optional text search on title or content. Requires scope 'notes:read'.")]
    public Task<CallToolResult> ListSessionNotesAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Optional case-insensitive search term across note title and content.")] string? search = null,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("list_session_notes", McpScopes.NotesRead, async (caller, token) =>
        {
            var party = await EnsurePartyMembershipAsync(partyId, caller, token);
            var notes = await _noteRepository.GetAllByPartyAndOwnerAsync(party.Id, caller.UserId, token);

            IEnumerable<SessionNote> filtered = notes;
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                filtered = filtered.Where(n =>
                    n.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    n.Content.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            var items = filtered
                .Select(n => new
                {
                    n.Id,
                    n.PartyId,
                    n.Title,
                    Preview = n.Content.Length > 200 ? n.Content[..200] + "..." : n.Content,
                    n.CreatedAt,
                    n.UpdatedAt
                })
                .ToList();

            return new { partyId = party.Id, partyName = party.Name, count = items.Count, items };
        }, ct);
    }

    [McpServerTool(Name = "get_session_note")]
    [Description("Retrieves the full Markdown content of one of the caller's private session notes. Requires scope 'notes:read'.")]
    public Task<CallToolResult> GetSessionNoteAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Unique GUID of the session note.")] Guid noteId,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("get_session_note", McpScopes.NotesRead, async (caller, token) =>
        {
            await EnsurePartyMembershipAsync(partyId, caller, token);
            var note = await EnsureOwnedNoteAsync(partyId, noteId, caller, token);
            return SessionNoteResponseDto.FromEntity(note);
        }, ct);
    }

    [McpServerTool(Name = "create_session_note")]
    [Description("Creates a new private Markdown session note for the authenticated user in a Party. Requires scope 'notes:write'.")]
    public Task<CallToolResult> CreateSessionNoteAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Title of the session note (max 200 chars).")] string title,
        [Description("Markdown body content of the session note (max 100,000 chars).")] string contentMarkdown,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("create_session_note", McpScopes.NotesWrite, async (caller, token) =>
        {
            await EnsurePartyMembershipAsync(partyId, caller, token);

            var request = new CreateSessionNoteRequest(title, contentMarkdown ?? string.Empty);
            var validation = await _createValidator.ValidateAsync(request, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            var note = new SessionNote(Guid.NewGuid(), partyId, caller.UserId, request.Title, request.Content);
            await _noteRepository.AddAsync(note, token);
            await _noteRepository.SaveChangesAsync(token);

            return SessionNoteResponseDto.FromEntity(note);
        }, ct);
    }

    [McpServerTool(Name = "update_session_note")]
    [Description("Updates the title and/or Markdown content of an existing private session note owned by the caller. Requires scope 'notes:write'.")]
    public Task<CallToolResult> UpdateSessionNoteAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Unique GUID of the session note.")] Guid noteId,
        [Description("Optional new title (keeps current title if omitted).")] string? title = null,
        [Description("Optional new Markdown content (keeps current content if omitted).")] string? contentMarkdown = null,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("update_session_note", McpScopes.NotesWrite, async (caller, token) =>
        {
            await EnsurePartyMembershipAsync(partyId, caller, token);
            var note = await EnsureOwnedNoteAsync(partyId, noteId, caller, token);

            var nextTitle = title ?? note.Title;
            var nextContent = contentMarkdown ?? note.Content;

            var request = new UpdateSessionNoteRequest(nextTitle, nextContent);
            var validation = await _updateValidator.ValidateAsync(request, token);
            if (!validation.IsValid)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.ValidationFailed", "Los datos enviados no superaron la validación."),
                    caller.CorrelationId,
                    validation.ToDictionary());
            }

            note.Update(request.Title, request.Content);
            await _noteRepository.UpdateAsync(note, token);
            await _noteRepository.SaveChangesAsync(token);

            return SessionNoteResponseDto.FromEntity(note);
        }, ct);
    }

    [McpServerTool(Name = "append_to_session_note")]
    [Description("Appends a new Markdown section to the end of an existing private session note owned by the caller without overwriting previous content. Requires scope 'notes:write'.")]
    public Task<CallToolResult> AppendToSessionNoteAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Unique GUID of the session note.")] Guid noteId,
        [Description("Markdown text/section to append.")] string markdownSection,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("append_to_session_note", McpScopes.NotesWrite, async (caller, token) =>
        {
            if (string.IsNullOrWhiteSpace(markdownSection))
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.AppendContentRequired", "El contenido Markdown a anexar no puede estar vacío."),
                    caller.CorrelationId);
            }

            await EnsurePartyMembershipAsync(partyId, caller, token);
            var note = await EnsureOwnedNoteAsync(partyId, noteId, caller, token);

            var combined = string.IsNullOrWhiteSpace(note.Content)
                ? markdownSection.Trim()
                : $"{note.Content.TrimEnd()}\n\n{markdownSection.Trim()}";

            if (combined.Length > MaxNoteContentLength)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Validation.NoteContentMaxLength", "El contenido de la nota no puede superar los 100,000 caracteres."),
                    caller.CorrelationId);
            }

            note.Update(note.Title, combined);
            await _noteRepository.UpdateAsync(note, token);
            await _noteRepository.SaveChangesAsync(token);

            return SessionNoteResponseDto.FromEntity(note);
        }, ct);
    }

    [McpServerTool(Name = "delete_session_note")]
    [Description("Permanently deletes one of the caller's private session notes. Requires explicit confirm=true to prevent accidental deletion. Requires scope 'notes:write'.")]
    public Task<CallToolResult> DeleteSessionNoteAsync(
        [Description("Unique GUID of the Party.")] Guid partyId,
        [Description("Unique GUID of the session note.")] Guid noteId,
        [Description("Must be set to true to confirm permanent deletion.")] bool confirm = false,
        CancellationToken ct = default)
    {
        return _mcp.ExecuteAsync("delete_session_note", McpScopes.NotesWrite, async (caller, token) =>
        {
            if (!confirm)
            {
                throw new McpToolErrorException(
                    "VALIDATION_ERROR",
                    _mcp.Localize("Mcp.DeleteConfirmationRequired", "Debes establecer confirm=true para confirmar la eliminación permanente."),
                    caller.CorrelationId);
            }

            await EnsurePartyMembershipAsync(partyId, caller, token);
            var note = await EnsureOwnedNoteAsync(partyId, noteId, caller, token);

            await _noteRepository.DeleteAsync(note, token);
            await _noteRepository.SaveChangesAsync(token);

            return new { deleted = true, noteId, partyId };
        }, ct);
    }

    private async Task<Party> EnsurePartyMembershipAsync(Guid partyId, McpCallerContext caller, CancellationToken ct)
    {
        var party = await _partyRepository.GetByIdAsync(partyId, ct);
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

        return party;
    }

    private async Task<SessionNote> EnsureOwnedNoteAsync(Guid partyId, Guid noteId, McpCallerContext caller, CancellationToken ct)
    {
        var note = await _noteRepository.GetByIdAsync(noteId, ct);
        if (note is null || note.PartyId != partyId)
        {
            throw new McpToolErrorException(
                "NOT_FOUND",
                _mcp.Localize("SessionNoteNotFoundDetail", "No se encontró la nota de sesión con ID '{0}'.", noteId),
                caller.CorrelationId);
        }

        if (note.OwnerUserId != caller.UserId)
        {
            throw new McpToolErrorException(
                "FORBIDDEN",
                _mcp.Localize("SessionNoteForbiddenDetail", "No tienes permisos para acceder o modificar una nota privada de otro usuario."),
                caller.CorrelationId);
        }

        return note;
    }
}
