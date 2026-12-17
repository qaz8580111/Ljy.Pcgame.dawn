/**
 * FpsGameplayMode.cs
 * ------------------------------------------------------
 * FPS 玩法模式 —— 继承 GameplayModeBase，照 AdventureGameplayMode 的注册/进出模式范式
 *
 * 职责边界（与场景层的约定）：
 *   · 模式层只管：输入生命周期 / HUD 面板 / 光标锁定初值 / 对战控制器清理
 *   · 玩家生成权在场景层：FPS 场景生成器（DawnIndustrialSceneBuilder）自己创建玩家并
 *     AddComponent FpsPlayerController —— 与 Adventure 的"场景生成器 CreatePlayer"一致。
 *     模式层不建玩家（避免模式在场景未加载时触碰场景对象）
 *   · FpsInput 通过静态 Shared 传递给玩家：模式先进（GameManager.StartGame 先
 *     OnEnterMode 再走剧情/场景），玩家 Start 时 Shared 必已就绪；
 *     极端时序下玩家会自建兜底实例（见 FpsInput 注释），退出统一由模式层清理
 *
 * 退出清理顺序：先关 HUD（面板栈弹出）→ 输入 Disable+Dispose → Shared 置空 →
 *   销毁场景内 MatchController。基类 CleanupGlobalState 已兜底 timeScale/光标/
 *   Adventure 残留玩家 —— FPS 侧只需清理自己的产物。
 */

using UnityEngine;
using Dawn.Core;    // GameplayModeBase / GameplayModeRegistry（框架层命名空间）
using Dawn.UI;      // UIManager —— OpenModeHud / CloseModeHud

namespace Dawn.Gameplay.FPS
{
    public class FpsGameplayMode : GameplayModeBase
    {
        /// <summary>模式标识 —— 与 manifest.json 的 gameplayMode:"FPS" 对账（注册键不区分大小写）</summary>
        public override string ModeId => "FPS";

        private FpsInput _input;   // 模式拥有的输入实例（进出模式配对创建/销毁）

        // ================================================================
        // 注册 —— 运行时初始化阶段挂进玩法注册表（照 AdventureGameplayMode 手法）
        // ================================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterFpsMode()
        {
            GameplayModeRegistry.Register("FPS", () => new FpsGameplayMode());
        }

        // ================================================================
        // 进入模式 —— 输入/HUD/光标
        // ================================================================

        protected override void OnEnterMode()
        {
            // 1. 输入 —— 创建并绑到共享入口（玩家控制器从这里读）
            _input = new FpsInput();
            FpsInput.BindShared(_input);
            _input.Enable();

            // 2. 光标锁定 —— FPS 的原生形态；真正写 Cursor 由 CursorManager 统一负责，
            //    暂停/技能等可点击 UI 打开时面板会 PushUnlock 临时放行
            CursorManager.SetGameplayLock(true);

            // 3. HUD —— 走基类的 OpenModeHud（HUD 层不触发暂停事件，不弹模态栈）
            OpenModeHud<FpsHudPanel>();
        }

        // ================================================================
        // 退出模式 —— 输入销毁/HUD 关闭/对战控制器清理
        // ================================================================

        protected override void OnExitMode()
        {
            // 1. HUD 先关 —— 面板栈操作要在其他清理前完成
            CloseModeHud<FpsHudPanel>();

            // 【2026-12-06】停掉可能还在播的 10 秒倒计时（中途退出/切故事不残留尾音）
            FpsSfx.StopCountdown();

            // 2. 输入 —— Disable + Dispose（销毁 ScriptableObject 资产），共享入口置空
            if (_input != null)
            {
                _input.Disable();
                _input.Dispose();
                _input = null;
            }
            FpsInput.BindShared(null);

            // 3. 场景内对战控制器 —— 基类 CleanupGlobalState 不认识它（FPS 专属产物），
            //    这里显式销毁；MatchController 挂在场景 root 下，随 root 一起销毁。
            //    注意：GameplayModeBase 是普通 C# 类（非 MonoBehaviour），
            //    Object 静态方法必须用 UnityEngine.Object 全限定，不能像在
            //    MonoBehaviour 里那样简写（否则 CS0103）
            var match = UnityEngine.Object.FindObjectOfType<BiochemicalMatchBase>();
            if (match != null) UnityEngine.Object.Destroy(match.gameObject);

            // 【2026-12-03 修"返回主菜单残留"】FPS 玩家对象 —— 玩家+第一人称相机挂场景 root 下，
            // 基类 CleanupGlobalState 只销毁 Adventure 的 PlayerController.Instance（FpsPlayerController
            // 不是那个类型），不销毁的话相机还在渲染游戏画面 → 主菜单背后"游戏内容还在/镜头转动"
            var fpsPlayer = FpsPlayerController.Instance;
            if (fpsPlayer != null) UnityEngine.Object.Destroy(fpsPlayer.gameObject);

            // 【生化Z 零残留】卡牌/技能面板都是 DontDestroyOnLoad 单例 + 静态 IsOpen ——
            // 开着就切故事时必须强关：否则鬼影面板滞留屏幕，且 IsOpen=true
            // 会让下一个 FPS 故事的玩家 Update 永久跳过（基类只兜底 timeScale/光标，
            // 不认识这两个 BioZ 静态状态）
            BioZCardUI.ForceClose();
            BioZSkillHub.ForceClose();
            BioZLoadoutPanel.ForceClose();
            // 【2026-11 跨回合成长】退出模式清 Carry —— 下次进《曙光》从 Lv1 全新成长
            BioZProgression.ClearPlayerCarry();
            // 跳跃点静态注册表同理清空 —— 下一个故事的构建器 Scan 会重填，
            // 不清就是拿着上一个故事的墙点坐标寻路
            BioZClimbPoints.Clear();
            // 【2026-12-05】僵尸模型池是 DontDestroyOnLoad 常驻 —— 退出模式时一并释放
            ZombieEnemy.ClearBodyPool();

            // 光标解锁交给基类 CleanupGlobalState（CursorManager 统一复位）
            // 回合结果覆盖层 —— 退出模式时清掉，防止返回主菜单后残留"游戏胜利/失败"
            RoundResultOverlay.ForceHideImmediate();
        }
    }
}
