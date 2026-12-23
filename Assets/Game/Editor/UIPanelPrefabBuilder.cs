using System;
using System.Collections.Generic;
using System.IO;
using Game.Client.Service;
using Game.Client.UI;
using Game.Client.View;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Game.EditorTools
{
    /// <summary>
    /// Panel 预制体生成器：用代码搭出各页面 Panel 的 uGUI 层级、挂上 View 层脚本（并绑好控件引用），
    /// 保存为 Assets/Game/Asset/Panel/*.prefab（同时生成圆角 Sprite 资产、顺手补齐缺失材质的字体）。
    /// 生成的预制体可以直接在 Unity 里打开微调；重新生成会覆盖。
    ///
    /// 触发方式：
    ///   ① 编辑器加载后发现预制体缺失 → 自动生成一次（写入 Prefabs 后不再重复执行）；
    ///   ② 菜单 Game/UI/Rebuild Panel Prefabs 手动重建。
    /// 说明：生成时会在当前打开的场景里临时建节点，保存成预制体后立即销毁；场景内容不会改变。
    /// </summary>
    public static class UIPanelPrefabBuilder
    {
        public const string PanelFolder = "Assets/Game/Asset/Panel";
        public const string SpriteFolder = "Assets/Game/Asset/Sprite";
        public const string RoundedSpritePath = SpriteFolder + "/Rounded16.png";
        public const string FontPath = "Assets/Game/Asset/Font/msyh SDF.asset";

        /// <summary>
        /// 界面文案里实际用到汉字（由 Client 源码与 Panel 预制体文本中提取，改文案后重新提取即可）。
        /// 用于在编辑器里预烘进字体图集，避免运行时依赖动态加字。
        /// </summary>
        private const string UiCjkCharacters =
            "\u00B7\u2014\u2026\u3002\u300C\u300D\u4E00\u4E0A\u4E0B\u4E0D\u4E0E\u4E16" +
            "\u4E2A\u4E2D\u4E3A\u4E3B\u4E8E\u4EA1\u4EA7\u4EF6\u4F1A\u4F53\u4F7F\u4F9B" +
            "\u4FDD\u4FEE\u505C\u5165\u5168\u5173\u5185\u518C\u5199\u51FA\u51FB\u5217" +
            "\u521B\u521D\u5220\u5230\u5236\u524D\u529F\u52A8\u5305\u5316\u5355\u5373" +
            "\u53CC\u53D6\u53D7\u53EF\u53F3\u540C\u540D\u540E\u5417\u5427\u542B\u542F" +
            "\u547D\u54CD\u5668\u56DE\u56FE\u5728\u578B\u57FA\u5904\u590D\u591A\u592E" +
            "\u5931\u59CB\u5B50\u5B57\u5B58\u5B9A\u5B9E\u5BB6\u5BB9\u5BF9\u5C06\u5C11" +
            "\u5C1D\u5C4F\u5DE6\u5DF2\u5E95\u5EFA\u5F00\u5F20\u5F39\u5F53\u5F55\u5F71" +
            "\u5F85\u6001\u6062\u620F\u6210\u6216\u6218\u6253\u6267\u627E\u62E9\u6301" +
            "\u6302\u6309\u6362\u63A5\u63A7\u63D0\u641C\u6539\u653B\u6548\u6587\u6597" +
            "\u65B0\u65E0\u65F6\u662F\u663E\u6682\u6700\u6709\u672A\u672C\u6750\u6790" +
            "\u67D3\u6807\u6839\u6848\u6863\u6B21\u6B7B\u6CA1\u6CD5\u6CE8\u6D88\u6E32" +
            "\u6E38\u70B9\u70D8\u7269\u72B6\u73A9\u7406\u751F\u7528\u754C\u7684\u76EE" +
            "\u7740\u7840\u786E\u793A\u79D2\u79F0\u79FB\u7A7A\u7A97\u7ACB\u7B26\u7C7B" +
            "\u7D22\u7EC4\u7EE7\u7EED\u7F16\u7F3A\u7F6E\u80FD\u81EA\u8272\u8282\u836F" +
            "\u83DC\u8840\u884C\u8865\u8868\u8981\u89D2\u89E3\u8BA4\u8BBE\u8BD5\u8BE5" +
            "\u8BF7\u8BFB\u8C61\u8D25\u8D28\u8D44\u8DF3\u8F91\u8F93\u8FC7\u8FD4\u8FD8" +
            "\u8FDB\u9000\u9009\u90E8\u91CC\u91CD\u91CF\u94AE\u952E\u95ED\u95F4\u9664" +
            "\u9694\u96C6\u9700\u97F3\u9876\u9884\u9898\u9ED8\u9F50\uFF08\uFF09\uFF0C" +
            "\uFF1A\uFF1B\uFF1F" +
            // 联机（NetPanel / 联机 HUD / 联机提示文案）用字
            "\u8054\u673A\u670D\u5E76\u52A0\u586B\u5730\u5740\u4F8B\u5982\u6211\u6B63\u7B49\u52A1\u5FEB\u7167\u624B\u53E6\u559D\u4F60\u88AB\u00D7" +
            "\u51B7\u5374\u5C31\u7EEA\u8FDE\u7AEF\u53E3\u76D1\u542C\u5360\u8D85\u62D2\u7EDD\u534F\u8BAE\u7248\u81F4\u606F\u683C\u5F0F\u9519\u8BEF\u65AD\u5F02\u5E38";

        /// <summary>圆角 Sprite 的切角半径（像素，九宫格边距同值）。</summary>
        private const int Rounded = 16;

        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        private static readonly Vector2 TopRight = new Vector2(1f, 1f);
        private static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
        private static readonly Vector2 BottomRight = new Vector2(1f, 0f);
        private static readonly Vector2 LeftMiddle = new Vector2(0f, 0.5f);
        private static readonly Vector2 RightMiddle = new Vector2(1f, 0.5f);

        private static readonly string[] PanelFiles =
        {
            "StartMenuPanel.prefab",
            "ProfileRowPanel.prefab",
            "ProfileListPanel.prefab",
            "WorldSaveRowPanel.prefab",
            "WorldSaveListPanel.prefab",
            "SettingsPanel.prefab",
            "ExitConfirmPanel.prefab",
            "GamePanel.prefab",
            "PausePanel.prefab",
            "NetPanel.prefab",
        };

        // ---------------------------------------------------------------- 入口

        [InitializeOnLoadMethod]
        private static void RegisterAutoBuild()
        {
            EditorApplication.delayCall += AutoBuildIfNeeded;
        }

        private static void AutoBuildIfNeeded()
        {
            try
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    return;
                if (AllPanelsExist())
                {
                    // 预制体已存在：只补做「字体字符预烘」检查（通常一次后即跳过）
                    EnsureFontCharacters();
                    return;
                }
                BuildAll();
                Debug.Log("[UIPanelPrefabBuilder] 已自动生成 Panel 预制体：" + PanelFolder);
            }
            catch (Exception e)
            {
                Debug.LogError("[UIPanelPrefabBuilder] 自动生成 Panel 预制体失败，可尝试菜单 Game/UI/Rebuild Panel Prefabs：\n" + e);
            }
        }

        [MenuItem("Game/UI/Rebuild Panel Prefabs")]
        private static void RebuildFromMenu()
        {
            BuildAll();
            Debug.Log("[UIPanelPrefabBuilder] Panel 预制体已重新生成：" + PanelFolder);
        }

        public static void BuildAll()
        {
            EnsureFolder(SpriteFolder);
            EnsureFolder(PanelFolder);
            RepairFontMaterial();
            EnsureFontCharacters();

            UIFactory.Font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (UIFactory.Font == null)
                Debug.LogWarning("[UIPanelPrefabBuilder] 没找到字体资产：" + FontPath + "，生成的文本将使用 TMP 默认字体");
            UIFactory.RoundedSprite = EnsureRoundedSprite();

            BuildStartMenuPanel();
            BuildProfileRowPanel();
            BuildProfileListPanel();
            BuildWorldSaveRowPanel();
            BuildWorldSaveListPanel();
            BuildSettingsPanel();
            BuildExitConfirmPanel();
            BuildGamePanel();
            BuildPausePanel();
            BuildNetPanel();

            AssetDatabase.SaveAssets();
        }

        private static bool AllPanelsExist()
        {
            if (!AssetDatabase.IsValidFolder(PanelFolder))
                return false;
            for (int i = 0; i < PanelFiles.Length; i++)
            {
                if (!File.Exists(ToAbsolutePath(PanelFolder + "/" + PanelFiles[i])))
                    return false;
            }
            return true;
        }

        /// <summary>把 Unity 资产路径（Assets/...）转成磁盘绝对路径，避免依赖编辑器当前工作目录。</summary>
        private static string ToAbsolutePath(string assetPath)
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string name = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static void SavePanel(GameObject root, string fileName)
        {
            string path = PanelFolder + "/" + fileName;
            try
            {
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // ---------------------------------------------------------------- 资产修补

        /// <summary>
        /// 工程里的 msyh SDF 字体资产当初生成时没拿到材质（创建那一刻 TMP 着色器还未导入），
        /// 这里按 TMP 自己的做法把 SDF 材质补成字体的子资产并写回；已带材质时不动。
        /// </summary>
        private static void RepairFontMaterial()
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null || font.material != null)
                return;

            ShaderUtilities.GetShaderPropertyIDs();
            Shader shader = Shader.Find("TextMeshPro/Distance Field");
            if (shader == null)
                shader = Shader.Find("TextMeshPro/Mobile/Distance Field");
            if (shader == null)
            {
                Debug.LogWarning("[UIPanelPrefabBuilder] 找不到 TextMeshPro SDF 着色器，跳过字体材质修补");
                return;
            }

            var material = new Material(shader) { name = font.name + " Atlas Material" };
            if (font.atlasTextures != null && font.atlasTextures.Length > 0 && font.atlasTextures[0] != null)
                material.SetTexture(ShaderUtilities.ID_MainTex, font.atlasTexture);
            material.SetFloat(ShaderUtilities.ID_TextureWidth, font.atlasWidth);
            material.SetFloat(ShaderUtilities.ID_TextureHeight, font.atlasHeight);
            material.SetFloat(ShaderUtilities.ID_GradientScale, font.atlasPadding + 1);
            material.SetFloat(ShaderUtilities.ID_WeightNormal, font.normalStyle);
            material.SetFloat(ShaderUtilities.ID_WeightBold, font.boldStyle);

            AssetDatabase.AddObjectToAsset(material, font);
            font.material = material;
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();
            Debug.Log("[UIPanelPrefabBuilder] 已为字体资产补齐 SDF 材质：" + FontPath);
        }

        /// <summary>
        /// 把界面用到的字符（可打印 ASCII + 界面文案汉字）在编辑器里预烘进字体图集：
        /// 这样运行时直接查字符表即可显示，不依赖 Dynamic 图集的运行时加字。
        /// 同时打开 Multi Atlas Textures，字符超过一张 1024 图集容量时可以继续追加图集。
        /// </summary>
        private static void EnsureFontCharacters()
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null || font.atlasPopulationMode != AtlasPopulationMode.Dynamic)
                return;

            string charset = BuildUiCharset();
            List<char> missingBefore;
            if (font.HasCharacters(charset, out missingBefore) && missingBefore.Count == 0)
                return;

            if (!font.isMultiAtlasTexturesEnabled)
            {
                font.isMultiAtlasTexturesEnabled = true;
                EditorUtility.SetDirty(font);
            }

            string missing;
            bool ok = font.TryAddCharacters(charset, out missing);
            Debug.Log("[UIPanelPrefabBuilder] 字体字符预烘：ok=" + ok
                + "，缺失 " + (missing == null ? 0 : missing.Length) + " 个"
                + (string.IsNullOrEmpty(missing) ? "" : "：" + missing)
                + "；字符表 " + font.characterTable.Count + " 个，图集 " + font.atlasTextures.Length + " 张");

            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();
        }

        private static string BuildUiCharset()
        {
            var sb = new System.Text.StringBuilder(512);
            for (char c = (char)0x20; c <= (char)0x7E; c++)
                sb.Append(c);

            string cjk = UiCjkCharacters;
            for (int i = 0; i < cjk.Length; i++)
            {
                char c = cjk[i];
                // 零宽/控制类字符由 TMP 自己合成，不需要进图集
                if (c < 0x20 || c == '\u200B' || c == '\u200E' || c == '\u200F' || c == '\u2060')
                    continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>生成（或复用）圆角九宫格 Sprite 资产 Assets/Game/Asset/Sprite/Rounded16.png。</summary>
        private static Sprite EnsureRoundedSprite()
        {
            Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(RoundedSpritePath);
            if (existing != null)
                return existing;

            int radius = Rounded;
            int size = radius * 2;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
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
            texture.Apply();
            File.WriteAllBytes(ToAbsolutePath(RoundedSpritePath), texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);

            AssetDatabase.Refresh();
            AssetDatabase.ImportAsset(RoundedSpritePath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(RoundedSpritePath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spriteBorder = new Vector4(radius, radius, radius, radius);
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(RoundedSpritePath);
        }

        // ---------------------------------------------------------------- 1. 主菜单

        private static void BuildStartMenuPanel()
        {
            RectTransform root = UIFactory.CreateRect(null, "StartMenuPanel");
            UIFactory.Stretch(root);
            var view = root.gameObject.AddComponent<StartMenuView>();

            Image background = UIFactory.CreateImage(root, "Background", UITheme.Background);
            UIFactory.Stretch(background.rectTransform);
            background.raycastTarget = true;

            // 顶部装饰条
            Image stripe = UIFactory.CreateImage(root, "TopStripe", UITheme.Accent);
            stripe.rectTransform.anchorMin = new Vector2(0f, 1f);
            stripe.rectTransform.anchorMax = new Vector2(1f, 1f);
            stripe.rectTransform.pivot = new Vector2(0.5f, 1f);
            stripe.rectTransform.offsetMin = new Vector2(0f, -6f);
            stripe.rectTransform.offsetMax = Vector2.zero;

            TextMeshProUGUI title = UIFactory.CreateText(root, "Title", "TEST REGISTRY ECS", 86f, UITheme.Text,
                TextAlignmentOptions.Center, FontStyles.Bold);
            title.characterSpacing = 6f;
            UIFactory.Place(title.rectTransform, Center, Center, new Vector2(0f, 300f), new Vector2(1400f, 120f));

            TextMeshProUGUI subtitle = UIFactory.CreateText(root, "Subtitle", "主菜单", 32f, UITheme.TextSecondary,
                TextAlignmentOptions.Center);
            UIFactory.Place(subtitle.rectTransform, Center, Center, new Vector2(0f, 212f), new Vector2(600f, 48f));

            // 中央按钮组：开始游戏 / 联机游戏 / 设置 / 退出游戏
            Button startButton = UIFactory.CreateButton(root, "StartButton", "开始游戏", null, 36f,
                UITheme.PrimaryNormal, UITheme.PrimaryHover, UITheme.PrimaryPressed, UITheme.Text, Rounded);
            UIFactory.Place((RectTransform)startButton.transform, Center, Center, new Vector2(0f, 100f), new Vector2(440f, 84f));

            Button netButton = UIFactory.CreateButton(root, "NetButton", "联机游戏", null, 32f);
            UIFactory.Place((RectTransform)netButton.transform, Center, Center, new Vector2(0f, 0f), new Vector2(440f, 76f));

            Button settingsButton = UIFactory.CreateButton(root, "SettingsButton", "设置", null, 32f);
            UIFactory.Place((RectTransform)settingsButton.transform, Center, Center, new Vector2(0f, -92f), new Vector2(440f, 76f));

            Button exitButton = UIFactory.CreateButton(root, "ExitButton", "退出游戏", null, 32f);
            UIFactory.Place((RectTransform)exitButton.transform, Center, Center, new Vector2(0f, -184f), new Vector2(440f, 76f));

            // 左下角：玩家档案
            TextMeshProUGUI caption = UIFactory.CreateText(root, "ProfileCaption", "当前玩家档案", 22f, UITheme.TextMuted);
            UIFactory.Place(caption.rectTransform, BottomLeft, BottomLeft, new Vector2(54f, 128f), new Vector2(320f, 32f));

            Button profileButton = UIFactory.CreateButton(root, "ProfileButton", "玩家档案", null, 26f, radius: Rounded);
            UIFactory.Place((RectTransform)profileButton.transform, BottomLeft, BottomLeft, new Vector2(48f, 48f), new Vector2(320f, 70f));
            TextMeshProUGUI profileLabel = profileButton.GetComponentInChildren<TextMeshProUGUI>();
            profileLabel.overflowMode = TextOverflowModes.Ellipsis;

            // View 引用绑定
            view.StartButton = startButton;
            view.NetButton = netButton;
            view.SettingsButton = settingsButton;
            view.ExitButton = exitButton;
            view.ProfileButton = profileButton;
            view.ProfileLabel = profileLabel;

            SavePanel(root.gameObject, "StartMenuPanel.prefab");
        }

        // ---------------------------------------------------------------- 2. 世界存档行

        private static void BuildWorldSaveRowPanel()
        {
            RectTransform root = UIFactory.CreateRect(null, "WorldSaveRowPanel");
            // 行模板：顶部拉伸锚点，宽度跟随 ListContent（左右共留 32 像素），高度 88
            root.anchorMin = new Vector2(0f, 1f);
            root.anchorMax = new Vector2(1f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.anchoredPosition = Vector2.zero;
            root.sizeDelta = new Vector2(-32f, 88f);

            var view = root.gameObject.AddComponent<WorldSaveRowView>();

            var background = root.gameObject.AddComponent<Image>();
            background.sprite = UIFactory.GetRoundedSprite(Rounded);
            background.type = Image.Type.Sliced;
            background.color = Color.white;
            background.raycastTarget = true;

            var rowButton = root.gameObject.AddComponent<Button>();
            rowButton.targetGraphic = background;
            ColorBlock block = rowButton.colors;
            block.normalColor = UITheme.RowNormal;
            block.highlightedColor = UITheme.RowHover;
            block.pressedColor = UITheme.RowPressed;
            block.selectedColor = UITheme.RowNormal;
            block.disabledColor = UITheme.ButtonDisabled;
            block.colorMultiplier = 1f;
            block.fadeDuration = 0.08f;
            rowButton.colors = block;

            Image selectedBar = UIFactory.CreateImage(root, "SelectedBar", UITheme.Accent);
            UIFactory.Place(selectedBar.rectTransform, LeftMiddle, LeftMiddle, new Vector2(8f, 0f), new Vector2(6f, 66f));
            selectedBar.gameObject.SetActive(false);

            TextMeshProUGUI nameLabel = UIFactory.CreateText(root, "Name", "存档名", 30f, UITheme.Text,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UIFactory.Place(nameLabel.rectTransform, LeftMiddle, LeftMiddle, new Vector2(30f, 15f), new Vector2(900f, 40f));
            nameLabel.overflowMode = TextOverflowModes.Ellipsis;

            TextMeshProUGUI metaLabel = UIFactory.CreateText(root, "Meta", "创建于 —", 20f, UITheme.TextMuted);
            UIFactory.Place(metaLabel.rectTransform, LeftMiddle, LeftMiddle, new Vector2(30f, -20f), new Vector2(900f, 28f));

            Button renameButton = UIFactory.CreateButton(root, "RenameButton", "编辑", null, 22f, radius: Rounded);
            UIFactory.Place((RectTransform)renameButton.transform, RightMiddle, RightMiddle, new Vector2(-134f, 0f), new Vector2(100f, 52f));

            Button deleteButton = UIFactory.CreateButton(root, "DeleteButton", "删除", null, 22f,
                UITheme.DangerNormal, UITheme.DangerHover, UITheme.DangerPressed, UITheme.Text, Rounded);
            UIFactory.Place((RectTransform)deleteButton.transform, RightMiddle, RightMiddle, new Vector2(-22f, 0f), new Vector2(100f, 52f));

            // View 引用绑定
            view.RowButton = rowButton;
            view.EditButton = renameButton;
            view.DeleteButton = deleteButton;
            view.NameLabel = nameLabel;
            view.MetaLabel = metaLabel;
            view.Background = background;
            view.SelectedBar = selectedBar.gameObject;

            SavePanel(root.gameObject, "WorldSaveRowPanel.prefab");
        }

        // ---------------------------------------------------------------- 3. 世界存档列表

        private static void BuildWorldSaveListPanel()
        {
            RectTransform root = UIFactory.CreateRect(null, "WorldSaveListPanel");
            UIFactory.Stretch(root);
            var view = root.gameObject.AddComponent<WorldSaveListView>();

            Image dim = UIFactory.CreateImage(root, "Dim", UITheme.Dim);
            UIFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            Image panel = UIFactory.CreateImage(root, "Panel", UITheme.Panel, Rounded);
            panel.raycastTarget = true;
            UIFactory.Place(panel.rectTransform, Center, Center, Vector2.zero, new Vector2(1320f, 900f));
            Transform panelRoot = panel.rectTransform;

            TextMeshProUGUI title = UIFactory.CreateText(panelRoot, "Title", "世界存档", 48f, UITheme.Text,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UIFactory.Place(title.rectTransform, TopLeft, TopLeft, new Vector2(52f, -34f), new Vector2(500f, 64f));

            Button closeButton = UIFactory.CreateButton(panelRoot, "CloseButton", "关闭", null, 26f);
            UIFactory.Place((RectTransform)closeButton.transform, TopRight, TopRight, new Vector2(-44f, -38f), new Vector2(132f, 56f));

            TMP_InputField searchInput = UIFactory.CreateInputField(panelRoot, "SearchInput", "搜索存档名…", 26f);
            UIFactory.Place((RectTransform)searchInput.transform, TopLeft, TopLeft, new Vector2(52f, -124f), new Vector2(620f, 62f));

            Button createButton = UIFactory.CreateButton(panelRoot, "CreateButton", "新建存档", null, 28f,
                UITheme.Accent, UITheme.Hex("6BA5FF"), UITheme.Hex("3573D9"), UITheme.Text, Rounded);
            UIFactory.Place((RectTransform)createButton.transform, TopRight, TopRight, new Vector2(-52f, -124f), new Vector2(220f, 62f));

            TextMeshProUGUI hintLabel = UIFactory.CreateText(panelRoot, "Hint", string.Empty, 24f, UITheme.Warning);
            UIFactory.Place(hintLabel.rectTransform, TopLeft, TopLeft, new Vector2(56f, -202f), new Vector2(1100f, 36f));
            hintLabel.gameObject.SetActive(false);

            // 列表区：ListArea(透明 Image + ScrollRect) > Viewport(RectMask2D) > Content(行容器)
            RectTransform area = UIFactory.CreateRect(panelRoot, "ListArea");
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.pivot = new Vector2(0.5f, 0.5f);
            area.offsetMin = new Vector2(36f, 60f);
            area.offsetMax = new Vector2(-36f, -240f);
            var areaImage = area.gameObject.AddComponent<Image>();
            areaImage.color = new Color(0f, 0f, 0f, 0.001f);
            areaImage.raycastTarget = true;

            RectTransform viewport = UIFactory.CreateRect(area, "Viewport");
            UIFactory.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();

            RectTransform content = UIFactory.CreateRect(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var listScroll = area.gameObject.AddComponent<ScrollRect>();
            listScroll.viewport = viewport;
            listScroll.content = content;
            listScroll.horizontal = false;
            listScroll.vertical = true;
            listScroll.movementType = ScrollRect.MovementType.Clamped;
            listScroll.inertia = true;
            listScroll.decelerationRate = 0.135f;
            listScroll.scrollSensitivity = 45f;

            TextMeshProUGUI emptyLabel = UIFactory.CreateText(root, "EmptyLabel", string.Empty, 28f, UITheme.TextMuted,
                TextAlignmentOptions.Center);
            UIFactory.Place(emptyLabel.rectTransform, Center, Center, new Vector2(0f, -90f), new Vector2(1000f, 60f));
            emptyLabel.gameObject.SetActive(false);

            // ---- 弹窗（Modal 子物体） ----
            RectTransform modalRoot = UIFactory.CreateRect(root, "Modal");
            UIFactory.Stretch(modalRoot);
            var modalView = modalRoot.gameObject.AddComponent<WorldSaveModalView>();

            Image modalDim = UIFactory.CreateImage(modalRoot, "ModalDim", UITheme.ModalDim);
            UIFactory.Stretch(modalDim.rectTransform);
            modalDim.raycastTarget = true;

            Image modalPanel = UIFactory.CreateImage(modalRoot, "ModalPanel", UITheme.PanelLight, Rounded);
            modalPanel.raycastTarget = true;
            UIFactory.Place(modalPanel.rectTransform, Center, Center, Vector2.zero, new Vector2(700f, 420f));
            Transform modalPanelRoot = modalPanel.rectTransform;

            TextMeshProUGUI modalTitle = UIFactory.CreateText(modalPanelRoot, "Title", "标题", 38f, UITheme.Text,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UIFactory.Place(modalTitle.rectTransform, TopLeft, TopLeft, new Vector2(44f, -30f), new Vector2(600f, 56f));

            TMP_InputField nameInput = UIFactory.CreateInputField(modalPanelRoot, "NameInput", "输入存档名…", 30f,
                WorldSaveService.MaxNameLength);
            UIFactory.Place((RectTransform)nameInput.transform, Center, Center, new Vector2(0f, 6f), new Vector2(600f, 70f));

            TextMeshProUGUI modalMessage = UIFactory.CreateText(modalPanelRoot, "Message", string.Empty, 28f, UITheme.TextSecondary,
                TextAlignmentOptions.Center);
            modalMessage.enableWordWrapping = true;
            UIFactory.Place(modalMessage.rectTransform, Center, Center, new Vector2(0f, 6f), new Vector2(600f, 100f));
            modalMessage.gameObject.SetActive(false);

            TextMeshProUGUI modalError = UIFactory.CreateText(modalPanelRoot, "Error", string.Empty, 22f, UITheme.Error);
            UIFactory.Place(modalError.rectTransform, Center, Center, new Vector2(0f, -62f), new Vector2(600f, 34f));

            Button modalCancelButton = UIFactory.CreateButton(modalPanelRoot, "ModalCancelButton", "取消", null, 28f);
            UIFactory.Place((RectTransform)modalCancelButton.transform, BottomRight, BottomRight, new Vector2(-44f, 34f), new Vector2(170f, 60f));

            Button modalConfirmButton = UIFactory.CreateButton(modalPanelRoot, "ModalConfirmButton", "确定", null, 28f,
                UITheme.Accent, UITheme.Hex("6BA5FF"), UITheme.Hex("3573D9"), UITheme.Text, Rounded);
            UIFactory.Place((RectTransform)modalConfirmButton.transform, BottomRight, BottomRight, new Vector2(-230f, 34f), new Vector2(170f, 60f));
            TextMeshProUGUI modalConfirmLabel = modalConfirmButton.GetComponentInChildren<TextMeshProUGUI>();

            modalView.TitleLabel = modalTitle;
            modalView.MessageLabel = modalMessage;
            modalView.NameInput = nameInput;
            modalView.ErrorLabel = modalError;
            modalView.ConfirmLabel = modalConfirmLabel;
            modalView.ConfirmButton = modalConfirmButton;
            modalView.CancelButton = modalCancelButton;

            modalRoot.gameObject.SetActive(false);

            // View 引用绑定
            view.SearchInput = searchInput;
            view.CreateButton = createButton;
            view.CloseButton = closeButton;
            view.HintLabel = hintLabel;
            view.EmptyLabel = emptyLabel;
            view.ListScroll = listScroll;
            view.ListContent = content;
            view.Modal = modalView;

            SavePanel(root.gameObject, "WorldSaveListPanel.prefab");
        }

        // ---------------------------------------------------------------- 4. 玩家档案行

        private static void BuildProfileRowPanel()
        {
            RectTransform root = UIFactory.CreateRect(null, "ProfileRowPanel");
            // 行模板：顶部拉伸锚点，宽度跟随 ListContent（左右共留 32 像素），高度 88
            root.anchorMin = new Vector2(0f, 1f);
            root.anchorMax = new Vector2(1f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.anchoredPosition = Vector2.zero;
            root.sizeDelta = new Vector2(-32f, 88f);

            var view = root.gameObject.AddComponent<ProfileRowView>();

            var background = root.gameObject.AddComponent<Image>();
            background.sprite = UIFactory.GetRoundedSprite(Rounded);
            background.type = Image.Type.Sliced;
            background.color = Color.white;
            background.raycastTarget = true;

            var rowButton = root.gameObject.AddComponent<Button>();
            rowButton.targetGraphic = background;
            ColorBlock block = rowButton.colors;
            block.normalColor = UITheme.RowNormal;
            block.highlightedColor = UITheme.RowHover;
            block.pressedColor = UITheme.RowPressed;
            block.selectedColor = UITheme.RowNormal;
            block.disabledColor = UITheme.ButtonDisabled;
            block.colorMultiplier = 1f;
            block.fadeDuration = 0.08f;
            rowButton.colors = block;

            Image selectedBar = UIFactory.CreateImage(root, "SelectedBar", UITheme.Accent);
            UIFactory.Place(selectedBar.rectTransform, LeftMiddle, LeftMiddle, new Vector2(8f, 0f), new Vector2(6f, 66f));
            selectedBar.gameObject.SetActive(false);

            TextMeshProUGUI nameLabel = UIFactory.CreateText(root, "Name", "玩家名", 30f, UITheme.Text,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UIFactory.Place(nameLabel.rectTransform, LeftMiddle, LeftMiddle, new Vector2(30f, 15f), new Vector2(900f, 40f));
            nameLabel.overflowMode = TextOverflowModes.Ellipsis;

            TextMeshProUGUI metaLabel = UIFactory.CreateText(root, "Meta", "创建于 —", 20f, UITheme.TextMuted);
            UIFactory.Place(metaLabel.rectTransform, LeftMiddle, LeftMiddle, new Vector2(30f, -20f), new Vector2(900f, 28f));

            Button renameButton = UIFactory.CreateButton(root, "RenameButton", "编辑", null, 22f, radius: Rounded);
            UIFactory.Place((RectTransform)renameButton.transform, RightMiddle, RightMiddle, new Vector2(-134f, 0f), new Vector2(100f, 52f));

            Button deleteButton = UIFactory.CreateButton(root, "DeleteButton", "删除", null, 22f,
                UITheme.DangerNormal, UITheme.DangerHover, UITheme.DangerPressed, UITheme.Text, Rounded);
            UIFactory.Place((RectTransform)deleteButton.transform, RightMiddle, RightMiddle, new Vector2(-22f, 0f), new Vector2(100f, 52f));

            // View 引用绑定
            view.RowButton = rowButton;
            view.EditButton = renameButton;
            view.DeleteButton = deleteButton;
            view.NameLabel = nameLabel;
            view.MetaLabel = metaLabel;
            view.Background = background;
            view.SelectedBar = selectedBar.gameObject;

            SavePanel(root.gameObject, "ProfileRowPanel.prefab");
        }

        // ---------------------------------------------------------------- 5. 玩家档案列表

        private static void BuildProfileListPanel()
        {
            RectTransform root = UIFactory.CreateRect(null, "ProfileListPanel");
            UIFactory.Stretch(root);
            var view = root.gameObject.AddComponent<ProfileListView>();

            Image dim = UIFactory.CreateImage(root, "Dim", UITheme.Dim);
            UIFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            Image panel = UIFactory.CreateImage(root, "Panel", UITheme.Panel, Rounded);
            panel.raycastTarget = true;
            UIFactory.Place(panel.rectTransform, Center, Center, Vector2.zero, new Vector2(1320f, 900f));
            Transform panelRoot = panel.rectTransform;

            TextMeshProUGUI title = UIFactory.CreateText(panelRoot, "Title", "玩家档案", 48f, UITheme.Text,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UIFactory.Place(title.rectTransform, TopLeft, TopLeft, new Vector2(52f, -34f), new Vector2(500f, 64f));

            Button closeButton = UIFactory.CreateButton(panelRoot, "CloseButton", "关闭", null, 26f);
            UIFactory.Place((RectTransform)closeButton.transform, TopRight, TopRight, new Vector2(-44f, -38f), new Vector2(132f, 56f));

            TMP_InputField searchInput = UIFactory.CreateInputField(panelRoot, "SearchInput", "搜索玩家名…", 26f);
            UIFactory.Place((RectTransform)searchInput.transform, TopLeft, TopLeft, new Vector2(52f, -124f), new Vector2(620f, 62f));

            Button createButton = UIFactory.CreateButton(panelRoot, "CreateButton", "新建档案", null, 28f,
                UITheme.Accent, UITheme.Hex("6BA5FF"), UITheme.Hex("3573D9"), UITheme.Text, Rounded);
            UIFactory.Place((RectTransform)createButton.transform, TopRight, TopRight, new Vector2(-52f, -124f), new Vector2(220f, 62f));

            TextMeshProUGUI hintLabel = UIFactory.CreateText(panelRoot, "Hint", string.Empty, 24f, UITheme.Warning);
            UIFactory.Place(hintLabel.rectTransform, TopLeft, TopLeft, new Vector2(56f, -202f), new Vector2(1100f, 36f));
            hintLabel.gameObject.SetActive(false);

            // 列表区：ListArea(透明 Image + ScrollRect) > Viewport(RectMask2D) > Content(行容器)
            RectTransform area = UIFactory.CreateRect(panelRoot, "ListArea");
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.pivot = new Vector2(0.5f, 0.5f);
            area.offsetMin = new Vector2(36f, 60f);
            area.offsetMax = new Vector2(-36f, -240f);
            var areaImage = area.gameObject.AddComponent<Image>();
            areaImage.color = new Color(0f, 0f, 0f, 0.001f);
            areaImage.raycastTarget = true;

            RectTransform viewport = UIFactory.CreateRect(area, "Viewport");
            UIFactory.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();

            RectTransform content = UIFactory.CreateRect(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var listScroll = area.gameObject.AddComponent<ScrollRect>();
            listScroll.viewport = viewport;
            listScroll.content = content;
            listScroll.horizontal = false;
            listScroll.vertical = true;
            listScroll.movementType = ScrollRect.MovementType.Clamped;
            listScroll.inertia = true;
            listScroll.decelerationRate = 0.135f;
            listScroll.scrollSensitivity = 45f;

            TextMeshProUGUI emptyLabel = UIFactory.CreateText(root, "EmptyLabel", string.Empty, 28f, UITheme.TextMuted,
                TextAlignmentOptions.Center);
            UIFactory.Place(emptyLabel.rectTransform, Center, Center, new Vector2(0f, -90f), new Vector2(1000f, 60f));
            emptyLabel.gameObject.SetActive(false);

            // ---- 弹窗（Modal 子物体） ----
            RectTransform modalRoot = UIFactory.CreateRect(root, "Modal");
            UIFactory.Stretch(modalRoot);
            var modalView = modalRoot.gameObject.AddComponent<ProfileModalView>();

            Image modalDim = UIFactory.CreateImage(modalRoot, "ModalDim", UITheme.ModalDim);
            UIFactory.Stretch(modalDim.rectTransform);
            modalDim.raycastTarget = true;

            Image modalPanel = UIFactory.CreateImage(modalRoot, "ModalPanel", UITheme.PanelLight, Rounded);
            modalPanel.raycastTarget = true;
            UIFactory.Place(modalPanel.rectTransform, Center, Center, Vector2.zero, new Vector2(700f, 420f));
            Transform modalPanelRoot = modalPanel.rectTransform;

            TextMeshProUGUI modalTitle = UIFactory.CreateText(modalPanelRoot, "Title", "标题", 38f, UITheme.Text,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UIFactory.Place(modalTitle.rectTransform, TopLeft, TopLeft, new Vector2(44f, -30f), new Vector2(600f, 56f));

            TMP_InputField nameInput = UIFactory.CreateInputField(modalPanelRoot, "NameInput", "输入玩家名…", 30f,
                PlayerProfileService.MaxNameLength);
            UIFactory.Place((RectTransform)nameInput.transform, Center, Center, new Vector2(0f, 6f), new Vector2(600f, 70f));

            TextMeshProUGUI modalMessage = UIFactory.CreateText(modalPanelRoot, "Message", string.Empty, 28f, UITheme.TextSecondary,
                TextAlignmentOptions.Center);
            modalMessage.enableWordWrapping = true;
            UIFactory.Place(modalMessage.rectTransform, Center, Center, new Vector2(0f, 6f), new Vector2(600f, 100f));
            modalMessage.gameObject.SetActive(false);

            TextMeshProUGUI modalError = UIFactory.CreateText(modalPanelRoot, "Error", string.Empty, 22f, UITheme.Error);
            UIFactory.Place(modalError.rectTransform, Center, Center, new Vector2(0f, -62f), new Vector2(600f, 34f));

            Button modalCancelButton = UIFactory.CreateButton(modalPanelRoot, "ModalCancelButton", "取消", null, 28f);
            UIFactory.Place((RectTransform)modalCancelButton.transform, BottomRight, BottomRight, new Vector2(-44f, 34f), new Vector2(170f, 60f));

            Button modalConfirmButton = UIFactory.CreateButton(modalPanelRoot, "ModalConfirmButton", "确定", null, 28f,
                UITheme.Accent, UITheme.Hex("6BA5FF"), UITheme.Hex("3573D9"), UITheme.Text, Rounded);
            UIFactory.Place((RectTransform)modalConfirmButton.transform, BottomRight, BottomRight, new Vector2(-230f, 34f), new Vector2(170f, 60f));
            TextMeshProUGUI modalConfirmLabel = modalConfirmButton.GetComponentInChildren<TextMeshProUGUI>();

            modalView.TitleLabel = modalTitle;
            modalView.MessageLabel = modalMessage;
            modalView.NameInput = nameInput;
            modalView.ErrorLabel = modalError;
            modalView.ConfirmLabel = modalConfirmLabel;
            modalView.ConfirmButton = modalConfirmButton;
            modalView.CancelButton = modalCancelButton;

            modalRoot.gameObject.SetActive(false);

            // View 引用绑定
            view.SearchInput = searchInput;
            view.CreateButton = createButton;
            view.CloseButton = closeButton;
            view.HintLabel = hintLabel;
            view.EmptyLabel = emptyLabel;
            view.ListScroll = listScroll;
            view.ListContent = content;
            view.Modal = modalView;

            SavePanel(root.gameObject, "ProfileListPanel.prefab");
        }

        // ---------------------------------------------------------------- 6. 设置

        private static void BuildSettingsPanel()
        {
            RectTransform root = UIFactory.CreateRect(null, "SettingsPanel");
            UIFactory.Stretch(root);
            var view = root.gameObject.AddComponent<SettingsView>();

            Image dim = UIFactory.CreateImage(root, "Dim", UITheme.Dim);
            UIFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            Image panel = UIFactory.CreateImage(root, "Panel", UITheme.Panel, Rounded);
            panel.raycastTarget = true;
            UIFactory.Place(panel.rectTransform, Center, Center, Vector2.zero, new Vector2(880f, 560f));
            Transform panelRoot = panel.rectTransform;

            TextMeshProUGUI title = UIFactory.CreateText(panelRoot, "Title", "设置", 46f, UITheme.Text,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UIFactory.Place(title.rectTransform, TopLeft, TopLeft, new Vector2(48f, -36f), new Vector2(400f, 64f));

            // 主音量
            TextMeshProUGUI volumeLabel = UIFactory.CreateText(panelRoot, "VolumeLabel", "主音量", 30f, UITheme.Text);
            UIFactory.Place(volumeLabel.rectTransform, TopLeft, TopLeft, new Vector2(48f, -150f), new Vector2(220f, 56f));

            Slider volumeSlider = UIFactory.CreateSlider(panelRoot, "VolumeSlider", 0f, 1f, 1f, null);
            UIFactory.Place((RectTransform)volumeSlider.transform, TopLeft, TopLeft, new Vector2(280f, -156f), new Vector2(420f, 44f));

            TextMeshProUGUI volumeValue = UIFactory.CreateText(panelRoot, "VolumeValue", "100%", 26f, UITheme.TextSecondary,
                TextAlignmentOptions.Center);
            UIFactory.Place(volumeValue.rectTransform, TopLeft, TopLeft, new Vector2(720f, -150f), new Vector2(110f, 56f));

            // 全屏
            TextMeshProUGUI fullscreenLabel = UIFactory.CreateText(panelRoot, "FullscreenLabel", "全屏显示", 30f, UITheme.Text);
            UIFactory.Place(fullscreenLabel.rectTransform, TopLeft, TopLeft, new Vector2(48f, -260f), new Vector2(220f, 56f));

            Toggle fullscreenToggle = UIFactory.CreateToggle(panelRoot, "FullscreenToggle", false, null);
            UIFactory.Place((RectTransform)fullscreenToggle.transform, TopLeft, TopLeft, new Vector2(280f, -266f), new Vector2(44f, 44f));

            TextMeshProUGUI fullscreenState = UIFactory.CreateText(panelRoot, "FullscreenState", "已关闭", 26f, UITheme.TextSecondary);
            UIFactory.Place(fullscreenState.rectTransform, TopLeft, TopLeft, new Vector2(344f, -260f), new Vector2(220f, 56f));

            TextMeshProUGUI hint = UIFactory.CreateText(panelRoot, "Hint", "修改会立即生效", 20f, UITheme.TextMuted);
            UIFactory.Place(hint.rectTransform, BottomLeft, BottomLeft, new Vector2(48f, 44f), new Vector2(400f, 32f));

            Button backButton = UIFactory.CreateButton(panelRoot, "BackButton", "返回", null, 28f);
            UIFactory.Place((RectTransform)backButton.transform, BottomRight, BottomRight, new Vector2(-44f, 40f), new Vector2(180f, 62f));

            view.VolumeSlider = volumeSlider;
            view.VolumeValueLabel = volumeValue;
            view.FullscreenToggle = fullscreenToggle;
            view.FullscreenStateLabel = fullscreenState;
            view.BackButton = backButton;

            SavePanel(root.gameObject, "SettingsPanel.prefab");
        }

        // ---------------------------------------------------------------- 7. 退出确认

        private static void BuildExitConfirmPanel()
        {
            RectTransform root = UIFactory.CreateRect(null, "ExitConfirmPanel");
            UIFactory.Stretch(root);
            var view = root.gameObject.AddComponent<ExitConfirmView>();

            Image dim = UIFactory.CreateImage(root, "Dim", UITheme.Dim);
            UIFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            Image panel = UIFactory.CreateImage(root, "Panel", UITheme.Panel, Rounded);
            panel.raycastTarget = true;
            UIFactory.Place(panel.rectTransform, Center, Center, Vector2.zero, new Vector2(720f, 360f));
            Transform panelRoot = panel.rectTransform;

            TextMeshProUGUI title = UIFactory.CreateText(panelRoot, "Title", "退出游戏", 44f, UITheme.Text,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UIFactory.Place(title.rectTransform, TopLeft, TopLeft, new Vector2(48f, -34f), new Vector2(400f, 60f));

            TextMeshProUGUI message = UIFactory.CreateText(panelRoot, "Message", "确定要退出游戏吗？", 32f, UITheme.TextSecondary,
                TextAlignmentOptions.Center);
            UIFactory.Place(message.rectTransform, Center, Center, new Vector2(0f, 4f), new Vector2(620f, 60f));

            Button cancelButton = UIFactory.CreateButton(panelRoot, "CancelButton", "取消", null, 28f);
            UIFactory.Place((RectTransform)cancelButton.transform, BottomRight, BottomRight, new Vector2(-40f, 36f), new Vector2(180f, 62f));

            Button confirmButton = UIFactory.CreateButton(panelRoot, "ConfirmButton", "退出", null, 28f,
                UITheme.DangerNormal, UITheme.DangerHover, UITheme.DangerPressed, UITheme.Text, Rounded);
            UIFactory.Place((RectTransform)confirmButton.transform, BottomRight, BottomRight, new Vector2(-236f, 36f), new Vector2(180f, 62f));

            view.ConfirmButton = confirmButton;
            view.CancelButton = cancelButton;

            SavePanel(root.gameObject, "ExitConfirmPanel.prefab");
        }

        // ---------------------------------------------------------------- 8. 联机 HUD

        private static void BuildGamePanel()
        {
            RectTransform root = UIFactory.CreateRect(null, "GamePanel");
            UIFactory.Stretch(root);
            var view = root.gameObject.AddComponent<GameView>();

            // 左上角状态卡（不铺全屏背景，不遮挡战斗画面）：标题 + 我的状态 + 对手状态
            Image card = UIFactory.CreateImage(root, "StatusCard", UITheme.WithAlpha(UITheme.Panel, 0.82f), Rounded);
            card.raycastTarget = false;
            UIFactory.Place(card.rectTransform, TopLeft, TopLeft, new Vector2(40f, -40f), new Vector2(980f, 220f));
            Transform cardRoot = card.rectTransform;

            TextMeshProUGUI title = UIFactory.CreateText(cardRoot, "TitleLabel", "联机对战", 32f, UITheme.Text,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UIFactory.Place(title.rectTransform, TopLeft, TopLeft, new Vector2(28f, -20f), new Vector2(920f, 44f));

            TextMeshProUGUI ownLabel = UIFactory.CreateText(cardRoot, "OwnLabel", "我的状态：正在等待服务器快照…", 28f, UITheme.Text,
                TextAlignmentOptions.MidlineLeft);
            UIFactory.Place(ownLabel.rectTransform, TopLeft, TopLeft, new Vector2(28f, -80f), new Vector2(920f, 40f));

            TextMeshProUGUI enemyLabel = UIFactory.CreateText(cardRoot, "EnemyLabel", "对手：等待另一名玩家加入", 28f, UITheme.AccentSoft,
                TextAlignmentOptions.MidlineLeft);
            UIFactory.Place(enemyLabel.rectTransform, TopLeft, TopLeft, new Vector2(28f, -136f), new Vector2(920f, 40f));

            TextMeshProUGUI hint = UIFactory.CreateText(root, "Hint",
                "左键 攻击 · 右键 喝药 · Esc 暂停", 26f, UITheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            UIFactory.Place(hint.rectTransform, BottomLeft, BottomLeft, new Vector2(40f, 36f), new Vector2(900f, 40f));

            view.TitleLabel = title;
            view.OwnLabel = ownLabel;
            view.EnemyLabel = enemyLabel;

            SavePanel(root.gameObject, "GamePanel.prefab");
        }

        // ---------------------------------------------------------------- 9. 暂停菜单

        private static void BuildPausePanel()
        {
            RectTransform root = UIFactory.CreateRect(null, "PausePanel");
            UIFactory.Stretch(root);
            var view = root.gameObject.AddComponent<PauseView>();

            Image dim = UIFactory.CreateImage(root, "Dim", UITheme.Dim);
            UIFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            Image panel = UIFactory.CreateImage(root, "Panel", UITheme.Panel, Rounded);
            panel.raycastTarget = true;
            UIFactory.Place(panel.rectTransform, Center, Center, Vector2.zero, new Vector2(520f, 560f));
            Transform panelRoot = panel.rectTransform;

            TextMeshProUGUI title = UIFactory.CreateText(panelRoot, "Title", "暂停", 48f, UITheme.Text,
                TextAlignmentOptions.Center, FontStyles.Bold);
            UIFactory.Place(title.rectTransform, Center, Center, new Vector2(0f, 190f), new Vector2(420f, 64f));

            Button resumeButton = UIFactory.CreateButton(panelRoot, "ResumeButton", "继续游戏", null, 32f,
                UITheme.PrimaryNormal, UITheme.PrimaryHover, UITheme.PrimaryPressed, UITheme.Text, Rounded);
            UIFactory.Place((RectTransform)resumeButton.transform, Center, Center, new Vector2(0f, 70f), new Vector2(380f, 76f));

            Button settingsButton = UIFactory.CreateButton(panelRoot, "SettingsButton", "设置", null, 30f);
            UIFactory.Place((RectTransform)settingsButton.transform, Center, Center, new Vector2(0f, -30f), new Vector2(380f, 70f));

            Button exitButton = UIFactory.CreateButton(panelRoot, "ExitButton", "退出游戏", null, 30f);
            UIFactory.Place((RectTransform)exitButton.transform, Center, Center, new Vector2(0f, -122f), new Vector2(380f, 70f));

            view.ResumeButton = resumeButton;
            view.SettingsButton = settingsButton;
            view.ExitButton = exitButton;

            SavePanel(root.gameObject, "PausePanel.prefab");
        }

        // ---------------------------------------------------------------- 10. 联机面板（Host / Client）

        private static void BuildNetPanel()
        {
            RectTransform root = UIFactory.CreateRect(null, "NetPanel");
            UIFactory.Stretch(root);
            var view = root.gameObject.AddComponent<NetView>();

            Image background = UIFactory.CreateImage(root, "Background", UITheme.Background);
            UIFactory.Stretch(background.rectTransform);
            background.raycastTarget = true;

            TextMeshProUGUI title = UIFactory.CreateText(root, "Title", "联机游戏", 72f, UITheme.Text,
                TextAlignmentOptions.Center, FontStyles.Bold);
            UIFactory.Place(title.rectTransform, Center, Center, new Vector2(0f, 300f), new Vector2(900f, 100f));

            TextMeshProUGUI subtitle = UIFactory.CreateText(root, "Subtitle",
                "创建主机：本机开服并进入游戏 · 加入主机：填主机地址后加入", 26f, UITheme.TextSecondary, TextAlignmentOptions.Center);
            UIFactory.Place(subtitle.rectTransform, Center, Center, new Vector2(0f, 216f), new Vector2(1200f, 44f));

            Image panel = UIFactory.CreateImage(root, "Panel", UITheme.Panel, Rounded);
            panel.raycastTarget = true;
            UIFactory.Place(panel.rectTransform, Center, Center, Vector2.zero, new Vector2(940f, 520f));
            Transform panelRoot = panel.rectTransform;

            TextMeshProUGUI addressCaption = UIFactory.CreateText(panelRoot, "AddressCaption", "主机地址", 24f, UITheme.TextMuted);
            UIFactory.Place(addressCaption.rectTransform, Center, Center, new Vector2(0f, 172f), new Vector2(780f, 34f));

            TMP_InputField addressInput = UIFactory.CreateInputField(panelRoot, "AddressInput", "主机 IP，例如 127.0.0.1", 26f, 64);
            UIFactory.Place((RectTransform)addressInput.transform, Center, Center, new Vector2(0f, 108f), new Vector2(780f, 72f));
            addressInput.text = "127.0.0.1";

            Button hostButton = UIFactory.CreateButton(panelRoot, "HostButton", "创建主机（Host）", null, 28f,
                UITheme.PrimaryNormal, UITheme.PrimaryHover, UITheme.PrimaryPressed, UITheme.Text, Rounded);
            UIFactory.Place((RectTransform)hostButton.transform, Center, Center, new Vector2(-210f, 0f), new Vector2(400f, 76f));

            Button joinButton = UIFactory.CreateButton(panelRoot, "JoinButton", "加入主机（Client）", null, 28f);
            UIFactory.Place((RectTransform)joinButton.transform, Center, Center, new Vector2(210f, 0f), new Vector2(400f, 76f));

            TextMeshProUGUI statusLabel = UIFactory.CreateText(panelRoot, "StatusLabel", string.Empty, 24f, UITheme.TextSecondary,
                TextAlignmentOptions.Center);
            UIFactory.Place(statusLabel.rectTransform, Center, Center, new Vector2(0f, -100f), new Vector2(880f, 40f));

            Button backButton = UIFactory.CreateButton(panelRoot, "BackButton", "返回", null, 28f);
            UIFactory.Place((RectTransform)backButton.transform, Center, Center, new Vector2(0f, -190f), new Vector2(240f, 60f));

            view.AddressInput = addressInput;
            view.HostButton = hostButton;
            view.JoinButton = joinButton;
            view.BackButton = backButton;
            view.StatusLabel = statusLabel;

            SavePanel(root.gameObject, "NetPanel.prefab");
        }
    }
}