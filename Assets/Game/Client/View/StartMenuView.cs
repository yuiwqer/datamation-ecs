using Game.Client.Service;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Client.View
{
    /// <summary>
    /// 主菜单 Panel（Panel/StartMenuPanel）的 View 脚本：保存控件引用并处理本页逻辑。
    /// 中央：开始游戏（打开世界存档列表，双击选中后进入游戏）/ 设置 / 退出游戏；
    /// 左下角：玩家档案按钮（打开玩家档案列表，选定后按钮文字变为玩家名）。
    /// </summary>
    public sealed class StartMenuView : UIPanelView
    {
        public const string PanelKey = "Panel/StartMenuPanel";

        /// <summary>未选择玩家档案时，左下角按钮显示的文字。</summary>
        public const string NoProfileLabel = "玩家档案";

        [Header("中央按钮")]
        public Button StartButton;
        public Button NetButton;
        public Button SettingsButton;
        public Button ExitButton;

        [Header("左下角玩家档案")]
        public Button ProfileButton;
        public TextMeshProUGUI ProfileLabel;

        public override string PageId => "start_menu";

        public override string InputMap => InputMapNames.StartMenu;

        public override GameObject GetDefaultSelection()
        {
            return StartButton != null ? StartButton.gameObject : null;
        }

        protected override void OnBind()
        {
            StartButton.onClick.AddListener(OnStartClicked);
            if (NetButton != null)
                NetButton.onClick.AddListener(() => UI.OpenPanel<NetView>(NetView.PanelKey));
            SettingsButton.onClick.AddListener(() => UI.OpenPanel<SettingsView>(SettingsView.PanelKey));
            ExitButton.onClick.AddListener(() => UI.OpenPanel<ExitConfirmView>(ExitConfirmView.PanelKey));
            ProfileButton.onClick.AddListener(OpenProfileList);
        }

        protected override void OnOpen()
        {
            UI.Profiles.Changed += RefreshProfileLabel;
            RefreshProfileLabel();
        }

        protected override void OnClose()
        {
            if (UI.Profiles != null)
                UI.Profiles.Changed -= RefreshProfileLabel;
        }

        protected override void OnUpdate(float deltaTime)
        {
            InputService input = UI.Input;
            if (input == null)
                return;

            // Tab / 手柄北键：快捷打开玩家档案列表
            if (input.WasPressedThisFrame(InputActionNames.OpenProfile))
                OpenProfileList();
            // Esc / 手柄东键：打开退出确认
            else if (input.WasPressedThisFrame(InputActionNames.Cancel))
                UI.OpenPanel<ExitConfirmView>(ExitConfirmView.PanelKey);
        }

        private void OnStartClicked()
        {
            // 开始游戏：打开世界存档列表，双击选中某个世界存档后由列表打开 GamePanel 开始游戏
            UI.OpenPanel<WorldSaveListView>(WorldSaveListView.PanelKey);
        }

        private void OpenProfileList()
        {
            // 左下角按钮 / Tab：打开玩家档案列表，双击只做选中，不改用世界存档
            UI.OpenPanel<ProfileListView>(ProfileListView.PanelKey);
        }

        private void RefreshProfileLabel()
        {
            if (ProfileLabel == null || UI.Profiles == null)
                return;

            var selected = UI.Profiles.SelectedProfile;
            ProfileLabel.text = selected != null ? selected.Name : NoProfileLabel;
        }
    }
}