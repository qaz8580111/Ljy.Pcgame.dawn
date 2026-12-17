/**
 * DialoguePanel.cs
 * ------------------------------------------------------
 * 对话面板UI —— 屏幕底部显示说话者名字和对话内容
 *
 * 工作流程：
 *   1. 订阅 OnDialogueStartEvent → 显示面板、开始打字
 *   2. 打字机效果逐字显示（coroutine）
 *   3. 玩家按 E → 触发 OnPlayerInteractEvent → UI 快进或 StoryManager 推进下一句
 *   4. StoryManager 内部会在收到 OnPlayerInteractEvent 时设 DialogueAdvanceSignal
 *      这会让 StoryManager 继续执行下一个节点（下一句对话或触发器等）
 *
 * 为什么用"打字机 + 按E推进"的模式？
 *   —— 叙事游戏的标准交互节奏，让玩家有时间看完每句对话
 *   —— 同时给视频录制留出节奏，不会太快或太慢
 */

using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Dawn.Core;

namespace Dawn.UI
{
    public class DialoguePanel : MonoBehaviour
    {
        // ================================================================
        // Inspector 绑定 —— 在 UGUI Canvas 里拖对应的组件过来
        // ================================================================

        [Header("UI 绑定")]
        [Tooltip("整个对话面板的根对象 —— 用来 Show/Hide")]
        public GameObject panelRoot;

        [Tooltip("说话者名字 —— 留空则启动时自动构建")]
        public Text speakerNameText;

        [Tooltip("对话内容 —— 支持多行，留空则自动构建")]
        public Text dialogueText;

        [Tooltip("提示文字 —— 比如「按 E 继续」")]
        public Text continueHintText;

        [Header("动画")]
        [Tooltip("打字速度 —— 从 GameConfig 读取")]
        public float typingSpeed = 30f;

        [Tooltip("面板淡入淡出时间")]
        public float fadeDuration = 0.2f;

        [Tooltip("打字时是否显示「按E跳过」提示")]
        public bool showSkipHint = true;

        // ================================================================
        // 运行时
        // ================================================================
        private Coroutine _typingCoroutine;
        private bool _isTyping;
        private string _fullText;
        private float _alpha;

        /// <summary>
        /// 对话面板当前是否可见 —— 静态只读标记。
        /// NarrationOverlay 用它在播放旁白时抬高避让，避免两行文字叠在一起。
        /// </summary>
        public static bool IsDialogueVisible { get; private set; }

        // 事件订阅（ViewMode 本类从未订阅，死句柄已删）
        private Action _unsubStart;
        private Action _unsubAdvance;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Start()
        {
            // 没有预制体绑定（纯代码创建的实例）→ 自动构建一套白模对话框
            if (panelRoot == null || dialogueText == null)
                AutoBuildUI();

            // 初始隐藏面板
            _alpha = 0f;
            panelRoot.SetActive(false);
            typingSpeed = GameConfig.Instance.dialogueTypingSpeed;
            continueHintText?.gameObject.SetActive(false);

            // 订阅事件
            _unsubStart = EventBus.Subscribe<OnDialogueStartEvent>(OnDialogueStart);
            _unsubAdvance = EventBus.Subscribe<OnPlayerInteractEvent>(OnAdvance);
        }

        /// <summary>
        /// 自动构建字幕式对话框 —— 底部锚定、无背景块，描边+阴影保证可读性。
        /// 布局规范与 NarrationOverlay 一致（借鉴 Firewatch 等叙事游戏的字幕排版），
        /// 美术资源接入后可在场景预制体里拖绑定替代这段。
        /// </summary>
        private void AutoBuildUI()
        {
            // 根 —— 锚定屏幕底部居中，pivot 在自身底部中心
            var root = new GameObject("DialogueRoot", typeof(RectTransform));
            root.transform.SetParent(transform, false);
            var rr = (RectTransform)root.transform;
            rr.anchorMin = rr.anchorMax = new Vector2(0.5f, 0f);   // 底边中点为锚
            rr.pivot = new Vector2(0.5f, 0f);                      // 以自身底边为基准
            rr.sizeDelta = new Vector2(1100, 200);
            rr.anchoredPosition = new Vector2(0, 30);              // 略高于屏幕底边
            panelRoot = root;

            // 注意：不创建背景 Image —— 无色块遮挡，靠描边 + 投影保证可读性

            // 说话者名字 —— 顶部金色小字（叙事游戏惯例：说话者用强调色区分）
            speakerNameText = CreateLabel("SpeakerName", root.transform,
                new Vector2(0.02f, 0.78f), new Vector2(0.6f, 1f),
                20, new Color(0.90f, 0.80f, 0.45f), TextAnchor.LowerLeft);

            // 对话正文 —— 主区域，白色描边字
            dialogueText = CreateLabel("DialogueText", root.transform,
                new Vector2(0.02f, 0.10f), new Vector2(0.98f, 0.76f),
                24, new Color(0.95f, 0.94f, 0.90f), TextAnchor.UpperLeft);

            // 按键提示 —— 右下角小灰字（不打扰阅读）
            continueHintText = CreateLabel("ContinueHint", root.transform,
                new Vector2(0.7f, 0.0f), new Vector2(0.98f, 0.10f),
                16, new Color(0.75f, 0.75f, 0.75f), TextAnchor.MiddleRight);
        }

