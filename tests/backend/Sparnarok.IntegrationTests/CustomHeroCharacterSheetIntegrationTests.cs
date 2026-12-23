using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Infrastructure.Persistence;
using Xunit;

namespace Sparnarok.IntegrationTests;

public class CustomHeroCharacterSheetIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public CustomHeroCharacterSheetIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        TestDatabaseInitializer.EnsureCreated(db);
    }

    [Fact]
    public async Task CreateAndUpsertCustomHero_PersistsExtended2024CharacterSheet_AndRejectsOversizedPayload()
    {
        using var client = _factory.CreateAuthenticatedClient($"sheet_{Guid.NewGuid():N}@sparnarok.dnd", "Sheet Tester");

        // 1. Create custom hero with full optional D&D 5e 2024 CharacterSheet
        var createReq = new CreateCustomHeroRequestDto
        {
            Name = $"Sir Kaelen {Guid.NewGuid():N}"[..24],
            MaxHitPoints = 44,
            ArmorClass = 18,
            SpeedFeet = 30,
            Level = 5,
            Archetype = "Paladin 2H",
            Strength = 18,
            Dexterity = 10,
            Constitution = 14,
            Intelligence = 10,
            Wisdom = 12,
            Charisma = 16,
            AttackName = "Longsword +1",
            DamageFormula = "1d8+5",
            AttackModifierAbility = AbilityScoreType.Strength,
            CharacterSheet = new CharacterSheetProfileDto(
                CharacterClass: "Paladin",
                Subclass: "Oath of Devotion",
                Species: "Human",
                Background: "Soldier",
                Alignment: "Lawful Good",
                HitDice: "5d10",
                InitiativeBonus: 0,
                PassivePerception: 14,
                SavingThrowProficiencies: new[] { "Wisdom", "Charisma" },
                SkillProficiencies: new[] { "Athletics", "Insight", "Perception" },
                WeaponMasteries: new[] { "Sap", "Topple" },
                Languages: "Common, Celestial",
                Senses: "Normal vision",
                EquipmentNotes: "Chain Mail, Shield, Longsword +1",
                FeaturesAndTraits: "Lay on Hands, Divine Smite, Extra Attack",
                SpellsNotes: "Bless, Cure Wounds, Shield of Faith",
                BackstoryNotes: "Sworn defender of the Silver Bastion.")
        };

        var createRes = await client.PostAsJsonAsync("/api/v1/creatures/custom/upsert", createReq, _jsonOptions);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createRes.Content.ReadFromJsonAsync<UpsertCustomHeroResponseDto>(_jsonOptions);
        created!.Action.Should().Be("created");
        created.Creature.CharacterSheet.Should().NotBeNull();
        created.Creature.CharacterSheet!.CharacterClass.Should().Be("Paladin");
        created.Creature.CharacterSheet.Subclass.Should().Be("Oath of Devotion");
        created.Creature.CharacterSheet.WeaponMasteries.Should().Contain(new[] { "Sap", "Topple" });

        // 2. Verify persisted via GET /api/v1/creatures/{id}
        var getRes = await client.GetAsync($"/api/v1/creatures/{created.Creature.Id}");
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = await getRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);
        fetched!.CharacterSheet.Should().NotBeNull();
        fetched.CharacterSheet!.Species.Should().Be("Human");
        fetched.CharacterSheet.Background.Should().Be("Soldier");
        fetched.CharacterSheet.EquipmentNotes.Should().Contain("Longsword +1");

        // 3. Oversized CharacterSheet (> 16 KB) rejected with 400 Bad Request
        var oversizedReq = new CreateCustomHeroRequestDto
        {
            Name = $"Oversized {Guid.NewGuid():N}"[..24],
            MaxHitPoints = 30,
            ArmorClass = 15,
            Level = 3,
            CharacterSheet = new CharacterSheetProfileDto(
                BackstoryNotes: new string('A', 17000))
        };

        var oversizedRes = await client.PostAsJsonAsync("/api/v1/creatures/custom", oversizedReq, _jsonOptions);
        oversizedRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
