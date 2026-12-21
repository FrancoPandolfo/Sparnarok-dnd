using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Models;
using Sparnarok.Api.Infrastructure.Hubs;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.UnitTests;

/// <summary>
/// Pruebas unitarias para <see cref="LiveCombatHub"/> y el gestor de estado <see cref="LiveCombatManager"/>.
/// Valida estrictamente que las proyecciones para Jugadores no filtren monstruos ocultos ni CA/HP exactos (anti-metagaming).
/// </summary>
public class LiveCombatHubTests
{
    [Fact]
    public async Task JoinCombat_WhenRoleIsPlayer_SendsRedactedProjectionOmitingHiddenMonsters()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var hero = new LiveCombatant(Guid.NewGuid(), "Aragorn", maxHp: 45, armorClass: 16, isPlayerCharacter: true, isVisibleToPlayers: true);
        var visibleGoblin = new LiveCombatant(Guid.NewGuid(), "Goblin Scout", maxHp: 12, armorClass: 13, isPlayerCharacter: false, isVisibleToPlayers: true);
        var hiddenBoss = new LiveCombatant(Guid.NewGuid(), "Goblin Boss", maxHp: 35, armorClass: 17, isPlayerCharacter: false, isVisibleToPlayers: false);

        manager.InitializeCombat(partyId, "La Compañía", new[] { hero, visibleGoblin, hiddenBoss });

        var callerProxy = Substitute.For<ISingleClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Caller.Returns(callerProxy);

