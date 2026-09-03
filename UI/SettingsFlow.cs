using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.MenuButtons;
using HMUI;

namespace BSOverlayProxy.UI
{
    internal static class SettingsFlow
    {
        private static readonly MenuButton Button = new MenuButton("BS Overlay Proxy", "Local overlay proxy settings", Show, true);
        private static FlowCoordinator? _parent;
        private static SettingsFlowCoordinator? _flow;
        private static bool _registered;

        internal static void RegisterMenuButton()
        {
            if (_registered) return;
            MenuButtons.Instance.RegisterButton(Button);
            _registered = true;
        }

        internal static void UnregisterMenuButton()
        {
            if (!_registered || MenuButtons.Instance == null) return;
            MenuButtons.Instance.UnregisterButton(Button);
            _registered = false;
        }

        private static void Show()
        {
            _flow ??= BeatSaberUI.CreateFlowCoordinator<SettingsFlowCoordinator>();
            _parent = BeatSaberUI.MainFlowCoordinator.YoungestChildFlowCoordinatorOrSelf();
            BeatSaberUI.PresentFlowCoordinator(_parent, _flow, immediately: true);
        }

        internal static void Close(SettingsFlowCoordinator flow) => _parent?.DismissFlowCoordinator(flow, null, immediately: true);
    }
}
