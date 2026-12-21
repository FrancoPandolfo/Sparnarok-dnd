using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Sparnarok.Api.Mcp.Prompts;

/// <summary>
/// Prompts MCP reutilizables que guían a los asistentes de IA en flujos comunes de Sparnarok
/// (importación de bestias, resumen de sesión hacia notas privadas y diseño de encuentros balanceados).
/// </summary>
[McpServerPromptType]
public sealed class SparnarokMcpPrompts
{
    [McpServerPrompt(Name = "import_monsters_from_text")]
    [Description("Guides the assistant to parse raw monster statblocks from text or PDF excerpts and import them cleanly into Sparnarok.")]
    public static string ImportMonstersFromText(
        [Description("Raw text containing one or more D&D 5e monster statblocks.")] string rawStatblocks,
        [Description("Whether to target the global catalog via bulk_upsert_creatures (Admin) or personal Bestiary via create_creature.")] bool publishToGlobalCatalog = false)
    {
        var targetTool = publishToGlobalCatalog
            ? "`bulk_upsert_creatures` (Admin global catalog)"
            : "`create_creature` (personal bestiary) followed by `add_creature_action` for each attack";

        return $"""
            Extract all D&D 5e monster statblocks from the text below and prepare them for Sparnarok Codex.
            1. Validate every field carefully: Size (Tiny/Small/Medium/Large/Huge/Gargantuan), Type (Humanoid/Dragon/Undead/Beast/Fiend/etc.), ChallengeRating (0-30), MaxHitPoints (>0), ArmorClassBase (>=1), and ability scores (1-30).
            2. Present a concise summary table of the parsed monsters first, highlighting any missing or inferred values.
            3. Use {targetTool} to persist them cleanly and report inserted/updated IDs and any validation errors.

            Raw statblocks:
            {rawStatblocks}
            """;
    }

    [McpServerPrompt(Name = "summarize_session_to_note")]
    [Description("Structures raw D&D session notes into clean Markdown and saves them to the user's private session notes in a Party.")]
    public static string SummarizeSessionToNote(
        [Description("Party name or GUID where the note should be saved.")] string partyReference,
        [Description("Rough session notes, transcript, or bullet points to summarize.")] string rawSessionNotes)
    {
        return $"""
            Convert the raw D&D session notes below into a well-structured private Markdown session note for Party '{partyReference}':
            1. Call `list_my_parties` first if '{partyReference}' is not already a GUID to resolve the exact `partyId`.
            2. Structure the Markdown with clear sections: `## Resumen`, `## NPCs y Lugares Clave`, `## Botín y Pistas`, and `## Pendientes para la Próxima Sesión`.
            3. Save the note using `create_session_note` (or `append_to_session_note` if the user asks to extend an existing note) and return the saved note title and ID.

            Raw session notes:
            {rawSessionNotes}
            """;
    }

    [McpServerPrompt(Name = "design_balanced_encounter")]
    [Description("Designs a D&D 2024 encounter for a Party, tests its balance with Monte Carlo simulation, and optionally saves it.")]
    public static string DesignBalancedEncounter(
        [Description("Party name or GUID.")] string partyReference,
        [Description("Theme or narrative setting (e.g. 'Undead crypt ambush', 'Forest bandits').")] string theme,
        [Description("Target difficulty (Low, Moderate, High, Deadly).")] string targetDifficulty = "Moderate")
    {
        return $"""
            Design a balanced D&D 5e (2024) encounter for Party '{partyReference}' with theme '{theme}' and target difficulty '{targetDifficulty}':
            1. Resolve the Party via `list_my_parties` and inspect available monsters with `search_creatures`.
            2. Propose an enemy roster matching the theme and target difficulty.
            3. Validate the matchup with `run_montecarlo_simulation` (1,000 iterations) and report Party Win Rate, average rounds, and survival rate.
            4. If balanced as requested, save the encounter with `create_encounter` linked to the Party and include the simulation summary in `difficultyNotes`.
            """;
    }
}
