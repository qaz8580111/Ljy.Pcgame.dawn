/**
 * StoryManager.cs
 * ------------------------------------------------------
 * 叙事系统的运行时核心 —— 负责加载小说、推进幕序、执行节点
 *
 * 生命周期：
 *   1. SetNovel(novelData) —— 载入一本小说
 *   2. StartPlay() —— 从第 0 幕开始
 *   3. 每执行完一个节点，自动推进到下一个
 *   4. 跑完所有幕 → 触发 OnActCompletedEvent → GameManager 切状态到 Ending
 *
 * 节点执行策略：
 *   - Dialogue / Narration / Cutscene → 异步等待播放完成再继续
 *   - Trigger → 激活场景中对应的触发器，等待触发后继续
 *   - Wait → 异步等待 waitDuration 秒
 *   - WaitInput → 挂起，直到收到 OnPlayerInteractEvent 才继续
 *
 * 线程模型：
 *   所有操作都在主线程（MonoBehaviour Start/Update 驱动）
 */

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Dawn.Core;
using Dawn.Scene;

namespace Dawn.Story
{
    public class StoryManager : MonoBehaviour
    {
        // ================================================================
        // 单例 —— 全局唯一，GameManager 在 Awake 时创建
        // ================================================================
        private static StoryManager _instance;
        public static StoryManager Instance
        {
            get
            {
                if (_instance == null)
                    _instance = FindObjectOfType<StoryManager>();
                return _instance;
            }
        }

        // ================================================================
        // 运行时状态
        // ================================================================
        private NovelData _currentNovel;     // 当前正在玩的小说
        private int _currentActIndex = -1;   // 当前幕索引（-1 = 还没开始）
        private int _currentNodeIndex = -1;  // 当前幕内的节点索引
        private bool _isPlaying;             // 是否在执行剧情节点

        // 当前挂起等待的触发器 ID（空=没有在等）
        private string _waitingForTrigger;

        // ================================================================
        // 分支选择（Choice 节点）状态
        // ================================================================
        private bool _waitingForChoice;        // 正在等玩家做选择
        private int _chosenOptionIndex = -1;   // 玩家选中的选项索引
        private int _pendingJumpActIndex = -1; // 选择后要跳转的目标幕索引（-1 = 不跳转）

        // ================================================================
        // 自由探索解谜（GoalNode）状态
        // ================================================================
        private StoryFlags _storyFlags;                     // 探索进度 flag 存储
        private readonly HashSet<string> _goalMetTriggers   // GoalNode 已达成触发器（去重计数）
            = new HashSet<string>();
        private ActNode _activeGoalNode;                    // 当前挂起等待的 GoalNode（null=无）

        /// <summary>探索 flag 存取入口 —— EvidencePickup 写入、requireFlags 解析读取</summary>
        public StoryFlags Flags => _storyFlags ?? (_storyFlags = new StoryFlags());

        /// <summary>当前是否正在等待玩家做出分支选择（ChoicePanel 用它判断 ESC 关闭后要不要重新弹出）</summary>
        public bool IsWaitingForChoice => _waitingForChoice;

        // ================================================================
        // 事件订阅清理用 —— 存 Subscribe 返回的取消订阅闭包
        // ================================================================
        private Action _unsubInteract;
        private Action _unsubTrigger;
        private Action _unsubSceneLoaded;
        private Action _unsubChoiceMade;
        private Action _unsubDocClosed;

        /// <summary>纸面文档弹窗打开中 —— 期间屏蔽玩家交互事件，避免误推进剧情</summary>
        private bool _documentOpen;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            // 单例保护
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            // 订阅全局事件 —— 存取消闭包
            _unsubInteract = EventBus.Subscribe<OnPlayerInteractEvent>(OnPlayerInteract);
            _unsubTrigger = EventBus.Subscribe<OnPlayerTriggerEvent>(OnTriggerActivated);
            _unsubSceneLoaded = EventBus.Subscribe<OnSceneLoadedEvent>(e => SceneLoadedSignal = true);
            // 分支选择 —— ChoicePanel 玩家点按钮后发布，这里解除等待
            _unsubChoiceMade = EventBus.Subscribe<OnChoiceMadeEvent>(OnChoiceMade);
            // 纸面文档弹窗关闭 —— 解除 document 节点的挂起等待
            _unsubDocClosed = EventBus.Subscribe<OnDocumentClosedEvent>(e => DocumentClosedSignal = true);
        }

