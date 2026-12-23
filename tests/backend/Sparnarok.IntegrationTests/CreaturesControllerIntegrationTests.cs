using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Infrastructure.Persistence;
using Xunit;

namespace Sparnarok.IntegrationTests;

public class CreaturesControllerIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;
    private readonly JsonSerializerOptions _jsonOptions;

    public CreaturesControllerIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateAuthenticatedClient();
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        // Ensure database is initialized with seed data
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        TestDatabaseInitializer.EnsureCreated(context);
    }

    [Fact]
    public async Task GetAllMasteries_ReturnsEightSeededMasteries()
    {
        // Act
        var response = await _client.GetAsync("/api/v1/weaponmasteries");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var masteries = await response.Content.ReadFromJsonAsync<List<WeaponMasteryResponseDto>>(_jsonOptions);
        masteries.Should().NotBeNull();
        masteries.Should().HaveCount(8);
        masteries!.Select(m => m.Name).Should().Contain(["Cleave", "Graze", "Nick", "Push", "Sap", "Slow", "Topple", "Vex"]);
    }

    [Fact]
    public async Task CreateCreature_WithValidPayload_Returns201CreatedAndPersists()
    {
        // Arrange
        var request = new CreateCreatureRequestDto(
            Name: "Bugbear Stalker",
            Size: CreatureSize.Medium,
            Type: CreatureType.Humanoid,
            Alignment: "Chaotic Evil",
            ChallengeRating: 1,
            SpeedFeet: 30,
            Strength: 15,
            Dexterity: 14,
            Constitution: 13,
            Intelligence: 8,
            Wisdom: 11,
            Charisma: 9,
            MaxHitPoints: 27,
            ArmorClassBase: 14,
            ShieldBonus: 2);

        // Act
        var response = await _client.PostAsJsonAsync("/api/v1/creatures", request, _jsonOptions);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();

        var created = await response.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);
        created.Should().NotBeNull();
        created!.Name.Should().Be("Bugbear Stalker");
        created.ChallengeRating.Should().Be(1);
        created.ProficiencyBonus.Should().Be(2);
        created.AbilityScores.Strength.Should().Be(15);
        created.AbilityScores.StrengthModifier.Should().Be(2); // floor((15-10)/2) = 2
        created.HitPoints.Max.Should().Be(27);
        created.ArmorClass.ShieldBonus.Should().Be(2);

        // Verify retrieval via Location URL
        var getResponse = await _client.GetAsync(response.Headers.Location);
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Teardown
        using var cleanupScope = _factory.Services.CreateScope();
        var db = cleanupScope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        var persisted = await db.Creatures.FirstOrDefaultAsync(c => c.Id == created.Id);
        if (persisted != null)
        {
            db.Creatures.Remove(persisted);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task CreateCreature_WithInvalidPayload_Returns400BadRequestWithValidationDetails()
    {
        // Arrange: Missing Name and negative MaxHitPoints
        var invalidRequest = new CreateCreatureRequestDto(
            Name: "",
            Size: CreatureSize.Medium,
            Type: CreatureType.Humanoid,
            Alignment: "Neutral",
            ChallengeRating: 50, // Out of range
            MaxHitPoints: -5);   // Out of range

        // Act
        var response = await _client.PostAsJsonAsync("/api/v1/creatures", invalidRequest, _jsonOptions);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var content = await response.Content.ReadAsStringAsync();
        content.Should().Contain("Name");
        content.Should().Contain("ChallengeRating");
        content.Should().Contain("MaxHitPoints");
    }

    [Fact]
    public async Task CompleteTacticalFlow_CreateAddActionLearnMasteryAndDelete()
    {
        // 1. Create Creature
        var createRequest = new CreateCreatureRequestDto(
            Name: "Drow Duelist",
            Size: CreatureSize.Medium,
            Type: CreatureType.Humanoid,
            Alignment: "Neutral Evil",
            ChallengeRating: 2,
            SpeedFeet: 30,
            Strength: 10,
            Dexterity: 16,
            Constitution: 12,
            Intelligence: 11,
            Wisdom: 13,
            Charisma: 12,
            MaxHitPoints: 33,
            ArmorClassBase: 12);

        var createRes = await _client.PostAsJsonAsync("/api/v1/creatures", createRequest, _jsonOptions);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var creature = await createRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);

        // 2. Query available masteries to get 'Vex'
        var masteriesRes = await _client.GetAsync("/api/v1/weaponmasteries");
        var masteries = await masteriesRes.Content.ReadFromJsonAsync<List<WeaponMasteryResponseDto>>(_jsonOptions);
        var vexMastery = masteries!.First(m => m.Property == MasteryProperty.Vex);

        // 3. Add an Action with Vex mastery
        var actionRequest = new CreateActionRequestDto(
            Name: "Rapier Thrust",
            Type: ActionType.Action,
            Description: "A precise thrust aiming for vital points.",
            IsAttack: true,
            ReachOrRangeFeet: 5,
            DamageFormula: "1d8",
            DamageType: DamageType.Piercing,
            AttackModifierAbility: AbilityScoreType.Dexterity,
            AssociatedMasteryId: vexMastery.Id);

        var actionRes = await _client.PostAsJsonAsync($"/api/v1/creatures/{creature!.Id}/actions", actionRequest, _jsonOptions);
        actionRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdAction = await actionRes.Content.ReadFromJsonAsync<ActionResponseDto>(_jsonOptions);
        createdAction!.Name.Should().Be("Rapier Thrust");
        createdAction.AssociatedMasteryId.Should().Be(vexMastery.Id);

        // 4. Teach Weapon Mastery to Creature
        var learnRes = await _client.PostAsync($"/api/v1/creatures/{creature.Id}/masteries/{vexMastery.Id}", null);
        learnRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 5. Query Creature to verify graph is fully populated
        var getRes = await _client.GetAsync($"/api/v1/creatures/{creature.Id}");
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var fullCreature = await getRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);
        fullCreature!.Actions.Should().HaveCount(1);
        fullCreature.KnownMasteries.Should().HaveCount(1);
        fullCreature.KnownMasteries[0].Property.Should().Be(MasteryProperty.Vex);

        // 6. Delete Creature
        var deleteRes = await _client.DeleteAsync($"/api/v1/creatures/{creature.Id}");
        deleteRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 7. Verify 404 on subsequent get
        var notFoundRes = await _client.GetAsync($"/api/v1/creatures/{creature.Id}");
        notFoundRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task MutatingEndpoints_WithoutAuthentication_Return401Unauthorized()
    {
        using var anonClient = _factory.CreateClient();

        var createCreatureRes = await anonClient.PostAsJsonAsync("/api/v1/creatures", new CreateCreatureRequestDto(
            Name: "Anon Beast",
            Size: CreatureSize.Medium,
            Type: CreatureType.Beast,
            Alignment: "Unaligned",
            ChallengeRating: 1,
            SpeedFeet: 30,
            Strength: 10,
            Dexterity: 10,
            Constitution: 10,
            Intelligence: 2,
            Wisdom: 10,
            Charisma: 5,
            MaxHitPoints: 10,
            ArmorClassBase: 10), _jsonOptions);
        createCreatureRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var simRes = await anonClient.PostAsJsonAsync("/api/simulation/montecarlo", new MontecarloRequestDto(
            CombatantAId: Guid.NewGuid(),
            WeaponAId: null,
            CombatantBId: Guid.NewGuid(),
            WeaponBId: null,
            Iterations: 100), _jsonOptions);
        simRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var syncRes = await anonClient.PostAsync("/api/ingestion/open5e/monsters/sync?limit=1", null);
        syncRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task MutatingGlobalCatalogCreature_AsNonAdminUser_Returns403Forbidden()
    {
        // Arrange: Crear criatura del catálogo global (OwnerUserId == null)
        var globalCreature = new Sparnarok.Api.Domain.Entities.Creature(
            $"Global SRD Monster {Guid.NewGuid():N}",
            CreatureSize.Medium,
            CreatureType.Beast,
            "Unaligned",
            1,
            30,
            new Sparnarok.Api.Domain.ValueObjects.AbilityScores(14, 12, 12, 3, 10, 5),
            new Sparnarok.Api.Domain.ValueObjects.HitPoints(22),
            new Sparnarok.Api.Domain.ValueObjects.ArmorClass(13, 0, false),
            ownerUserId: null);

        Guid masteryId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            db.Creatures.Add(globalCreature);
            await db.SaveChangesAsync();
            masteryId = await db.WeaponMasteries.Select(m => m.Id).FirstAsync();
        }

        using var regularClient = _factory.CreateAuthenticatedClient($"nonadmin_{Guid.NewGuid():N}@sparnarok.dnd", "Non Admin");

        var updateRequest = new UpdateCreatureRequestDto(
            Name: "Hacked SRD Monster",
            Size: CreatureSize.Medium,
            Type: CreatureType.Beast,
            Alignment: "Unaligned",
            ChallengeRating: 1,
            SpeedFeet: 30,
            Strength: 14,
            Dexterity: 12,
            Constitution: 12,
            Intelligence: 3,
            Wisdom: 10,
            Charisma: 5,
            MaxHitPoints: 1,
            ArmorClassBase: 10,
            ShieldBonus: 0,
            AllowsDexterityModifier: false,
            MaxDexterityModifier: null);

        var actionRequest = new CreateActionRequestDto(
            Name: "Injected Attack",
            Type: ActionType.Action,
            Description: "Unauthorized",
            IsAttack: true,
            ReachOrRangeFeet: 5,
            DamageFormula: "1d4",
            DamageType: DamageType.Slashing,
            AttackModifierAbility: AbilityScoreType.Strength);

        // Act & Assert: Todas las operaciones mutantes sobre catálogo global retornan 403 Forbidden
        (await regularClient.PutAsJsonAsync($"/api/v1/creatures/{globalCreature.Id}", updateRequest, _jsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await regularClient.DeleteAsync($"/api/v1/creatures/{globalCreature.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await regularClient.PostAsJsonAsync($"/api/v1/creatures/{globalCreature.Id}/actions", actionRequest, _jsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await regularClient.DeleteAsync($"/api/v1/creatures/{globalCreature.Id}/actions/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await regularClient.PostAsync($"/api/v1/creatures/{globalCreature.Id}/masteries/{masteryId}", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await regularClient.PostAsync($"/api/v1/creatures/{globalCreature.Id}/equip?armorId={Guid.Empty}", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Verificar que Admin SÍ puede actualizar la criatura global
        using var adminClient = _factory.CreateAdminClient();
        var adminUpdateRes = await adminClient.PutAsJsonAsync($"/api/v1/creatures/{globalCreature.Id}", updateRequest, _jsonOptions);
        adminUpdateRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Teardown
        using var cleanupScope = _factory.Services.CreateScope();
        var cleanupDb = cleanupScope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        var entity = await cleanupDb.Creatures.FirstOrDefaultAsync(c => c.Id == globalCreature.Id);
        if (entity != null)
        {
            cleanupDb.Creatures.Remove(entity);
            await cleanupDb.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task MutatingAnotherUsersPrivateCreature_Returns403Forbidden()
    {
        using var ownerClient = _factory.CreateAuthenticatedClient($"owner_{Guid.NewGuid():N}@sparnarok.dnd", "Owner");
        using var otherClient = _factory.CreateAuthenticatedClient($"other_{Guid.NewGuid():N}@sparnarok.dnd", "Other");

        var createRes = await ownerClient.PostAsJsonAsync("/api/v1/creatures", new CreateCreatureRequestDto(
            Name: "Owner Private Drake",
            Size: CreatureSize.Large,
            Type: CreatureType.Dragon,
            Alignment: "Neutral",
            ChallengeRating: 3,
            SpeedFeet: 40,
            Strength: 16,
            Dexterity: 12,
            Constitution: 14,
            Intelligence: 8,
            Wisdom: 10,
            Charisma: 10,
            MaxHitPoints: 45,
            ArmorClassBase: 15), _jsonOptions);

        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);

        var deleteByOther = await otherClient.DeleteAsync($"/api/v1/creatures/{created!.Id}");
        deleteByOther.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var equipByOther = await otherClient.PostAsync($"/api/v1/creatures/{created.Id}/equip?armorId={Guid.Empty}", null);
        equipByOther.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Cleanup by owner
        var deleteByOwner = await ownerClient.DeleteAsync($"/api/v1/creatures/{created.Id}");
        deleteByOwner.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task BulkImport_WithFullActionsDefensesAndMultiattack_PersistsAndUpdatesIdempotently()
    {
        using var client = _factory.CreateAuthenticatedClient($"dragon_dm_{Guid.NewGuid():N}@sparnarok.dnd", "Dragon DM");
        var uniqueDragonName = $"Adult Black Dragon {Guid.NewGuid():N}";

        var dragonPayload = new CreateCreatureRequestDto(
            Name: uniqueDragonName,
            Size: CreatureSize.Huge,
            Type: CreatureType.Dragon,
            Alignment: "chaotic evil",
            ChallengeRating: 14,
            SpeedFeet: 40,
            Strength: 23,
            Dexterity: 14,
            Constitution: 21,
            Intelligence: 14,
            Wisdom: 13,
            Charisma: 17,
            MaxHitPoints: 195,
            ArmorClassBase: 19,
            ShieldBonus: 0,
            AllowsDexterityModifier: false,
            MaxDexterityModifier: null,
            Actions: new[]
            {
                new CreateActionRequestDto("Amphibious", ActionType.Special, "The dragon can breathe air and water.", false, 0, "0", DamageType.Bludgeoning, AbilityScoreType.Strength),
                new CreateActionRequestDto("Bite", ActionType.Action, "Melee Weapon Attack: +11 to hit.", true, 10, "2d10+6", DamageType.Piercing, AbilityScoreType.Strength),
                new CreateActionRequestDto("Acid Breath (Recharge 5-6)", ActionType.Action, "DC 18 Dexterity saving throw.", false, 0, "12d8", DamageType.Acid, null),
                new CreateActionRequestDto("Wing Attack (Costs 2 Actions)", ActionType.LegendaryAction, "DC 19 Dexterity saving throw.", false, 0, "2d6+6", DamageType.Bludgeoning, null),
                new CreateActionRequestDto("Lair Actions - Rules", ActionType.LairAction, new string('A', 2500), false, 0, "", null, null),
            },
            DamageResistances: new[] { DamageType.Fire },
            DamageVulnerabilities: new[] { DamageType.Cold },
            DamageImmunities: new[] { DamageType.Acid },
            AttacksPerTurn: 3);

        // 1. Insertar lote completo
        var firstRes = await client.PostAsJsonAsync("/api/v1/creatures/bulk", new BulkImportCreaturesRequestDto(new[] { dragonPayload }), _jsonOptions);
        firstRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var firstBody = await firstRes.Content.ReadFromJsonAsync<BulkImportCreaturesResponseDto>(_jsonOptions);
        firstBody!.Inserted.Should().Be(1);
        firstBody.Failed.Should().Be(0);
        var creatureId = firstBody.Creatures.Single().Id;

        // 2. Verificar persistencia real en DB vía GET /api/v1/creatures/{id}
        var getRes = await client.GetAsync($"/api/v1/creatures/{creatureId}");
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = await getRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);
        fetched!.AttacksPerTurn.Should().Be(3);
        fetched.DamageImmunities.Should().Contain("Acid");
        fetched.DamageResistances.Should().Contain("Fire");
        fetched.DamageVulnerabilities.Should().Contain("Cold");
        fetched.Actions.Should().HaveCount(5);
        fetched.Actions.Should().Contain(a => a.Name == "Amphibious" && a.Type == ActionType.Special && a.DamageFormula == string.Empty);
        fetched.Actions.Should().Contain(a => a.Name == "Acid Breath (Recharge 5-6)" && a.DamageFormula == "12d8" && a.DamageType == DamageType.Acid);
        fetched.Actions.Should().Contain(a => a.Name == "Wing Attack (Costs 2 Actions)" && a.Type == ActionType.LegendaryAction);
        fetched.Actions.Should().Contain(a => a.Name == "Lair Actions - Rules" && a.Type == ActionType.LairAction && a.Description.Length == 2500);

        // 3. Re-importar mismo nombre: debe actualizar idempotente sin duplicar acciones
        var updatedPayload = dragonPayload with
        {
            AttacksPerTurn = 4,
            Actions = new[]
            {
                new CreateActionRequestDto("Bite", ActionType.Action, "Updated bite", true, 10, "2d10+6", DamageType.Piercing, AbilityScoreType.Strength),
            },
        };
        var secondRes = await client.PostAsJsonAsync("/api/v1/creatures/bulk", new BulkImportCreaturesRequestDto(new[] { updatedPayload }), _jsonOptions);
        secondRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var secondBody = await secondRes.Content.ReadFromJsonAsync<BulkImportCreaturesResponseDto>(_jsonOptions);
        secondBody!.Updated.Should().Be(1);
        secondBody.Creatures.Single().AttacksPerTurn.Should().Be(4);
        secondBody.Creatures.Single().Actions.Should().HaveCount(1);

        // 4. Camino de error: más de 40 acciones o AttacksPerTurn fuera de rango
        var invalidPayload = dragonPayload with
        {
            Name = $"Invalid Overloaded Monster {Guid.NewGuid():N}",
            AttacksPerTurn = 15,
            Actions = Enumerable.Range(1, 41)
                .Select(i => new CreateActionRequestDto($"Trait {i}", ActionType.Special, "Desc", false, 0, "", null, null))
                .ToList(),
        };
        var invalidRes = await client.PostAsJsonAsync("/api/v1/creatures/bulk", new BulkImportCreaturesRequestDto(new[] { invalidPayload }), _jsonOptions);
        invalidRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var invalidBody = await invalidRes.Content.ReadFromJsonAsync<BulkImportCreaturesResponseDto>(_jsonOptions);
        invalidBody!.Failed.Should().Be(1);
        invalidBody.Inserted.Should().Be(0);
        invalidBody.Errors.Should().NotBeEmpty();

        // Cleanup
        await client.DeleteAsync($"/api/v1/creatures/{creatureId}");
    }
}
