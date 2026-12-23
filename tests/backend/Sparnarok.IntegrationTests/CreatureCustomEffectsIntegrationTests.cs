using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Infrastructure.Persistence;
using Xunit;

namespace Sparnarok.IntegrationTests;

public class CreatureCustomEffectsIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public CreatureCustomEffectsIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        TestDatabaseInitializer.EnsureCreated(db);
    }

    [Fact]
    public async Task CustomEffects_FullLifecycleExaltationAndAntiIdor_WorksEndToEnd()
    {
        using var ownerClient = _factory.CreateAuthenticatedClient($"judope_{Guid.NewGuid():N}@sparnarok.dnd", "Judope Owner");
        using var strangerClient = _factory.CreateAuthenticatedClient($"stranger_{Guid.NewGuid():N}@sparnarok.dnd", "Stranger");

        // 1. Create hero Judope
        var heroRes = await ownerClient.PostAsJsonAsync("/api/v1/creatures/custom", new CreateCustomHeroRequestDto
        {
            Name = "Judope",
            MaxHitPoints = 52,
            ArmorClass = 16,
            Level = 6,
            Archetype = "Rogue Sneak Attack"
        }, _jsonOptions);
        heroRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var hero = await heroRes.Content.ReadFromJsonAsync<CreatureResponseDto>(_jsonOptions);

        // Create party with Judope
        var partyRes = await ownerClient.PostAsJsonAsync("/api/v1/parties", new CreatePartyRequestDto(
            $"Party Custom Effects {Guid.NewGuid():N}"[..24],
            new List<Guid> { hero!.Id }), _jsonOptions);
        partyRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var party = await partyRes.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions);

        // 2. Create Exaltation ("Dagas Exaltadas", exhaustionOnEnd = 2)
        var createRes = await ownerClient.PostAsJsonAsync(
            $"/api/v1/creatures/{hero.Id}/custom-effects",
            new UpsertCreatureCustomEffectRequestDto(
                Name: "Dagas Exaltadas",
                Kind: "Exaltation",
                Description: "Exalta las dagas durante el combate.",
                ExhaustionOnEnd: 2),
            _jsonOptions);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createRes.Content.ReadFromJsonAsync<CreatureCustomEffectDto>(_jsonOptions);
        created!.IsActive.Should().BeFalse();
        created.ExhaustionOnEnd.Should().Be(2);

        // 3. Create StartOfTurn Heal item effect
        var regenRes = await ownerClient.PostAsJsonAsync(
            $"/api/v1/creatures/{hero.Id}/custom-effects",
            new UpsertCreatureCustomEffectRequestDto(
                Name: "Anillo de Regeneración",
                Kind: "ItemEffect",
                Description: "Curate al principio de turno.",
                TurnTrigger: "StartOfTurn",
                TriggerEffectType: "Heal",
                TriggerFormula: "1d6+2"),
            _jsonOptions);
        regenRes.StatusCode.Should().Be(HttpStatusCode.Created);

        // 4. Reject malicious oversized dice formula (anti-DoS) -> 400
        var badFormulaRes = await ownerClient.PostAsJsonAsync(
            $"/api/v1/creatures/{hero.Id}/custom-effects",
            new UpsertCreatureCustomEffectRequestDto(
                Name: "Malicioso",
                Kind: "ItemEffect",
                TurnTrigger: "StartOfTurn",
                TriggerEffectType: "Damage",
                TriggerFormula: "999d999"),
            _jsonOptions);
        badFormulaRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 5. Anti-IDOR: stranger cannot read or mutate Judope's custom effects -> 403
        (await strangerClient.GetAsync($"/api/v1/creatures/{hero.Id}/custom-effects")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await strangerClient.PostAsync($"/api/v1/creatures/{hero.Id}/custom-effects/{created.Id}/activate", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await strangerClient.DeleteAsync($"/api/v1/creatures/{hero.Id}/custom-effects/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 6. Batch party endpoint returns both effects
        var partyEffectsRes = await ownerClient.GetAsync($"/api/v1/parties/{party!.Id}/custom-effects");
        partyEffectsRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var partyEffects = await partyEffectsRes.Content.ReadFromJsonAsync<List<CreatureCustomEffectDto>>(_jsonOptions);
        partyEffects.Should().HaveCount(2);

        // 7. Activate Exaltation -> End Exaltation -> returns exhaustionDeltaAdded = 2
        var actRes = await ownerClient.PostAsync($"/api/v1/creatures/{hero.Id}/custom-effects/{created.Id}/activate", null);
        actRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await actRes.Content.ReadFromJsonAsync<CreatureCustomEffectDto>(_jsonOptions))!.IsActive.Should().BeTrue();

        var endRes = await ownerClient.PostAsync($"/api/v1/creatures/{hero.Id}/custom-effects/{created.Id}/end", null);
        endRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var endBody = await endRes.Content.ReadFromJsonAsync<EndCreatureCustomEffectResponseDto>(_jsonOptions);
        endBody!.Effect.IsActive.Should().BeFalse();
        endBody.ExhaustionDeltaAdded.Should().Be(2);

        // 8. Delete effect -> 204
        (await ownerClient.DeleteAsync($"/api/v1/creatures/{hero.Id}/custom-effects/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
