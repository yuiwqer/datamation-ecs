using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Game.EditorTools
{
    /// <summary>
    /// 把运行时需要的资产（Panel 预制体 / Hero、Geblin 预制体 / 材质 / 字体 / 输入表 / 圆角 Sprite）
    /// 打成一个 AssetBundle（<see cref="BundleName"/>），放到 <see cref="StreamingAssetsFolder"/> 下的同名文件；
    /// 打包后的客户端里，AssetBundleService 的非编辑器分支就从 StreamingAssets 读这个包
    /// （编辑器里仍然走 AssetDatabase，不受影响）。
    ///
    /// 触发方式：
    ///   ① 菜单 Game/Asset/Build Game Asset Bundles 手动生成；
    ///   ② 每次构建 Player 之前 <see cref="GameAssetBundlePreprocess"/> 自动生成一次（无头 Server 构建跳过，服务器不需要 UI 资产）。
    /// 中间产物先打到 Library/GameAssetBundles，只把需要的那个包拷进 StreamingAssets（manifest 等杂物不留在工程里）。
    /// </summary>
    public static class GameAssetBundleBuilder
    {
        /// <summary>资产根目录（与 AssetBundleService.AssetRoot 一致）。</summary>
        public const string SourceFolder = "Assets/Game/Asset";

        /// <summary>AssetBundle 名（也是输出文件名）。</summary>
        public const string BundleName = "gameassets";

        /// <summary>StreamingAssets 下的存放目录（相对 StreamingAssets）。</summary>
        public const string StreamingAssetsFolder = "GameAssets";

        /// <summary>中间产物目录（相对工程根），不进 Assets。必须先于 StreamingAssets 里的结果。 </summary>
        public const string TempOutputFolder = "Library/GameAssetBundles";

        [MenuItem("Game/Asset/Build Game Asset Bundles")]
        public static void BuildAll()
        {
            var paths = new List<string>();
            var guids = AssetDatabase.FindAssets(string.Empty, new[] { SourceFolder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetDatabase.IsValidFolder(path))
                    continue;

                // 源字体 ttc 不进包（TMP 字体资产会按依赖自动把它带上），其它都收进去
                if (path.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase))
                    continue;

                paths.Add(path);
            }

            if (paths.Count == 0)
            {
                Debug.LogError($"[GameAssetBundleBuilder] {SourceFolder} 下没有可打包的资产，跳过生成");
                return;
            }

            string tempDir = Path.Combine(Application.dataPath, "..", TempOutputFolder).Replace('\\', '/');
            if (!Directory.Exists(tempDir))
                Directory.CreateDirectory(tempDir);

            var build = new AssetBundleBuild
            {
                assetBundleName = BundleName,
                assetNames = paths.ToArray(),
            };

            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
                tempDir, new[] { build }, BuildAssetBundleOptions.ChunkBasedCompression, target);

            string builtBundle = tempDir + "/" + BundleName;
            if (manifest == null || !File.Exists(builtBundle))
            {
                Debug.LogError($"[GameAssetBundleBuilder] AssetBundle 生成失败（目标：{target}），输出目录：{tempDir}");
                return;
            }

            string streamingDir = Application.dataPath + "/StreamingAssets/" + StreamingAssetsFolder;
            if (!Directory.Exists(streamingDir))
                Directory.CreateDirectory(streamingDir);

            string finalPath = streamingDir + "/" + BundleName;
            File.Copy(builtBundle, finalPath, true);
            AssetDatabase.Refresh();

            Debug.Log($"[GameAssetBundleBuilder] 已生成资产包：{paths.Count} 个资产 → {finalPath}（{new FileInfo(finalPath).Length} 字节，目标：{target}）");
        }
    }

    /// <summary>
    /// Player 构建前自动生成资产包：这样直接用 Build Settings / Build And Run 构建客户端时，
    /// StreamingAssets/GameAssets/gameassets 一定是最新的（无需先手动点菜单）。
    /// Standalone Server 子目标（无头服务器）不需要 UI 资产，跳过。
    /// </summary>
    public sealed class GameAssetBundlePreprocess : IPreprocessBuildWithReport
    {
        public int callbackOrder => 100;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (EditorUserBuildSettings.standaloneBuildSubtarget == StandaloneBuildSubtarget.Server)
                return;

            GameAssetBundleBuilder.BuildAll();
        }
    }
}