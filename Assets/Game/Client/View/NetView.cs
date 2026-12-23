using Game.Client.Common;
using Game.Client.Service;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Client.View
{
    /// <summary>
    /// 联机面板（Panel/NetPanel 的 View 脚本）：主菜单「联机游戏」进入。
    /// 「创建主机」= 本进程当 Host 开服（权威服务器）并以玩家 1 进入世界；「加入主机」= 用手里的地址去连别人的主机。
    /// 状态文字显示连接进度 / 失败原因（来自 NetService）；连接成功（收到 Welcome）后由 NetService 切场景，本面板随之关闭。
    /// 输入 Map 与主菜单共用 start_menu（navigate / submit / cancel）。
    /// </summary>
    public sealed class NetView : UIPanelView
    {
        public const string PanelKey = "Panel/NetPanel";

        private const string IdleHint = "创建主机：本机开服并进入游戏 · 加入主机：填主机地址后加入";

        [Header("控件（由 UIPanelPrefabBuilder 绑定）")]
        public TMP_InputField AddressInput;
        public Button HostButton;
        public Button JoinButton;
        public Button BackButton;
        public TextMeshProUGUI StatusLabel;

        public override string PageId => "net_menu";

        public override string InputMap => InputMapNames.StartMenu;

        public override GameObject GetDefaultSelection()
        {
            return HostButton != null ? HostButton.gameObject : null;
        }

        protected override void OnBind()
        {
            HostButton.onClick.AddListener(OnHostClicked);
            JoinButton.onClick.AddListener(OnJoinClicked);
            BackButton.onClick.AddListener(Close);
            if (AddressInput != null)
                AddressInput.onSubmit.AddListener(OnAddressSubmit);
        }

        protected override void OnOpen()
        {
            if (AddressInput != null && string.IsNullOrEmpty(AddressInput.text))
                AddressInput.text = "127.0.0.1";
            SetStatus(IdleHint);
        }

        protected override void OnUpdate(float deltaTime)
        {
            NetService net = CurrentNet;
            InputService input = UI.Input;

            if (input != null && input.WasPressedThisFrame(InputActionNames.Cancel))
            {
                // 输入框聚焦时 Esc 交输入框自己处理
                if (!IsInputFieldFocused())
                    Close();
            }

            if (net == null)
                return;

            bool busy = net.IsSessionActive;
            if (HostButton != null)
                HostButton.interactable = !busy;
            if (JoinButton != null)
                JoinButton.interactable = !busy;

            if (net.IsConnecting)
                SetStatus("正在连接主机…");
            else if (net.IsSessionActive)
                SetStatus("已连接，正在进入世界…");
            else if (net.HasError)
                SetStatus(net.LastError);
        }

        private static NetService CurrentNet
        {
            get { return ClientService.Instance != null ? ClientService.Instance.Net : null; }
        }

        private void OnHostClicked()
        {
            NetService net = CurrentNet;
            if (net == null)
                return;

            if (!net.StartHost())
            {
                SetStatus(net.HasError ? net.LastError : "启动主机失败");
                return;
            }

            SetStatus("正在启动主机并进入世界…");
        }

        private void OnJoinClicked()
        {
            NetService net = CurrentNet;
            if (net == null)
                return;

            string address = AddressInput != null ? AddressInput.text : string.Empty;
            if (!net.Join(address))
            {
                SetStatus(net.HasError ? net.LastError : "请填写主机地址");
                return;
            }

            SetStatus("正在连接主机…");
        }

        private void OnAddressSubmit(string value)
        {
            OnJoinClicked();
        }

        private void Close()
        {
            // 还在连接（比如连一个不可达的地址）时退出面板：取消这次连接
            NetService net = CurrentNet;
            if (net != null && net.IsSessionActive && !net.IsInWorld)
                net.Leave();

            if (UI != null)
                UI.ClosePanel(this);
        }

        private bool IsInputFieldFocused()
        {
            return AddressInput != null && AddressInput.isFocused;
        }

        private void SetStatus(string message)
        {
            if (StatusLabel != null)
                StatusLabel.text = message ?? string.Empty;
        }
    }
}