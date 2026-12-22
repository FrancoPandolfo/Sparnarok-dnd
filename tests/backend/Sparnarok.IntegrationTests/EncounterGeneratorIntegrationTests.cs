using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Enums;

namespace Sparnarok.IntegrationTests;

public class EncounterGeneratorIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions;

    public EncounterGeneratorIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        _jsonOptions.Converters.Add(new JsonStringEnumConverter());
    }

    [Fact]
    public async Task GenerateEncounter_FromParty_AndManualLevels_EnforcesAuthAndFilters()
    {
        var ownerClient = _factory.CreateAuthenticatedClient(Guid.NewGuid().ToString(), "owner@sparnarok.test");
        var outsiderClient = _factory.CreateAuthenticatedClient(Guid.NewGuid().ToString(), "outsider@sparnarok.test");

        // 1. Seed a couple of monsters
        var monResp = await ownerClient.PostAsJsonAsync("/api/v1/creatures", new CreateCreatureRequestDto(
            Name: $"GenUndead_{Guid.NewGuid():N}",
            Size: CreatureSize.Medium,
            Type: CreatureType.Undead,
            Alignment: "Neutral Evil",
            ChallengeRating: 2,
            SpeedFeet: 30,
            Strength: 14,
            Dexterity: 12,
            Constitution: 14,
            Intelligence: 8,
            Wisdom: 10,
            Charisma: 8,
            MaxHitPoints: 35,
            ArmorClassBase: 14,
            ShieldBonus: 0,
            AllowsDexterityModifier: true,
            MaxDexterityModifier: null));
        monResp.StatusCode.Should().Be(HttpStatusCode.Created);

        // 2. Create a Party and assign 2 heroes
        var partyResp = await ownerClient.PostAsJsonAsync("/api/v1/parties", new CreatePartyRequestDto(
            Name: $"GenParty_{Guid.NewGuid():N}",
            MemberCreatureIds: new List<Guid>(),
            Role: "DungeonMaster",
            InGameName: "DM"));
        partyResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var party = (await partyResp.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions))!;

        var h1Resp = await ownerClient.PostAsJsonAsync("/api/v1/creatures/custom/upsert", new CreateCustomHeroRequestDto
        {
            Name = $"GenHero1_{Guid.NewGuid():N}",
            MaxHitPoints = 40,
            ArmorClass = 16,
            Level = 5,
            Archetype = "Fighter 2H"
        });
        h1Resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var hero1 = (await h1Resp.Content.ReadFromJsonAsync<UpsertCustomHeroResponseDto>(_jsonOptions))!.Creature;

        var assignResp = await ownerClient.PostAsync($"/api/v1/parties/{party.Id}/characters/{hero1.Id}", null);
        assignResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Generate balanced encounter for Party with CreatureType filter
        var genResp = await ownerClient.PostAsJsonAsync("/api/v1/encounters/generate", new GenerateEncounterRequestDto(
            PartyId: party.Id,
            Difficulty: "Moderate",
            CreatureType: CreatureType.Undead,
            MinChallengeRating: 1,
            MaxChallengeRating: 5,
            MaxMonsters: 4,
            Seed: 7));
        genResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var generated = await genResp.Content.ReadFromJsonAsync<GeneratedEncounterResponseDto>(_jsonOptions);
        generated.Should().NotBeNull();
        generated!.PartyId.Should().Be(party.Id);
        generated.PartySize.Should().Be(1);
        generated.Monsters.Should().NotBeEmpty();
        generated.Monsters.Should().OnlyContain(m => m.Type == CreatureType.Undead);

        // 4. Outsider attempting to generate for another user's Party -> 403 Forbidden
        var outsiderGen = await outsiderClient.PostAsJsonAsync("/api/v1/encounters/generate", new GenerateEncounterRequestDto(
            PartyId: party.Id,
            Difficulty: "Low"));
        outsiderGen.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 5. Validation error: neither PartyId nor HeroLevels -> 400 BadRequest
        var invalidGen = await ownerClient.PostAsJsonAsync("/api/v1/encounters/generate", new GenerateEncounterRequestDto(
            PartyId: null,
            HeroLevels: null,
            Difficulty: "Moderate"));
        invalidGen.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
