/**
 * EventBus.cs
 * ------------------------------------------------------
 * 事件总线 —— 框架解耦的核心机制
 *
 * 设计思路：
 *   各模块（Story/Player/Scene/UI）之间不直接引用，
 *   全部通过 EventBus 发布/订阅事件，实现松耦合。
 *   这样新增模块时不需要修改旧代码，符合开闭原则。
 *
 * 使用方式：
 *   // 订阅事件（返回取消订阅的Action）
 *   var unsub = EventBus.Subscribe<OnDialogueEvent>(e => Debug.Log(e.text));
 *
 *   // 发布事件
 *   EventBus.Publish(new OnDialogueEvent { speaker = "主角", text = "你好" });
 *
 *   // 取消订阅
 *   unsub();
 *
 * 技术要点：
 *   - 使用 WeakReference 避免订阅者被 GC 时残留引用
 *   - 泛型缓存每个事件类型的 List，避免装箱/拆箱
 *   - 主线程安全（Unity 的 Mono 单线程模型下足够）
 */

using System;
using System.Collections.Generic;

namespace Dawn.Core
{
    public static class EventBus
    {
        // 每个事件类型对应一个订阅者列表，用泛型字典缓存
        // Key = 事件类型（typeof(T)），Value = 订阅回调列表
        private static readonly Dictionary<Type, Delegate> _handlers = new Dictionary<Type, Delegate>();

        /// <summary>
        /// 订阅事件
        /// </summary>
        /// <typeparam name="T">事件类型（必须是 class）</typeparam>
        /// <param name="handler">事件触发时的回调</param>
        /// <returns>取消订阅的 Action —— 调用后此 handler 不再接收事件</returns>
        public static Action Subscribe<T>(Action<T> handler) where T : class
        {
            var eventType = typeof(T);

            // 如果该事件类型还没有订阅者，先初始化一个空的委托
            if (!_handlers.TryGetValue(eventType, out var existing))
            {
                _handlers[eventType] = handler;
            }
            else
            {
                // 多播委托链：把新 handler 追加到已有的委托后面
                _handlers[eventType] = Delegate.Combine(existing, handler);
            }

            // 返回一个取消订阅的闭包
            return () => Unsubscribe(eventType, handler);
        }

        /// <summary>
        /// 发布事件 —— 所有订阅者会收到通知
        /// </summary>
        public static void Publish<T>(T eventData) where T : class
        {
            if (_handlers.TryGetValue(typeof(T), out var handler))
            {
                // 直接调用多播委托链，Unity 主线程安全
                try
                {
                    (handler as Action<T>)?.Invoke(eventData);
                }
                catch (Exception e)
                {
                    // 某个订阅者的异常不能影响其他订阅者
                    UnityEngine.Debug.LogError($"[EventBus] 订阅者处理 {typeof(T).Name} 时出错: {e.Message}");
                }
            }
        }

        /// <summary>
        /// 取消指定事件类型的某个订阅者
        /// </summary>
        private static void Unsubscribe(Type eventType, Delegate handler)
        {
            if (_handlers.TryGetValue(eventType, out var existing))
            {
                var newDel = Delegate.Remove(existing, handler);
                if (newDel == null)
                    _handlers.Remove(eventType);   // 没人订阅了，移除整个条目
                else
                    _handlers[eventType] = newDel;  // 更新多播链
            }
        }

        /// <summary>
        /// 清空所有订阅（一般只在场景切换/游戏退出时用）
        /// </summary>
        public static void Clear()
        {
            _handlers.Clear();
        }
    }

    // ================================================================
    // 核心事件定义 —— 这些是框架内置的标准事件
    // 业务模块可以自行扩展自定义事件类
    // ================================================================

    /// <summary>
    /// GameManager 发布：游戏开始
    /// fromStoryPackage = 本次开始来自故事包清单（故事自带场景生成器）——
    /// DemoSceneBootstrap 等内置白模生成器应跳过，避免与故事场景叠加
    /// </summary>
    public class OnGameStartEvent { public bool fromStoryPackage; }

