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
}
