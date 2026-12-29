/**
 * GameSettings.cs
 * ------------------------------------------------------
 * 游戏全局设置数据类 —— 所有可配置项的默认值集中在此定义
 *
 * 生产级设计要点：
 *   1. 所有设置用 PlayerPrefs + JSON 持久化（兼顾简单性和扩展性）
 *   2. 提供结构化的子设置（Audio/Video/Controls/General），每个类独立负责序列化
 *   3. 任何设置变更都通过 EventBus 广播，让音频/视频/输入等模块自动响应
 *   4. 提供 Apply() 方法把当前设置即时应用到 Unity 引擎
 */

using System;
using UnityEngine;
using Dawn.Core;

namespace Dawn.Settings
{

    /// <summary>
    /// 画质档位 —— VideoQualityManager 会根据此应用具体配置
    /// </summary>
    public enum QualityTier
    {
        Low,
        Medium,
        High,
        Ultra
    }

    public enum RunMode { Hold, Toggle }

    public enum SubtitleSize { Small, Medium, Large, ExtraLarge }
    public enum ColorBlindMode { None, Protanopia, Deuteranopia, Tritanopia }

    // ================================================================
    // 顶层 GameSettings —— 把所有子设置组合在一起
    // ================================================================

    [Serializable]
    public class GameSettings
    {
        /// <summary>存档版本号 —— 字段结构/取值区间变更时递增，Load 里做一次性迁移。
        /// v2：鼠标灵敏度区间 0.1~10 → 1~20（基础系数 ÷4 重标定）</summary>
        public int version = 2;

        public AudioSettings audio = new AudioSettings();
        public VideoSettings video = new VideoSettings();
        public ControlSettings controls = new ControlSettings();
        public GeneralSettings general = new GeneralSettings();

        /// <summary>
        /// 重置所有设置为默认值
        /// </summary>
        public void ResetAll()
        {
            audio = new AudioSettings();
            video = new VideoSettings();
            controls = new ControlSettings();
            general = new GeneralSettings();
        }
    }
}