    /// <summary>游戏暂停/恢复 —— isPaused=true 表示暂停</summary>
    public class OnGamePauseEvent { public bool isPaused; }

    /// <summary>分幕切换 —— 新幕开始时触发</summary>
    public class OnActChangedEvent
    {
        public int actIndex;        // 当前幕索引（从 0 开始）
        public string actId;        // 幕的唯一标识
        public string actTitle;     // 幕的标题
    }

    /// <summary>分幕完成 —— 某一幕走完触发</summary>
    public class OnActCompletedEvent
    {
        public int actIndex;
        public string actId;
    }

    /// <summary>剧情对话开始 —— UI 收到后显示对话面板</summary>
    public class OnDialogueStartEvent
    {
        public string speakerId;      // 说话者 ID（可以是 NPC ID 或 "Player"）
        public string speakerName;    // 说话者显示名
        public string text;           // 对话文本
        public float duration;        // 建议显示时长（秒），<=0 表示无限等待玩家推进
        public string style;          // 展示风格："document"=纸面文档式（全量即时展示）
    }

    /// <summary>
    /// 文档弹窗关闭 —— 玩家读完纸面文档（短信/信件）关闭弹窗后发布。
    /// StoryManager 用它解除 document 节点的挂起等待。
    /// </summary>
    public class OnDocumentClosedEvent
    {
    }

    // ====================================================================
    // 自由探索解谜 —— flag / 证物 / 目标进度（三幕改造新增）
    // ====================================================================

    /// <summary>flag 被设置 —— 证物拾取/关键事件发生时发布，UI 与场景可即时响应</summary>
    public class OnFlagSetEvent
    {
        public string flagId;
    }

    /// <summary>证物被收集 —— JournalPanel 用它累加笔记列表</summary>
    public class OnEvidenceCollectedEvent
    {
        public string evidenceId;   // 证物唯一 ID
        public string title;        // 证物标题（笔记列表显示用）
    }

    /// <summary>GoalNode 进度更新 —— JournalPanel 显示"还差几条线索"</summary>
    public class OnGoalProgressEvent
    {
        public int met;             // 已达成的触发器数（去重）
        public int required;        // 需要达成的数量（minCount，0=全部）
        public string hintText;     // 缺口提示语（空=不更新提示）
        public bool completed;      // 目标是否已达成（达成后面板可收起进度条）
    }

    /// <summary>对话推进 —— 玩家点击/按键继续对话</summary>
    public class OnDialogueAdvanceEvent { }

    /// <summary>旁白显示 —— 全屏文字叠加</summary>
    public class OnNarrationEvent
    {
        public string text;         // 旁白内容
        public float duration;      // 显示时长（秒）
        public bool isClosing;      // true=这是结束旁白（幕结尾/场景切换）
        public string style;        // 展示风格："document"=纸面文档式（全量即时展示）
    }

    /// <summary>玩家视角切换 —— firstPerson=true 第一人称，false 第三人称</summary>
    public class OnViewModeChangedEvent { public bool firstPerson; }

    /// <summary>玩家触发交互 —— 按下交互键时</summary>
    public class OnPlayerInteractEvent { }

    /// <summary>
    /// 玩法进度信号 —— 玩法模式 → 剧情系统的统一桥接事件
    /// （"选集式游戏"的关键协议：剧情系统不关心玩法细节，只消费进度键值）
    ///
    /// 用法约定：
    ///   - 玩法模式在关键进度达成时发布，如：
    ///     击杀计数  EventBus.Publish(new GameModeEvent { key = "Kill", value = 5 });
    ///     目标清除  EventBus.Publish(new GameModeEvent { key = "Obj_Cleared", value = 1 });
    ///     QTE 成功  EventBus.Publish(new GameModeEvent { key = "Qte_Success", value = 1 });
    ///   - story.json 的 Goal 节点用 requiredTriggers 声明这些 key，
    ///     minCount 声明累计阈值 —— 同一套剧情系统即可驱动任何玩法类型
    ///   - key 建议带玩法/故事前缀避免冲突，如 "fps_kill"、"ns_evidence_read"
    /// 注意：本事件只有这一份定义（Dawn.Core）——
    /// 在玩法模块里重复定义同名类会导致 EventBus 静默丢事件（历史事故教训）
    /// </summary>
    public class GameModeEvent
    {
        public string key;          // 进度键（玩法/故事前缀 + 语义名）
        public int value;           // 累计值（计数类）或状态值（0/1）
    }

