using System;
using System.Collections.Generic;
using Game.Client.UI;
using Game.Client.View;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.Client.Service
{
    /// <summary>
    /// UI 服务：在自己的 GameObject 下准备 Canvas（含 CanvasScaler / GraphicRaycaster）与 EventSystem，
    /// 并封装 Panel（Panel 预制体 + 其根节点上的 View 脚本 <see cref="UIPanelView"/>）的打开 / 关闭 / 栈顶查询等操作。
    /// </summary>
    public sealed class UIService : MonoBehaviour
    {
        public static UIService Instance { get; private set; }

        private readonly List<UIPanelView> _panels = new List<UIPanelView>();
        private AssetBundleService _assets;
        private Canvas _canvas;
        private RectTransform _pagesRoot;
        private EventSystem _eventSystem;
        private string _notifiedMap;

        public Canvas Canvas => _canvas;

        public EventSystem EventSystem => _eventSystem;

        /// <summary>资产服务（View 可取额外的 Panel 预制体，如存档行 WorldSaveRowPanel、档案行 ProfileRowPanel）。</summary>
        public AssetBundleService Assets => _assets;

        /// <summary>玩家档案服务（由 ClientService 创建后注入）。</summary>
        public PlayerProfileService Profiles { get; private set; }

        /// <summary>世界存档服务（由 ClientService 创建后注入）。</summary>
        public WorldSaveService WorldSaves { get; private set; }

        /// <summary>输入服务（由 InputService 初始化时注入），View 通过它查询输入。</summary>
        public InputService Input { get; internal set; }

        /// <summary>当前打开的 Panel（按打开顺序，最后一个为栈顶）。</summary>
        public IReadOnlyList<UIPanelView> OpenPanels => _panels;

        /// <summary>栈顶 Panel；没有时返回 null。</summary>
        public UIPanelView TopPanel => _panels.Count > 0 ? _panels[_panels.Count - 1] : null;

        public bool HasOpenPanel => _panels.Count > 0;

        /// <summary>当前生效的输入 Map：栈顶 Panel 声明的 Map；没有任何 Panel 时为 gameplay。</summary>
        public string CurrentInputMap => TopPanel != null ? TopPanel.InputMap : InputMapNames.Gameplay;

        /// <summary>Panel 打开后触发。</summary>
        public event Action<UIPanelView> PanelOpened;

        /// <summary>Panel 关闭后触发。</summary>
        public event Action<UIPanelView> PanelClosed;

        /// <summary>当前生效的输入 Map 发生变化时触发（InputService 据此切换 Map）。</summary>
        public event Action<string> InputMapChanged;

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            for (int i = _panels.Count - 1; i >= 0; i--)
            {
                if (_panels[i] != null)
                    Destroy(_panels[i].gameObject);
            }
            _panels.Clear();

            if (Instance == this)
                Instance = null;
        }

        /// <summary>初始化：在自身 GameObject 下创建 Canvas 与 EventSystem；字体材质缺失时兜底修复。</summary>
        public void Initialize(AssetBundleService assets, PlayerProfileService profiles, WorldSaveService worldSaves)
        {
            _assets = assets;
            Profiles = profiles;
            WorldSaves = worldSaves;

            // 字体资产若缺材质（TMP 文本会拿不到材质报错），运行时兜底补一个；正常带材质时此调用为空操作
            TMP_FontAsset font = assets != null ? assets.Font : null;
            if (font == null)
                font = TMP_Settings.defaultFontAsset;
            EnsureFontMaterial(font);
            if (TMP_Settings.defaultFontAsset != null && !ReferenceEquals(TMP_Settings.defaultFontAsset, font))
                EnsureFontMaterial(TMP_Settings.defaultFontAsset);

            CreateCanvas();
            CreateEventSystem();
        }

        private void Update()
        {
            UIPanelView top = TopPanel;
            if (top != null)
                top.Tick(Time.unscaledDeltaTime);
        }

        // ---------------------------------------------------------------- Panel 操作

        /// <summary>
        /// 打开 Panel：加载 panelKey 对应的预制体并实例化到 Canvas/Pages 之下，取根节点上的 T 组件并绑定 UIService。
        /// 该类型 Panel 已在打开中时直接返回已有实例；预制体或 T 组件缺失时记错误并返回 null。
        /// </summary>
        public T OpenPanel<T>(string panelKey) where T : UIPanelView
        {
            T existing = GetPanel<T>();
            if (existing != null)
                return existing;

            GameObject prefab = _assets != null ? _assets.Load<GameObject>(panelKey) : null;
            if (prefab == null)
            {
                Debug.LogError($"[UIService] 打开 Panel 失败：找不到预制体「{panelKey}」。请执行菜单 Game/UI/Rebuild Panel Prefabs 生成 Panel 预制体。");
                return null;
            }

            GameObject instance = Instantiate(prefab, _pagesRoot, false);

            // 预制体根节点一般已是全拉伸锚点，这里兜底确保铺满 Pages 层
            var rt = (RectTransform)instance.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            T panel = instance.GetComponent<T>();
            if (panel == null)
            {
                Debug.LogError($"[UIService] 预制体「{panelKey}」根节点上缺少组件 {typeof(T).Name}");
                Destroy(instance);
                return null;
            }

            instance.name = panel.PageId;
            panel.Bind(this);
            _panels.Add(panel);
            panel.Open();

            PanelOpened?.Invoke(panel);
            NotifyInputMapIfChanged();
            ApplyDefaultSelection(panel);
            return panel;
        }

        /// <summary>关闭指定 Panel；未打开时返回 false。</summary>
        public bool ClosePanel(UIPanelView panel)
        {
            if (panel == null)
                return false;

            int index = _panels.IndexOf(panel);
            if (index < 0)
                return false;

            // 若 EventSystem 当前选中的对象在该 Panel 里，先清掉选中，避免关闭后仍指向已销毁的对象
            if (_eventSystem != null)
            {
                GameObject selected = _eventSystem.currentSelectedGameObject;
                if (selected != null && selected.transform.IsChildOf(panel.transform))
                    _eventSystem.SetSelectedGameObject(null);
            }

            _panels.RemoveAt(index);
            panel.Close();
            panel.gameObject.SetActive(false);
            Destroy(panel.gameObject);

            PanelClosed?.Invoke(panel);
            NotifyInputMapIfChanged();
            ApplyDefaultSelection(TopPanel);
            return true;
        }

        /// <summary>关闭栈顶 Panel。</summary>
        public bool CloseTopPanel()
        {
            return TopPanel != null && ClosePanel(TopPanel);
        }

        /// <summary>从栈顶到栈底依次关闭全部 Panel。</summary>
        public void CloseAllPanels()
        {
            for (int i = _panels.Count - 1; i >= 0; i--)
                ClosePanel(_panels[i]);
        }

        /// <summary>取已打开的指定类型 Panel；未打开返回 null。</summary>
        public T GetPanel<T>() where T : UIPanelView
        {
            for (int i = 0; i < _panels.Count; i++)
            {
                if (_panels[i] is T panel)
                    return panel;
            }
            return null;
        }

        /// <summary>指定类型的 Panel 是否已打开。</summary>
        public bool IsPanelOpen<T>() where T : UIPanelView
        {
            return GetPanel<T>() != null;
        }

        private void ApplyDefaultSelection(UIPanelView panel)
        {
            if (_eventSystem == null)
                return;
            GameObject target = panel != null ? panel.GetDefaultSelection() : null;
            _eventSystem.SetSelectedGameObject(target);
        }

        private void NotifyInputMapIfChanged()
        {
            string current = CurrentInputMap;
            if (current == _notifiedMap)
                return;
            _notifiedMap = current;
            InputMapChanged?.Invoke(current);
        }

        // ---------------------------------------------------------------- Canvas / EventSystem

        private void CreateCanvas()
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform));
            canvasGo.layer = UIFactory.UILayer;
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 0;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(UITheme.ReferenceWidth, UITheme.ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            RectTransform pagesRoot = UIFactory.CreateRect(canvasGo.transform, "Pages");
            UIFactory.Stretch(pagesRoot);
            _pagesRoot = pagesRoot;
        }

        private void CreateEventSystem()
        {
            var eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.transform.SetParent(transform, false);

            _eventSystem = eventSystemGo.AddComponent<EventSystem>();
            _eventSystem.sendNavigationEvents = true;

            // 新版输入系统（Input System）下的 UI 输入模块：默认使用 UI 操作的点击 / 导航 / 提交 / 取消
            var module = eventSystemGo.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        // ---------------------------------------------------------------- 字体材质兜底

        /// <summary>
        /// 字体资产缺少材质（material 为空）时在运行时补一个 SDF 材质并重新读取字体定义；
        /// 已带材质时不做任何事。
        /// </summary>
        public static bool EnsureFontMaterial(TMP_FontAsset font)
        {
            if (font == null || font.material != null)
                return false;

            ShaderUtilities.GetShaderPropertyIDs();
            Shader shader = Shader.Find("TextMeshPro/Distance Field");
            if (shader == null)
                shader = Shader.Find("TextMeshPro/Mobile/Distance Field");
            if (shader == null)
            {
                Debug.LogWarning($"[UIService] 找不到 TextMeshPro SDF 着色器，字体「{font.name}」无法渲染");
                return false;
            }

            var material = new Material(shader) { name = font.name + " Atlas Material" };
            if (font.atlasTextures != null && font.atlasTextures.Length > 0 && font.atlasTextures[0] != null)
                material.SetTexture(ShaderUtilities.ID_MainTex, font.atlasTexture);
            material.SetFloat(ShaderUtilities.ID_TextureWidth, font.atlasWidth);
            material.SetFloat(ShaderUtilities.ID_TextureHeight, font.atlasHeight);
            material.SetFloat(ShaderUtilities.ID_GradientScale, font.atlasPadding + 1);
            material.SetFloat(ShaderUtilities.ID_WeightNormal, font.normalStyle);
            material.SetFloat(ShaderUtilities.ID_WeightBold, font.boldStyle);

            font.material = material;
            font.ReadFontAssetDefinition();
            return true;
        }
    }
}