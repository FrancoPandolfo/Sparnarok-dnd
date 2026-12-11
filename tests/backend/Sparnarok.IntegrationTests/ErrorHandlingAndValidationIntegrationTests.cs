using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Persistence;
using Xunit;

namespace Sparnarok.IntegrationTests;

public class ErrorHandlingAndValidationIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public ErrorHandlingAndValidationIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        TestDatabaseInitializer.EnsureCreated(context);
    }

    private async Task<AuthResponseDto> RegisterUserAsync()
    {
        var email = $"errtest_{Guid.NewGuid():N}@sparnarok.dnd";
        var res = await _client.PostAsJsonAsync("/api/auth/register", new RegisterRequestDto(email, "Secret123!", "Tester"));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions))!;
    }

    [Fact]
    public async Task Register_WithInvalidEmailOrOversizedFields_Returns400ValidationProblem()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequestDto("not-an-email", new string('p', 130), new string('n', 160)));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(_jsonOptions);
        problem.Should().NotBeNull();
        problem!.Errors.Should().ContainKey("Email");
        problem.Errors.Should().ContainKey("Password");
        problem.Errors.Should().ContainKey("DisplayName");
    }

    [Fact]
    public async Task UpdateProfile_WithOversizedGlobalNickname_Returns400ValidationProblem()
    {
        var user = await RegisterUserAsync();
        using var req = new HttpRequestMessage(HttpMethod.Put, "/api/users/profile");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.Token);
        req.Content = JsonContent.Create(new UpdateUserProfileRequestDto(new string('a', 101)));

        var response = await _client.SendAsync(req);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(_jsonOptions);
        problem.Should().NotBeNull();
        problem!.Errors.Should().ContainKey("GlobalNickname");
    }

    [Fact]
    public async Task DprBaselinesCalculate_NotFound_ReturnsRfc7807ProblemDetailsWithCorrelationId()
    {
        var response = await _client.GetAsync("/api/v1/dpr-baselines/calculate?archetype=NonExistent&level=5");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(_jsonOptions);
        problem.Should().NotBeNull();
        problem!.Status.Should().Be(404);
        problem.Title.Should().NotBeNullOrWhiteSpace();
        problem.Extensions.Should().ContainKey("correlationId");
    }

    [Fact]
    public async Task AddStashItem_WithAssignedCreatureNotInParty_Returns400ProblemDetails()
    {
        var user = await RegisterUserAsync();

        // Create Party
        using var createPartyReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/parties");
        createPartyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.Token);
        createPartyReq.Content = JsonContent.Create(new CreatePartyRequestDto("Stash Validation Party", []));
        var partyRes = await _client.SendAsync(createPartyReq);
        partyRes.EnsureSuccessStatusCode();
        var party = (await partyRes.Content.ReadFromJsonAsync<PartyResponseDto>(_jsonOptions))!;

        // Attempt to assign stash item to a random creature ID that is NOT a member of this party
        using var addStashReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/parties/{party.Id}/stash");
        addStashReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.Token);
        addStashReq.Content = JsonContent.Create(new CreateStashItemRequest(
            Name: "Orb of Holding",
            Quantity: 1,
            Weight: 1,
            Description: null,
            Rarity: "Uncommon",
            ItemType: "Wondrous Item",
            IsOfficialSrd: false,
            ReferenceIndex: null,
            AssignedCreatureId: Guid.NewGuid(),
            IsIdentified: true));

        var stashRes = await _client.SendAsync(addStashReq);
        stashRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await stashRes.Content.ReadFromJsonAsync<ProblemDetails>(_jsonOptions);
        problem.Should().NotBeNull();
        problem!.Status.Should().Be(400);
        problem.Detail.Should().NotBeNullOrWhiteSpace();
    }
}
