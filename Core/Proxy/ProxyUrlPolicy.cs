using System;
using System.Collections.Generic;

namespace BSOverlayProxy.Core.Proxy
{
    internal sealed class ProxyUrlPolicy
    {
        private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
        {
            "api.beatleader.com",
            "api.beatleader.xyz",
            "scoresaber.com",
            "api.beatsaver.com"
        };

        internal bool TryResolve(string? rawUrl, out Uri upstream)
        {
            upstream = null!;
            if (string.IsNullOrWhiteSpace(rawUrl) ||
                !Uri.TryCreate(rawUrl, UriKind.Absolute, out Uri candidate) ||
                !string.Equals(candidate.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                !candidate.IsDefaultPort ||
                !string.IsNullOrEmpty(candidate.UserInfo) ||
                !string.IsNullOrEmpty(candidate.Fragment) ||
                !AllowedHosts.Contains(candidate.IdnHost))
                return false;

            upstream = candidate;
            return true;
        }
    }
}
