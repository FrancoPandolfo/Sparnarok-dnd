using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Sparnarok.IntegrationTests;

public class ApiSanityIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public ApiSanityIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetCodexStatus_ReturnsOkStatusCode()
    {
        // Act
        var response = await _client.GetAsync("/api/v1/codex/status");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
