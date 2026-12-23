using Game.Client.Service;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Client.View
{
    /// <summary>
    /// 设置 Panel（Panel/SettingsPanel）的 View 脚本：主音量滑条与全屏开关，修改立即生效并保存到 PlayerPrefs。
    /// 输入 Map：settings_menu（Esc / 手柄东键返回主菜单）。
    /// </summary>
    public sealed class SettingsView : UIPanelView
    {
        public const string PanelKey = "Panel/SettingsPanel";

        private const string VolumePrefsKey = "game.settings.volume";
        private const string FullscreenPrefsKey = "game.settings.fullscreen";

        public Slider VolumeSlider;
        public TextMeshProUGUI VolumeValueLabel;
        public Toggle FullscreenToggle;
        public TextMeshProUGUI FullscreenStateLabel;
        public Button BackButton;

        public override string PageId => "settings_menu";

        public override string InputMap => InputMapNames.SettingsMenu;

        public override GameObject GetDefaultSelection()
        {
            return BackButton != null ? BackButton.gameObject : null;
        }

        protected override void OnBind()
        {
            BackButton.onClick.AddListener(CloseSelf);

            float volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePrefsKey, AudioListener.volume));
            AudioListener.volume = volume;
            VolumeSlider.SetValueWithoutNotify(volume);
            SetVolumeDisplay(volume);
            VolumeSlider.onValueChanged.AddListener(OnVolumeChanged);

            bool fullscreen = PlayerPrefs.GetInt(FullscreenPrefsKey, Screen.fullScreen ? 1 : 0) != 0;
            FullscreenToggle.SetIsOnWithoutNotify(fullscreen);
            SetFullscreenDisplay(fullscreen);
            FullscreenToggle.onValueChanged.AddListener(OnFullscreenChanged);
        }

        protected override void OnUpdate(float deltaTime)
        {
            InputService input = UI.Input;
            if (input != null && input.WasPressedThisFrame(InputActionNames.Cancel))
                CloseSelf();
        }

        private void CloseSelf()
        {
            if (UI != null)
                UI.ClosePanel(this);
        }

        private void OnVolumeChanged(float value)
        {
            AudioListener.volume = value;
            PlayerPrefs.SetFloat(VolumePrefsKey, value);
            PlayerPrefs.Save();
            SetVolumeDisplay(value);
        }

        private void OnFullscreenChanged(bool value)
        {
            Screen.fullScreen = value;
            PlayerPrefs.SetInt(FullscreenPrefsKey, value ? 1 : 0);
            PlayerPrefs.Save();
            SetFullscreenDisplay(value);
        }

        private void SetVolumeDisplay(float value)
        {
            if (VolumeValueLabel != null)
                VolumeValueLabel.text = Mathf.RoundToInt(Mathf.Clamp01(value) * 100f) + "%";
        }

        private void SetFullscreenDisplay(bool on)
        {
            if (FullscreenStateLabel != null)
                FullscreenStateLabel.text = on ? "已开启" : "已关闭";
        }
    }
}