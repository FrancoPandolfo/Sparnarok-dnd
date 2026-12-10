using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Domain.Enums;
using Sparnarok.Api.Domain.ValueObjects;
using Sparnarok.Api.Infrastructure.Persistence;

namespace Sparnarok.UnitTests;

public class DataSeederTests
{
    [Fact]
    public void SeedInitialData_WhenCreaturesAlreadyExistButWeaponsEmpty_StillSeedsCanonicalWeaponsIdempotently()
    {
        var options = new DbContextOptionsBuilder<SparnarokDbContext>()
            .UseInMemoryDatabase($"seeder-weapons-{Guid.NewGuid()}")
            .Options;

        using var db = new SparnarokDbContext(options);

        // Simula una base de datos ya existente (ej. Render) que tiene criaturas pero 0 armas
        db.Creatures.Add(new Creature(
            "Existing Goblin",
            CreatureSize.Small,
            CreatureType.Humanoid,
            "Neutral Evil",
            0.25,
            30,
            new AbilityScores(8, 14, 10, 10, 8, 8),
            new HitPoints(7, 7),
            new ArmorClass(15, 0, false)));
        db.SaveChanges();

        DataSeeder.SeedInitialData(db);
        var countAfterFirst = db.Weapons.Count();

        DataSeeder.SeedInitialData(db);
        var countAfterSecond = db.Weapons.Count();

        countAfterFirst.Should().BeGreaterThanOrEqualTo(5);
        countAfterSecond.Should().Be(countAfterFirst);
        db.Weapons.Any(w => w.Id == Guid.Parse("d0000001-0000-0000-0000-000000000001") && w.Name == "Longsword")
            .Should().BeTrue();
    }
}
