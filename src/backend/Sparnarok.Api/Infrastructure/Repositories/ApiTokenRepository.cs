using Microsoft.EntityFrameworkCore;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.Api.Infrastructure.Repositories;

/// <summary>
/// Implementación Entity Framework Core de <see cref="IApiTokenRepository"/>.
/// </summary>
public class ApiTokenRepository : IApiTokenRepository
{
    private readonly SparnarokDbContext _context;

    public ApiTokenRepository(SparnarokDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<UserApiToken>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.UserApiTokens
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.CreatedAtUtc)
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<UserApiToken?> GetByIdAndUserIdAsync(Guid tokenId, Guid userId, CancellationToken ct = default)
    {
        return await _context.UserApiTokens
            .FirstOrDefaultAsync(t => t.Id == tokenId && t.UserId == userId, ct);
    }

    /// <inheritdoc />
    public async Task<UserApiToken?> GetByHashWithUserAsync(string tokenHash, CancellationToken ct = default)
    {
        return await _context.UserApiTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);
    }

    /// <inheritdoc />
    public async Task<int> CountActiveByUserIdAsync(Guid userId, DateTime utcNow, CancellationToken ct = default)
    {
        return await _context.UserApiTokens
            .AsNoTracking()
            .CountAsync(
                t => t.UserId == userId &&
                     t.RevokedAtUtc == null &&
                     (t.ExpiresAtUtc == null || t.ExpiresAtUtc > utcNow),
                ct);
    }

    /// <inheritdoc />
    public async Task AddAsync(UserApiToken token, CancellationToken ct = default)
    {
        await _context.UserApiTokens.AddAsync(token, ct);
    }

    /// <inheritdoc />
    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
    }
}
