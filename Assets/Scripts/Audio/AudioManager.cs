/**
 * AudioManager.cs
 * ------------------------------------------------------
 * 生产级音频管理器 —— AudioMixer 分组 + 多层音量控制 + BGM 切换
 *
 * 生产级设计：
 *   1. **AudioMixer 分组**：Master / Music / SFX / Voice / Ambient 五组
 *      —— 每组一个 AudioMixerGroup，音量通过 AudioMixer.SetFloat("volume", db) 调整
 *      —— 注意 AudioMixer 音量是 dB (-80 到 0)，不是 0-1 线性值
 *   2. **对象池化**：动态播放的 SFX 用对象池避免频繁实例化 GameObject/AudioSource
 *   3. **自动响应 SettingsManager**：监听 OnSettingsChangedEvent 自动更新所有 AudioMixer 分组音量
 *   4. **BGM 淡入淡出**：切换 BGM 时 CrossFade 过渡，避免突兀
 *   5. **手柄震动**：封装 InputSystem 的 Gamepad.SetMotorSpeeds
 *
 * 依赖：
 *   - Project 里要有 Assets/Audio/DawnMixer.mixer —— 创建方式见注释末尾
 */

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using Dawn.Core;
using Dawn.Settings;

namespace Dawn.Audio
{
    public class AudioManager : MonoBehaviour
    {
        // ================================================================
        // 单例
        // ================================================================
        private static AudioManager _instance;
        public static AudioManager Instance
        {
            get
            {
                if (_instance == null)
                    _instance = FindObjectOfType<AudioManager>();
                return _instance;
            }
        }

        // ================================================================
        // Inspector —— AudioMixer 引用
        // 在 Unity Editor 里创建 AudioMixer 资产后拖到这里
        // ================================================================
        [Header("AudioMixer")]
        [Tooltip("主 AudioMixer —— 包含 Master/Music/SFX/Voice/Ambient 五个分组")]
        public AudioMixer audioMixer;

        [Tooltip("五个 AudioMixerGroup —— 需要和 AudioMixer 里的分组一一对应")]
        public AudioMixerGroup masterGroup;
        public AudioMixerGroup musicGroup;
        public AudioMixerGroup sfxGroup;
        public AudioMixerGroup voiceGroup;
        public AudioMixerGroup ambientGroup;

        [Header("BGM")]
        [Tooltip("BGM 播放的 AudioSource —— 一般就一个，切换时 CrossFade")]
        public AudioSource bgmSource;

        [Tooltip("BGM 切换的淡入淡出时间")]
        public float bgmFadeDuration = 1.5f;

        [Header("SFX 对象池")]
        [Tooltip("SFX 对象池初始大小 —— 场景里活跃 SFX 不会超过这个数就不会新增")]
        public int sfxPoolSize = 10;

        // ================================================================
        // 运行时
        // ================================================================
        private readonly Queue<AudioSource> _sfxPool = new Queue<AudioSource>();
        private AudioSource _crossFadeSource;  // BGM 切换时用于淡出旧音乐的 AudioSource
        private Action _unsubSettingsChanged;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            // 如果没有 Inspector 拖 AudioSource —— 自动创建
            if (bgmSource == null)
            {
                var go = new GameObject("BGM_Source");
                go.transform.SetParent(transform);
                bgmSource = go.AddComponent<AudioSource>();
                bgmSource.loop = true;
                bgmSource.playOnAwake = false;
                bgmSource.outputAudioMixerGroup = musicGroup;
            }

            if (_crossFadeSource == null)
            {
                var go = new GameObject("BGM_FadeSource");
                go.transform.SetParent(transform);
                _crossFadeSource = go.AddComponent<AudioSource>();
                _crossFadeSource.loop = true;
                _crossFadeSource.playOnAwake = false;
                _crossFadeSource.outputAudioMixerGroup = musicGroup;
            }

            // 预创建 SFX 对象池
            for (int i = 0; i < sfxPoolSize; i++)
            {
                var go = new GameObject($"SFX_{i}");
                go.transform.SetParent(transform);
                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.outputAudioMixerGroup = sfxGroup;
                _sfxPool.Enqueue(source);
            }

            // 订阅设置变更
            _unsubSettingsChanged = EventBus.Subscribe<OnSettingsChangedEvent>(OnSettingsChanged);

            // 初始应用一次（SettingsManager 在我们之前先 Awake 了）
            if (SettingsManager.Instance != null)
                ApplySettings(SettingsManager.Current);
        }

        private void OnDestroy()
        {
            _unsubSettingsChanged?.Invoke();
        }

