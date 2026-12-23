using Game.Client.Service;
using UnityEngine;

namespace Game.Client.View
{
    /// <summary>
    /// Panel 视图基类（MonoBehaviour，挂在 Panel 预制体根节点上，由 UIService 实例化并驱动）。
    /// 视图脚本自己保存控件引用、处理本页按钮事件与逻辑；UIService 负责页面栈、Canvas/EventSystem 与输入 Map 切换。
    /// 生命周期：Bind（取到 UI 服务后调用一次 OnBind）→ Open（OnOpen）→ 每帧 OnUpdate（仅栈顶）→ Close（OnClose，随后销毁实例）。
    /// </summary>
    public abstract class UIPanelView : MonoBehaviour
    {
        /// <summary>所属的 UI 服务（Bind 时注入）。</summary>
        public UIService UI { get; private set; }

        /// <summary>面板标识（同时用作实例在 Canvas/Pages 下的节点名）。</summary>
        public abstract string PageId { get; }

        /// <summary>该面板生效时启用的 InputAction Map 名称。</summary>
        public abstract string InputMap { get; }

        public bool IsOpen { get; private set; }

        /// <summary>打开时 EventSystem 的默认选中对象（键盘导航用）；null 表示不选中任何对象。</summary>
        public virtual GameObject GetDefaultSelection()
        {
            return null;
        }

        internal void Bind(UIService ui)
        {
            UI = ui;
            OnBind();
        }

        internal void Open()
        {
            IsOpen = true;
            OnOpen();
        }

        internal void Close()
        {
            OnClose();
            IsOpen = false;
        }

        internal void Tick(float deltaTime)
        {
            if (IsOpen)
                OnUpdate(deltaTime);
        }

        /// <summary>实例化后调用一次：挂按钮事件、做一次性初始化。</summary>
        protected virtual void OnBind()
        {
        }

        /// <summary>打开时调用。</summary>
        protected virtual void OnOpen()
        {
        }

        /// <summary>关闭前调用。</summary>
        protected virtual void OnClose()
        {
        }

        /// <summary>每帧调用（只有栈顶面板会收到）。</summary>
        protected virtual void OnUpdate(float deltaTime)
        {
        }
    }
}