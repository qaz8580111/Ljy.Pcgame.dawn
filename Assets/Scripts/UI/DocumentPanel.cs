/**
 * DocumentPanel.cs
 * ------------------------------------------------------
 * 纸面文档弹窗 —— 短信/留言/信件类剧情内容的阅读模态
 *
 * 设计规范（用户需求 + 成熟叙事游戏惯例）：
 *   1. 泛黄纸张卡片：内容放在"纸"上全量展示，符合阅读习惯
 *      （纸张底色/边缘做旧/噪点纹理均为程序生成，零外部素材）
 *   2. 模态弹窗动画：缩放 0.85→1 + 淡入，纸张带 1 度随机倾斜，
 *      仿"信纸被放到桌上"的观感；背景压暗隔离游戏画面
 *   3. 阅读即暂停：打开时 Time.timeScale=0（动画/物理/协程全停）
 *      + 解锁鼠标（可点击关闭）+ 屏蔽 E 交互，玩家无法控制场景
 *   4. 关闭：按 E / ESC / 鼠标左键均可关闭（用 unscaled 时间检测，
 *      timeScale=0 不影响输入），关闭后恢复时间流动、重新锁定鼠标，
 *      并广播 OnDocumentClosedEvent 让 StoryManager 推进剧情
 *
 * 数据路由：订阅 OnNarrationEvent / OnDialogueStartEvent，
 * 只有 style=="document" 的节点由本面板展示；
 * NarrationOverlay / DialoguePanel 对 document 样式直接忽略（三方互斥）。
 */

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Dawn.Core;

namespace Dawn.UI
{
    public class DocumentPanel : MonoBehaviour
    {
        // ================================================================
        // UI 绑定（纯代码构建，无预制体依赖）
        // ================================================================

        private GameObject _root;           // 全屏遮罩根
        private Image _backdrop;            // 压暗背景
        private RectTransform _paperRect;   // 纸张卡片
        private Image _paperImage;          // 纸张底图（程序生成泛黄纹理）
        private Text _titleText;            // 标题（发件人/来源），可空
        private Text _contentText;          // 正文 —— 全量展示
        private Text _closeHint;            // 关闭提示

        // 纸张参数 —— 阅读舒适区的成熟排版尺寸
        private const float PaperWidth = 760f;
        private const float PaperHeight = 520f;
        private const float PopDuration = 0.22f;    // 弹出动画时长

        // ================================================================
        // 运行时状态
        // ================================================================

        /// <summary>弹窗当前是否打开 —— UIManager 的 ESC 处理用它避免误开暂停菜单</summary>
        public static bool IsOpen { get; private set; }

        /// <summary>弹窗关闭时的时间帧 —— UIManager 用它防止"按 ESC 关弹窗的同帧又打开暂停菜单"</summary>
        public static int LastClosedFrame { get; private set; } = -1;

        private bool _opening;      // 弹出动画播放中（此期间不响应关闭）
        private float _paperTilt;   // 本张纸的随机倾斜角（-1.5° ~ 1.5°）

        // 程序生成纸张纹理的会话级缓存 —— 整个游戏生命周期只生成一次
        private static Sprite _paperSprite;

        private Action _unsubNarration;
        private Action _unsubDialogue;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Start()
        {
            AutoBuildUI();
            _root.SetActive(false);
            IsOpen = false;

            _unsubNarration = EventBus.Subscribe<OnNarrationEvent>(OnNarration);
            _unsubDialogue = EventBus.Subscribe<OnDialogueStartEvent>(OnDialogue);
        }

        private void OnDestroy()
        {
            _unsubNarration?.Invoke();
            _unsubDialogue?.Invoke();

            // 归还光标申请 —— 面板若在打开状态被销毁（切场景），不能让鼠标永久可见
            CursorManager.PopUnlock(this);

            // 安全兜底 —— 面板销毁时必须恢复时间流动，否则游戏永久卡死在暂停
            if (IsOpen)
            {
                Time.timeScale = 1f;
                IsOpen = false;
            }
        }

