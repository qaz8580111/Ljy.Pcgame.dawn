/**
 * JournalPanel.cs
 * ------------------------------------------------------
 * 线索笔记面板 —— 玩家自由探索解谜的进度中枢
 *
 * 设计规范：
 *   - Tab 键呼出/关闭：非模态（不改 timeScale），随时查阅不打断探索
 *   - 左右分栏：左侧证物列表（已收集的证物标题），右侧详情区
 *     （点击条目回看证物正文 —— 复用 DocumentPanel 纸张弹窗）
 *   - 顶部常驻进度条：当前 GoalNode 的收集进度（"线索 3/4"），
 *     让玩家随时知道自己还差什么 —— GoalNode 挂起期间的玩家侧自救通道
 *   - 视觉风格与主菜单/设置面板统一：深色底 + 泛黄纸张点缀
 *
 * 数据来源：
 *   - OnEvidenceCollectedEvent → 累加证物列表
 *   - OnGoalProgressEvent → 更新进度显示
 *   - 证物正文缓存自 OnDialogueStartEvent（document 样式且 speakerName 匹配
 *     —— EvidencePickup 用它弹证物正文，这里顺带缓存以支持回看）
 */

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Dawn.Core;
using Dawn.Story;

namespace Dawn.UI
{
    public class JournalPanel : UIPanel
    {
        // ================================================================
        // 面板配置 —— 非 HUD 层级但不暂停游戏（Tab 随时查阅不打断探索）
        // ================================================================

        /// <summary>
        /// 降层级 —— GameplayPopup 层会让 UIManager 广播暂停事件，笔记面板不能暂停：
        /// 降到 HUD 层级（低于弹窗层）但自身排序保证显示在最上层。
        /// 面板栈的 ESC 关闭逻辑对 HUD 层同样生效（ClosePanel 通用）。
        /// 改为 override 并先调 base.Awake()：基类版负责 CanvasGroup 兜底
        /// （此前 private 隐藏导致基类 Awake 从未执行，靠 Show 里的空判断侥幸没炸）
        /// </summary>
        protected override void Awake()
        {
            base.Awake();
            layer = PanelLayer.HUD;
        }

        // ================================================================
        // UI 绑定（纯代码构建）
        // ================================================================

        private Text _titleText;                 // 面板标题
        private Text _progressText;              // 线索进度 "线索 3/4"
        private RectTransform _listContent;      // 证物列表容器（ScrollRect 内容）
        private Text _detailText;                // 右侧详情区（选中证物预览）
        private Text _emptyHint;                 // 空列表提示
        private readonly List<GameObject> _listItems = new List<GameObject>();
        private readonly List<Button> _listButtons = new List<Button>();

        // ================================================================
        // 数据缓存
        // ================================================================

        // 已收集证物 —— id → 标题（保持收集顺序）
        private readonly List<string> _evidenceIds = new List<string>();
        private readonly List<string> _evidenceTitles = new List<string>();

        // 证物正文缓存 —— id → body（回看用，来自 EvidencePickup 弹出的 document 事件）
        private static readonly Dictionary<string, string> _bodyCache = new Dictionary<string, string>();

        // 当前 GoalNode 进度
        private int _goalMet;
        private int _goalRequired;   // 0 = 没有活跃的 GoalNode
        private bool _goalCompleted;
        private string _goalHint;

        // 事件订阅
        private Action _unsubCollected;
        private Action _unsubGoalProgress;
        private Action _unsubDocDialogue;

        // ================================================================
        // UIPanel 生命周期
        // ================================================================

        protected override void OnPanelOpened()
        {
            if (_titleText == null) AutoBuildUI();
            RefreshList();
            RefreshProgress();

            // HUD 层级不会走 UIPanel 的弹窗自动解锁，但条目需要鼠标点击 → 单独申请
            CursorManager.PushUnlock(this);
        }

        protected override void OnPanelClosed()
        {
            // 面板关闭不清理数据 —— 证物列表跨场景保留（整个故事周目内有效）
            CursorManager.PopUnlock(this);
        }

        // ================================================================
        // 事件订阅 —— Awake/OnDestroy（UIPanel 基类未定义则用 Unity 生命周期）
        // ================================================================

