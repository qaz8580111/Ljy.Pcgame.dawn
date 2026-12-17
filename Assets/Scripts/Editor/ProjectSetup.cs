/**
 * ProjectSetup.cs
 * ------------------------------------------------------
 * 一键配置脚本 —— 解决 Unity 项目首次打开的所有手动配置
 *
 * 菜单: 曙光 → 一键配置并运行
 *
 * 自动完成：
 *   1. ✅ 启用 Input System（修改 ProjectSettings）
 *   2. 创建或复用启动场景（GameBootstrap）
 *   3. 将启动场景放在构建清单首位，保留其他场景
 *   4. 自动 Play
 *
 * 用户操作：只需要点菜单按钮 → 等几秒 → 游戏开始
 */

using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Dawn.Core;
using Dawn.Player;
using Dawn.Scene;

namespace Dawn.EditorTools
{
    public static class ProjectSetup
    {
        [MenuItem("曙光/一键配置并运行 #F5")]
        public static void OneClickSetupAndRun()
        {
            Debug.Log("===== 曙光 一键配置开始 =====");

            // 1. 启用 Input System
            EnableInputSystem();

            // 1.5 配置 URP 渲染管线（否则材质显示玫红色）
            SetupURPPipeline();

            // 2. 创建启动场景
            var scenePath = CreateBootScene();

            // 3. 自动 Play
            EditorApplication.delayCall += () =>
            {
                EditorSceneManager.OpenScene(scenePath);
                EditorApplication.ExecuteMenuItem("Edit/Play");
            };

            Debug.Log("===== 配置完成 ✅ 自动 Play 中 =====");
        }

        /// <summary>
        /// 创建 URP Render Pipeline Asset 并赋给 GraphicsSettings —— 修复玫红色材质
        /// </summary>
        [MenuItem("曙光/配置 URP 渲染管线")]
        public static void SetupURPPipeline()
        {
            // 已经配置过了就跳过
            if (UnityEngine.Rendering.GraphicsSettings.renderPipelineAsset != null)
            {
                Debug.Log("[ProjectSetup] URP 管线已配置，跳过");
                return;
            }

            try
            {
                var settingsFolder = "Assets/Settings";
                if (!AssetDatabase.IsValidFolder(settingsFolder))
                    AssetDatabase.CreateFolder("Assets", "Settings");

                // 创建 URP 渲染器数据 + 管线资产
                var rendererData = ScriptableObject.CreateInstance<UnityEngine.Rendering.Universal.UniversalRendererData>();
                var pipelineAsset = UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset.Create(rendererData);

                var rendererPath = $"{settingsFolder}/URP_Renderer.asset";
                var pipelinePath = $"{settingsFolder}/URP_Pipeline.asset";
                AssetDatabase.CreateAsset(rendererData, rendererPath);
                AssetDatabase.CreateAsset(pipelineAsset, pipelinePath);

                // 赋给全局 Graphics Settings —— 所有质量等级生效
                UnityEngine.Rendering.GraphicsSettings.renderPipelineAsset = pipelineAsset;
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Debug.Log("[ProjectSetup] ✅ URP 管线已创建并启用 —— 玫红色材质问题已修复");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[ProjectSetup] URP 管线配置失败：{ex.Message}\n" +
                               "手动方案：Project 窗口右键 → Create → Rendering → URP Asset → " +
                               "然后 Project Settings → Graphics → Scriptable Render Pipeline Settings 拖入该资产");
            }
        }

        [MenuItem("曙光/只创建启动场景")]
        public static string CreateBootScene()
        {
            const string scenePath = "Assets/Scenes/Boot.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
                    AssetDatabase.CreateFolder("Assets", "Scenes");

                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("GameBootstrap").AddComponent<GameBootstrap>();
                EditorSceneManager.SaveScene(scene, scenePath);
            }

            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(scenePath, true)
            };
            foreach (var scene in EditorBuildSettings.scenes)
            {
                if (scene.path != scenePath) scenes.Add(scene);
            }
            EditorBuildSettings.scenes = scenes.ToArray();

            return scenePath;
        }

        /// <summary>
        /// 启用 Input System Package (New) —— 修改 ProjectSettings.asset
        /// Unity 默认使用旧的 Input Manager，必须改成 Input System Package
        /// </summary>
        private static void EnableInputSystem()
        {
            var playerSettingsPath = "ProjectSettings/ProjectSettings.asset";
            var fullPath = Path.GetFullPath(playerSettingsPath);

            if (!File.Exists(fullPath))
            {
                Debug.LogWarning("[ProjectSetup] ProjectSettings.asset 不存在，跳过 Input System 配置");
                return;
            }

            // 读取 YAML，找到 activeInputHandling 那一行，改成 2 = "Input System Package (New)"
            var lines = File.ReadAllLines(fullPath);
            bool changed = false;

            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains("activeInputHandling:"))
                {
                    if (!lines[i].Contains(": 2"))
                    {
                        lines[i] = "  activeInputHandling: 2";
                        changed = true;
                        Debug.Log("[ProjectSetup] ✅ Input System 已启用");
                    }
                    break;
                }
            }

            // 如果没找到这一行，就加在文件末尾
            if (!changed)
            {
                var existing = File.ReadAllText(fullPath);
                if (!existing.Contains("activeInputHandling"))
                {
                    File.AppendAllText(fullPath, "\n  activeInputHandling: 2\n");
                    changed = true;
                    Debug.Log("[ProjectSetup] ✅ Input System 已添加到 ProjectSettings");
                }
            }

            if (changed)
            {
                Debug.Log("  ⚠️ Input System 已修改，如果不生效请重启 Unity");
            }
            else
            {
                Debug.Log("[ProjectSetup] Input System 已经是启用状态 ✅");
            }
        }
    }
}
