using System;
using System.ComponentModel;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using IPA.Utilities.Async;

namespace BSOverlayProxy.UI
{
    [ViewDefinition("BSOverlayProxy.UI.SettingsView.bsml")]
    internal sealed class SettingsViewController : BSMLAutomaticViewController, INotifyPropertyChanged
    {
        private static readonly string[] Hosts = { "api.beatleader.com", "api.beatleader.xyz", "scoresaber.com", "api.beatsaver.com" };
        private readonly HttpClient _client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        private string _port = string.Empty;
        private string _saveStatus = string.Empty;
        private string[] _statuses = { "Not checked", "Not checked", "Not checked", "Not checked" };
        private int _refreshVersion;

        public new event PropertyChangedEventHandler? PropertyChanged;

        [UIValue("port")]
        public string Port { get => _port; set { _port = value; Changed(nameof(Port)); } }
        [UIValue("proxy-status")]
        public string ProxyStatus => $"Proxy is running at {Plugin.Instance.ProxyAddress}";
        [UIValue("save-status")]
        public string SaveStatus => _saveStatus;
        [UIValue("beatleader-status")]
        public string BeatLeaderStatus => Format(0);
        [UIValue("beatleader-xyz-status")]
        public string BeatLeaderXyzStatus => Format(1);
        [UIValue("scoresaber-status")]
        public string ScoreSaberStatus => Format(2);
        [UIValue("beatsaver-status")]
        public string BeatSaverStatus => Format(3);

        internal void Activated()
        {
            Port = Plugin.Config.Port.ToString();
            _saveStatus = string.Empty;
            Changed(nameof(SaveStatus));
            _ = RefreshAsync();
        }

        [UIAction("save")]
        private void Save()
        {
            if (!int.TryParse(Port, out int port))
                SetSaveStatus("Port must be a number between 1 and 65535.");
            else if (Plugin.Instance.TryApplyPort(port, out string error))
            {
                Port = port.ToString();
                SetSaveStatus("Saved.");
                Changed(nameof(ProxyStatus));
            }
            else SetSaveStatus(error);
        }

        [UIAction("refresh")]
        private void Refresh() => _ = RefreshAsync();

        private async Task RefreshAsync()
        {
            int version = Interlocked.Increment(ref _refreshVersion);
            await UnityMainThreadTaskScheduler.Factory.StartNew(() =>
            {
                for (int i = 0; i < _statuses.Length; i++) _statuses[i] = "Checking...";
                NotifyStatuses();
            });
            Task<string>[] checks = new Task<string>[Hosts.Length];
            for (int i = 0; i < Hosts.Length; i++) checks[i] = CheckAsync(Hosts[i]);
            string[] results = await Task.WhenAll(checks).ConfigureAwait(false);
            if (version != _refreshVersion) return;
            await UnityMainThreadTaskScheduler.Factory.StartNew(() => { _statuses = results; NotifyStatuses(); });
        }

        private async Task<string> CheckAsync(string host)
        {
            try
            {
                using var response = await _client.GetAsync($"https://{host}/", HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                return $"Available ({(int)response.StatusCode})";
            }
            catch (Exception) { return "Unavailable (no response)"; }
        }

        private string Format(int index) => $"{Hosts[index]}: {_statuses[index]}";
        private void SetSaveStatus(string value) { _saveStatus = value; Changed(nameof(SaveStatus)); }
        private void NotifyStatuses()
        {
            Changed(nameof(BeatLeaderStatus)); Changed(nameof(BeatLeaderXyzStatus));
            Changed(nameof(ScoreSaberStatus)); Changed(nameof(BeatSaverStatus));
        }
        private void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
