using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using NSubstitute;
using Sparnarok.Api.Application.Exceptions;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Mcp;
using Xunit;

namespace Sparnarok.UnitTests;

/// <summary>
/// Pruebas unitarias de la infraestructura transversal MCP (<see cref="McpToolExecutionHelper"/>):
/// autorización por scope, sobres estructurados de error con correlationId, manejo de fallos upstream
/// y propagación de cancelación (ADR-0021 / ADR-0022).
/// </summary>
public class McpToolExecutionHelperTests
{
    private static McpToolExecutionHelper CreateHelper(ClaimsPrincipal? user, string traceId = "corr-mcp-unit-1")
    {
        var context = new DefaultHttpContext { TraceIdentifier = traceId };
        if (user is not null)
        {
            context.User = user;
        }

        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(context);

        return new McpToolExecutionHelper(accessor, NullLogger<McpToolExecutionHelper>.Instance);
    }

    private static ClaimsPrincipal CreatePatPrincipal(Guid userId, bool isAdmin, params string[] scopes)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(McpScopes.AuthMethodClaimType, McpScopes.PatAuthMethod),
            new(McpScopes.TokenIdClaimType, Guid.NewGuid().ToString())
        };
        if (isAdmin)
        {
            claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        }
        foreach (var s in scopes)
        {
            claims.Add(new Claim(McpScopes.ClaimType, s));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "ApiToken"));
    }

    private static string ExtractText(CallToolResult result)
    {
        result.Content.Should().NotBeEmpty();
        var textBlock = result.Content[0].Should().BeOfType<TextContentBlock>().Subject;
        return textBlock.Text;
    }

    [Fact]
    public async Task ExecuteAsync_WhenUnauthenticated_ReturnsStructuredUnauthorizedError()
    {
        var helper = CreateHelper(user: null, traceId: "corr-unauth-1");

        var result = await helper.ExecuteAsync("list_weapons", McpScopes.CodexRead, (_, _) => Task.FromResult("ok"));

        result.IsError.Should().BeTrue();
        var envelope = JsonSerializer.Deserialize<McpErrorEnvelope>(ExtractText(result), McpToolExecutionHelper.JsonOptions);
        envelope.Should().NotBeNull();
        envelope!.Code.Should().Be("UNAUTHORIZED");
        envelope.CorrelationId.Should().Be("corr-unauth-1");
    }

    [Fact]
    public async Task ExecuteAsync_WhenMissingRequiredScope_ReturnsStructuredForbiddenError()
    {
        var principal = CreatePatPrincipal(Guid.NewGuid(), isAdmin: false, McpScopes.CodexRead);
        var helper = CreateHelper(principal, traceId: "corr-forbid-1");

        var result = await helper.ExecuteAsync("upsert_weapons", McpScopes.CatalogAdmin, (_, _) => Task.FromResult("ok"));

        result.IsError.Should().BeTrue();
        var envelope = JsonSerializer.Deserialize<McpErrorEnvelope>(ExtractText(result), McpToolExecutionHelper.JsonOptions);
        envelope.Should().NotBeNull();
        envelope!.Code.Should().Be("FORBIDDEN");
        envelope.Message.Should().Contain(McpScopes.CatalogAdmin);
        envelope.CorrelationId.Should().Be("corr-forbid-1");
    }

    [Fact]
    public async Task ExecuteAsync_WhenAuthorized_ReturnsSerializedJsonPayload()
    {
        var userId = Guid.NewGuid();
        var principal = CreatePatPrincipal(userId, isAdmin: false, McpScopes.CodexRead);
        var helper = CreateHelper(principal, traceId: "corr-ok-1");

        var result = await helper.ExecuteAsync("list_weapons", McpScopes.CodexRead, (caller, _) =>
        {
            caller.UserId.Should().Be(userId);
            caller.CorrelationId.Should().Be("corr-ok-1");
            return Task.FromResult(new { count = 2, ok = true });
        });

        result.IsError.Should().BeFalse();
        using var doc = JsonDocument.Parse(ExtractText(result));
        doc.RootElement.GetProperty("count").GetInt32().Should().Be(2);
        doc.RootElement.GetProperty("ok").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_MapsUpstreamAndUnexpectedExceptionsWithoutLeakingInternalDetails()
    {
        var principal = CreatePatPrincipal(Guid.NewGuid(), isAdmin: true, McpScopes.CatalogAdmin);
        var helper = CreateHelper(principal, traceId: "corr-err-1");

        var upstreamResult = await helper.ExecuteAsync<string>(
            "sync_open5e_catalog",
            McpScopes.CatalogAdmin,
            (_, _) => throw new UpstreamServiceException("Open5e", "Timeout", StatusCodes.Status503ServiceUnavailable));

        upstreamResult.IsError.Should().BeTrue();
        var upstreamEnvelope = JsonSerializer.Deserialize<McpErrorEnvelope>(ExtractText(upstreamResult), McpToolExecutionHelper.JsonOptions);
        upstreamEnvelope!.Code.Should().Be("UPSTREAM_UNAVAILABLE");
        upstreamEnvelope.CorrelationId.Should().Be("corr-err-1");

        var internalResult = await helper.ExecuteAsync<string>(
            "sync_open5e_catalog",
            McpScopes.CatalogAdmin,
            (_, _) => throw new InvalidOperationException("Sensitive DB connection string leak"));

        internalResult.IsError.Should().BeTrue();
        var internalEnvelope = JsonSerializer.Deserialize<McpErrorEnvelope>(ExtractText(internalResult), McpToolExecutionHelper.JsonOptions);
        internalEnvelope!.Code.Should().Be("INTERNAL_ERROR");
        internalEnvelope.Message.Should().NotContain("Sensitive DB");
        internalEnvelope.CorrelationId.Should().Be("corr-err-1");
    }

    [Fact]
    public async Task ExecuteAsync_PropagatesOperationCanceledExceptionWhenTokenIsCancelled()
    {
        var principal = CreatePatPrincipal(Guid.NewGuid(), isAdmin: false, McpScopes.CodexRead);
        var helper = CreateHelper(principal);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Func<Task> act = () => helper.ExecuteAsync<string>(
            "list_weapons",
            McpScopes.CodexRead,
            (_, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return Task.FromResult("never");
            },
            cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
