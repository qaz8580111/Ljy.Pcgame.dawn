/**
 * StoryFlags.cs
 * ------------------------------------------------------
 * 剧情标志系统 —— 记录玩家的探索进度（收集了什么证物、触发了什么事件）
 *
 * 设计意图：
 *   - 自由探索解谜的核心状态存储：证物拾取、关键事件发生都写成 flag
 *   - 任何系统都可以查询 flag 决定行为（如 Choice 选项按 requireFlags 显隐）
 *   - SetFlag 时广播 OnFlagSetEvent —— UI/场景可即时响应（如灯光变化）
 *   - 随故事载入重置 —— 不同故事之间互不污染（StoryPackage 隔离规范）
 *
 * 使用方：
 *   EvidencePickup（拾取证物时写 flag）
 *   StoryManager（requireFlags 条件节点/选项解析）
 *   JournalPanel（进度展示，走 OnEvidenceCollectedEvent，不直接查这里）
 */

using System;
using System.Collections.Generic;
using UnityEngine;
using Dawn.Core;

namespace Dawn.Story
{
    public class StoryFlags
    {
        // ================================================================
        // 运行时状态
        // ================================================================

        /// <summary>已设置的 flag 集合 —— HashSet 保证去重，幂等 Set</summary>
        private readonly HashSet<string> _flags = new HashSet<string>();

        /// <summary>当前实例（游戏内单例 —— 由 StoryManager 创建并持有引用）</summary>
        public static StoryFlags Instance { get; private set; }

        // ================================================================
        // 生命周期
        // ================================================================

        public StoryFlags()
        {
            Instance = this;
        }

        /// <summary>
        /// 重置全部 flag —— 载入新故事时调用，防止上个故事的进度泄漏
        /// </summary>
        public void ResetAll()
        {
            _flags.Clear();
            Debug.Log("[StoryFlags] 全部 flag 已重置");
        }

        // ================================================================
        // 核心操作
        // ================================================================

        /// <summary>
        /// 设置 flag —— 幂等：重复设置同一个 flag 不重复广播
        /// </summary>
        public void SetFlag(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (!_flags.Add(id))
            {
                // 已存在 —— 不重复广播，保持事件语义"flag 首次成立"
                return;
            }

            Debug.Log($"[StoryFlags] + {id}");
            EventBus.Publish(new OnFlagSetEvent { flagId = id });
        }

        /// <summary>
        /// 查询 flag 是否已设置
        /// </summary>
        public bool Has(string id)
        {
            return !string.IsNullOrEmpty(id) && _flags.Contains(id);
        }

        /// <summary>
        /// 批量查询 —— requireFlags 语义：列表内全部满足才返回 true
        /// 空列表视为无条件（返回 true），与"没有限制"的自然语义一致
        /// </summary>
        public bool HasAll(List<string> ids)
        {
            if (ids == null || ids.Count == 0) return true;
            foreach (var id in ids)
            {
                if (!_flags.Contains(id)) return false;
            }
            return true;
        }

        /// <summary>
        /// 已设置的 flag 数量 —— JournalPanel 进度展示用
        /// </summary>
        public int Count => _flags.Count;
    }
}
