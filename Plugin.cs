using System;
using IPA;
using IPALogger = IPA.Logging.Logger;

namespace BSOverlayProxy
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        internal static IPALogger Logger { get; private set; } = null!;
        private ProxyServer? _server;

        [Init]
        public void Init(IPALogger logger)
        {
            Logger = logger;
            _server = new ProxyServer();
            Logger.Info($"Proxy listening on http://{ProxyServer.Host}:{ProxyServer.Port}{ProxyServer.ProxyPath}");
        }

        [OnExit]
        public void OnApplicationQuit()
        {
            _server?.Dispose();
            _server = null;
        }
    }
}
