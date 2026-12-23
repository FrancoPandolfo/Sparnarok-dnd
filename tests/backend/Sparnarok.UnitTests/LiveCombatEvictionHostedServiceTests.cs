using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Models;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.UnitTests;

public class LiveCombatEvictionHostedServiceTests
{
    [Fact]
    public void RunEvictionCycle_CallsManagerAndReturnsEvictedCount()
    {
        var manager = new StubLiveCombatManager(() => 3);
        var service = new LiveCombatEvictionHostedService(
            manager,
            NullLogger<LiveCombatEvictionHostedService>.Instance);

        var evicted = service.RunEvictionCycle();

        evicted.Should().Be(3);
        manager.EvictionCalls.Should().Be(1);
    }

    [Fact]
    public void RunEvictionCycle_WhenManagerThrows_CatchesAndReturnsZero()
    {
        var manager = new StubLiveCombatManager(() => throw new InvalidOperationException("boom"));
        var service = new LiveCombatEvictionHostedService(
            manager,
            NullLogger<LiveCombatEvictionHostedService>.Instance);

        var evicted = service.RunEvictionCycle();

        evicted.Should().Be(0);
        manager.EvictionCalls.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_TriggersEvictionOnTickAndStopsCleanlyOnCancel()
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var manager = new StubLiveCombatManager(() =>
        {
            tcs.TrySetResult(true);
            return 1;
        });

        using var service = new LiveCombatEvictionHostedService(
            manager,
            NullLogger<LiveCombatEvictionHostedService>.Instance,
            TimeSpan.FromMilliseconds(20));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await service.StartAsync(cts.Token);

        var invoked = await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(3), cts.Token)) == tcs.Task;
        await service.StopAsync(CancellationToken.None);

        invoked.Should().BeTrue();
        manager.EvictionCalls.Should().BeGreaterThanOrEqualTo(1);
    }

    private sealed class StubLiveCombatManager : ILiveCombatManager
    {
        private readonly Func<int> _onEvict;

        public StubLiveCombatManager(Func<int> onEvict)
        {
            _onEvict = onEvict;
        }

        public int EvictionCalls { get; private set; }

        public int EvictExpiredEndedSessions()
        {
            EvictionCalls++;
            return _onEvict();
        }

        public LiveCombatState GetOrCreateState(Guid partyId, string partyName = "") => throw new NotImplementedException();
        public LiveCombatState? GetState(Guid partyId) => throw new NotImplementedException();
        public LiveCombatState InitializeCombat(Guid partyId, string partyName, IEnumerable<LiveCombatant> combatants) => throw new NotImplementedException();
        public bool SetInitiative(Guid partyId, Guid combatantId, decimal? initiative) => throw new NotImplementedException();
        public bool ReorderCombatant(Guid partyId, Guid combatantId, int newIndex) => throw new NotImplementedException();
        public LiveCombatant AddCombatant(Guid partyId, LiveCombatant combatant) => throw new NotImplementedException();
        public bool UpsertPlayerCombatant(Guid partyId, Guid? callerUserId, bool callerIsDm, LiveCombatant incomingCombatant) => throw new NotImplementedException();
        public LiveCombatant ForceAddPartyMember(Guid partyId, Guid? assignedUserId, string name, int maxHp, int armorClass, int? currentHp = null) => throw new NotImplementedException();
        public bool RemoveCombatant(Guid partyId, Guid combatantId) => throw new NotImplementedException();
        public bool AutoSortInitiative(Guid partyId, SortMode mode) => throw new NotImplementedException();
        public void AutoRollMonsters(Guid partyId, Func<int>? d20Roller = null) => throw new NotImplementedException();
        public bool StartCombat(Guid partyId) => throw new NotImplementedException();
        public bool NextTurn(Guid partyId) => throw new NotImplementedException();
        public bool PreviousTurn(Guid partyId) => throw new NotImplementedException();
        public bool ModifyCombatantHp(Guid partyId, Guid combatantId, int deltaHp) => throw new NotImplementedException();
        public bool SetCombatantVisibility(Guid partyId, Guid combatantId, bool isVisible) => throw new NotImplementedException();
        public bool SetCombatantConditions(Guid partyId, Guid combatantId, string? conditions) => throw new NotImplementedException();
        public IReadOnlyList<string> ApplyPartyRest(Guid partyId, bool isLongRest, IReadOnlyDictionary<Guid, int>? shortRestHealingByCombatantId = null, IReadOnlySet<Guid>? allowedCombatantIds = null) => throw new NotImplementedException();
        public bool EndCombat(Guid partyId) => throw new NotImplementedException();
        public LiveCombatDmProjectionDto CreateDmProjection(Guid partyId) => throw new NotImplementedException();
        public LiveCombatPlayerProjectionDto CreatePlayerProjection(Guid partyId) => throw new NotImplementedException();
        public string? SerializeState(Guid partyId) => throw new NotImplementedException();
        public LiveCombatState? RehydrateState(Guid partyId, string stateJson) => throw new NotImplementedException();
        public void ClearState(Guid partyId) => throw new NotImplementedException();
    }
}
