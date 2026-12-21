using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.UnitTests;

public class McpAccessWhitelistServiceTests
{
    private static McpAccessWhitelistService CreateService(Dictionary<string, string?> values)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
        return new McpAccessWhitelistService(config);
    }

    [Fact]
    public void WhenUnconfigured_AllowsAllUsers()
    {
        var sut = CreateService(new Dictionary<string, string?>());

        sut.IsWhitelistActive.Should().BeFalse();
        sut.IsAllowed("anyone@example.com", isAdmin: false).Should().BeTrue();
    }

    [Fact]
    public void WhenRequireWhitelistTrueWithEmptyList_AllowsOnlyAdminsFailClosed()
    {
        var sut = CreateService(new Dictionary<string, string?>
        {
            ["Mcp:RequireWhitelist"] = "true",
            ["Mcp:AllowedEmails"] = ""
        });

        sut.IsWhitelistActive.Should().BeTrue();
        sut.IsAllowed("regular@example.com", isAdmin: false).Should().BeFalse();
        sut.IsAllowed("admin@example.com", isAdmin: true).Should().BeTrue();
    }

    [Fact]
    public void WhenAllowedEmailsConfigured_MatchesCaseInsensitiveAndSupportsMultipleDelimiters()
    {
        var sut = CreateService(new Dictionary<string, string?>
        {
            ["Mcp:AllowedEmails"] = " Franco@Example.com, amigo@example.com ; otro@example.com "
        });

        sut.IsWhitelistActive.Should().BeTrue();
        sut.IsAllowed("franco@example.com", isAdmin: false).Should().BeTrue();
        sut.IsAllowed("AMIGO@EXAMPLE.COM", isAdmin: false).Should().BeTrue();
        sut.IsAllowed("otro@example.com", isAdmin: false).Should().BeTrue();
        sut.IsAllowed("stranger@example.com", isAdmin: false).Should().BeFalse();
        sut.IsAllowed("stranger@example.com", isAdmin: true).Should().BeTrue();
    }
}
