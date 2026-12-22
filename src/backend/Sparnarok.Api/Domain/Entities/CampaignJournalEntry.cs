namespace Sparnarok.Api.Domain.Entities;

/// <summary>
/// Entrada compartida del Diario de Campaña de una Party (Misiones, NPCs, Lugares, Facciones, Handouts, Lore).
/// Soporta visibilidad controlada por el Dungeon Master (RLS estricta) y aportes opcionales de jugadores.
/// </summary>
public class CampaignJournalEntry
{
    public const int MaxTitleLength = 150;
    public const int MaxContentLength = 10_000;
    public const int MaxTagsLength = 250;
    public const int MaxEntriesPerParty = 500;
    public const string DefaultAllowedPlayerCategories = "Npc,Location,Quest,Lore";

    public static readonly IReadOnlyList<string> ValidCategories =
        new[] { "Quest", "Npc", "Location", "Faction", "Handout", "Lore" };

    public static readonly IReadOnlyList<string> ValidStatuses =
        new[] { "Active", "Completed", "Failed", "Hidden" };

    public Guid Id { get; private set; }
    public Guid PartyId { get; private set; }
    public Guid AuthorUserId { get; private set; }
    public string Category { get; private set; } = "Lore";
    public string Title { get; private set; } = string.Empty;
    public string ContentMarkdown { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Active";
    public bool IsVisibleToPlayers { get; private set; }
    public string? Tags { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; private set; } = DateTime.UtcNow;

    public Party? Party { get; private set; }
    public ApplicationUser? AuthorUser { get; private set; }

    protected CampaignJournalEntry() { }

    public CampaignJournalEntry(
        Guid id,
        Guid partyId,
        Guid authorUserId,
        string category,
        string title,
        string contentMarkdown,
        string? status = null,
        bool isVisibleToPlayers = false,
        string? tags = null)
    {
        if (partyId == Guid.Empty)
            throw new ArgumentException("El identificador de la Party no puede estar vacío.", nameof(partyId));
        if (authorUserId == Guid.Empty)
            throw new ArgumentException("El identificador del autor no puede estar vacío.", nameof(authorUserId));

        Id = id == Guid.Empty ? Guid.NewGuid() : id;
        PartyId = partyId;
        AuthorUserId = authorUserId;
        IsVisibleToPlayers = isVisibleToPlayers;
        CreatedAt = DateTime.UtcNow;
        Update(title, contentMarkdown, category, status, tags);
    }

    public static string? NormalizeCategory(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        return ValidCategories.FirstOrDefault(c => c.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public static string? NormalizeStatus(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Active";
        var trimmed = raw.Trim();
        return ValidStatuses.FirstOrDefault(s => s.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public void Update(
        string title,
        string contentMarkdown,
        string category,
        string? status = null,
        string? tags = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("El título de la entrada no puede estar vacío.", nameof(title));

        var trimmedTitle = title.Trim();
        if (trimmedTitle.Length > MaxTitleLength)
            throw new ArgumentException($"El título no puede superar los {MaxTitleLength} caracteres.", nameof(title));

        var trimmedContent = contentMarkdown?.Trim() ?? string.Empty;
        if (trimmedContent.Length > MaxContentLength)
            throw new ArgumentException($"El contenido no puede superar los {MaxContentLength} caracteres.", nameof(contentMarkdown));

        var normalizedCat = NormalizeCategory(category)
            ?? throw new ArgumentException($"Categoría inválida: '{category}'.", nameof(category));

        var normalizedStatus = NormalizeStatus(status)
            ?? throw new ArgumentException($"Estado inválido: '{status}'.", nameof(status));

        string? normalizedTags = null;
        if (!string.IsNullOrWhiteSpace(tags))
        {
            normalizedTags = tags.Trim();
            if (normalizedTags.Length > MaxTagsLength)
            {
                normalizedTags = normalizedTags[..MaxTagsLength];
            }
        }

        Title = trimmedTitle;
        ContentMarkdown = trimmedContent;
        Category = normalizedCat;
        Status = normalizedStatus;
        Tags = normalizedTags;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetVisibility(bool isVisibleToPlayers)
    {
        IsVisibleToPlayers = isVisibleToPlayers;
        UpdatedAt = DateTime.UtcNow;
    }
}
