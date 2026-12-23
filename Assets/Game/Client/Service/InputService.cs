using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Client.Service
{
    /// <summary>
    /// 输入服务：对 AssetBundleService 提供的 InputActionAsset 做输入封装。
    /// InputActionAsset 里的每个 Map 对应一个页面（start_menu / settings_menu / exit_menu / gameplay），
    /// UIService 的当前输入 Map 变化时自动切换启用的 Map（其余 Map 保持禁用，避免误触）。
    /// 页面内通过 WasPressedThisFrame / IsPressed / ReadValue 查询「当前 Map」中的 Action。
    /// </summary>
    public sealed class InputService : MonoBehaviour
    {
        public static InputService Instance { get; private set; }

        private InputActionAsset _asset;
        private UIService _ui;
        private InputActionMap _activeMap;

        /// <summary>运行时使用的 InputActionAsset 副本（避免改到工程里的资产）。</summary>
        public InputActionAsset Asset => _asset;

        /// <summary>当前启用的 Map；未初始化时为 null。</summary>
        public InputActionMap ActiveMap => _activeMap;

        /// <summary>当前启用的 Map 名称；未初始化时为空字符串。</summary>
        public string ActiveMapName => _activeMap != null ? _activeMap.name : string.Empty;

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (_ui != null)
                _ui.InputMapChanged -= OnInputMapChanged;
            if (_asset != null)
            {
                _asset.Disable();
                Destroy(_asset);
            }
            if (Instance == this)
                Instance = null;
        }

        /// <summary>初始化：取 InputActionAsset，并跟随 UIService 的页面栈自动切换 Map。</summary>
        public void Initialize(AssetBundleService assets, UIService ui)
        {
            _ui = ui;
            if (_ui != null)
            {
                _ui.Input = this;
                _ui.InputMapChanged += OnInputMapChanged;
            }

            InputActionAsset source = assets != null ? assets.InputActions : null;
            if (source == null)
            {
                Debug.LogError("[InputService] AssetBundleService 没有提供 InputActionAsset，输入功能不可用");
                return;
            }

            _asset = Instantiate(source);
            _asset.name = source.name + " (Runtime)";

            SwitchMap(_ui != null ? _ui.CurrentInputMap : InputMapNames.Gameplay);
        }

        private void OnInputMapChanged(string mapName)
        {
            SwitchMap(mapName);
        }

        /// <summary>切换到指定 Map（只启用这一个），成功返回 true。</summary>
        public bool SwitchMap(string mapName)
        {
            if (_asset == null || string.IsNullOrEmpty(mapName))
                return false;
            if (_activeMap != null && _activeMap.name == mapName)
                return true;

            InputActionMap next = _asset.FindActionMap(mapName, false);
            if (next == null)
            {
                Debug.LogWarning($"[InputService] InputActionAsset 中没有 Map「{mapName}」，保持当前 Map：{ActiveMapName}");
                return false;
            }

            if (_activeMap != null)
                _activeMap.Disable();
            _activeMap = next;
            _activeMap.Enable();
            return true;
        }

        /// <summary>禁用全部 Map（例如暂停输入时）。</summary>
        public void DisableAll()
        {
            if (_asset != null)
                _asset.Disable();
        }

        /// <summary>在指定 Map 中查找 Action，不存在返回 null。</summary>
        public InputAction FindAction(string mapName, string actionName)
        {
            if (_asset == null || string.IsNullOrEmpty(mapName) || string.IsNullOrEmpty(actionName))
                return null;
            InputActionMap map = _asset.FindActionMap(mapName, false);
            return map != null ? map.FindAction(actionName, false) : null;
        }

        /// <summary>取当前启用 Map 中的 Action，不存在返回 null。</summary>
        public InputAction GetAction(string actionName)
        {
            if (_activeMap == null || string.IsNullOrEmpty(actionName))
                return null;
            return _activeMap.FindAction(actionName, false);
        }

        /// <summary>当前 Map 的某个 Action 是否在本帧按下。</summary>
        public bool WasPressedThisFrame(string actionName)
        {
            InputAction action = GetAction(actionName);
            return action != null && action.WasPressedThisFrame();
        }

        /// <summary>当前 Map 的某个 Action 是否处于按住状态。</summary>
        public bool IsPressed(string actionName)
        {
            InputAction action = GetAction(actionName);
            return action != null && action.IsPressed();
        }

        /// <summary>读取当前 Map 中某个 Value 类型 Action 的值，例如 ReadValue&lt;Vector2&gt;(InputActionNames.Move)。</summary>
        public T ReadValue<T>(string actionName) where T : struct
        {
            InputAction action = GetAction(actionName);
            return action != null ? action.ReadValue<T>() : default;
        }
    }
}