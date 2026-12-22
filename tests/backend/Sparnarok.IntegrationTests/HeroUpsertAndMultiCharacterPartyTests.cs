using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Enums;
using Xunit;

namespace Sparnarok.IntegrationTests;

public class HeroUpsertAndMultiCharacterPartyTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions;

    public HeroUpsertAndMultiCharacterPartyTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        _jsonOptions.Converters.Add(new JsonStringEnumConverter());
    }

    [Fact]
    public async Task UpsertCustomHero_CreatesThenUpdatesPreservingIdForAnyAuthenticatedUser()
    {
        var email = $"hero-upsert-{Guid.NewGuid():N}@sparnarok.dnd";
        var client = _factory.CreateAuthenticatedClient(email, "Hero Upsert Player");
        var heroName = $"Kaelen_{Guid.NewGuid():N}";

        var createPayload = new CreateCustomHeroRequestDto
        {
            Name = heroName,
            MaxHitPoints = 32,
            ArmorClass = 16,
            Level = 4,
            Archetype = "Paladin 2H",
            Strength = 16,
            Dexterity = 10,
            Constitution = 14,
            Intelligence = 10,
            Wisdom = 12,
            Charisma = 16,
            SpeedFeet = 30,
            AttackName = "Greatsword",
            DamageFormula = "2d6+3",
            AttackModifierAbility = AbilityScoreType.Strength
        };

        var r1 = await client.PostAsJsonAsync("/api/v1/creatures/custom/upsert", createPayload);
        r1.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await r1.Content.ReadFromJsonAsync<UpsertCustomHeroResponseDto>(_jsonOptions);
        created.Should().NotBeNull();
        created!.Action.Should().Be("created");
        created.Creature.Level.Should().Be(4);
        created.Creature.HitPoints.Max.Should().Be(32);

        // Update same hero (case-insensitive name) -> 200 OK with same ID
        createPayload.Name = heroName.ToLowerInvariant();
        createPayload.Level = 5;
        createPayload.MaxHitPoints = 44;
        createPayload.ArmorClass = 18;
        createPayload.Strength = 18;

        var r2 = await client.PostAsJsonAsync("/api/v1/creatures/custom/upsert", createPayload);
        r2.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await r2.Content.ReadFromJsonAsync<UpsertCustomHeroResponseDto>(_jsonOptions);
        updated.Should().NotBeNull();
        updated!.Action.Should().Be("updated");
        updated.Creature.Id.Should().Be(created.Creature.Id);
        updated.Creature.Level.Should().Be(5);
        updated.Creature.HitPoints.Max.Should().Be(44);
        updated.Creature.EffectiveArmorClass.Should().Be(18);
        updated.Creature.AbilityScores.Strength.Should().Be(18);
    }

    [Fact]
    public async Task PartyCharacters_AllowsMultipleCharactersPerUserAndEnforcesValidationAndAuth()
    {
        var ownerEmail = $"multi-hero-owner-{Guid.NewGuid():N}@sparnarok.dnd";
        var outsiderEmail = $"multi-hero-outsider-{Guid.NewGuid():N}@sparnarok.dnd";
        var ownerClient = _factory.CreateAuthenticatedClient(ownerEmail, "Multi Hero Owner");
        var outsiderClient = _factory.CreateAuthenticatedClient(outsiderEmail, "Outsider");

        // 1. Create Party
        var partyResp = await ownerClient.PostAsJsonAsync("/api/v1/parties", new CreatePartyRequestDto(
            Name: $"MultiPC {Guid.NewGuid().ToString("N")[..8]}",
            MemberCreatureIds: new List<Guid>(),
            Role: "DungeonMaster",
            InGameName: "DM Multi"));
        partyResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var party = await partyResp.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions);
        party.Should().NotBeNull();

        // 2. Create 2 Custom Heroes + 1 regular monster for the same user
        var h1Resp = await ownerClient.PostAsJsonAsync("/api/v1/creatures/custom/upsert", new CreateCustomHeroRequestDto
        {
            Name = $"HeroOne_{Guid.NewGuid():N}",
            MaxHitPoints = 35,
            ArmorClass = 16,
            Level = 5,
            Archetype = "Fighter 2H"
        });
        h1Resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var hero1 = (await h1Resp.Content.ReadFromJsonAsync<UpsertCustomHeroResponseDto>(_jsonOptions))!.Creature;

        var h2Resp = await ownerClient.PostAsJsonAsync("/api/v1/creatures/custom/upsert", new CreateCustomHeroRequestDto
        {
            Name = $"HeroTwo_{Guid.NewGuid():N}",
            MaxHitPoints = 28,
            ArmorClass = 15,
            Level = 5,
            Archetype = "Rogue Sneak Attack"
        });
        h2Resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var hero2 = (await h2Resp.Content.ReadFromJsonAsync<UpsertCustomHeroResponseDto>(_jsonOptions))!.Creature;

        var monsterResp = await ownerClient.PostAsJsonAsync("/api/v1/creatures", new CreateCreatureRequestDto(
            Name: $"NotAHero_{Guid.NewGuid():N}",
            Size: CreatureSize.Medium,
            Type: CreatureType.Monstrosity,
            Alignment: "Unaligned",
            ChallengeRating: 2,
            SpeedFeet: 30,
            Strength: 14,
            Dexterity: 12,
            Constitution: 14,
            Intelligence: 6,
            Wisdom: 10,
            Charisma: 6,
            MaxHitPoints: 40,
            ArmorClassBase: 14,
            ShieldBonus: 0,
            AllowsDexterityModifier: true,
            MaxDexterityModifier: null));
        monsterResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var monster = (await monsterResp.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions))!;

        // 3. Assign both heroes to the same Party
        var assign1 = await ownerClient.PostAsync($"/api/v1/parties/{party!.Id}/characters/{hero1.Id}", null);
        assign1.StatusCode.Should().Be(HttpStatusCode.OK);

        var assign2 = await ownerClient.PostAsync($"/api/v1/parties/{party.Id}/characters/{hero2.Id}", null);
        assign2.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedParty = await assign2.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions);
        updatedParty!.Members.Select(m => m.Id).Should().Contain(new[] { hero1.Id, hero2.Id });
        updatedParty.Members.Should().HaveCount(2);

        // 4. Duplicate assignment -> 409 Conflict
        var dupAssign = await ownerClient.PostAsync($"/api/v1/parties/{party.Id}/characters/{hero1.Id}", null);
        dupAssign.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // 5. Non-PC creature -> 400 BadRequest
        var monsterAssign = await ownerClient.PostAsync($"/api/v1/parties/{party.Id}/characters/{monster.Id}", null);
        monsterAssign.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 6. Outsider -> 403 Forbidden
        var outsiderAssign = await outsiderClient.PostAsync($"/api/v1/parties/{party.Id}/characters/{hero1.Id}", null);
        outsiderAssign.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 6b. Anti-IDOR: DM cannot attach a private PC owned by an external non-member user -> 403 Forbidden
        var outsiderHeroResp = await outsiderClient.PostAsJsonAsync("/api/v1/creatures/custom/upsert", new CreateCustomHeroRequestDto
        {
            Name = $"OutsiderPrivateHero_{Guid.NewGuid():N}",
            MaxHitPoints = 30,
            ArmorClass = 14,
            Level = 3,
            Archetype = "Ranger Ranged"
        });
        outsiderHeroResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var outsiderHero = (await outsiderHeroResp.Content.ReadFromJsonAsync<UpsertCustomHeroResponseDto>(_jsonOptions))!.Creature;

        var dmIdorAssign = await ownerClient.PostAsync($"/api/v1/parties/{party.Id}/characters/{outsiderHero.Id}", null);
        dmIdorAssign.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 7. Remove one hero -> 200 OK with remaining hero intact
        var remove1 = await ownerClient.DeleteAsync($"/api/v1/parties/{party.Id}/characters/{hero1.Id}");
        remove1.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterRemove = await remove1.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions);
        afterRemove!.Members.Select(m => m.Id).Should().BeEquivalentTo(new[] { hero2.Id });
    }
}
