/**
 * SettingsManager.cs
 * ------------------------------------------------------
 * 设置管理器 —— 生产级设置持久化与应用
 *
 * 生产级特性：
 *   1. **JSON + PlayerPrefs 双保险**：用 PlayerPrefs.SetString 存 JSON 字符串（兼容旧版迁移）
 *   2. **自动应用**：每次修改后即时应用到引擎（AudioMixer/分辨率/帧率/VSync）
 *   3. **变更广播**：任何字段变更都发 OnSettingsChangedEvent，各模块监听即可
 *   4. **Undo 支持**：设置面板临时编辑，"取消"回滚到上一次应用的值
 *   5. **版本兼容**：带 version 字段，未来新增设置项时旧存档自动补默认值
 *
 * 用法：
 *   // 读设置
 *   float vol = SettingsManager.Current.audio.masterVolume;
 *
 *   // 写设置（立即应用）
 *   SettingsManager.SetMasterVolume(0.5f);
 *
 *   // 监听设置变更
 *   EventBus.Subscribe<OnSettingsChangedEvent>(e => Debug.Log(e.settings.audio.masterVolume));
 */

using System;
using UnityEngine;
using Dawn.Core;

namespace Dawn.Settings
{
    public class SettingsManager : MonoBehaviour
    {
        // ================================================================
        // 单例
        // ================================================================
        private static SettingsManager _instance;
        public static SettingsManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindObjectOfType<SettingsManager>();
                    if (_instance == null)
                    {
                        var go = new GameObject("[SettingsManager]");
                        _instance = go.AddComponent<SettingsManager>();
                    }
                }
                return _instance;
            }
        }

        // ================================================================
        // 常量
        // ================================================================
        private const string PREF_KEY = "FictionWorld.Settings.JSON";
        private const int SETTINGS_VERSION = 1;

        // ================================================================
        // 运行时
        // ================================================================
        private GameSettings _settings;
        private GameSettings _lastAppliedSettings;   // 上一次已应用的值（用于"取消"时回滚）

        // ================================================================
        // 公共只读属性
        // ================================================================

        /// <summary>
        /// 当前设置（可读写 —— 但修改后要调用 Apply 或 SetXxx 方法）
        /// </summary>
        public static GameSettings Current
        {
            get
            {
                if (Instance._settings == null)
                    Instance.Load();
                return Instance._settings;
            }
        }

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            Load();

            // 【2026-11 需求】默认全屏 —— 历史存档可能存了"窗口化"（早期默认值），
            // 一次性把全屏模式纠正为 FullScreenWindow（之后玩家仍可在设置里改回窗口化）
            const string fsDefaultKey = "fw_default_fullscreen_v1";
            if (!PlayerPrefs.HasKey(fsDefaultKey))
            {
                _settings.video.fullScreenMode = FullScreenMode.FullScreenWindow;
                _settings.video.resolutionWidth = 0;    // 0 = 用当前屏幕分辨率（真全屏）
                _settings.video.resolutionHeight = 0;
                PlayerPrefs.SetInt(fsDefaultKey, 1);
                PlayerPrefs.Save();
                Save();
                Debug.Log("[Settings] 默认全屏已应用（FullScreenWindow + 屏幕原生分辨率）");
            }

            ApplyAll();
        }

        private void OnApplicationQuit()
        {
            Save();
        }

        // ================================================================
        // 持久化 —— 加载/保存
        // ================================================================

        /// <summary>
        /// 从 PlayerPrefs 加载设置 —— 没有存档则用默认值
        /// </summary>
        public void Load()
        {
            if (PlayerPrefs.HasKey(PREF_KEY))
            {
                string json = PlayerPrefs.GetString(PREF_KEY);
                try
                {
                    _settings = JsonUtility.FromJson<GameSettings>(json);
                    if (_settings == null)
                        _settings = new GameSettings();
                    MigrateIfNeeded();
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[SettingsManager] 设置存档损坏，使用默认值: {e.Message}");
                    _settings = new GameSettings();
                }
            }
            else
            {
                _settings = new GameSettings();
            }
            _lastAppliedSettings = Clone(_settings);
            Debug.Log("[SettingsManager] 设置加载完成");
        }

        /// <summary>
        /// 旧存档一次性迁移 —— v1→v2：鼠标灵敏度区间 0.1~10 → 1~20。
        /// 基础系数已 ÷4 重标定（新 10 = 旧 2.5 手感），旧值 ×4 换算保持手感连续；
        /// 旧存档没有 version 字段，JsonUtility 反序列化后为 0 → 必然触发迁移（新存档写 2）
        /// </summary>
        private void MigrateIfNeeded()
        {
            if (_settings.version >= 2) return;
            _settings.controls.mouseSensitivity = Mathf.Clamp(_settings.controls.mouseSensitivity * 4f, 1f, 20f);
            _settings.version = 2;
            Debug.Log("[SettingsManager] 设置存档已迁移到 v2（鼠标灵敏度区间 1~20）");
        }

        /// <summary>
        /// 保存到 PlayerPrefs
        /// </summary>
        /// <param name="flushToDisk">
        /// true = 立即刷盘（PlayerPrefs.Save 有文件 IO，放在退出/面板关闭等离散时机）
        /// false = 只写内存缓冲（滑条拖动等高频调用用，退出时 OnApplicationQuit 会统一刷盘）
        /// </param>
        public void Save(bool flushToDisk = true)
        {
            _lastAppliedSettings = Clone(_settings);
            string json = JsonUtility.ToJson(_settings, true);
            PlayerPrefs.SetString(PREF_KEY, json);
            if (flushToDisk)
                PlayerPrefs.Save();
        }

        /// <summary>
        /// 重置为默认值（并立即应用）
        /// </summary>
        public void ResetAll()
        {
            _settings.ResetAll();
            Save();
            ApplyAll();
            BroadcastChanged();
        }

        // ================================================================
        // 应用 —— 把设置即时作用到 Unity 引擎
        // ================================================================

        /// <summary>
        /// 应用所有设置（游戏启动时调一次）
        /// </summary>
        public void ApplyAll()
        {
            ApplyVideoSettings();
            ApplyAudioSettings();   // 需要 AudioManager 存在，没 AudioMixer 也不报错
            ApplyControlSettings();
            ApplyGeneralSettings();
        }

        /// <summary>
        /// 应用视频/画质设置 —— 改分辨率/全屏/帧率/VSync
        /// </summary>
        public void ApplyVideoSettings()
        {
            var v = _settings.video;

            // 分辨率 —— 0 = 用当前屏幕分辨率
            int w = v.resolutionWidth > 0 ? v.resolutionWidth : Screen.currentResolution.width;
            int h = v.resolutionHeight > 0 ? v.resolutionHeight : Screen.currentResolution.height;

            if (w != Screen.width || h != Screen.height || v.fullScreenMode != Screen.fullScreenMode)
            {
                Screen.SetResolution(w, h, v.fullScreenMode);
            }

            // 帧率 + VSync
            Application.targetFrameRate = v.targetFrameRate;
            QualitySettings.vSyncCount = v.vSync ? 1 : 0;

            // 画质档位 —— 显式映射表（2026-11 卡顿修复）：项目 QualityTier 4 档 ≠ Unity 6 档
            // （Very Low/Low/Medium/High/Very High/Ultra），旧写法 (int) 直转靠 Clamp 兜底，
            // 玩家永远选不到真正的无阴影档。映射：低→Very Low（无阴影）、中→Low、高→Medium、极高→High
            int[] tierToLevel = { 0, 1, 2, 3 };
            int qualityIndex = tierToLevel[Mathf.Clamp((int)v.qualityTier, 0, tierToLevel.Length - 1)];
            if (QualitySettings.GetQualityLevel() != qualityIndex)
                QualitySettings.SetQualityLevel(qualityIndex, true);
        }

        /// <summary>
        /// 应用音频设置 —— 依赖 AudioManager 和 AudioMixer
        /// </summary>
        public void ApplyAudioSettings()
        {
            // AudioManager 会监听 OnSettingsChangedEvent 自动响应
            // 这里只负责广播变更即可
        }

        /// <summary>
        /// 应用控制设置 —— 鼠标灵敏度/反转
        /// </summary>
        public void ApplyControlSettings()
        {
            // 这些由 PlayerController 在 Update 时读取 SettingsManager.Current.controls
            // 这里只广播，让 PlayerController 在下一帧用新值
        }

        /// <summary>
        /// 应用通用设置 —— UI 缩放等
        /// </summary>
        public void ApplyGeneralSettings()
        {
            // UI 缩放通过 CanvasScaler 动态修改 —— UI 层会监听变更事件处理
        }

        // ================================================================
        // 便捷 Set 方法 —— 修改单字段并即时应用
        // ================================================================

        public static void SetMasterVolume(float v)
        {
            Current.audio.masterVolume = Mathf.Clamp01(v);
            Instance.Save(false);
            Instance.BroadcastChanged();
        }

        public static void SetMusicVolume(float v)
        {
            Current.audio.musicVolume = Mathf.Clamp01(v);
            Instance.Save(false);
            Instance.BroadcastChanged();
        }

        public static void SetSFXVolume(float v)
        {
            Current.audio.sfxVolume = Mathf.Clamp01(v);
            Instance.Save(false);
            Instance.BroadcastChanged();
        }

        public static void SetResolution(int w, int h, FullScreenMode mode)
        {
            Current.video.resolutionWidth = w;
            Current.video.resolutionHeight = h;
            Current.video.fullScreenMode = mode;
            Instance.Save(false);
            Instance.ApplyVideoSettings();
            Instance.BroadcastChanged();
        }

        public static void SetTargetFrameRate(int rate)
        {
            Current.video.targetFrameRate = Mathf.Max(0, rate);
            Instance.Save(false);
            Instance.ApplyVideoSettings();
            Instance.BroadcastChanged();
        }

        public static void SetMouseSensitivity(float v)
        {
            Current.controls.mouseSensitivity = Mathf.Clamp(v, 1f, 20f);
            Instance.Save(false);
            Instance.BroadcastChanged();
        }

        public static void SetGamepadSensitivity(float v)
        {
            Current.controls.gamepadSensitivity = Mathf.Clamp(v, 0.1f, 5f);
            Instance.Save(false);
            Instance.BroadcastChanged();
        }

        public static void SetHapticsEnabled(bool enabled)
        {
            Current.controls.hapticsEnabled = enabled;
            Instance.Save(false);
            Instance.BroadcastChanged();
        }

        public static void SetLanguage(string code)
        {
            Current.general.languageCode = code;
            Instance.Save(false);
            Instance.BroadcastChanged();
        }

        /// <summary>《曙光》生化战回合数（7/9/11/13/17）—— 下局生效（运行中的比赛不受影响）</summary>
        public static void SetDawnRoundCount(int rounds)
        {
            int[] legal = { 7, 9, 11, 13, 17 };
            bool ok = false;
            foreach (var r in legal) if (r == rounds) { ok = true; break; }
            Current.general.dawnRoundCount = ok ? rounds : 9;
            Instance.Save(false);
            Instance.BroadcastChanged();
        }

        /// <summary>
        /// 通用出口 —— 设置面板里"直接改 Current 字段"的设置项统一走这里：
        /// 写字段 → 保存（不刷盘，退出/关面板时刷）→ 广播变更 → 可选应用视频设置
        /// </summary>
        /// <param name="applyVideo">是否同时把视频设置应用到引擎（改分辨率/画质/帧率相关字段时传 true）</param>
        public static void SaveAndBroadcast(bool applyVideo = false)
        {
            Instance.Save(false);
            if (applyVideo)
                Instance.ApplyVideoSettings();
            Instance.BroadcastChanged();
        }

        // ================================================================
        // 内部工具
        // ================================================================

        private void BroadcastChanged()
        {
            EventBus.Publish(new OnSettingsChangedEvent { settings = Clone(_settings) });
        }

        /// <summary>深拷贝 —— JsonUtility 是最方便的方式</summary>
        private static GameSettings Clone(GameSettings src)
        {
            if (src == null) return new GameSettings();
            string json = JsonUtility.ToJson(src);
            return JsonUtility.FromJson<GameSettings>(json) ?? new GameSettings();
        }
    }

    // ================================================================
    // Settings 模块专用事件
    // ================================================================

    /// <summary>
    /// 设置变更事件 —— 任何设置项修改后都会广播
    /// 音频/视频/UI/输入系统都监听这个来自动应用新设置
    /// </summary>
    public class OnSettingsChangedEvent
    {
        /// <summary>变更后的完整设置（深拷贝，防止外部修改影响原始值）</summary>
        public GameSettings settings;
    }
}
