using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BSOverlayProxy.Core.Abstractions;

namespace BSOverlayProxy.Core.Proxy
{
    internal sealed class SystemHttpDataClient : IHttpDataClient, IDisposable
    {
        private readonly HttpClient _client;
        private readonly int _maxResponseBytes;

        internal SystemHttpDataClient(int maxResponseBytes = 2 * 1024 * 1024)
        {
            _maxResponseBytes = maxResponseBytes;
            _client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false });
            _client.DefaultRequestHeaders.UserAgent.ParseAdd("BSOverlayProxy/0.3.0");
        }

        public async Task<HttpDataResponse> GetAsync(Uri uri, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using HttpResponseMessage response = await _client.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            using Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            while (true)
            {
                int read = await stream.ReadAsync(chunk, 0, chunk.Length, cancellationToken).ConfigureAwait(false);
                if (read == 0) break;
                if (buffer.Length + read > _maxResponseBytes)
                    throw new InvalidOperationException("Upstream response exceeds the configured size limit.");
                buffer.Write(chunk, 0, read);
            }

            string content = Encoding.UTF8.GetString(buffer.ToArray());
            string contentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
            return new HttpDataResponse((int)response.StatusCode, content, contentType);
        }

        public void Dispose() => _client.Dispose();
    }
}
