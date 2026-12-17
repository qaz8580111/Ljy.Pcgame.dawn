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
    // ================================================================
    // 音频设置 —— 对应 AudioMixer 的各组通道
    // ================================================================

    [Serializable]
    public class AudioSettings
    {
        /// <summary>主音量 0-1</summary>
        public float masterVolume = 1f;
        /// <summary>背景音乐音量</summary>
        public float musicVolume = 0.7f;
        /// <summary>音效音量（环境音/交互音）</summary>
        public float sfxVolume = 1f;
        /// <summary>语音音量（对话配音）</summary>
        public float voiceVolume = 1f;
        /// <summary>环境音量（风声/雨声等背景环境）</summary>
        public float ambientVolume = 0.8f;
        /// <summary>是否静音所有</summary>
        public bool masterMuted = false;
        /// <summary>BGM 是否循环播放（叙事游戏里某些时候需要自动切歌）</summary>
        public bool bgmLoop = true;
    }

    // ================================================================
    // 视频/画质设置
    // ================================================================

    [Serializable]
    public class VideoSettings
    {
        /// <summary>分辨率宽 —— 0 = 自动选推荐分辨率</summary>
        public int resolutionWidth = 0;
        /// <summary>分辨率高</summary>
        public int resolutionHeight = 0;
        /// <summary>全屏模式</summary>
        public FullScreenMode fullScreenMode = FullScreenMode.FullScreenWindow;
        /// <summary>目标帧率（0 = 不限制）</summary>
        public int targetFrameRate = 60;
        /// <summary>是否启用 VSync</summary>
        public bool vSync = true;
        /// <summary>渲染分辨率缩放（URP Render Scale）—— 0.5 - 2.0</summary>
        public float renderScale = 1f;
        /// <summary>画质档位 —— 决定 URP 的 MSAA、阴影距离、后处理等级等</summary>
        public QualityTier qualityTier = QualityTier.High;
        /// <summary>是否开启 HDR</summary>
        public bool hdr = true;
        /// <summary>是否开启抗锯齿（SMAA）</summary>
        public bool antiAliasing = true;
        /// <summary>运动模糊</summary>
        public bool motionBlur = false;
        /// <summary>色差</summary>
        public bool chromaticAberration = false;
    }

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

    // ================================================================
    // 控制设置 —— 键鼠/手柄灵敏度/按键映射
    // ================================================================

    [Serializable]
    public class ControlSettings
    {
        [Header("键鼠")]
        /// <summary>鼠标灵敏度 —— 滑条 1~20，默认 10（正中间）；
        /// 2026-11 区间改造：基础系数已重标定，新 10 = 旧 2.5 手感，旧存档在 Load 时 ×4 迁移</summary>
        public float mouseSensitivity = 10f;
        /// <summary>鼠标 Y 轴反转</summary>
        public bool invertMouseY = false;
        /// <summary>鼠标 X 轴反转</summary>
        public bool invertMouseX = false;
        /// <summary>瞄准/精确模式灵敏度缩放</summary>
        public float aimSensitivityScale = 0.5f;

        [Header("手柄")]
        /// <summary>手柄摇杆灵敏度</summary>
        public float gamepadSensitivity = 1f;
        /// <summary>手柄死区（Dead Zone）—— 摇杆输出低于此值被视为 0</summary>
        public float gamepadDeadZone = 0.25f;
        /// <summary>手柄 Y 轴反转</summary>
        public bool invertGamepadY = false;
        /// <summary>是否启用手柄震动</summary>
        public bool hapticsEnabled = true;
        /// <summary>震动强度 0-1</summary>
        public float hapticsIntensity = 0.7f;

        [Header("操作模式")]
        /// <summary>默认视角模式</summary>
        public ViewMode defaultViewMode = ViewMode.ThirdPerson;
        /// <summary>是否允许视角切换（按 V）</summary>
        public bool allowViewSwitch = true;
        /// <summary>冲刺切换模式 —— Hold=按住冲刺，Toggle=按一下切换</summary>
        public RunMode runMode = RunMode.Hold;
        /// <summary>是否启用触屏控制（移动端用）</summary>
        public bool touchControls = false;
    }

    public enum RunMode { Hold, Toggle }

    // ================================================================
    // 通用设置 —— UI/语言/辅助功能
    // ================================================================

    [Serializable]
    public class GeneralSettings
    {
        [Header("生化战回合")]
        /// <summary>《曙光》生化战总回合数（7/9/11/13/17）—— 哪方先赢过半数回合即夺冠</summary>
        public int dawnRoundCount = 9;

        [Header("界面")]
        /// <summary>UI 缩放 0.8 - 1.5（PC 4K/高 DPI 屏需要）</summary>
        public float uiScale = 1f;
        /// <summary>字体大小系数</summary>
        public float fontScale = 1f;
        /// <summary>字幕/对话文字大小</summary>
        public SubtitleSize subtitleSize = SubtitleSize.Medium;

        [Header("语言")]
        /// <summary>语言代码（zh-CN / en-US / ja-JP 等）</summary>
        public string languageCode = "zh-CN";

        [Header("辅助功能")]
        /// <summary>色盲模式</summary>
        public ColorBlindMode colorBlindMode = ColorBlindMode.None;
        /// <summary>字幕开关</summary>
        public bool subtitlesEnabled = true;
        /// <summary>字幕背景（黑底白字可读性好）</summary>
        public bool subtitleBackground = true;
        /// <summary>屏幕抖动强度（受伤/爆炸时）0-1</summary>
        public float screenShakeIntensity = 0.8f;
        /// <summary>眩晕效果强度 0-1</summary>
        public float dizzinessIntensity = 0.5f;
        /// <summary>自动跳过已读对话（叙事游戏里很实用）</summary>
        public bool autoSkipReadDialogue = false;

        [Header("其他")]
        /// <summary>启动时自动加载上次玩的小说</summary>
        public bool autoContinue = true;
        /// <summary>启动时播放主菜单 BGM</summary>
        public bool playMenuMusic = true;
        /// <summary>显示帧计数（调试用）</summary>
        public bool showFPS = false;
    }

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
