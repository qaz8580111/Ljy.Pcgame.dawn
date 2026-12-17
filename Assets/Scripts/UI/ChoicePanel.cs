/**
 * ChoicePanel.cs
 * ------------------------------------------------------
 * 分支选择面板 —— Choice 剧情节点的 UI
 *
 * 工作流程：
 *   1. StoryManager 执行到 NodeType.Choice 节点 → 发布 OnChoiceStartEvent
 *   2. 本面板监听到事件 → 自动打开（UIManager.OpenPanel）→ 动态生成选项按钮
 *   3. 玩家点击某个选项 → 发布 OnChoiceMadeEvent → StoryManager 解除挂起并跳幕
 *   4. StoryManager 收到选择后继续跑节点 —— 本面板保持打开直到选择被消费
 *      （通过 OnNodeEndEvent 的 Choice 类型判断 → 关闭自己）
 *
 * 防呆设计：
 *   - ESC 会触发 UIManager.ClosePanel 关闭栈顶面板 → 如果剧情还在等选择，
 *     OnPanelClosed 里检测 StoryManager.IsWaitingForChoice → 下一帧重新打开
 *     （强制玩家必须做出选择才能继续，防止剧情挂起卡死）
 *   - 所有 UI 纯代码构建（LegacyRuntime.ttf），零预制体依赖
 */

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Dawn.Core;
using Dawn.Story;

namespace Dawn.UI
{
    public class ChoicePanel : UIPanel
    {
        // ================================================================
        // 运行时
        // ================================================================
        private Text _promptText;                    // 选择提示语（原生 Text，零 TMP 依赖）
        private readonly List<Button> _optionButtons = new List<Button>();
        private bool _hasMadeChoice;                 // 本次选择是否已完成（防重复提交）

        // 最近一次选择事件缓存 —— 面板被意外关闭（ESC/栈顶恢复）后重新打开时，
        // 用它重新填充选项。没有它，重开的面板只剩黑色背景、没有按钮，
        // 剧情等选择 + 无按钮可选 = 永久卡死（本次事故根因）
        private OnChoiceStartEvent _lastEvent;

        // 事件订阅
        private Action _unsubChoiceStart;
        private Action _unsubNodeEnd;

        private Font _font;                          // 缓存字体 —— 每次构建按钮不用重复加载

        // ================================================================
        // Unity 生命周期
        // ================================================================

        protected override void Awake()
        {
            base.Awake();
            layer = PanelLayer.GameplayPopup;   // 弹窗层 —— 高于对话 HUD

            // 订阅选择事件 —— 不需要面板先打开，事件到达时自己 OpenPanel
            _unsubChoiceStart = EventBus.Subscribe<OnChoiceStartEvent>(OnChoiceStart);
            // 节点结束（选择被 StoryManager 消费后）→ 关闭自己
            _unsubNodeEnd = EventBus.Subscribe<OnNodeEndEvent>(OnNodeEnd);
        }

        protected void OnDestroy()
        {
            _unsubChoiceStart?.Invoke();
            _unsubNodeEnd?.Invoke();
        }

        // ================================================================
        // 事件回调
        // ================================================================

        private void OnChoiceStart(OnChoiceStartEvent e)
        {
            // 缓存本次选择事件 —— 意外关闭后的重开恢复依赖它
            _lastEvent = e;

            // 如果面板已经打开（连续两个 Choice 节点），先清掉旧按钮
            if (IsOpen)
            {
                ClearOptions();
            }

            _hasMadeChoice = false;
            UIManager.Instance.OpenPanel<ChoicePanel>();

            // Show() 之后（OnPanelOpened 已跑完）再填充选项
            PopulateOptions(e.prompt, e.options);
        }

        private void OnNodeEnd(OnNodeEndEvent e)
        {
            // Choice 节点执行完毕（玩家已选择，StoryManager 已解析跳转）→ 关闭面板
            if (e.nodeType == NodeType.Choice && IsOpen)
            {
                _hasMadeChoice = true;
                _lastEvent = null;   // 选择已消费 —— 清缓存，防止陈旧事件误触发恢复
                UIManager.Instance.ClosePanel();
            }
        }

