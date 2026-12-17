/**
 * SceneManager.cs
 * ------------------------------------------------------
 * 场景管理器 —— 负责场景加载/切换，协调主题系统
 *
 * 职责：
 *   1. 监听 StoryManager 的 OnSceneLoadRequestEvent → 执行场景切换
 *   2. 加载完成后发 OnSceneLoadedEvent 通知 StoryManager
 *   3. 初始化场景内的触发器、NPC、道具等（通过 SceneBootstrap）
 *   4. 清理上一个场景的残留对象，避免 DontDestroyOnLoad 泄漏
 *
 * 主题扩展：
 *   每个主题（逃生/叙事/动作/玄幻）对应一个 ISceneTheme 实现，
 *   新主题只要实现这个接口并注册就能被框架识别。
 */

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Dawn.Core;
using Dawn.Player;   // PlayerController —— spawn 落位时同步相机 yaw

namespace Dawn.Scene
{
    public class SceneManager : MonoBehaviour
    {
        // ================================================================
        // 单例
        // ================================================================
        private static SceneManager _instance;
        public static SceneManager Instance
        {
            get
            {
                if (_instance == null)
                    _instance = FindObjectOfType<SceneManager>();
                return _instance;
            }
        }

        // ================================================================
        // 运行时状态
        // ================================================================
        private string _currentSceneName;      // 当前场景名
        // 主题赋值链路尚未接入（主题注册表为预留接口）—— 显式 default 表明"当前恒为默认主题"，
        // CurrentTheme 读取行为与隐式默认值完全一致
        private SceneTheme _currentTheme = default;
        private bool _isLoading;               // 是否正在加载

        // ---- 三幕连续空间：随 OnSceneLoadRequestEvent 下发的出生点（一次性消费）----
        private bool _reqUseSpawn;
        private float _reqSpawnX;
        private float _reqSpawnY;
        private float _reqSpawnZ;
        private float _reqSpawnYaw;

        /// <summary>本次加载是否屏蔽"正在进入 XXX"加载界面（回合内重建 = true）</summary>
        private bool _suppressLoadingThisLoad;

        // ================================================================
        // 程序化场景注册表 —— 故事包专属场景的接入点
        // 故事包用 [RuntimeInitializeOnLoadMethod] 调 RegisterProceduralScene()
        // 注册自己的"虚拟场景"（纯代码生成，不需要真实 Unity Scene 文件）
        // 好处：故事资源完全自包含，删掉故事包 = 删掉注册代码，零残留
        //
        // 支持两种注册方式：
        //   1. RegisterProceduralScene(name, Action<GameObject>) —— 同步（现有故事用的）
        //   2. RegisterProceduralScene(name, Func<GameObject, IEnumerator>) —— 协程（需要异步加载场景/资源时）
        // 旧委托内部包装成 yield break 的协程运行，不破坏现有故事
        // ================================================================
        private static readonly Dictionary<string, Func<GameObject, IEnumerator>> _proceduralScenes
            = new Dictionary<string, Func<GameObject, IEnumerator>>();

        /// <summary>注册同步构建器（现有故事兼容）—— 包装为空协程（yield break 由实际方法返回，不在 lambda 里）</summary>
        public static void RegisterProceduralScene(string sceneName, Action<GameObject> builder)
        {
            if (string.IsNullOrEmpty(sceneName) || builder == null) return;
            _proceduralScenes[sceneName] = WrapSyncBuilder(builder);
            Debug.Log($"[SceneManager] 注册程序化场景（同步）: {sceneName}");
        }

        /// <summary>把同步 Action 包装成返回 IEnumerator 的委托 —— lambda 里不能 yield，所以用具名迭代器方法</summary>
        private static Func<GameObject, IEnumerator> WrapSyncBuilder(Action<GameObject> builder)
        {
            return root => SyncWrapper(builder, root);
        }

        private static IEnumerator SyncWrapper(Action<GameObject> builder, GameObject root)
        {
            builder(root);
            yield break;
        }

        /// <summary>注册协程构建器 —— 内部支持 yield return 等待异步操作（如 LoadScene Additive）</summary>
        public static void RegisterProceduralScene(string sceneName, Func<GameObject, IEnumerator> builder)
        {
            if (string.IsNullOrEmpty(sceneName) || builder == null) return;
            _proceduralScenes[sceneName] = builder;
            Debug.Log($"[SceneManager] 注册程序化场景（协程）: {sceneName}");
        }

