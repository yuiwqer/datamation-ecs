using System.Collections.Generic;
using Game.Client.Common;
using Game.Client.Service;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Game.Client.View
{
    /// <summary>
    /// 世界存档列表 Panel（Panel/WorldSaveListPanel）的 View 脚本：控件引用 + 列表逻辑。
    /// 每行也是 Panel 预制体（Panel/WorldSaveRowPanel，WorldSaveRowView），按需实例化到 ListContent 下。
    ///   • 查：搜索框按名字过滤；  • 增：新建存档弹窗；  • 改：每行「编辑」弹窗重命名；  • 删：每行「删除」弹窗确认；
    ///   • 双击某一行 → 选中该世界存档，关闭全部 Panel，加载世界场景 basic_world。
    /// （玩家档案列表见 ProfileListView，两者的界面结构相同，只是数据与双击后的行为不同。）
    /// </summary>
    public sealed class WorldSaveListView : UIPanelView
    {
        public const string PanelKey = "Panel/WorldSaveListPanel";
        public const string RowPanelKey = "Panel/WorldSaveRowPanel";

        private const float RowHeight = 88f;
        private const float RowSpacing = 12f;
        private const float DoubleClickInterval = 0.35f;

        private enum ModalMode
        {
            None,
            Create,
            Rename,
            Delete,
        }

        [Header("顶部")]
        public TMP_InputField SearchInput;
        public Button CreateButton;
        public Button CloseButton;
        public TextMeshProUGUI HintLabel;
        public TextMeshProUGUI EmptyLabel;

        [Header("列表（ScrollRect：ListContent 是行容器）")]
        public ScrollRect ListScroll;
        public RectTransform ListContent;

        [Header("弹窗（子物体 Modal 上的 WorldSaveModalView）")]
        public WorldSaveModalView Modal;

        private GameObject _rowPrefab;
        private readonly List<WorldSaveRowView> _rows = new List<WorldSaveRowView>();

        private ModalMode _modalMode = ModalMode.None;
        private string _editingSaveId;

        // 双击判定：同一行两次点击间隔不超过 DoubleClickInterval
        private string _lastClickedSaveId;
        private float _lastClickTime = -10f;

        public override string PageId => "world_save_list";

        public override string InputMap => InputMapNames.StartMenu;

        // ---------------------------------------------------------------- 生命周期

        protected override void OnBind()
        {
            _rowPrefab = UI.Assets != null ? UI.Assets.Load<GameObject>(RowPanelKey) : null;

            SearchInput.onValueChanged.AddListener(OnSearchChanged);
            CreateButton.onClick.AddListener(OnCreateClicked);
            CloseButton.onClick.AddListener(RequestClose);

            if (Modal != null)
            {
                Modal.ConfirmButton.onClick.AddListener(OnModalConfirm);
                Modal.CancelButton.onClick.AddListener(CloseModal);
                Modal.NameInput.onSubmit.AddListener(OnModalInputSubmit);
            }
        }

        protected override void OnOpen()
        {
            UI.WorldSaves.Changed += RebuildList;
            RebuildList();
            ShowHint("双击一个存档即可用该存档开始游戏");
        }

        protected override void OnClose()
        {
            if (UI.WorldSaves != null)
                UI.WorldSaves.Changed -= RebuildList;
        }

        protected override void OnUpdate(float deltaTime)
        {
            InputService input = UI.Input;
            if (input == null || !input.WasPressedThisFrame(InputActionNames.Cancel))
                return;

            if (Modal != null && Modal.IsVisible)
            {
                CloseModal();
                return;
            }

            // 输入框聚焦时 Esc 由输入框自己处理（撤销编辑）
            if (IsInputFieldFocused())
                return;

            RequestClose();
        }

        // ---------------------------------------------------------------- 对外操作

        /// <summary>关闭本列表（由 UIService 移除并销毁）。</summary>
        public void RequestClose()
        {
            if (UI != null)
                UI.ClosePanel(this);
        }

        /// <summary>在标题下方显示一条提示（例如「双击存档开始游戏」），传空字符串可隐藏。</summary>
        public void ShowHint(string message)
        {
            if (HintLabel == null)
                return;
            bool visible = !string.IsNullOrEmpty(message);
            HintLabel.text = message ?? string.Empty;
            HintLabel.gameObject.SetActive(visible);
        }

        // ---------------------------------------------------------------- 列表刷新

        private void RebuildList()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                WorldSaveRowView row = _rows[i];
                if (row != null)
                {
                    row.gameObject.SetActive(false);
                    Destroy(row.gameObject);
                }
            }
            _rows.Clear();

            List<WorldSave> saves = UI.WorldSaves.Search(SearchInput != null ? SearchInput.text : string.Empty);
            string selectedId = UI.WorldSaves.SelectedId;

            float top = 0f;
            for (int i = 0; i < saves.Count; i++)
            {
                CreateRow(saves[i], saves[i].Id == selectedId, top);
                top += RowHeight + RowSpacing;
            }

            ListContent.sizeDelta = new Vector2(0f, top);
            ListContent.anchoredPosition = Vector2.zero;

            if (ListScroll != null)
            {
                ListScroll.StopMovement();
                ListScroll.verticalNormalizedPosition = 1f;
            }

            if (EmptyLabel != null)
            {
                bool empty = saves.Count == 0;
                EmptyLabel.gameObject.SetActive(empty);
                if (empty)
                {
                    string keyword = SearchInput != null ? SearchInput.text.Trim() : string.Empty;
                    EmptyLabel.text = keyword.Length == 0
                        ? "还没有世界存档，点击右上角「新建存档」创建一个吧"
                        : $"没有找到名称包含「{keyword}」的存档";
                }
            }
        }

        private void CreateRow(WorldSave save, bool selected, float top)
        {
            if (_rowPrefab == null)
                return;

            GameObject go = Instantiate(_rowPrefab, ListContent, false);
            go.name = "Save_" + save.Id;
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = new Vector2(0f, -top);

            var row = go.GetComponent<WorldSaveRowView>();
            if (row == null)
            {
                Debug.LogError("[WorldSaveListView] Panel/WorldSaveRowPanel 预制体上缺少 WorldSaveRowView 组件");
                Destroy(go);
                return;
            }

            string saveId = save.Id;
            row.RowButton.onClick.AddListener(() => HandleRowClick(saveId));
            row.EditButton.onClick.AddListener(() => OpenRenameModal(saveId));
            row.DeleteButton.onClick.AddListener(() => OpenDeleteModal(saveId));

            row.SetSelected(selected);
            row.SetContent(save.Name, BuildMeta(save, selected));
            _rows.Add(row);
        }

        private static string BuildMeta(WorldSave save, bool selected)
        {
            string created = FormatTime(save.CreatedAtTicks);
            return selected ? $"当前使用中 · 创建于 {created}" : $"创建于 {created}";
        }

        // ---------------------------------------------------------------- 点击 / 双击

        private void HandleRowClick(string saveId)
        {
            float now = Time.unscaledTime;
            if (_lastClickedSaveId == saveId && now - _lastClickTime <= DoubleClickInterval)
            {
                _lastClickedSaveId = null;
                SelectSave(saveId);
                return;
            }

            _lastClickedSaveId = saveId;
            _lastClickTime = now;
        }

        private void SelectSave(string saveId)
        {
            if (!UI.WorldSaves.Select(saveId))
                return;

            UIService ui = UI;

            // UI 服务跨场景常驻（DontDestroyOnLoad）：先把 start_menu / 存档列表等 Panel 全部关掉，
            // 进入世界场景后不会残留主菜单界面（全部关闭后输入 Map 自动回到 gameplay）
            if (ui != null)
                ui.CloseAllPanels();

            // 加载世界场景（basic_world 已登记在 Build Settings 中）
            SceneManager.LoadScene(SceneNames.BasicWorld);
        }

        private void OnSearchChanged(string keyword)
        {
            RebuildList();
        }

        // ---------------------------------------------------------------- 增 / 改 / 删 弹窗

        private void OnCreateClicked()
        {
            _modalMode = ModalMode.Create;
            _editingSaveId = null;
            Modal.ShowInput("新建世界存档", "创建", string.Empty);
        }

        private void OpenRenameModal(string saveId)
        {
            WorldSave save = UI.WorldSaves.Find(saveId);
            if (save == null)
                return;

            _modalMode = ModalMode.Rename;
            _editingSaveId = saveId;
            Modal.ShowInput("重命名世界存档", "保存", save.Name);
        }

        private void OpenDeleteModal(string saveId)
        {
            WorldSave save = UI.WorldSaves.Find(saveId);
            if (save == null)
                return;

            _modalMode = ModalMode.Delete;
            _editingSaveId = saveId;
            Modal.ShowMessage("删除世界存档", "删除", $"确定要删除存档「{save.Name}」吗？删除后无法恢复。");
        }

        private void CloseModal()
        {
            _modalMode = ModalMode.None;
            _editingSaveId = null;
            if (Modal != null)
                Modal.Hide();
        }

        private void OnModalInputSubmit(string value)
        {
            OnModalConfirm();
        }

        private void OnModalConfirm()
        {
            if (Modal == null)
                return;

            string name = Modal.InputName;

            switch (_modalMode)
            {
                case ModalMode.Create:
                    if (!UI.WorldSaves.TryCreate(name, out _, out string createError))
                    {
                        Modal.ShowError(createError);
                        return;
                    }
                    break;

                case ModalMode.Rename:
                    if (!UI.WorldSaves.TryRename(_editingSaveId, name, out string renameError))
                    {
                        Modal.ShowError(renameError);
                        return;
                    }
                    break;

                case ModalMode.Delete:
                    UI.WorldSaves.Delete(_editingSaveId);
                    break;

                default:
                    return;
            }

            CloseModal();
        }

        private bool IsInputFieldFocused()
        {
            if (SearchInput != null && SearchInput.isFocused)
                return true;
            return Modal != null && Modal.NameInput != null && Modal.NameInput.isFocused;
        }

        private static string FormatTime(long ticks)
        {
            if (ticks <= 0 || ticks > System.DateTime.MaxValue.Ticks)
                return "—";
            return new System.DateTime(ticks).ToString("yyyy-MM-dd HH:mm");
        }
    }
}