        private void OnDestroy()
        {
            // 清理事件订阅 —— 避免场景切换后残留
            _unsubInteract?.Invoke();
            _unsubTrigger?.Invoke();
            _unsubSceneLoaded?.Invoke();
            _unsubChoiceMade?.Invoke();
            _unsubDocClosed?.Invoke();
        }

        // ================================================================
        // 公共 API —— 外部模块调用
        // ================================================================

        /// <summary>
        /// 载入一本小说数据 —— 调用后可以 StartPlay()
        /// </summary>
        public void SetNovel(NovelData novelData)
        {
            _currentNovel = novelData;
            _currentActIndex = -1;
            _currentNodeIndex = -1;

            // 重置探索进度 —— 不同故事之间 flag 互不污染（StoryPackage 隔离规范）
            if (_storyFlags == null) _storyFlags = new StoryFlags();
            else _storyFlags.ResetAll();

            Debug.Log($"[StoryManager] 载入小说: {novelData.title}，共 {novelData.acts.Count} 幕，{novelData.evidences?.Count ?? 0} 件证物");
        }

        /// <summary>
        /// 开始播放剧情 —— 从第 0 幕开始
        /// </summary>
        public void StartPlay()
        {
            if (_currentNovel == null || _currentNovel.acts.Count == 0)
            {
                Debug.LogError("[StoryManager] 没有可播放的小说数据");
                return;
            }

            _isPlaying = true;
            StartCoroutine(PlayActRoutine(0));
        }

        /// <summary>
        /// 跳过当前正在执行的节点（玩家按交互键触发）
        /// </summary>
        public void SkipCurrentNode()
        {
            StopAllCoroutines();
            // 跳到下一个节点
            _currentNodeIndex++;
            var currentAct = _currentNovel?.acts[_currentActIndex];
            if (currentAct != null && _currentNodeIndex < currentAct.nodes.Count)
                StartCoroutine(ExecuteNodeRoutine(currentAct.nodes[_currentNodeIndex]));
        }

        /// <summary>
        /// 手动触发某个触发器（Trigger 节点需要这个）
        /// </summary>
        public void ActivateTrigger(string triggerId)
        {
            EventBus.Publish(new OnPlayerTriggerEvent { triggerId = triggerId });
        }

        /// <summary>
        /// 获取当前小说/幕的只读信息（UI 用）
        /// </summary>
        public NovelData CurrentNovel => _currentNovel;
        public int CurrentActIndex => _currentActIndex;
        public int CurrentNodeIndex => _currentNodeIndex;
        public bool IsPlaying => _isPlaying;

        // ================================================================
        // 协程 —— 剧情主循环
        // ================================================================