        // ================================================================
        // 事件订阅（GameStateChange 本类从未订阅，死句柄已删）
        // ================================================================
        private Action _unsubSceneLoadRequest;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            // 订阅：StoryManager 请求加载场景
            _unsubSceneLoadRequest = EventBus.Subscribe<OnSceneLoadRequestEvent>(OnLoadRequest);
        }

        private void OnDestroy()
        {
            _unsubSceneLoadRequest?.Invoke();
        }

        // ================================================================
        // 公共 API
        // ================================================================

        /// <summary>当前场景名</summary>
        public string CurrentSceneName => _currentSceneName;
        /// <summary>当前主题</summary>
        public SceneTheme CurrentTheme => _currentTheme;
        /// <summary>是否正在加载</summary>
        public bool IsLoading => _isLoading;

        /// <summary>
        /// 直接加载某个场景（不带主题）
        /// </summary>
        public void LoadScene(string sceneName)
        {
            if (_isLoading) return;
            _reqUseSpawn = false;   // 公共 API 不携带出生点 —— 清掉上一请求的残留
            _suppressLoadingThisLoad = false;
            StartCoroutine(LoadSceneRoutine(sceneName));
        }

        // ================================================================
        // 事件回调
        // ================================================================

        private void OnLoadRequest(OnSceneLoadRequestEvent e)
        {
            Debug.Log($"[SceneManager] 收到场景加载请求: '{e.sceneName}'");
            // 记录出生点（三幕连续空间）—— 幕自带 spawn 时随请求下发，
            // 场景就绪后 ApplySpawnToPlayer() 一次性消费
            _reqUseSpawn = e.useSpawn;
            _reqSpawnX = e.spawnX;
            _reqSpawnY = e.spawnY;
            _reqSpawnZ = e.spawnZ;
            _reqSpawnYaw = e.spawnYaw;
            _suppressLoadingThisLoad = e.suppressLoadingScreen;

            if (!string.IsNullOrEmpty(e.sceneName))
            {
                StartCoroutine(LoadSceneRoutine(e.sceneName));
            }
            else
            {
                // 场景名为空 —— 直接发完成信号，让 StoryManager 继续
                EventBus.Publish(new OnSceneLoadedEvent());
            }
        }

        // ================================================================
        // 协程 —— 场景加载主流程
        // ================================================================

