using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Infrastructure.Persistence.Configurations;

/// <summary>
/// Configuración relacional Fluent API para la entidad <see cref="UserApiToken"/>.
/// </summary>
public class UserApiTokenConfiguration : IEntityTypeConfiguration<UserApiToken>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserApiToken> builder)
    {
        builder.ToTable("UserApiTokens");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.UserId)
            .IsRequired();

        builder.Property(t => t.Name)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(t => t.TokenPrefix)
            .HasMaxLength(24)
            .IsRequired();

        builder.Property(t => t.TokenHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.HasIndex(t => t.TokenHash)
            .IsUnique();

        builder.HasIndex(t => new { t.UserId, t.RevokedAtUtc });

        builder.Property(t => t.Scopes)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(t => t.CreatedAtUtc)
            .IsRequired();

        builder.Property(t => t.ExpiresAtUtc)
            .IsRequired(false);

        builder.Property(t => t.LastUsedAtUtc)
            .IsRequired(false);

        builder.Property(t => t.RevokedAtUtc)
            .IsRequired(false);

        builder.HasOne(t => t.User)
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
