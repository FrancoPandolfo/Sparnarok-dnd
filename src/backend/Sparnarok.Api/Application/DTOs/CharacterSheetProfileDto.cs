using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sparnarok.Api.Application.DTOs;

/// <summary>
/// Datos opcionales extendidos de la hoja de personaje D&amp;D 5e (2024) asociados a un Héroe Custom (PC).
/// Todos los campos son opcionales para preservar la creación rápida de combatientes.
/// </summary>
public record CharacterSheetProfileDto(
    string? CharacterClass = null,
    string? Subclass = null,
    string? Species = null,
    string? Background = null,
    string? Alignment = null,
    string? HitDice = null,
    int? InitiativeBonus = null,
    int? PassivePerception = null,
    IReadOnlyList<string>? SavingThrowProficiencies = null,
    IReadOnlyList<string>? SkillProficiencies = null,
    IReadOnlyList<string>? WeaponMasteries = null,
    string? Languages = null,
    string? Senses = null,
    string? EquipmentNotes = null,
    string? FeaturesAndTraits = null,
    string? SpellsNotes = null,
    string? BackstoryNotes = null)
{
    public const int MaxSerializedLength = 16384;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// Serializa el perfil a JSON compacto o retorna <c>null</c> si no hay datos poblados.
    /// </summary>
    public static string? Serialize(CharacterSheetProfileDto? sheet)
    {
        if (sheet is null) return null;

        var hasAnyValue =
            !string.IsNullOrWhiteSpace(sheet.CharacterClass) ||
            !string.IsNullOrWhiteSpace(sheet.Subclass) ||
            !string.IsNullOrWhiteSpace(sheet.Species) ||
            !string.IsNullOrWhiteSpace(sheet.Background) ||
            !string.IsNullOrWhiteSpace(sheet.Alignment) ||
            !string.IsNullOrWhiteSpace(sheet.HitDice) ||
            sheet.InitiativeBonus.HasValue ||
            sheet.PassivePerception.HasValue ||
            (sheet.SavingThrowProficiencies is { Count: > 0 }) ||
            (sheet.SkillProficiencies is { Count: > 0 }) ||
            (sheet.WeaponMasteries is { Count: > 0 }) ||
            !string.IsNullOrWhiteSpace(sheet.Languages) ||
            !string.IsNullOrWhiteSpace(sheet.Senses) ||
            !string.IsNullOrWhiteSpace(sheet.EquipmentNotes) ||
            !string.IsNullOrWhiteSpace(sheet.FeaturesAndTraits) ||
            !string.IsNullOrWhiteSpace(sheet.SpellsNotes) ||
            !string.IsNullOrWhiteSpace(sheet.BackstoryNotes);

        if (!hasAnyValue) return null;

        return JsonSerializer.Serialize(sheet, SerializerOptions);
    }

    /// <summary>
    /// Deserializa el JSON persistido de forma segura.
    /// </summary>
    public static CharacterSheetProfileDto? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<CharacterSheetProfileDto>(json, SerializerOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
