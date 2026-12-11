using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.Services.Rng;

namespace Sparnarok.Api.Domain.Services.Combat;

/// <summary>
/// Administrador de la Cola Global de Iniciativa para encuentros grupales (Party vs. Encounter).
/// Resuelve la tirada de iniciativa (1d20 + Modificador de Destreza) para todas las criaturas
/// y las ordena de mayor a menor con desempates canónicos de D&amp;D 5e.
/// </summary>
public static class InitiativeQueue
{
    /// <summary>
    /// Tira iniciativa para todos los combatientes proporcionados y los ordena en la cola de turnos.
    /// </summary>
    /// <param name="fighters">Colección de combatientes participantes.</param>
    /// <param name="random">Proveedor de números pseudoaleatorios para la tirada de d20 y desempates.</param>
    /// <returns>Lista ordenada de combatientes según su orden de turno descendente.</returns>
    public static List<CombatFighter> RollAndOrder(IReadOnlyList<CombatFighter> fighters, IRandomProvider random)
    {
        ArgumentNullException.ThrowIfNull(fighters);
        ArgumentNullException.ThrowIfNull(random);

        foreach (var fighter in fighters)
        {
            var dexMod = fighter.Creature.AbilityScores.GetModifier(AbilityScoreType.Dexterity);
            var d20 = random.RollD20();
            fighter.Initiative = d20 + dexMod;
        }

        return Order(fighters, random);
    }

    /// <summary>
    /// Ordena combatientes que ya poseen iniciativa asignada de mayor a menor,
    /// aplicando desempate por Modificador de Destreza y aleatoriedad (Fisher-Yates por grupo empatado)
    /// para garantizar orden estricto y transitivo sin violar contratos de <see cref="IComparer{T}"/>.
    /// </summary>
    /// <param name="fighters">Combatientes con iniciativa asignada.</param>
    /// <param name="random">Proveedor de números aleatorios para desempates finales.</param>
    /// <returns>Lista ordenada de mayor a menor iniciativa.</returns>
    public static List<CombatFighter> Order(IReadOnlyList<CombatFighter> fighters, IRandomProvider? random = null)
    {
        ArgumentNullException.ThrowIfNull(fighters);

        if (fighters.Count <= 1)
        {
            return new List<CombatFighter>(fighters);
        }

        // 1. Orden determinista y estrictamente transitivo por Iniciativa descendente y Modificador de Destreza descendente
        var ordered = new List<CombatFighter>(fighters);
        ordered.Sort((a, b) =>
        {
            int initComparison = b.Initiative.CompareTo(a.Initiative);
            if (initComparison != 0) return initComparison;

            int aDex = a.Creature.AbilityScores.GetModifier(AbilityScoreType.Dexterity);
            int bDex = b.Creature.AbilityScores.GetModifier(AbilityScoreType.Dexterity);
            int dexComparison = bDex.CompareTo(aDex);
            if (dexComparison != 0) return dexComparison;

            return a.InstanceId.CompareTo(b.InstanceId);
        });

        if (random == null)
        {
            return ordered;
        }

        // 2. Desempate aleatorio sin sesgo (Fisher-Yates) únicamente dentro de subgrupos que empatan en Iniciativa y Destreza
        int groupStart = 0;
        while (groupStart < ordered.Count)
        {
            int groupInit = ordered[groupStart].Initiative;
            int groupDex = ordered[groupStart].Creature.AbilityScores.GetModifier(AbilityScoreType.Dexterity);

            int groupEnd = groupStart + 1;
            while (groupEnd < ordered.Count &&
                   ordered[groupEnd].Initiative == groupInit &&
                   ordered[groupEnd].Creature.AbilityScores.GetModifier(AbilityScoreType.Dexterity) == groupDex)
            {
                groupEnd++;
            }

            int groupSize = groupEnd - groupStart;
            if (groupSize > 1)
            {
                for (int i = groupEnd - 1; i > groupStart; i--)
                {
                    int swapIndex = random.Next(groupStart, i + 1);
                    if (swapIndex != i)
                    {
                        (ordered[i], ordered[swapIndex]) = (ordered[swapIndex], ordered[i]);
                    }
                }
            }

            groupStart = groupEnd;
        }

        return ordered;
    }
}