        /// <summary>创建一个铺满指定锚区间的 uGUI Text，自动附加描边+投影</summary>
        private Text CreateLabel(string name, Transform parent,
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

            // 无背景块 → 可读性依赖描边和投影（与旁白层同规范）
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
            shadow.effectDistance = new Vector2(2.5f, -2.5f);
            return t;
        }

        private void OnDestroy()
        {
            _unsubStart?.Invoke();
            _unsubAdvance?.Invoke();
        }

        // ================================================================
        // 事件回调
        // ================================================================

        private void OnDialogueStart(OnDialogueStartEvent e)
        {
            // "document"（纸面弹窗）/"keypad"（密码键盘弹窗）由专用模态面板接管
            // —— 这两个样式只承担"锁玩家输入"协议，本层只管字幕对话
            if (e.style == "document" || e.style == "keypad") return;

            // 显示面板 + 淡入
            StopAllCoroutines();
            StartCoroutine(FadePanel(true));

            // 设置说话者名字
            if (speakerNameText != null)
            {
                speakerNameText.text = string.IsNullOrEmpty(e.speakerName) ? "???" : e.speakerName;
            }

            // 开始打字
            _fullText = e.text ?? "";
            if (_typingCoroutine != null) StopCoroutine(_typingCoroutine);
            _typingCoroutine = StartCoroutine(TypeTextRoutine(_fullText));
        }

        private void OnAdvance(OnPlayerInteractEvent e)
        {
            // 玩家按 E —— 如果还在打字，立刻显示完整文字；
            // 如果已经打完了，通知 StoryManager 推进到下一句
            if (_isTyping)
            {
                FinishTyping();
            }
            else
            {
                // 已打完 → StoryManager 会收到 OnPlayerInteractEvent 设 DialogueAdvanceSignal
                // 我们这边只要淡出面板就行
                StartCoroutine(FadePanel(false));
            }
        }

        // ================================================================
        // 协程 —— 打字机
        // ================================================================

        private IEnumerator TypeTextRoutine(string text)
        {
            _isTyping = true;
            dialogueText.text = "";

            if (showSkipHint && continueHintText != null)
                continueHintText.gameObject.SetActive(true);

            foreach (char c in text)
            {
                dialogueText.text += c;
                yield return new WaitForSeconds(1f / Mathf.Max(typingSpeed, 1f));
            }

            _isTyping = false;

            // 打字结束后，把提示改成"按E继续"
            if (continueHintText != null)
            {
                continueHintText.text = "按 E 继续";
            }
        }

        private void FinishTyping()
        {
            if (_typingCoroutine != null) StopCoroutine(_typingCoroutine);
            dialogueText.text = _fullText;
            _isTyping = false;
            if (continueHintText != null)
                continueHintText.text = "按 E 继续";
        }

        // ================================================================
        // 面板淡入淡出
        // ================================================================

        private IEnumerator FadePanel(bool fadeIn)
        {
            if (fadeIn)
            {
                IsDialogueVisible = true;   // 立即标记 —— 旁白层此刻起开始避让
                panelRoot.SetActive(true);
                float elapsed = 0;
                while (elapsed < fadeDuration)
                {
                    elapsed += Time.deltaTime;
                    _alpha = Mathf.Clamp01(elapsed / fadeDuration);
                    SetPanelAlpha(_alpha);
                    yield return null;
                }
                SetPanelAlpha(1f);
            }
            else
            {
                float elapsed = 0;
                while (elapsed < fadeDuration)
                {
                    elapsed += Time.deltaTime;
                    _alpha = Mathf.Clamp01(1f - elapsed / fadeDuration);
                    SetPanelAlpha(_alpha);
                    yield return null;
                }
                panelRoot.SetActive(false);
                SetPanelAlpha(0f);
                IsDialogueVisible = false;  // 完全隐藏后 —— 旁白层可以回到贴底位置
            }
        }

        private void SetPanelAlpha(float a)
        {
            // 遍历面板下所有 Graphic（TMP/Image/Text）设 alpha
            var graphics = panelRoot.GetComponentsInChildren<Graphic>();
            foreach (var g in graphics)
            {
                var c = g.color;
                c.a = a;
                g.color = c;
            }
        }
    }
}
