using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Client.UI
{
    /// <summary>
    /// 搭建 uGUI 的小工具集：创建矩形节点、图片（支持圆角九宫格 Sprite）、文本、按钮、输入框、滑条、开关，
    /// 以及统一的色板过渡。主要给编辑器里的 Panel 预制体生成器（UIPanelPrefabBuilder）用，
    /// 运行时只有 UIService 用它建 Canvas/Pages 节点。
    /// </summary>
    public static class UIFactory
    {
        /// <summary>UI 层（Canvas 专用层）。</summary>
        public const int UILayer = 5;

        /// <summary>界面字体，由 UIService 在初始化时注入。</summary>
        public static TMP_FontAsset Font { get; set; }

        /// <summary>
        /// 圆角九宫格 Sprite 资产。预制体生成器（UIPanelPrefabBuilder）会在生成前注入
        /// Assets/Game/Asset/Sprite/Rounded16.png，这样 Image 上引用的是可持久化的 Sprite 资产；
        /// 为空时才退回运行时生成的内存 Sprite。
        /// </summary>
        public static Sprite RoundedSprite { get; set; }

        private static readonly Dictionary<int, Sprite> RoundedSprites = new Dictionary<int, Sprite>();

        // ---------------------------------------------------------------- 基础节点

        public static RectTransform CreateRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UILayer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
            return rt;
        }

        /// <summary>四边拉伸填满父节点（可留边距）。</summary>
        public static void Stretch(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>以单一锚点摆放：anchor/pivot 取 (0,0)~(1,1)，位置与尺寸按参考分辨率像素给出。</summary>
        public static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 anchoredPosition, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = size;
        }

        /// <summary>创建并按锚点摆放一个空的 RectTransform。</summary>
        public static RectTransform PlaceRect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 anchoredPosition, Vector2 size)
        {
            RectTransform rt = CreateRect(parent, name);
            Place(rt, anchor, pivot, anchoredPosition, size);
            return rt;
        }

        // ---------------------------------------------------------------- 圆角图

        /// <summary>
        /// 运行时生成圆角矩形的九宫格 Sprite（白色，用 Image.color 上色），按半径缓存。
        /// 半径 0 时返回 null（Image 用纯色矩形）。
        /// </summary>
        public static Sprite GetRoundedSprite(int radius)
        {
            if (radius <= 0)
                return null;
            if (RoundedSprite != null)
                return RoundedSprite;
            if (RoundedSprites.TryGetValue(radius, out Sprite cached))
                return cached;

            int size = radius * 2;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ui_round_" + radius,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // 到圆角圆心的距离，边缘 1px 做抗锯齿
                    float px = x + 0.5f;
                    float py = y + 0.5f;
                    float cx = Mathf.Clamp(px, radius, size - radius);
                    float cy = Mathf.Clamp(py, radius, size - radius);
                    float dist = Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
                    float alpha = Mathf.Clamp01(radius - dist + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            var border = new Vector4(radius, radius, radius, radius);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            sprite.name = texture.name;
            sprite.hideFlags = HideFlags.HideAndDontSave;

            RoundedSprites[radius] = sprite;
            return sprite;
        }

        // ---------------------------------------------------------------- 图片

        /// <summary>创建纯色 / 圆角图片。默认不接收射线，需要点击时由调用方置 raycastTarget = true。</summary>
        public static Image CreateImage(Transform parent, string name, Color color, int radius = 0)
        {
            RectTransform rt = CreateRect(parent, name);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            if (radius > 0)
            {
                image.sprite = GetRoundedSprite(radius);
                image.type = Image.Type.Sliced;
            }
            image.raycastTarget = false;
            return image;
        }

        // ---------------------------------------------------------------- 文本

        public static TextMeshProUGUI CreateText(Transform parent, string name, string text, float fontSize, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft, FontStyles style = FontStyles.Normal)
        {
            RectTransform rt = CreateRect(parent, name);
            var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = Font;
            label.text = text;
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = alignment;
            label.fontStyle = style;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.richText = true;
            label.raycastTarget = false;
            return label;
        }

        // ---------------------------------------------------------------- 按钮

        public static Button CreateButton(Transform parent, string name, string text, Action onClick,
            float fontSize = 30f,
            Color? normalColor = null, Color? hoverColor = null, Color? pressedColor = null,
            Color? textColor = null, int radius = 14)
        {
            RectTransform rt = CreateRect(parent, name);

            var image = rt.gameObject.AddComponent<Image>();
            if (radius > 0)
            {
                image.sprite = GetRoundedSprite(radius);
                image.type = Image.Type.Sliced;
            }
            image.color = Color.white; // 实际颜色由 Button 的 ColorTint 过渡给出
            image.raycastTarget = true;

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            Color normal = normalColor ?? UITheme.ButtonNormal;
            Color hover = hoverColor ?? UITheme.ButtonHover;
            Color pressed = pressedColor ?? UITheme.ButtonPressed;
            ColorBlock colors = button.colors;
            colors.normalColor = normal;
            colors.highlightedColor = hover;
            colors.pressedColor = pressed;
            colors.selectedColor = hover; // 键盘选中时同样可见
            colors.disabledColor = UITheme.ButtonDisabled;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            if (onClick != null)
                button.onClick.AddListener(() => onClick());

            TextMeshProUGUI label = CreateText(rt, "Label", text, fontSize, textColor ?? UITheme.Text, TextAlignmentOptions.Center);
            label.fontStyle = FontStyles.Bold;
            Stretch(label.rectTransform, 12f, 0f, 12f, 0f);
            label.overflowMode = TextOverflowModes.Ellipsis;

            return button;
        }

        // ---------------------------------------------------------------- 输入框

        /// <summary>
        /// 创建单行 TMP 输入框（含圆角背景、Text Area + RectMask2D、正文与占位文本）。
        /// 创建时先失活再配置引用，确保 TMP_InputField 的 OnEnable 能拿到完整组件。
        /// </summary>
        public static TMP_InputField CreateInputField(Transform parent, string name, string placeholderText,
            float fontSize = 28f, int characterLimit = 0)
        {
            RectTransform rt = CreateRect(parent, name);
            rt.gameObject.SetActive(false);

            var background = rt.gameObject.AddComponent<Image>();
            background.sprite = GetRoundedSprite(12);
            background.type = Image.Type.Sliced;
            background.color = UITheme.InputBackground;
            background.raycastTarget = true;

            RectTransform area = CreateRect(rt, "Text Area");
            Stretch(area, 16f, 4f, 16f, 4f);
            area.gameObject.AddComponent<RectMask2D>();

            TextMeshProUGUI text = CreateText(area, "Text", string.Empty, fontSize, UITheme.Text, TextAlignmentOptions.MidlineLeft);
            Stretch(text.rectTransform);
            text.enableWordWrapping = false;
            text.richText = false;

            TextMeshProUGUI placeholder = CreateText(area, "Placeholder", placeholderText, fontSize, UITheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            Stretch(placeholder.rectTransform);
            placeholder.enableWordWrapping = false;
            placeholder.fontStyle = FontStyles.Italic;

            var inputField = rt.gameObject.AddComponent<TMP_InputField>();
            inputField.textViewport = area;
            inputField.textComponent = text;
            inputField.placeholder = placeholder;
            inputField.fontAsset = Font;
            inputField.pointSize = fontSize;
            inputField.lineType = TMP_InputField.LineType.SingleLine;
            inputField.contentType = TMP_InputField.ContentType.Standard;
            inputField.characterLimit = characterLimit;
            inputField.customCaretColor = true;
            inputField.caretColor = UITheme.Accent;
            inputField.selectionColor = UITheme.WithAlpha(UITheme.Accent, 0.35f);
            inputField.isRichTextEditingAllowed = false;
            inputField.text = string.Empty;

            rt.gameObject.SetActive(true);
            return inputField;
        }

        // ---------------------------------------------------------------- 滑条

        /// <summary>创建水平滑条（Background / Fill Area+Fill / Handle Slide Area+Handle）。</summary>
        public static Slider CreateSlider(Transform parent, string name, float min, float max, float value, Action<float> onValueChanged)
        {
            RectTransform rt = CreateRect(parent, name);
            var slider = rt.gameObject.AddComponent<Slider>();

            Image background = CreateImage(rt, "Background", UITheme.Track, 7);
            RectTransform backgroundRt = background.rectTransform;
            backgroundRt.anchorMin = new Vector2(0f, 0.5f);
            backgroundRt.anchorMax = new Vector2(1f, 0.5f);
            backgroundRt.pivot = new Vector2(0.5f, 0.5f);
            backgroundRt.offsetMin = new Vector2(0f, -7f);
            backgroundRt.offsetMax = new Vector2(0f, 7f);

            RectTransform fillArea = CreateRect(rt, "Fill Area");
            fillArea.anchorMin = new Vector2(0f, 0.5f);
            fillArea.anchorMax = new Vector2(1f, 0.5f);
            fillArea.pivot = new Vector2(0.5f, 0.5f);
            fillArea.offsetMin = new Vector2(0f, -7f);
            fillArea.offsetMax = new Vector2(0f, 7f);

            Image fill = CreateImage(fillArea, "Fill", UITheme.Accent, 7);
            Stretch(fill.rectTransform);

            RectTransform handleArea = CreateRect(rt, "Handle Slide Area");
            Stretch(handleArea, 14f, 0f, 14f, 0f);

            Image handle = CreateImage(handleArea, "Handle", UITheme.Text, 14);
            RectTransform handleRt = handle.rectTransform;
            handleRt.anchorMin = new Vector2(0f, 0f);
            handleRt.anchorMax = new Vector2(0f, 1f);
            handleRt.pivot = new Vector2(0.5f, 0.5f);
            handleRt.sizeDelta = new Vector2(28f, 0f);
            handleRt.anchoredPosition = Vector2.zero;
            handle.raycastTarget = true;

            slider.fillRect = fill.rectTransform;
            slider.handleRect = handleRt;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = value;

            if (onValueChanged != null)
                slider.onValueChanged.AddListener(v => onValueChanged(v));
            return slider;
        }

        // ---------------------------------------------------------------- 开关

        /// <summary>创建复选开关（Background 方块 + 居中 Checkmark），初始值立即生效。</summary>
        public static Toggle CreateToggle(Transform parent, string name, bool initialValue, Action<bool> onValueChanged)
        {
            RectTransform rt = CreateRect(parent, name);
            var toggle = rt.gameObject.AddComponent<Toggle>();

            Image background = CreateImage(rt, "Background", UITheme.InputBackground, 10);
            Place(background.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(44f, 44f));
            background.raycastTarget = true;

            Image check = CreateImage(background.rectTransform, "Checkmark", UITheme.Accent, 6);
            Stretch(check.rectTransform, 9f, 9f, 9f, 9f);

            toggle.targetGraphic = background;
            toggle.graphic = check;
            // 先设为相反值再设目标值，保证 Toggle 会刷新 Checkmark 的显隐
            toggle.isOn = !initialValue;
            toggle.isOn = initialValue;

            if (onValueChanged != null)
                toggle.onValueChanged.AddListener(v => onValueChanged(v));
            return toggle;
        }
    }
}