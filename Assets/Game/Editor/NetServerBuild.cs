using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Game.EditorTools
{
    /// <summary>
    /// 无头服务器的一键构建（对应方案 C：Unity Server Build 只跑 net_server 场景里的 [Net Server] 权威世界）。
    /// 菜单 Game/Net/Build Headless Server (Windows)：把 Standalone 构建子目标切成 Server，只打 net_server.unity，
    /// 输出到 Builds/Server/EcsServer.exe（命令行加 -batchmode -nographics 启动，默认监听 7777 端口）。
    /// 客户端仍然在编辑器里（或另装一份客户端构建）用主菜单「联机游戏」加入。
    /// </summary>
    public static class NetServerBuild
    {
        private const string ServerScene = "Assets/Scenes/net_server.unity";
        private const string OutputPath = "Builds/Server/EcsServer.exe";

        [MenuItem("Game/Net/Build Headless Server (Windows)")]
        public static void BuildHeadlessServer()
        {
            StandaloneBuildSubtarget previous = EditorUserBuildSettings.standaloneBuildSubtarget;
            EditorUserBuildSettings.standaloneBuildSubtarget = StandaloneBuildSubtarget.Server;

            BuildReport report;
            try
            {
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { ServerScene },
                    locationPathName = OutputPath,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                };

                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                // 改回构建前的子目标：否则之后在 Build Settings 里点构建也会变成无头 Server 构建（没有图形界面 / UI）
                EditorUserBuildSettings.standaloneBuildSubtarget = previous;
            }

            if (report != null && report.summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[NetServerBuild] 无头服务器构建成功：{OutputPath}（{report.summary.totalSize} 字节）。" +
                          $"启动：{OutputPath} -batchmode -nographics");
            }
            else
            {
                Debug.LogError("[NetServerBuild] 无头服务器构建失败：" +
                               (report != null ? report.summary.result.ToString() : "无报告"));
            }
        }
    }
}