        private IEnumerator LoadSceneRoutine(string sceneName)
        {
            _isLoading = true;

            // 1. 通知外部：开始加载
            EventBus.Publish(new OnGamePauseEvent { isPaused = true });
            EventBus.Publish(new OnSceneChangedEvent
            {
                sceneName = sceneName,
                themeId = _currentTheme.ToString(),
                suppressLoadingScreen = _suppressLoadingThisLoad
            });

            // 1.5 程序化场景 —— 注册表里有这个场景名就不走 Unity 场景加载，
            //     直接在"[ProceduralScene]"容器下重建白模
            bool registryHit = _proceduralScenes.TryGetValue(sceneName, out var builder);
            Debug.Log($"[SceneManager] 场景 '{sceneName}' 注册表命中={registryHit}" +
                      (registryHit ? "" : $"（已注册场景: [{string.Join(", ", _proceduralScenes.Keys)}]）"));
            if (registryHit)
            {
                // ---- 三幕连续空间优化 ----
                // 目标场景就是当前已构建的程序化场景（玩家还活着）→ 不销毁重建：
                // 房间/触发器/证物/门锁状态全部保持原状，只把玩家传送到本幕出生点。
                // 《夜班》的 值班室→大堂走廊→404 就是这样一个连续空间里的三段旅程。
                // 玩家不存在（异常兜底）时仍走完整重建。
                if (sceneName == _currentSceneName && PlayerController.Instance != null)
                {
                    // 幕循环重播（act_sleep2 → act_01_wake）需要一次性触发器
                    // 恢复可用 —— 重置触发状态后重新激活（SceneTriggerable.Activate 幂等）
                    var triggers = FindObjectsOfType<SceneTriggerable>();
                    foreach (var t in triggers)
                    {
                        t.ResetTriggerState();
                        t.Activate();
                    }

                    ApplySpawnToPlayer();
                    _isLoading = false;
                    EventBus.Publish(new OnGamePauseEvent { isPaused = false });
                    EventBus.Publish(new OnSceneLoadedEvent());   // SceneLoadedSignal 依赖它，绝不能漏
                    Debug.Log($"[SceneManager] 连续空间复用场景 '{sceneName}' —— 触发器已重置，玩家已传送至本幕出生点");
                    yield break;
                }

                yield return BuildProceduralSceneRoutine(sceneName, builder);

                // 【2026-12-05 内存回收】旧程序化场景容器已销毁 —— 回收不再被引用的
                // 运行时材质/贴图/网格，防止每回合整场景重建时累积。
                // 静态缓存（僵尸模型池、FpsSfx 程序化音频等）仍有引用，不会被误卸。
                yield return Resources.UnloadUnusedAssets();

                // 【2026-12-06 卡顿优化】战斗预热暂存实例到此销毁 —— 预热资源刚被这次
                // UnloadUnusedAssets "看见"而保留，实例只多活这一小会儿，不常驻内存。
                Dawn.Gameplay.FPS.FpsPlayerController.PrewarmCleanup();

                // 首次构建也应用本幕出生点（覆盖故事包默认出生位；
                // act 无 spawn 时 useSpawn=false，保留生成器里的 CreatePlayer 位置）
                // FPS 玩法模式（DawnBuiltMarker 组件标记）已经手动把玩家生成在正确出生点，
                // 且 FpsPlayerController 不是 PlayerController.Instance —— 跳过，避免无意义警告。
                // 注意：不能用自定义 tag 判断 —— tag 未在 TagManager 定义时赋值会抛异常（已踩坑）
                var root = GameObject.Find("[ProceduralScene]");
                if (root == null || root.GetComponent<Dawn.Stories.Dawn.DawnBuiltMarker>() == null)
                {
                    ApplySpawnToPlayer();
                }
                else
                {
                    _reqUseSpawn = false;   // FPS 模式跳过 —— 消费掉待应用的 spawn 标记，防止残留到下一幕
                    Debug.Log("[SceneManager] 跳过 ApplySpawnToPlayer —— FPS 模式玩家已在正确出生点");
                }

                _currentSceneName = sceneName;
                _isLoading = false;
                EventBus.Publish(new OnGamePauseEvent { isPaused = false });
                EventBus.Publish(new OnSceneLoadedEvent());
                Debug.Log($"[SceneManager] 程序化场景构建完成: {sceneName}");
                yield break;
            }

            // 2. 异步加载场景
            AsyncOperation loadOp = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(sceneName);
            if (loadOp == null)
            {
                // 注册表没命中 + Unity 场景也不存在 —— 不无限挂起，发完成信号降级运行
                Debug.LogError($"[SceneManager] 场景 '{sceneName}' 既不在程序化注册表，也不是有效 Unity 场景 —— 降级继续剧情");
                _isLoading = false;
                EventBus.Publish(new OnSceneLoadedEvent());
                yield break;
            }
            loadOp.allowSceneActivation = false;

            // 等加载到 90% —— Unity 在 loadScene 模式下通常会到 0.9 就停住
            while (loadOp.progress < 0.9f)
            {
                // 这里可以发进度条事件
                yield return null;
            }

            // 激活场景
            loadOp.allowSceneActivation = true;
            yield return loadOp;

            // 3. 等下一帧 —— 确保 Awake/Start 都跑完了
            yield return null;

            // 4. 查找场景里的 SceneBootstrap，让它初始化触发器/NPC等
            var bootstrap = FindObjectOfType<SceneBootstrap>();
            if (bootstrap != null)
            {
                bootstrap.InitializeScene();
            }
            else
            {
                Debug.LogWarning($"[SceneManager] 场景 '{sceneName}' 没有 SceneBootstrap —— 场景内的触发器/NPC 不会被初始化");
            }

            // 5. 恢复游戏
            _currentSceneName = sceneName;
            _isLoading = false;
            EventBus.Publish(new OnGamePauseEvent { isPaused = false });

            // 6. 通知 StoryManager：场景加载完毕，可以继续执行节点了
            EventBus.Publish(new OnSceneLoadedEvent());

            Debug.Log($"[SceneManager] 场景加载完成: {sceneName}");
        }

