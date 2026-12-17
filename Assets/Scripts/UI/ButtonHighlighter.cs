/**
 * ButtonHighlighter.cs
 * ------------------------------------------------------
 * UI 按钮焦点高亮器 —— 配合手柄/键盘导航工作
 *
 * 生产级设计：
 *   - 监听 OnInputDeviceChangedEvent 自动切换高亮模式
 *   - 手柄模式：显示一个明显的高亮（边框发光、缩放）
 *   - 鼠标模式：隐藏高亮（用 Button 自己的 Transition=ColorTint）
 *   - 用 EventSystem.current.currentSelectedGameObject 实时追踪当前选中的按钮
 *   - 组件可以挂在每个按钮上，也可以用一个全局管理器批量处理
 *
 * 用法：
 *   最简单的方式 —— 在 Button 所在的 UIPanel 里，把所有 Button 的 Graphic 存起来
 *   ButtonHighlighter 会自动监听 EventSystem 变化并切换高亮状态
 */

using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Dawn.Core;
using Dawn.InputAdapter;

namespace Dawn.UI
{
    public class ButtonHighlighter : MonoBehaviour
    {
        // ================================================================
        // Inspector
        // ================================================================

        [Header("高亮配置")]
        [Tooltip("高亮图片（Image）—— 选中时显示，未选中隐藏")]
        public Image highlightImage;

        [Tooltip("高亮颜色")]
        public Color highlightColor = new Color(1f, 0.85f, 0.3f, 1f);

        [Tooltip("被选中时按钮是否轻微放大")]
        public bool scaleOnHighlight = true;

        [Tooltip("放大倍数")]
        public float highlightScale = 1.05f;

        [Tooltip("缩放动画速度")]
        public float scaleSpeed = 12f;

        [Tooltip("高亮模式：当 EventSystem.currentSelectedGameObject == 本 GameObject 时触发")]
        public bool triggerByEventSystemSelection = true;

        // ================================================================
        // 运行时
        // ================================================================
        private RectTransform _rectTransform;
        private Vector3 _originalScale;
        private bool _isHighlighted;
        private InputDeviceType _currentDevice;
        private Action _unsubDeviceChanged;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            _originalScale = _rectTransform.localScale;

            if (highlightImage != null)
            {
                highlightImage.color = highlightColor;
                highlightImage.enabled = false;
            }

            // 订阅输入设备变更
            _unsubDeviceChanged = EventBus.Subscribe<OnInputDeviceChangedEvent>(OnDeviceChanged);
            _currentDevice = InputProvider.Instance != null ? InputProvider.Instance.CurrentDevice : InputDeviceType.MouseKeyboard;
        }

        private void OnDestroy()
        {
            _unsubDeviceChanged?.Invoke();
        }

        private void Update()
        {
            // 只有手柄/键盘模式才显示高亮
            if (_currentDevice == InputDeviceType.MouseKeyboard)
            {
                SetHighlight(false);
                return;
            }

            // 检测 EventSystem 选中
            if (triggerByEventSystemSelection && EventSystem.current != null)
            {
                bool shouldHighlight = EventSystem.current.currentSelectedGameObject == gameObject;
                SetHighlight(shouldHighlight);
            }

            // 平滑缩放
            if (scaleOnHighlight)
            {
                Vector3 target = _isHighlighted ? _originalScale * highlightScale : _originalScale;
                _rectTransform.localScale = Vector3.Lerp(_rectTransform.localScale, target, scaleSpeed * Time.deltaTime);
            }
        }

        // ================================================================
        // 公共方法 —— 外部可以强制触发
        // ================================================================

        public void SetHighlight(bool highlight)
        {
            if (_isHighlighted == highlight) return;
            _isHighlighted = highlight;
            if (highlightImage != null)
                highlightImage.enabled = highlight;
        }

        private void OnDeviceChanged(OnInputDeviceChangedEvent e)
        {
            _currentDevice = e.current;
            // 鼠标激活 → 立即隐藏高亮
            if (_currentDevice == InputDeviceType.MouseKeyboard)
            {
                SetHighlight(false);
            }
        }
    }
}
