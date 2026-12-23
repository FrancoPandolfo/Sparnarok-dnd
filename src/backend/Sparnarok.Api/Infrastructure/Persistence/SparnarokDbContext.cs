using Microsoft.EntityFrameworkCore;
using Sparnarok.Api.Domain.Entities;
using Action = Sparnarok.Api.Domain.Entities.Action;

namespace Sparnarok.Api.Infrastructure.Persistence;

/// <summary>
/// Contexto principal de Entity Framework Core para la persistencia relacional en PostgreSQL.
/// </summary>
public class SparnarokDbContext : DbContext
{
    /// <summary>
    /// Conjunto de datos para las criaturas del mundo de D&amp;D 5e.
    /// </summary>
    public DbSet<Creature> Creatures => Set<Creature>();

    /// <summary>
    /// Conjunto de datos para las acciones y ataques tácticos.
    /// </summary>
    public DbSet<Action> Actions => Set<Action>();

    /// <summary>
    /// Conjunto de datos para las propiedades de maestría de armas (Weapon Mastery 2024).
    /// </summary>
    public DbSet<WeaponMastery> WeaponMasteries => Set<WeaponMastery>();

    /// <summary>
    /// Conjunto de datos para las armas canónicas y homebrew ingeridas en el sistema.
    /// </summary>
    public DbSet<Weapon> Weapons => Set<Weapon>();

    /// <summary>
    /// Conjunto de datos para las armaduras y escudos de D&amp;D 5e ingeridos en el sistema.
    /// </summary>
    public DbSet<Armor> Armors => Set<Armor>();

    /// <summary>
    /// Conjunto de datos para los usuarios federados mediante autenticación social (Google OAuth2).
    /// </summary>
    public DbSet<ApplicationUser> Users => Set<ApplicationUser>();

    /// <summary>
    /// Conjunto de datos para los grupos estructurados de héroes (Parties) guardados por los usuarios.
    /// </summary>
    public DbSet<Party> Parties => Set<Party>();

    /// <summary>
    /// Conjunto de datos para los encuentros tácticos de monstruos guardados por los usuarios.
    /// </summary>
    public DbSet<Encounter> Encounters => Set<Encounter>();

    /// <summary>
    /// Conjunto de datos para los objetos y equipo en los alijos compartidos de las Parties (Collaborative Party Stash).
    /// </summary>
    public DbSet<StashItem> StashItems => Set<StashItem>();

    /// <summary>
    /// Conjunto de datos para los trabajos de fabricación en tiempo de descanso (Downtime Crafting).
    /// </summary>
    public DbSet<CraftingQueueItem> CraftingQueueItems => Set<CraftingQueueItem>();

    /// <summary>
    /// Conjunto de datos para los registros de auditoría de actividad del alijo y tesoro (Stash Activity Log).
    /// </summary>
    public DbSet<StashActivityLog> StashActivityLogs => Set<StashActivityLog>();

    /// <summary>
    /// Conjunto de datos para las notas de sesión y apuntes de campaña de las Parties (Session Notes).
    /// </summary>
    public DbSet<SessionNote> SessionNotes => Set<SessionNote>();

    /// <summary>
    /// Conjunto de datos para los miembros y roles de usuarios dentro de las Parties (Party Members, Fase 3.7).
    /// </summary>
    public DbSet<PartyMember> PartyMembers => Set<PartyMember>();

    /// <summary>
    /// Conjunto de datos para los Personal Access Tokens (PAT) con scopes granulares para el Servidor MCP (ADR-0022).
    /// </summary>
    public DbSet<UserApiToken> UserApiTokens => Set<UserApiToken>();

    /// <summary>
    /// Conjunto de datos para las entradas del Diario de Campaña compartido de cada Party.
    /// </summary>
    public DbSet<CampaignJournalEntry> CampaignJournalEntries => Set<CampaignJournalEntry>();

    /// <summary>
    /// Conjunto de datos para los efectos custom de campaña por criatura (Exaltaciones, Lingering Injuries, Turn Triggers).
    /// </summary>
    public DbSet<CreatureCustomEffect> CreatureCustomEffects => Set<CreatureCustomEffect>();


    /// <summary>
    /// Inicializa una nueva instancia de <see cref="SparnarokDbContext"/>.
    /// </summary>
    /// <param name="options">Opciones de configuración del contexto.</param>
    public SparnarokDbContext(DbContextOptions<SparnarokDbContext> options)
        : base(options)
    {
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Aplica automáticamente todas las clases de configuración IEntityTypeConfiguration del ensamblado
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SparnarokDbContext).Assembly);
    }
}
