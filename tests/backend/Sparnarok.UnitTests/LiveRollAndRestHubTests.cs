using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Services;
using Sparnarok.Api.Domain.Models;
using Sparnarok.Api.Infrastructure.Hubs;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.UnitTests;

public class LiveRollAndRestHubTests
{
    private static (LiveCombatHub Hub, LiveCombatManager Manager, IClientProxy GroupProxy, Dictionary<object, object?> Items) CreateHub(
        Guid userId,
        string role,
        LiveCombatManager? sharedManager = null)
    {
        var manager = sharedManager ?? new LiveCombatManager();
        var hub = new LiveCombatHub(manager);

        var items = new Dictionary<object, object?> { ["Role"] = role };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Name, "TestUser"),
        }, "TestAuth"));

        var context = Substitute.For<HubCallerContext>();
        context.User.Returns(principal);
        context.ConnectionId.Returns($"conn-{userId:N}");
        context.Items.Returns(items);

        var groupProxy = Substitute.For<IClientProxy>();
        var callerProxy = Substitute.For<ISingleClientProxy>();
        var clients = Substitute.For<IHubCallerClients>();
        clients.Group(Arg.Any<string>()).Returns(groupProxy);
        clients.Caller.Returns(callerProxy);

        hub.Context = context;
        hub.Clients = clients;
        return (hub, manager, groupProxy, items);
    }

    [Fact]
    public void SafeDiceRoller_SupportsNormalAdvantageDisadvantageAndRejectsInvalidFormulas()
    {
        var seq = new Queue<int>(new[] { 4, 20 });
        SafeDiceRoller.TryRoll("1d20+5", "Advantage", out var adv, _ => seq.Dequeue()).Should().BeTrue();
        adv!.Rolls.Should().Equal(4, 20);
        adv.Total.Should().Be(25);
        adv.IsCriticalSuccess.Should().BeTrue();
        adv.IsCriticalFailure.Should().BeFalse();

        var seq2 = new Queue<int>(new[] { 15, 1 });
        SafeDiceRoller.TryRoll("1d20-1", "Disadvantage", out var dis, _ => seq2.Dequeue()).Should().BeTrue();
        dis!.Total.Should().Be(0);
        dis.IsCriticalFailure.Should().BeTrue();

        // Bounds & DoS rejection
        SafeDiceRoller.TryRoll("99d20", "Normal", out _).Should().BeFalse();
        SafeDiceRoller.TryRoll("1d1000", "Normal", out _).Should().BeFalse();
        SafeDiceRoller.TryRoll("1d20+500", "Normal", out _).Should().BeFalse();
        SafeDiceRoller.TryRoll("drop table", "Normal", out _).Should().BeFalse();
    }

    [Fact]
    public async Task BroadcastCharacterRoll_EmitsRollToParty_AndEnforcesValidationAndRateLimit()
    {
        var userId = Guid.NewGuid();
        var partyId = Guid.NewGuid();
        var (hub, _, groupProxy, _) = CreateHub(userId, "Player");

        await hub.BroadcastCharacterRoll(partyId.ToString(), new BroadcastCharacterRollRequest(
            CharacterName: "Thalion",
            Label: "Espada Larga",
            Formula: "1d20+7",
            RollType: "Attack",
            AdvantageMode: "Normal"));

        await groupProxy.Received(1).SendCoreAsync(
            "ReceiveCombatRoll",
            Arg.Is<object?[]>(args =>
                args.Length == 1 &&
                args[0] is CombatRollBroadcastDto &&
                ((CombatRollBroadcastDto)args[0]!).CharacterName == "Thalion" &&
                ((CombatRollBroadcastDto)args[0]!).Formula == "1d20+7"),
            Arg.Any<CancellationToken>());

        // Invalid formula -> HubException BAD_REQUEST
        var invalidAct = () => hub.BroadcastCharacterRoll(partyId.ToString(), new BroadcastCharacterRollRequest(
            "Thalion", "Invalid", "99d999"));
        await invalidAct.Should().ThrowAsync<HubException>().WithMessage("*BAD_REQUEST*");

        // Rate limit: 1 valid + 1 invalid attempt + 13 more = 15 attempts in 5s; 16th throws RATE_LIMITED
        for (int i = 0; i < 13; i++)
        {
            await hub.BroadcastCharacterRoll(partyId.ToString(), new BroadcastCharacterRollRequest("Thalion", "Check", "1d20"));
        }

        var rateLimitedAct = () => hub.BroadcastCharacterRoll(partyId.ToString(), new BroadcastCharacterRollRequest("Thalion", "Spam", "1d20"));
        await rateLimitedAct.Should().ThrowAsync<HubException>().WithMessage("*RATE_LIMITED*");
    }

    [Fact]
    public async Task ExecutePartyRest_DmLongRestRestoresPcHpAndClearsConditions_AndPlayerCannotExecuteLongRest()
    {
        var dmId = Guid.NewGuid();
        var playerId = Guid.NewGuid();
        var otherPlayerId = Guid.NewGuid();
        var partyId = Guid.NewGuid();

        var (dmHub, manager, dmGroupProxy, _) = CreateHub(dmId, "DungeonMaster");
        var pcId = Guid.NewGuid();
        var otherPcId = Guid.NewGuid();
        var monsterId = Guid.NewGuid();

        manager.InitializeCombat(partyId, "Test Party", new[]
        {
            new LiveCombatant(pcId, "Thalion", 44, 18, true, true, playerId) { CurrentHp = 12, Conditions = "Poisoned" },
            new LiveCombatant(otherPcId, "Lyra", 30, 14, true, true, otherPlayerId) { CurrentHp = 10, Conditions = "Prone" },
            new LiveCombatant(monsterId, "Goblin", 15, 13, false, false, null) { CurrentHp = 5, Conditions = "Blinded" },
        });

        var (playerHub, _, _, _) = CreateHub(playerId, "Player", manager);

        // Player cannot execute Long Rest -> FORBIDDEN
        var playerLongAct = () => playerHub.ExecutePartyRest(partyId.ToString(), new ExecutePartyRestRequest("Long"));
        await playerLongAct.Should().ThrowAsync<HubException>().WithMessage("*FORBIDDEN*");

        // Player cannot heal another player's PC on Short Rest -> FORBIDDEN
        var playerShortOtherAct = () => playerHub.ExecutePartyRest(partyId.ToString(), new ExecutePartyRestRequest(
            "Short",
            new Dictionary<Guid, int> { [otherPcId] = 10 }));
        await playerShortOtherAct.Should().ThrowAsync<HubException>().WithMessage("*FORBIDDEN*");

        // Player CAN heal their own PC on Short Rest
        await playerHub.ExecutePartyRest(partyId.ToString(), new ExecutePartyRestRequest(
            "Short",
            new Dictionary<Guid, int> { [pcId] = 10 }));
        manager.GetState(partyId)!.Combatants.First(c => c.Id == pcId).CurrentHp.Should().Be(22);

        // DM Long Rest restores ALL PCs to MaxHp, clears their conditions, leaves monsters untouched
        await dmHub.ExecutePartyRest(partyId.ToString(), new ExecutePartyRestRequest("Long"));

        var state = manager.GetState(partyId)!;
        state.Combatants.First(c => c.Id == pcId).CurrentHp.Should().Be(44);
        state.Combatants.First(c => c.Id == pcId).Conditions.Should().BeNull();
        state.Combatants.First(c => c.Id == otherPcId).CurrentHp.Should().Be(30);
        state.Combatants.First(c => c.Id == otherPcId).Conditions.Should().BeNull();
        state.Combatants.First(c => c.Id == monsterId).CurrentHp.Should().Be(5);
        state.Combatants.First(c => c.Id == monsterId).Conditions.Should().Be("Blinded");

        await dmGroupProxy.Received(1).SendCoreAsync(
            "PartyRestExecuted",
            Arg.Is<object?[]>(args =>
                args.Length == 1 &&
                args[0] is PartyRestExecutedDto &&
                ((PartyRestExecutedDto)args[0]!).RestType == "Long" &&
                ((PartyRestExecutedDto)args[0]!).ClockMinutesAdvanced == 480 &&
                ((PartyRestExecutedDto)args[0]!).ResetSpellSlots),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateOwnCharacterHp_AllowsOwnerPcAndDeniesMonsterOrOtherPc()
    {
        var playerId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var partyId = Guid.NewGuid();
        var (hub, manager, _, _) = CreateHub(playerId, "Player");

        var myPcId = Guid.NewGuid();
        var otherPcId = Guid.NewGuid();
        var monsterId = Guid.NewGuid();

        manager.InitializeCombat(partyId, "Party", new[]
        {
            new LiveCombatant(myPcId, "Thalion", 44, 18, true, true, playerId) { CurrentHp = 30 },
            new LiveCombatant(otherPcId, "Lyra", 30, 14, true, true, otherId) { CurrentHp = 20 },
            new LiveCombatant(monsterId, "Orc", 15, 13, false, true, null) { CurrentHp = 15 },
        });

        await hub.UpdateOwnCharacterHp(partyId.ToString(), myPcId, -5);
        manager.GetState(partyId)!.Combatants.First(c => c.Id == myPcId).CurrentHp.Should().Be(25);

        var otherAct = () => hub.UpdateOwnCharacterHp(partyId.ToString(), otherPcId, -5);
        await otherAct.Should().ThrowAsync<HubException>().WithMessage("*FORBIDDEN*");

        var monsterAct = () => hub.UpdateOwnCharacterHp(partyId.ToString(), monsterId, -5);
        await monsterAct.Should().ThrowAsync<HubException>().WithMessage("*FORBIDDEN*");
    }
}
