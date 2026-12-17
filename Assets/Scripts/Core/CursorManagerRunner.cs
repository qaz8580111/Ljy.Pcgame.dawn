/**
 * CursorManagerRunner.cs
 * ------------------------------------------------------
 * CursorManager 的每帧校正驱动器。
 *
 * 独立成文件（与类名一致）—— 避免 Unity 对 MonoBehaviour 文件名匹配的限制，
 * 同时保证不依赖任何场景对象（RuntimeInitializeOnLoadMethod 自举 + DontDestroyOnLoad）。
 */

using UnityEngine;

namespace Dawn.Core
{
    public sealed class CursorManagerRunner : MonoBehaviour
    {
        private void LateUpdate()
        {
            CursorManager.Tick();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            // 切回游戏窗口后立即重锁，不等下一帧 —— 消除"回来还看得见鼠标"的观感
            if (hasFocus) CursorManager.ApplyNow();
        }
    }
}