        private void Start()
        {
            if (_titleText == null) AutoBuildUI();

            _unsubCollected = EventBus.Subscribe<OnEvidenceCollectedEvent>(OnEvidenceCollected);
            _unsubGoalProgress = EventBus.Subscribe<OnGoalProgressEvent>(OnGoalProgress);
            // 缓存证物正文 —— EvidencePickup 弹出 document 对话时顺带记录
            _unsubDocDialogue = EventBus.Subscribe<OnDialogueStartEvent>(OnDocDialogue);
        }

        private void OnDestroy()
        {
            _unsubCollected?.Invoke();
            _unsubGoalProgress?.Invoke();
            _unsubDocDialogue?.Invoke();
        }

        // ================================================================
        // 事件处理
        // ================================================================

        private void OnEvidenceCollected(OnEvidenceCollectedEvent e)
        {
            if (string.IsNullOrEmpty(e.evidenceId)) return;
            if (_evidenceIds.Contains(e.evidenceId)) return;   // 去重

            _evidenceIds.Add(e.evidenceId);
            _evidenceTitles.Add(string.IsNullOrEmpty(e.title) ? e.evidenceId : e.title);

            // 弹窗先开、收集后到的时序 —— 用暂存正文补缓存（弹窗期间玩家已读过）
            if (_pendingTitle == e.title && !string.IsNullOrEmpty(_pendingBody))
            {
                if (!_bodyCache.ContainsKey(e.evidenceId))
                    _bodyCache[e.evidenceId] = _pendingBody;
                _pendingTitle = null;
                _pendingBody = null;
            }

            if (IsOpen) RefreshList();
        }

        private void OnGoalProgress(OnGoalProgressEvent e)
        {
            _goalMet = e.met;
            _goalRequired = e.required;
            _goalCompleted = e.completed;
            if (!string.IsNullOrEmpty(e.hintText)) _goalHint = e.hintText;

            if (IsOpen) RefreshProgress();
        }

        /// <summary>
        /// 缓存证物正文 —— EvidencePickup.Interact 发布 document 样式对话事件，
        /// speakerName = 证物标题，与 Journal 列表标题匹配后缓存 body
        /// </summary>
        private void OnDocDialogue(OnDialogueStartEvent e)
        {
            if (e.style != "document") return;
            if (string.IsNullOrEmpty(e.speakerName) || string.IsNullOrEmpty(e.text)) return;

            // 按标题匹配已收集证物 —— 找到对应 id 缓存正文
            for (int i = 0; i < _evidenceTitles.Count; i++)
            {
                if (_evidenceTitles[i] == e.speakerName && !_bodyCache.ContainsKey(_evidenceIds[i]))
                {
                    _bodyCache[_evidenceIds[i]] = e.text;
                    return;
                }
            }

            // 证物尚未收集（正在弹窗中）—— 先暂存正文，收集事件到达时补挂缓存
            _pendingTitle = e.speakerName;
            _pendingBody = e.text;
        }

        private string _pendingTitle;   // 弹窗先开、收集后到的时序暂存
        private string _pendingBody;

        // ================================================================
        // 列表渲染
        // ================================================================

        private void RefreshList()
        {
            // 清旧条目
            foreach (var item in _listItems) Destroy(item);
            _listItems.Clear();
            _listButtons.Clear();

            bool empty = _evidenceIds.Count == 0;
            if (_emptyHint != null) _emptyHint.gameObject.SetActive(empty);
            if (empty) return;

            for (int i = 0; i < _evidenceIds.Count; i++)
            {
                var id = _evidenceIds[i];
                var titleText = _evidenceTitles[i];

                var itemGo = new GameObject($"Item_{id}", typeof(RectTransform));
                itemGo.transform.SetParent(_listContent, false);
                var rt = (RectTransform)itemGo.transform;
                rt.sizeDelta = new Vector2(0f, 44f);

                var btn = itemGo.AddComponent<Button>();
                var img = itemGo.AddComponent<Image>();
                img.color = new Color(1f, 1f, 1f, 0.06f);
                btn.targetGraphic = img;

                // 条目文字
                var label = new GameObject("Label", typeof(RectTransform));
                label.transform.SetParent(itemGo.transform, false);
                var lr = (RectTransform)label.transform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
                lr.offsetMin = new Vector2(14f, 0f); lr.offsetMax = new Vector2(-14f, 0f);
                var t = label.AddComponent<Text>();
                t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                t.fontSize = 20;
                t.alignment = TextAnchor.MiddleLeft;
                t.color = new Color(0.92f, 0.88f, 0.78f);
                t.text = titleText;
                t.raycastTarget = false;

                // 点击条目 → 详情区显示正文预览
                var capturedId = id;
                var capturedTitle = titleText;
                btn.onClick.AddListener(() =>
                {
                    ShowDetail(capturedId, capturedTitle);
                });

                _listItems.Add(itemGo);
                _listButtons.Add(btn);
            }
        }

