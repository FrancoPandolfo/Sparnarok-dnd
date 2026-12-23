using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Sparnarok.Api.Middleware;

namespace Sparnarok.UnitTests;

public class CorrelationAndSecurityHeadersMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_WhenNoCorrelationIdProvided_GeneratesOneAndSetsSecurityHeaders()
    {
        var context = new DefaultHttpContext();
        var nextCalled = false;
        var middleware = new CorrelationAndSecurityHeadersMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        var correlationId = context.Response.Headers[CorrelationAndSecurityHeadersMiddleware.CorrelationIdHeaderName].ToString();
        correlationId.Should().NotBeNullOrWhiteSpace();
        context.TraceIdentifier.Should().Be(correlationId);
        context.Response.Headers["X-Content-Type-Options"].ToString().Should().Be("nosniff");
        context.Response.Headers["X-Frame-Options"].ToString().Should().Be("DENY");
        context.Response.Headers["Referrer-Policy"].ToString().Should().Be("strict-origin-when-cross-origin");
        context.Response.Headers["Permissions-Policy"].ToString().Should().Be("camera=(), microphone=(), geolocation=()");
    }

    [Fact]
    public async Task InvokeAsync_WhenIncomingCorrelationIdPresent_PreservesIt()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationAndSecurityHeadersMiddleware.CorrelationIdHeaderName] = "req-abc-123";
        var middleware = new CorrelationAndSecurityHeadersMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        context.Response.Headers[CorrelationAndSecurityHeadersMiddleware.CorrelationIdHeaderName]
            .ToString()
            .Should()
            .Be("req-abc-123");
    }

    [Theory]
    [InlineData("invalid\r\nX-Injected: true")]
    [InlineData("bad space id")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] // 65 chars > 64 max
    public async Task InvokeAsync_WhenIncomingCorrelationIdIsUnsafeOrTooLong_ReplacesWithGeneratedGuid(string maliciousId)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationAndSecurityHeadersMiddleware.CorrelationIdHeaderName] = maliciousId;
        var middleware = new CorrelationAndSecurityHeadersMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        var assigned = context.Response.Headers[CorrelationAndSecurityHeadersMiddleware.CorrelationIdHeaderName].ToString();
        assigned.Should().NotBe(maliciousId);
        Guid.TryParseExact(assigned, "N", out _).Should().BeTrue();
        context.TraceIdentifier.Should().Be(assigned);
    }
}
