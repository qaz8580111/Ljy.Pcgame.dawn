/**
 * StoryPackageCatalog.cs
 * ------------------------------------------------------
 * 故事包目录 —— 故事清单（manifest）的加载与校验
 *
 * 对应架构文档：Docs/通用/故事包架构规范.md
 *
 * 设计原则（来自架构规范）：
 *   1. 单一数据源 —— Assets/Resources/Stories/manifest.json 注册所有故事
 *   2. 失败隔离 —— 清单里任何一条故事损坏/缺失，只影响它自己：
 *      GetAvailableStories() 会把它标记为不可用，其他故事照常
 *   3. 按需加载 —— 剧情内容只在故事被选中时才加载
 *
 * manifest.json 格式：
 *   {
 *     "stories": [
 *       { "storyId": "night_shift", "displayName": "夜班", "description": "...",
 *         "jsonPath": "Stories/NightShift/story", "entryScene": "NightShift_Bedroom",
 *         "gameplayMode": "Adventure" }
 *     ]
 *   }
 *   jsonPath = Resources 相对路径（不带扩展名）
 *   gameplayMode = 玩法模式 ID（缺省 "Adventure"），必须在 GameplayModeRegistry 注册
 */

using System;
using System.Collections.Generic;
using UnityEngine;
using Dawn.Core;
using Dawn.Story;

namespace Dawn.Story
{
    // ================================================================
    // 清单数据结构 —— 对应 manifest.json
    // ================================================================

    /// <summary>
    /// 清单里的单条故事注册记录
    /// </summary>
    [Serializable]
    public class StoryManifestEntry
    {
        /// <summary>故事唯一 ID（= Resources/Stories/ 下的文件夹名），StartGame 用它</summary>
        public string storyId;

        /// <summary>主菜单显示名，如 "夜班"</summary>
        public string displayName;

        /// <summary>一句话简介（主菜单故事卡片上显示）</summary>
        public string description;

        /// <summary>剧情 JSON 的 Resources 相对路径（不带 .json 扩展名）</summary>
        public string jsonPath;

        /// <summary>入口场景名 —— 留空表示用基础白模场景，可以是故事特定程序化场景名</summary>
        public string entryScene;

        /// <summary>
        /// 玩法模式 ID（GameplayModeRegistry 里注册的名字），如 "Adventure" / "FPS"
        /// 留空/缺省 = "Adventure"（兼容旧版 manifest —— JsonUtility 解析缺失字段为 null）
        /// 校验规则：Registry 里没注册的玩法 = 对应故事标记不可用（失败隔离）
        /// </summary>
        public string gameplayMode;
    }

    /// <summary>manifest.json 顶层结构</summary>
    [Serializable]
    public class StoryManifest
    {
        public List<StoryManifestEntry> stories = new List<StoryManifestEntry>();
    }

    // ================================================================
    // 运行时故事条目 —— 带可用性校验结果
    // ================================================================

    /// <summary>
    /// 运行时故事信息 —— 清单条目 + 可用性校验
    /// 主菜单根据 isAvailable 决定按钮可用还是置灰
    /// </summary>
    public class StoryInfo
    {
        public StoryManifestEntry entry;
        public bool isAvailable;       // JSON 可解析 = 可用
        public string unavailableReason; // 不可用原因（UI 提示/日志用）
    }

    // ================================================================
    // 静态目录服务
    // ================================================================

    public static class StoryPackageCatalog
    {
        private const string ManifestPath = "Stories/manifest";  // Resources 路径（无扩展名）

        private static StoryManifest _manifest;
        private static bool _manifestLoaded;

        /// <summary>
        /// 加载并缓存故事清单
        /// manifest 缺失返回 null —— 调用方回退到旧版 Resources/Novels 扫描
        /// </summary>
        public static StoryManifest LoadManifest()
        {
            if (_manifestLoaded) return _manifest;
            _manifestLoaded = true;

            var asset = Resources.Load<TextAsset>(ManifestPath);
            if (asset == null)
            {
                Debug.LogWarning($"[StoryPackageCatalog] 找不到 {ManifestPath}.json —— 故事清单为空，回退旧版加载");
                return null;
            }

            try
            {
                _manifest = JsonUtility.FromJson<StoryManifest>(asset.text);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[StoryPackageCatalog] manifest.json 解析失败: {ex.Message} —— 故事清单为空");
                _manifest = null;
            }

            if (_manifest != null)
                Debug.Log($"[StoryPackageCatalog] 故事清单加载成功，共 {_manifest.stories.Count} 个故事");

            return _manifest;
        }

