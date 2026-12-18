/**
 * UIManager.cs
 * ------------------------------------------------------
 * UI 管理器 —— 面板栈 + Canvas 自动创建 + EventSystem 守护
 *
 * 生产级设计：
 *   1. **面板栈**：用 Stack<UIPanel> 管理打开的面板
 *      - 打开新面板时把当前面板压栈，新面板显示
 *      - 关闭面板时弹出栈顶，恢复上一个面板显示
 *      - 避免了"同时打开多个面板互相遮挡"的经典 Bug
 *   2. **自动基础设施**：如果场景里没有 Canvas/EventSystem —— 自动创建
 *      —— 空场景直接 Play 也能跑通 UI 系统
 *   3. **全局 ESC 处理**：按 ESC 关闭栈顶面板（从 Settings → PauseMenu → 无面板 → 暂停）
 *   4. **面板缓存**：用泛型字典缓存已打开过的面板实例，避免每次重新 FindObjectOfType
 *
 * 用法：
 *   // 打开主菜单
 *   UIManager.Instance.OpenPanel<MainMenuPanel>();
 *
 *   // 打开暂停菜单（从 Settings 返回时，自动恢复 PauseMenu）
 *   UIManager.Instance.OpenPanel<PauseMenuPanel>();
 *   UIManager.Instance.OpenPanel<SettingsPanel>();  // SettingsPanel 关了后自动恢复 PauseMenu
 *
 *   // 关闭当前面板（恢复栈顶）
 *   UIManager.Instance.ClosePanel();
 *
 *   // 强制清空所有面板（游戏退出到主菜单时用）
 *   UIManager.Instance.ClearAll();
 */

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Dawn.Core;
using Dawn.Gameplay.FPS;         // FpsScoreboardPanel —— FPS 模式 Tab 分流

namespace Dawn.UI
{
    public class UIManager : MonoBehaviour
    {
        // ================================================================
        // 单例
        // ================================================================
        private static UIManager _instance;
        public static UIManager Instance
        {
            get
            {
                if (_instance == null)
                    _instance = FindObjectOfType<UIManager>();
                return _instance;
            }
        }

        // ================================================================
        // 面板栈 —— 上一个打开的面板压在下面
        // ================================================================
        private readonly Stack<UIPanel> _panelStack = new Stack<UIPanel>();

        // 面板缓存 —— 每个面板类型只创建/查找一次
        private readonly Dictionary<System.Type, UIPanel> _panelCache = new Dictionary<System.Type, UIPanel>();

        // 当前活跃的面板
        private UIPanel _activePanel;

        // FPS 战绩面板的 ESC 抑制 —— ESC 关掉战绩后置位，防止 Tab 仍按住时
        // 轮询下一帧又把它打开（ESC 白按）；Tab 松开时解除
        private bool _scoreSuppress;

        // ================================================================
        // 运行时辅助
        // ================================================================
        private Canvas _mainCanvas;
        private Camera _displayFallbackCamera;
        private Camera[] _activeCameras = new Camera[4];

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            EnsureUIInfrastructure();

            // 挂在常驻管理器下，不随面板切换或场景卸载销毁。
            var cameraObject = new GameObject("UI Display Fallback Camera");
            cameraObject.transform.SetParent(transform, false);
            _displayFallbackCamera = cameraObject.AddComponent<Camera>();
            _displayFallbackCamera.targetDisplay = 0;
            _displayFallbackCamera.clearFlags = CameraClearFlags.SolidColor;
            _displayFallbackCamera.backgroundColor = new Color(0.04f, 0.05f, 0.07f);
            _displayFallbackCamera.cullingMask = 0; // 只清屏，不渲染场景，也不参与 Camera.main 复用。
            _displayFallbackCamera.depth = -100f;

            // 事件驱动 UI 层 —— 旁白/对话/选择这些不做 OpenPanel 入口，
            // 纯靠 EventBus 事件驱动显示。如果启动时不创建，剧情事件发出来
            // 没有任何订阅者 → 玩家全程看不到一句话（之前的"选完故事没反应"）。
            EnsureEventOverlays();
        }

