using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Dawn.Core;
using Dawn.Player;
using Dawn.Scene;

namespace Dawn.EditorTools
{
    /// <summary>
    /// 一键创建启动场景并自动运行。
    /// 菜单: 曙光 → 一键创建启动场景
    /// </summary>
    public static class QuickSetup
    {
        [MenuItem("曙光/打开启动场景")]
        public static void OpenDawnBoot()
        {
            TryOpenDawnBoot();
        }

        [MenuItem("曙光/运行调试")]
        public static void RunDawnDebug()
        {
            if (TryOpenDawnBoot())
                EditorApplication.EnterPlaymode();
        }

        private static bool TryOpenDawnBoot()
        {
            const string bootPath = "Assets/Scenes/Boot.unity";
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return false;

            var bootScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(bootPath);
            if (bootScene == null)
            {
                Debug.LogError($"[曙光调试] 找不到启动场景：{bootPath}");
                return false;
            }

            // 有未保存的场景时让用户选择；取消则不切换场景。
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return false;

            EditorSceneManager.OpenScene(bootPath);
            Selection.activeObject = bootScene;
            EditorGUIUtility.PingObject(bootScene);
            return true;
        }

        [MenuItem("曙光/一键创建启动场景")]
        public static void CreateBootScene()
        {
            string scenePath = ProjectSetup.CreateBootScene();
            EditorSceneManager.OpenScene(scenePath);

            // 提示输入系统配置
            EditorUtility.DisplayDialog("曙光",
                "启动场景创建完成！\n\n" +
                "接下来：\n" +
                "1. 如果 Console 有 Input System 相关报错 → Edit → Project Settings → Player → Active Input Handling → 改成 'Input System Package (New)' → 重启\n" +
                "2. 如果 TextMeshPro 报错 → Window → TextMeshPro → Import TMP Essential Resources\n" +
                "3. 然后点 ▶️ Play！\n\n" +
                "控制台应该会打印：\n" +
                "===== 曙光 启动中 =====\n" +
                "[Bootstrap] UIManager OK\n" +
                "[Bootstrap] MainMenuPanel 已打开",
                "好的");

            // 自动 Play
            EditorApplication.delayCall += () =>
            {
                EditorApplication.ExecuteMenuItem("Edit/Play");
            };

            Debug.Log("[QuickSetup] ✅ 启动场景已创建：" + scenePath + "，自动 Play 中...");
        }
    }
}