        /// <summary>
        /// 获取所有已注册故事的可用性列表 —— 主菜单故事列表用
        /// 失败隔离：单条损坏 → 该条 isAvailable=false，不影响其他条目
        /// </summary>
        public static List<StoryInfo> GetAvailableStories()
        {
            var result = new List<StoryInfo>();
            var manifest = LoadManifest();
            if (manifest == null) return result;

            foreach (var entry in manifest.stories)
            {
                var info = new StoryInfo { entry = entry };

                // 校验 1：storyId 非空
                if (string.IsNullOrEmpty(entry.storyId))
                {
                    info.isAvailable = false;
                    info.unavailableReason = "storyId 为空";
                    result.Add(info);
                    continue;
                }

                // 校验 2：剧情 JSON 存在且可解析
                try
                {
                    var novel = LoadNovelByPath(entry.jsonPath);
                    if (novel == null)
                    {
                        info.isAvailable = false;
                        info.unavailableReason = $"剧情文件缺失: {entry.jsonPath}";
                    }
                    else if (novel.acts == null || novel.acts.Count == 0)
                    {
                        info.isAvailable = false;
                        info.unavailableReason = "剧情没有任何幕";
                    }
                    else
                    {
                        // 校验 3：玩法模式必须已注册 —— 该故事声明的 gameplayMode
                        // 在 GameplayModeRegistry 里找不到 = 玩法代码缺失/损坏，
                        // 只废掉这个故事（失败隔离），其他故事照常
                        string modeId = GameplayModeRegistry.Normalize(entry.gameplayMode);
                        if (GameplayModeRegistry.Has(modeId))
                        {
                            info.isAvailable = true;
                        }
                        else
                        {
                            info.isAvailable = false;
                            info.unavailableReason = $"玩法模式 '{modeId}' 未注册（检查对应玩法模块是否已自注册）";
                        }
                    }
                }
                catch (Exception ex)
                {
                    // 损坏的 JSON —— 只影响这个故事
                    info.isAvailable = false;
                    info.unavailableReason = $"剧情解析失败: {ex.Message}";
                }

                if (!info.isAvailable)
                    Debug.LogWarning($"[StoryPackageCatalog] 故事 '{entry.storyId}' 不可用: {info.unavailableReason}");

                result.Add(info);
            }

            return result;
        }

        /// <summary>
        /// 按 storyId 查找清单条目
        /// </summary>
        public static StoryManifestEntry FindEntry(string storyId)
        {
            var manifest = LoadManifest();
            if (manifest == null || string.IsNullOrEmpty(storyId)) return null;

            foreach (var entry in manifest.stories)
            {
                if (entry.storyId == storyId) return entry;
            }
            return null;
        }

        /// <summary>
        /// 按 storyId 加载小说数据 —— GameManager.StartGame 用
        /// 找不到/解析失败返回 null（调用方决定回退策略）
        /// </summary>
        public static NovelData LoadNovel(string storyId)
        {
            var entry = FindEntry(storyId);
            if (entry == null) return null;
            return LoadNovelByPath(entry.jsonPath);
        }

        /// <summary>
        /// 按 Resources 路径加载剧情 JSON —— 目录内部用
        /// </summary>
        private static NovelData LoadNovelByPath(string jsonPath)
        {
            if (string.IsNullOrEmpty(jsonPath)) return null;

            var asset = Resources.Load<TextAsset>(jsonPath);
            if (asset == null)
            {
                Debug.LogError($"[StoryPackageCatalog] Resources.Load 找不到剧情文件 '{jsonPath}' —— 检查文件是否在 Assets/Resources/ 下且已导入");
                return null;
            }

            try
            {
                var novel = JsonUtility.FromJson<NovelData>(asset.text);
                if (novel != null)
                {
                    Debug.Log($"[StoryPackageCatalog] 解析 '{jsonPath}' 成功: {novel.title}，{novel.acts?.Count ?? 0} 幕，{novel.evidences?.Count ?? 0} 证物");
                }
                return novel;
            }
            catch (Exception ex)
            {
                // JsonUtility 抛异常 —— 完整输出异常（含堆栈）方便定位具体字段问题
                Debug.LogError($"[StoryPackageCatalog] JsonUtility 解析 '{jsonPath}' 抛异常:\n{ex}");
                throw;
            }
        }
    }
}
