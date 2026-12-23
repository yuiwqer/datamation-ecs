using Game.Client.Service;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Client.View
{
    /// <summary>退出确认 Panel（Panel/ExitConfirmPanel）的 View 脚本：确认退出游戏 / 取消返回主菜单。</summary>
    public sealed class ExitConfirmView : UIPanelView
    {
        public const string PanelKey = "Panel/ExitConfirmPanel";

        public Button ConfirmButton;
        public Button CancelButton;

        public override string PageId => "exit_confirm";

        public override string InputMap => InputMapNames.ExitMenu;

        public override GameObject GetDefaultSelection()
        {
            return ConfirmButton != null ? ConfirmButton.gameObject : null;
        }

        protected override void OnBind()
        {
            ConfirmButton.onClick.AddListener(ConfirmExit);
            CancelButton.onClick.AddListener(CloseSelf);
        }

        protected override void OnUpdate(float deltaTime)
        {
            InputService input = UI.Input;
            if (input == null)
                return;

            if (input.WasPressedThisFrame(InputActionNames.Confirm))
                ConfirmExit();
            else if (input.WasPressedThisFrame(InputActionNames.Cancel))
                CloseSelf();
        }

        private void CloseSelf()
        {
            if (UI != null)
                UI.ClosePanel(this);
        }

        private static void ConfirmExit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}