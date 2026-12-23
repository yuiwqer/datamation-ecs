using UnityEngine;

namespace Game.Client.UI
{
    /// <summary>界面配色与尺寸常量（引用分辨率 1920 x 1080）。</summary>
    public static class UITheme
    {
        // 尺寸（参考分辨率下的像素）
        public const float ReferenceWidth = 1920f;
        public const float ReferenceHeight = 1080f;

        // 背景 / 面板
        public static readonly Color Background = Hex("0D1117");
        public static readonly Color Panel = Hex("161C26");
        public static readonly Color PanelLight = Hex("1E2633");
        public static readonly Color Dim = new Color(0f, 0f, 0f, 0.72f);
        public static readonly Color ModalDim = new Color(0f, 0f, 0f, 0.62f);

        // 列表行
        public static readonly Color RowNormal = Hex("1F2733");
        public static readonly Color RowHover = Hex("2A3749");
        public static readonly Color RowPressed = Hex("18202B");
        public static readonly Color RowSelected = Hex("1D3A5F");
        public static readonly Color RowSelectedHover = Hex("274B78");
        public static readonly Color RowSelectedPressed = Hex("17304F");

        // 按钮
        public static readonly Color ButtonNormal = Hex("253243");
        public static readonly Color ButtonHover = Hex("31455C");
        public static readonly Color ButtonPressed = Hex("1C2937");
        public static readonly Color ButtonDisabled = Hex("1F252D");

        public static readonly Color PrimaryNormal = Hex("2F855A");
        public static readonly Color PrimaryHover = Hex("38A169");
        public static readonly Color PrimaryPressed = Hex("276749");

        public static readonly Color DangerNormal = Hex("B6403A");
        public static readonly Color DangerHover = Hex("D0504A");
        public static readonly Color DangerPressed = Hex("8F2F2A");

        // 控件
        public static readonly Color InputBackground = Hex("0F141C");
        public static readonly Color Track = Hex("0F141C");
        public static readonly Color Accent = Hex("4C8DFF");
        public static readonly Color AccentSoft = Hex("8FB4FF");

        // 文字
        public static readonly Color Text = Hex("F1F5F9");
        public static readonly Color TextSecondary = Hex("93A1B3");
        public static readonly Color TextMuted = Hex("64748B");
        public static readonly Color Warning = Hex("F2C14E");
        public static readonly Color Error = Hex("FF7B72");

        /// <summary>"RRGGBB" 转颜色（不透明）。</summary>
        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color color);
            return color;
        }

        /// <summary>返回同一颜色但指定透明度。</summary>
        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}