        private void ShowDetail(string id, string title)
        {
            if (_detailText == null) return;
            if (_bodyCache.TryGetValue(id, out var body))
            {
                _detailText.text = $"—— {title} ——\n\n{body}";
            }
            else
            {
                _detailText.text = $"—— {title} ——\n\n（按 Tab 关闭笔记后，在场景中重新查看该证物可再次阅读）";
            }
        }

        private void RefreshProgress()
        {
            if (_progressText == null) return;

            if (_goalRequired <= 0)
            {
                // 没有活跃的 GoalNode —— 显示已收集总数
                _progressText.text = _evidenceIds.Count > 0
                    ? $"已收集线索 {_evidenceIds.Count} 条"
                    : "";
                _progressText.gameObject.SetActive(_evidenceIds.Count > 0);
                return;
            }

            string state = _goalCompleted ? " ✓ 已达成" : "";
            _progressText.text = $"线索 {_goalMet}/{_goalRequired}{state}";
            if (!_goalCompleted && !string.IsNullOrEmpty(_goalHint))
            {
                _progressText.text += $"\n{_goalHint}";
            }
            _progressText.gameObject.SetActive(true);
        }

        // ================================================================
        // UI 构建 —— 与主菜单/设置面板统一的深色视觉
        // ================================================================

        private void AutoBuildUI()
        {
            // 全屏半透明底（非模态 —— 不像 DocumentPanel 那样压暗全屏挡操作）
            var bg = new GameObject("Bg", typeof(RectTransform));
            bg.transform.SetParent(transform, false);
            var br = (RectTransform)bg.transform;
            br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one;
            br.offsetMin = Vector2.zero; br.offsetMax = Vector2.zero;
            var bgImg = bg.AddComponent<Image>();
            bgImg.color = new Color(0.06f, 0.07f, 0.09f, 0.92f);
            bgImg.raycastTarget = true;   // 挡住点击穿透到场景

            // 中央卡片 —— 左窄右宽布局
            var card = new GameObject("Card", typeof(RectTransform));
            card.transform.SetParent(transform, false);
            var cr = (RectTransform)card.transform;
            cr.anchorMin = cr.anchorMax = new Vector2(0.5f, 0.5f);
            cr.sizeDelta = new Vector2(900f, 560f);
            var cardImg = card.AddComponent<Image>();
            cardImg.color = new Color(0.12f, 0.13f, 0.16f, 0.98f);

            // 标题
            var titleGo = new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(card.transform, false);
            var tr = (RectTransform)titleGo.transform;
            tr.anchorMin = new Vector2(0f, 1f); tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0.5f, 1f);
            tr.sizeDelta = new Vector2(-48f, 56f);
            tr.anchoredPosition = new Vector2(0f, -16f);
            _titleText = MakeText("TitleText", titleGo.transform, 30, new Color(0.95f, 0.90f, 0.80f), TextAnchor.MiddleLeft);
            _titleText.text = "线 索 笔 记　（Tab 关闭）";

            // 进度行 —— 标题右侧
            var progGo = new GameObject("Progress", typeof(RectTransform));
            progGo.transform.SetParent(card.transform, false);
            var pr = (RectTransform)progGo.transform;
            pr.anchorMin = new Vector2(1f, 1f); pr.anchorMax = new Vector2(1f, 1f);
            pr.pivot = new Vector2(1f, 1f);
            pr.sizeDelta = new Vector2(360f, 56f);
            pr.anchoredPosition = new Vector2(-24f, -16f);
            _progressText = MakeText("ProgressText", progGo.transform, 18, new Color(0.85f, 0.72f, 0.45f), TextAnchor.UpperRight);
            _progressText.gameObject.SetActive(false);

