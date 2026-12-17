/**
 * InteractHint.cs
 * ------------------------------------------------------
 * 交互提示UI —— 当玩家附近有可交互对象时，屏幕底部显示 "[E] 对话" 之类的提示
 *
 * 布局规范（借鉴成熟第一人称叙事游戏）：
 *   - 底部居中一行小字，位于旁白字幕行之下，不遮挡准星和画面中心
 *   - 无背景色块，靠描边 + 投影保证可读性（与旁白/对话层同规范）
 *   - 即时显隐：靠近出现、离开消失，实时跟随 PlayerInteractor 的瞄准目标
 *
 * 工作流程：
 *   1. 每帧从 PlayerInteractor 拿 CurrentTarget
 *   2. 如果有可交互对象，显示提示 + 传入它的 GetInteractPrompt()
 *   3. 如果没有，隐藏提示
 *
 * 设计：PlayerInteractor 是信息源头，UI 只负责显示 —— 符合 MVC 思想
 */

using System;
using UnityEngine;
using UnityEngine.UI;
using Dawn.Player;

namespace Dawn.UI
{
    public class InteractHint : MonoBehaviour
    {
        // ================================================================
        // Inspector 绑定
        // ================================================================

        [Header("UI 绑定")]
        [Tooltip("整个提示面板 —— 用来 Show/Hide，留空则启动时自动构建")]
        public GameObject hintPanel;

        [Tooltip("提示文字 —— 如 '[E] 对话'，留空则启动时自动构建")]
        public Text hintText;

        [Header("布局")]
        [Tooltip("距屏幕底部的高度 —— 应低于旁白字幕行（bottomY=105）")]
        public float bottomY = 45f;

        // ================================================================
        // 运行时
        // ================================================================
        private PlayerInteractor _interactor;
        private float _nextFindTime;    // 玩家可能晚于 UI 生成 —— 用节流重试兜底

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Start()
        {
            // 没有预制体绑定（纯代码创建的实例）→ 自动构建一套提示行 UI
            if (hintPanel == null || hintText == null)
                AutoBuildUI();

            hintPanel.SetActive(false);
        }

        /// <summary>
        /// 自动构建底部提示行 —— 无背景，白色描边小字，底部居中。
        /// </summary>
        private void AutoBuildUI()
        {
            // 根 —— 锚定屏幕底部居中，pivot 在自身底部中心
            var root = new GameObject("InteractHintRoot", typeof(RectTransform));
            root.transform.SetParent(transform, false);
            var rr = (RectTransform)root.transform;
            rr.anchorMin = rr.anchorMax = new Vector2(0.5f, 0f);   // 底边中点为锚
            rr.pivot = new Vector2(0.5f, 0f);                      // 以自身底边为基准
            rr.sizeDelta = new Vector2(600, 36);
            rr.anchoredPosition = new Vector2(0, bottomY);
            hintPanel = root;

            // 文字 —— 单行居中，按键提示用亮金色突出按键部分由文案自带
            var textGo = new GameObject("HintText", typeof(RectTransform));
            textGo.transform.SetParent(root.transform, false);
            var tr = (RectTransform)textGo.transform;
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
            tr.offsetMin = Vector2.zero; tr.offsetMax = Vector2.zero;
            var t = textGo.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = 20;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = new Color(0.95f, 0.94f, 0.90f);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;

            // 无背景块 → 描边 + 投影保证可读性（与旁白/对话层同规范）
            var outline = textGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            var shadow = textGo.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
            shadow.effectDistance = new Vector2(2.5f, -2.5f);

            hintText = t;
        }

        private void LateUpdate()
        {
            // 玩家可能晚于 UI 创建（DemoSceneBootstrap 异步生成）—— 每 0.5 秒重试查找
            if (_interactor == null)
            {
                if (Time.unscaledTime < _nextFindTime) return;
                _nextFindTime = Time.unscaledTime + 0.5f;

                var player = GameObject.FindWithTag("Player");
                if (player != null)
                    _interactor = player.GetComponent<PlayerInteractor>();
                if (_interactor == null) return;
            }

            var target = _interactor.CurrentTarget;
            // 文档弹窗打开（阅读暂停）—— 提示隐藏，避免盖在纸张上
            if (target != null && target.CanInteract() && !Dawn.UI.DocumentPanel.IsOpen)
            {
                // 显示提示
                hintPanel.SetActive(true);
                hintText.text = $"[E] {target.GetInteractPrompt()}";
            }
            else
            {
                hintPanel.SetActive(false);
            }
        }
    }
}