        // ================================================================
        // 面板生命周期
        // ================================================================

        protected override void OnPanelOpened()
        {
            // 纯代码构建背景 + 提示语容器（选项按钮由 PopulateOptions 动态填充）
            if (_promptText == null) AutoBuildBase();

            // 防呆：如果之前被 ESC 关闭过（栈里恢复出来的面板），隐藏旧按钮
            ClearOptions();

            // ★ 恢复路径 —— 面板被意外关闭后（OnPanelClosed 的重开协程）走这里：
            //   OnChoiceStart 不会再发，必须用缓存的事件重新填充选项，
            //   否则面板只剩黑底没有按钮，剧情永久卡死
            if (!_hasMadeChoice && _lastEvent != null &&
                StoryManager.Instance != null && StoryManager.Instance.IsWaitingForChoice)
            {
                Debug.Log("[ChoicePanel] 重开恢复 —— 用缓存事件重新填充选项");
                PopulateOptions(_lastEvent.prompt, _lastEvent.options);
            }
        }

        protected override void OnPanelClosed()
        {
            // 关键防呆：ESC/意外关闭时如果剧情还在等选择 → 下一帧重新打开
            // 否则 StoryManager 的 WaitUntil 永远挂起，剧情卡死
            if (!_hasMadeChoice && StoryManager.Instance != null && StoryManager.Instance.IsWaitingForChoice)
            {
                Debug.LogWarning("[ChoicePanel] 选择面板被意外关闭（ESC）—— 剧情等待中，重新打开");
                ReopenNextFrame();
            }

            ClearOptions();
        }

        // ESC 关闭 → 延迟一帧重新打开（避免在 Hide 过程中递归 Show）
        private void ReopenNextFrame()
        {
            // 用一个临时协程宿主 —— 面板 SetActive(false) 时协程会停，
            // 所以挂到 UIManager 上（它常驻）
            var host = UIManager.Instance.gameObject;
            var runner = host.GetComponent<ChoicePanelReopenRunner>();
            if (runner == null) runner = host.AddComponent<ChoicePanelReopenRunner>();
            runner.Reopen();
        }

        // ================================================================
        // 选项填充
        // ================================================================

        private void PopulateOptions(string prompt, List<ChoiceOption> options)
        {
            // 先清旧按钮再填充 —— 保证幂等：
            // 正常路径（OnChoiceStart）与恢复路径（OnPanelOpened）可能连续各调一次，
            // 不清空会出现两套重叠按钮
            ClearOptions();

            if (_promptText != null)
                _promptText.text = string.IsNullOrEmpty(prompt) ? "" : prompt;

            if (options == null || options.Count == 0)
            {
                // 没有选项的 Choice 节点 —— 自动选择第 0 项直接继续（防御性处理）
                Debug.LogWarning("[ChoicePanel] Choice 节点没有选项 —— 自动继续");
                EventBus.Publish(new OnChoiceMadeEvent { optionIndex = 0 });
                return;
            }

            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // 从提示语下方开始，纵向排列选项按钮
            float y = -0.10f;    // 相对面板中心的偏移
            float spacing = 0.11f;
            for (int i = 0; i < options.Count; i++)
            {
                // requireFlags 过滤 —— 条件选项（自由探索解谜：证据充分才显示，
                // 如"质问/道歉"分支需要持有对应证物；未达条件直接隐藏而非置灰）
                var sm = StoryManager.Instance;
                if (options[i].requireFlags != null && options[i].requireFlags.Count > 0 &&
                    (sm == null || !sm.Flags.HasAll(options[i].requireFlags)))
                {
                    Debug.Log($"[ChoicePanel] 选项 {i} requireFlags 未满足 —— 隐藏: {options[i].text}");
                    continue;
                }

                int index = i;   // 闭包捕获 —— 避免 for 循环变量陷阱
                var btn = CreateOptionButton(options[i].text, new Vector2(0.5f, 0.5f + y));
                y -= spacing;
                btn.onClick.AddListener(() =>
                {
                    if (_hasMadeChoice) return;   // 防重复点击
                    _hasMadeChoice = true;
                    Debug.Log($"[ChoicePanel] 玩家选择选项 {index}: {options[index].text}");
                    EventBus.Publish(new OnChoiceMadeEvent { optionIndex = index });
                    // 面板关闭由 OnNodeEnd(Choice) 触发 —— 不在这里 ClosePanel，
                    // 避免 StoryManager 还没消费选择时面板先关导致状态错乱
                });
                _optionButtons.Add(btn);
            }

            // 键盘/手柄焦点导航：上下键在选项间移动
            for (int i = 0; i < _optionButtons.Count; i++)
            {
                var nav = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? _optionButtons[i - 1] : null,
                    selectOnDown = i < _optionButtons.Count - 1 ? _optionButtons[i + 1] : null
                };
                _optionButtons[i].navigation = nav;
            }