        var groups = Substitute.For<IGroupManager>();
        var context = Substitute.For<HubCallerContext>();
        context.ConnectionId.Returns("conn-player-1");

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Groups = groups,
            Context = context
        };

        // Act
        await hub.JoinCombat(partyId.ToString(), "Player");

        // Assert: Se agregó al grupo de jugadores
        await groups.Received(1).AddToGroupAsync("conn-player-1", LiveCombatHub.GetPlayerGroupName(partyId), default);

        // Capturar la proyección enviada al llamador
        await callerProxy.Received(1).SendCoreAsync(
            "CombatStateUpdated",
            Arg.Do<object?[]>(args =>
            {
                args.Should().ContainSingle();
                var projection = args[0] as LiveCombatPlayerProjectionDto;
                projection.Should().NotBeNull();

                // Verificar combatientes visibles
                projection!.Combatants.Should().HaveCount(2); // Hero + Visible Goblin
                projection.Combatants.Should().Contain(c => c.Name == "Aragorn");
                projection.Combatants.Should().Contain(c => c.Name == "Goblin Scout");
                projection.Combatants.Should().NotContain(c => c.Name == "Goblin Boss");

                // Serializar a JSON para verificar estanqueidad absoluta contra filtraciones
                var json = JsonSerializer.Serialize(projection);

                json.Should().NotContain("Goblin Boss", "El payload JSON para jugadores jamás debe filtrar el nombre de monstruos ocultos.");
                json.Should().NotContain("ArmorClass", "El payload para jugadores no debe exponer la Clase de Armadura de enemigos.");
                json.Should().NotContain("\"currentHp\":12", "Los monstruos visibles no deben exponer sus puntos de golpe exactos a los jugadores.");

                // El héroe sí expone sus propios puntos de golpe
                var heroInJson = projection.Combatants.First(c => c.Name == "Aragorn");
                heroInJson.CurrentHp.Should().Be(45);
                heroInJson.MaxHp.Should().Be(45);

                // El monstruo visible tiene HP numérico nulo y estado saludable
                var goblinInJson = projection.Combatants.First(c => c.Name == "Goblin Scout");
                goblinInJson.CurrentHp.Should().BeNull();
                goblinInJson.MaxHp.Should().BeNull();
                goblinInJson.HealthStatus.Should().Be("Healthy");
            }),
            default);
    }

    [Fact]
    public async Task JoinCombat_WhenRoleIsDungeonMaster_SendsFullUncensoredProjection()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var hero = new LiveCombatant(Guid.NewGuid(), "Legolas", maxHp: 38, armorClass: 15, isPlayerCharacter: true);
        var hiddenBoss = new LiveCombatant(Guid.NewGuid(), "Goblin Boss", maxHp: 50, armorClass: 17, isPlayerCharacter: false, isVisibleToPlayers: false);

        manager.InitializeCombat(partyId, "La Compañía", new[] { hero, hiddenBoss });

        var callerProxy = Substitute.For<ISingleClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Caller.Returns(callerProxy);

        var groups = Substitute.For<IGroupManager>();
        var context = Substitute.For<HubCallerContext>();
        context.ConnectionId.Returns("conn-dm-1");

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Groups = groups,
            Context = context
        };

        // Act
        await hub.JoinCombat(partyId.ToString(), "DungeonMaster");

        // Assert: Se agregó al grupo del DM
        await groups.Received(1).AddToGroupAsync("conn-dm-1", LiveCombatHub.GetDmGroupName(partyId), default);

        await callerProxy.Received(1).SendCoreAsync(
            "CombatStateUpdated",
            Arg.Do<object?[]>(args =>
            {
                var projection = args[0] as LiveCombatDmProjectionDto;
                projection.Should().NotBeNull();
                projection!.Combatants.Should().HaveCount(2);

                var boss = projection.Combatants.First(c => c.Name == "Goblin Boss");
                boss.CurrentHp.Should().Be(50);
                boss.MaxHp.Should().Be(50);
                boss.ArmorClass.Should().Be(17);
                boss.IsVisibleToPlayers.Should().BeFalse();
            }),
            default);
    }

    [Fact]
    public void LiveCombatManager_WhenActiveTurnIsHiddenMonster_RedactsActiveCombatantNameForPlayers()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var hiddenBoss = new LiveCombatant(Guid.NewGuid(), "Goblin Boss", maxHp: 60, armorClass: 17, isPlayerCharacter: false, isVisibleToPlayers: false, initiative: 25);
        var hero = new LiveCombatant(Guid.NewGuid(), "Gimli", maxHp: 50, armorClass: 18, isPlayerCharacter: true, isVisibleToPlayers: true, initiative: 12);

        manager.InitializeCombat(partyId, "Party", new[] { hiddenBoss, hero });
        manager.StartCombat(partyId); // Boss está en la posición 0, actúa primero en el turno 0

        // Act
        var dmProj = manager.CreateDmProjection(partyId);
        var playerProj = manager.CreatePlayerProjection(partyId);

        // Assert
        dmProj.ActiveCombatantName.Should().Be("Goblin Boss");
        dmProj.ActiveCombatantId.Should().Be(hiddenBoss.Id);

        playerProj.ActiveCombatantName.Should().Be("Turno del Enemigo");
        playerProj.ActiveCombatantId.Should().BeNull();
    }

    [Fact]
    public void LiveCombatManager_AutoRollMonsters_OnlyRollsForMonstersAndPreservesHeroes()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var hero = new LiveCombatant(Guid.NewGuid(), "Aragorn", maxHp: 40, armorClass: 16, isPlayerCharacter: true, initiative: null);
        var monster1 = new LiveCombatant(Guid.NewGuid(), "Orco 1", maxHp: 20, armorClass: 13, isPlayerCharacter: false, initiative: null);
        var monster2 = new LiveCombatant(Guid.NewGuid(), "Orco 2", maxHp: 20, armorClass: 13, isPlayerCharacter: false, initiative: null);

        manager.InitializeCombat(partyId, "Party", new[] { hero, monster1, monster2 });

        // Act
        manager.AutoRollMonsters(partyId, () => 15);

        // Assert
        var state = manager.GetState(partyId)!;
        state.Combatants.First(c => c.Name == "Aragorn").Initiative.Should().BeNull("El auto-roll no debe sobreescribir la iniciativa de los héroes.");
        state.Combatants.First(c => c.Name == "Orco 1").Initiative.Should().Be(15);
        state.Combatants.First(c => c.Name == "Orco 2").Initiative.Should().Be(15);
    }

    [Fact]
    public void LiveCombatManager_TurnAdvancement_CyclesCombatantsAndIncrementsRounds()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c1 = new LiveCombatant(Guid.NewGuid(), "A", 20, 10, true, initiative: 20);
        var c2 = new LiveCombatant(Guid.NewGuid(), "B", 20, 10, true, initiative: 15);

        manager.InitializeCombat(partyId, "Party", new[] { c1, c2 });
        manager.StartCombat(partyId);

        var state = manager.GetState(partyId)!;
        state.CurrentRound.Should().Be(1);
        state.CurrentTurnIndex.Should().Be(0);
        state.GetCurrentCombatant()!.Name.Should().Be("A");

        // Act 1: Siguiente turno
        manager.NextTurn(partyId);
        state.CurrentRound.Should().Be(1);
        state.CurrentTurnIndex.Should().Be(1);
        state.GetCurrentCombatant()!.Name.Should().Be("B");

        // Act 2: Vuelve al primer combatiente e incrementa la ronda
        manager.NextTurn(partyId);
        state.CurrentRound.Should().Be(2);
        state.CurrentTurnIndex.Should().Be(0);
        state.GetCurrentCombatant()!.Name.Should().Be("A");

        // Act 3: Turno anterior retrocede a ronda 1 combatiente B
        manager.PreviousTurn(partyId);
        state.CurrentRound.Should().Be(1);
        state.CurrentTurnIndex.Should().Be(1);
        state.GetCurrentCombatant()!.Name.Should().Be("B");
    }

    [Fact]
    public void LiveCombatManager_ModifyCombatantHp_ClampsBetweenZeroAndMaxHp()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();
        var combatant = new LiveCombatant(Guid.NewGuid(), "Tanque", maxHp: 30, armorClass: 18, isPlayerCharacter: true);

        manager.InitializeCombat(partyId, "Party", new[] { combatant });

        // Act 1: Daño masivo mayor a MaxHp
        manager.ModifyCombatantHp(partyId, combatant.Id, -50);
        combatant.CurrentHp.Should().Be(0);

        // Act 2: Curación que excede MaxHp
        manager.ModifyCombatantHp(partyId, combatant.Id, +100);
        combatant.CurrentHp.Should().Be(30);
    }

    [Fact]
    public void LiveCombatManager_ReorderCombatant_MovesElementFromIndex0ToIndex3_ShiftsOthersAndRecalculatesSortOrder()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c0 = new LiveCombatant(Guid.NewGuid(), "Combatant A", 20, 10, true);
        var c1 = new LiveCombatant(Guid.NewGuid(), "Combatant B", 20, 10, true);
        var c2 = new LiveCombatant(Guid.NewGuid(), "Combatant C", 20, 10, true);
        var c3 = new LiveCombatant(Guid.NewGuid(), "Combatant D", 20, 10, true);

        manager.InitializeCombat(partyId, "Party Test", new[] { c0, c1, c2, c3 });

        // Act: Mover el combatiente en el índice 0 (A) al índice 3
        var reorderResult = manager.ReorderCombatant(partyId, c0.Id, 3);

        // Assert
        reorderResult.Should().BeTrue();
        var state = manager.GetState(partyId)!;
        state.Combatants.Should().HaveCount(4);

        // Validar orden posicional desplazado
        state.Combatants[0].Id.Should().Be(c1.Id);
        state.Combatants[0].Name.Should().Be("Combatant B");
        state.Combatants[0].SortOrder.Should().Be(0);

        state.Combatants[1].Id.Should().Be(c2.Id);
        state.Combatants[1].Name.Should().Be("Combatant C");
        state.Combatants[1].SortOrder.Should().Be(1);

        state.Combatants[2].Id.Should().Be(c3.Id);
        state.Combatants[2].Name.Should().Be("Combatant D");
        state.Combatants[2].SortOrder.Should().Be(2);

        state.Combatants[3].Id.Should().Be(c0.Id);
        state.Combatants[3].Name.Should().Be("Combatant A");
        state.Combatants[3].SortOrder.Should().Be(3);
    }

    [Fact]
    public void LiveCombatManager_ReorderCombatant_PreservesActiveCombatantTurn()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c0 = new LiveCombatant(Guid.NewGuid(), "Hero 1", 30, 12, true);
        var c1 = new LiveCombatant(Guid.NewGuid(), "Hero 2 (Active)", 30, 12, true);
        var c2 = new LiveCombatant(Guid.NewGuid(), "Monster 1", 30, 12, false);
        var c3 = new LiveCombatant(Guid.NewGuid(), "Monster 2", 30, 12, false);

        manager.InitializeCombat(partyId, "Party Test", new[] { c0, c1, c2, c3 });
        manager.StartCombat(partyId);
        manager.NextTurn(partyId); // CurrentTurnIndex = 1 -> "Hero 2 (Active)"

        var stateBefore = manager.GetState(partyId)!;
        stateBefore.GetCurrentCombatant()!.Name.Should().Be("Hero 2 (Active)");
        stateBefore.CurrentTurnIndex.Should().Be(1);

        // Act: Mover c0 (índice 0) al índice 3 -> c1 pasa al índice 0
        manager.ReorderCombatant(partyId, c0.Id, 3);

        // Assert: El combatiente activo sigue siendo Hero 2, y CurrentTurnIndex se actualizó a 0
        var stateAfter = manager.GetState(partyId)!;
        stateAfter.GetCurrentCombatant()!.Name.Should().Be("Hero 2 (Active)");
        stateAfter.CurrentTurnIndex.Should().Be(0);
    }

    [Fact]
    public void LiveCombatManager_StartCombat_DoesNotSortByInitiativeAndAllowsNullInitiatives()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c0 = new LiveCombatant(Guid.NewGuid(), "No Initiative Rogue", 25, 14, true, initiative: null);
        var c1 = new LiveCombatant(Guid.NewGuid(), "High Initiative Wizard", 18, 12, true, initiative: 22);
        var c2 = new LiveCombatant(Guid.NewGuid(), "Mid Initiative Fighter", 35, 16, true, initiative: 14);

        manager.InitializeCombat(partyId, "Party Test", new[] { c0, c1, c2 });

        // Act: Iniciar combate
        manager.StartCombat(partyId);

        // Assert: El orden posicional original se preserva intacto y la iniciativa nula no es alterada
        var state = manager.GetState(partyId)!;
        state.Status.Should().Be(LiveCombatStatus.Active);
        state.Combatants.Should().HaveCount(3);

        state.Combatants[0].Name.Should().Be("No Initiative Rogue");
        state.Combatants[0].Initiative.Should().BeNull();
        state.Combatants[0].SortOrder.Should().Be(0);

        state.Combatants[1].Name.Should().Be("High Initiative Wizard");
        state.Combatants[1].Initiative.Should().Be(22);
        state.Combatants[1].SortOrder.Should().Be(1);

        state.Combatants[2].Name.Should().Be("Mid Initiative Fighter");
        state.Combatants[2].Initiative.Should().Be(14);
        state.Combatants[2].SortOrder.Should().Be(2);

        state.GetCurrentCombatant()!.Name.Should().Be("No Initiative Rogue");
    }

    [Fact]
    public async Task LiveCombatHub_ReorderCombatant_BroadcastsToBothDmAndPlayerGroups()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c0 = new LiveCombatant(Guid.NewGuid(), "Alpha", 20, 10, true);
        var c1 = new LiveCombatant(Guid.NewGuid(), "Beta", 20, 10, true);
        manager.InitializeCombat(partyId, "Party", new[] { c0, c1 });

        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();

        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Group(LiveCombatHub.GetDmGroupName(partyId)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(partyId)).Returns(playerGroupProxy);

        var context = Substitute.For<HubCallerContext>();
        context.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId.ToString(), ["Role"] = "DungeonMaster" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Context = context
        };

        // Act: Invocación con sobrecarga (combatantId, newIndex)
        await hub.ReorderCombatant(c0.Id.ToString(), 1);

        // Assert: Se envió la actualización de estado a ambos grupos
        await dmGroupProxy.Received(1).SendCoreAsync(
            "CombatStateUpdated",
            Arg.Any<object?[]>(),
            default);

        await playerGroupProxy.Received(1).SendCoreAsync(
            "CombatStateUpdated",
            Arg.Any<object?[]>(),
            default);

        var state = manager.GetState(partyId)!;
        state.Combatants[0].Id.Should().Be(c1.Id);
        state.Combatants[1].Id.Should().Be(c0.Id);
    }

    [Fact]
    public async Task ForceAddPartyMemberToCombat_WhenCalledByDm_AssignsNullInitiativeAndAppendsToEndOfSortOrder()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var playerUserId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var orc1 = new LiveCombatant(Guid.NewGuid(), "Orco 1", maxHp: 30, armorClass: 13, isPlayerCharacter: false, isVisibleToPlayers: true, initiative: 15) { SortOrder = 0 };
        var orc2 = new LiveCombatant(Guid.NewGuid(), "Orco 2", maxHp: 30, armorClass: 13, isPlayerCharacter: false, isVisibleToPlayers: true, initiative: 12) { SortOrder = 1 };

        manager.InitializeCombat(partyId, "La Compañía del Dragón", new List<LiveCombatant> { orc1, orc2 });

        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();

        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Group(LiveCombatHub.GetDmGroupName(partyId)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(partyId)).Returns(playerGroupProxy);

        var dmContext = Substitute.For<HubCallerContext>();
        dmContext.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId, ["Role"] = "DungeonMaster" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Context = dmContext
        };

        // Act
        await hub.ForceAddPartyMemberToCombat(partyId.ToString(), playerUserId.ToString());

        // Assert: El combatiente se agregó en memoria con iniciativa null y al final del SortOrder
        var state = manager.GetState(partyId);
        state.Should().NotBeNull();
        state!.Combatants.Should().HaveCount(3);

        var addedPlayer = state.Combatants[2];
        addedPlayer.AssignedPlayerUserId.Should().Be(playerUserId);
        addedPlayer.IsPlayerCharacter.Should().BeTrue();
        addedPlayer.Initiative.Should().BeNull("el jugador debe agregarse con iniciativa nula para que pueda ingresarla voluntariamente o el DM posicionarlo");
        addedPlayer.SortOrder.Should().Be(2, "debe posicionarse al final de la lista existente");

        // Assert: Se emitió el broadcast CombatStateUpdated a ambos grupos
        await dmGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
        await playerGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
    }

    [Fact]
    public async Task JoinEncounter_WhenPlayerJoins_AddsCombatantToStateAndBroadcastsUpdate()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();
        manager.InitializeCombat(partyId, "La Compañía del Dragón", new List<LiveCombatant>());

        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();

        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Group(LiveCombatHub.GetDmGroupName(partyId)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(partyId)).Returns(playerGroupProxy);

        var playerUserId = Guid.NewGuid();
        var claims = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(
                new[]
                {
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, playerUserId.ToString()),
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, "Gimli")
                },
                "TestAuth"));

        var context = Substitute.For<HubCallerContext>();
        context.User.Returns(claims);

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Context = context
        };

        var playerDto = new LiveCombatantPlayerDto(
            Id: Guid.NewGuid(),
            Name: "Gimli",
            Initiative: 14,
            IsPlayerCharacter: true,
            CurrentHp: 35,
            MaxHp: 35,
            HealthStatus: "Healthy",
            Conditions: null
        );

        // Act
        await hub.JoinEncounter(partyId.ToString(), playerDto);

        // Assert: El combatiente se agregó en memoria
        var state = manager.GetState(partyId);
        state.Should().NotBeNull();
        state!.Combatants.Should().ContainSingle(c => c.Name == "Gimli" && c.Initiative == 14 && c.IsPlayerCharacter);

        // Assert: Se emitió la actualización a ambos grupos
        await dmGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
        await playerGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
    }

    [Fact]
    public async Task UpdateCombatantInitiative_WhenCalledByPlayerForOtherPlayerCombatant_IsRejectedAndDoesNotUpdate()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var playerAUserId = Guid.NewGuid();
        var playerBUserId = Guid.NewGuid();

        var combatantA = new LiveCombatant(Guid.NewGuid(), "Legolas", 30, 15, true, assignedPlayerUserId: playerAUserId, initiative: 10);
        var combatantB = new LiveCombatant(Guid.NewGuid(), "Gimli", 40, 14, true, assignedPlayerUserId: playerBUserId, initiative: 8);

        manager.InitializeCombat(partyId, "La Compañía", new[] { combatantA, combatantB });

        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Group(LiveCombatHub.GetDmGroupName(partyId)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(partyId)).Returns(playerGroupProxy);

        var claims = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(
                new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, playerAUserId.ToString()) },
                "TestAuth"));

        var context = Substitute.For<HubCallerContext>();
        context.User.Returns(claims);
        context.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId, ["Role"] = "Player" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Context = context
        };

        // Act: Jugador A intenta cambiar la iniciativa del combatiente del Jugador B a 99
        var act = async () => await hub.UpdateCombatantInitiative(partyId.ToString(), combatantB.Id.ToString(), 99);
        await act.Should().ThrowAsync<HubException>().WithMessage("*FORBIDDEN*");

        // Assert: La iniciativa de B permanece inalterada en 8
        var state = manager.GetState(partyId)!;
        state.Combatants.First(c => c.Id == combatantB.Id).Initiative.Should().Be(8);

        // No se debe emitir broadcast debido al rechazo por falta de autorización
        await dmGroupProxy.DidNotReceive().SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
        await playerGroupProxy.DidNotReceive().SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
    }

    [Fact]
    public async Task UpdateCombatantInitiative_WhenCalledByPlayerForOwnCombatant_UpdatesInitiativeAndBroadcasts()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var playerAUserId = Guid.NewGuid();
        var combatantA = new LiveCombatant(Guid.NewGuid(), "Legolas", 30, 15, true, assignedPlayerUserId: playerAUserId, initiative: null);

        manager.InitializeCombat(partyId, "La Compañía", new[] { combatantA });

        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Group(LiveCombatHub.GetDmGroupName(partyId)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(partyId)).Returns(playerGroupProxy);

        var claims = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(
                new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, playerAUserId.ToString()) },
                "TestAuth"));

        var context = Substitute.For<HubCallerContext>();
        context.User.Returns(claims);
        context.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId, ["Role"] = "Player" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Context = context
        };

        // Act: Jugador A actualiza su propia iniciativa a 18
        await hub.UpdateCombatantInitiative(partyId.ToString(), combatantA.Id.ToString(), 18);

        // Assert: Su iniciativa se actualiza correctamente
        var state = manager.GetState(partyId)!;
        state.Combatants.First(c => c.Id == combatantA.Id).Initiative.Should().Be(18);

        // Se emite el broadcast a ambos grupos
        await dmGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
        await playerGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
    }

    [Fact]
    public async Task UpdateCombatantInitiative_WhenCalledByDm_UpdatesAnyCombatantAndBroadcasts()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var combatantMonster = new LiveCombatant(Guid.NewGuid(), "Orco Jefe", 30, 13, false, initiative: null);
        manager.InitializeCombat(partyId, "La Compañía", new[] { combatantMonster });

        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Group(LiveCombatHub.GetDmGroupName(partyId)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(partyId)).Returns(playerGroupProxy);

        var context = Substitute.For<HubCallerContext>();
        context.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId, ["Role"] = "DungeonMaster" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Context = context
        };

        // Act: DM actualiza iniciativa del monstruo a 15
        await hub.UpdateCombatantInitiative(partyId.ToString(), combatantMonster.Id.ToString(), 15);

        // Assert
        var state = manager.GetState(partyId)!;
        state.Combatants.First(c => c.Id == combatantMonster.Id).Initiative.Should().Be(15);

        await dmGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
        await playerGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
    }

    [Fact]
    public async Task RemoveCombatant_WhenCalledByPlayer_IsRejectedAndDoesNotRemove()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c0 = new LiveCombatant(Guid.NewGuid(), "Legolas", 30, 15, true) { SortOrder = 0 };
        var c1 = new LiveCombatant(Guid.NewGuid(), "Orco", 20, 13, false) { SortOrder = 1 };
        manager.InitializeCombat(partyId, "La Compañía", new[] { c0, c1 });

        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Group(LiveCombatHub.GetDmGroupName(partyId)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(partyId)).Returns(playerGroupProxy);

        var context = Substitute.For<HubCallerContext>();
        context.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId, ["Role"] = "Player" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Context = context
        };

        // Act: Jugador intenta eliminar al Orco
        var act = async () => await hub.RemoveCombatant(partyId.ToString(), c1.Id.ToString());
        await act.Should().ThrowAsync<HubException>().WithMessage("*FORBIDDEN*");

        // Assert: El combatiente NO se eliminó
        var state = manager.GetState(partyId)!;
        state.Combatants.Should().HaveCount(2);

        await dmGroupProxy.DidNotReceive().SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
        await playerGroupProxy.DidNotReceive().SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
    }

    [Fact]
    public async Task RemoveCombatant_WhenCalledByDm_RemovesCombatantRecalculatesSortOrderAndBroadcasts()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c0 = new LiveCombatant(Guid.NewGuid(), "Legolas", 30, 15, true) { SortOrder = 0 };
        var c1 = new LiveCombatant(Guid.NewGuid(), "Orco 1", 20, 13, false) { SortOrder = 1 };
        var c2 = new LiveCombatant(Guid.NewGuid(), "Orco 2", 20, 13, false) { SortOrder = 2 };
        manager.InitializeCombat(partyId, "La Compañía", new[] { c0, c1, c2 });

        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Group(LiveCombatHub.GetDmGroupName(partyId)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(partyId)).Returns(playerGroupProxy);

        var context = Substitute.For<HubCallerContext>();
        context.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId, ["Role"] = "DungeonMaster" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Context = context
        };

        // Act: DM elimina Orco 1 (índice 1)
        await hub.RemoveCombatant(partyId.ToString(), c1.Id.ToString());

        // Assert: Quedan 2 combatientes y el SortOrder se recalculó (0 y 1)
        var state = manager.GetState(partyId)!;
        state.Combatants.Should().HaveCount(2);
        state.Combatants[0].Id.Should().Be(c0.Id);
        state.Combatants[0].SortOrder.Should().Be(0);
        state.Combatants[1].Id.Should().Be(c2.Id);
        state.Combatants[1].SortOrder.Should().Be(1);

        // Se emite el broadcast
        await dmGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
        await playerGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
    }

    [Fact]
    public void AutoSortInitiative_KeepNullsInPlace_PreservesNullIndicesAndSortsNumericsDescending()
    {
        // Arrange: Array original [Null, 10, Null, 20]
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c0 = new LiveCombatant(Guid.NewGuid(), "Pending A", 20, 10, true) { Initiative = null, SortOrder = 0 };
        var c1 = new LiveCombatant(Guid.NewGuid(), "Warrior", 30, 15, true) { Initiative = 10, SortOrder = 1 };
        var c2 = new LiveCombatant(Guid.NewGuid(), "Pending B", 20, 10, false) { Initiative = null, SortOrder = 2 };
        var c3 = new LiveCombatant(Guid.NewGuid(), "Rogue", 25, 14, true) { Initiative = 20, SortOrder = 3 };

        manager.InitializeCombat(partyId, "La Compañía", new[] { c0, c1, c2, c3 });

        // Act: KeepNullsInPlace
        var success = manager.AutoSortInitiative(partyId, SortMode.KeepNullsInPlace);

        // Assert: Resultado esperado [Null, 20, Null, 10]
        success.Should().BeTrue();
        var state = manager.GetState(partyId)!;
        state.Combatants.Should().HaveCount(4);

        // Índice 0: Era Null -> Sigue Pending A (Null)
        state.Combatants[0].Name.Should().Be("Pending A");
        state.Combatants[0].Initiative.Should().BeNull();
        state.Combatants[0].SortOrder.Should().Be(0);

        // Índice 1: Era numérico -> Ahora Rogue (20)
        state.Combatants[1].Name.Should().Be("Rogue");
        state.Combatants[1].Initiative.Should().Be(20);
        state.Combatants[1].SortOrder.Should().Be(1);

        // Índice 2: Era Null -> Sigue Pending B (Null)
        state.Combatants[2].Name.Should().Be("Pending B");
        state.Combatants[2].Initiative.Should().BeNull();
        state.Combatants[2].SortOrder.Should().Be(2);

        // Índice 3: Era numérico -> Ahora Warrior (10)
        state.Combatants[3].Name.Should().Be("Warrior");
        state.Combatants[3].Initiative.Should().Be(10);
        state.Combatants[3].SortOrder.Should().Be(3);
    }

    [Fact]
    public void AutoSortInitiative_PushNullsToBottom_SortsNumericsDescendingAndMovesNullsToEnd()
    {
        // Arrange: Array original [Null, 10, Null, 20]
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c0 = new LiveCombatant(Guid.NewGuid(), "Pending A", 20, 10, true) { Initiative = null, SortOrder = 0 };
        var c1 = new LiveCombatant(Guid.NewGuid(), "Warrior", 30, 15, true) { Initiative = 10, SortOrder = 1 };
        var c2 = new LiveCombatant(Guid.NewGuid(), "Pending B", 20, 10, false) { Initiative = null, SortOrder = 2 };
        var c3 = new LiveCombatant(Guid.NewGuid(), "Rogue", 25, 14, true) { Initiative = 20, SortOrder = 3 };

        manager.InitializeCombat(partyId, "La Compañía", new[] { c0, c1, c2, c3 });

        // Act: PushNullsToBottom
        var success = manager.AutoSortInitiative(partyId, SortMode.PushNullsToBottom);

        // Assert: Resultado esperado [20, 10, Null, Null]
        success.Should().BeTrue();
        var state = manager.GetState(partyId)!;
        state.Combatants.Should().HaveCount(4);

        // Índice 0: Mayor iniciativa numérica (20)
        state.Combatants[0].Name.Should().Be("Rogue");
        state.Combatants[0].Initiative.Should().Be(20);
        state.Combatants[0].SortOrder.Should().Be(0);

        // Índice 1: Siguiente iniciativa numérica (10)
        state.Combatants[1].Name.Should().Be("Warrior");
        state.Combatants[1].Initiative.Should().Be(10);
        state.Combatants[1].SortOrder.Should().Be(1);

        // Índice 2: Primer combatiente nulo
        state.Combatants[2].Name.Should().Be("Pending A");
        state.Combatants[2].Initiative.Should().BeNull();
        state.Combatants[2].SortOrder.Should().Be(2);

        // Índice 3: Segundo combatiente nulo
        state.Combatants[3].Name.Should().Be("Pending B");
        state.Combatants[3].Initiative.Should().BeNull();
        state.Combatants[3].SortOrder.Should().Be(3);
    }

    [Fact]
    public async Task AutoSortInitiative_WhenCalledByPlayer_DoesNotSortAndDoesNotBroadcast()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c0 = new LiveCombatant(Guid.NewGuid(), "Pending A", 20, 10, true) { Initiative = null, SortOrder = 0 };
        var c1 = new LiveCombatant(Guid.NewGuid(), "Warrior", 30, 15, true) { Initiative = 10, SortOrder = 1 };
        var c2 = new LiveCombatant(Guid.NewGuid(), "Rogue", 25, 14, true) { Initiative = 20, SortOrder = 2 };
        manager.InitializeCombat(partyId, "La Compañía", new[] { c0, c1, c2 });

        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Group(LiveCombatHub.GetDmGroupName(partyId)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(partyId)).Returns(playerGroupProxy);

        var context = Substitute.For<HubCallerContext>();
        context.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId, ["Role"] = "Player" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Context = context
        };

        // Act: Jugador intenta auto-ordenar
        var act = async () => await hub.AutoSortInitiative(partyId.ToString(), SortMode.PushNullsToBottom);
        await act.Should().ThrowAsync<HubException>().WithMessage("*FORBIDDEN*");

        // Assert: El orden no cambió
        var state = manager.GetState(partyId)!;
        state.Combatants[0].Id.Should().Be(c0.Id);
        state.Combatants[1].Id.Should().Be(c1.Id);
        state.Combatants[2].Id.Should().Be(c2.Id);

        await dmGroupProxy.DidNotReceive().SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
        await playerGroupProxy.DidNotReceive().SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
    }

    [Fact]
    public async Task AutoSortInitiative_WhenCalledByDm_SortsCombatantsAndBroadcastsToBothGroups()
    {
        // Arrange
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var c0 = new LiveCombatant(Guid.NewGuid(), "Pending A", 20, 10, true) { Initiative = null, SortOrder = 0 };
        var c1 = new LiveCombatant(Guid.NewGuid(), "Warrior", 30, 15, true) { Initiative = 10, SortOrder = 1 };
        var c2 = new LiveCombatant(Guid.NewGuid(), "Rogue", 25, 14, true) { Initiative = 20, SortOrder = 2 };
        manager.InitializeCombat(partyId, "La Compañía", new[] { c0, c1, c2 });

        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Group(LiveCombatHub.GetDmGroupName(partyId)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(partyId)).Returns(playerGroupProxy);

        var context = Substitute.For<HubCallerContext>();
        context.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId, ["Role"] = "DungeonMaster" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Context = context
        };

        // Act: DM auto-ordena con PushNullsToBottom
        await hub.AutoSortInitiative(partyId.ToString(), SortMode.PushNullsToBottom);

        // Assert: Reordenado [Rogue(20), Warrior(10), Pending A(null)]
        var state = manager.GetState(partyId)!;
        state.Combatants[0].Id.Should().Be(c2.Id);
        state.Combatants[0].SortOrder.Should().Be(0);
        state.Combatants[1].Id.Should().Be(c1.Id);
        state.Combatants[1].SortOrder.Should().Be(1);
        state.Combatants[2].Id.Should().Be(c0.Id);
        state.Combatants[2].SortOrder.Should().Be(2);

        await dmGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
        await playerGroupProxy.Received(1).SendCoreAsync("CombatStateUpdated", Arg.Any<object?[]>(), default);
    }

    [Fact]
    public async Task JoinCombat_WhenPlayerClaimsDungeonMasterRoleWithDbScope_DowngradesToPlayerAndBlocksDmActions()
    {
        // Arrange
        var dmUserId = Guid.NewGuid();
        var playerUserId = Guid.NewGuid();
        var partyId = Guid.NewGuid();
        var party = new Sparnarok.Api.Domain.Entities.Party(partyId, "La Compañía", dmUserId);
        party.AddPartyMember(new Sparnarok.Api.Domain.Entities.PartyMember(Guid.NewGuid(), partyId, playerUserId, "Player", "Frodo"));

        var partyRepo = Substitute.For<Sparnarok.Api.Application.Interfaces.IPartyRepository>();
        partyRepo.GetByIdAsync(party.Id, default).Returns(party);

        var serviceProvider = Substitute.For<IServiceProvider>();
        serviceProvider.GetService(typeof(Sparnarok.Api.Application.Interfaces.IPartyRepository)).Returns(partyRepo);

        var scope = Substitute.For<Microsoft.Extensions.DependencyInjection.IServiceScope>();
        scope.ServiceProvider.Returns(serviceProvider);

        var scopeFactory = Substitute.For<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);

        var manager = new LiveCombatManager();
        var hiddenBoss = new LiveCombatant(Guid.NewGuid(), "Hidden Boss", 40, 17, isPlayerCharacter: false, isVisibleToPlayers: false);
        manager.InitializeCombat(party.Id, party.Name, new[] { hiddenBoss });

        var callerProxy = Substitute.For<ISingleClientProxy>();
        var dmGroupProxy = Substitute.For<IClientProxy>();
        var playerGroupProxy = Substitute.For<IClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Caller.Returns(callerProxy);
        hubClients.Group(LiveCombatHub.GetDmGroupName(party.Id)).Returns(dmGroupProxy);
        hubClients.Group(LiveCombatHub.GetPlayerGroupName(party.Id)).Returns(playerGroupProxy);

        var groups = Substitute.For<IGroupManager>();
        var items = new Dictionary<object, object?>();
        var claims = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(new[]
            {
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, playerUserId.ToString())
            }, "TestAuth"));

        var context = Substitute.For<HubCallerContext>();
        context.ConnectionId.Returns("conn-attacker");
        context.User.Returns(claims);
        context.Items.Returns(items);

        var hub = new LiveCombatHub(manager, scopeFactory)
        {
            Clients = hubClients,
            Groups = groups,
            Context = context
        };

        // Act: El jugador intenta unirse fingiendo rol DungeonMaster
        await hub.JoinCombat(party.Id.ToString(), "DungeonMaster");

        // Assert: Debe ser asignado como Player, NO unido al grupo DM, y recibir proyección censurada
        await groups.DidNotReceive().AddToGroupAsync("conn-attacker", LiveCombatHub.GetDmGroupName(party.Id), default);
        await groups.Received(1).AddToGroupAsync("conn-attacker", LiveCombatHub.GetPlayerGroupName(party.Id), default);
        await callerProxy.Received(1).SendCoreAsync(
            "CombatStateUpdated",
            Arg.Is<object?[]>(args => args.Length == 1 && args[0] is LiveCombatPlayerProjectionDto && ((LiveCombatPlayerProjectionDto)args[0]!).Combatants.Count == 0),
            default);

        // Act 2: El jugador intenta ejecutar acciones exclusivas del DM
        var actStart = async () => await hub.StartCombat(party.Id.ToString());
        await actStart.Should().ThrowAsync<HubException>().WithMessage("*FORBIDDEN*");

        var actHp = async () => await hub.ModifyHp(party.Id.ToString(), hiddenBoss.Id, -20);
        await actHp.Should().ThrowAsync<HubException>().WithMessage("*FORBIDDEN*");

        // Assert: El combate sigue sin iniciar y el HP del boss no cambió
        var state = manager.GetState(party.Id)!;
        state.Status.Should().Be(LiveCombatStatus.WaitingForInitiative);
        state.Combatants.First().CurrentHp.Should().Be(40);
    }

    [Fact]
    public async Task JoinCombat_WhenSwitchingFromDmToPlayer_RemovesConnectionFromDmGroup()
    {
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();
        var hero = new LiveCombatant(Guid.NewGuid(), "Aragorn", 40, 16, true, true);
        manager.InitializeCombat(partyId, "Party", new[] { hero });

        var callerProxy = Substitute.For<ISingleClientProxy>();
        var hubClients = Substitute.For<IHubCallerClients>();
        hubClients.Caller.Returns(callerProxy);

        var groups = Substitute.For<IGroupManager>();
        var items = new Dictionary<object, object?>();
        var context = Substitute.For<HubCallerContext>();
        context.ConnectionId.Returns("conn-switch-1");
        context.Items.Returns(items);

        var hub = new LiveCombatHub(manager)
        {
            Clients = hubClients,
            Groups = groups,
            Context = context
        };

        await hub.JoinCombat(partyId.ToString(), "DungeonMaster");
        await hub.JoinCombat(partyId.ToString(), "Player");

        await groups.Received(1).RemoveFromGroupAsync("conn-switch-1", LiveCombatHub.GetDmGroupName(partyId), default);
        await groups.Received(1).AddToGroupAsync("conn-switch-1", LiveCombatHub.GetPlayerGroupName(partyId), default);
    }

    [Fact]
    public void CreatePlayerProjection_RemapsCurrentTurnIndexAndHidesHiddenMonsterPositions()
    {
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var hiddenBoss = new LiveCombatant(Guid.NewGuid(), "Hidden Boss", 60, 17, isPlayerCharacter: false, isVisibleToPlayers: false, initiative: 25);
        var hero = new LiveCombatant(Guid.NewGuid(), "Gimli", 50, 18, isPlayerCharacter: true, isVisibleToPlayers: true, initiative: 12);

        manager.InitializeCombat(partyId, "Party", new[] { hiddenBoss, hero });
        manager.StartCombat(partyId); // DM index 0 = hiddenBoss

        // Turno 0 (monstruo oculto): el índice para jugadores debe ser -1 (redactado)
        var projDuringHidden = manager.CreatePlayerProjection(partyId);
        projDuringHidden.CurrentTurnIndex.Should().Be(-1);
        projDuringHidden.ActiveCombatantId.Should().BeNull();
        projDuringHidden.Combatants.Should().ContainSingle(c => c.Name == "Gimli" && c.SortOrder == 0);

        // Turno 1 (héroe): en DM es índice 1, pero en proyección de jugador debe ser índice 0 (sin delatar al monstruo oculto)
        manager.NextTurn(partyId);
        var projDuringHero = manager.CreatePlayerProjection(partyId);
        projDuringHero.CurrentTurnIndex.Should().Be(0);
        projDuringHero.ActiveCombatantId.Should().Be(hero.Id);
    }

    [Fact]
    public async Task InitializeCombat_WithNullRequest_ThrowsHubException()
    {
        var manager = new LiveCombatManager();
        var context = Substitute.For<HubCallerContext>();
        context.Items.Returns(new Dictionary<object, object?> { ["Role"] = "DungeonMaster" });

        var hub = new LiveCombatHub(manager) { Context = context };

        var act = () => hub.InitializeCombat(Guid.NewGuid().ToString(), null);
        await act.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task JoinEncounter_WhenPlayerTriesToOverwriteBossOrOtherPlayerCombatant_ThrowsHubExceptionAndDoesNotMutate()
    {
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();
        var attackerUserId = Guid.NewGuid();
        var victimUserId = Guid.NewGuid();

        var boss = new LiveCombatant(Guid.NewGuid(), "Ancient Red Dragon", maxHp: 500, armorClass: 22, isPlayerCharacter: false, isVisibleToPlayers: true, initiative: 20);
        var victimHero = new LiveCombatant(Guid.NewGuid(), "Legolas", maxHp: 45, armorClass: 16, isPlayerCharacter: true, isVisibleToPlayers: true, assignedPlayerUserId: victimUserId, initiative: 18);
        manager.InitializeCombat(partyId, "Party", new[] { boss, victimHero });

        var claims = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(new[]
            {
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, attackerUserId.ToString())
            }, "TestAuth"));

        var context = Substitute.For<HubCallerContext>();
        context.User.Returns(claims);
        context.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId, ["Role"] = "Player" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = Substitute.For<IHubCallerClients>(),
            Context = context
        };

        // Intento 1: Sobrescribir el jefe con 0 HP
        var hijackBossDto = new LiveCombatantPlayerDto(boss.Id, "Dead Boss", 1, true, 0, 500, "Down", null);
        await FluentActions.Awaiting(() => hub.JoinEncounter(partyId.ToString(), hijackBossDto))
            .Should().ThrowAsync<HubException>();

        // Intento 2: Sobrescribir el héroe de otro jugador
        var hijackVictimDto = new LiveCombatantPlayerDto(victimHero.Id, "Hacked", 1, true, 0, 45, "Down", null);
        await FluentActions.Awaiting(() => hub.JoinEncounter(partyId.ToString(), hijackVictimDto))
            .Should().ThrowAsync<HubException>();

        // Assert: Ni el jefe ni el héroe ajeno fueron modificados
        var state = manager.GetState(partyId)!;
        state.Combatants.First(c => c.Id == boss.Id).CurrentHp.Should().Be(500);
        state.Combatants.First(c => c.Id == boss.Id).Name.Should().Be("Ancient Red Dragon");
        state.Combatants.First(c => c.Id == victimHero.Id).CurrentHp.Should().Be(45);
        state.Combatants.First(c => c.Id == victimHero.Id).Name.Should().Be("Legolas");
    }

    [Fact]
    public async Task JoinEncounter_WhenCallerIsNotPartyMember_ThrowsHubException()
    {
        var dmUserId = Guid.NewGuid();
        var outsiderUserId = Guid.NewGuid();
        var party = new Sparnarok.Api.Domain.Entities.Party(Guid.NewGuid(), "Private Party", dmUserId);

        var partyRepo = Substitute.For<Sparnarok.Api.Application.Interfaces.IPartyRepository>();
        partyRepo.GetByIdAsync(party.Id, Arg.Any<CancellationToken>()).Returns(party);

        var serviceProvider = Substitute.For<IServiceProvider>();
        serviceProvider.GetService(typeof(Sparnarok.Api.Application.Interfaces.IPartyRepository)).Returns(partyRepo);
        var scope = Substitute.For<Microsoft.Extensions.DependencyInjection.IServiceScope>();
        scope.ServiceProvider.Returns(serviceProvider);
        var scopeFactory = Substitute.For<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);

        var manager = new LiveCombatManager();
        manager.InitializeCombat(party.Id, party.Name, Array.Empty<LiveCombatant>());

        var claims = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(new[]
            {
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, outsiderUserId.ToString())
            }, "TestAuth"));

        var context = Substitute.For<HubCallerContext>();
        context.User.Returns(claims);

        var hub = new LiveCombatHub(manager, scopeFactory)
        {
            Clients = Substitute.For<IHubCallerClients>(),
            Context = context
        };

        var dto = new LiveCombatantPlayerDto(Guid.NewGuid(), "Intruder", 15, true, 30, 30, "Healthy", null);
        await FluentActions.Awaiting(() => hub.JoinEncounter(party.Id.ToString(), dto))
            .Should().ThrowAsync<HubException>();

        manager.GetState(party.Id)!.Combatants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("undefined")]
    [InlineData("not-a-valid-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void TryResolvePartyId_WithInvalidIdentifier_ReturnsFalse(string invalidId)
    {
        LiveCombatHub.TryResolvePartyId(invalidId, out var resolved).Should().BeFalse();
        resolved.Should().Be(Guid.Empty);
    }

    [Fact]
    public void TryResolvePartyId_WithNullQuickSessionOrValidGuid_ReturnsTrue()
    {
        LiveCombatHub.TryResolvePartyId(null, out var nullResolved).Should().BeTrue();
        nullResolved.Should().Be(LiveCombatHub.QuickSessionGuid);

        LiveCombatHub.TryResolvePartyId("quick-session", out var quickResolved).Should().BeTrue();
        quickResolved.Should().Be(LiveCombatHub.QuickSessionGuid);

        var expectedGuid = Guid.NewGuid();
        LiveCombatHub.TryResolvePartyId(expectedGuid.ToString(), out var guidResolved).Should().BeTrue();
        guidResolved.Should().Be(expectedGuid);
    }

    [Fact]
    public async Task LiveCombatManager_UnderHighConcurrency_MaintainsConsistentSortOrdersAndNoExceptions()
    {
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();
        var seedCombatants = Enumerable.Range(1, 5)
            .Select(i => new LiveCombatant(Guid.NewGuid(), $"Monster {i}", 50, 14, isPlayerCharacter: false, isVisibleToPlayers: true))
            .ToList();
        manager.InitializeCombat(partyId, "Stress Party", seedCombatants);
        manager.StartCombat(partyId);

        var tasks = Enumerable.Range(0, 30).Select(worker => Task.Run(() =>
        {
            for (int iter = 0; iter < 40; iter++)
            {
                var added = manager.AddCombatant(partyId, new LiveCombatant(Guid.NewGuid(), $"W{worker}-{iter}", 20, 12, isPlayerCharacter: false));
                manager.ModifyCombatantHp(partyId, added.Id, -5);
                manager.AutoRollMonsters(partyId);
                manager.ReorderCombatant(partyId, added.Id, 0);
                manager.NextTurn(partyId);
                _ = manager.CreateDmProjection(partyId);
                _ = manager.CreatePlayerProjection(partyId);
                _ = manager.SerializeState(partyId);
                manager.RemoveCombatant(partyId, added.Id);
            }
        })).ToArray();

        await Task.WhenAll(tasks);

        var finalDmProj = manager.CreateDmProjection(partyId);
        finalDmProj.Combatants.Should().HaveCount(5);
        finalDmProj.Combatants.Select(c => c.SortOrder).Should().BeEquivalentTo(new[] { 0, 1, 2, 3, 4 }, opts => opts.WithStrictOrdering());
    }

    [Fact]
    public void LiveCombatManager_EvictExpiredEndedSessions_RemovesEndedPartiesPastTtlAndKeepsActive()
    {
        var currentTime = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        var manager = new LiveCombatManager(TimeSpan.FromMinutes(30), () => currentTime);

        var endedPartyId = Guid.NewGuid();
        var activePartyId = Guid.NewGuid();

        manager.InitializeCombat(endedPartyId, "Ended Party", new[] { new LiveCombatant(Guid.NewGuid(), "Hero A", 20, 14, true) });
        manager.StartCombat(endedPartyId);
        manager.EndCombat(endedPartyId);

        manager.InitializeCombat(activePartyId, "Active Party", new[] { new LiveCombatant(Guid.NewGuid(), "Hero B", 20, 14, true) });
        manager.StartCombat(activePartyId);

        // Antes del TTL no se elimina
        currentTime = currentTime.AddMinutes(15);
        manager.EvictExpiredEndedSessions().Should().Be(0);
        manager.GetState(endedPartyId).Should().NotBeNull();

        // Pasado el TTL se elimina la sesión finalizada pero la activa permanece intacta
        currentTime = currentTime.AddMinutes(20);
        manager.EvictExpiredEndedSessions().Should().Be(1);
        manager.GetState(endedPartyId).Should().BeNull();
        manager.GetState(activePartyId).Should().NotBeNull();
    }

    [Fact]
    public void BroadcastCombatStateAsync_IsNotExposedAsPublicHubMethod()
    {
        var publicMethod = typeof(LiveCombatHub).GetMethod(
            "BroadcastCombatStateAsync",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

        publicMethod.Should().BeNull("BroadcastCombatStateAsync no debe ser invocable públicamente por clientes SignalR.");
    }

    [Fact]
    public async Task InitializeCombat_WithBlankCombatantNameOrExcessiveCount_ThrowsBadRequestHubException()
    {
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();
        var context = Substitute.For<HubCallerContext>();
        context.Items.Returns(new Dictionary<object, object?> { ["Role"] = "DungeonMaster" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = Substitute.For<IHubCallerClients>(),
            Context = context
        };

        var blankNameReq = new InitializeLiveCombatRequest("Party", [
            new InitializeLiveCombatantRequest(Guid.NewGuid(), "   ", 10, 12, false, true, null, 10)
        ]);
        await FluentActions.Awaiting(() => hub.InitializeCombat(partyId.ToString(), blankNameReq))
            .Should().ThrowAsync<HubException>().WithMessage("*BAD_REQUEST*");

        var oversizedList = Enumerable.Range(0, LiveCombatHub.MaxCombatantsPerSession + 1)
            .Select(i => new InitializeLiveCombatantRequest(Guid.NewGuid(), $"Mob {i}", 10, 12, false, true, null, 10))
            .ToList();
        await FluentActions.Awaiting(() => hub.InitializeCombat(partyId.ToString(), new InitializeLiveCombatRequest("Party", oversizedList)))
            .Should().ThrowAsync<HubException>().WithMessage("*BAD_REQUEST*");
    }

    [Fact]
    public async Task JoinEncounter_WhenPartyMissingOrRepoFails_ThrowsStructuredCodePrefixedHubExceptions()
    {
        var userId = Guid.NewGuid();
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();

        var partyRepo = Substitute.For<Sparnarok.Api.Application.Interfaces.IPartyRepository>();
        partyRepo.GetByIdAsync(partyId, Arg.Any<CancellationToken>()).Returns((Sparnarok.Api.Domain.Entities.Party?)null);

        var serviceProvider = Substitute.For<IServiceProvider>();
        serviceProvider.GetService(typeof(Sparnarok.Api.Application.Interfaces.IPartyRepository)).Returns(partyRepo);
        var scope = Substitute.For<Microsoft.Extensions.DependencyInjection.IServiceScope>();
        scope.ServiceProvider.Returns(serviceProvider);
        var scopeFactory = Substitute.For<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);

        var claims = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity([
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId.ToString())
            ], "TestAuth"));
        var context = Substitute.For<HubCallerContext>();
        context.User.Returns(claims);

        var hub = new LiveCombatHub(manager, scopeFactory)
        {
            Clients = Substitute.For<IHubCallerClients>(),
            Context = context
        };

        var dto = new LiveCombatantPlayerDto(Guid.NewGuid(), "Hero", 15, true, 30, 30, "Healthy", null);
        await FluentActions.Awaiting(() => hub.JoinEncounter(partyId.ToString(), dto))
            .Should().ThrowAsync<HubException>().WithMessage("[NOT_FOUND]*");

        partyRepo.GetByIdAsync(partyId, Arg.Any<CancellationToken>())
            .Returns<Sparnarok.Api.Domain.Entities.Party?>(_ => throw new InvalidOperationException("DB offline"));
        await FluentActions.Awaiting(() => hub.JoinEncounter(partyId.ToString(), dto))
            .Should().ThrowAsync<HubException>().WithMessage("[PERSISTENCE_ERROR]*");
    }

    [Fact]
    public async Task ForceAddPartyMemberToCombat_WhenAnonymousInQuickSession_ThrowsForbiddenHubException()
    {
        var manager = new LiveCombatManager();
        var scopeFactory = Substitute.For<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>();
        var context = Substitute.For<HubCallerContext>();
        context.Items.Returns(new Dictionary<object, object?> { ["Role"] = "DungeonMaster" });
        context.User.Returns(new System.Security.Claims.ClaimsPrincipal());

        var hub = new LiveCombatHub(manager, scopeFactory)
        {
            Clients = Substitute.For<IHubCallerClients>(),
            Context = context
        };

        await FluentActions.Awaiting(() => hub.ForceAddPartyMemberToCombat("quick-session", Guid.NewGuid().ToString()))
            .Should().ThrowAsync<HubException>().WithMessage("[FORBIDDEN]*");
    }

    [Fact]
    public async Task CombatMutations_WhenCombatOrCombatantDoesNotExist_ThrowNotFoundHubException()
    {
        var partyId = Guid.NewGuid();
        var manager = new LiveCombatManager();
        var context = Substitute.For<HubCallerContext>();
        context.Items.Returns(new Dictionary<object, object?> { ["PartyId"] = partyId, ["Role"] = "DungeonMaster" });

        var hub = new LiveCombatHub(manager)
        {
            Clients = Substitute.For<IHubCallerClients>(),
            Context = context
        };

        await FluentActions.Awaiting(() => hub.ModifyHp(partyId.ToString(), Guid.NewGuid(), -5))
            .Should().ThrowAsync<HubException>().WithMessage("[NOT_FOUND]*");

        await FluentActions.Awaiting(() => hub.RemoveCombatant(partyId.ToString(), Guid.NewGuid().ToString()))
            .Should().ThrowAsync<HubException>().WithMessage("[NOT_FOUND]*");

        await FluentActions.Awaiting(() => hub.StartCombat(partyId.ToString()))
            .Should().ThrowAsync<HubException>().WithMessage("[NOT_FOUND]*");

        await FluentActions.Awaiting(() => hub.NextTurn(partyId.ToString()))
            .Should().ThrowAsync<HubException>().WithMessage("[NOT_FOUND]*");

        await FluentActions.Awaiting(() => hub.EndCombat(partyId.ToString()))
            .Should().ThrowAsync<HubException>().WithMessage("[NOT_FOUND]*");
    }
}


