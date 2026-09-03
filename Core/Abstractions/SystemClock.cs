using System;

namespace BSOverlayProxy.Core.Abstractions
{
    internal sealed class SystemClock : IClock
    {
        internal static readonly SystemClock Instance = new();

        private SystemClock()
        {
        }

        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }
}
