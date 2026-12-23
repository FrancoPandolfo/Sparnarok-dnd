using System.Globalization;
using System.Text;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Mcp;

/// <summary>
/// Resultado de resolución determinista de nombres de criaturas (ES/EN, tolerante a tildes, orden de palabras y erratas leves).
/// </summary>
public sealed record CreatureResolutionResult(
    Creature? Match,
    bool IsAmbiguous,
    IReadOnlyList<string> Suggestions);

/// <summary>
/// Resolvedor determinista $O(N)$ para identificar criaturas del Bestiario a partir de GUID o nombres naturales
/// en español o inglés (ej. "Dragon adulto blanco" -> "Adult White Dragon", "araacokras" -> "Aarakocra").
/// </summary>
public static class CreatureNameResolver
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "el", "la", "los", "las", "un", "una", "unos", "unas", "de", "del", "the", "a", "an", "of"
    };

    private static readonly Dictionary<string, string> SpanishToEnglishTokenMap = new(StringComparer.OrdinalIgnoreCase)
    {
        // Edades y tamaños de dragones / criaturas
        ["dragon"] = "dragon",
        ["dragones"] = "dragon",
        ["adulto"] = "adult",
        ["adulta"] = "adult",
        ["adultos"] = "adult",
        ["joven"] = "young",
        ["jovenes"] = "young",
        ["antiguo"] = "ancient",
        ["antigua"] = "ancient",
        ["anciano"] = "ancient",
        ["anciana"] = "ancient",
        ["cria"] = "wyrmling",
        ["cachorro"] = "wyrmling",
        ["gigante"] = "giant",
        ["gigantes"] = "giant",
        ["enorme"] = "giant",
        ["terrible"] = "dire",
        ["huargo"] = "dire",

        // Colores y metales
        ["blanco"] = "white",
        ["blanca"] = "white",
        ["blancos"] = "white",
        ["negro"] = "black",
        ["negra"] = "black",
        ["negros"] = "black",
        ["rojo"] = "red",
        ["roja"] = "red",
        ["rojos"] = "red",
        ["azul"] = "blue",
        ["azules"] = "blue",
        ["verde"] = "green",
        ["verdes"] = "green",
        ["dorado"] = "gold",
        ["dorada"] = "gold",
        ["oro"] = "gold",
        ["plateado"] = "silver",
        ["plateada"] = "silver",
        ["plata"] = "silver",
        ["bronce"] = "bronze",
        ["cobre"] = "copper",
        ["laton"] = "brass",

        // Criaturas comunes
        ["esqueleto"] = "skeleton",
        ["esqueletos"] = "skeleton",
        ["zombi"] = "zombie",
        ["zombis"] = "zombie",
        ["lobo"] = "wolf",
        ["lobos"] = "wolf",
        ["arana"] = "spider",
        ["aranas"] = "spider",
        ["trol"] = "troll",
        ["troles"] = "troll",
        ["ogro"] = "ogre",
        ["ogros"] = "ogre",
        ["orco"] = "orc",
        ["orcos"] = "orc",
        ["trasgo"] = "goblin",
        ["trasgos"] = "goblin",
        ["vampiro"] = "vampire",
        ["vampiros"] = "vampire",
        ["espectro"] = "wraith",
        ["fantasma"] = "ghost",
        ["bandido"] = "bandit",
        ["bandidos"] = "bandit",
        ["guardia"] = "guard",
        ["guardias"] = "guard",
        ["caballero"] = "knight",
        ["mago"] = "mage",
        ["hechicero"] = "mage",
        ["asesino"] = "assassin",
        ["arquero"] = "archer",
        ["sacerdote"] = "priest",
        ["elemental"] = "elemental",
        ["fuego"] = "fire",
        ["agua"] = "water",
        ["tierra"] = "earth",
        ["aire"] = "air",
        ["hielo"] = "ice",
        ["sombra"] = "shadow",
        ["sombras"] = "shadow",
        ["jefe"] = "boss",
        ["capitan"] = "captain",
        ["rey"] = "king",
        ["reina"] = "queen",
        ["oso"] = "bear",
        ["buho"] = "owl",
        ["oso-buho"] = "owlbear",
        ["osobuho"] = "owlbear",
        ["mimico"] = "mimic",
        ["contemplador"] = "beholder",
        ["azotamentes"] = "mindflayer",
    };

    /// <summary>
    /// Resuelve una criatura por GUID o nombre natural contra el catálogo visible del usuario.
    /// </summary>
    public static CreatureResolutionResult Resolve(string? rawInput, IReadOnlyList<Creature> candidates)
    {
        if (string.IsNullOrWhiteSpace(rawInput) || candidates.Count == 0)
        {
            return new CreatureResolutionResult(null, false, Array.Empty<string>());
        }

        var trimmed = rawInput.Trim();

        // 1. Coincidencia exacta por GUID
        if (Guid.TryParse(trimmed, out var parsedId))
        {
            var byId = candidates.FirstOrDefault(c => c.Id == parsedId);
            return byId != null
                ? new CreatureResolutionResult(byId, false, Array.Empty<string>())
                : new CreatureResolutionResult(null, false, Array.Empty<string>());
        }

        var normalizedQuery = NormalizeText(trimmed);
        var queryTokens = TokenizeAndTranslate(normalizedQuery);
        if (queryTokens.Count == 0)
        {
            return new CreatureResolutionResult(null, false, Array.Empty<string>());
        }

        // 2. Coincidencia exacta de texto normalizado (case/diacritic-insensitive)
        var exactMatches = candidates
            .Where(c => NormalizeText(c.Name).Equals(normalizedQuery, StringComparison.Ordinal))
            .ToList();
        if (exactMatches.Count == 1)
        {
            return new CreatureResolutionResult(exactMatches[0], false, Array.Empty<string>());
        }

        // Precomputar tokens normalizados por candidato
        var indexed = candidates.Select(c => new
        {
            Creature = c,
            Normalized = NormalizeText(c.Name),
            Tokens = TokenizeAndTranslate(NormalizeText(c.Name))
        }).ToList();

        // 3. Coincidencia exacta de conjunto de tokens traducidos (independiente del orden, ej. "Dragon adulto blanco" == "Adult White Dragon")
        var querySet = new HashSet<string>(queryTokens, StringComparer.Ordinal);
        var exactTokenSetMatches = indexed
            .Where(x => x.Tokens.Count == querySet.Count && x.Tokens.All(t => querySet.Contains(t)))
            .Select(x => x.Creature)
            .ToList();
        if (exactTokenSetMatches.Count == 1)
        {
            return new CreatureResolutionResult(exactTokenSetMatches[0], false, Array.Empty<string>());
        }
        if (exactTokenSetMatches.Count > 1)
        {
            return new CreatureResolutionResult(null, true, exactTokenSetMatches.Take(5).Select(c => c.Name).ToList());
        }

        // 4. Coincidencia única por prefijo o contención de todos los tokens del query
        var subsetMatches = indexed
            .Where(x => queryTokens.All(qt => x.Tokens.Any(ct => ct.Equals(qt, StringComparison.Ordinal) || ct.StartsWith(qt, StringComparison.Ordinal))))
            .Select(x => x.Creature)
            .ToList();
        if (subsetMatches.Count == 1)
        {
            return new CreatureResolutionResult(subsetMatches[0], false, Array.Empty<string>());
        }

        // 5. Coincidencia difusa controlada por Damerau-Levenshtein + normalización fonética suave (ej. "araacokras" -> "Aarakocra")
        var scored = new List<(Creature Creature, int Distance, int TokenDiff)>();
        foreach (var item in indexed)
        {
            if (item.Tokens.Count == 0) continue;

            int totalDistance = 0;
            bool allMatched = true;

            foreach (var qt in queryTokens)
            {
                var qtPhonetic = ToPhoneticKey(qt);
                int bestTokenDist = int.MaxValue;
                foreach (var ct in item.Tokens)
                {
                    int rawDist = ComputeBoundedLevenshtein(qt, ct, maxAllowed: 2);
                    int phoneticDist = ComputeBoundedLevenshtein(qtPhonetic, ToPhoneticKey(ct), maxAllowed: 2);
                    int dist = Math.Min(rawDist, phoneticDist);
                    if (dist < bestTokenDist) bestTokenDist = dist;
                }

                int maxAllowedForToken = qt.Length >= 6 ? 2 : (qt.Length >= 4 ? 1 : 0);
                if (bestTokenDist > maxAllowedForToken)
                {
                    allMatched = false;
                    break;
                }

                totalDistance += bestTokenDist;
            }

            if (allMatched)
            {
                scored.Add((item.Creature, totalDistance, Math.Abs(item.Tokens.Count - queryTokens.Count)));
            }
        }

        if (scored.Count > 0)
        {
            var ordered = scored
                .OrderBy(s => s.Distance)
                .ThenBy(s => s.TokenDiff)
                .ThenBy(s => s.Creature.Name.Length)
                .ToList();

            var best = ordered[0];
            var tied = ordered
                .Where(s => s.Distance == best.Distance && s.TokenDiff == best.TokenDiff)
                .ToList();

            if (tied.Count == 1)
            {
                return new CreatureResolutionResult(best.Creature, false, Array.Empty<string>());
            }

            return new CreatureResolutionResult(null, true, tied.Take(5).Select(t => t.Creature.Name).ToList());
        }

        // 6. Sin coincidencia: rankear hasta 5 sugerencias más cercanas
        var suggestions = indexed
            .Select(x =>
            {
                int overlap = queryTokens.Count(qt =>
                    x.Tokens.Any(ct => ct.Equals(qt, StringComparison.Ordinal) || ComputeBoundedLevenshtein(qt, ct, 2) <= 2));
                int fullDist = ComputeBoundedLevenshtein(normalizedQuery, x.Normalized, maxAllowed: 12);
                return (x.Creature.Name, Overlap: overlap, FullDist: fullDist);
            })
            .Where(s => s.Overlap > 0 || s.FullDist <= 6)
            .OrderByDescending(s => s.Overlap)
            .ThenBy(s => s.FullDist)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .Select(s => s.Name)
            .ToList();

        return new CreatureResolutionResult(null, false, suggestions);
    }

    internal static string NormalizeText(string input)
    {
        var formD = input.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
            }
            else if (sb.Length > 0 && sb[^1] != ' ')
            {
                sb.Append(' ');
            }
        }
        return sb.ToString().Trim();
    }

    private static List<string> TokenizeAndTranslate(string normalized)
    {
        var result = new List<string>();
        foreach (var rawToken in normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (StopWords.Contains(rawToken)) continue;

            if (SpanishToEnglishTokenMap.TryGetValue(rawToken, out var translated))
            {
                result.Add(translated);
                continue;
            }

            // Stemming suave para plurales simples en ES/EN (ej. "araacokras" -> "araacokra", "goblins" -> "goblin")
            var stemmed = rawToken;
            if (stemmed.Length > 4 && stemmed.EndsWith('s') && !stemmed.EndsWith("ss", StringComparison.Ordinal))
            {
                stemmed = stemmed[..^1];
                if (SpanishToEnglishTokenMap.TryGetValue(stemmed, out var translatedStem))
                {
                    result.Add(translatedStem);
                    continue;
                }
            }

            result.Add(stemmed);
        }
        return result;
    }

    internal static string ToPhoneticKey(string token)
    {
        if (string.IsNullOrEmpty(token)) return string.Empty;
        var sb = new StringBuilder(token.Length);
        char prev = '\0';
        for (int i = 0; i < token.Length; i++)
        {
            char ch = token[i];
            if (ch == 'c')
            {
                char next = i + 1 < token.Length ? token[i + 1] : '\0';
                if (next is not ('e' or 'i' or 'y' or 'h'))
                {
                    ch = 'k';
                }
            }
            else if (ch == 'q' && i + 1 < token.Length && token[i + 1] == 'u')
            {
                ch = 'k';
                i++;
            }

            if (ch == prev) continue; // colapsa letras repetidas (ej. "aa" -> "a", "rr" -> "r")
            sb.Append(ch);
            prev = ch;
        }
        return sb.ToString();
    }

    internal static int ComputeBoundedLevenshtein(string a, string b, int maxAllowed)
    {
        if (Math.Abs(a.Length - b.Length) > maxAllowed) return maxAllowed + 1;
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;

        var prevPrev = new int[b.Length + 1];
        var prev = new int[b.Length + 1];
        var curr = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;

        for (int i = 1; i <= a.Length; i++)
        {
            curr[0] = i;
            int rowMin = curr[0];
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int val = Math.Min(
                    Math.Min(curr[j - 1] + 1, prev[j] + 1),
                    prev[j - 1] + cost);

                // Transposición adyacente (Damerau-Levenshtein, ej. "ra" <-> "ar")
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    val = Math.Min(val, prevPrev[j - 2] + 1);
                }

                curr[j] = val;
                if (val < rowMin) rowMin = val;
            }
            if (rowMin > maxAllowed) return maxAllowed + 1;
            var tmp = prevPrev;
            prevPrev = prev;
            prev = curr;
            curr = tmp;
        }

        return prev[b.Length];
    }
}
