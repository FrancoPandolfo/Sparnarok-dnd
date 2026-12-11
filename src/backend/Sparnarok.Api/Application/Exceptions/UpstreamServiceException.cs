namespace Sparnarok.Api.Application.Exceptions;

/// <summary>
/// Excepción tipada para fallos de servicios externos (Open5e, D&amp;D 5e API, etc.),
/// mapeada por <c>GlobalExceptionHandler</c> a <c>502 Bad Gateway</c> o <c>503 Service Unavailable</c>.
/// </summary>
public sealed class UpstreamServiceException : Exception
{
    public string ServiceName { get; }
    public int StatusCode { get; }

    public UpstreamServiceException(
        string serviceName,
        string message,
        int statusCode = StatusCodes.Status502BadGateway,
        Exception? innerException = null)
        : base(message, innerException)
    {
        ServiceName = serviceName;
        StatusCode = statusCode;
    }
}
