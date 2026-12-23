using Game.Client.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Client.View
{
    /// <summary>
    /// 世界存档列表里的一行（Panel/WorldSaveRowPanel，由列表页面按需实例化到 ListContent 下）。
    /// View 负责展示与选中态样式；点击事件由页面控制器挂接。
    /// </summary>
    public sealed class WorldSaveRowView : MonoBehaviour
    {
        [Header("控件")]
        public Button RowButton;
        public Button EditButton;
        public Button DeleteButton;
        public TextMeshProUGUI NameLabel;
        public TextMeshProUGUI MetaLabel;
        public Image Background;
        public GameObject SelectedBar;

        [Header("底色：未选中")]
        public Color NormalColor = UITheme.RowNormal;
        public Color HoverColor = UITheme.RowHover;
        public Color PressedColor = UITheme.RowPressed;
        public Color MetaColor = UITheme.TextMuted;

        [Header("底色：当前选中")]
        public Color SelectedColor = UITheme.RowSelected;
        public Color SelectedHoverColor = UITheme.RowSelectedHover;
        public Color SelectedPressedColor = UITheme.RowSelectedPressed;
        public Color SelectedMetaColor = UITheme.AccentSoft;

        /// <summary>切换「当前选中存档」的高亮样式（底色 + 左侧竖条 + 副标题颜色）。</summary>
        public void SetSelected(bool selected)
        {
            if (SelectedBar != null)
                SelectedBar.SetActive(selected);

            if (RowButton != null)
            {
                ColorBlock block = RowButton.colors;
                block.normalColor = selected ? SelectedColor : NormalColor;
                block.highlightedColor = selected ? SelectedHoverColor : HoverColor;
                block.pressedColor = selected ? SelectedPressedColor : PressedColor;
                block.selectedColor = block.normalColor;
                RowButton.colors = block;
            }

            if (MetaLabel != null)
                MetaLabel.color = selected ? SelectedMetaColor : MetaColor;
        }

        /// <summary>设置这一行显示的文字。</summary>
        public void SetContent(string playerName, string meta)
        {
            if (NameLabel != null) NameLabel.text = playerName ?? string.Empty;
            if (MetaLabel != null) MetaLabel.text = meta ?? string.Empty;
        }
    }
}