            // 左栏：证物列表（ScrollRect）
            var listPanel = new GameObject("ListPanel", typeof(RectTransform));
            listPanel.transform.SetParent(card.transform, false);
            var lp = (RectTransform)listPanel.transform;
            lp.anchorMin = new Vector2(0f, 0f); lp.anchorMax = new Vector2(0f, 1f);
            lp.pivot = new Vector2(0f, 0.5f);
            lp.sizeDelta = new Vector2(340f, -130f);
            lp.anchoredPosition = new Vector2(24f, 0f);

            var listMask = listPanel.AddComponent<RectMask2D>();
            var scroll = listPanel.AddComponent<ScrollRect>();
            var listImg = listPanel.AddComponent<Image>();
            listImg.color = new Color(1f, 1f, 1f, 0.04f);

            var viewport = new GameObject("Viewport", typeof(RectTransform));
            viewport.transform.SetParent(listPanel.transform, false);
            var vp = (RectTransform)viewport.transform;
            vp.anchorMin = Vector2.zero; vp.anchorMax = Vector2.one;
            vp.offsetMin = Vector2.zero; vp.offsetMax = Vector2.zero;
            vp.AddComponent<RectMask2D>();

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            var cc = (RectTransform)content.transform;
            cc.anchorMin = new Vector2(0f, 1f); cc.anchorMax = new Vector2(1f, 1f);
            cc.pivot = new Vector2(0.5f, 1f);
            cc.sizeDelta = new Vector2(0f, 0f);
            var grid = content.AddComponent<VerticalLayoutGroup>();
            grid.spacing = 6f;
            grid.padding = new RectOffset(0, 0, 8, 8);
            grid.childControlHeight = false;
            grid.childForceExpandHeight = false;
            grid.childForceExpandWidth = true;
            grid.childControlWidth = true;
            var fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = vp;
            scroll.content = cc;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 24f;
            _listContent = cc;

            // 空列表提示
            var emptyGo = new GameObject("EmptyHint", typeof(RectTransform));
            emptyGo.transform.SetParent(listPanel.transform, false);
            var er = (RectTransform)emptyGo.transform;
            er.anchorMin = Vector2.zero; er.anchorMax = Vector2.one;
            er.offsetMin = Vector2.zero; er.offsetMax = Vector2.zero;
            _emptyHint = MakeText("EmptyText", emptyGo.transform, 18, new Color(0.6f, 0.6f, 0.62f), TextAnchor.MiddleCenter);
            _emptyHint.text = "还没有收集到任何线索\n\n留意场景中可以查看的物件\n（按 Tab 关闭本面板）";

            // 右栏：详情区
            var detailPanel = new GameObject("DetailPanel", typeof(RectTransform));
            detailPanel.transform.SetParent(card.transform, false);
            var dp = (RectTransform)detailPanel.transform;
            dp.anchorMin = new Vector2(1f, 0f); dp.anchorMax = new Vector2(1f, 1f);
            dp.pivot = new Vector2(1f, 0.5f);
            dp.sizeDelta = new Vector2(-420f, -130f);
            dp.anchoredPosition = new Vector2(-24f, 0f);
            var detailImg = detailPanel.AddComponent<Image>();
            detailImg.color = new Color(1f, 1f, 1f, 0.04f);

            var detailContent = new GameObject("DetailContent", typeof(RectTransform));
            detailContent.transform.SetParent(detailPanel.transform, false);
            var dc = (RectTransform)detailContent.transform;
            dc.anchorMin = Vector2.zero; dc.anchorMax = Vector2.one;
            dc.offsetMin = new Vector2(18f, 16f); dc.offsetMax = new Vector2(-18f, -16f);
            _detailText = MakeText("DetailText", detailContent.transform, 20, new Color(0.90f, 0.87f, 0.80f), TextAnchor.UpperLeft);
            _detailText.text = "点击左侧线索查看详情";
        }

        /// <summary>创建标准文字 —— 供 AutoBuildUI 内部使用</summary>
        private Text MakeText(string name, Transform parent, int fontSize, Color color, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize;
            t.alignment = anchor;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }
    }
}
