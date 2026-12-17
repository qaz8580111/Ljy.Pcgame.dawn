/**
 * GameplayModeBase.cs
 * ------------------------------------------------------
 * 玩法模式抽象基类 —— 所有玩法类型的公共生命周期与工具集
 *
 * 为什么要这一层（三层结构）：
 *   IGameplayMode          —— 契约层：最小接口（ModeId/OnEnter/OnExit）
 *   GameplayModeBase       —— 公共层：所有玩法都要做但不想重复写的事
 *   XxxGameplayMode        —— 具体层：Adventure/FPS/Action/... 各自的玩法逻辑
 *
 * 基类沉淀的公共职责：
 *   1. 故事上下文 —— CurrentStoryId（同一玩法服务多个故事时，模式内部随时可查）
 *   2. 全局状态复位/清理 —— timeScale、光标、残留玩家（换故事零残留的兜底防线）
 *   3. 输入辅助 —— 按模式启用/禁用 InputActionMap（一套资产多个 Map 的标准切换法）
 *   4. HUD 辅助 —— 模式专属 HUD 面板的开/关（走 UIManager 面板栈，层级用 HUD 层）
 *
 * 扩展新玩法类型的固定套路：
 *   class FpsGameplayMode : GameplayModeBase
 *   {
 *       public override string ModeId => "FPS";
 *       protected override void OnEnterMode() { ...启用 FpsMap、打开准星 HUD... }
 *       protected override void OnExitMode()  { ...关闭准星 HUD... }
 *       [RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]
 *       static void Register() => GameplayModeRegistry.Register("FPS", () => new FpsGameplayMode());
 *   }
 */

using UnityEngine;
using UnityEngine.InputSystem;
using Dawn.Player;
using Dawn.UI;

namespace Dawn.Core
{
    public abstract class GameplayModeBase : IGameplayMode
    {
        // ================================================================
        // 契约实现 —— 模板方法模式：公共流程固定，细节留给子类
        // ================================================================

        public abstract string ModeId { get; }

        /// <summary>
        /// 当前正在服务的故事 ID —— OnEnter 时由框架写入，OnExit 后清空。
        /// 同一玩法模式可能先后/分别服务多个故事（同类型多故事共用），
        /// 模式内部逻辑（如加载该故事的专属配置）用它区分上下文
        /// </summary>
        protected string CurrentStoryId { get; private set; }

        /// <summary>
        /// 进入玩法 —— 固定流程：记录故事上下文 → 复位全局状态 → 子类初始化
        /// 注意调用顺序：先 ResetGlobalState 再 OnEnterMode，
        /// 子类初始化（如锁光标做 FPS 视角）可以覆盖复位的结果
        /// </summary>
        public void OnEnter(string storyId)
        {
            CurrentStoryId = storyId;
            ResetGlobalState();
            OnEnterMode();
            Debug.Log($"[{ModeId}Mode] 进入（故事: {storyId}）");
        }

        /// <summary>
        /// 退出玩法 —— 固定流程：子类清理 → 全局兜底清理 → 清空上下文。
        /// 顺序保证：即使子类 OnExitMode 漏掉某些清理，基类也会兜底复位
        /// </summary>
        public void OnExit()
        {
            OnExitMode();
            CleanupGlobalState();
            CurrentStoryId = null;
            Debug.Log($"[{ModeId}Mode] 已退出");
        }

        // ================================================================
        // 子类重写点 —— 玩法各自的初始化/清理
        // ================================================================

        /// <summary>玩法初始化 —— 启用输入方案、打开专属 HUD、生成模式专属对象等</summary>
        protected virtual void OnEnterMode() { }

        /// <summary>玩法清理 —— 关闭专属 HUD、禁用输入方案、销毁模式专属对象等</summary>
        protected virtual void OnExitMode() { }

        // ================================================================
        // 全局状态 —— 复位/兜底清理（子类一般不需要重写）
        // ================================================================