        private void Update()
        {
            if (!IsOpen || _opening) return;

            // 关闭输入 —— 用 Input System API（项目强制新输入系统，旧 Input 类在
            // 纯新模式下会抛异常）。wasPressedThisFrame 不受 timeScale=0 影响。
            bool closeKey = (Keyboard.current != null &&
                             (Keyboard.current.eKey.wasPressedThisFrame ||
                              Keyboard.current.escapeKey.wasPressedThisFrame))
                            ||
                            (Mouse.current != null &&
                             Mouse.current.leftButton.wasPressedThisFrame);
            if (closeKey) Close();
        }

        // ================================================================
        // 事件入口 —— 只有 document 样式由本面板接管
        // ================================================================

        private void OnNarration(OnNarrationEvent e)
        {
            if (e.style == "document") Open(e.text, null);
        }

        private void OnDialogue(OnDialogueStartEvent e)
        {
            if (e.style == "document") Open(e.text, e.speakerName);
        }

        // ================================================================
        // 打开 / 关闭
        // ================================================================

        /// <param name="title">标题（发件人/来源），null 或空则不显示标题行</param>
        private void Open(string content, string title)
        {
            if (IsOpen) return;   // 已打开 —— 忽略重复请求

            // ---- 暂停游戏世界 ----
            // timeScale=0：物理/动画/玩家控制协程全部冻结，鼠标转向用
            // Time.deltaTime 的代码也会停 —— 玩家无法控制场景
            Time.timeScale = 0f;

            // 解锁鼠标 —— 阅读文档是 UI 交互场景，光标必须可见
            // （交给 CursorManager 统一仲裁，关闭时归还）
            CursorManager.PushUnlock(this);

            // ---- 填充内容 ----
            _contentText.text = content ?? "";
            bool hasTitle = !string.IsNullOrEmpty(title);
            _titleText.transform.parent.gameObject.SetActive(hasTitle);
            if (hasTitle) _titleText.text = title;

            // 每张纸随机小倾斜 —— 模拟"随手放在桌上"的自然感
            _paperTilt = UnityEngine.Random.Range(-1.5f, 1.5f);
            _paperRect.localRotation = Quaternion.Euler(0f, 0f, _paperTilt);

            // ---- 播放弹出动画 ----
            _root.SetActive(true);
            IsOpen = true;
            _opening = true;
            StartCoroutine(PopInRoutine());
        }

        private void Close()
        {
            IsOpen = false;
            _opening = false;
            LastClosedFrame = Time.frameCount;   // 同帧守卫标记
            _root.SetActive(false);

            // ---- 恢复游戏世界 ----
            // 只有当前不在暂停菜单时才恢复时间流动
            // （极端情况：文档开着时又按出了暂停菜单 —— 不能抢着恢复）
            if (GameManager.Instance == null ||
                GameManager.Instance.CurrentState != GameState.Paused)
            {
                Time.timeScale = 1f;
            }

            // 归还光标解锁申请（若暂停菜单同时开着，它自己的申请仍会维持鼠标可见）
            CursorManager.PopUnlock(this);

            // 通知 StoryManager 推进剧情
            EventBus.Publish(new OnDocumentClosedEvent());
        }

        // ================================================================
        // 弹出动画 —— 缩放回弹 + 淡入（全部用 unscaled 时间，暂停不影响）
        // ================================================================

        private IEnumerator PopInRoutine()
        {
            try
            {
                // 初始状态：小 8% + 全透明
                _paperRect.localScale = Vector3.one * 0.92f;
                SetAlpha(0f);
                _backdrop.color = new Color(0f, 0f, 0f, 0f);

                float t = 0f;
                while (t < PopDuration)
                {
                    t += Time.unscaledDeltaTime;
                    float p = Mathf.Clamp01(t / PopDuration);
                    // easeOutBack —— 超过 1 一点点再回来，视觉上是"扑通放下"
                    const float c1 = 1.7f;
                    const float c3 = c1 + 1f;
                    float eased = 1f + c3 * Mathf.Pow(p - 1f, 3f) + c1 * Mathf.Pow(p - 1f, 2f);

                    _paperRect.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, eased);
                    SetAlpha(p);
                    _backdrop.color = new Color(0f, 0f, 0f, 0.65f * p);   // 背景同步压暗
                    yield return null;
                }

                _paperRect.localScale = Vector3.one;
                SetAlpha(1f);
                _backdrop.color = new Color(0f, 0f, 0f, 0.65f);
            }
            finally
            {
                // 无论协程是否被异常打断，必须解除 _opening ——
                // 否则关闭输入检查被永久跳过，弹窗无法关闭（本次事故根因）
                _opening = false;
            }
        }

