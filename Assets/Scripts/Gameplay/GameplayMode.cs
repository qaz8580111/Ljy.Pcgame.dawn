/**
 * GameplayMode.cs
 * ------------------------------------------------------
 * 玩法模式契约层 —— "选集式游戏"的架构核心
 *
 * 设计思路：
 *   本项目以故事为驱动，每个故事可以有完全不同的玩法类型
 *   （解谜推理 / FPS 射击 / 动作 等），但共用同一套剧情系统
 *   （节点流转 / Flag / 证物 / 结局分支）。
 *
 *   当前由 GameManager 直接创建 FPS 玩法；注册表用于编辑器诊断。
 *   玩法模块负责输入方案、专属 HUD 和进出场清理。
 */

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Core
{
    // ================================================================
    // 玩法模式接口 —— 所有玩法类型的统一契约
    // ================================================================

    public interface IGameplayMode
    {
        /// <summary>玩法唯一标识（= manifest.json 里 gameplayMode 字段的值），如 "Adventure" / "FPS"</summary>
        string ModeId { get; }

        /// <summary>
        /// 进入玩法 —— 故事开始时由 GameManager 调用
        /// 实现方在此做本模式的准备工作：启用自己的 InputActionMap、
        /// 显示专属 HUD 面板、重置模式内部状态等
        /// </summary>
        /// <param name="storyId">正在开始的故事 ID（同一玩法可能服务多个故事）</param>
        void OnEnter(string storyId);

        /// <summary>
        /// 退出玩法 —— 切换到另一个故事/另一种玩法前由 GameManager 调用
        /// 必须做到"零残留"：禁用自己的输入、销毁专属 HUD 与残留玩家对象、
        /// 恢复 timeScale 和光标等全局状态。残留是"换故事出现鬼影 Bug"的根源。
        /// </summary>
        void OnExit();
    }

    // ================================================================
    // 玩法注册表 —— 与 SceneManager 的程序化场景注册表同构
    // ================================================================

    public static class GameplayModeRegistry
    {
        /// <summary>默认玩法 ID —— 清单未声明 gameplayMode 字段时使用（兼容旧 manifest）</summary>
        public const string DefaultModeId = "Adventure";

        // ModeId → 玩法工厂。存工厂而不是实例：
        // 每次开始故事都拿一个全新的模式对象，避免上一局的内部状态泄漏进下一局
        private static readonly Dictionary<string, Func<IGameplayMode>> _factories =
            new Dictionary<string, Func<IGameplayMode>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 注册玩法工厂 —— 由各玩法模块用 [RuntimeInitializeOnLoadMethod] 自调用
        /// 重复注册同一 ModeId 时后者覆盖前者并警告（开发期热重载场景下可恢复）
        /// </summary>
        public static void Register(string modeId, Func<IGameplayMode> factory)
        {
            if (string.IsNullOrEmpty(modeId) || factory == null)
            {
                Debug.LogError("[GameplayModeRegistry] 注册失败：modeId 或 factory 为空");
                return;
            }

            if (_factories.ContainsKey(modeId))
                Debug.LogWarning($"[GameplayModeRegistry] 玩法 '{modeId}' 重复注册 —— 用新工厂覆盖");

            _factories[modeId] = factory;
            Debug.Log($"[GameplayModeRegistry] 玩法模式已注册: {modeId}");
        }

        /// <summary>
        /// 规范化玩法 ID —— null/空白回退为默认冒险模式
        /// （旧版 manifest.json 没有 gameplayMode 字段，JsonUtility 解析后为 null）
        /// </summary>
        public static string Normalize(string modeId)
        {
            return string.IsNullOrWhiteSpace(modeId) ? DefaultModeId : modeId.Trim();
        }

        /// <summary>
        /// 某玩法是否已注册 —— StoryPackageCatalog 校验故事可用性用：
        /// 未注册 = 该玩法代码缺失/损坏 = 只标记对应故事不可用（失败隔离）
        /// </summary>
        public static bool Has(string modeId)
        {
            return _factories.ContainsKey(Normalize(modeId));
        }

        /// <summary>
        /// 创建玩法实例 —— 找不到对应注册时返回 null（调用方决定回退策略）
        /// </summary>
        public static IGameplayMode Create(string modeId)
        {
            string id = Normalize(modeId);

            if (!_factories.TryGetValue(id, out var factory))
            {
                Debug.LogError($"[GameplayModeRegistry] 玩法模式 '{id}' 未注册 —— 检查对应玩法模块是否存在且已自注册");
                return null;
            }

            var mode = factory();
            if (mode == null)
            {
                Debug.LogError($"[GameplayModeRegistry] 玩法模式 '{id}' 的工厂返回 null");
                return null;
            }

            Debug.Log($"[GameplayModeRegistry] 创建玩法模式实例: {id}");
            return mode;
        }

        /// <summary>已注册的玩法 ID 列表 —— 编辑器诊断工具用</summary>
        public static List<string> GetRegisteredModeIds()
        {
            return new List<string>(_factories.Keys);
        }
    }
}
