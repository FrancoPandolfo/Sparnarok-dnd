using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Sparnarok.Api.Controllers;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.UnitTests;

public class HealthControllerTests
{
    [Fact]
    public async Task GetHealth_WhenDatabaseCanConnect_ReturnsOkHealthy()
    {
        var options = new DbContextOptionsBuilder<SparnarokDbContext>()
            .UseInMemoryDatabase($"health-test-{Guid.NewGuid()}")
            .Options;

        await using var dbContext = new SparnarokDbContext(options);
        var env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns("Testing");

        var controller = new HealthController(dbContext, env);

        var result = await controller.GetHealth(CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var payload = ok.Value.Should().BeOfType<HealthDiagnosticsResponse>().Subject;
        payload.Status.Should().Be("Healthy");
        payload.Service.Should().Be("Sparnarok.Api");
        payload.Environment.Should().Be("Testing");
        payload.DatabaseConnected.Should().BeTrue();
    }
}
