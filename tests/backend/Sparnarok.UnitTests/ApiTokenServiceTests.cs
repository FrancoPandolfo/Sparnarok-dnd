using System.Security.Claims;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Extensions;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Application.Validators;
using Sparnarok.Api.Domain.Constants;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.UnitTests;

/// <summary>
/// Pruebas unitarias de dominio, hashing SHA-256, validación en tiempo constante,
/// revocación, expiración, scopes y validadores de Personal Access Tokens (Fase 1 MCP).
/// </summary>
public class ApiTokenServiceTests
{
    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public FakeTimeProvider(DateTimeOffset initialUtcNow)
        {
            _utcNow = initialUtcNow;
        }

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    [Fact]
    public void McpScopes_NormalizesDeduplicatesAndValidatesCatalog()
    {
        McpScopes.IsValid(McpScopes.CodexRead).Should().BeTrue();
        McpScopes.IsValid("CATALOG:ADMIN").Should().BeTrue();
        McpScopes.IsValid("unknown:scope").Should().BeFalse();
        McpScopes.RequiresAdmin(McpScopes.CatalogAdmin).Should().BeTrue();
        McpScopes.RequiresAdmin(McpScopes.NotesWrite).Should().BeFalse();

        var normalized = McpScopes.NormalizeScopes(new[] { " notes:write ", "CODEX:READ", "notes:write" });
        normalized.Should().Equal("codex:read", "notes:write");

        var serialized = McpScopes.SerializeScopes(normalized);
        serialized.Should().Be("codex:read notes:write");
        McpScopes.ParseScopes(serialized).Should().Equal("codex:read", "notes:write");
    }

    [Fact]
    public void UserApiToken_Create_ValidatesDomainInvariants()
    {
        var userId = Guid.NewGuid();
        var now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

        System.Action emptyUser = () => UserApiToken.Create(Guid.Empty, "Token", "spk_live_1234567", new string('a', 64), new[] { McpScopes.CodexRead });
        emptyUser.Should().Throw<ArgumentException>();

        System.Action invalidScope = () => UserApiToken.Create(userId, "Token", "spk_live_1234567", new string('a', 64), new[] { "invalid:scope" });
        invalidScope.Should().Throw<ArgumentException>();

        System.Action pastExpiry = () => UserApiToken.Create(userId, "Token", "spk_live_1234567", new string('a', 64), new[] { McpScopes.CodexRead }, expiresAtUtc: now.AddMinutes(-1), createdAtUtc: now);
        pastExpiry.Should().Throw<ArgumentException>();

        var token = UserApiToken.Create(userId, "  My Token  ", "spk_live_1234567", new string('A', 64), new[] { McpScopes.NotesRead, McpScopes.CodexRead }, expiresAtUtc: now.AddDays(7), createdAtUtc: now);
        token.Name.Should().Be("My Token");
        token.TokenHash.Should().Be(new string('a', 64));
        token.IsActive(now.AddDays(1)).Should().BeTrue();
        token.IsActive(now.AddDays(7)).Should().BeFalse();

        token.Revoke(now.AddHours(2));
        token.IsActive(now.AddHours(3)).Should().BeFalse();
        token.RevokedAtUtc.Should().Be(now.AddHours(2));
    }

