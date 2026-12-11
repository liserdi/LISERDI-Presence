using System.Net;

namespace Liserdi.Presence.Aion2.Services;

public sealed class Aion2ApiException : Exception
{
    public Aion2ApiException(string message, HttpStatusCode? statusCode = null, Uri? requestUri = null, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        RequestUri = requestUri;
    }

    public HttpStatusCode? StatusCode { get; }
    public Uri? RequestUri { get; }
}
