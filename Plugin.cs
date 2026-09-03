using System;
using IPA;
using IPA.Config;
using IPA.Config.Stores;
using BeatSaberMarkupLanguage.Util;
using BSOverlayProxy.Configuration;
using BSOverlayProxy.UI;
using IPALogger = IPA.Logging.Logger;

namespace BSOverlayProxy
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        internal static IPALogger Logger { get; private set; } = null!;
        internal static PluginConfig Config { get; private set; } = null!;
        internal static Plugin Instance { get; private set; } = null!;
        private ProxyServer? _server;

        [Init]
        public void Init(IPALogger logger, Config config)
        {
            Instance = this;
            Logger = logger;
            Config = config.Generated<PluginConfig>();
            if (Config.Port < 1 || Config.Port > 65535) Config.Port = ProxyServer.DefaultPort;
            _server = new ProxyServer(Config.Port);
            Logger.Info($"Proxy listening on {ProxyAddress}");
            MainMenuAwaiter.MainMenuInitializing += SettingsFlow.RegisterMenuButton;
        }

        internal string ProxyAddress => $"http://{ProxyServer.Host}:{_server?.Port ?? Config.Port}{ProxyServer.ProxyPath}";

        internal bool TryApplyPort(int port, out string error)
        {
            error = string.Empty;
            if (port < 1 || port > 65535) { error = "Port must be between 1 and 65535."; return false; }
            if (_server?.Port == port) { Config.Port = port; Config.Changed(); return true; }
            try
            {
                var replacement = new ProxyServer(port);
                ProxyServer? previous = _server;
                _server = replacement;
                previous?.Dispose();
                Config.Port = port;
                Config.Changed();
                Logger.Info($"Proxy restarted on {ProxyAddress}");
                return true;
            }
            catch (Exception exception)
            {
                Logger.Error($"Could not start proxy on port {port}: {exception}");
                error = $"Could not use port {port}. It may already be in use.";
                return false;
            }
        }

        [OnExit]
        public void OnApplicationQuit()
        {
            MainMenuAwaiter.MainMenuInitializing -= SettingsFlow.RegisterMenuButton;
            SettingsFlow.UnregisterMenuButton();
            _server?.Dispose();
            _server = null;
        }
    }
}
