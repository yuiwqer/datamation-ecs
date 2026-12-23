using System.Collections.Generic;
using Game.Client.Service;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Client.View
{
    /// <summary>
    /// 玩家档案列表 Panel（Panel/ProfileListPanel）的 View 脚本：控件引用 + 列表逻辑。
    /// 每行也是 Panel 预制体（Panel/ProfileRowPanel，ProfileRowView），按需实例化到 ListContent 下。
    ///   • 查：搜索框按名字过滤；  • 增：新建档案弹窗；  • 改：每行「编辑」弹窗重命名；  • 删：每行「删除」弹窗确认；
    ///   • 双击某一行 → 选中该档案并关闭列表，回到 start_menu 后左下角按钮显示该玩家名。
    /// （世界存档列表见 WorldSaveListView：界面结构相同，只是数据来源与双击后的行为不同。）
    /// </summary>
    public sealed class ProfileListView : UIPanelView
    {
        public const string PanelKey = "Panel/ProfileListPanel";
        public const string RowPanelKey = "Panel/ProfileRowPanel";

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

        [Header("弹窗（子物体 Modal 上的 ProfileModalView）")]
        public ProfileModalView Modal;

        private GameObject _rowPrefab;
        private readonly List<ProfileRowView> _rows = new List<ProfileRowView>();

        private ModalMode _modalMode = ModalMode.None;
        private string _editingProfileId;

        // 双击判定：同一行两次点击间隔不超过 DoubleClickInterval
        private string _lastClickedProfileId;
        private float _lastClickTime = -10f;

        public override string PageId => "profile_list";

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
            UI.Profiles.Changed += RebuildList;
            RebuildList();
        }

        protected override void OnClose()
        {
            if (UI.Profiles != null)
                UI.Profiles.Changed -= RebuildList;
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

        /// <summary>在标题下方显示一条提示，传空字符串可隐藏。</summary>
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
                ProfileRowView row = _rows[i];
                if (row != null)
                {
                    row.gameObject.SetActive(false);
                    Destroy(row.gameObject);
                }
            }
            _rows.Clear();

            List<PlayerProfile> profiles = UI.Profiles.Search(SearchInput != null ? SearchInput.text : string.Empty);
            string selectedId = UI.Profiles.SelectedId;

            float top = 0f;
            for (int i = 0; i < profiles.Count; i++)
            {
                CreateRow(profiles[i], profiles[i].Id == selectedId, top);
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
                bool empty = profiles.Count == 0;
                EmptyLabel.gameObject.SetActive(empty);
                if (empty)
                {
                    string keyword = SearchInput != null ? SearchInput.text.Trim() : string.Empty;
                    EmptyLabel.text = keyword.Length == 0
                        ? "还没有玩家档案，点击右上角「新建档案」创建一个吧"
                        : $"没有找到名称包含「{keyword}」的档案";
                }
            }
        }

        private void CreateRow(PlayerProfile profile, bool selected, float top)
        {
            if (_rowPrefab == null)
                return;

            GameObject go = Instantiate(_rowPrefab, ListContent, false);
            go.name = "Profile_" + profile.Id;
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = new Vector2(0f, -top);

            var row = go.GetComponent<ProfileRowView>();
            if (row == null)
            {
                Debug.LogError("[ProfileListView] Panel/ProfileRowPanel 预制体上缺少 ProfileRowView 组件");
                Destroy(go);
                return;
            }

            string profileId = profile.Id;
            row.RowButton.onClick.AddListener(() => HandleRowClick(profileId));
            row.EditButton.onClick.AddListener(() => OpenRenameModal(profileId));
            row.DeleteButton.onClick.AddListener(() => OpenDeleteModal(profileId));

            row.SetSelected(selected);
            row.SetContent(profile.Name, BuildMeta(profile, selected));
            _rows.Add(row);
        }

        private static string BuildMeta(PlayerProfile profile, bool selected)
        {
            string created = FormatTime(profile.CreatedAtTicks);
            return selected ? $"当前使用中 · 创建于 {created}" : $"创建于 {created}";
        }

        // ---------------------------------------------------------------- 点击 / 双击

        private void HandleRowClick(string profileId)
        {
            float now = Time.unscaledTime;
            if (_lastClickedProfileId == profileId && now - _lastClickTime <= DoubleClickInterval)
            {
                _lastClickedProfileId = null;
                SelectProfile(profileId);
                return;
            }

            _lastClickedProfileId = profileId;
            _lastClickTime = now;
        }

        private void SelectProfile(string profileId)
        {
            if (!UI.Profiles.Select(profileId))
                return;

            // 选中该档案并关闭列表；回到 start_menu 后左下角按钮文字随即变为该玩家名
            RequestClose();
        }

        private void OnSearchChanged(string keyword)
        {
            RebuildList();
        }

        // ---------------------------------------------------------------- 增 / 改 / 删 弹窗

        private void OnCreateClicked()
        {
            _modalMode = ModalMode.Create;
            _editingProfileId = null;
            Modal.ShowInput("新建玩家档案", "创建", string.Empty);
        }

        private void OpenRenameModal(string profileId)
        {
            PlayerProfile profile = UI.Profiles.Find(profileId);
            if (profile == null)
                return;

            _modalMode = ModalMode.Rename;
            _editingProfileId = profileId;
            Modal.ShowInput("重命名玩家档案", "保存", profile.Name);
        }

        private void OpenDeleteModal(string profileId)
        {
            PlayerProfile profile = UI.Profiles.Find(profileId);
            if (profile == null)
                return;

            _modalMode = ModalMode.Delete;
            _editingProfileId = profileId;
            Modal.ShowMessage("删除玩家档案", "删除", $"确定要删除档案「{profile.Name}」吗？删除后无法恢复。");
        }

        private void CloseModal()
        {
            _modalMode = ModalMode.None;
            _editingProfileId = null;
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
                    if (!UI.Profiles.TryCreate(name, out _, out string createError))
                    {
                        Modal.ShowError(createError);
                        return;
                    }
                    break;

                case ModalMode.Rename:
                    if (!UI.Profiles.TryRename(_editingProfileId, name, out string renameError))
                    {
                        Modal.ShowError(renameError);
                        return;
                    }
                    break;

                case ModalMode.Delete:
                    UI.Profiles.Delete(_editingProfileId);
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