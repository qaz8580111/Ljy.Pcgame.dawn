/**
 * DevBuildRunner.cs
 * ------------------------------------------------------
 * 【2026-12-06 用户需求】调试期"真全屏"验收入口
 *
 * 背景：
 *   Unity/团结编辑器的 Play 模式无法进入系统级独占全屏
 *   （Screen.SetResolution 在 Editor 里只改 Game 视图分辨率）。
 *   要验证"发行后全屏 + 光标行为"，最可靠的是跑 Development Build：
 *     · PlayerSettings 已配置 1920×1080 / Fullscreen Window / 不可调整窗口
 *     · Development + AllowDebugging → 可连 Profiler / Console
 *     · AutoRunPlayer → 构建完成后立即启动，一键进入全屏游戏
 *
 * 用法：菜单栏 曙光 → 调试 → 构建并运行开发版（全屏）
 * 输出：Builds/Dawn_Dev/Dawn.exe
 */

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Dawn.EditorTools
{
    public static class DevBuildRunner
    {
        private const string BuildDir = "Builds/Dawn_Dev";
        private const string ExeName = "Dawn.exe";

        [MenuItem("曙光/调试/构建并运行开发版（全屏）", false, 20)]
        public static void BuildAndRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("曙光", "请先退出 Play 模式再构建。", "好");
                return;
            }

            var scenes = GetEnabledScenes();
            if (scenes.Count == 0)
            {
                EditorUtility.DisplayDialog("曙光",
                    "Build Settings 里没有启用任何场景，无法构建。\n请先在 File → Build Settings 添加并勾选场景。", "好");
                return;
            }

            // 启动场景必须挂有 GameBootstrap —— 否则构建出来的 exe 只有空场景。
            // 若 Boot.unity 已生成但没加进 Build Settings，仅本次构建临时放到首位（不修改工程配置）
            const string bootScene = "Assets/Scenes/Boot.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(bootScene) != null && !scenes.Contains(bootScene))
                scenes.Insert(0, bootScene);

            if (!ScenesContainGameBootstrap(scenes))
            {
                EditorUtility.DisplayDialog("曙光",
                    "当前 Build Settings 的启用场景里没有找到 GameBootstrap。\n\n" +
                    "请先执行菜单 曙光 → 只创建启动场景\n" +
                    "（会生成 Assets/Scenes/Boot.unity 并加入 Build Settings），再回来构建。", "好");
                return;
            }

            Directory.CreateDirectory(BuildDir);
            string exePath = Path.Combine(BuildDir, ExeName);

            var options = new BuildPlayerOptions
            {
                scenes = scenes.ToArray(),
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
                        | BuildOptions.AllowDebugging
                        | BuildOptions.AutoRunPlayer,
            };

            var report = BuildPipeline.BuildPlayer(options);

            if (report.summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[DevBuild] 构建成功 → {Path.GetFullPath(exePath)}\n" +
                          "[DevBuild] 开发版已自动启动：全屏运行，可连接 Profiler / Console");
            }
            else
            {
                Debug.LogError($"[DevBuild] 构建失败：{report.summary.result}，" +
                               $"错误 {report.summary.totalErrors} 条");
            }
        }

        private static List<string> GetEnabledScenes()
        {
            var list = new List<string>();
            foreach (var scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled && !string.IsNullOrEmpty(scene.path))
                    list.Add(scene.path);
            }
            return list;
        }

        /// <summary>场景 YAML 里是否引用了 GameBootstrap 脚本（避免构建出"没有启动逻辑"的包）</summary>
        private static bool ScenesContainGameBootstrap(List<string> scenes)
        {
            string scriptGuid = FindScriptGuid("GameBootstrap");
            if (string.IsNullOrEmpty(scriptGuid)) return false;

            foreach (var path in scenes)
            {
                try
                {
                    if (File.ReadAllText(path).Contains(scriptGuid)) return true;
                }
                catch (System.Exception)
                {
                    // 单个场景读取失败不影响其余场景判断
                }
            }
            return false;
        }

        private static string FindScriptGuid(string typeName)
        {
            foreach (var guid in AssetDatabase.FindAssets(typeName + " t:MonoScript"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == typeName)
                    return guid;
            }
            return null;
        }
    }
}