        /// <summary>
        /// 程序化场景构建流程 —— 销毁旧容器 → 新建容器 → 执行故事包的构建委托
        /// 旧容器销毁 = 旧场景的房间/玩家/相机/触发器全部清理，零残留
        /// </summary>
        private IEnumerator BuildProceduralSceneRoutine(string sceneName, Func<GameObject, IEnumerator> builder)
        {
            // 1. 销毁上一个程序化场景的所有内容
            var old = GameObject.Find("[ProceduralScene]");
            if (old != null) Destroy(old);

            // 等一帧 —— 确保 Destroy 在新场景构建前生效（同帧创建同名物体会被 Find 命中旧物体）
            yield return null;

            // 2. 新容器 —— 所有故事场景物体都挂在它下面，切换时整体销毁
            var container = new GameObject("[ProceduralScene]");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(container,
                UnityEngine.SceneManagement.SceneManager.GetActiveScene());

            // 3. 执行故事包注册的构建器（协程版）
            // C# 铁律：任何 yield 都不能出现在带 catch 的 try 块里
            // 所以把 try/catch 拆到两个非迭代器里：
            //   tryBuilderCreate —— 只 catch "创建 IEnumerator" 这一步
            //   RunBuilderHelper —— 纯迭代器，catch 发生在 MoveNext 时（用 try/catch 包外面）
            IEnumerator inner = tryBuilderCreate(builder, container, sceneName);
            if (inner == null) yield break;

            // 这里用 try/catch 包 MoveNext —— 但 try 块里没有 yield（只有 hasNext 判定）
            // yield 发生在下一行，在 try/catch 外面
            //
            // 踩坑记录：不能写成 "if (hasNext == true) yield return ...; yield break;" ——
            // yield 恢复后会落到无条件的 yield break，导致构建器只执行第一步就退出
            // （Dawn 协程构建器只跑完 LoadSceneAsync 就停 → 无玩家/无 Marker/全是警告）
            while (true)
            {
                bool? hasNext = tryMoveNext(inner, sceneName);
                if (hasNext == false) yield break;     // 正常结束
                if (hasNext == null) yield break;      // MoveNext 抛异常 → 已打印日志，退出
                yield return inner.Current;            // 有下一步 → 挂起等待，恢复后继续循环
            }
        }

        /// <summary>安全创建构建器迭代器 —— 非迭代器方法，catch 放在这里</summary>
        private static IEnumerator tryBuilderCreate(Func<GameObject, IEnumerator> builder, GameObject container, string sceneName)
        {
            try { return builder(container); }
            catch (Exception ex)
            {
                Debug.LogError($"[SceneManager] 程序化场景 '{sceneName}' 创建失败: {ex.Message}\n{ex.StackTrace}");
                return null;
            }
        }

        /// <summary>安全 MoveNext —— 返回 null 表示抛异常、true 有下一步、false 已结束</summary>
        private static bool? tryMoveNext(IEnumerator inner, string sceneName)
        {
            try { return inner.MoveNext(); }
            catch (Exception ex)
            {
                Debug.LogError($"[SceneManager] 程序化场景 '{sceneName}' 构建中抛异常: {ex.Message}\n{ex.StackTrace}");
                return null;
            }
        }

