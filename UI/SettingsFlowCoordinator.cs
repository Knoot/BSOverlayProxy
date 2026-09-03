using BeatSaberMarkupLanguage;
using HMUI;

namespace BSOverlayProxy.UI
{
    internal sealed class SettingsFlowCoordinator : FlowCoordinator
    {
        private SettingsViewController? _view;

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            SetTitle("BS Overlay Proxy");
            showBackButton = true;
            _view ??= BeatSaberUI.CreateViewController<SettingsViewController>();
            ProvideInitialViewControllers(_view);
            _view.Activated();
        }

        protected override void BackButtonWasPressed(ViewController topViewController) => SettingsFlow.Close(this);
    }
}