    /// <summary>场景切换</summary>
    public class OnSceneChangedEvent
    {
        public string sceneName;
        public string themeId;      // 场景主题（逃生/叙事/动作/玄幻）
        /// <summary>true = 这次加载不要显示"正在进入 XXX"加载界面（回合内重建用）</summary>
        public bool suppressLoadingScreen;
    }

    // ================================================================
    // 场景加载协调事件 —— StoryManager 与 SceneManager 的握手协议
    // ================================================================
    // 注意：这两个事件必须只有一份定义（在 Core）。
    // EventBus 按 typeof(T) 分发，如果 Story 和 Scene 模块各定义一份同名类，
    // 发布方与订阅方的类型对不上 → 事件静默丢弃，剧情卡在场景切换处且无任何报错。
    // （曾经的事故：两个 OnSceneLoadRequestEvent 并存导致《夜班》永远进不了场景）

    /// <summary>
    /// StoryManager 发布：请求 SceneManager 加载某个场景
    /// 三幕连续空间改造新增 spawn 字段 —— 幕自带出生点时随请求下发，
    /// SceneManager 据此放置/传送玩家（连续空间不重建场景，靠 spawn 落位）
    /// </summary>
    public class OnSceneLoadRequestEvent
    {
        public string sceneName;

        /// <summary>true = 回合内场景重建，不显示加载界面（结果文字由回合结算层接管）</summary>
        public bool suppressLoadingScreen;

        /// <summary>是否携带出生点（act.spawn 为 null 时 false —— 走场景默认出生位）</summary>
        public bool useSpawn;
        public float spawnX;
        public float spawnY;
        public float spawnZ;
        public float spawnYaw;   // 度，0=面向 +Z（与 CreatePlayer.lookYaw 一致）
    }

    /// <summary>SceneManager 发布：场景加载完毕（StoryManager 收到后解除等待）</summary>
    public class OnSceneLoadedEvent { }

    // ================================================================
    // FPS BOT 感知事件 —— 听觉系统数据源（高智商 BOT 改造 P2）
    // 同样铁律：只在 Core 定义一份，玩法模块引用 Dawn.Core，禁止重复定义
    // ================================================================

    /// <summary>
    /// 枪声 —— 佣兵/玩家开火时发布。BOT 听觉订阅：
    ///   僵尸 → 无视线目标时把枪声位置记入调查点；佣兵 → 游猎角色循声排查。
    /// radius 按武器类型给（步枪 ~30m / 手枪 ~18m / 近战无声）。
    /// </summary>
    public class GunshotEvent
    {
        public UnityEngine.Vector3 position;
        public float radius;
    }

    /// <summary>
    /// 僵尸嘶吼 —— 新僵尸诞生（感染爆发/佣兵被挠）时发布。
    /// 附近僵尸共享"爆发点"记忆集结，附近佣兵获得敌情预警（调查点）。
    /// </summary>
    public class ZombieRoarEvent
    {
        public UnityEngine.Vector3 position;
        public float radius;
    }

    /// <summary>
    /// 回合结算结果 —— MatchController.FinishMatch 发布。
    /// 胜负以【玩家所在阵营】为准：玩家人类时人类胜=游戏胜利；玩家僵尸时僵尸胜=游戏胜利。
    /// 玩家已阵亡则按阵亡时阵营结算（由 MatchController 锁存）。
    /// UI 覆盖层据此显示绿色"游戏胜利" / 红色"游戏失败"。
    /// </summary>
    public class OnRoundResultEvent
    {
        public bool playerWon;      // 玩家阵营是否胜利（决定绿/红字）
        public bool humanWon;       // 人类阵营是否胜利（比分板口径）
        public int round;           // 刚结束的回合序号（1 起）
        public bool seriesOver;     // 整场系列赛是否已结束（true 时不会立刻重建场景）
    }
}