        /// <summary>
        /// 播放某一幕的所有节点
        /// </summary>
        private IEnumerator PlayActRoutine(int actIndex)
        {
            if (_currentNovel == null || actIndex >= _currentNovel.acts.Count)
            {
                // 所有幕播完 —— 游戏结束
                _isPlaying = false;
                EventBus.Publish(new OnStoryEndEvent());
                yield break;
            }

            _currentActIndex = actIndex;
            var act = _currentNovel.acts[actIndex];

            // 通知外部：新幕开始
            EventBus.Publish(new OnActChangedEvent
            {
                actIndex = actIndex,
                actId = act.id,
                actTitle = act.title
            });

            Debug.Log($"[StoryManager] 开始第 {actIndex + 1} 幕: {act.title}");

            // 如果这幕需要切换场景 —— 等待场景加载完成
            if (!string.IsNullOrEmpty(act.targetSceneName))
            {
                // 发布场景加载请求 —— 由 SceneManager 监听处理。
                // 三幕连续空间：幕配置了 spawn 时随请求下发出生点，
                // 场景已构建则不重建、只把玩家传送到本幕叙事落位
                // 【2026-11 地图池】《曙光》FPS 故事的实际场景由房间界面选的地图覆盖
                //（story.json 里写的 targetSceneName 只是默认图；Dawn_* 前缀才会被覆盖，
                //  冒险模式的场景名原样透传）
                string sceneToLoad = act.targetSceneName;
                var fpsOverride = Dawn.Gameplay.FPS.FpsRoomConfig.ResolveSceneOverride(act.targetSceneName);
                if (!string.IsNullOrEmpty(fpsOverride)) sceneToLoad = fpsOverride;

                var loadReq = new OnSceneLoadRequestEvent { sceneName = sceneToLoad };
                if (act.spawn != null)
                {
                    loadReq.useSpawn = true;
                    loadReq.spawnX = act.spawn.x;
                    loadReq.spawnY = act.spawn.y;
                    loadReq.spawnZ = act.spawn.z;
                    loadReq.spawnYaw = act.spawn.yaw;
                }
                EventBus.Publish(loadReq);
                // 等待场景加载完成（SceneManager 会在加载完后发布 OnSceneLoadedEvent）
                yield return new WaitUntil(() => SceneLoadedSignal);
                SceneLoadedSignal = false;
            }

            // 依次执行本幕的所有节点
            _currentNodeIndex = -1;
            foreach (var node in act.nodes)
            {
                _currentNodeIndex++;
                yield return ExecuteNodeRoutine(node);

                // 如果节点配置了 waitForTriggerAfter —— 挂起等触发器
                if (!string.IsNullOrEmpty(node.waitForTriggerAfter))
                {
                    _waitingForTrigger = node.waitForTriggerAfter;
                    yield return new WaitUntil(() => _waitingForTrigger == null);
                }
            }

            // 本幕结束
            EventBus.Publish(new OnActCompletedEvent
            {
                actIndex = actIndex,
                actId = act.id
            });

            // 分支跳转 —— Choice 节点选了 gotoActId 时，跳到目标幕而不是顺序下一幕
            if (_pendingJumpActIndex >= 0)
            {
                int target = _pendingJumpActIndex;
                _pendingJumpActIndex = -1;
                Debug.Log($"[StoryManager] 分支跳转 → 第 {target + 1} 幕");
                yield return new WaitForSeconds(0.5f);
                StartCoroutine(PlayActRoutine(target));
                yield break;
            }

            // 自动进入下一幕
            yield return new WaitForSeconds(0.5f);
            StartCoroutine(PlayActRoutine(actIndex + 1));
        }

