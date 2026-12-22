using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace BSOverlayProxy.Core.Proxy
{
    internal sealed class ImageProxy : IDisposable
    {
        internal const int MaxImageBytes = 5 * 1024 * 1024;
        private const int MaxCacheBytes = 24 * 1024 * 1024;
        private const int MaxCacheEntries = 64;
        private const int MaxDownloadsPerMinute = 60;

        private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
        {
            "cdn.assets.beatleader.xyz", "cdn.assets.beatleader.com",
            "cdn.beatleader.xyz", "cdn.beatleader.com",
            "scoresaber.com", "cdn.scoresaber.com",
            "cdn.beatsaver.com", "cfcdn.beatsaver.com", "eu.cdn.beatsaver.com", "r2cdn.beatsaver.com",
            "avatars.steamstatic.com", "avatars.akamai.steamstatic.com",
            "avatars.cloudflare.steamstatic.com"
        };

        private readonly HttpClient _client = new(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseDefaultCredentials = false
        });
        private readonly SemaphoreSlim _concurrency = new(2, 2);
        private readonly object _gate = new();
        private readonly Dictionary<string, ImageResponse> _cache = new();
        private readonly Queue<string> _cacheOrder = new();
        private readonly Queue<DateTimeOffset> _requests = new();
        private int _cacheBytes;

        internal static bool TryResolve(string? rawUrl, out Uri upstream)
        {
            upstream = null!;
            if (string.IsNullOrWhiteSpace(rawUrl) || rawUrl!.Length > 4096 ||
                !Uri.TryCreate(rawUrl, UriKind.Absolute, out Uri candidate) ||
                candidate.Scheme != Uri.UriSchemeHttps || !candidate.IsDefaultPort ||
                !string.IsNullOrEmpty(candidate.UserInfo) || !string.IsNullOrEmpty(candidate.Fragment) ||
                !AllowedHosts.Contains(candidate.IdnHost))
                return false;
            upstream = candidate;
            return true;
        }

        internal async Task<ImageResponse?> GetAsync(Uri upstream)
        {
            string key = upstream.AbsoluteUri;
            lock (_gate)
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                if (_cache.TryGetValue(key, out ImageResponse cached) && cached.ExpiresAt > now)
                    return cached;

                while (_requests.Count > 0 && now - _requests.Peek() >= TimeSpan.FromMinutes(1))
                    _requests.Dequeue();

                if (_requests.Count >= MaxDownloadsPerMinute || !_concurrency.Wait(0))
                    return null;

                _requests.Enqueue(now);
            }

            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                ImageResponse result = await DownloadAsync(upstream, timeout.Token).ConfigureAwait(false);
                lock (_gate)
                {
                    // Concurrent downloads of the same URL may finish in either order.
                    if (_cache.TryGetValue(key, out ImageResponse previous))
                    {
                        _cacheBytes -= previous.Body.Length;
                        _cache[key] = result;
                    }
                    else
                    {
                        _cache.Add(key, result);
                        _cacheOrder.Enqueue(key);
                    }
                    _cacheBytes += result.Body.Length;
                    while (_cache.Count > MaxCacheEntries || _cacheBytes > MaxCacheBytes)
                    {
                        string evicted = _cacheOrder.Dequeue();
                        _cacheBytes -= _cache[evicted].Body.Length;
                        _cache.Remove(evicted);
                    }
                }
                return result;
            }
            finally
            {
                _concurrency.Release();
            }
        }

        private async Task<ImageResponse> DownloadAsync(Uri upstream, CancellationToken cancellationToken)
        {
            for (int redirect = 0; redirect <= 3; redirect++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, upstream);
                request.Headers.Accept.ParseAdd("image/png, image/jpeg, image/webp, image/gif");
                using HttpResponseMessage response = await _client.SendAsync(
                    request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

                int status = (int)response.StatusCode;
                if (status == 301 || status == 302 || status == 303 || status == 307 || status == 308)
                {
                    Uri? location = response.Headers.Location;
                    if (redirect == 3 || location == null ||
                        !Uri.TryCreate(upstream, location, out Uri target) ||
                        !TryResolve(target.AbsoluteUri, out upstream))
                        throw new InvalidOperationException("Image redirect is not allowed.");
                    continue;
                }

                if (status != 200)
                    throw new InvalidOperationException("Image upstream did not return 200.");

                string type = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
                if (!IsAllowedType(type) || response.Content.Headers.ContentLength > MaxImageBytes)
                    throw new InvalidOperationException("Image type or size is not allowed.");

                using Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using var buffer = new MemoryStream();
                var chunk = new byte[8192];
                int read;
                while ((read = await stream.ReadAsync(chunk, 0, chunk.Length, cancellationToken).ConfigureAwait(false)) != 0)
                {
                    if (buffer.Length + read > MaxImageBytes)
                        throw new InvalidOperationException("Image exceeds the size limit.");
                    buffer.Write(chunk, 0, read);
                }

                byte[] bytes = buffer.ToArray();
                if (!MatchesSignature(type, bytes))
                    throw new InvalidOperationException("Image signature does not match the content type.");

                return new ImageResponse(bytes, type, DateTimeOffset.UtcNow.AddMinutes(15));
            }

            throw new InvalidOperationException("Too many redirects.");
        }

        private static bool IsAllowedType(string type) =>
            type == "image/png" || type == "image/jpeg" || type == "image/webp" || type == "image/gif";

        internal static bool MatchesSignature(string type, byte[] bytes)
        {
            switch (type)
            {
                case "image/png":
                    return StartsWith(bytes, 0, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A);
                case "image/jpeg":
                    return StartsWith(bytes, 0, 0xFF, 0xD8, 0xFF);
                case "image/gif":
                    return StartsWith(bytes, 0, 71, 73, 70, 56, 55, 97) ||
                        StartsWith(bytes, 0, 71, 73, 70, 56, 57, 97);
                case "image/webp":
                    return StartsWith(bytes, 0, 82, 73, 70, 70) &&
                        StartsWith(bytes, 8, 87, 69, 66, 80);
                default:
                    return false;
            }
        }

        private static bool StartsWith(byte[] bytes, int offset, params byte[] signature)
        {
            if (bytes.Length < offset + signature.Length) return false;
            for (int i = 0; i < signature.Length; i++)
                if (bytes[offset + i] != signature[i]) return false;
            return true;
        }

        public void Dispose()
        {
            _client.Dispose();
        }

        internal sealed class ImageResponse
        {
            internal ImageResponse(byte[] body, string contentType, DateTimeOffset expiresAt)
            {
                Body = body;
                ContentType = contentType;
                ExpiresAt = expiresAt;
            }

            internal byte[] Body { get; }
            internal string ContentType { get; }
            internal DateTimeOffset ExpiresAt { get; }
        }
    }
}
