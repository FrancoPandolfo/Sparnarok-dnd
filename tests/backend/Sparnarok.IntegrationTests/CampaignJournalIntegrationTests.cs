using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Sparnarok.Api.Application.DTOs;

namespace Sparnarok.IntegrationTests;

public class CampaignJournalIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions;

    public CampaignJournalIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        _jsonOptions.Converters.Add(new JsonStringEnumConverter());
    }

    [Fact]
    public async Task CampaignJournal_EnforcesSqlRls_ConfigurablePlayerPermissions_Upsert_AndAntiIdor()
    {
        var dmClient = _factory.CreateAuthenticatedClient(Guid.NewGuid().ToString(), "dm-journal@sparnarok.test");
        var playerAClient = _factory.CreateAuthenticatedClient(Guid.NewGuid().ToString(), "player-a@sparnarok.test");
        var playerBClient = _factory.CreateAuthenticatedClient(Guid.NewGuid().ToString(), "player-b@sparnarok.test");
        var outsiderClient = _factory.CreateAuthenticatedClient(Guid.NewGuid().ToString(), "outsider@sparnarok.test");

        // 1. DM creates Party and Players A & B join via invite token
        var partyResp = await dmClient.PostAsJsonAsync("/api/v1/parties", new CreatePartyRequestDto(
            Name: $"JournalParty_{Guid.NewGuid():N}",
            MemberCreatureIds: new List<Guid>(),
            Role: "DungeonMaster",
            InGameName: "DM"));
        partyResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var party = (await partyResp.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions))!;

        var joinA = await playerAClient.PostAsJsonAsync($"/api/parties/join/{party.InviteToken}", new JoinPartyRequestDto("Player", "Thalion"));
        joinA.StatusCode.Should().Be(HttpStatusCode.OK);
        var joinB = await playerBClient.PostAsJsonAsync($"/api/parties/join/{party.InviteToken}", new JoinPartyRequestDto("Player", "Lyra"));
        joinB.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. Outsider cannot read journal -> 403 Forbidden
        var outsiderGet = await outsiderClient.GetAsync($"/api/v1/parties/{party.Id}/journal");
        outsiderGet.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. DM creates hidden Quest (default visibility = false)
        var dmCreateResp = await dmClient.PostAsJsonAsync($"/api/v1/parties/{party.Id}/journal", new UpsertCampaignJournalEntryRequestDto(
            Category: "Quest",
            Title: "La Cripta del Rey Olvidado",
            ContentMarkdown: "Secreto del DM: hay una trampa en la puerta norte.",
            Status: "Active"));
        dmCreateResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var secretQuest = (await dmCreateResp.Content.ReadFromJsonAsync<CampaignJournalEntryDto>(_jsonOptions))!;
        secretQuest.IsVisibleToPlayers.Should().BeFalse();

        // 4. SQL RLS: Player A sees 0 entries in list and gets 404 on direct GET by ID
        var playerListHidden = await playerAClient.GetFromJsonAsync<PagedCampaignJournalResponseDto>(
            $"/api/v1/parties/{party.Id}/journal", _jsonOptions);
        playerListHidden!.TotalCount.Should().Be(0);
        playerListHidden.Items.Should().BeEmpty();

        var playerDirectHidden = await playerAClient.GetAsync($"/api/v1/parties/{party.Id}/journal/{secretQuest.Id}");
        playerDirectHidden.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 5. Player A cannot create while AllowPlayerJournalContributions == false -> 403
        var playerDeniedCreate = await playerAClient.PostAsJsonAsync($"/api/v1/parties/{party.Id}/journal", new UpsertCampaignJournalEntryRequestDto(
            Category: "Npc",
            Title: "Posadero Borin",
            ContentMarkdown: "Amigable enano."));
        playerDeniedCreate.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 6. Player A cannot change journal-settings or reveal entries -> 403
        var playerSettingsDenied = await playerAClient.PatchAsJsonAsync(
            $"/api/v1/parties/{party.Id}/journal-settings",
            new UpdatePartyJournalSettingsRequestDto(true, new List<string> { "Npc" }));
        playerSettingsDenied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var playerRevealDenied = await playerAClient.PatchAsJsonAsync(
            $"/api/v1/parties/{party.Id}/journal/{secretQuest.Id}/visibility",
            new UpdateCampaignJournalVisibilityRequestDto(true));
        playerRevealDenied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 7. DM reveals the Quest -> Player A now sees it
        var dmReveal = await dmClient.PatchAsJsonAsync(
            $"/api/v1/parties/{party.Id}/journal/{secretQuest.Id}/visibility",
            new UpdateCampaignJournalVisibilityRequestDto(true));
        dmReveal.StatusCode.Should().Be(HttpStatusCode.OK);

        var playerListRevealed = await playerAClient.GetFromJsonAsync<PagedCampaignJournalResponseDto>(
            $"/api/v1/parties/{party.Id}/journal", _jsonOptions);
        playerListRevealed!.TotalCount.Should().Be(1);
        playerListRevealed.Items.Single().Id.Should().Be(secretQuest.Id);

        // 8. DM enables player contributions for Npc & Location (excluding Handout)
        var dmEnableSettings = await dmClient.PatchAsJsonAsync(
            $"/api/v1/parties/{party.Id}/journal-settings",
            new UpdatePartyJournalSettingsRequestDto(true, new List<string> { "Npc", "Location" }));
        dmEnableSettings.StatusCode.Should().Be(HttpStatusCode.OK);

        // Player A creates an Npc -> 201 Created (visible automatically)
        var playerNpcResp = await playerAClient.PostAsJsonAsync($"/api/v1/parties/{party.Id}/journal", new UpsertCampaignJournalEntryRequestDto(
            Category: "Npc",
            Title: "Posadero Borin",
            ContentMarkdown: "Nos dio pistas sobre el puente roto."));
        playerNpcResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var playerNpc = (await playerNpcResp.Content.ReadFromJsonAsync<CampaignJournalEntryDto>(_jsonOptions))!;
        playerNpc.IsVisibleToPlayers.Should().BeTrue();

        // Player A tries to create Handout (not in allowed list) -> 403 Forbidden
        var playerHandoutDenied = await playerAClient.PostAsJsonAsync($"/api/v1/parties/{party.Id}/journal", new UpsertCampaignJournalEntryRequestDto(
            Category: "Handout",
            Title: "Mapa Falso",
            ContentMarkdown: "No permitido."));
        playerHandoutDenied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 9. Anti-IDOR: Player B cannot edit, overwrite via UpsertByTitle, or delete Player A's Npc
        var playerBEditDenied = await playerBClient.PutAsJsonAsync(
            $"/api/v1/parties/{party.Id}/journal/{playerNpc.Id}",
            new UpsertCampaignJournalEntryRequestDto("Npc", "Posadero Borin", "Modificado por B"));
        playerBEditDenied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var playerBUpsertOverwriteDenied = await playerBClient.PostAsJsonAsync(
            $"/api/v1/parties/{party.Id}/journal",
            new UpsertCampaignJournalEntryRequestDto("Npc", "Posadero Borin", "Sobrescrito por B", UpsertByTitle: true));
        playerBUpsertOverwriteDenied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var playerBDeleteDenied = await playerBClient.DeleteAsync($"/api/v1/parties/{party.Id}/journal/{playerNpc.Id}");
        playerBDeleteDenied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 10. DM upserts existing Quest by title -> 200 OK in-place update without duplicate
        var dmUpsert = await dmClient.PostAsJsonAsync(
            $"/api/v1/parties/{party.Id}/journal",
            new UpsertCampaignJournalEntryRequestDto(
                Category: "Quest",
                Title: "La Cripta del Rey Olvidado",
                ContentMarkdown: "Actualizado: la puerta norte ya fue abierta.",
                Status: "Completed",
                UpsertByTitle: true));
        dmUpsert.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedQuest = (await dmUpsert.Content.ReadFromJsonAsync<CampaignJournalEntryDto>(_jsonOptions))!;
        updatedQuest.Id.Should().Be(secretQuest.Id);
        updatedQuest.Status.Should().Be("Completed");

        // 11. Player A can delete their own entry -> 204 NoContent
        var playerADelete = await playerAClient.DeleteAsync($"/api/v1/parties/{party.Id}/journal/{playerNpc.Id}");
        playerADelete.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
