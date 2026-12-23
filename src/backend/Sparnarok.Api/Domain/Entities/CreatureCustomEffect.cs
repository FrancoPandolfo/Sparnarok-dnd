namespace Sparnarok.Api.Domain.Entities;

/// <summary>
/// Efecto custom de campaña persistido en una criatura/personaje:
/// Exaltaciones (con costo diferido de Exhaustion al finalizar), Lingering Injuries,
/// Estados Custom y Efectos de Ítem con disparadores de inicio/fin de turno (StartOfTurn / EndOfTurn).
/// </summary>
public class CreatureCustomEffect
{
    public const int MaxNameLength = 120;
    public const int MaxDescriptionLength = 1_000;
    public const int MaxFormulaLength = 50;
    public const int MaxEffectsPerCreature = 30;
    public const int MaxExhaustionOnEnd = 6;

    public static readonly IReadOnlyList<string> ValidKinds =
        new[] { "Exaltation", "LingeringInjury", "CustomStatus", "ItemEffect" };

    public static readonly IReadOnlyList<string> ValidTurnTriggers =
        new[] { "None", "StartOfTurn", "EndOfTurn" };

    public static readonly IReadOnlyList<string> ValidTriggerEffectTypes =
        new[] { "None", "Heal", "Damage", "Reminder" };

    public Guid Id { get; private set; }
    public Guid CreatureId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Kind { get; private set; } = "CustomStatus";
    public string Description { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public int ExhaustionOnEnd { get; private set; }
    public string TurnTrigger { get; private set; } = "None";
    public string TriggerEffectType { get; private set; } = "None";
    public string? TriggerFormula { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; private set; } = DateTime.UtcNow;

    public Creature? Creature { get; private set; }

    protected CreatureCustomEffect() { }

    public CreatureCustomEffect(
        Guid id,
        Guid creatureId,
        string name,
        string kind,
        string description = "",
        bool isActive = false,
        int exhaustionOnEnd = 0,
        string? turnTrigger = null,
        string? triggerEffectType = null,
        string? triggerFormula = null)
    {
        if (creatureId == Guid.Empty)
            throw new ArgumentException("El identificador de la criatura no puede estar vacío.", nameof(creatureId));

        Id = id == Guid.Empty ? Guid.NewGuid() : id;
        CreatureId = creatureId;
        IsActive = isActive;
        CreatedAt = DateTime.UtcNow;
        Update(name, kind, description, exhaustionOnEnd, turnTrigger, triggerEffectType, triggerFormula);
    }

    public static string? NormalizeKind(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        return ValidKinds.FirstOrDefault(k => k.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public static string? NormalizeTurnTrigger(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "None";
        var trimmed = raw.Trim();
        return ValidTurnTriggers.FirstOrDefault(t => t.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public static string? NormalizeTriggerEffectType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "None";
        var trimmed = raw.Trim();
        return ValidTriggerEffectTypes.FirstOrDefault(t => t.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public void Update(
        string name,
        string kind,
        string description,
        int exhaustionOnEnd = 0,
        string? turnTrigger = null,
        string? triggerEffectType = null,
        string? triggerFormula = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("El nombre del efecto custom es obligatorio.", nameof(name));

        var trimmedName = name.Trim();
        if (trimmedName.Length > MaxNameLength)
            throw new ArgumentException($"El nombre no puede superar los {MaxNameLength} caracteres.", nameof(name));

        var normalizedKind = NormalizeKind(kind)
            ?? throw new ArgumentException($"Tipo de efecto custom inválido: '{kind}'.", nameof(kind));

        var trimmedDesc = description?.Trim() ?? string.Empty;
        if (trimmedDesc.Length > MaxDescriptionLength)
            throw new ArgumentException($"La descripción no puede superar los {MaxDescriptionLength} caracteres.", nameof(description));

        if (exhaustionOnEnd is < 0 or > MaxExhaustionOnEnd)
            throw new ArgumentOutOfRangeException(nameof(exhaustionOnEnd), $"El costo de Exhaustion debe estar entre 0 y {MaxExhaustionOnEnd}.");

        var normalizedTrigger = NormalizeTurnTrigger(turnTrigger)
            ?? throw new ArgumentException($"Momento de disparo inválido: '{turnTrigger}'.", nameof(turnTrigger));

        var normalizedEffectType = NormalizeTriggerEffectType(triggerEffectType)
            ?? throw new ArgumentException($"Tipo de efecto de turno inválido: '{triggerEffectType}'.", nameof(triggerEffectType));

        string? normalizedFormula = string.IsNullOrWhiteSpace(triggerFormula) ? null : triggerFormula.Trim();
        if (normalizedFormula != null && normalizedFormula.Length > MaxFormulaLength)
            throw new ArgumentException($"La fórmula no puede superar los {MaxFormulaLength} caracteres.", nameof(triggerFormula));

        Name = trimmedName;
        Kind = normalizedKind;
        Description = trimmedDesc;
        ExhaustionOnEnd = exhaustionOnEnd;
        TurnTrigger = normalizedTrigger;
        TriggerEffectType = normalizedEffectType;
        TriggerFormula = normalizedFormula;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Activa el efecto custom (ej. iniciar Exaltación de un arma).</summary>
    public void Activate()
    {
        IsActive = true;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Finaliza o desactiva el efecto custom y retorna el delta de Exhaustion que corresponde aplicar
    /// (solo si el efecto estaba activo al momento de finalizarse).
    /// </summary>
    public int End()
    {
        var delta = IsActive ? ExhaustionOnEnd : 0;
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
        return delta;
    }
}
