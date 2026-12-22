using System.Text.RegularExpressions;

namespace Sparnarok.Api.Application.Services;

/// <summary>
/// Resultado determinista o aleatorio de una tirada de dados validada en servidor.
/// </summary>
public sealed record SafeDiceRollResult(
    string NormalizedFormula,
    string AdvantageMode,
    IReadOnlyList<int> Rolls,
    int Modifier,
    int Total,
    bool IsCriticalSuccess,
    bool IsCriticalFailure
);

/// <summary>
/// Evaluador seguro de fórmulas de dados (<c>XdY±Z</c>) con límites estrictos anti-DoS y soporte de Ventaja/Desventaja.
/// </summary>
public static class SafeDiceRoller
{
    public const int MaxDiceCount = 20;
    public const int MinDieSides = 2;
    public const int MaxDieSides = 100;
    public const int MaxAbsModifier = 100;

    private static readonly Regex FormulaRegex = new(
        @"^\s*(\d{1,2})\s*[dD]\s*(\d{1,3})\s*(?:([+-])\s*(\d{1,3}))?\s*$",
        RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(50));

    public static bool TryRoll(
        string? rawFormula,
        string? advantageMode,
        out SafeDiceRollResult? result,
        Func<int, int>? rollSingleDie = null)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(rawFormula) || rawFormula.Length > 32)
        {
            return false;
        }

        Match match;
        try
        {
            match = FormulaRegex.Match(rawFormula);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }

        if (!match.Success)
        {
            return false;
        }

        var count = int.Parse(match.Groups[1].Value);
        var sides = int.Parse(match.Groups[2].Value);
        var modifier = 0;
        if (match.Groups[3].Success && match.Groups[4].Success)
        {
            var sign = match.Groups[3].Value == "-" ? -1 : 1;
            modifier = sign * int.Parse(match.Groups[4].Value);
        }

        if (count < 1 || count > MaxDiceCount || sides < MinDieSides || sides > MaxDieSides || Math.Abs(modifier) > MaxAbsModifier)
        {
            return false;
        }

        var normalizedMode = "Normal";
        if (string.Equals(advantageMode?.Trim(), "Advantage", StringComparison.OrdinalIgnoreCase))
        {
            normalizedMode = "Advantage";
        }
        else if (string.Equals(advantageMode?.Trim(), "Disadvantage", StringComparison.OrdinalIgnoreCase))
        {
            normalizedMode = "Disadvantage";
        }

        var roller = rollSingleDie ?? (s => Random.Shared.Next(1, s + 1));
        var rolls = new List<int>(count + 1);
        int diceSum;
        bool isCritSuccess = false;
        bool isCritFail = false;

        if (count == 1 && sides == 20 && normalizedMode != "Normal")
        {
            var r1 = Math.Clamp(roller(20), 1, 20);
            var r2 = Math.Clamp(roller(20), 1, 20);
            rolls.Add(r1);
            rolls.Add(r2);
            diceSum = normalizedMode == "Advantage" ? Math.Max(r1, r2) : Math.Min(r1, r2);
            isCritSuccess = diceSum == 20;
            isCritFail = diceSum == 1;
        }
        else
        {
            diceSum = 0;
            for (var i = 0; i < count; i++)
            {
                var r = Math.Clamp(roller(sides), 1, sides);
                rolls.Add(r);
                diceSum += r;
            }

            if (count == 1 && sides == 20)
            {
                isCritSuccess = diceSum == 20;
                isCritFail = diceSum == 1;
            }
        }

        var modSuffix = modifier == 0 ? string.Empty : (modifier > 0 ? $"+{modifier}" : modifier.ToString());
        var normalizedFormula = $"{count}d{sides}{modSuffix}";

        result = new SafeDiceRollResult(
            normalizedFormula,
            normalizedMode,
            rolls,
            modifier,
            diceSum + modifier,
            isCritSuccess,
            isCritFail);
        return true;
    }
}