        /// <summary>
        /// 把玩家放到本幕出生点（三幕连续空间新增）——
        /// 请求携带 useSpawn=true 时消费一次；否则什么都不做（保留 CreatePlayer 位置）。
        /// CharacterController 启用时直接改 transform 会被内部碰撞状态回弹 ——
        /// 标准做法：禁用 → 设置位置/朝向 → 再启用；第一人称相机水平角还要
        /// 调 PlayerController.SnapYaw 同步（_yaw 是私有状态）
        /// </summary>
        private void ApplySpawnToPlayer()
        {
            if (!_reqUseSpawn) return;
            _reqUseSpawn = false;   // 一次性消费 —— 避免残留影响下一次无 spawn 的加载

            var pc = PlayerController.Instance;
            var playerGo = pc != null ? pc.gameObject : GameObject.FindWithTag("Player");
            if (playerGo == null)
            {
                Debug.LogWarning("[SceneManager] spawn 落位失败 —— 场景里找不到玩家，保留生成器默认位置");
                return;
            }

            var cc = playerGo.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            playerGo.transform.position = new Vector3(_reqSpawnX, _reqSpawnY, _reqSpawnZ);
            playerGo.transform.rotation = Quaternion.Euler(0f, _reqSpawnYaw, 0f);
            if (cc != null) cc.enabled = true;

            // 同步第一人称相机水平角 —— 不同步的话传送后视角仍是旧朝向
            if (pc != null) pc.SnapYaw(_reqSpawnYaw);

            Debug.Log($"[SceneManager] 玩家已落位 ({_reqSpawnX}, {_reqSpawnY}, {_reqSpawnZ}) yaw={_reqSpawnYaw}");
        }
    }

    // ================================================================
    // 场景事件（OnSceneLoadRequestEvent / OnSceneLoadedEvent）
    // 统一定义在 Dawn.Core（EventBus.cs）—— 此处不再重复定义，
    // 否则与 Story 模块的同名类类型不匹配，事件会静默丢失。
    // ================================================================

    // ================================================================
    // ISceneTheme —— 主题扩展接口
    // 新主题实现这个接口，注册后就能被 SceneManager 使用
    // ================================================================

    /// <summary>
    /// 场景主题接口 —— 每个主题（逃生/叙事/动作/玄幻）实现这个
    ///
    /// 用法示例（逃生主题）：
    ///   public class SurvivalTheme : ISceneTheme
    ///   {
    ///       public SceneTheme ThemeId => SceneTheme.Survival;
    ///       public string[] RequiredSceneTags => new[] { "Exit", "Key" };
    ///       public void OnSceneEntered() { // 播放恐怖音效、启动物理交互... }
    ///   }
    ///
    /// 以后要加新主题（比如 "Sci-Fi"）：
    ///   1. 在 SceneTheme 枚举加一个值
    ///   2. 实现 ISceneTheme
    ///   3. 在 ThemeRegistry 里注册
    /// </summary>
    public interface ISceneTheme
    {
        /// <summary>主题 ID —— 对应 SceneTheme 枚举</summary>
        SceneTheme ThemeId { get; }

        /// <summary>该主题场景需要包含的标准 Tag —— SceneBootstrap 会检查这些对象是否存在</summary>
        string[] RequiredSceneTags { get; }

        /// <summary>场景进入时 —— 主题自己做初始化（音效、特效、AI 行为等）</summary>
        void OnSceneEntered();

        /// <summary>场景退出时 —— 清理主题特定的资源</summary>
        void OnSceneExited();
    }

    /// <summary>
    /// 主题注册表 —— 运行时维护所有可用主题的字典
    /// SceneManager.LoadScene 时根据当前主题找对应的 ISceneTheme 来初始化
    /// </summary>
    public static class ThemeRegistry
    {
        private static readonly System.Collections.Generic.Dictionary<SceneTheme, ISceneTheme> _themes
            = new System.Collections.Generic.Dictionary<SceneTheme, ISceneTheme>();

        /// <summary>注册主题 —— 一般在 GameManager.Awake 里统一注册</summary>
        public static void Register(ISceneTheme theme)
        {
            if (!_themes.ContainsKey(theme.ThemeId))
                _themes[theme.ThemeId] = theme;
        }

        /// <summary>查询某个主题是否已注册</summary>
        public static bool TryGet(SceneTheme id, out ISceneTheme theme)
        {
            return _themes.TryGetValue(id, out theme);
        }

        /// <summary>清除所有注册（游戏完全退出时用）</summary>
        public static void Clear() => _themes.Clear();
    }

    // ================================================================
    // SceneBootstrap —— 每个场景放一个，负责场景级初始化
    // ================================================================

    /// <summary>
    /// 场景引导脚本 —— 每个场景里放一个挂这个组件的 GameObject
    /// SceneManager 加载完场景后会自动找到它并调用 InitializeScene()
    ///
    /// 第一阶段实现为自动扫描场景里带 SceneTriggerableTag 的对象并激活
    /// 后续可以扩展为更复杂的场景生成器逻辑
    /// </summary>
    public class SceneBootstrap : MonoBehaviour
    {
        [Tooltip("场景可选名称 —— 留空则用 GameObject 名")]
        public string sceneId;

        [Tooltip("进入场景时显示的过场旁白 —— 留空不显示")]
        public string entryNarration;

        [Tooltip("旁白显示时长（秒）")]
        public float narrationDuration = 2f;

        /// <summary>
        /// SceneManager 调用的入口 —— 在这里初始化场景内的触发器/NPC/道具
        /// </summary>
        public void InitializeScene()
        {
            // 1. 如果该场景有入场旁白，显示一下
            if (!string.IsNullOrEmpty(entryNarration))
            {
                EventBus.Publish(new Dawn.Core.OnNarrationEvent
                {
                    text = entryNarration,
                    duration = narrationDuration,
                    isClosing = false
                });
            }

            // 2. 激活场景里的所有 SceneTriggerable —— 让它们开始监听剧情事件
            var triggers = FindObjectsOfType<SceneTriggerable>();
            foreach (var t in triggers)
            {
                t.Activate();
            }

            Debug.Log($"[SceneBootstrap] 初始化场景: {sceneId ?? gameObject.name}，激活了 {triggers.Length} 个触发器");
        }
    }
}
