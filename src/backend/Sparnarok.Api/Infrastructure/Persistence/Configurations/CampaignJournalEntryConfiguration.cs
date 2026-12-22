using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Infrastructure.Persistence.Configurations;

/// <summary>
/// Configuración Fluent API para <see cref="CampaignJournalEntry"/> con índices compuestos de rendimiento y RLS.
/// </summary>
public class CampaignJournalEntryConfiguration : IEntityTypeConfiguration<CampaignJournalEntry>
{
    public void Configure(EntityTypeBuilder<CampaignJournalEntry> builder)
    {
        builder.ToTable("CampaignJournalEntries");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.PartyId).IsRequired();
        builder.Property(e => e.AuthorUserId).IsRequired();

        builder.Property(e => e.Category)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(e => e.Title)
            .IsRequired()
            .HasMaxLength(CampaignJournalEntry.MaxTitleLength);

        builder.Property(e => e.ContentMarkdown)
            .IsRequired()
            .HasMaxLength(CampaignJournalEntry.MaxContentLength);

        builder.Property(e => e.Status)
            .IsRequired()
            .HasMaxLength(32)
            .HasDefaultValue("Active");

        builder.Property(e => e.IsVisibleToPlayers)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(e => e.Tags)
            .HasMaxLength(CampaignJournalEntry.MaxTagsLength)
            .IsRequired(false);

        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.UpdatedAt).IsRequired();

        builder.HasIndex(e => new { e.PartyId, e.IsVisibleToPlayers, e.Category });
        builder.HasIndex(e => new { e.PartyId, e.UpdatedAt });
        builder.HasIndex(e => new { e.PartyId, e.AuthorUserId });

        builder.HasOne(e => e.AuthorUser)
            .WithMany()
            .HasForeignKey(e => e.AuthorUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
