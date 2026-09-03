using System;

namespace BSOverlayProxy.Core.Abstractions
{
    internal interface IClock
    {
        DateTimeOffset UtcNow { get; }
    }
}
