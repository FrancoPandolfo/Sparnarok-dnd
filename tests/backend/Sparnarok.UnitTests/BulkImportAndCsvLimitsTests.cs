using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Sparnarok.Api.Application.DTOs;
using Sparnarok.Api.Application.Exceptions;
using Sparnarok.Api.Infrastructure.Persistence;
using Sparnarok.Api.Infrastructure.Services;
using Xunit;

namespace Sparnarok.UnitTests;

/// <summary>
/// Pruebas unitarias de límites de seguridad en streaming CSV (tope de 5,000 filas)
/// y procesamiento por bloques de 250 filas en <see cref="WeaponIngestionService"/>.
/// </summary>
public class BulkImportAndCsvLimitsTests
{
    [Fact]
    public async Task CsvParserService_ThrowsCsvRowLimitExceededException_WhenExceedingMaxRows()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Name,Damage,DamageType,Properties,Weight,Cost");
        for (int i = 1; i <= CsvParserService.MaxRowsPerFile + 1; i++)
        {
            sb.AppendLine($"Sword {i},1d8,Slashing,Versatile,3,15 gp");
        }

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(sb.ToString()));
        var parser = new CsvParserService();

        Func<Task> act = () => parser.ParseCsvAsync<WeaponCsvRecord, WeaponCsvClassMap>(stream);
        var ex = await act.Should().ThrowAsync<CsvRowLimitExceededException>();
        ex.Which.MaxRows.Should().Be(CsvParserService.MaxRowsPerFile);
    }

    [Fact]
    public async Task WeaponIngestionService_ProcessesMultiple250RowChunksIdempotently()
    {
        var options = new DbContextOptionsBuilder<SparnarokDbContext>()
            .UseInMemoryDatabase($"weapon-chunks-{Guid.NewGuid():N}")
            .Options;

        await using var db = new SparnarokDbContext(options);
        var parser = new CsvParserService();
        var service = new WeaponIngestionService(parser, db);

        const int totalWeapons = 300; // > 250 -> ejercita 2 chunks (250 + 50)
        var sb = new StringBuilder();
        sb.AppendLine("Name,Damage,DamageType,Properties,Weight,Cost");
        for (int i = 1; i <= totalWeapons; i++)
        {
            sb.AppendLine($"Chunk Blade {i},1d8,Slashing,Martial,3,15 gp");
        }

        await using var stream1 = new MemoryStream(Encoding.UTF8.GetBytes(sb.ToString()));
        var firstResult = await service.IngestWeaponsAsync(stream1);

        firstResult.TotalProcessed.Should().Be(totalWeapons);
        firstResult.Inserted.Should().Be(totalWeapons);
        firstResult.Updated.Should().Be(0);
        firstResult.Errors.Should().BeEmpty();
        (await db.Weapons.CountAsync()).Should().Be(totalWeapons);

        // Segunda ingesta idempotente debe actualizar los 300 sin duplicar
        await using var stream2 = new MemoryStream(Encoding.UTF8.GetBytes(sb.ToString()));
        var secondResult = await service.IngestWeaponsAsync(stream2);

        secondResult.Inserted.Should().Be(0);
        secondResult.Updated.Should().Be(totalWeapons);
        (await db.Weapons.CountAsync()).Should().Be(totalWeapons);
    }
}
