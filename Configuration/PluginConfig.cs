using System.Runtime.CompilerServices;

namespace BSOverlayProxy.Configuration
{
    public class PluginConfig
    {
        public virtual int Port { get; set; } = ProxyServer.DefaultPort;
        public virtual void Changed([CallerMemberName] string propertyName = null!) { }
    }
}