        /// <summary>
        /// 执行单个节点 —— 按节点类型分发
        /// </summary>
        private IEnumerator ExecuteNodeRoutine(ActNode node)
        {
            // ====== requireFlags 条件检查（自由探索解谜） ======
            // 不满足执行条件 → 静默跳过（不发 NodeStart/NodeEnd，直接返回）
            if (node.requireFlags != null && node.requireFlags.Count > 0 &&
                !Flags.HasAll(node.requireFlags))
            {
                Debug.Log($"[StoryManager] 节点 {node.nodeType} requireFlags 未满足 —— 静默跳过");
                yield break;
            }

            // 先发布"节点开始"事件 —— UI/音效系统可以监听
            EventBus.Publish(new OnNodeStartEvent { nodeType = node.nodeType, nodeIndex = _currentNodeIndex });

            switch (node.nodeType)
            {
                case NodeType.Dialogue:
                    // 优先用节点配置的 waitDuration，没配时用打字速度估算
                    float dialogueDuration;
                    if (node.waitDuration > 0)
                        dialogueDuration = node.waitDuration;
                    else
                        dialogueDuration = string.IsNullOrEmpty(node.text) ? 0 :
                            node.text.Length / Mathf.Max(GameConfig.Instance.dialogueTypingSpeed, 1f) + 0.5f;

                    EventBus.Publish(new OnDialogueStartEvent
                    {
                        speakerId = node.speakerId,
                        speakerName = node.speakerName,
                        text = node.text,
                        duration = dialogueDuration,
                        style = node.style
                    });

                    // document 样式 → 纸面弹窗（DocumentPanel 暂停游戏），
                    // 等玩家关闭弹窗再推进，与普通对话的按键推进分开
                    if (node.style == "document")
                    {
                        _documentOpen = true;
                        yield return new WaitUntil(() => DocumentClosedSignal);
                        DocumentClosedSignal = false;
                        _documentOpen = false;
                        break;
                    }

                    // 普通对话 —— 挂起等待玩家按键推进
                    yield return new WaitUntil(() => DialogueAdvanceSignal);
                    DialogueAdvanceSignal = false;
                    break;

                case NodeType.Narration:
                    // 发布旁白事件 —— 全屏文字叠加
                    // 优先用节点配置的 waitDuration，没配时用打字速度估算
                    float narrationDuration;
                    if (node.waitDuration > 0)
                        narrationDuration = node.waitDuration;
                    else
                        narrationDuration = string.IsNullOrEmpty(node.text) ? 2f :
                            node.text.Length / Mathf.Max(GameConfig.Instance.narrationTypingSpeed, 1f) + 1.5f;

                    EventBus.Publish(new OnNarrationEvent
                    {
                        text = node.text,
                        duration = narrationDuration,
                        isClosing = false,
                        style = node.style
                    });

                    // document 样式 → 纸面弹窗（短信/信件），等关闭事件
                    if (node.style == "document")
                    {
                        _documentOpen = true;
                        yield return new WaitUntil(() => DocumentClosedSignal);
                        DocumentClosedSignal = false;
                        _documentOpen = false;
                        break;
                    }

                    yield return new WaitForSeconds(narrationDuration);
                    break;

                case NodeType.Trigger:
                    // 激活触发器 —— 等待它被触发后才继续
                    _waitingForTrigger = node.triggerId;
                    // 同时把触发器参数广播出去（给场景里的触发器组件用）
                    EventBus.Publish(new OnTriggerActivationEvent
                    {
                        triggerId = node.triggerId,
                        parameters = node.triggerParams
                    });
                    yield return new WaitUntil(() => _waitingForTrigger == null);
                    break;

                case NodeType.Cutscene:
                    // 相机过场 —— 通知 Cinemachine 播放轨道
                    EventBus.Publish(new OnCutsceneStartEvent { assetName = node.cutsceneAssetName });
                    // 过场自己会发 OnCutsceneEndEvent，等它
                    yield return new WaitUntil(() => CutsceneEndSignal);
                    CutsceneEndSignal = false;
                    break;

                case NodeType.Wait:
                    // 氛围等待
                    yield return new WaitForSeconds(Mathf.Max(0, node.waitDuration));
                    break;

                case NodeType.WaitInput:
                    // 挂起等玩家按交互键
                    EventBus.Publish(new OnNarrationEvent { text = "按 E 继续...", duration = 999f });
                    yield return new WaitUntil(() => PlayerInputSignal);
                    PlayerInputSignal = false;
                    break;

                case NodeType.Choice:
                    // 分支选择 —— 广播选项给 ChoicePanel 显示，挂起等玩家选择
                    // 选择 UI 由 ChoicePanel 监听 OnChoiceStartEvent 自行打开
                    _waitingForChoice = true;
                    _chosenOptionIndex = -1;
                    EventBus.Publish(new OnChoiceStartEvent
                    {
                        prompt = node.prompt,
                        options = node.choices ?? new List<ChoiceOption>()
                    });
                    yield return new WaitUntil(() => !_waitingForChoice);
                    ChoiceMadeSignal = false;

                    // 解析选中的选项 → 跳转目标幕索引（空 gotoActId = 顺序继续）
                    if (_chosenOptionIndex >= 0 && node.choices != null &&
                        _chosenOptionIndex < node.choices.Count)
                    {
                        var targetId = node.choices[_chosenOptionIndex].gotoActId;
                        if (!string.IsNullOrEmpty(targetId))
                        {
                            _pendingJumpActIndex = FindActIndex(targetId);
                            if (_pendingJumpActIndex < 0)
                                Debug.LogError($"[StoryManager] Choice 跳转目标幕 '{targetId}' 不存在 —— 顺序继续");
                        }
                    }
                    break;

                case NodeType.Goal:
                    // ====== 自由探索解谜核心 ======
                    // 并行等待多个触发器：玩家触发其中 minCount 个（0=全部）节点才推进。
                    // 玩家自由行动 —— 不阻塞移动/交互，只挂起剧情链，
                    // 探索点（EvidencePickup/flavor）照常可用。
                    yield return GoalWaitRoutine(node);
                    break;
            }

            EventBus.Publish(new OnNodeEndEvent { nodeType = node.nodeType, nodeIndex = _currentNodeIndex });
        }

        // ================================================================
        // GoalNode —— 自由探索解谜的并行条件等待
        // ================================================================

