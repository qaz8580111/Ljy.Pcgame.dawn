/**
 * GameManager.cs
 * ------------------------------------------------------
 * 全局游戏管理器 —— 框架的主入口
 *
 * 职责：
 *   1. 确保场景管理器存在
 *   2. 维护菜单、加载、对战和暂停状态
 *   3. 按房间配置启动《曙光》对战
 */

using System;
using UnityEngine;
using Dawn.Gameplay.FPS;
using Dawn.UI;

using SceneManager = Dawn.Scene.SceneManager;

namespace Dawn.Core
{
    public class GameManager : MonoBehaviour
    {
        public const string DawnStoryId = "Dawn";


        // ================================================================
        // 单例
        // ================================================================
        private static GameManager _instance;
        public static GameManager Instance
        {
            get
            {
                if (_instance == null)
                    _instance = FindObjectOfType<GameManager>();
                return _instance;
            }
        }

        // ================================================================
        // 运行时状态
        // ================================================================
        public GameState CurrentState { get; private set; } = GameState.Menu;

        /// <summary>
        /// 当前生效的玩法模式 —— StartGame 时按 manifest 的 gameplayMode 字段创建。
        /// null = 尚未进入任何故事（主菜单状态）。
        /// 换故事/换玩法前必须先 OnExit 旧模式，保证"零残留"
        /// （旧输入方案/专属 HUD/残留玩家不带入新故事）
        /// </summary>
        private IGameplayMode _activeGameplayMode;

        /// <summary>
        /// 当前玩法模式的 ModeId（null = 主菜单）—— UI 层据此分流按键语义：
        /// FPS 用 Tab 按住看战绩，冒险模式用 Tab 开线索笔记。
        /// UI 只依赖本属性（Core 层），不需要反向引用具体模式类
        /// </summary>
        public string ActiveModeId => _activeGameplayMode?.ModeId;

        private Action _unsubInitialLoad;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            // 单例保护
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            EnsureSubsystems();
        }

        private void OnDestroy()
        {
            _unsubInitialLoad?.Invoke();
        }

        // ================================================================
        // 公共 API —— 外部调用
        // ================================================================

        /// <summary>按当前房间配置直接加载对战地图。</summary>
        public void StartGame()
        {
            var scenes = SceneManager.Instance;
            if (CurrentState != GameState.Menu || scenes.IsLoading) return;

            string sceneId = FpsRoomConfig.CurrentMap.sceneId;
            ChangeState(GameState.Loading);
            EnterGameplayMode();
            _unsubInitialLoad = EventBus.Subscribe<OnSceneLoadedEvent>(_ =>
            {
                _unsubInitialLoad?.Invoke();
                _unsubInitialLoad = null;
                // 完成事件也可能由失败路径发出；确认本次地图和可操控角色都已就绪。
                if (scenes.CurrentSceneName == sceneId &&
                    FindObjectOfType<Dawn.Stories.Dawn.DawnBuiltMarker>() != null &&
                    FindObjectOfType<FpsPlayerController>() != null)
                {
                    ChangeState(GameState.Playing);
                    EventBus.Publish(new OnGameStartEvent());
                }
                else
                {
                    ExitGameplayMode();
                    ChangeState(GameState.Menu);
                    UIManager.Instance.OpenPanel<MainMenuPanel>();
                }
            });
            scenes.LoadScene(sceneId);
        }

        /// <summary>
        /// 暂停/恢复游戏
        /// </summary>
        public void TogglePause()
        {
            if (CurrentState == GameState.Paused)
            {
                ChangeState(GameState.Playing);
                EventBus.Publish(new OnGamePauseEvent { isPaused = false });
            }
            else if (CurrentState == GameState.Playing || CurrentState == GameState.Dialogue)
            {
                ChangeState(GameState.Paused);
                EventBus.Publish(new OnGamePauseEvent { isPaused = true });
            }
        }

        private void EnterGameplayMode()
        {
            ExitGameplayMode();
            var mode = new FpsGameplayMode();
            mode.OnEnter(DawnStoryId);
            _activeGameplayMode = mode;
            Debug.Log($"[GameManager] 玩法模式生效: {mode.ModeId}（故事: {DawnStoryId}）");
        }

        /// <summary>
        /// 【2026-12-03 修"暂停返回主菜单残留"】显式退出玩法模式 ——
        /// 暂停菜单"返回主菜单"必须走这里：销毁模式输入/HUD/场景内对战对象（FPS 的
        /// MatchController/玩家），光标解锁。旧实现只 ChangeState+ClearAll 面板，
        /// FPS 模式的光标守护与场景残留导致"重开游戏后镜头还在转/选不了故事"。
        /// </summary>
        public void ExitGameplayMode()
        {
            if (_activeGameplayMode != null)
            {
                Debug.Log($"[GameManager] 显式退出玩法模式: {_activeGameplayMode.ModeId}");
                _activeGameplayMode.OnExit();
                _activeGameplayMode = null;
            }
        }

        /// <summary>
        /// 切换游戏状态 —— 状态机唯一入口
        /// </summary>
        public void ChangeState(GameState newState)
        {
            if (CurrentState == newState) return;
            Debug.Log($"[GameManager] 状态: {CurrentState} → {newState}");
            CurrentState = newState;
        }

        // ================================================================
        // 子系统确保 —— 没有就自动创建（DontDestroyOnLoad）
        // ================================================================

        private void EnsureSubsystems()
        {
            if (SceneManager.Instance == null)
            {
                var go = new GameObject("[SceneManager]");
                go.AddComponent<SceneManager>();
            }
        }
    }
}