            // 默认选中第一个选项
            if (EventSystem.current != null && _optionButtons.Count > 0)
                _optionButtons[0].Select();
        }

        private void ClearOptions()
        {
            foreach (var b in _optionButtons)
            {
                if (b != null) Destroy(b.gameObject);
            }
            _optionButtons.Clear();
        }

        // ================================================================
        // UI 构建 —— 背景容器 + 提示语
        // ================================================================

        private void AutoBuildBase()
        {
            // 面板根RectTransform —— 不铺满全屏：底部选项区域，
            // 背景半透明条带（不遮游戏画面，恐怖氛围需要看到环境）
            var rt = GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.25f, 0.08f);
            rt.anchorMax = new Vector2(0.75f, 0.62f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            // 半透明黑背景条
            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.82f);

            // 提示语 —— 顶部
            var promptGo = new GameObject("Prompt", typeof(RectTransform), typeof(Text));
            promptGo.transform.SetParent(transform, false);
            var promptRt = promptGo.GetComponent<RectTransform>();
            promptRt.anchorMin = new Vector2(0f, 1f);
            promptRt.anchorMax = new Vector2(1f, 1f);
            promptRt.pivot = new Vector2(0.5f, 0f);
            promptRt.sizeDelta = new Vector2(0, 70);
            promptRt.anchoredPosition = new Vector2(0, -8f);
            _promptText = promptGo.GetComponent<Text>();
            _promptText.alignment = TextAnchor.UpperCenter;
            _promptText.fontSize = 26;
            _promptText.color = new Color(0.9f, 0.9f, 0.9f);
            _promptText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        // ================================================================
        // 选项按钮构建
        // ================================================================

        private Button CreateOptionButton(string text, Vector2 anchorPos)
        {
            var go = new GameObject($"Choice_{text}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorPos;
            rt.anchorMax = anchorPos;
            rt.sizeDelta = new Vector2(440, 56);
            rt.anchoredPosition = Vector2.zero;

            go.GetComponent<Image>().color = new Color(0.12f, 0.12f, 0.16f, 0.95f);

            var btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.5f, 0.3f, 0.7f, 1f);   // 紫色调 —— 恐怖氛围
            colors.pressedColor = new Color(0.4f, 0.25f, 0.6f, 1f);
            colors.selectedColor = new Color(0.5f, 0.3f, 0.7f, 1f);
            btn.colors = colors;

            // 按钮文字
            var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            var textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;
            var txt = textGo.GetComponent<Text>();
            txt.text = text;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.fontSize = 22;
            txt.color = Color.white;
            txt.font = _font != null ? _font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            return btn;
        }
    }

    /**
     * ChoicePanel 重开协程宿主 —— 挂在 UIManager 常驻物体上
     * 面板自身 SetActive(false) 后协程会停止，所以重开逻辑要挂在别处
     */
    public class ChoicePanelReopenRunner : MonoBehaviour
    {
        private bool _pending;

        public void Reopen() => _pending = true;

        private void Update()
        {
            if (!_pending) return;
            _pending = false;
            UIManager.Instance.OpenPanel<ChoicePanel>();
        }
    }
}
