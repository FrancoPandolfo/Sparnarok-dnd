using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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

    [Fact]
    public async Task IngestWeapons_WithMalformedRowData_ReturnsRowErrorsWithout500()
    {
        var adminClient = _factory.CreateAdminClient();
        const string malformedCsv = """
            Name,Damage,DamageType,Properties,Weight,Cost
            BrokenSword,1d8,Slashing,Versatile,NOT_A_NUMBER,15 gp
            """;

        using var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes(malformedCsv));
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("text/csv");
        content.Add(fileContent, "file", "broken_weapons.csv");

        var response = await adminClient.PostAsync("/api/ingestion/weapons", content);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<IngestionResultDto>(_jsonOptions);
        result.Should().NotBeNull();
        result!.TotalProcessed.Should().Be(1);
    }

    [Fact]
    public async Task Open5eSync_WithOutOfRangeLimit_Returns400LocalizedValidationProblemDetails()
    {
        var adminClient = _factory.CreateAdminClient();
        using var reqEn = new HttpRequestMessage(HttpMethod.Post, "/api/ingestion/open5e/monsters/sync?limit=999");
        reqEn.Headers.AcceptLanguage.ParseAdd("en");

        var response = await adminClient.SendAsync(reqEn);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(_jsonOptions);
        problem.Should().NotBeNull();
        problem!.Status.Should().Be(400);
        problem.Errors.Should().ContainKey("limit");
        problem.Errors["limit"].Should().ContainMatch("*between 1 and 200*");
    }

    [Fact]
    public async Task PostCreatures_WithMalformedJsonBody_Returns400ProblemDetailsWithCorrelationId()
    {
        var adminClient = _factory.CreateAdminClient();
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/creatures");
        req.Content = new StringContent("{not-valid-json", Encoding.UTF8, "application/json");

        var response = await adminClient.SendAsync(req);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(_jsonOptions);
        problem.Should().NotBeNull();
        problem!.Status.Should().Be(400);
        problem.Extensions.Should().ContainKey("correlationId");
    }

    [Fact]
    public async Task DprBaselinesCalculate_AcceptLanguageEnAndEs_ReturnsLocalizedProblemDetailsAndCorsHeader()
    {
        using var reqEn = new HttpRequestMessage(HttpMethod.Get, "/api/v1/dpr-baselines/calculate?archetype=Missing&level=5");
        reqEn.Headers.AcceptLanguage.ParseAdd("en");
        reqEn.Headers.Add("Origin", "http://localhost:5173");

        var resEn = await _client.SendAsync(reqEn);
        resEn.StatusCode.Should().Be(HttpStatusCode.NotFound);
        resEn.Headers.Contains("Access-Control-Allow-Origin").Should().BeTrue();
        var probEn = await resEn.Content.ReadFromJsonAsync<ProblemDetails>(_jsonOptions);
        probEn!.Title.Should().Be("DPR baseline not found");

        using var reqEs = new HttpRequestMessage(HttpMethod.Get, "/api/v1/dpr-baselines/calculate?archetype=Missing&level=5");
        reqEs.Headers.AcceptLanguage.ParseAdd("es");

        var resEs = await _client.SendAsync(reqEs);
        resEs.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var probEs = await resEs.Content.ReadFromJsonAsync<ProblemDetails>(_jsonOptions);
        probEs!.Title.Should().Be("DPR baseline no encontrado");
    }
}
