/**
 * GameState.cs
 * ------------------------------------------------------
 * 游戏运行状态枚举
 *
 * 状态机驱动设计：
 *   游戏流程 = 一系列状态的有序切换。
 *   每个状态下某些输入被禁用/启用，UI 显示不同内容。
 *
 * 状态流转（简化版）：
 *   Menu → Loading → Playing → Dialogue → Playing → ActComplete → ... → Ending → Menu
 *                        ↑                   |
 *                        └────── Pause ←─────┘
 */

using System;

namespace Dawn.Core
{
    public enum GameState
    {
        /// <summary>主菜单/还没开始游戏</summary>
        Menu,

        /// <summary>加载中（场景加载、资源加载）</summary>
        Loading,

        /// <summary>正常游玩 —— 玩家可以自由移动和交互</summary>
        Playing,

        /// <summary>对话中 —— 玩家被锁定，只能推进对话</summary>
        Dialogue,

        /// <summary>旁白/过场中 —— 相机可能在轨道上自动播放</summary>
        Narration,

        /// <summary>幕间过渡 —— 一幕结束，下一幕即将开始</summary>
        ActTransition,

        /// <summary>暂停</summary>
        Paused,

        /// <summary>结局 —— 游戏结束</summary>
        Ending
    }

    /// <summary>
    /// 场景主题枚举 —— 对应你提到的四大类
    /// </summary>
    public enum SceneTheme
    {
        /// <summary>逃生向：恐怖、解密</summary>
        Survival,

        /// <summary>叙事向：青春、温情</summary>
        Narrative,

        /// <summary>动作向：武侠、警匪</summary>
        Action,

        /// <summary>玄幻向：修真、科幻</summary>
        Fantasy
    }

    /// <summary>
    /// 视角模式
    /// </summary>
    public enum ViewMode
    {
        FirstPerson,    // 第一人称
        ThirdPerson     // 第三人称
    }
}
