/**
 * InputProvider.cs
 * ------------------------------------------------------
 * 输入提供者 —— 封装 Input System，提供"键鼠/手柄当前活动类型"
 *
 * 生产级设计：
 *   - 监听 Input System 的各输入源（Gamepad/Mouse/Keyboard）活动
 *   - 切换输入设备时自动广播 OnInputDeviceChangedEvent
 *   - UI 层监听这个事件 —— 切换成手柄导航时隐藏鼠标光标，显示焦点高亮
 *   - 提供 Button 映射查询（手柄哪个按钮对应 A/B/X/Y）
 *
 * 手柄按钮映射（Xbox/通用标准）：
 *   ButtonSouth (A)  → 确认/选择
 *   ButtonNorth (Y)  → 特殊操作（如"收藏"/"关注"）
 *   ButtonEast  (B)  → 取消/返回
 *   ButtonWest  (X)  → 特殊操作
 *   LeftStick + DPad → 方向导航
 *   RightStick       → 摄像机视角（游戏中）
 *   Start            → 暂停菜单
 *   Select           → 快捷菜单/小说列表
 */

using UnityEngine;
using UnityEngine.InputSystem;
using Dawn.Core;

namespace Dawn.InputAdapter
{
    public enum InputDeviceType
    {
        MouseKeyboard,
        Gamepad,
        Touch
    }

    public class InputProvider : MonoBehaviour
    {
        // ================================================================
        // 单例
        // ================================================================
        public static InputProvider Instance { get; private set; }

        // ================================================================
        // 当前输入设备
        // ================================================================
        public InputDeviceType CurrentDevice { get; private set; } = InputDeviceType.MouseKeyboard;

        // ================================================================
        // 按键状态缓存 —— UI 按钮高亮需要知道玩家当前在按什么
        // ================================================================
        public bool IsGamepadConnected => Gamepad.current != null;
        public bool IsMouseActive { get; private set; }
        public bool IsKeyboardActive { get; private set; }
        public bool IsGamepadActive { get; private set; }

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            // 检测鼠标活动 —— 只要鼠标有 delta 就算活跃
            IsMouseActive = (Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0.01f);

            // 检测键盘活动 —— GetKeyDown 太频繁，用 Keyboard.current.keys
            IsKeyboardActive = Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;

            // 检测手柄活动 —— 摇杆、按钮、DPad 任一有输入就算活跃
            IsGamepadActive = IsGamepadConnected && (
                (Gamepad.current.leftStick.ReadValue().sqrMagnitude > 0.01f) ||
                (Gamepad.current.rightStick.ReadValue().sqrMagnitude > 0.01f) ||
                Gamepad.current.buttonSouth.wasPressedThisFrame ||
                Gamepad.current.buttonNorth.wasPressedThisFrame ||
                Gamepad.current.buttonEast.wasPressedThisFrame ||
                Gamepad.current.buttonWest.wasPressedThisFrame ||
                Gamepad.current.dpad.up.wasPressedThisFrame ||
                Gamepad.current.dpad.down.wasPressedThisFrame ||
                Gamepad.current.dpad.left.wasPressedThisFrame ||
                Gamepad.current.dpad.right.wasPressedThisFrame
            );

            // 决定当前设备
            InputDeviceType newDevice;
            if (IsGamepadActive)
                newDevice = InputDeviceType.Gamepad;
            else if (IsMouseActive || IsKeyboardActive)
                newDevice = InputDeviceType.MouseKeyboard;
            else
                return;  // 没有新活动 —— 保持旧的

            if (newDevice != CurrentDevice)
            {
                var old = CurrentDevice;
                CurrentDevice = newDevice;
                OnDeviceChanged(old, newDevice);
            }
        }

        // ================================================================
        // 设备切换回调
        // ================================================================

        private void OnDeviceChanged(InputDeviceType from, InputDeviceType to)
        {
            Debug.Log($"[InputProvider] 输入设备: {from} → {to}");

            // 【2026-12-06】不再直接改 Cursor —— 光标由 CursorManager 统一仲裁。
            // 旧逻辑在 FPS 模式下会因 PlayerController.Instance == null 误判为
            // "非第一人称"而放出鼠标，与 FPS 的锁定争夺，造成鼠标闪现。

            // 广播事件 —— 所有 UI 订阅者会响应（ButtonHighlighter 切换高亮模式等）
            EventBus.Publish(new OnInputDeviceChangedEvent { previous = from, current = to });
        }

        // ================================================================
        // 手柄按钮查询 —— UI 可以用来显示按钮图标
        // ================================================================

        /// <summary>
        /// 手柄确认按钮 —— 对应 A/South
        /// </summary>
        public bool ConfirmPressed()
        {
#if UNITY_INPUT_SYSTEM
            return Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame;
#else
            return Input.GetButtonDown("Submit");
#endif
        }

        /// <summary>
        /// 手柄取消按钮 —— 对应 B/East
        /// </summary>
        public bool CancelPressed()
        {
#if UNITY_INPUT_SYSTEM
            return Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame;
#else
            return Input.GetButtonDown("Cancel");
#endif
        }

        /// <summary>
        /// 手柄 Start 按钮 —— 暂停菜单
        /// </summary>
        public bool StartPressed()
        {
#if UNITY_INPUT_SYSTEM
            return Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }
    }

    // ================================================================
    // Input 模块专用事件
    // ================================================================

    /// <summary>
    /// 输入设备切换事件 —— UI/游戏逻辑监听来切换显示
    /// </summary>
    public class OnInputDeviceChangedEvent
    {
        public InputDeviceType previous;
        public InputDeviceType current;
    }
}
