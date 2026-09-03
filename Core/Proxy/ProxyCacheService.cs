using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using BSOverlayProxy.Core.Abstractions;
using BSOverlayProxy.Core.Caching;

namespace BSOverlayProxy.Core.Proxy
{
    internal sealed class ProxyCacheService : IDisposable
    {
        private static readonly TimeSpan NegativeTtl = TimeSpan.FromMinutes(2);
        private readonly ProxyUrlPolicy _urls;
        private readonly IHttpDataClient _http;
        private readonly IClock _clock;
        private readonly MemoryDataCache<string, CachedResponse> _cache;
        private readonly ConcurrentDictionary<string, Lazy<Task<ProxyResult>>> _inflight = new();
        private readonly ConcurrentDictionary<string, FailureState> _failures = new();
        private readonly SemaphoreSlim _concurrency;
        private readonly TimeSpan _timeout;
        private readonly int _maxResponseBytes;

        internal ProxyCacheService(ProxyUrlPolicy urls, IHttpDataClient http, IClock? clock = null,
            int maxConcurrency = 4, TimeSpan? timeout = null, int maxResponseBytes = 2 * 1024 * 1024)
        {
            if (maxConcurrency < 1) throw new ArgumentOutOfRangeException(nameof(maxConcurrency));
            if (maxResponseBytes < 1) throw new ArgumentOutOfRangeException(nameof(maxResponseBytes));
            _urls = urls;
            _http = http;
            _clock = clock ?? SystemClock.Instance;
            _cache = new MemoryDataCache<string, CachedResponse>(_clock);
            _concurrency = new SemaphoreSlim(maxConcurrency, maxConcurrency);
            _timeout = timeout ?? TimeSpan.FromSeconds(10);
            _maxResponseBytes = maxResponseBytes;
        }

        internal Task<ProxyResult> GetAsync(string rawUrl, CancellationToken cancellationToken = default)
        {
            if (!_urls.TryResolve(rawUrl, out Uri upstream))
                throw new ArgumentException("Proxy URL is not allowlisted.");

            string key = upstream.AbsoluteUri;
            DateTimeOffset now = _clock.UtcNow;
            if (_cache.TryGetFresh(key, now, out CachedResponse cached))
                return Task.FromResult(ToResult(upstream, cached, false));
            if (_failures.TryGetValue(key, out FailureState failure) && failure.RetryAt > now)
            {
                if (_cache.TryGetAny(key, out CachedResponse stale, out _))
                    return Task.FromResult(ToResult(upstream, stale, true));
                return Task.FromException<ProxyResult>(
                    new InvalidOperationException("Upstream retry is delayed by backoff."));
            }

            Lazy<Task<ProxyResult>> operation = _inflight.GetOrAdd(key, _ =>
                new Lazy<Task<ProxyResult>>(() => FetchAsync(upstream, key, cancellationToken),
                    LazyThreadSafetyMode.ExecutionAndPublication));
            return AwaitAndRemoveAsync(key, operation);
        }

        private async Task<ProxyResult> AwaitAndRemoveAsync(string key, Lazy<Task<ProxyResult>> operation)
        {
            try { return await operation.Value.ConfigureAwait(false); }
            finally { _inflight.TryRemove(key, out _); }
        }

        private async Task<ProxyResult> FetchAsync(Uri upstream, string key,
            CancellationToken cancellationToken)
        {
            await _concurrency.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(_timeout);
                try
                {
                    HttpDataResponse response = await _http.GetAsync(upstream, timeout.Token).ConfigureAwait(false);
                    if (Encoding.UTF8.GetByteCount(response.Content) > _maxResponseBytes)
                        throw new InvalidOperationException("Upstream response exceeds the configured size limit.");

                    DateTimeOffset updatedAt = _clock.UtcNow;
                    if ((response.StatusCode < 200 || response.StatusCode >= 300) && response.StatusCode != 404)
                    {
                        // A valid HTTP response is not a transport failure. Pass it through unchanged
                        // so callers can distinguish authentication, rate-limit and server errors.
                        _failures.TryRemove(key, out _);
                        return ToUncachedResult(upstream, response, updatedAt);
                    }

                    TimeSpan ttl = response.StatusCode == 404 ? NegativeTtl : TtlFor(upstream);
                    var cached = new CachedResponse(response.StatusCode, response.Content, response.ContentType,
                        updatedAt, updatedAt.Add(ttl));
                    _cache.Set(key, cached, cached.ExpiresAt);
                    _failures.TryRemove(key, out _);
                    return ToResult(upstream, cached, false);
                }
                catch
                {
                    RecordFailure(key);
                    if (_cache.TryGetAny(key, out CachedResponse stale, out _))
                        return ToResult(upstream, stale, true);
                    throw;
                }
            }
            finally
            {
                _concurrency.Release();
            }
        }

        private void RecordFailure(string key)
        {
            _failures.AddOrUpdate(key,
                _ => FailureState.Create(1, _clock.UtcNow),
                (_, previous) => FailureState.Create(Math.Min(previous.Count + 1, 7), _clock.UtcNow));
        }

        private static TimeSpan TtlFor(Uri upstream)
        {
            if (upstream.Host.Equals("api.beatsaver.com", StringComparison.OrdinalIgnoreCase)) return TimeSpan.FromHours(24);
            if (upstream.AbsolutePath.IndexOf("leaderboard", StringComparison.OrdinalIgnoreCase) >= 0) return TimeSpan.FromMinutes(5);
            return TimeSpan.FromMinutes(15);
        }

        private static ProxyResult ToResult(Uri upstream, CachedResponse cached, bool stale) => new()
        {
            StatusCode = cached.StatusCode,
            Content = cached.Content,
            ContentType = cached.ContentType,
            Upstream = upstream,
            UpdatedAt = cached.UpdatedAt,
            ExpiresAt = cached.ExpiresAt,
            Stale = stale
        };

        private static ProxyResult ToUncachedResult(Uri upstream, HttpDataResponse response,
            DateTimeOffset updatedAt) => new()
        {
            StatusCode = response.StatusCode,
            Content = response.Content,
            ContentType = response.ContentType,
            Upstream = upstream,
            UpdatedAt = updatedAt,
            ExpiresAt = updatedAt,
            Stale = false
        };

        public void Dispose() => _concurrency.Dispose();

        private sealed class CachedResponse
        {
            internal CachedResponse(int statusCode, string content, string contentType,
                DateTimeOffset updatedAt, DateTimeOffset expiresAt)
            {
                StatusCode = statusCode;
                Content = content;
                ContentType = contentType;
                UpdatedAt = updatedAt;
                ExpiresAt = expiresAt;
            }

            internal int StatusCode { get; }
            internal string Content { get; }
            internal string ContentType { get; }
            internal DateTimeOffset UpdatedAt { get; }
            internal DateTimeOffset ExpiresAt { get; }
        }

        private readonly struct FailureState
        {
            private FailureState(int count, DateTimeOffset retryAt)
            {
                Count = count;
                RetryAt = retryAt;
            }

            internal int Count { get; }
            internal DateTimeOffset RetryAt { get; }

            internal static FailureState Create(int count, DateTimeOffset now)
            {
                double seconds = Math.Min(5 * Math.Pow(2, count - 1), 300);
                return new FailureState(count, now.AddSeconds(seconds));
            }
        }
    }
}
