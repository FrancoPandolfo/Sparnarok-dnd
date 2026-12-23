using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sparnarok.Api.Domain.Entities;

namespace Sparnarok.Api.Infrastructure.Persistence.Configurations;

/// <summary>
/// Configuración Fluent API para la entidad <see cref="CreatureCustomEffect"/>.
/// </summary>
public class CreatureCustomEffectConfiguration : IEntityTypeConfiguration<CreatureCustomEffect>
{
    public void Configure(EntityTypeBuilder<CreatureCustomEffect> builder)
    {
        builder.ToTable("CreatureCustomEffects");

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.Property(e => e.CreatureId).IsRequired();

        builder.Property(e => e.Name)
            .HasMaxLength(CreatureCustomEffect.MaxNameLength)
            .IsRequired();

        builder.Property(e => e.Kind)
            .HasMaxLength(40)
            .IsRequired();

        builder.Property(e => e.Description)
            .HasMaxLength(CreatureCustomEffect.MaxDescriptionLength)
            .IsRequired();

        builder.Property(e => e.IsActive)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(e => e.ExhaustionOnEnd)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(e => e.TurnTrigger)
            .HasMaxLength(30)
            .HasDefaultValue("None")
            .IsRequired();

        builder.Property(e => e.TriggerEffectType)
            .HasMaxLength(30)
            .HasDefaultValue("None")
            .IsRequired();

        builder.Property(e => e.TriggerFormula)
            .HasMaxLength(CreatureCustomEffect.MaxFormulaLength)
            .IsRequired(false);

        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.UpdatedAt).IsRequired();

        builder.HasOne(e => e.Creature)
            .WithMany()
            .HasForeignKey(e => e.CreatureId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(e => new { e.CreatureId, e.IsActive })
            .HasDatabaseName("IX_CreatureCustomEffects_CreatureId_IsActive");

        builder.HasIndex(e => new { e.CreatureId, e.TurnTrigger })
            .HasDatabaseName("IX_CreatureCustomEffects_CreatureId_TurnTrigger");
    }
}
