using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.ValueObjects;
using Sparnarok.Api.Infrastructure.Persistence;
using Xunit;

namespace Sparnarok.IntegrationTests;

/// <summary>
/// Pruebas de integración para el endpoint POST /api/simulation/montecarlo.
/// </summary>
public class SimulationControllerIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions;

    public SimulationControllerIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateAuthenticatedClient();
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
        };

        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        TestDatabaseInitializer.EnsureCreated(context);
    }

    [Fact]
    public async Task RunMontecarlo_WithValidCreaturesAndWeapons_ReturnsAggregatedMetrics()
    {
        // Arrange: Sembrar criaturas y armas en la base de datos
        var creatureA = new Creature(
            "Test Gladiator A",
            CreatureSize.Medium,
            CreatureType.Humanoid,
            "Neutral",
            challengeRating: 2.0,
            speedFeet: 30,
            abilityScores: new AbilityScores(16, 14, 14, 10, 10, 10),
            hitPoints: new HitPoints(30),
            armorClass: new ArmorClass(15, 0, false));

        var creatureB = new Creature(
            "Test Gladiator B",
            CreatureSize.Medium,
            CreatureType.Humanoid,
            "Neutral",
            challengeRating: 2.0,
            speedFeet: 30,
            abilityScores: new AbilityScores(14, 16, 12, 10, 10, 10),
            hitPoints: new HitPoints(25),
            armorClass: new ArmorClass(14, 0, false));

        var weaponA = new Weapon("Test Greatsword", "2d6", DamageType.Slashing);
        var weaponB = new Weapon("Test Rapier", "1d8", DamageType.Piercing, properties: "Finesse");

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            var existingWeapons = await context.Weapons
                .Where(w => w.Name == "Test Greatsword" || w.Name == "Test Rapier")
                .ToListAsync();
            if (existingWeapons.Count > 0)
            {
                context.Weapons.RemoveRange(existingWeapons);
            }

            var existingCreatures = await context.Creatures
                .Where(c => c.Name == "Test Gladiator A" || c.Name == "Test Gladiator B")
                .ToListAsync();
            if (existingCreatures.Count > 0)
            {
                context.Creatures.RemoveRange(existingCreatures);
            }

            if (existingWeapons.Count > 0 || existingCreatures.Count > 0)
            {
                await context.SaveChangesAsync();
            }

            context.Creatures.AddRange(creatureA, creatureB);
            context.Weapons.AddRange(weaponA, weaponB);
            await context.SaveChangesAsync();
        }

        var request = new MontecarloRequestDto(
            CombatantAId: creatureA.Id,
            WeaponAId: weaponA.Id,
            CombatantBId: creatureB.Id,
            WeaponBId: weaponB.Id,
            Iterations: 500);

        // Act
        var response = await _client.PostAsJsonAsync("/api/simulation/montecarlo", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<MontecarloResultDto>(content, _jsonOptions);

        result.Should().NotBeNull();
        result!.TotalIterations.Should().Be(500);
        result.CombatantAName.Should().Be("Test Gladiator A");
        result.CombatantBName.Should().Be("Test Gladiator B");
        result.WeaponAName.Should().Be("Test Greatsword");
        result.WeaponBName.Should().Be("Test Rapier");
        (result.CombatantAWins + result.CombatantBWins + result.Draws).Should().Be(500);
        (result.CombatantAWinRate + result.CombatantBWinRate + result.DrawRate).Should().BeInRange(99.9, 100.1);
        result.AverageRounds.Should().BeGreaterThan(0);
        result.CombatantAAverageDpr.Should().BeGreaterThan(0);
        result.CombatantBAverageDpr.Should().BeGreaterThan(0);

        // Teardown
        using (var cleanupScope = _factory.Services.CreateScope())
        {
            var context = cleanupScope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            var creatures = await context.Creatures.Where(c => c.Id == creatureA.Id || c.Id == creatureB.Id).ToListAsync();
            var weapons = await context.Weapons.Where(w => w.Id == weaponA.Id || w.Id == weaponB.Id).ToListAsync();
            context.Creatures.RemoveRange(creatures);
            context.Weapons.RemoveRange(weapons);
            await context.SaveChangesAsync();
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    [InlineData(60000)]
    public async Task RunMontecarlo_WithOutOfRangeIterations_ReturnsBadRequest(int iterations)
    {
        var request = new MontecarloRequestDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            iterations);

        var response = await _client.PostAsJsonAsync("/api/simulation/montecarlo", request);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RunMontecarlo_WithPartyVsEncounterTeams_ReturnsSurvivalRateAndGroupMetrics()
    {
        // Arrange
        var hero1 = new Creature("Party Hero 1", CreatureSize.Medium, CreatureType.Humanoid, "Neutral", 2.0, 30,
            new AbilityScores(16, 14, 14, 10, 10, 10), new HitPoints(35), new ArmorClass(16, 0, false));
        hero1.ConfigurePlayerCharacterProfile(5, 18.0, "Fighter 2H");

        var hero2 = new Creature("Party Hero 2", CreatureSize.Medium, CreatureType.Humanoid, "Neutral", 2.0, 30,
            new AbilityScores(14, 16, 12, 10, 10, 10), new HitPoints(30), new ArmorClass(15, 0, false));
        hero2.ConfigurePlayerCharacterProfile(5, 16.0, "Ranger Ranged");

        var monster = new Creature("Encounter Troll", CreatureSize.Large, CreatureType.Giant, "Chaotic Evil", 5.0, 30,
            new AbilityScores(18, 12, 16, 8, 10, 8), new HitPoints(80), new ArmorClass(15, 0, false));
        var trollClaw = new Weapon("Troll Claws", "2d6+4", DamageType.Slashing);

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            var existingCreatures = await context.Creatures
                .Where(c => c.Name == "Party Hero 1" || c.Name == "Party Hero 2" || c.Name == "Encounter Troll")
                .ToListAsync();
            if (existingCreatures.Count > 0)
            {
                context.Creatures.RemoveRange(existingCreatures);
            }

            var existingWeapons = await context.Weapons
                .Where(w => w.Name == "Troll Claws")
                .ToListAsync();
            if (existingWeapons.Count > 0)
            {
                context.Weapons.RemoveRange(existingWeapons);
            }

            await context.SaveChangesAsync();

            context.Creatures.AddRange(hero1, hero2, monster);
            context.Weapons.Add(trollClaw);
            await context.SaveChangesAsync();
        }

        var request = new MontecarloRequestDto(
            Iterations: 300,
            TeamA: new List<CombatantRequestDto>
            {
                new(hero1.Id),
                new(hero2.Id)
            },
            TeamB: new List<CombatantRequestDto>
            {
                new(monster.Id, trollClaw.Id)
            },
            TargetingStrategy: Sparnarok.Api.Domain.Enums.TargetingStrategy.LowestHp);

        // Act
        var response = await _client.PostAsJsonAsync("/api/simulation/montecarlo", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<MontecarloResultDto>(content, _jsonOptions);

        result.Should().NotBeNull();
        result!.TotalIterations.Should().Be(300);
        (result.CombatantAWins + result.CombatantBWins + result.Draws).Should().Be(300);
        result.TeamASurvivalRate.Should().BeInRange(0.0, 100.0);
        result.TeamANames.Should().Contain(new[] { "Party Hero 1", "Party Hero 2" });
        result.TeamBNames.Should().Contain("Encounter Troll");

        // Teardown
        using (var cleanupScope = _factory.Services.CreateScope())
        {
            var context = cleanupScope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            var toRemoveCreatures = await context.Creatures.Where(c => c.Id == hero1.Id || c.Id == hero2.Id || c.Id == monster.Id).ToListAsync();
            var toRemoveWeapons = await context.Weapons.Where(w => w.Id == trollClaw.Id).ToListAsync();
            context.Creatures.RemoveRange(toRemoveCreatures);
            context.Weapons.RemoveRange(toRemoveWeapons);
            await context.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task RunMontecarlo_WithNonExistentEntity_ReturnsNotFound()
    {
        var request = new MontecarloRequestDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            100);

        var response = await _client.PostAsJsonAsync("/api/simulation/montecarlo", request);
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RunMontecarlo_WithAnotherUsersPrivateHero_ReturnsNotFound()
    {
        // Arrange: Usuario A crea un héroe privado y existe un monstruo global
        using var userAClient = _factory.CreateAuthenticatedClient($"sim_owner_{Guid.NewGuid():N}@sparnarok.dnd", "Sim Owner");
        using var userBClient = _factory.CreateAuthenticatedClient($"sim_other_{Guid.NewGuid():N}@sparnarok.dnd", "Sim Attacker");

        var createHeroRes = await userAClient.PostAsJsonAsync("/api/v1/creatures/custom", new CreateCustomHeroRequestDto
        {
            Name = $"Private Hero {Guid.NewGuid():N}",
            MaxHitPoints = 40,
            ArmorClass = 16,
            Strength = 16,
            Dexterity = 12,
            Constitution = 14,
            Intelligence = 10,
            Wisdom = 10,
            Charisma = 10,
            Level = 5,
            ExpectedDpr = 18.5,
            Archetype = "Fighter 2H"
        });
        createHeroRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var privateHero = await createHeroRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);

        var publicMonster = new Creature(
            $"Public Sim Target {Guid.NewGuid():N}",
            CreatureSize.Medium,
            CreatureType.Humanoid,
            "Neutral Evil",
            1.0,
            30,
            new AbilityScores(14, 12, 12, 10, 10, 10),
            new HitPoints(25),
            new ArmorClass(13, 0, false),
            ownerUserId: null);
        var publicWeapon = new Weapon($"Public Sim Sword {Guid.NewGuid():N}", "1d8", DamageType.Slashing);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            db.Creatures.Add(publicMonster);
            db.Weapons.Add(publicWeapon);
            await db.SaveChangesAsync();
        }

        var request = new MontecarloRequestDto(
            Iterations: 100,
            TeamA: new List<CombatantRequestDto> { new(privateHero!.Id) },
            TeamB: new List<CombatantRequestDto> { new(publicMonster.Id, publicWeapon.Id) });

        // Act: Usuario B intenta simular usando el ID del héroe privado de Usuario A
        var forbiddenSimRes = await userBClient.PostAsJsonAsync("/api/simulation/montecarlo", request);
        forbiddenSimRes.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Act 2: Usuario A (propietario) sí puede simular con su propio héroe
        var ownerSimRes = await userAClient.PostAsJsonAsync("/api/simulation/montecarlo", request);
        ownerSimRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Teardown
        using var cleanupScope = _factory.Services.CreateScope();
        var cleanupDb = cleanupScope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        var creaturesToRemove = await cleanupDb.Creatures.Where(c => c.Id == privateHero.Id || c.Id == publicMonster.Id).ToListAsync();
        var weaponsToRemove = await cleanupDb.Weapons.Where(w => w.Id == publicWeapon.Id).ToListAsync();
        cleanupDb.Creatures.RemoveRange(creaturesToRemove);
        cleanupDb.Weapons.RemoveRange(weaponsToRemove);
        await cleanupDb.SaveChangesAsync();
    }

    [Fact]
    public async Task RunMontecarlo_WithWeaponlessMonsterHavingAttackActionAndMastery_Succeeds()
    {
        var monster = new Creature(
            $"Action Monster {Guid.NewGuid():N}",
            CreatureSize.Large,
            CreatureType.Monstrosity,
            "Neutral Evil",
            3.0,
            30,
            new AbilityScores(16, 12, 14, 6, 10, 6),
            new HitPoints(45),
            new ArmorClass(14, 0, false),
            ownerUserId: null);

        var opponent = new Creature(
            $"Guard Target {Guid.NewGuid():N}",
            CreatureSize.Medium,
            CreatureType.Humanoid,
            "Neutral",
            1.0,
            30,
            new AbilityScores(14, 12, 12, 10, 10, 10),
            new HitPoints(25),
            new ArmorClass(13, 0, false),
            ownerUserId: null);

        var sword = new Weapon($"Guard Sword {Guid.NewGuid():N}", "1d8", DamageType.Slashing);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
            var vexMastery = await db.WeaponMasteries.FirstAsync(m => m.Property == MasteryProperty.Vex);
            monster.AddAction(new Sparnarok.Api.Domain.Entities.Action(
                monster.Id,
                "Claw Rend",
                ActionType.Action,
                "Melee Attack",
                isAttack: true,
                reachOrRangeFeet: 5,
                damageFormula: "2d6+3",
                damageType: DamageType.Slashing,
                attackModifierAbility: AbilityScoreType.Strength,
                associatedMastery: vexMastery));

            db.Creatures.AddRange(monster, opponent);
            db.Weapons.Add(sword);
            await db.SaveChangesAsync();
        }

        var request = new MontecarloRequestDto(
            Iterations: 100,
            TeamA: new List<CombatantRequestDto> { new(monster.Id, null) },
            TeamB: new List<CombatantRequestDto> { new(opponent.Id, sword.Id) });

        var response = await _client.PostAsJsonAsync("/api/simulation/montecarlo", request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var result = await response.Content.ReadFromJsonAsync<MontecarloResultDto>(_jsonOptions);
        result.Should().NotBeNull();
        result!.TotalIterations.Should().Be(100);
        result.WeaponAName.Should().Be("Claw Rend");

        using var cleanupScope = _factory.Services.CreateScope();
        var cleanupDb = cleanupScope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        var creaturesToRemove = await cleanupDb.Creatures.Where(c => c.Id == monster.Id || c.Id == opponent.Id).ToListAsync();
        var weaponsToRemove = await cleanupDb.Weapons.Where(w => w.Id == sword.Id).ToListAsync();
        cleanupDb.Creatures.RemoveRange(creaturesToRemove);
        cleanupDb.Weapons.RemoveRange(weaponsToRemove);
        await cleanupDb.SaveChangesAsync();
    }
}
