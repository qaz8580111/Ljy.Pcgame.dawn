/**
 * IInteractable.cs
 * ------------------------------------------------------
 * 可交互接口 —— 所有能和玩家交互的对象（NPC/道具/机关）都实现这个
 *
 * 设计意图：
 *   PlayerInteractor 只认这个接口，不管背后是 NPC 还是道具。
 *   以后加新的可交互类型（比如电梯、电脑终端）只要实现这个接口即可。
 *
 * 配套组件：PlayerInteractor（挂在玩家身上）负责检测和触发。
 */

using System;
using UnityEngine;

namespace Dawn.Player
{
    /// <summary>
    /// 可交互接口 —— 场景中所有可被玩家交互的对象实现它
    /// </summary>
    public interface IInteractable
    {
        /// <summary>
        /// 交互名称 —— 显示在 UI 提示里（如 "对话" / "拾取" / "使用"）
        /// </summary>
        string GetInteractPrompt();

        /// <summary>
        /// 是否能被交互 —— 用于状态锁定（比如门需要先找到钥匙才能开）
        /// </summary>
        bool CanInteract();

        /// <summary>
        /// 执行交互 —— 玩家按下 E 时调用
        /// </summary>
        void Interact(GameObject player);
    }
}
