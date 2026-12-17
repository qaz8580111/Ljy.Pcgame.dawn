/**
 * GameConfig.cs
 * ------------------------------------------------------
 * 全局游戏配置 —— ScriptableObject
 *
 * 为什么用 ScriptableObject：
 *   - 配置数据可以在 Inspector 里可视化编辑，不用改代码
 *   - 运行时单实例，内存友好
 *   - 可以做成 Assets/Resources/GameConfig.asset，运行时 Resources.Load 即可拿到
 *
 * 用法：
 *   GameConfig.Instance 访问全局单例（运行时自动从 Resources 加载）
 *   或在 Unity 菜单 Tools/Create Game Config 创建一个资产文件
 */

using System;
using UnityEngine;

namespace Dawn.Core
{
    [CreateAssetMenu(fileName = "GameConfig", menuName = "曙光/Game Config")]
    public class GameConfig : ScriptableObject
    {
        // ============================================================
        // 路径配置 —— 小说数据、场景数据的加载位置
        // ============================================================
        [Header("路径配置")]
        [Tooltip("小说 JSON 数据存放路径（相对于 Resources/ 或 StreamingAssets/）")]
        public string novelsFolder = "Novels";

        [Tooltip("默认入口小说 ID —— 没有选择时加载这一本")]
        public string defaultNovelId = "demo_story";

        // ============================================================
        // 视角默认值
        // ============================================================
        [Header("视角设置")]
        [Tooltip("游戏开始时默认视角")]
        public ViewMode defaultViewMode = ViewMode.FirstPerson;

        [Tooltip("是否允许玩家按 V 键切换第一/第三人称")]
        public bool allowViewSwitch = true;

        // ============================================================
        // 对话/旁白设置
        // ============================================================
        [Header("叙事设置")]
        [Tooltip("对话文字打字速度（字符/秒）")]
        public float dialogueTypingSpeed = 30f;

        [Tooltip("旁白文字打字速度（字符/秒）")]
        public float narrationTypingSpeed = 20f;

        [Tooltip("按交互键自动跳过打字直接显示完整文字")]
        public bool allowSkipTyping = true;

        // ============================================================
        // 交互设置
        // ============================================================
        [Header("交互设置")]
        [Tooltip("玩家可交互的最大距离")]
        public float interactDistance = 3f;

        [Tooltip("交互检测使用的 Layer —— 只有在这个 Layer 上的物体才能被交互")]
        public LayerMask interactLayer = ~0; // 默认所有层

        // ============================================================
        // 运行时单例获取
        // ============================================================
        private static GameConfig _instance;

        /// <summary>
        /// 全局单例 —— 优先从 Resources/GameConfig 加载
        /// </summary>
        public static GameConfig Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<GameConfig>("GameConfig");
                    if (_instance == null)
                    {
                        // 如果 Resources 里没有，创建一个运行时默认实例
                        // 这样即使没配资产文件也能跑起来（方便白模验证）
                        _instance = CreateInstance<GameConfig>();
                        // 降级到运行时默认配置是正常 fallback，用 Log 而非 LogWarning
                        // 避免每次进场景都刷屏（NarrationOverlay.Start 会触发）
                        Debug.Log("[GameConfig] Resources/GameConfig 不存在 —— 使用运行时默认配置（正常 fallback）");
                    }
                }
                return _instance;
            }
        }
    }
}
