/**
 * CursorManager.cs
 * ------------------------------------------------------
 * 【2026-12-06 用户需求】全局光标仲裁器 —— 全项目唯一写 Cursor 的地方
 *
 * 要解决的问题：
 *   1. 编辑器 Play 模式下点击 Inspector/Console、Alt-Tab、按 Esc 时，Unity 会自动
 *      解锁并显示系统光标；本项目此前没有任何"失焦回来重新锁定"的逻辑，导致光标
 *      残留。此处在 OnApplicationFocus(true) 时重新施加期望状态。
 *   2. 光标写入点散落在 8 个文件里（FPS 玩家守护 / 暂停菜单 / 文档弹窗 / 技能面板 /
 *      输入设备切换…），谁最后写谁生效，互相打架会出现"游戏里突然冒出鼠标"。
 *
 * 仲裁规则（唯一真相）：
 *   期望锁定 = 正在游玩（GameplayLockRequested）
 *              且 没有任何可点击 UI 在申请解锁（_unlockHolders 为空）
 *   每帧 LateUpdate 校正一次，任何一方的请求都只是"投票"，不直接碰 Cursor。
 *
 * 编辑器特例：
 *   Game 视图未聚焦时 Unity/Windows 本身就显示鼠标，游戏代码无法抢回（官方行为），
 *   因此此时不做校正；重新点回 Game 视图后下一帧自动恢复锁定。
 */

using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Core
{
    public static class CursorManager
    {
        private static readonly HashSet<object> _unlockHolders = new HashSet<object>();

        private static bool _gameplayLockRequested;   // 玩法层请求"游玩期间锁定隐藏"
        private static CursorManagerRunner _runner;   // 场景无关的校正驱动器
        private static bool _hasApplied;
        private static CursorLockMode _lastLockState;
        private static bool _lastVisible;

        /// <summary>玩法层是否在请求锁定（FPS/冒险进入模式时为 true）</summary>
        public static bool GameplayLockRequested => _gameplayLockRequested;

        /// <summary>当前有多少个 UI 在申请解锁（调试用）</summary>
        public static int UnlockHolderCount => _unlockHolders.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            // 关闭 Domain Reload 时静态字段会跨 Play 保留 —— 用引用判空（Unity 已销毁对象 == null）
            if (_runner != null) return;
            _hasApplied = false;
            _gameplayLockRequested = false;   // 新会话从"非游玩态"开始，进玩法后会重新请求
            _unlockHolders.Clear();
            var go = new GameObject("[CursorManager]");
            _runner = go.AddComponent<CursorManagerRunner>();
            UnityEngine.Object.DontDestroyOnLoad(go);
        }

        // ================================================================
        // 请求接口 —— 调用方只表达意图，不直接写 Cursor
        // ================================================================

        /// <summary>玩法层请求锁定/释放（FPS/冒险进入、退出模式时调用）</summary>
        public static void SetGameplayLock(bool wantLock)
        {
            _gameplayLockRequested = wantLock;
            ApplyNow();
        }

        /// <summary>可点击 UI 打开 → 申请临时解锁。owner 传 this，便于幂等与自动清理</summary>
        public static void PushUnlock(object owner)
        {
            if (owner == null) return;
            _unlockHolders.Add(owner);
            ApplyNow();
        }

        /// <summary>可点击 UI 关闭 → 归还解锁申请</summary>
        public static void PopUnlock(object owner)
        {
            if (owner == null) return;
            _unlockHolders.Remove(owner);
            ApplyNow();
        }

        /// <summary>退出玩法/强制清场 —— 防止面板异常销毁导致解锁申请泄漏</summary>
        public static void ReleaseAllUnlockRequests()
        {
            _unlockHolders.Clear();
            ApplyNow();
        }

        /// <summary>回到主菜单 —— 既非游玩态，也不保留任何面板占用</summary>
        public static void ResetToMenu()
        {
            _gameplayLockRequested = false;
            _unlockHolders.Clear();
            ApplyNow();
        }

        // ================================================================
        // 每帧校正 + 失焦重锁
        // ================================================================

        internal static void Tick()
        {
            PruneDeadHolders();
            ApplyNow();
        }

        /// <summary>把期望状态落到 Cursor 上（幂等）</summary>
        public static void ApplyNow()
        {
            if (!CanControlCursor()) return;

            bool wantLocked = _gameplayLockRequested && _unlockHolders.Count == 0;
            CursorLockMode wantState = wantLocked ? CursorLockMode.Locked : CursorLockMode.None;
            bool wantVisible = !wantLocked;

            // 状态没变（且外部没有篡改）就不重复写 —— 避免和系统/编辑器无谓对抗
            if (_hasApplied
                && _lastLockState == wantState
                && _lastVisible == wantVisible
                && Cursor.lockState == wantState
                && Cursor.visible == wantVisible)
            {
                return;
            }

            Cursor.lockState = wantState;
            Cursor.visible = wantVisible;
            _lastLockState = wantState;
            _lastVisible = wantVisible;
            _hasApplied = true;
        }

        /// <summary>被销毁的 UI 不再占用解锁申请（场景切换时兜底）</summary>
        private static void PruneDeadHolders()
        {
            if (_unlockHolders.Count == 0) return;
            _unlockHolders.RemoveWhere(IsDeadOwner);
        }

        private static bool IsDeadOwner(object owner)
        {
            if (owner == null) return true;
            // Unity 对象被 Destroy 后 C# 引用仍非 null，必须比较重载后的 ==
            if (owner is UnityEngine.Object unityObj) return unityObj == null;
            return false;
        }

        private static bool CanControlCursor()
        {
#if UNITY_EDITOR
            // 编辑器里只有 Game 视图聚焦时 Cursor.lockState 才生效；
            // 失焦（点 Inspector / Alt-Tab）由编辑器接管，代码不做无谓争夺。
            var focused = UnityEditor.EditorWindow.focusedWindow;
            return focused != null && focused.GetType().Name == "GameView";
#else
            return Application.isFocused;
#endif
        }
    }
}
