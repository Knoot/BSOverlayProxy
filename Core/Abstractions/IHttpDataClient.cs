using System;
using System.Threading;
using System.Threading.Tasks;

namespace BSOverlayProxy.Core.Abstractions
{
    internal interface IHttpDataClient
    {
        Task<HttpDataResponse> GetAsync(Uri uri, CancellationToken cancellationToken);
    }

    internal sealed class HttpDataResponse
    {
        internal HttpDataResponse(int statusCode, string content, string contentType = "application/json")
        {
            StatusCode = statusCode;
            Content = content;
            ContentType = contentType;
        }

        internal int StatusCode { get; }
        internal string Content { get; }
        internal string ContentType { get; }
    }
}