        private void SetAlpha(float a)
        {
            // TryGetValue + 兜底 1 —— 任何未登记的 Graphic（如纸张底图）按全不透明处理，
            // 避免字典缺键抛 KeyNotFoundException 中断弹入协程（那会导致 _opening 卡 true、E 无法关闭）
            foreach (var g in _paperRect.GetComponentsInChildren<Graphic>())
            {
                float baseA = _baseAlphas.TryGetValue(g, out float v) ? v : 1f;
                var c = g.color;
                c.a = a * baseA;
                g.color = c;
            }
        }

        // 各 Graphic 的目标不透明度 —— 淡入时按比例缩放而不是全部拉到 1
        private readonly Dictionary<Graphic, float> _baseAlphas = new Dictionary<Graphic, float>();

        // ================================================================
        // UI 构建 —— 泛黄纸张 + 模态遮罩，全部程序生成
        // ================================================================

        private void AutoBuildUI()
        {
            // ---- 根：全屏铺满，置于 Canvas 最上层（UIManager 创建时保证 sibling 顺序）----
            _root = new GameObject("DocumentRoot", typeof(RectTransform));
            _root.transform.SetParent(transform, false);
            var rr = (RectTransform)_root.transform;
            rr.anchorMin = Vector2.zero; rr.anchorMax = Vector2.one;
            rr.offsetMin = Vector2.zero; rr.offsetMax = Vector2.zero;

            // ---- 遮罩：压暗背景 + 挡住点击穿透（模态的核心）----
            var backdropGo = new GameObject("Backdrop", typeof(RectTransform));
            backdropGo.transform.SetParent(_root.transform, false);
            var br = (RectTransform)backdropGo.transform;
            br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one;
            br.offsetMin = Vector2.zero; br.offsetMax = Vector2.zero;
            _backdrop = backdropGo.AddComponent<Image>();
            _backdrop.color = new Color(0f, 0f, 0f, 0.65f);
            _backdrop.raycastTarget = true;   // 鼠标点击被遮罩吸收，不会落到游戏场景

            // ---- 纸张卡片：居中，程序生成泛黄纹理 ----
            var paperGo = new GameObject("Paper", typeof(RectTransform));
            paperGo.transform.SetParent(_root.transform, false);
            _paperRect = (RectTransform)paperGo.transform;
            _paperRect.sizeDelta = new Vector2(PaperWidth, PaperHeight);
            _paperImage = paperGo.AddComponent<Image>();
            _paperImage.sprite = GetPaperSprite();
            _paperImage.type = Image.Type.Sliced;   // 纹理随卡片拉伸

            // 内边距 —— 内容区离纸边 56px，符合阅读留白
            const float pad = 56f;

            // ---- 标题行：发件人/来源，深棕色墨迹字，底部一条分隔线 ----
            var titleRow = new GameObject("TitleRow", typeof(RectTransform));
            titleRow.transform.SetParent(paperGo.transform, false);
            var tr = (RectTransform)titleRow.transform;
            tr.anchorMin = new Vector2(0f, 1f); tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0.5f, 1f);
            tr.sizeDelta = new Vector2(-pad * 2f, 64f);
            tr.anchoredPosition = new Vector2(0f, -pad * 0.6f);

            _titleText = MakeInkText("Title", titleRow.transform,
                new Vector2(0f, 0.35f), new Vector2(1f, 1f), 26, new Color(0.24f, 0.16f, 0.10f), TextAnchor.LowerLeft);

            // 分隔线 —— 细横线模拟信纸的抬头线
            var line = new GameObject("Divider", typeof(RectTransform));
            line.transform.SetParent(titleRow.transform, false);
            var lr = (RectTransform)line.transform;
            lr.anchorMin = new Vector2(0f, 0f); lr.anchorMax = new Vector2(1f, 0f);
            lr.pivot = new Vector2(0.5f, 0f);
            lr.sizeDelta = new Vector2(0f, 2f);
            var lineImg = line.AddComponent<Image>();
            lineImg.color = new Color(0.45f, 0.35f, 0.24f, 0.55f);
            lineImg.raycastTarget = false;
            _baseAlphas[lineImg] = 0.55f;

