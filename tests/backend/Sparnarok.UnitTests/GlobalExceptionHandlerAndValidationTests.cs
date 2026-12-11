using System.Net;
using System.Security.Claims;
using System.Text.Json;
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
    public async Task Dnd5eApiClient_DoesNotCacheEmptyResultsWhenUpstreamFails()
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

        var first = await client.SearchEquipmentAsync("sword");
        var callsAfterFirst = callCount;
        var second = await client.SearchEquipmentAsync("sword");

        first.Should().BeEmpty();
        second.Should().BeEmpty();
        callCount.Should().BeGreaterThan(callsAfterFirst, "Failed upstream calls must not cache empty lists.");
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
