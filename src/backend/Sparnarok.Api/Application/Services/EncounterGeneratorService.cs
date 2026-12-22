using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;

namespace Sparnarok.Api.Application.Services;

/// <summary>
/// Resultado de generación determinista/balanceada de un encuentro según presupuesto de XP D&amp;D 5e (2024).
/// </summary>
public sealed record EncounterGenerationOutput(
    IReadOnlyList<Creature> Monsters,
    int TotalXp,
    int TargetBudgetXp,
    double AveragePartyLevel,
    string NormalizedDifficulty
);

/// <summary>
/// Servicio puro de generación de encuentros balanceados según las tablas de XP del DMG D&amp;D 5e (2024).
/// </summary>
public static class EncounterGeneratorService
{
    private static readonly IReadOnlyDictionary<double, int> CrToXp = new Dictionary<double, int>
    {
        [0] = 10,
        [0.125] = 25,
        [0.25] = 50,
        [0.5] = 100,
        [1] = 200,
        [2] = 450,
        [3] = 700,
        [4] = 1100,
        [5] = 1800,
        [6] = 2300,
        [7] = 2900,
        [8] = 3900,
        [9] = 5000,
        [10] = 5900,
        [11] = 7200,
        [12] = 8400,
        [13] = 10000,
        [14] = 11500,
        [15] = 13000,
        [16] = 15000,
        [17] = 18000,
        [18] = 20000,
        [19] = 22000,
        [20] = 25000,
        [21] = 33000,
        [22] = 41000,
        [23] = 50000,
        [24] = 62000,
        [25] = 75000,
        [26] = 90000,
        [27] = 105000,
        [28] = 120000,
        [29] = 135000,
        [30] = 155000,
    };

    // Presupuesto XP por nivel de personaje [Low, Moderate, High] (DMG 2024)
    private static readonly IReadOnlyDictionary<int, (int Low, int Moderate, int High)> LevelXpBudgets =
        new Dictionary<int, (int, int, int)>
        {
            [1] = (50, 75, 100),
            [2] = (100, 150, 200),
            [3] = (150, 225, 400),
            [4] = (250, 375, 500),
            [5] = (500, 750, 1100),
            [6] = (600, 1000, 1400),
            [7] = (750, 1300, 1700),
            [8] = (1000, 1700, 2100),
            [9] = (1300, 2000, 2600),
            [10] = (1600, 2300, 3100),
            [11] = (1900, 2900, 4100),
            [12] = (2200, 3700, 4700),
            [13] = (2600, 4200, 5400),
            [14] = (2900, 4900, 6200),
            [15] = (3300, 5400, 7800),
            [16] = (3800, 6100, 9800),
            [17] = (4500, 7200, 11700),
            [18] = (5000, 8700, 14200),
            [19] = (5500, 10700, 17200),
            [20] = (6400, 13200, 22000),
        };

    public static int GetXpForChallengeRating(double cr)
    {
        if (CrToXp.TryGetValue(cr, out var exact)) return exact;
        if (cr <= 0) return 10;
        var rounded = Math.Clamp((int)Math.Round(cr), 1, 30);
        return CrToXp.TryGetValue(rounded, out var approx) ? approx : 200;
    }

    public static EncounterGenerationOutput Generate(
        IReadOnlyList<int> heroLevels,
        IEnumerable<Creature> catalog,
        string difficulty,
        CreatureType? creatureType = null,
        double? minChallengeRating = null,
        double? maxChallengeRating = null,
        int maxMonsters = 6,
        int? seed = null)
    {
        var clampedLevels = heroLevels
            .Select(lvl => Math.Clamp(lvl, 1, 20))
            .ToList();

        var avgLevel = clampedLevels.Count > 0 ? Math.Round(clampedLevels.Average(), 2) : 1.0;

        int lowBudget = 0, moderateBudget = 0, highBudget = 0;
        foreach (var lvl in clampedLevels)
        {
            var (low, mod, high) = LevelXpBudgets[lvl];
            lowBudget += low;
            moderateBudget += mod;
            highBudget += high;
        }

        var normalizedDiff = (difficulty ?? "Moderate").Trim();
        int targetBudgetXp;
        if (normalizedDiff.Equals("Low", StringComparison.OrdinalIgnoreCase))
        {
            normalizedDiff = "Low";
            targetBudgetXp = lowBudget;
        }
        else if (normalizedDiff.Equals("High", StringComparison.OrdinalIgnoreCase))
        {
            normalizedDiff = "High";
            targetBudgetXp = highBudget;
        }
        else if (normalizedDiff.Equals("Deadly", StringComparison.OrdinalIgnoreCase))
        {
            normalizedDiff = "Deadly";
            targetBudgetXp = (int)Math.Round(highBudget * 1.4);
        }
        else
        {
            normalizedDiff = "Moderate";
            targetBudgetXp = moderateBudget;
        }

        var filtered = catalog
            .Where(c => !c.IsPlayerCharacter)
            .Where(c => !creatureType.HasValue || c.Type == creatureType.Value)
            .Where(c => !minChallengeRating.HasValue || c.ChallengeRating >= minChallengeRating.Value)
            .Where(c => !maxChallengeRating.HasValue || c.ChallengeRating <= maxChallengeRating.Value)
            .Select(c => (Creature: c, Xp: GetXpForChallengeRating(c.ChallengeRating)))
            .OrderBy(item => item.Xp)
            .ThenBy(item => item.Creature.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (filtered.Count == 0)
        {
            return new EncounterGenerationOutput(Array.Empty<Creature>(), 0, targetBudgetXp, avgLevel, normalizedDiff);
        }

        var cappedMaxMonsters = Math.Clamp(maxMonsters, 1, 12);
        var maxXpCap = (int)Math.Round(targetBudgetXp * 1.25);
        var rng = seed.HasValue ? new Random(seed.Value) : Random.Shared;

        var selected = new List<Creature>(cappedMaxMonsters);
        var totalXp = 0;

        for (var slot = 0; slot < cappedMaxMonsters; slot++)
        {
            var remaining = maxXpCap - totalXp;
            var fitting = filtered.Where(item => item.Xp <= remaining).ToList();

            if (fitting.Count == 0)
            {
                if (selected.Count == 0)
                {
                    selected.Add(filtered[0].Creature);
                    totalXp += filtered[0].Xp;
                }
                break;
            }

            var pickIdx = rng.Next(0, fitting.Count);
            var chosen = fitting[pickIdx];
            selected.Add(chosen.Creature);
            totalXp += chosen.Xp;

            if (totalXp >= targetBudgetXp * 0.85)
            {
                break;
            }
        }

        return new EncounterGenerationOutput(selected, totalXp, targetBudgetXp, avgLevel, normalizedDiff);
    }
}
