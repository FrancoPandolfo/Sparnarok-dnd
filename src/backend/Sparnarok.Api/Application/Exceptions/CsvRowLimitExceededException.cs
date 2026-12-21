namespace Sparnarok.Api.Application.Exceptions;

/// <summary>
/// Excepción lanzada durante el streaming de CSV cuando un archivo excede el tope máximo de filas permitido por seguridad.
/// </summary>
public sealed class CsvRowLimitExceededException : Exception
{
    public int MaxRows { get; }

    public CsvRowLimitExceededException(int maxRows)
        : base($"El archivo CSV excede el límite máximo permitido de {maxRows} filas.")
    {
        MaxRows = maxRows;
    }
}
