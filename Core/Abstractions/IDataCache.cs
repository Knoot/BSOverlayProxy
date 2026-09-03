using System;

namespace BSOverlayProxy.Core.Abstractions
{
    internal interface IDataCache<TKey, TValue>
    {
        bool TryGetFresh(TKey key, DateTimeOffset now, out TValue value);
        bool TryGetAny(TKey key, out TValue value, out bool stale);
        void Set(TKey key, TValue value, DateTimeOffset expiresAt);
        bool Remove(TKey key);
        void Clear();
    }
}