            // ---- 正文：深棕色墨迹，左上对齐（信件/短信的自然阅读方向）----
            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(paperGo.transform, false);
            var cr = (RectTransform)contentGo.transform;
            cr.anchorMin = Vector2.zero; cr.anchorMax = Vector2.one;
            cr.offsetMin = new Vector2(pad, pad + 10f);
            cr.offsetMax = new Vector2(-pad, -(pad * 0.6f + 64f + 10f));
            _contentText = MakeInkText("Content", contentGo.transform,
                Vector2.zero, Vector2.one, 24, new Color(0.22f, 0.15f, 0.10f), TextAnchor.UpperLeft);

            // ---- 关闭提示：右下角小字 ----
            var hintGo = new GameObject("CloseHint", typeof(RectTransform));
            hintGo.transform.SetParent(paperGo.transform, false);
            var hr = (RectTransform)hintGo.transform;
            hr.anchorMin = new Vector2(1f, 0f); hr.anchorMax = new Vector2(1f, 0f);
            hr.pivot = new Vector2(1f, 0f);
            hr.sizeDelta = new Vector2(300f, 30f);
            hr.anchoredPosition = new Vector2(-18f, 14f);
            _closeHint = MakeInkText("Hint", hintGo.transform, Vector2.zero, Vector2.one, 16,
                new Color(0.35f, 0.28f, 0.20f, 0.8f), TextAnchor.LowerRight);
            _closeHint.text = "按 E / 点击 关闭";
        }

        /// <summary>创建墨迹风格文字 —— 无描边（纸上不适用描边），阴影极轻</summary>
        private Text MakeInkText(string name, Transform parent,
            Vector2 aMin, Vector2 aMax, int fontSize, Color color, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = aMin; rt.anchorMax = aMax;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize;
            t.alignment = anchor;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;

            // 记录目标不透明度 —— 弹入动画按比例缩放
            _baseAlphas[t] = color.a;
            return t;
        }

        // ================================================================
        // 程序生成泛黄纸张纹理 —— 零外部素材，一次性生成后缓存
        // ================================================================

        private static Sprite GetPaperSprite()
        {
            if (_paperSprite != null) return _paperSprite;

            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            // 基色 —— 泛黄米色；噪点 + 边缘做旧 + 纤维感三层叠加
            var baseColor = new Color(0.914f, 0.855f, 0.722f);
            var rng = new System.Random(20260101);

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)(size - 1);
                    float v = y / (float)(size - 1);

                    // 1) 细噪点 —— 纸张纤维的颗粒感（±4%）
                    float noise = (float)(rng.NextDouble() - 0.5) * 0.08f;

                    // 2) 低频色斑 —— 老化发黄不均匀（两个方向的正弦叠加，伪随机）
                    float blotch = Mathf.Sin(u * 23.7f + v * 11.3f) * 0.018f
                                 + Mathf.Sin(u * 5.1f - v * 17.9f) * 0.022f;

                    // 3) 边缘做旧 —— 四周向中心渐暗 + 略微发褐（仿旧信纸的受潮边）
                    float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    float darken = Mathf.Clamp01(edge / 0.18f);          // 0=边 1=内
                    float agedFactor = Mathf.Lerp(0.78f, 1f, darken);    // 边缘亮度 78%

                    float f = agedFactor + noise + blotch;
                    var c = new Color(
                        Mathf.Clamp01(baseColor.r * f + (1f - darken) * 0.015f),   // 边缘偏褐：加一点红
                        Mathf.Clamp01(baseColor.g * f),
                        Mathf.Clamp01(baseColor.b * f - (1f - darken) * 0.03f));   // 边缘减蓝 → 发黄发褐
                    pixels[y * size + x] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();

            _paperSprite = Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f);
            _paperSprite.name = "NS_Paper";
            return _paperSprite;
        }
    }
}