        // ================================================================
        // 设置变更响应 —— 自动更新 AudioMixer 分组音量
        // ================================================================

        private void OnSettingsChanged(OnSettingsChangedEvent e)
        {
            ApplySettings(e.settings);
        }

        /// <summary>
        /// 把 GameSettings 的音量值应用到 AudioMixer（线性 0-1 → dB -80 到 0）
        /// </summary>
        private void ApplySettings(GameSettings settings)
        {
            if (audioMixer == null) return;

            var a = settings.audio;

            // AudioMixer.SetFloat 的 value 是 dB (-80dB = 静音, 0dB = 原音量)
            // 我们的设置是线性 0-1，转成 dB：db = Mathf.Log10(linear) * 20f
            // 但用户调 0 = 静音，所以 clamp 到 -40dB 以下即可
            SetGroupVolume("MasterVolume", a.masterVolume * (a.masterMuted ? 0f : 1f));
            SetGroupVolume("MusicVolume", a.musicVolume);
            SetGroupVolume("SFXVolume", a.sfxVolume);
            SetGroupVolume("VoiceVolume", a.voiceVolume);
            SetGroupVolume("AmbientVolume", a.ambientVolume);

            // BGM 循环模式
            if (bgmSource != null) bgmSource.loop = settings.audio.bgmLoop;
        }

        /// <summary>
        /// AudioMixer 的暴露参数设置 —— 用 "MasterVolume"/"MusicVolume" 等名字
        /// 需要在 AudioMixer Editor 里右键 Master 分组 → Expose "Volume" 参数
        /// 并在 Property Name 里改成 "MasterVolume"（默认是 "volume"）
        /// </summary>
        private void SetGroupVolume(string paramName, float linearVolume)
        {
            if (linearVolume <= 0.001f)
            {
                audioMixer.SetFloat(paramName, -80f);  // 静音
            }
            else
            {
                // 0-1 线性 → -40 到 0 dB
                float db = Mathf.Log10(linearVolume) * 20f;
                audioMixer.SetFloat(paramName, Mathf.Clamp(db, -40f, 0f));
            }
        }

        // ================================================================
        // 公共 API —— 播放 BGM / SFX / Voice
        // ================================================================

        /// <summary>
        /// 播放 BGM —— 如果正在播别的，CrossFade 过渡
        /// </summary>
        public void PlayBGM(AudioClip clip)
        {
            if (clip == null) return;

            // 和当前 BGM 一样就不切了
            if (bgmSource.clip == clip && bgmSource.isPlaying) return;

            // 当前 BGM 在播 → 把它挪到 _crossFadeSource，让新 BGM 用 bgmSource
            if (bgmSource.isPlaying && bgmSource.clip != null)
            {
                _crossFadeSource.clip = bgmSource.clip;
                _crossFadeSource.volume = bgmSource.volume;
                _crossFadeSource.Play();

                // 淡出旧的
                StartCoroutine(CrossFadeOldBgm(_crossFadeSource, bgmFadeDuration));
            }

            // 播放新的
            bgmSource.clip = clip;
            bgmSource.volume = 0f;
            bgmSource.Play();
            StartCoroutine(FadeInBgm(bgmSource, bgmFadeDuration));
        }

        /// <summary>
        /// 播放音效 —— 从对象池拿一个 AudioSource 来播
        /// </summary>
        public AudioSource PlaySFX(AudioClip clip, float volumeScale = 1f, bool loop = false, float pitch = 1f)
        {
            if (clip == null) return null;

            AudioSource source = GetFromPool();
            source.clip = clip;
            source.volume = volumeScale;
            source.pitch = pitch;
            source.loop = loop;
            source.Play();

            // 非循环的 —— 播完自动放回池里
            if (!loop)
            {
                StartCoroutine(ReturnToPoolAfter(source, clip.length + 0.1f));
            }

            return source;
        }

        /// <summary>
        /// 播放语音（对话配音）
        /// </summary>
        public void PlayVoice(AudioClip clip, float volumeScale = 1f)
        {
            if (clip == null) return;
            var source = PlaySFX(clip, volumeScale);
            if (source != null && voiceGroup != null)
                source.outputAudioMixerGroup = voiceGroup;
        }

        /// <summary>
        /// 播放环境音（循环）
        /// </summary>
        public AudioSource PlayAmbient(AudioClip clip, float volumeScale = 0.8f)
        {
            if (clip == null) return null;
            var source = PlaySFX(clip, volumeScale, loop: true);
            if (source != null && ambientGroup != null)
                source.outputAudioMixerGroup = ambientGroup;
            return source;
        }