    [Fact]
    public async Task CreateTokenAsync_GeneratesSpkLiveSecretAndPersistsSha256HashOnly()
    {
        var repo = Substitute.For<IApiTokenRepository>();
        var jwt = Substitute.For<IJwtTokenService>();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
        var service = new ApiTokenService(repo, jwt, NullLogger<ApiTokenService>.Instance, time);

        UserApiToken? captured = null;
        await repo.AddAsync(Arg.Do<UserApiToken>(t => captured = t), Arg.Any<CancellationToken>());

        var userId = Guid.NewGuid();
        var request = new CreateApiTokenRequestDto("Cursor IDE", new[] { McpScopes.NotesWrite, McpScopes.CodexRead }, ExpiresInDays: 30);

        var result = await service.CreateTokenAsync(userId, request, CancellationToken.None);

        result.PlainTextToken.Should().StartWith(McpScopes.TokenPrefix);
        result.PlainTextToken.Length.Should().BeGreaterThan(McpScopes.TokenPrefix.Length + 30);

        captured.Should().NotBeNull();
        captured!.UserId.Should().Be(userId);
        captured.TokenPrefix.Should().Be(result.PlainTextToken[..16]);
        captured.TokenHash.Should().Be(service.ComputeHash(result.PlainTextToken));
        captured.TokenHash.Should().NotContain(result.PlainTextToken);
        captured.ExpiresAtUtc.Should().Be(time.GetUtcNow().UtcDateTime.AddDays(30));
        captured.GetScopeList().Should().Equal(McpScopes.CodexRead, McpScopes.NotesWrite);

        await repo.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ValidateTokenAsync_RejectsMalformedRevokedExpiredAndUnknownTokens()
    {
        var repo = Substitute.For<IApiTokenRepository>();
        var jwt = Substitute.For<IJwtTokenService>();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
        var service = new ApiTokenService(repo, jwt, NullLogger<ApiTokenService>.Instance, time);

        // 1. Malformed prefix
        var malformed = await service.ValidateTokenAsync("eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.invalid");
        malformed.IsValid.Should().BeFalse();
        malformed.FailureReason.Should().Be("MalformedToken");

        // 2. Unknown token
        var unknownRaw = $"{McpScopes.TokenPrefix}ABCDEFGHIJKLMNOPQRSTUVWXYZ123456";
        repo.GetByHashWithUserAsync(service.ComputeHash(unknownRaw), Arg.Any<CancellationToken>())
            .Returns((UserApiToken?)null);
        var unknown = await service.ValidateTokenAsync(unknownRaw);
        unknown.IsValid.Should().BeFalse();
        unknown.FailureReason.Should().Be("TokenNotFound");

        // 3. Revoked token
        var user = ApplicationUser.CreateConventional("hero@sparnarok.dnd", "hash", "Hero");
        var revokedRaw = $"{McpScopes.TokenPrefix}REVOKED_TOKEN_SECRET_VALUE_123456";
        var revokedEntity = UserApiToken.Create(user.Id, "Revoked", revokedRaw[..16], service.ComputeHash(revokedRaw), new[] { McpScopes.CodexRead }, createdAtUtc: time.GetUtcNow().UtcDateTime);
        typeof(UserApiToken).GetProperty(nameof(UserApiToken.User))!.SetValue(revokedEntity, user);
        revokedEntity.Revoke(time.GetUtcNow().UtcDateTime);

        repo.GetByHashWithUserAsync(revokedEntity.TokenHash, Arg.Any<CancellationToken>()).Returns(revokedEntity);
        var revokedResult = await service.ValidateTokenAsync(revokedRaw);
        revokedResult.IsValid.Should().BeFalse();
        revokedResult.FailureReason.Should().Be("TokenRevoked");

        // 4. Expired token
        var expiredRaw = $"{McpScopes.TokenPrefix}EXPIRED_TOKEN_SECRET_VALUE_123456";
        var expiredEntity = UserApiToken.Create(
            user.Id,
            "Expired",
            expiredRaw[..16],
            service.ComputeHash(expiredRaw),
            new[] { McpScopes.CodexRead },
            expiresAtUtc: time.GetUtcNow().UtcDateTime.AddHours(1),
            createdAtUtc: time.GetUtcNow().UtcDateTime);
        typeof(UserApiToken).GetProperty(nameof(UserApiToken.User))!.SetValue(expiredEntity, user);

        time.Advance(TimeSpan.FromHours(2));
        repo.GetByHashWithUserAsync(expiredEntity.TokenHash, Arg.Any<CancellationToken>()).Returns(expiredEntity);

        var expiredResult = await service.ValidateTokenAsync(expiredRaw);
        expiredResult.IsValid.Should().BeFalse();
        expiredResult.FailureReason.Should().Be("TokenExpired");
    }

    [Fact]
    public async Task ValidateTokenAsync_StripsAdminScopeInRealTimeWhenUserIsNoLongerAdmin()
    {
        var repo = Substitute.For<IApiTokenRepository>();
        var jwt = Substitute.For<IJwtTokenService>();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
        var service = new ApiTokenService(repo, jwt, NullLogger<ApiTokenService>.Instance, time);

        var user = ApplicationUser.CreateConventional("former-admin@sparnarok.dnd", "hash", "Former Admin");
        var rawToken = $"{McpScopes.TokenPrefix}DEMOTED_ADMIN_SECRET_VALUE_123456";
        var entity = UserApiToken.Create(
            user.Id,
            "Former Admin PAT",
            rawToken[..16],
            service.ComputeHash(rawToken),
            new[] { McpScopes.CodexRead, McpScopes.CatalogAdmin },
            createdAtUtc: time.GetUtcNow().UtcDateTime);
        typeof(UserApiToken).GetProperty(nameof(UserApiToken.User))!.SetValue(entity, user);

        repo.GetByHashWithUserAsync(entity.TokenHash, Arg.Any<CancellationToken>()).Returns(entity);
        jwt.IsAdminEmail(user.Email).Returns(false);

        var validation = await service.ValidateTokenAsync(rawToken);

        validation.IsValid.Should().BeTrue();
        validation.IsAdmin.Should().BeFalse();
        validation.EffectiveScopes.Should().Equal(McpScopes.CodexRead);
        entity.LastUsedAtUtc.Should().Be(time.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public void CreateApiTokenRequestValidator_ValidatesAllErrorPaths()
    {
        var validator = new CreateApiTokenRequestValidator();

        validator.Validate(new CreateApiTokenRequestDto("", new[] { McpScopes.CodexRead })).IsValid.Should().BeFalse();
        validator.Validate(new CreateApiTokenRequestDto("A", new[] { McpScopes.CodexRead })).IsValid.Should().BeFalse();
        validator.Validate(new CreateApiTokenRequestDto(new string('X', 101), new[] { McpScopes.CodexRead })).IsValid.Should().BeFalse();
        validator.Validate(new CreateApiTokenRequestDto("Valid Name", Array.Empty<string>())).IsValid.Should().BeFalse();
        validator.Validate(new CreateApiTokenRequestDto("Valid Name", new[] { "invalid:scope" })).IsValid.Should().BeFalse();
        validator.Validate(new CreateApiTokenRequestDto("Valid Name", new[] { McpScopes.CodexRead }, ExpiresInDays: 0)).IsValid.Should().BeFalse();
        validator.Validate(new CreateApiTokenRequestDto("Valid Name", new[] { McpScopes.CodexRead }, ExpiresInDays: 366)).IsValid.Should().BeFalse();

        validator.Validate(new CreateApiTokenRequestDto("Valid Token", new[] { McpScopes.CodexRead, McpScopes.NotesWrite }, ExpiresInDays: 90)).IsValid.Should().BeTrue();
    }

    [Fact]
    public void ClaimsPrincipalExtensions_CorrectlyEvaluatesPatAndJwtScopes()
    {
        var tokenId = Guid.NewGuid();
        var patPrincipal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(McpScopes.AuthMethodClaimType, McpScopes.PatAuthMethod),
            new Claim(McpScopes.TokenIdClaimType, tokenId.ToString()),
            new Claim(McpScopes.ClaimType, McpScopes.NotesRead),
            new Claim(McpScopes.ClaimType, McpScopes.CatalogAdmin)
        }, "ApiToken"));

        patPrincipal.IsApiTokenAuth().Should().BeTrue();
        patPrincipal.GetApiTokenId().Should().Be(tokenId);
        patPrincipal.HasMcpScope(McpScopes.NotesRead).Should().BeTrue();
        patPrincipal.HasMcpScope(McpScopes.NotesWrite).Should().BeFalse();
        // Sin rol Admin, incluso si el claim existe no debe habilitar catalog:admin
        patPrincipal.HasMcpScope(McpScopes.CatalogAdmin).Should().BeFalse();

        var jwtAdmin = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, "Admin")
        }, "Bearer"));

        jwtAdmin.IsApiTokenAuth().Should().BeFalse();
        jwtAdmin.HasMcpScope(McpScopes.NotesWrite).Should().BeTrue();
        jwtAdmin.HasMcpScope(McpScopes.CatalogAdmin).Should().BeTrue();
    }
}
