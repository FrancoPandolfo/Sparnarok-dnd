using Sparnarok.Api.Domain.Models;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.UnitTests;

public class LiveCombatConditionsManagerTests
{
    [Fact]
    public void SetCombatantConditions_UpdatesStateAndReflectsInProjections()
    {
        var manager = new LiveCombatManager();
        var partyId = Guid.NewGuid();
        var heroId = Guid.NewGuid();

        manager.InitializeCombat(
            partyId,
            "Test Party",
            [
                new LiveCombatant
                {
                    Id = heroId,
                    Name = "Valeros",
                    MaxHp = 30,
                    CurrentHp = 30,
                    ArmorClass = 16,
                    IsPlayerCharacter = true,
                    IsVisibleToPlayers = true
                }
            ]);

        var updated = manager.SetCombatantConditions(partyId, heroId, "  Poisoned,Concentrating,DS:1/0  ");
        Assert.True(updated);

        var dmProjection = manager.CreateDmProjection(partyId);
        var playerProjection = manager.CreatePlayerProjection(partyId);

        Assert.Equal("Poisoned,Concentrating,DS:1/0", dmProjection.Combatants.Single().Conditions);
        Assert.Equal("Poisoned,Concentrating,DS:1/0", playerProjection.Combatants.Single().Conditions);

        // Limpiar condiciones con espacios vacíos -> null
        Assert.True(manager.SetCombatantConditions(partyId, heroId, "   "));
        Assert.Null(manager.CreateDmProjection(partyId).Combatants.Single().Conditions);
    }

    [Fact]
    public void SetCombatantConditions_ReturnsFalseForUnknownPartyOrCombatant()
    {
        var manager = new LiveCombatManager();
        Assert.False(manager.SetCombatantConditions(Guid.NewGuid(), Guid.NewGuid(), "Prone"));
    }
}