        /// <summary>
        /// 停止某个正在播放的 AudioSource（比如停止循环环境音）
        /// </summary>
        public void StopSFX(AudioSource source)
        {
            if (source == null) return;
            source.Stop();
            ReturnToPool(source);
        }

        // ================================================================
        // 手柄震动
        // ================================================================

        /// <summary>
        /// 触发手柄震动 —— 依赖 Input System
        /// </summary>
        public void PlayHaptics(float duration = 0.2f, float intensity = 0.5f)
        {
            if (!SettingsManager.Current.controls.hapticsEnabled) return;
            intensity *= SettingsManager.Current.controls.hapticsIntensity;
            if (intensity <= 0f) return;

            // Unity 2022.3 Input System 用 Gamepad.current.SetMotorSpeeds
#if UNITY_INPUT_SYSTEM
            var gamepad = UnityEngine.InputSystem.Gamepad.current;
            if (gamepad != null)
            {
                gamepad.SetMotorSpeeds(intensity, intensity);
                StartCoroutine(StopHapticsAfter(duration, gamepad));
            }
#endif
        }

        // ================================================================
        // 对象池
        // ================================================================

        private AudioSource GetFromPool()
        {
            if (_sfxPool.Count > 0)
            {
                return _sfxPool.Dequeue();
            }
            // 池空了 —— 新建一个
            var go = new GameObject("SFX_Overflow");
            go.transform.SetParent(transform);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.outputAudioMixerGroup = sfxGroup;
            return source;
        }

        private void ReturnToPool(AudioSource source)
        {
            if (source == null) return;
            source.Stop();
            source.clip = null;
            source.volume = 1f;
            source.pitch = 1f;
            source.loop = false;
            _sfxPool.Enqueue(source);
        }

        // ================================================================
        // 协程
        // ================================================================

        private System.Collections.IEnumerator CrossFadeOldBgm(AudioSource oldSource, float duration)
        {
            float elapsed = 0;
            float startVol = oldSource.volume;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                oldSource.volume = Mathf.Lerp(startVol, 0f, elapsed / duration);
                yield return null;
            }
            oldSource.Stop();
            oldSource.clip = null;
        }

        private System.Collections.IEnumerator FadeInBgm(AudioSource source, float duration)
        {
            float elapsed = 0;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                source.volume = Mathf.Lerp(0f, 1f, elapsed / duration);
                yield return null;
            }
            source.volume = 1f;
        }

        private System.Collections.IEnumerator ReturnToPoolAfter(AudioSource source, float delay)
        {
            yield return new WaitForSeconds(delay);
            ReturnToPool(source);
        }

#if UNITY_INPUT_SYSTEM
        private System.Collections.IEnumerator StopHapticsAfter(float delay, UnityEngine.InputSystem.Gamepad gamepad)
        {
            yield return new WaitForSeconds(delay);
            if (gamepad != null) gamepad.SetMotorSpeeds(0f, 0f);
        }
#endif
    }
}

/* ================================================================
 * Unity Editor 里创建 AudioMixer 的步骤（一次性，做好就不用再改）：
 *
 *   1. Project 窗口右键 → Create → Audio Mixer → 命名 "DawnMixer"
 *   2. 双击打开 Audio Mixer 视图
 *   3. 在 Master 分组下新建 5 个 Sub Group：
 *        - Master  (主组，其他都是它的子分组)
 *        - Music   ← Sub Group of Master
 *        - SFX     ← Sub Group of Master
 *        - Voice   ← Sub Group of SFX（对话也算音效）
 *        - Ambient ← Sub Group of SFX
 *   4. 右键每个分组面板上的 Volume 滑块 → "Expose 'Volume' (of Master)" 等
 *      把每个暴露参数重命名：
 *        - Master 的 Volume  → 暴露 → Property Name 改为 "MasterVolume"
 *        - Music 的 Volume   → 暴露 → Property Name 改为 "MusicVolume"
 *        - SFX 的 Volume     → 暴露 → Property Name 改为 "SFXVolume"
 *        - Voice 的 Volume   → 暴露 → Property Name 改为 "VoiceVolume"
 *        - Ambient 的 Volume → 暴露 → Property Name 改为 "AmbientVolume"
 *   5. 回到 Hierarchy 的 AudioManager → 把 AudioMixer 和 5 个 AudioMixerGroup 拖到 Inspector
 *
 * AudioMixer 音量范围：
 *   -80dB = 完全静音
 *   -40dB = 约 1% 音量
 *     0dB = 100% 音量（AudioSource 自身的 volume 会叠加）
 *     6dB = 200% 音量
 */
