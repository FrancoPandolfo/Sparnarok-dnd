using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using CsvHelper;
using CsvHelper.Configuration;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Sparnarok.Api;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Exceptions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Application.Validators;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.Models;
using Sparnarok.Api.Infrastructure.External.Dnd5eApi;
using Sparnarok.Api.Infrastructure.Hubs;
using Sparnarok.Api.Infrastructure.Services;
using Sparnarok.Api.Middleware;
using Xunit;

namespace Sparnarok.UnitTests;

public class GlobalExceptionHandlerAndValidationTests
{
    private static IStringLocalizer<SharedResource> CreatePassthroughLocalizer()
    {
        var localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        localizer[Arg.Any<string>()].Returns(ci => new LocalizedString(ci.Arg<string>(), ci.Arg<string>(), resourceNotFound: true));
        return localizer;
    }

    private static async Task<(int StatusCode, ProblemDetails Body)> InvokeHandlerAsync(
        Exception ex,
        string environmentName = "Production",
        string correlationId = "corr-test-123")
    {
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(environmentName);

        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            CreatePassthroughLocalizer(),
            env);

        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = "/api/v1/test";
        context.TraceIdentifier = correlationId;
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(context, ex, CancellationToken.None);
        handled.Should().BeTrue();

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        var problem = await JsonSerializer.DeserializeAsync<ProblemDetails>(
            context.Response.Body,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        problem.Should().NotBeNull();
        return (context.Response.StatusCode, problem!);
    }

    [Fact]
    public async Task GlobalExceptionHandler_MapsDomainAndPersistenceExceptionsDeterministically()
    {
        var (s400, p400) = await InvokeHandlerAsync(new ArgumentException("Parametro malo"));
        s400.Should().Be(StatusCodes.Status400BadRequest);
        p400.Extensions["errorCode"]?.ToString().Should().Be("BAD_REQUEST");
        p400.Extensions["correlationId"]?.ToString().Should().Be("corr-test-123");

        var (s403, p403) = await InvokeHandlerAsync(new UnauthorizedAccessException("Secret"));
        s403.Should().Be(StatusCodes.Status403Forbidden);
        p403.Extensions["errorCode"]?.ToString().Should().Be("FORBIDDEN");

        var (s404, p404) = await InvokeHandlerAsync(new KeyNotFoundException("Missing entity"));
        s404.Should().Be(StatusCodes.Status404NotFound);
        p404.Extensions["errorCode"]?.ToString().Should().Be("NOT_FOUND");

        var (s409, p409) = await InvokeHandlerAsync(new DbUpdateConcurrencyException("Concurrency"));
        s409.Should().Be(StatusCodes.Status409Conflict);
        p409.Extensions["errorCode"]?.ToString().Should().Be("CONCURRENCY_CONFLICT");

        var (s502, p502) = await InvokeHandlerAsync(new UpstreamServiceException("Open5e", "Downstream raw detail"));
        s502.Should().Be(StatusCodes.Status502BadGateway);
        p502.Extensions["errorCode"]?.ToString().Should().Be("UPSTREAM_UNAVAILABLE");
        p502.Detail.Should().NotContain("Downstream raw detail");

        var (s500, p500) = await InvokeHandlerAsync(new InvalidOperationException("Sensitive SQL trace"), "Production");
        s500.Should().Be(StatusCodes.Status500InternalServerError);
        p500.Extensions["errorCode"]?.ToString().Should().Be("INTERNAL_ERROR");
        p500.Extensions["correlationId"]?.ToString().Should().Be("corr-test-123");
        p500.Detail.Should().NotContain("Sensitive SQL trace");

        var (sJson, pJson) = await InvokeHandlerAsync(new JsonException("Invalid token at byte 4"));
        sJson.Should().Be(StatusCodes.Status400BadRequest);
        pJson.Extensions["errorCode"]?.ToString().Should().Be("INVALID_JSON");
        pJson.Detail.Should().NotContain("Invalid token at byte 4");

        var csvContext = new CsvContext(new CsvConfiguration(CultureInfo.InvariantCulture));
        var (sCsv, pCsv) = await InvokeHandlerAsync(new ReaderException(csvContext, "Bad CSV column"));
        sCsv.Should().Be(StatusCodes.Status400BadRequest);
        pCsv.Extensions["errorCode"]?.ToString().Should().Be("INVALID_CSV");

        var (sFmt, pFmt) = await InvokeHandlerAsync(new FormatException("Input string was not in a correct format"));
        sFmt.Should().Be(StatusCodes.Status400BadRequest);
        pFmt.Extensions["errorCode"]?.ToString().Should().Be("BAD_REQUEST");
        pFmt.Detail.Should().NotContain("Input string was not in a correct format");

        var (sTimeout, pTimeout) = await InvokeHandlerAsync(new TimeoutException("Query timed out"));
        sTimeout.Should().Be(StatusCodes.Status504GatewayTimeout);
        pTimeout.Extensions["errorCode"]?.ToString().Should().Be("GATEWAY_TIMEOUT");

        var (sHttp, pHttp) = await InvokeHandlerAsync(new HttpRequestException("DNS failure"));
        sHttp.Should().Be(StatusCodes.Status502BadGateway);
        pHttp.Extensions["errorCode"]?.ToString().Should().Be("UPSTREAM_UNAVAILABLE");

        var (s503, p503) = await InvokeHandlerAsync(new UpstreamServiceException("Open5e", "Timeout", StatusCodes.Status503ServiceUnavailable));
        s503.Should().Be(StatusCodes.Status503ServiceUnavailable);
        p503.Extensions["errorCode"]?.ToString().Should().Be("UPSTREAM_TIMEOUT");

        var (s413, p413) = await InvokeHandlerAsync(new BadHttpRequestException("Too large", StatusCodes.Status413PayloadTooLarge));
        s413.Should().Be(StatusCodes.Status413PayloadTooLarge);
        p413.Extensions["errorCode"]?.ToString().Should().Be("PAYLOAD_TOO_LARGE");
    }