        /// <summary>进入模式前的全局状态复位 —— 上一局残留的暂停状态不能带进来</summary>
        protected virtual void ResetGlobalState()
        {
            // 文档弹窗/暂停面板留下的 timeScale=0 会让新故事直接冻结
            Time.timeScale = 1f;

            // 上一局若异常退出，可能残留"UI 解锁申请"—— 进新玩法前清空，
            // 否则 CursorManager 会以为还有可点击面板打开，游玩时鼠标一直可见
            CursorManager.ReleaseAllUnlockRequests();
        }

        /// <summary>
        /// 退出模式后的全局兜底清理 —— "换故事出现鬼影"的唯一防线。
        /// 与 AdventureGameplayMode 旧版 OnExit 的三件事一致：
        /// timeScale / 光标 / 残留玩家。子类 OnExitMode 只做模式私有的清理
        /// </summary>
        protected virtual void CleanupGlobalState()
        {
            // 1. 时间流复位
            Time.timeScale = 1f;

            // 2. 光标复位 —— 交给全局仲裁器：退出游玩 = 不再请求锁定
            CursorManager.SetGameplayLock(false);
            CursorManager.ReleaseAllUnlockRequests();

            // 3. 残留玩家兜底 —— 正常流程场景重建时旧玩家已随场景销毁，
            //    但"故事 A 直接切故事 B"可能跳过重建，旧玩家会站在新场景里抢相机
            if (PlayerController.Instance != null)
            {
                Object.Destroy(PlayerController.Instance.gameObject);
                Debug.Log($"[{ModeId}Mode] 已销毁残留玩家对象");
            }
        }

        // ================================================================
        // 输入辅助 —— 一套 InputActionAsset 多个 ActionMap 的标准切换
        // ================================================================

        /// <summary>
        /// 启用指定 ActionMap 并禁用同资产其余 Map —— 模式切换输入方案的标准做法。
        /// 用法：EnterGameplayMode 里 EnableActionMaps(asset, "FpsMap")。
        /// 约定：框架级通用动作（如 UI 导航）不放这些 Map 里，避免被误禁
        /// </summary>
        protected static void EnableActionMaps(InputActionAsset asset, params string[] mapNames)
        {
            if (asset == null) { Debug.LogWarning("[GameplayModeBase] 输入资产为空，ActionMap 切换跳过"); return; }

            foreach (var map in asset.actionMaps)
            {
                bool shouldEnable = System.Array.IndexOf(mapNames, map.name) >= 0;
                if (shouldEnable && !map.enabled) map.Enable();
                else if (!shouldEnable && map.enabled) map.Disable();
            }
        }

        /// <summary>禁用指定 ActionMap —— 模式退出时调用（配对 EnableActionMaps 使用）</summary>
        protected static void DisableActionMaps(InputActionAsset asset, params string[] mapNames)
        {
            if (asset == null) return;

            foreach (var name in mapNames)
            {
                var map = asset.FindActionMap(name);
                if (map != null && map.enabled) map.Disable();
            }
        }

        // ================================================================
        // HUD 辅助 —— 模式专属面板走 UIManager 面板栈（不绕过框架自搞一套）
        // ================================================================

        /// <summary>
        /// 打开模式专属 HUD 面板（准星/弹药/血条等）。
        /// 面板 layer 建议用 PanelLayer.HUD —— 不遮挡弹窗层（暂停/文档弹窗必须盖住 HUD）
        /// </summary>
        protected void OpenModeHud<T>() where T : UIPanel
        {
            if (UIManager.Instance == null)
            {
                Debug.LogWarning($"[{ModeId}Mode] UIManager 不存在，HUD '{typeof(T).Name}' 无法打开");
                return;
            }
            UIManager.Instance.OpenPanel<T>();
        }

        /// <summary>
        /// 关闭模式专属 HUD 面板 —— 按 ClosePanel() 关栈顶会关错（玩家可能先开了暂停菜单），
        /// 所以直接 Hide 指定面板：不破坏面板栈，只是让 HUD 消失
        /// </summary>
        protected void CloseModeHud<T>() where T : UIPanel
        {
            if (UIManager.Instance == null) return;

            var panel = UIManager.Instance.GetPanel<T>();
            if (panel != null && panel.IsOpen) panel.Hide();
        }
    }
}
