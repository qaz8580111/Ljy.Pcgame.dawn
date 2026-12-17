/**
 * GameManager.cs
 * ------------------------------------------------------
 * 全局游戏管理器 —— 框架的主入口
 *
 * 职责：
 *   1. 在场景启动时创建各子系统的 GameObject（StoryManager / SceneManager / UI 等）
 *   2. 维护游戏状态机（Menu → Loading → Playing → Dialogue → ...）
 *   3. 通过故事清单加载《曙光》并开始游戏
 *   4. 订阅各模块事件，协调跨模块的状态切换
 */

using System;
using UnityEngine;
using Dawn.Gameplay.FPS;
using Dawn.Story;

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

        // 事件订阅清理（只保留实际订阅了的句柄 —— ActCompleted/NarrationStart/DialogueEnd
        // 三个事件本类从未订阅，死句柄已删）
        private Action _unsubActChanged;
        private Action _unsubStoryEnd;
        private Action _unsubDialogueStart;
        private Action _unsubNodeEnd;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            // 单例保护
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            // 订阅事件 —— 协调跨模块状态切换
            SubscribeEvents();

            // 确保子系统存在 —— 没有就自动创建（这样只要场景里有 GameManager 就能跑）
            EnsureSubsystems();
        }

        private void OnDestroy()
        {
            _unsubActChanged?.Invoke();
            _unsubStoryEnd?.Invoke();
            _unsubDialogueStart?.Invoke();
            _unsubNodeEnd?.Invoke();
        }

        // ================================================================
        // 公共 API —— 外部调用
        // ================================================================

        /// <summary>
        /// 启动游戏 —— 加载指定小说，从第一幕开始
        /// </summary>
        /// <param name="targetNovelId">小说 ID（manifest 的 storyId）</param>
        public void StartGame(string targetNovelId)
        {
            if (targetNovelId != DawnStoryId)
            {
                Debug.LogWarning($"[GameManager] 不支持的故事 ID: '{targetNovelId}'");
                return;
            }

            NovelData novel;
            try
            {
                novel = StoryPackageCatalog.LoadNovel(DawnStoryId);
            }
            catch (Exception)
            {
                // StoryPackageCatalog 已记录 JSON 解析错误。
                return;
            }

            if (novel == null || novel.id != DawnStoryId || novel.acts == null || novel.acts.Count == 0)
            {
                Debug.LogError("[GameManager] 《曙光》故事包缺失或无有效幕");
                return;
            }

            ChangeState(GameState.Loading);

            // 先清理旧模式，再初始化 FPS，最后由剧情壳加载首幕场景。
            EnterGameplayMode();
            StoryManager.Instance.SetNovel(novel);
            StoryManager.Instance.StartPlay();
            ChangeState(GameState.Playing);

            Debug.Log($"[GameManager] 游戏开始: {novel.title}");
            EventBus.Publish(new OnGameStartEvent { fromStoryPackage = true });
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
            // StoryManager
            if (StoryManager.Instance == null)
            {
                var go = new GameObject("[StoryManager]");
                go.AddComponent<StoryManager>();
            }

            // SceneManager
            if (SceneManager.Instance == null)
            {
                var go = new GameObject("[SceneManager]");
                go.AddComponent<SceneManager>();
            }
        }

        // ================================================================
        // 事件订阅 —— 跨模块状态协调
        // ================================================================

        private void SubscribeEvents()
        {
            // 分幕切换 —— 可能需要切场景
            _unsubActChanged = EventBus.Subscribe<OnActChangedEvent>(e =>
            {
                Debug.Log($"[GameManager] 第 {e.actIndex + 1} 幕: {e.actTitle}");
            });

            // 对话开始 → 锁定输入
            _unsubDialogueStart = EventBus.Subscribe<OnDialogueStartEvent>(e =>
            {
                ChangeState(GameState.Dialogue);
            });

            // 对话结束 → 恢复游玩
            _unsubNodeEnd = EventBus.Subscribe<OnNodeEndEvent>(e =>
            {
                if (e.nodeType == NodeType.Dialogue || e.nodeType == NodeType.Narration)
                {
                    // 如果不是幕间过渡，恢复 Playing
                    if (CurrentState != GameState.ActTransition)
                        ChangeState(GameState.Playing);
                }
            });

            // 小说结束
            _unsubStoryEnd = EventBus.Subscribe<OnStoryEndEvent>(e =>
            {
                // FPS 对战模式：剧情只是"场景加载壳"，播完必须停在 Playing ——
                // 切 Ending 后 ESC/暂停菜单失效（只认 Playing/Dialogue），
                // 对战结束后玩家还要继续留在场上操作（《曙光》已移除全部剧情文字）
                if (ActiveModeId == "FPS")
                {
                    Debug.Log("[GameManager] 对战剧情壳播完 —— 保持 Playing（不进结局态）");
                    return;
                }
                ChangeState(GameState.Ending);
                Debug.Log("[GameManager] 小说播放完毕 —— 游戏结局");
            });
        }
    }
}
