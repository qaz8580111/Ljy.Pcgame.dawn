/**
 * StoryData.cs
 * ------------------------------------------------------
 * 小说/分幕/对话 的数据结构定义
 *
 * 设计思路：
 *   所有剧情数据 = 纯数据（POCO，无 MonoBehaviour 依赖），
 *   用 JSON 序列化存储在 Assets/Data/Novels/ 下。
 *   好处：
 *     1. 策划可以直接编辑 JSON 或用工具生成，不用打开 Unity
 *     2. 跨语言兼容（Lua/Python 脚本也能生成）
 *     3. 天然支持热更 —— 替换 JSON 文件即可更新剧情
 *
 * 数据层级：
 *   NovelData（一本小说）
 *     └── ActData[]（多幕）
 *           └── ActNode[]（幕内的节点序列：对话/旁白/触发器/过场）
 */

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Story
{
    // ================================================================
    // 小说顶层数据 —— 一本小说 = 一个场景主题 + 多幕剧情
    // ================================================================

    /// <summary>
    /// 小说数据 —— 对应 Assets/Data/Novels/xxx.json
    /// </summary>
    [Serializable]
    public class NovelData
    {
        public string id;                 // 唯一 ID，如 "demo_story"
        public string title;              // 小说标题
        public string author;             // 作者
        public string description;        // 简介

        /// <summary>
        /// 场景主题 —— 决定加载哪个场景配置包
        /// 对应 Core.SceneTheme 枚举值（int）
        /// </summary>
        public int theme;

        /// <summary>
        /// 该小说包含的所有幕 —— 按顺序排列
        /// </summary>
        public List<ActData> acts = new List<ActData>();

        /// <summary>
        /// 证物定义 —— 自由探索解谜：场景构建器按 id 生成可收集拾取物，
        /// 标题/正文集中在 JSON（内容与场景分离，StoryPackage 规范）
        /// </summary>
        public List<EvidenceData> evidences = new List<EvidenceData>();
    }

    // ================================================================
    // 分幕数据 —— 一幕 = 一个剧情单元，一般对应一个场景段
    // ================================================================

    /// <summary>
    /// 分幕数据 —— 对应 "第一幕/第二幕"
    /// </summary>
    [Serializable]
    public class ActData
    {
        public string id;                 // 幕唯一标识，如 "act_01_awakening"
        public string title;              // 幕标题（显示在过场文字里）

        /// <summary>
        /// 本幕是否需要切换场景 —— 空字符串表示沿用上一个场景
        /// </summary>
        public string targetSceneName;

        /// <summary>
        /// 本幕的剧情节点序列 —— 按顺序执行
        /// </summary>
        public List<ActNode> nodes = new List<ActNode>();

        /// <summary>
        /// 本幕结束条件 —— 空字符串表示跑完所有 nodes 就结束
        /// 也可以是某个触发器 ID，触发后幕才结束
        /// </summary>
        public string completionTriggerId;

        /// <summary>
        /// 本幕进入时的玩家出生点（可选，JSON 缺省为 null）——
        /// 三幕连续空间改造新增：多幕共用同一个程序化场景（不销毁重建），
        /// 靠 spawn 把玩家传送到各幕的叙事落位（值班室外/404 门口/值班室床上）；
        /// 独立场景幕也可以用它覆盖场景生成器里的默认出生位。
        /// 随 OnSceneLoadRequestEvent 下发，由 SceneManager 在场景就绪后应用。
        /// </summary>
        public SpawnData spawn;
    }

    /// <summary>
    /// 出生点数据 —— 幕进入时把玩家放置到 (x,y,z) 并朝向 yaw（度，0=面向 +Z）
    /// 与 WhiteboxFactory.CreatePlayer 的 lookYaw 语义一致
    /// </summary>
    [Serializable]
    public class SpawnData
    {
        public float x;
        public float y;
        public float z;
        public float yaw;
    }

    // ================================================================
    // 幕内节点 —— 剧情推进的最小单元
    // ================================================================

    /// <summary>
    /// 节点类型枚举 —— 决定引擎怎么处理这个节点
    /// </summary>
    public enum NodeType
    {
        /// <summary>对话 —— 说话者 + 文本</summary>
        Dialogue,

        /// <summary>旁白 —— 全屏文字叠加，无说话者</summary>
        Narration,

        /// <summary>触发器 —— 玩家走到某地/按某键/完成某条件后触发</summary>
        Trigger,

        /// <summary>过场 —— 相机自动轨道播放（需要 Cinemachine 轨道资产）</summary>
        Cutscene,

        /// <summary>等待 —— 空转若干秒（用于场景氛围营造）</summary>
        Wait,

        /// <summary>玩家输入 —— 暂停等待玩家按下交互键才继续</summary>
        WaitInput,

        /// <summary>
        /// 分支选择 —— 弹出选项 UI，玩家选择后跳转到指定幕
        /// 注意：取值 100 避开旧 JSON 里已存在的 nodeType=6 占位节点
        /// （demo_story_json.json 里有一个 nodeType:6 的空节点，若 Choice=6 会被误解析）
        /// </summary>
        Choice = 100,

        /// <summary>
        /// 目标节点（自由探索解谜）—— 并行等待多个触发器，集齐 minCount 个才推进
        /// 取值 101 遵守"新枚举从 100+ 起步"规范（StoryImportIssueLog 3.2）
        /// </summary>
        Goal = 101
    }

    /// <summary>
    /// 选择节点的单个选项 —— 玩家可见的按钮文字 + 选中后跳转的目标幕 ID
    /// </summary>
    [Serializable]
    public class ChoiceOption
    {
        /// <summary>选项按钮显示的文字，如 "A. 去公司"</summary>
        public string text;

        /// <summary>选中后跳转的幕 ID（对应 ActData.id），空字符串 = 顺序继续下一幕</summary>
        public string gotoActId;

        /// <summary>
        /// 显示条件 —— StoryFlags 里全部满足才显示该选项（自由探索解谜：
        /// 证据充分才解锁的分支选项，如真结局需要集齐全部线索）
        /// 空/null = 无条件显示
        /// </summary>
        public List<string> requireFlags;
    }

    /// <summary>
    /// 证物定义 —— story.json 顶层 evidences 数组的元素
    /// 自由探索解谜：场景构建器按 id 生成 EvidencePickup，正文/标题集中在 JSON
    /// </summary>
    [Serializable]
    public class EvidenceData
    {
        public string id;        // 证物唯一 ID（场景构建器按它生成拾取物）
        public string title;     // 证物标题（笔记列表/弹窗标题）
        public string body;      // 证物正文（纸张弹窗展示的内容）
        public string flagId;    // 收集后设置的 flag（GoalNode/requireFlags 判断依据）
    }

    /// <summary>
    /// 幕内节点 —— 抽象基类，具体类型靠 nodeType 区分
    /// 实际数据在 DialogueNode / NarrationNode 等子类里
    /// JSON 反序列化时用自定义转换器处理多态
    /// </summary>
    [Serializable]
    public class ActNode
    {
        public NodeType nodeType;        // 节点类型（决定其他字段的含义）

        // ====== Dialogue 专用 ======
        public string speakerId;         // 说话者 ID（NPC ID / "Player" / "Narrator"）
        public string speakerName;       // 说话者显示名
        public string text;              // 对话文本

        // ====== Narration 专用 ======
        // text 也复用

        // ====== Trigger 专用 ======
        public string triggerId;         // 触发器 ID —— 场景里的某个 GameObject 的 Triggerable 组件挂载点
        public string triggerParams;     // 触发器参数（JSON 字符串，具体含义由触发器类型决定）

        // ====== Cutscene 专用 ======
        public string cutsceneAssetName; // Cinemachine Track/Dolly 的资产名称

        // ====== Choice 专用 ======
        /// <summary>选择提示语（显示在选项列表上方，空 = 不显示）</summary>
        public string prompt;

        /// <summary>
        /// 可选项列表 —— 每项 = 按钮文字 + 跳转目标幕 ID
        /// 玩家选中某项后，StoryManager 跳转到 gotoActId 对应的幕
        /// </summary>
        public List<ChoiceOption> choices = new List<ChoiceOption>();

        // ====== Wait 专用 ======
        public float waitDuration;       // 等待秒数

        // ====== 通用 ======
        /// <summary>
        /// 展示风格（可选，空 = 默认打字机）：
        ///   "document" —— 纸面文档式：短信/留言/信件/屏幕文字等
        ///                 全量即时展示，不逐行打字（符合阅读习惯）
        /// </summary>
        public string style;

        /// <summary>
        /// 该节点是否可跳过 —— 玩家按交互键跳过
        /// </summary>
        public bool skippable = true;

        /// <summary>
        /// 执行完本节点后是否需要等待某个触发器才往下走
        /// —— 用于"场景开放探索，完成任务后继续剧情"的玩法
        /// 空字符串 = 立刻继续下一个节点
        /// </summary>
        public string waitForTriggerAfter;

        // ====== Goal 专用（自由探索解谜） ======
        /// <summary>
        /// 目标条件 —— 需要达成的触发器 ID 列表（去重计数）
        /// 玩家触发其中 minCount 个（0 = 全部）节点才推进
        /// </summary>
        public List<string> requiredTriggers;

        /// <summary>最少需要达成的触发器数量（0 = requiredTriggers 全部）</summary>
        public int minCount;

        /// <summary>缺口提示语 —— JournalPanel 显示"还差几条线索"时的补充文案</summary>
        public string hintText;

        // ====== 通用条件（自由探索解谜） ======
        /// <summary>
        /// 执行条件 —— StoryFlags 里全部满足才执行本节点，否则静默跳过
        /// 用于"收集了某证物才有后续对话/旁白"的条件叙事
        /// 空/null = 无条件执行
        /// </summary>
        public List<string> requireFlags;
    }
}
