using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using Sparnarok.Api.Application.Exceptions;
using Sparnarok.Api.Application.Interfaces;

namespace Sparnarok.Api.Infrastructure.Services;

/// <summary>
/// Implementación genérica y resiliente para el parseo de archivos CSV basada en <see cref="CsvReader"/>.
/// Aplica un tope estricto de filas durante el streaming para evitar agotamiento de memoria (DoS).
/// </summary>
public class CsvParserService : ICsvParserService
{
    /// <summary>Límite máximo de filas de datos permitidas en un único archivo CSV.</summary>
    public const int MaxRowsPerFile = 5_000;

    /// <inheritdoc />
    public async Task<IReadOnlyList<TRecord>> ParseCsvAsync<TRecord, TMap>(
        Stream stream,
        CancellationToken cancellationToken = default)
        where TMap : ClassMap<TRecord>
    {
        ArgumentNullException.ThrowIfNull(stream);

        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            TrimOptions = TrimOptions.Trim,
            HeaderValidated = null,
            MissingFieldFound = null,
            BadDataFound = null,
            PrepareHeaderForMatch = args => args.Header.Trim(),
        };

        using var reader = new StreamReader(stream, leaveOpen: true);
        using var csv = new CsvReader(reader, config);

        csv.Context.RegisterClassMap<TMap>();

        var records = new List<TRecord>();
        await foreach (var record in csv.GetRecordsAsync<TRecord>(cancellationToken))
        {
            if (record is not null)
            {
                if (records.Count >= MaxRowsPerFile)
                {
                    throw new CsvRowLimitExceededException(MaxRowsPerFile);
                }
                records.Add(record);
            }
        }

        return records;
    }
}
