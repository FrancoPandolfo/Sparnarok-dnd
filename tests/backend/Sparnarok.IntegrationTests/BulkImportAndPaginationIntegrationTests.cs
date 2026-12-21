using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Controllers;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Infrastructure.Persistence;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.IntegrationTests;

/// <summary>
/// Pruebas de integración para importación masiva segura de criaturas (<c>POST /api/v1/creatures/bulk</c>),
/// paginación opcional (<c>GET /api/v1/creatures?page=&amp;pageSize=</c>), tope de filas CSV (5,000)
/// y rate limiting por usuario (<c>BulkImportPerUser</c>).
/// </summary>
public class BulkImportAndPaginationIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public BulkImportAndPaginationIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;

        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        TestDatabaseInitializer.EnsureCreated(context);
    }

    private static CreateCreatureRequestDto MakeCreature(string name, int hp = 20) =>
        new(name, CreatureSize.Medium, CreatureType.Humanoid, "Neutral", 1, 30, 12, 12, 12, 10, 10, 10, hp, 13);

    [Fact]
    public async Task BulkCreatures_ValidatesLimitsHandlesPartialErrorsAndSupportsPagination()
    {
        var anonClient = _factory.CreateClient();
        var anonResp = await anonClient.PostAsJsonAsync(
            "/api/v1/creatures/bulk",
            new BulkImportCreaturesRequestDto(new[] { MakeCreature("Anon") }));
        anonResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var client = _factory.CreateAuthenticatedClient($"bulk-user-{Guid.NewGuid():N}@sparnarok.dnd", "Bulk Tester");

        // 1. Lote vacío -> 400 ProblemDetails
        var emptyResp = await client.PostAsJsonAsync(
            "/api/v1/creatures/bulk",
            new BulkImportCreaturesRequestDto(Array.Empty<CreateCreatureRequestDto>()));
        emptyResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 2. Lote > 200 -> 400 ProblemDetails
        var oversized = Enumerable.Range(1, CreaturesController.MaxBulkCreaturesPerRequest + 1)
            .Select(i => MakeCreature($"Overflow {i}"))
            .ToList();
        var overResp = await client.PostAsJsonAsync("/api/v1/creatures/bulk", new BulkImportCreaturesRequestDto(oversized));
        overResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 3. Lote mixto (2 válidas + 1 inválida con nombre vacío) -> 200 OK con errores parciales
        var prefix = $"BulkBatch_{Guid.NewGuid():N}";
        var mixed = new[]
        {
            MakeCreature($"{prefix}_Alpha", 25),
            MakeCreature("", 25),
            MakeCreature($"{prefix}_Beta", 30)
        };
        var mixedResp = await client.PostAsJsonAsync("/api/v1/creatures/bulk", new BulkImportCreaturesRequestDto(mixed));
        mixedResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await mixedResp.Content.ReadFromJsonAsync<BulkImportCreaturesResponseDto>(_jsonOptions);
        result.Should().NotBeNull();
        result!.Processed.Should().Be(3);
        result.Inserted.Should().Be(2);
        result.Failed.Should().Be(1);
        result.Errors.Should().HaveCount(1);
        result.Creatures.Should().HaveCount(2);

        // 4. Paginación opcional en GET /api/v1/creatures?page=1&pageSize=2
        var pagedResp = await client.GetAsync("/api/v1/creatures?page=1&pageSize=2");
        pagedResp.StatusCode.Should().Be(HttpStatusCode.OK);
        pagedResp.Headers.TryGetValues("X-Total-Count", out var totalValues).Should().BeTrue();
        int.Parse(totalValues!.First()).Should().BeGreaterThanOrEqualTo(2);
        var pagedList = await pagedResp.Content.ReadFromJsonAsync<List<CreatureResponseDto>>(_jsonOptions);
        pagedList.Should().NotBeNull();
        pagedList!.Count.Should().BeLessThanOrEqualTo(2);

        // 5. Parámetros de paginación inválidos -> 400 ValidationProblemDetails
        var invalidPage = await client.GetAsync("/api/v1/creatures?page=0&pageSize=10");
        invalidPage.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var invalidSize = await client.GetAsync("/api/v1/creatures?page=1&pageSize=999");
        invalidSize.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BulkCreatures_EnforcesPerUserRateLimitWith429ProblemDetails()
    {
        using var rateLimitedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Import:RateLimitPermitLimit"] = "2",
                    ["Import:RateLimitWindowSeconds"] = "60"
                });
            });
        });

        var email = $"bulk-rl-{Guid.NewGuid():N}@sparnarok.dnd";
        var authSourceClient = _factory.CreateAuthenticatedClient(email, "Bulk RateLimit User");
        var authHeader = authSourceClient.DefaultRequestHeaders.Authorization!;

        var rlClient = rateLimitedFactory.CreateClient();
        rlClient.DefaultRequestHeaders.Authorization = authHeader;

        var payload = new BulkImportCreaturesRequestDto(new[] { MakeCreature($"RL_{Guid.NewGuid():N}") });

        var r1 = await rlClient.PostAsJsonAsync("/api/v1/creatures/bulk", payload);
        var r2 = await rlClient.PostAsJsonAsync("/api/v1/creatures/bulk", payload);
        var r3 = await rlClient.PostAsJsonAsync("/api/v1/creatures/bulk", payload);

        r1.StatusCode.Should().Be(HttpStatusCode.OK);
        r2.StatusCode.Should().Be(HttpStatusCode.OK);
        r3.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        r3.Headers.Contains("Retry-After").Should().BeTrue();
        r3.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task WeaponCsvIngestion_RejectsFilesExceeding5000RowsWith400ProblemDetails()
    {
        var adminClient = _factory.CreateAdminClient();

        var sb = new StringBuilder();
        sb.AppendLine("Name,Damage,DamageType,Properties,Weight,Cost");
        for (int i = 1; i <= CsvParserService.MaxRowsPerFile + 1; i++)
        {
            sb.AppendLine($"W{i},1d4,Piercing,,1,1 gp");
        }

        using var form = new MultipartFormDataContent();
        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(fileContent, "file", "too-many-rows.csv");

        var response = await adminClient.PostAsync("/api/ingestion/weapons", form);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(_jsonOptions);
        problem.Should().NotBeNull();
        problem!.Detail.Should().Contain("5000");
    }
}
