using System.Text.RegularExpressions;
using Sparnarok.Api.Domain.Services.Rng;

namespace Sparnarok.Api.Domain.Services.Dice;

/// <summary>
/// Implementación de <see cref="IDiceRoller"/> que parsea fórmulas algebraicas de dados estándar y compuestas de D&amp;D
/// (ej. "1d8", "2d6 + 3", "2d6+1d4+2", "1d6-1", "1") y calcula el resultado total e individual utilizando un <see cref="IRandomProvider"/>.
/// </summary>
public partial class DiceRoller : IDiceRoller
{
    /// <summary>Límite máximo acumulado de dados por fórmula para prevenir consumo excesivo de CPU/memoria.</summary>
    public const int MaxTotalDiceCount = 100;

    /// <summary>Límite máximo de caras permitidas para un dado individual.</summary>
    public const int MaxDiceSides = 1000;

    private readonly IRandomProvider _random;

    // Captura términos separados por '+' o '-' permitiendo espacios internos (ej. "2d6 + 1d4 - 2")
    [GeneratedRegex(@"^\s*(?<first>[+-]?\s*(?:\d*d\d+|\d+))(?<rest>(?:\s*[+-]\s*(?:\d*d\d+|\d+))*)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FullFormulaRegex();

    [GeneratedRegex(@"(?<sign>[+-]?)\s*(?:(?<count>\d*)d(?<sides>\d+)|(?<flat>\d+))", RegexOptions.IgnoreCase)]
    private static partial Regex TermRegex();

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="DiceRoller"/> con el proveedor aleatorio inyectado.
    /// </summary>
    /// <param name="random">Proveedor de números aleatorios (producción o determinista para tests).</param>
    public DiceRoller(IRandomProvider random)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    /// <summary>
    /// Valida de forma determinista si una fórmula de dados D&amp;D cumple con la sintaxis y límites seguros
    /// (<see cref="MaxTotalDiceCount"/> y <see cref="MaxDiceSides"/>) sin ejecutar tiradas aleatorias.
    /// </summary>
    public static bool IsValidFormula(string? formula)
    {
        if (string.IsNullOrWhiteSpace(formula))
            return false;

        var trimmed = formula.Trim();
        if (!FullFormulaRegex().IsMatch(trimmed))
            return false;

        var matches = TermRegex().Matches(trimmed);
        if (matches.Count == 0)
            return false;

        int totalDice = 0;
        foreach (Match term in matches)
        {
            if (term.Groups["sides"].Success)
            {
                if (!int.TryParse(term.Groups["sides"].Value, out var sides) || sides < 1 || sides > MaxDiceSides)
                    return false;

                var countRaw = term.Groups["count"].Value;
                int count = 1;
                if (!string.IsNullOrEmpty(countRaw))
                {
                    if (!int.TryParse(countRaw, out count) || count < 1 || count > MaxTotalDiceCount)
                        return false;
                }

                totalDice += count;
                if (totalDice > MaxTotalDiceCount)
                    return false;
            }
            else if (term.Groups["flat"].Success)
            {
                if (!int.TryParse(term.Groups["flat"].Value, out _))
                    return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public DiceRollResult Roll(string formula, int additionalModifier = 0, bool isCritical = false)
    {
        if (string.IsNullOrWhiteSpace(formula))
            throw new ArgumentException("La fórmula de dados no puede estar vacía.", nameof(formula));

        var trimmed = formula.Trim();
        if (!FullFormulaRegex().IsMatch(trimmed))
            throw new FormatException($"La fórmula de dados '{formula}' no tiene un formato válido de D&D (ej. '1d8', '2d6 + 2', '2d6+1d4', '1').");

        var matches = TermRegex().Matches(trimmed);
        if (matches.Count == 0)
            throw new FormatException($"La fórmula de dados '{formula}' no contiene términos evaluables.");

        var diceTerms = new List<(int Sign, int Count, int Sides)>();
        int formulaMod = 0;
        int totalDiceRequested = 0;

        foreach (Match term in matches)
        {
            var sign = term.Groups["sign"].Value == "-" ? -1 : 1;

            if (term.Groups["sides"].Success)
            {
                if (!int.TryParse(term.Groups["sides"].Value, out var sides) || sides < 1 || sides > MaxDiceSides)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(formula),
                        $"Las caras de los dados en '{formula}' deben estar entre 1 y {MaxDiceSides}.");
                }

                var countRaw = term.Groups["count"].Value;
                int count = 1;
                if (!string.IsNullOrEmpty(countRaw))
                {
                    if (!int.TryParse(countRaw, out count) || count < 1 || count > MaxTotalDiceCount)
                    {
                        throw new ArgumentOutOfRangeException(
                            nameof(formula),
                            $"La cantidad de dados en '{formula}' debe estar entre 1 y {MaxTotalDiceCount}.");
                    }
                }

                totalDiceRequested += count;
                if (totalDiceRequested > MaxTotalDiceCount)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(formula),
                        $"La fórmula '{formula}' excede el límite máximo de {MaxTotalDiceCount} dados.");
                }

                diceTerms.Add((sign, count, sides));
            }
            else if (term.Groups["flat"].Success)
            {
                if (!int.TryParse(term.Groups["flat"].Value, out var flatValue))
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(formula),
                        $"El modificador numérico en '{formula}' excede el rango permitido.");
                }

                formulaMod = checked(formulaMod + (sign * flatValue));
            }
        }

        // Si es un impacto crítico (Natural 20), en D&D 5e (2024) se duplican todos los dados de daño
        var individualRolls = new List<int>(isCritical ? totalDiceRequested * 2 : totalDiceRequested);
        int diceSum = 0;

        foreach (var (sign, count, sides) in diceTerms)
        {
            var actualDiceCount = isCritical ? count * 2 : count;
            for (int i = 0; i < actualDiceCount; i++)
            {
                var roll = _random.RollDie(sides);
                var signedRoll = sign * roll;
                individualRolls.Add(signedRoll);
                diceSum += signedRoll;
            }
        }

        var totalModifier = formulaMod + additionalModifier;
        // El daño total mínimo en D&D es 0
        var total = Math.Max(0, diceSum + totalModifier);

        return new DiceRollResult(
            Total: total,
            DiceTotal: diceSum,
            IndividualRolls: individualRolls.AsReadOnly(),
            Modifier: totalModifier,
            IsCritical: isCritical);
    }

    /// <summary>
    /// Determina si una fórmula de dados ya incluye explícitamente un término modificador plano (ej. "+2", "-1", "+ 4").
    /// </summary>
    public static bool HasExplicitFlatModifier(string? formula)
    {
        if (string.IsNullOrWhiteSpace(formula))
            return false;

        var trimmed = formula.Trim();
        if (!FullFormulaRegex().IsMatch(trimmed))
            return false;

        foreach (Match term in TermRegex().Matches(trimmed))
        {
            if (term.Groups["flat"].Success && !string.IsNullOrEmpty(term.Groups["sign"].Value))
            {
                return true;
            }
        }

        return false;
    }
}
