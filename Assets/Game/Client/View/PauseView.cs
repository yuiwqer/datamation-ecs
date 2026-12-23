using Game.Client.Common;
using Game.Client.Service;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Game.Client.View
{
    /// <summary>
    /// 暂停菜单 Panel（Panel/PausePanel）的 View 脚本：
    /// 游戏进行中（gameplay 输入可用、没有 Panel 打开）按 Esc / 手柄 Start 弹出（由 ClientService 触发）。
    /// 继续游戏（关闭本 Panel / Esc）· 设置（打开设置 Panel，叠在上面）· 退出游戏（回初始场景主菜单）。
    /// 打开时把 Time.timeScale 置 0（ECS World 拿到 deltaTime = 0 → 战斗 / 移动停住），关闭时恢复进入前的值。
    /// 输入 Map：pause_menu（navigate / submit / cancel）。
    /// </summary>
    public sealed class PauseView : UIPanelView
    {
        public const string PanelKey = "Panel/PausePanel";

        public Button ResumeButton;
        public Button SettingsButton;
        public Button ExitButton;

        private float _previousTimeScale = 1f;

        public override string PageId => "pause_menu";

        public override string InputMap => InputMapNames.PauseMenu;

        public override GameObject GetDefaultSelection()
        {
            return ResumeButton != null ? ResumeButton.gameObject : null;
        }

        protected override void OnBind()
        {
            ResumeButton.onClick.AddListener(Resume);
            SettingsButton.onClick.AddListener(() => UI.OpenPanel<SettingsView>(SettingsView.PanelKey));
            ExitButton.onClick.AddListener(ExitToMainMenu);
        }

        protected override void OnOpen()
        {
            // 暂停：记录进入前的 timeScale 并置 0
            _previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;
        }

        protected override void OnClose()
        {
            Time.timeScale = _previousTimeScale;
        }

        protected override void OnUpdate(float deltaTime)
        {
            InputService input = UI.Input;
            if (input != null && input.WasPressedThisFrame(InputActionNames.Cancel))
                Resume();
        }

        private void Resume()
        {
            if (UI != null)
                UI.ClosePanel(this);
        }

        /// <summary>退出游戏：回到初始场景（主菜单 SampleScene）。由 ClientService 负责存一次档、关全部 Panel、加载场景。</summary>
        private void ExitToMainMenu()
        {
            ClientService client = ClientService.Instance;
            if (client != null)
            {
                client.ExitWorldToMainMenu();
                return;
            }

            // 没有 ClientService（例如直接打开 basic_world 试玩）：关掉菜单后直接回初始场景
            if (UI != null)
                UI.CloseAllPanels();
            SceneManager.LoadScene(SceneNames.SampleScene);
        }
    }
}