        private void LateUpdate()
        {
            // 复用缓冲区，避免每帧获取相机列表时分配数组。
            int cameraCount = Camera.allCamerasCount;
            if (cameraCount > _activeCameras.Length)
                System.Array.Resize(ref _activeCameras, cameraCount);
            cameraCount = Camera.GetAllCameras(_activeCameras);

            for (int i = 0; i < cameraCount; i++)
            {
                var camera = _activeCameras[i];
                // 输出到纹理或其他 Display 的相机不能接管 Display 1。
                if (camera != _displayFallbackCamera && camera.targetDisplay == 0 && camera.targetTexture == null)
                {
                    _displayFallbackCamera.enabled = false;
                    return;
                }
            }

            _displayFallbackCamera.enabled = true;
        }

        private void Update()
        {
            // ESC 键 —— 关闭栈顶面板
            // 文档弹窗自行处理 ESC；关闭的同一帧也不打开暂停菜单。
            if (DocumentPanel.IsOpen || Time.frameCount == DocumentPanel.LastClosedFrame) return;

            // 战绩面板兜底 —— 它不进面板栈（ClearAll/ClosePanel 都关不到它）：
            // 模式切走后若仍开着（按住 Tab 跨模式切换），从缓存强制收掉，防全屏遮罩残留
            bool fpsMode = GameManager.Instance != null && GameManager.Instance.ActiveModeId == "FPS";
            if (!fpsMode &&
                _panelCache.TryGetValue(typeof(FpsScoreboardPanel), out var staleScore) &&
                staleScore != null && staleScore.IsOpen)
            {
                staleScore.Hide();
            }

            // Tab 键 —— 按玩法模式分流：
            //   FPS 模式 = 按住显示战绩（实时轮询按键状态，松开关闭）
            //   其他模式 = 线索笔记面板开关（非模态，不暂停游戏）
            if (!DocumentPanel.IsOpen)
            {
                if (fpsMode)
                {
                    // hold 交互：按住显示 / 松开关闭 —— 轮询 GetKey 实时状态而非
                    // KeyDown/KeyUp 边沿：同帧按下+松开（快速点按）会漏掉 KeyUp，
                    // 旧版面板就永远关不掉（卡死根因①）。
                    // 战绩面板直接 Show/Hide、完全不进面板栈：不压栈 HUD、
                    // 不参与暂停恢复链、不发布暂停事件 —— 与暂停菜单零交叉（卡死根因②）。
                    bool tabHeld = Input.GetKey(KeyCode.Tab);
                    if (tabHeld)
                    {
                        var score = GetOrCreatePanel<FpsScoreboardPanel>();
                        // UIPanel.Show 内部有 IsOpen 幂等守卫，每帧调用无副作用
                        if (score != null && !_scoreSuppress) score.Show();
                    }
                    else
                    {
                        _scoreSuppress = false;   // 松开 Tab 解除 ESC 抑制
                        var score = GetPanel<FpsScoreboardPanel>();   // 只查不建
                        if (score != null && score.IsOpen) score.Hide();
                    }
                }
                else if (Input.GetKeyDown(KeyCode.Tab))
                {
                    var journal = GetOrCreatePanel<JournalPanel>();
                    if (journal != null)
                    {
                        if (journal.IsOpen) ClosePanel();
                        else OpenPanel<JournalPanel>();
                    }
                    return;
                }
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                // 强制选择面板 —— 剧情 Choice 节点等待玩家决策时，
                // ESC 不允许关闭/跳过（关了会触发"重开但丢失选项"的恢复链，
                // 且剧情必须拿到选择才能推进 —— 这个面板是模态的）
                if (_activePanel is ChoicePanel && _activePanel.IsOpen) return;

                // 【2026-11】生化Z 技能面板消费 ESC（它不在本面板栈里）——
                // 面板打开中或本帧刚由面板消费过 ESC，都不得再弹暂停菜单
                if (Dawn.Gameplay.FPS.BioZSkillHub.IsOpen
                    || Time.frameCount == Dawn.Gameplay.FPS.BioZSkillHub.EscConsumedFrame) return;

                // FPS：战绩面板优先关闭 —— 它不进面板栈，栈关闭路径够不到它。
                // 置抑制标志：Tab 仍按住时下一轮询帧不会重开（否则 ESC 等于白按）
                if (GameManager.Instance != null && GameManager.Instance.ActiveModeId == "FPS")
                {
                    var score = GetPanel<FpsScoreboardPanel>();
                    if (score != null && score.IsOpen)
                    {
                        score.Hide();
                        _scoreSuppress = true;
                        return;
                    }
                }

                // 如果当前有面板打开 → 关闭它（让栈顶那个恢复）
                if (_activePanel != null && _panelStack.Count > 0)
                {
                    ClosePanel();
                    return;
                }

                // 游戏中按 ESC 但没面板 → 切换暂停
                if (GameManager.Instance != null &&
                    (GameManager.Instance.CurrentState == GameState.Playing ||
                     GameManager.Instance.CurrentState == GameState.Dialogue))
                {
                    OpenPanel<PauseMenuPanel>();
                }
                else if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused)
                {
                    ClosePanel();
                }
            }
        }

        // ================================================================
        // 公共 API —— 面板操作
        // ================================================================

        /// <summary>
        /// 打开面板 —— 如果当前有面板，先压栈再打开新的
        /// </summary>
        /// <typeparam name="T">面板类型（继承 UIPanel）</typeparam>
        public T OpenPanel<T>() where T : UIPanel
        {
            Debug.Log($"[UIManager] OpenPanel<{typeof(T).Name}>() called");

            var panel = GetOrCreatePanel<T>();
            if (panel == null)
            {
                Debug.LogError($"[UIManager] GetOrCreatePanel<{typeof(T).Name}>() 返回 null！");
                return null;
            }

            Debug.Log($"[UIManager] Panel found/created: {panel.gameObject.name}, IsOpen={panel.IsOpen}, activeSelf={panel.gameObject.activeSelf}");

            // 压栈当前面板
            if (_activePanel != null && _activePanel.IsOpen)
            {
                Debug.Log($"[UIManager] 压栈当前面板: {_activePanel.GetType().Name}");
                _panelStack.Push(_activePanel);
                _activePanel.Hide();
            }

            // 显示新面板
            _activePanel = panel;
            Debug.Log($"[UIManager] 调用 panel.Show()...");
            _activePanel.Show();
            Debug.Log($"[UIManager] panel.Show() 返回，IsOpen={panel.IsOpen}");

            // 通知 GameManager 暂停（非 HUD 层级的面板）
            if (panel.layer >= PanelLayer.GameplayPopup)
            {
                EventBus.Publish(new OnGamePauseEvent { isPaused = true });
            }

            return panel;
        }

        /// <summary>
        /// 关闭当前面板 —— 弹出栈顶的面板并恢复显示
        /// </summary>
        public void ClosePanel()
        {
            if (_activePanel != null)
            {
                _activePanel.Hide();
                _activePanel = null;
            }

            // 恢复栈顶上一个面板
            if (_panelStack.Count > 0)
            {
                var prev = _panelStack.Pop();
                prev.Show();
                _activePanel = prev;
            }
            else
            {
                // 栈空了 → 没有面板显示 → 恢复游戏
                EventBus.Publish(new OnGamePauseEvent { isPaused = false });
            }
        }

        /// <summary>
        /// 关闭所有面板 —— 清空面板栈
        /// </summary>
        public void ClearAll()
        {
            while (_panelStack.Count > 0)
            {
                var p = _panelStack.Pop();
                if (p.IsOpen) p.Hide();
            }
            if (_activePanel != null)
            {
                _activePanel.Hide();
                _activePanel = null;
            }
            EventBus.Publish(new OnGamePauseEvent { isPaused = false });
        }

        /// <summary>
        /// 【2026-12-06 卡顿优化】HUD 层面板预建预热 —— 战绩表等"首次打开才 AutoBuildUI"
        /// 的面板，先在加载遮罩期间建好并渲染一帧（生成中文字体图集），然后关闭。
        /// 只适用于 HUD 层、Show/Hide 不涉及暂停与光标切换的面板。
        /// </summary>
        public IEnumerator PrewarmHudPanelRoutine<T>() where T : UIPanel
        {
            var panel = GetOrCreatePanel<T>();
            if (panel == null || panel.IsOpen) yield break;
            panel.Show();
            yield return null;
            panel.Hide();
        }

        /// <summary>
        /// 当前是否有任何面板打开
        /// </summary>
        public bool HasOpenPanel => _activePanel != null && _activePanel.IsOpen;

        /// <summary>
        /// 当前活跃面板
        /// </summary>
        public UIPanel ActivePanel => _activePanel;

        // ================================================================
        // 面板查找/创建
        // ================================================================

        /// <summary>
        /// 按类型查询已存在的面板（只查不建）—— 玩法模式关闭专属 HUD 等场景用。
        /// 缓存优先，缓存没有再查场景；都没有返回 null。
        /// 与 GetOrCreatePanel 的区别：不会为不存在的面板创建 GameObject
        /// </summary>
        public T GetPanel<T>() where T : UIPanel
        {
            var type = typeof(T);

            if (_panelCache.TryGetValue(type, out var cached) && cached != null)
                return cached as T;

            return FindObjectOfType<T>();
        }

        private T GetOrCreatePanel<T>() where T : UIPanel
        {
            var type = typeof(T);

            if (_panelCache.TryGetValue(type, out var cached))
            {
                return cached as T;
            }

            // 先在场景里找
            var found = FindObjectOfType<T>();
            if (found != null)
            {
                _panelCache[type] = found;
                return found;
            }

            // 场景里没有 —— 自动创建一个空 GameObject 挂上这个面板
            var panelGo = new GameObject($"Panel_{type.Name}");
            panelGo.transform.SetParent(_mainCanvas != null ? _mainCanvas.transform : transform);
            panelGo.AddComponent<RectTransform>().anchorMin = Vector2.zero;
            panelGo.GetComponent<RectTransform>().anchorMax = Vector2.one;
            panelGo.GetComponent<RectTransform>().offsetMin = Vector2.zero;
            panelGo.GetComponent<RectTransform>().offsetMax = Vector2.zero;

            var newPanel = panelGo.AddComponent<T>();
            _panelCache[type] = newPanel;
            return newPanel;
        }

        // ================================================================
        // 事件驱动 UI 层 —— 剧情显示的"眼睛"
        // ================================================================

        /// <summary>
        /// 确保旁白/对话/选择三个事件驱动 UI 存在。
        /// 它们不像菜单面板有明确的打开入口，而是订阅 EventBus 后自己显隐——
        /// 所以必须在启动时创建一次，否则永远收不到剧情事件。
        /// </summary>
        private void EnsureEventOverlays()
        {
            // 1. 旁白层 —— 全屏居中文字（"凌晨两点十七分…"）
            if (FindObjectOfType<NarrationOverlay>() == null)
            {
                var go = new GameObject("Overlay_Narration", typeof(RectTransform));
                go.transform.SetParent(_mainCanvas.transform, false);
                StretchFull(go.GetComponent<RectTransform>());
                go.AddComponent<NarrationOverlay>();
                Debug.Log("[UIManager] 创建 NarrationOverlay（旁白层）");
            }

            // 2. 对话层 —— 底部对话框（说话者 + 打字机文本）
            if (FindObjectOfType<DialoguePanel>() == null)
            {
                var go = new GameObject("Panel_Dialogue", typeof(RectTransform));
                go.transform.SetParent(_mainCanvas.transform, false);
                StretchFull(go.GetComponent<RectTransform>());
                go.AddComponent<DialoguePanel>();
                Debug.Log("[UIManager] 创建 DialoguePanel（对话层）");
            }

            // 3. 选择层 —— ChoicePanel 的订阅在 Awake，创建即生效。
            //    预创建但不开（SetActive(false)）：等 OnChoiceStartEvent 到达时
            //    它自己 OpenPanel，Show() 会重新 SetActive(true)。
            if (FindObjectOfType<ChoicePanel>() == null)
            {
                var p = GetOrCreatePanel<ChoicePanel>();
                if (p != null) p.gameObject.SetActive(false);
                Debug.Log("[UIManager] 预创建 ChoicePanel（待选择事件自动弹出）");
            }

            // 4. 交互提示层 —— 玩家靠近可交互物时底部显示 "[E] xxx"。
            //    无事件订阅，靠 LateUpdate 轮询 PlayerInteractor，创建即可用。
            if (FindObjectOfType<InteractHint>() == null)
            {
                var go = new GameObject("Overlay_InteractHint", typeof(RectTransform));
                go.transform.SetParent(_mainCanvas.transform, false);
                StretchFull(go.GetComponent<RectTransform>());
                go.AddComponent<InteractHint>();
                Debug.Log("[UIManager] 创建 InteractHint（交互提示层）");
            }

            // 5. 纸面文档弹窗层 —— style=="document" 的旁白/对话节点
            //    由它模态展示（泛黄纸张 + 暂停游戏）。必须最后创建，
            //    保证 sibling 顺序在所有 overlay 之上（弹窗要盖住字幕/对话框）。
            if (FindObjectOfType<DocumentPanel>() == null)
            {
                var go = new GameObject("Overlay_Document", typeof(RectTransform));
                go.transform.SetParent(_mainCanvas.transform, false);
                StretchFull(go.GetComponent<RectTransform>());
                go.AddComponent<DocumentPanel>();
                go.transform.SetAsLastSibling();
                Debug.Log("[UIManager] 创建 DocumentPanel（纸面文档弹窗层）");
            }

            // 6. 线索笔记面板 —— Tab 键呼出，非模态（不暂停游戏），
            //    展示已收集证物列表 + GoalNode 进度。GetOrCreatePanel 按需创建，
            //    这里只预创建保证 Tab 首次按下即可用。
            if (FindObjectOfType<JournalPanel>() == null)
            {
                var go = new GameObject("Panel_Journal", typeof(RectTransform));
                go.transform.SetParent(_mainCanvas.transform, false);
                StretchFull(go.GetComponent<RectTransform>());
                go.AddComponent<JournalPanel>();
                go.SetActive(false);   // UIPanel.Show 时才激活
                Debug.Log("[UIManager] 创建 JournalPanel（线索笔记面板）");
            }
        }

        /// <summary>RectTransform 拉伸铺满父级</summary>
        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        // ================================================================
        // 自动基础设施 —— Canvas + EventSystem
        // ================================================================

        private void EnsureUIInfrastructure()
        {
            // EventSystem
            if (EventSystem.current == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.AddComponent<EventSystem>();
                // Input System 用 InputSystemUIInputModule —— 如果项目用的是 Input System
                // 否则用 StandaloneInputModule（旧输入系统）
#if UNITY_INPUT_SYSTEM
                esGo.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
                esGo.AddComponent<StandaloneInputModule>();
#endif
                Debug.Log("[UIManager] 自动创建 EventSystem");
            }

            // Main Canvas
            _mainCanvas = FindObjectOfType<Canvas>();
            if (_mainCanvas == null)
            {
                var canvasGo = new GameObject("MainCanvas");
                canvasGo.transform.SetParent(transform);
                _mainCanvas = canvasGo.AddComponent<Canvas>();
                _mainCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _mainCanvas.sortingOrder = 0;
                canvasGo.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                canvasGo.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1920, 1080);
                canvasGo.GetComponent<CanvasScaler>().matchWidthOrHeight = 0.5f;
                canvasGo.AddComponent<GraphicRaycaster>();
                canvasGo.layer = LayerMask.NameToLayer("UI") == -1 ? 5 : LayerMask.NameToLayer("UI");
                Debug.Log("[UIManager] 自动创建 MainCanvas");
            }
        }
    }
}
