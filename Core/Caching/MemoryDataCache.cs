using System;
using System.Collections.Concurrent;
using BSOverlayProxy.Core.Abstractions;

namespace BSOverlayProxy.Core.Caching
{
    internal sealed class MemoryDataCache<TKey, TValue> : IDataCache<TKey, TValue>
    {
        private readonly ConcurrentDictionary<TKey, CacheEntry> _entries = new();
        private readonly IClock _clock;

        internal MemoryDataCache(IClock? clock = null)
        {
            _clock = clock ?? SystemClock.Instance;
        }

        public bool TryGetFresh(TKey key, DateTimeOffset now, out TValue value)
        {
            if (_entries.TryGetValue(key, out CacheEntry entry) && entry.ExpiresAt > now)
            {
                value = entry.Value;
                return true;
            }

            value = default!;
            return false;
        }

        public bool TryGetAny(TKey key, out TValue value, out bool stale)
        {
            if (_entries.TryGetValue(key, out CacheEntry entry))
            {
                value = entry.Value;
                stale = entry.ExpiresAt <= _clock.UtcNow;
                return true;
            }

            value = default!;
            stale = false;
            return false;
        }

        public void Set(TKey key, TValue value, DateTimeOffset expiresAt) =>
            _entries[key] = new CacheEntry(value, expiresAt);

        public bool Remove(TKey key) => _entries.TryRemove(key, out _);

        public void Clear() => _entries.Clear();

        private readonly struct CacheEntry
        {
            internal CacheEntry(TValue value, DateTimeOffset expiresAt)
            {
                Value = value;
                ExpiresAt = expiresAt;
            }

            internal TValue Value { get; }
            internal DateTimeOffset ExpiresAt { get; }
        }
    }
}