        /// <summary>
        /// GoalNode 等待协程 —— 激活所有目标触发器，集齐 minCount 个后推进
        ///
        /// 死锁防护（StoryImportIssueLog 3.3：触发器缺失曾静默卡死）：
        /// requiredTriggers 里找不到场景实现的 ID 会在 JournalPanel 进度中
        /// 永远缺失 → 玩家侧自救通道（面板显示"还差几条"）+ 控制台 LogError
        /// </summary>
        private IEnumerator GoalWaitRoutine(ActNode node)
        {
            if (node.requiredTriggers == null || node.requiredTriggers.Count == 0)
            {
                Debug.LogWarning("[StoryManager] Goal 节点没有 requiredTriggers —— 直接跳过");
                yield break;
            }

            int required = node.minCount > 0
                ? Mathf.Min(node.minCount, node.requiredTriggers.Count)
                : node.requiredTriggers.Count;   // 0 = 全部

            // 激活场景中所有目标触发器 —— 广播激活事件，
            // 触发器组件（EvidencePickup 用的 SceneTriggerable 或剧情触发区）监听它进入就绪状态
            _goalMetTriggers.Clear();
            _activeGoalNode = node;

            // 跨幕预填 —— requiredTriggers 里的证物如果在前面的场景已收集
            // （flag 已写入 StoryFlags），直接计入进度。
            // 背景：证物实体随场景销毁，玩家无法在当前场景重新触发它们；
            // 若不预填，"终幕回顾所有线索"这类跨幕 Goal 会永久挂起（死锁）。
            // 语义也对得上 hint："回想你看到过的一切" —— 收集过就算数。
            if (_currentNovel?.evidences != null && StoryFlags.Instance != null)
            {
                foreach (var ev in _currentNovel.evidences)
                {
                    if (ev == null) continue;
                    if (node.requiredTriggers.Contains(ev.id) &&
                        !string.IsNullOrEmpty(ev.flagId) &&
                        StoryFlags.Instance.Has(ev.flagId))
                    {
                        _goalMetTriggers.Add(ev.id);
                    }
                }
                if (_goalMetTriggers.Count > 0)
                    Debug.Log($"[StoryManager] Goal 预填 {_goalMetTriggers.Count} 个跨幕已收集证物");
            }

            foreach (var triggerId in node.requiredTriggers)
            {
                EventBus.Publish(new OnTriggerActivationEvent
                {
                    triggerId = triggerId,
                    parameters = "goal"
                });
            }

            bool preCompleted = _goalMetTriggers.Count >= required;

            // 初始进度广播 —— JournalPanel 显示"线索 met/N"
            EventBus.Publish(new OnGoalProgressEvent
            {
                met = _goalMetTriggers.Count,
                required = required,
                hintText = node.hintText,
                completed = preCompleted
            });

            // 跨幕预填已达标 —— 立即完成，不进入等待
            if (preCompleted)
            {
                Debug.Log("[StoryManager] Goal 预填后即达标 ✓ —— 剧情继续推进");
                _activeGoalNode = null;
                yield break;
            }

            Debug.Log($"[StoryManager] Goal 挂起：等待 {required}/{node.requiredTriggers.Count} 个触发器（{string.Join(", ", node.requiredTriggers)}）");

            // 挂起等待 —— OnTriggerActivated 里去重计数，
            // 达标后发布完成进度并清空 _activeGoalNode
            yield return new WaitUntil(() => _activeGoalNode == null);
        }

        /// <summary>
        /// GoalNode 进度计数 —— 触发器激活回调里调用（去重 + 达标检测）
        /// </summary>
        private void CountGoalTrigger(string triggerId)
        {
            if (_activeGoalNode == null) return;
            if (_activeGoalNode.requiredTriggers == null ||
                !_activeGoalNode.requiredTriggers.Contains(triggerId)) return;

            // 去重 —— 同一触发器重复触发只计一次
            if (!_goalMetTriggers.Add(triggerId)) return;

            int required = _activeGoalNode.minCount > 0
                ? Mathf.Min(_activeGoalNode.minCount, _activeGoalNode.requiredTriggers.Count)
                : _activeGoalNode.requiredTriggers.Count;

            bool completed = _goalMetTriggers.Count >= required;

            // 进度广播 —— JournalPanel 实时更新
            EventBus.Publish(new OnGoalProgressEvent
            {
                met = _goalMetTriggers.Count,
                required = required,
                hintText = _activeGoalNode.hintText,
                completed = completed
            });

            Debug.Log($"[StoryManager] Goal 进度 {_goalMetTriggers.Count}/{required}（+{triggerId}）");

            if (completed)
            {
                Debug.Log("[StoryManager] Goal 达成 ✓ —— 剧情继续推进");
                _activeGoalNode = null;   // WaitUntil 检测到后继续
            }
        }