    [Fact]
    public async Task GlobalExceptionHandler_MapsClientCancelledRequestTo499WithoutBody()
    {
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns("Production");

        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            CreatePassthroughLocalizer(),
            env);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var context = new DefaultHttpContext
        {
            RequestAborted = cts.Token,
            TraceIdentifier = "corr-cancel-499"
        };
        context.Request.Method = "GET";
        context.Request.Path = "/api/v1/creatures";
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(context, new OperationCanceledException(cts.Token), cts.Token);

        handled.Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status499ClientClosedRequest);
        context.Response.Body.Length.Should().Be(0);
    }

    [Fact]
    public async Task GlobalExceptionHandler_UsesLocalizedStringsFromLocalizer()
    {
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns("Production");

        var localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        localizer["Errors.InvalidJsonTitle"].Returns(new LocalizedString("Errors.InvalidJsonTitle", "Malformed JSON", false));
        localizer["Errors.InvalidJsonDetail"].Returns(new LocalizedString("Errors.InvalidJsonDetail", "The submitted JSON body has an invalid format.", false));

        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            localizer,
            env);

        var context = new DefaultHttpContext { TraceIdentifier = "corr-en-1" };
        context.Request.Method = "POST";
        context.Request.Path = "/api/v1/creatures";
        context.Response.Body = new MemoryStream();

        await handler.TryHandleAsync(context, new JsonException("raw"), CancellationToken.None);

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        var problem = await JsonSerializer.DeserializeAsync<ProblemDetails>(
            context.Response.Body,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        problem!.Title.Should().Be("Malformed JSON");
        problem.Detail.Should().Be("The submitted JSON body has an invalid format.");
    }

    [Fact]
    public async Task StashHub_JoinPartyGroup_ThrowsHubException_WhenUserIsNotPartyMemberOrPartyMissing()
    {
        var ownerId = Guid.NewGuid();
        var intruderId = Guid.NewGuid();
        var party = new Party(Guid.NewGuid(), "Fellowship", ownerId);

        var partyRepo = Substitute.For<IPartyRepository>();
        partyRepo.GetByIdAsync(party.Id, Arg.Any<CancellationToken>()).Returns(party);
        partyRepo.GetByIdAsync(Arg.Is<Guid>(g => g != party.Id), Arg.Any<CancellationToken>()).Returns((Party?)null);

        var serviceProvider = Substitute.For<IServiceProvider>();
        serviceProvider.GetService(typeof(IPartyRepository)).Returns(partyRepo);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(serviceProvider);
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);

        var claims = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, intruderId.ToString())], "Test"));
        var context = Substitute.For<HubCallerContext>();
        context.ConnectionId.Returns("conn-intruder");
        context.User.Returns(claims);

        var hub = new StashHub(scopeFactory)
        {
            Context = context,
            Groups = Substitute.For<IGroupManager>()
        };

        var actForbidden = async () => await hub.JoinPartyGroup(party.Id.ToString());
        await actForbidden.Should().ThrowAsync<HubException>().WithMessage("*FORBIDDEN*");

        var actNotFound = async () => await hub.JoinPartyGroup(Guid.NewGuid().ToString());
        await actNotFound.Should().ThrowAsync<HubException>().WithMessage("*NOT_FOUND*");
    }

    [Fact]
    public async Task LiveCombatHub_PersistFailure_ThrowsHubExceptionInsteadOfSwallowing()
    {
        var dmId = Guid.NewGuid();
        var party = new Party(Guid.NewGuid(), "Persistence Party", dmId);
        var manager = new LiveCombatManager();

        var partyRepo = Substitute.For<IPartyRepository>();
        partyRepo.GetByIdAsync(party.Id, Arg.Any<CancellationToken>()).Returns(party);
        partyRepo.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new DbUpdateException("DB down"));

        var serviceProvider = Substitute.For<IServiceProvider>();
        serviceProvider.GetService(typeof(IPartyRepository)).Returns(partyRepo);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(serviceProvider);
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);

        var claims = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, dmId.ToString())], "Test"));
        var context = Substitute.For<HubCallerContext>();
        context.User.Returns(claims);

        var hub = new LiveCombatHub(manager, scopeFactory)
        {
            Context = context,
            Clients = Substitute.For<IHubCallerClients>(),
            Groups = Substitute.For<IGroupManager>()
        };

        var req = new InitializeLiveCombatRequest("Persistence Party", [
            new InitializeLiveCombatantRequest(Guid.NewGuid(), "Goblin", 10, 12, false, true, null, 10)
        ]);

        var act = async () => await hub.InitializeCombat(party.Id.ToString(), req);
        await act.Should().ThrowAsync<HubException>().WithMessage("*PERSISTENCE_ERROR*");
    }

    [Fact]
    public void Validators_EnforceDiceFormulaSyntaxAndMaxLengthLimits()
    {
        var actionValidator = new CreateActionRequestValidator();
        actionValidator.Validate(new CreateActionRequestDto("Sword", ActionType.Action, DamageFormula: "not-a-dice")).IsValid.Should().BeFalse();
        actionValidator.Validate(new CreateActionRequestDto("Sword", ActionType.Action, Description: new string('a', 2001))).IsValid.Should().BeFalse();
        actionValidator.Validate(new CreateActionRequestDto("Sword", ActionType.Action, DamageFormula: "2d6+3")).IsValid.Should().BeTrue();

        var heroValidator = new CreateCustomHeroRequestValidator();
        // With ExpectedDpr set, descriptive formula like "19.4 DPR" is accepted
        heroValidator.Validate(new CreateCustomHeroRequestDto
        {
            Name = "Hero",
            ArmorClass = 16,
            MaxHitPoints = 40,
            ExpectedDpr = 19.4,
            DamageFormula = "19.4 DPR"
        }).IsValid.Should().BeTrue();
        // Without ExpectedDpr, invalid dice formula is rejected
        heroValidator.Validate(new CreateCustomHeroRequestDto
        {
            Name = "Hero",
            ArmorClass = 16,
            MaxHitPoints = 40,
            ExpectedDpr = null,
            DamageFormula = "invalid"
        }).IsValid.Should().BeFalse();

        var noteValidator = new CreateSessionNoteRequestValidator();
        noteValidator.Validate(new CreateSessionNoteRequest("Note", new string('x', 100_001))).IsValid.Should().BeFalse();
        noteValidator.Validate(new CreateSessionNoteRequest("Note", "Valid content")).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Dnd5eApiClient_DoesNotCacheEmptyResultsAndThrowsUpstreamExceptionWhenBothEndpointsFail()
    {
        var callCount = 0;
        var handler = new StubHttpHandler(_ =>
        {
            callCount++;
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.test/api/2024/") };
        var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 64 });
        var client = new Dnd5eApiClient(httpClient, cache, NullLogger<Dnd5eApiClient>.Instance);

        var firstAct = async () => await client.SearchEquipmentAsync("sword");
        await firstAct.Should().ThrowAsync<UpstreamServiceException>()
            .Where(ex => ex.StatusCode == StatusCodes.Status503ServiceUnavailable);
        var callsAfterFirst = callCount;

        var secondAct = async () => await client.SearchEquipmentAsync("sword");
        await secondAct.Should().ThrowAsync<UpstreamServiceException>();
        callCount.Should().BeGreaterThan(callsAfterFirst, "Failed upstream calls must not cache empty lists.");
    }

    [Fact]
    public async Task Dnd5eApiClient_GetEquipmentByIndexAsync_ThrowsUpstreamServiceExceptionOnServerError()
    {
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway));
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.test/api/2024/") };
        var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 64 });
        var client = new Dnd5eApiClient(httpClient, cache, NullLogger<Dnd5eApiClient>.Instance);

        var act = async () => await client.GetEquipmentByIndexAsync("longsword");
        await act.Should().ThrowAsync<UpstreamServiceException>()
            .Where(ex => ex.StatusCode == StatusCodes.Status502BadGateway);
    }

    [Fact]
    public async Task Dnd5eApiClient_GetEquipmentByIndexAsync_HandlesNonIntegerCostQuantitySafely()
    {
        var json = """
        {
            "index": "lantern-hooded",
            "name": "Hooded Lantern",
            "weight": 2,
            "cost": { "quantity": 5.5, "unit": "gp" }
        }
        """;
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.test/api/2024/") };
        var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 64 });
        var client = new Dnd5eApiClient(httpClient, cache, NullLogger<Dnd5eApiClient>.Instance);

        var detail = await client.GetEquipmentByIndexAsync("lantern-hooded");
        detail.Should().NotBeNull();
        detail!.Name.Should().Be("Hooded Lantern");
        detail.Cost.Should().BeNull();
    }

    [Fact]
    public void Open5eSyncService_ParseSpeed_HandlesNonIntegerJsonNumberSafely()
    {
        using var doc = JsonDocument.Parse("""{"walk": 30.5}""");
        Open5eSyncService.ParseSpeed(doc.RootElement).Should().Be(30);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
