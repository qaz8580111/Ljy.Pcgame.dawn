/**
 * GameBootstrap.cs
 * ------------------------------------------------------
 * 游戏启动总引导 —— 游戏流程的第一帧就创建所有核心子系统
 *
 * 所有子系统都创建为 **root GameObject**（不挂到 GameBootstrap 下），
 * 因为它们各自需要 DontDestroyOnLoad，这要求 GameObject 必须是场景根节点。
 */

using System;
using UnityEngine;
using Dawn.Core;
using Dawn.Settings;
using Dawn.InputAdapter;
using Dawn.Audio;
using Dawn.Video;
using Dawn.UI;

namespace Dawn
{
    public class GameBootstrap : MonoBehaviour
    {
        private static bool _bootstrapped;

        private void Awake()
        {
            if (_bootstrapped) return;
            _bootstrapped = true;

            DontDestroyOnLoad(gameObject);

            Debug.Log("===== 曙光 启动中 =====");

            CreateSettingsManager();
            CreateInputProvider();
            CreateAudioManager();
            CreateVideoSettingsApplier();
            CreateUIManager();
            CreateGameManager();
            CreateSceneManager();
            CreateStoryManager();

            OpenMainMenu();

            Debug.Log("===== 曙光 启动完成 =====");
        }

        private void CreateSettingsManager()
        {
            var _ = SettingsManager.Instance;  // getter 会自动创建单例
            Debug.Log("[Bootstrap] SettingsManager OK");
        }

        private void CreateInputProvider()
        {
            if (InputProvider.Instance != null) return;
            // root GameObject —— 不是 GameBootstrap 的 child
            var go = new GameObject("[InputProvider]");
            go.AddComponent<InputProvider>();
            Debug.Log("[Bootstrap] InputProvider OK");
        }

        private void CreateAudioManager()
        {
            if (AudioManager.Instance != null) return;
            var go = new GameObject("[AudioManager]");
            go.AddComponent<AudioManager>();
            Debug.Log("[Bootstrap] AudioManager OK");
        }

        private void CreateVideoSettingsApplier()
        {
            if (VideoSettingsApplier.Instance != null) return;
            var go = new GameObject("[VideoSettingsApplier]");
            go.AddComponent<VideoSettingsApplier>();
            Debug.Log("[Bootstrap] VideoSettingsApplier OK");
        }

        private void CreateUIManager()
        {
            var um = UIManager.Instance;
            if (um == null)
            {
                // 场景里没有 UIManager → 创建 root GameObject，Awake 会自动建 Canvas/EventSystem
                var go = new GameObject("[UIManager]");
                um = go.AddComponent<UIManager>();
            }
            Debug.Log("[Bootstrap] UIManager OK —— Canvas/EventSystem 已就绪");
        }

        private void CreateGameManager()
        {
            if (GameManager.Instance != null) return;
            var go = new GameObject("[GameManager]");
            go.AddComponent<GameManager>();
            Debug.Log("[Bootstrap] GameManager OK");
        }

        private void CreateStoryManager()
        {
            if (Dawn.Story.StoryManager.Instance != null) return;
            var go = new GameObject("[StoryManager]");
            go.AddComponent<Dawn.Story.StoryManager>();
            Debug.Log("[Bootstrap] StoryManager OK");
        }

        private void CreateSceneManager()
        {
            // SceneManager 的事件订阅（OnSceneLoadRequestEvent → 加载场景）在 Awake 里完成。
            // 没有实例 = 订阅不存在 = StoryManager 请求切场景时无人响应，
            // WaitUntil(SceneLoadedSignal) 永久挂起 → 剧情静默停在第一幕（无报错）。
            // 注册表虽然是静态的（注册日志会正常出现），但加载链路必须有实例。
            if (Dawn.Scene.SceneManager.Instance != null) return;
            var go = new GameObject("[SceneManager]");
            go.AddComponent<Dawn.Scene.SceneManager>();
            Debug.Log("[Bootstrap] SceneManager OK —— 场景加载链路已接通");
        }

        private void OpenMainMenu()
        {
            StartCoroutine(OpenMainMenuNextFrame());
        }

        private System.Collections.IEnumerator OpenMainMenuNextFrame()
        {
            yield return null;

            GameManager.Instance?.ChangeState(GameState.Menu);

            Debug.Log("[Bootstrap] 调用 UIManager.OpenPanel<MainMenuPanel>()");
            UIManager.Instance?.OpenPanel<MainMenuPanel>();

            Debug.Log("[Bootstrap] MainMenuPanel 已打开");
        }
    }
}
