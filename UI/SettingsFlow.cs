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

        internal static void RegisterMenuButton()
        {
            MenuButtons.Instance.RegisterButton(Button);
        }

        internal static void UnregisterMenuButton()
        {
            if (MenuButtons.Instance == null) return;
            MenuButtons.Instance.UnregisterButton(Button);
        }

        private static void Show()
        {
            if (_flow == null) _flow = BeatSaberUI.CreateFlowCoordinator<SettingsFlowCoordinator>();
            _parent = BeatSaberUI.MainFlowCoordinator.YoungestChildFlowCoordinatorOrSelf();
            BeatSaberUI.PresentFlowCoordinator(_parent, _flow, immediately: true);
        }

        internal static void Close(SettingsFlowCoordinator flow) => _parent?.DismissFlowCoordinator(flow, null, immediately: true);
    }
}