        // ================================================================
        // 等待信号 —— 协程间通信用的简单标志位
        // （Unity 单线程模型下，bool 标志位足够，不用 volatile/lock）
        // ================================================================
        internal bool DialogueAdvanceSignal;    // UI 推进对话时置 true
        internal bool PlayerInputSignal;        // WaitInput 等玩家输入
        internal bool SceneLoadedSignal;        // 场景加载完成
        internal bool CutsceneEndSignal;        // 过场播放完
        internal bool ChoiceMadeSignal;         // Choice 等玩家选择（保留给未来打字机式选项）
        internal bool DocumentClosedSignal;     // 纸面文档弹窗被玩家关闭

        // ================================================================
        // 分支选择回调 —— ChoicePanel 玩家点击选项后发布 OnChoiceMadeEvent
        // ================================================================

        private void OnChoiceMade(OnChoiceMadeEvent e)
        {
            _chosenOptionIndex = e.optionIndex;
            _waitingForChoice = false;  // 协程里的 WaitUntil 检测到后继续
        }

        /// <summary>
        /// 按幕 ID 查找幕索引 —— Choice 节点的 gotoActId 解析用
        /// </summary>
        private int FindActIndex(string actId)
        {
            if (_currentNovel == null || string.IsNullOrEmpty(actId)) return -1;
            for (int i = 0; i < _currentNovel.acts.Count; i++)
            {
                if (_currentNovel.acts[i].id == actId) return i;
            }
            return -1;
        }

        // ================================================================
        // 事件回调
        // ================================================================

        private void OnPlayerInteract(OnPlayerInteractEvent e)
        {
            // 纸面文档弹窗打开中 —— 弹窗自己处理 E 关闭，这里屏蔽，
            // 避免 DialogueAdvanceSignal 被误置导致关闭后剧情连跳
            if (_documentOpen) return;

            // 玩家按了交互键 —— 可能是：
            // a) 跳过打字 / 推进对话
            // b) WaitInput 节点
            // c) 激活场景里的触发器
            PlayerInputSignal = true;
            DialogueAdvanceSignal = true;
        }

        private void OnTriggerActivated(OnPlayerTriggerEvent e)
        {
            // 场景里的某个触发器被激活了 —— 如果正好是我们在等的那个节点，解除等待
            if (_waitingForTrigger == e.triggerId)
            {
                _waitingForTrigger = null;  // 协程里的 WaitUntil 会检测到并继续
            }

            // GoalNode 并行计数 —— 活跃目标存在时，任何目标触发器激活都计入进度
            CountGoalTrigger(e.triggerId);
        }
    }

    // ================================================================
    // StoryManager 专用事件类 —— 其他模块会订阅
    // ================================================================

    /// <summary>StoryManager 发布：节点开始执行</summary>
    public class OnNodeStartEvent { public NodeType nodeType; public int nodeIndex; }

    /// <summary>StoryManager 发布：节点执行完毕</summary>
    public class OnNodeEndEvent { public NodeType nodeType; public int nodeIndex; }

    /// <summary>StoryManager 发布：小说所有幕播完</summary>
    public class OnStoryEndEvent { }

    /// <summary>StoryManager 发布：激活某个触发器（让场景里的组件开始监听）</summary>
    public class OnTriggerActivationEvent
    {
        public string triggerId;
        public string parameters;  // JSON 字符串
    }

    // OnSceneLoadRequestEvent / OnSceneLoadedEvent 已统一定义在 Dawn.Core
    // （EventBus.cs）—— 不可在此重复定义，否则 EventBus 类型不匹配导致事件静默丢失。

    /// <summary>StoryManager 发布：开始播放 Cinemachine 过场</summary>
    public class OnCutsceneStartEvent { public string assetName; }

    /// <summary>场景/过场模块发布：过场播放完毕（StoryManager 收到后解除等待）</summary>
    public class OnCutsceneEndEvent { }

    /// <summary>场景里的触发器发布：某个触发器被玩家激活了</summary>
    public class OnPlayerTriggerEvent { public string triggerId; }

    /// <summary>
    /// StoryManager 发布：到达分支选择节点 —— ChoicePanel 监听并显示选项按钮
    /// options 直接传 List 引用（进程内事件，无需序列化）
    /// </summary>
    public class OnChoiceStartEvent
    {
        public string prompt;                       // 选择提示语
        public System.Collections.Generic.List<ChoiceOption> options;  // 选项列表
    }

    /// <summary>ChoicePanel 发布：玩家做出了选择 —— StoryManager 收到后解除挂起</summary>
    public class OnChoiceMadeEvent { public int optionIndex; }
}
