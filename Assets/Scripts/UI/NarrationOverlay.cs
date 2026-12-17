/**
 * NarrationOverlay.cs
 * ------------------------------------------------------
 * 旁白覆盖层 —— 屏幕正下方字幕式显示旁白文字，自动消失
 *
 * 视觉规范（借鉴 Firewatch / 艾迪芬奇的记忆等成熟叙事游戏）：
 *   - 无背景色块：不遮游戏画面，靠文字描边 + 阴影保证可读性
 *   - 底部居中：符合电影字幕的阅读习惯，视线不需要跳到屏幕中央
 *   - 自动避让：对话面板可见时整体上移，避免两行文字叠在一起
 *
 * 用途：
 *   - 小说式旁白（"深夜，你在一间陌生的房间里醒来..."）
 *   - 场景切换提示（"第一幕 · 苏醒"）
 *   - 触发器激活提示（"靠近门 [E]" —— SceneTriggerable 也走这条通道）
 *
 * 和 DialoguePanel 的区别：
 *   - 没有说话者，单行/短段落字幕样式
 *   - 只自动消失，没有"按E推进"的交互（除非持续时间设成 999f 手动控制）
 */

using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Dawn.Core;

namespace Dawn.UI
{
    public class NarrationOverlay : MonoBehaviour
    {
        // ================================================================
        // Inspector 绑定
        // ================================================================

        [Header("UI 绑定")]
        [Tooltip("旁白面板根对象")]
        public GameObject panelRoot;

        [Tooltip("旁白文字 —— 留空则启动时自动构建")]
        public Text narrationText;

        [Header("动画")]
        [Tooltip("文字打字速度 —— 从 GameConfig 读取")]
        public float typingSpeed = 20f;

        [Tooltip("淡入淡出时间")]
        public float fadeDuration = 0.5f;

        [Tooltip("行间距")]
        public float lineSpacing = 1.2f;

        [Header("布局")]
        [Tooltip("距屏幕底部的基准高度 —— 位于交互提示行之上")]
        public float bottomY = 105f;

        [Tooltip("对话面板可见时的抬高高度 —— 避免与对话文字重叠")]
        public float dialogueVisibleY = 255f;

        // ================================================================
        // 事件订阅
        // ================================================================
        private Action _unsubNarration;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Start()
        {
            // 没有预制体绑定（纯代码创建的实例）→ 自动构建一套白模 UI
            if (panelRoot == null || narrationText == null)
                AutoBuildUI();

            panelRoot.SetActive(false);
            typingSpeed = GameConfig.Instance.narrationTypingSpeed;
            _unsubNarration = EventBus.Subscribe<OnNarrationEvent>(OnNarration);
        }

        /// <summary>
        /// 自动构建字幕式旁白 UI —— 底部居中、无背景块，描边+阴影保证可读性。
        /// 美术资源接入后，可在场景预制体里拖绑定替代这段。
        /// </summary>
        private void AutoBuildUI()
        {
            // 根 —— 锚定屏幕底部居中，pivot 在自身底部中心，方便用 bottomY 控制高度
            var root = new GameObject("NarrationRoot", typeof(RectTransform));
            root.transform.SetParent(transform, false);
            var rr = (RectTransform)root.transform;
            rr.anchorMin = rr.anchorMax = new Vector2(0.5f, 0f);   // 底边中点为锚
            rr.pivot = new Vector2(0.5f, 0f);                      // 以自身底边为基准
            rr.sizeDelta = new Vector2(1000, 130);
            rr.anchoredPosition = new Vector2(0, bottomY);
            panelRoot = root;

            // 注意：不创建背景 Image —— 背景色块会遮住游戏画面。
            // 可读性交给文字描边（Outline）+ 投影（Shadow）。

            // 文字 —— 居中排版，浅暖白色，带黑描边和投影（电影字幕样式）
            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(root.transform, false);
            var tr = (RectTransform)textGo.transform;
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
            tr.offsetMin = Vector2.zero; tr.offsetMax = Vector2.zero;
            var t = textGo.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = 26;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = new Color(0.95f, 0.94f, 0.90f);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;

            // 描边 —— 黑色轮廓让文字在任何亮背景上都能读清
            var outline = textGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            // 投影 —— 增加一层柔和的分离感，双保险
            var shadow = textGo.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
            shadow.effectDistance = new Vector2(3f, -3f);

            narrationText = t;
        }

        /// <summary>
        /// 每次播放前刷新垂直位置 —— 对话可见时上移避让，平时贴底。
        /// </summary>
        private void UpdatePosition()
        {
            var y = DialoguePanel.IsDialogueVisible ? dialogueVisibleY : bottomY;
            ((RectTransform)panelRoot.transform).anchoredPosition = new Vector2(0, y);
        }

        private void OnDestroy()
        {
            _unsubNarration?.Invoke();
        }

        private void OnNarration(OnNarrationEvent e)
        {
            // document 样式由 DocumentPanel（纸面弹窗）接管 —— 本层只管字幕旁白
            if (e.style == "document") return;

            // 打断正在播放的
            StopAllCoroutines();
            StartCoroutine(PlayNarrationRoutine(e.text, Mathf.Max(0.5f, e.duration)));
        }

        // ================================================================
        // 协程 —— 旁白播放（打字机 —— 场景旁白/氛围渲染的节奏感呈现）
        // ================================================================

        private IEnumerator PlayNarrationRoutine(string text, float duration)
        {
            // 0. 播放前刷新位置 —— 对话可见时上移避让
            UpdatePosition();

            // 1. 淡入
            panelRoot.SetActive(true);
            float elapsed = 0;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                SetAlpha(Mathf.Clamp01(elapsed / fadeDuration));
                yield return null;
            }
            SetAlpha(1f);

            // 2. 打字
            narrationText.text = "";
            foreach (char c in text)
            {
                narrationText.text += c;
                yield return new WaitForSeconds(1f / Mathf.Max(typingSpeed, 1f));
            }

            // 3. 等待剩余时间（保证读者有时间看完）
            float remainAfterTyping = duration - (text.Length / Mathf.Max(typingSpeed, 1f));
            if (remainAfterTyping > 0)
                yield return new WaitForSeconds(remainAfterTyping);

            // 4. 淡出
            elapsed = 0;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                SetAlpha(Mathf.Clamp01(1f - elapsed / fadeDuration));
                yield return null;
            }
            SetAlpha(0f);
            panelRoot.SetActive(false);
        }

        private void SetAlpha(float a)
        {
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
