using System;

namespace BSOverlayProxy.Core.Proxy
{
    internal sealed class ProxyResult
    {
        internal int StatusCode { get; set; }
        internal string Content { get; set; } = string.Empty;
        internal string ContentType { get; set; } = "application/json";
        internal Uri Upstream { get; set; } = null!;
        internal DateTimeOffset UpdatedAt { get; set; }
        internal DateTimeOffset ExpiresAt { get; set; }
        internal bool Stale { get; set; }
    }
}
