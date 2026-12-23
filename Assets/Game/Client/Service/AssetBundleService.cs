using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Client.Service
{
    /// <summary>
    /// 资产服务：统一加载 <see cref="AssetRoot"/>（Assets/Game/Asset）下的资产并缓存，
    /// 供 UIService（字体）/ InputService（InputAction）/ 后续的玩法表现（材质、预制体）使用。
    ///
    /// 资产键：相对 Assets/Game/Asset 的路径，可带或不带扩展名，例如
    /// "Font/msyh SDF"、"Input/Basic Input Action"、"Material/blue"、"Prefab/Hero"。
    /// 编辑器下走 AssetDatabase 直接读取（未打包也能运行）；
    /// 打包后从 StreamingAssets/GameAssets/gameassets 资产包里读（由 GameAssetBundleBuilder 生成，构建客户端前自动跑一次）。
    /// </summary>
    public sealed class AssetBundleService : MonoBehaviour
    {
        public static AssetBundleService Instance { get; private set; }

        /// <summary>游戏资产根目录（相对工程根目录）。</summary>
        public const string AssetRoot = "Assets/Game/Asset";

        public const string FontKey = "Font/msyh SDF";
        public const string InputActionsKey = "Input/Basic Input Action";
        public const string HeroPrefabKey = "Prefab/Hero";
        public const string GoblinPrefabKey = "Prefab/Geblin";

        private readonly Dictionary<string, UnityEngine.Object> _cache = new Dictionary<string, UnityEngine.Object>();
        private bool _initialized;

        /// <summary>界面字体（TMP 字体资产）。</summary>
        public TMP_FontAsset Font => Load<TMP_FontAsset>(FontKey);

        /// <summary>输入动作表（InputActionAsset）。</summary>
        public InputActionAsset InputActions => Load<InputActionAsset>(InputActionsKey);

        /// <summary>勇者预制体（蓝色胶囊体）。</summary>
        public GameObject HeroPrefab => Load<GameObject>(HeroPrefabKey);

        /// <summary>哥布林预制体（绿色胶囊体）。</summary>
        public GameObject GoblinPrefab => Load<GameObject>(GoblinPrefabKey);

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>初始化：预加载其他服务会用到的基础资产，缺失时给出明确提示。</summary>
        public void Initialize()
        {
            if (_initialized)
                return;
            _initialized = true;

            EnsureLoaded(Font, FontKey);
            EnsureLoaded(InputActions, InputActionsKey);
        }

        /// <summary>按材质名取 Game/Asset/Material 下的材质，例如 GetMaterial("blue")。</summary>
        public Material GetMaterial(string materialName)
        {
            return Load<Material>("Material/" + materialName);
        }

        /// <summary>按预制体名取 Game/Asset/Prefab 下的预制体，例如 GetPrefab("Hero")。</summary>
        public GameObject GetPrefab(string prefabName)
        {
            return Load<GameObject>("Prefab/" + prefabName);
        }

        /// <summary>
        /// 按资产键加载资产（带缓存）。找不到或类型不符时记录警告并返回 null。
        /// </summary>
        public T Load<T>(string assetKey) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(assetKey))
                throw new ArgumentException("资产键不能为空", nameof(assetKey));

            if (_cache.TryGetValue(assetKey, out UnityEngine.Object cached))
                return cached as T;

            T asset = LoadFromSource<T>(assetKey);
            _cache[assetKey] = asset; // 未找到也缓存，避免每次访问都重复查找/刷日志

            if (asset == null)
                Debug.LogWarning($"[AssetBundleService] 未找到资产「{assetKey}」或类型不是 {typeof(T).Name}（根目录：{AssetRoot}）");
            return asset;
        }

        private static void EnsureLoaded(UnityEngine.Object asset, string key)
        {
            if (asset == null)
                Debug.LogWarning($"[AssetBundleService] 初始化时缺少基础资产「{key}」");
        }

        private static T LoadFromSource<T>(string assetKey) where T : UnityEngine.Object
        {
#if UNITY_EDITOR
            string path = ResolveAssetPath(assetKey);
            if (string.IsNullOrEmpty(path))
                return null;
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
#else
            // 打包环境：从 StreamingAssets/GameAssets/gameassets 资产包里按资产键取（由 GameAssetBundleBuilder 生成，构建 Player 前自动跑一次）
            return LoadFromBundle<T>(assetKey);
#endif
        }

        // ---------------------------------------------------------------- 打包环境：StreamingAssets 里的资产包

        private const string BundleDirName = "GameAssets";
        private const string BundleFileName = "gameassets";

        private static AssetBundle _bundle;
        private static bool _bundleLoaded;
        private static Dictionary<string, string> _bundleKeys;

        /// <summary>按资产键从资产包取资产（键形如 "Panel/StartMenuPanel"，不区分大小写）。</summary>
        private static T LoadFromBundle<T>(string assetKey) where T : UnityEngine.Object
        {
            if (!EnsureBundle())
                return null;

            string key = assetKey.Replace('\\', '/').ToLowerInvariant();
            if (!_bundleKeys.TryGetValue(key, out string assetName))
                return null;

            return _bundle.LoadAsset(assetName, typeof(T)) as T;
        }

        private static bool EnsureBundle()
        {
            if (_bundleLoaded)
                return _bundle != null;

            _bundleLoaded = true;
            string path = Path.Combine(Application.streamingAssetsPath, BundleDirName, BundleFileName);
            if (!File.Exists(path))
            {
                Debug.LogError($"[AssetBundleService] 打包环境缺少资产包：{path}。请执行菜单 Game/Asset/Build Game Asset Bundles（直接构建客户端时会自动生成）。");
                return false;
            }

            _bundle = AssetBundle.LoadFromFile(path);
            if (_bundle == null)
            {
                Debug.LogError($"[AssetBundleService] 资产包加载失败：{path}");
                return false;
            }

            // 包内资产名是小写的完整路径（如 "assets/game/asset/panel/startmenupanel.prefab"）
            // → 去掉根目录与扩展名得到资产键（"panel/startmenupanel"）
            _bundleKeys = new Dictionary<string, string>(StringComparer.Ordinal);
            string prefix = AssetRoot.ToLowerInvariant() + "/";
            foreach (string name in _bundle.GetAllAssetNames())
            {
                if (!name.StartsWith(prefix, StringComparison.Ordinal))
                    continue;

                string key = name.Substring(prefix.Length);
                int dot = key.LastIndexOf('.');
                if (dot >= 0)
                    key = key.Substring(0, dot);
                _bundleKeys[key] = name;
            }

            return true;
        }

#if UNITY_EDITOR
        /// <summary>把资产键解析成 Unity 资产路径（如 "Font/msyh SDF" → "Assets/Game/Asset/Font/msyh SDF.asset"）。</summary>
        private static string ResolveAssetPath(string assetKey)
        {
            // 工程根目录 + 资产根目录的绝对路径（正斜杠）
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..")).Replace('\\', '/').TrimEnd('/');
            string dir = projectRoot + "/" + AssetRoot;
            string name = assetKey;

            int slash = assetKey.LastIndexOf('/');
            if (slash >= 0)
            {
                dir += "/" + assetKey.Substring(0, slash);
                name = assetKey.Substring(slash + 1);
            }

            if (!Directory.Exists(dir))
                return null;

            string found = null;
            string exact = dir + "/" + name;
            if (File.Exists(exact))
            {
                found = exact;
            }
            else
            {
                foreach (string file in Directory.GetFiles(dir, name + ".*"))
                {
                    if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                        continue;
                    found = file.Replace('\\', '/');
                    break;
                }
            }

            if (found == null)
                return null;

            // 转回 Unity 资产路径（相对工程根，形如 Assets/Game/Asset/...）
            return found.Substring(projectRoot.Length).TrimStart('/');
        }
#endif
    }
}