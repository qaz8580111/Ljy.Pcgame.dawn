/**
 * FpsSfxHost.cs
 * ------------------------------------------------------
 * FPS 音效播放宿主 —— 2D/3D 音源池（供 FpsSfx 静态门面使用）
 *
 * 设计：
 *   · 首次播放时由 FpsSfx 创建为 DontDestroyOnLoad 根对象，跨场景/跨回合常驻
 *   · 2D 池：第一人称开火/脚步/倒计时（无视空间位置）
 *   · 3D 池：僵尸死亡/人类感染/补给箱/BOT 枪声（线性衰减，min 4m / max 55m）
 *   · 音源按"是否正在播放"自动复用；池满时抢占剩余时间最短的尾音，
 *     音源数量恒定，不会随对局增长
 */

using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public sealed class FpsSfxHost : MonoBehaviour
    {
        private const int Max2DSources = 12;
        private const int Max3DSources = 16;

        private readonly List<AudioSource> _sources2D = new List<AudioSource>();
        private readonly List<AudioSource> _sources3D = new List<AudioSource>();

        // 【2026-12-06】10 秒倒计时是"一整段音频"，必须跟随游戏暂停一起暂停，
        // 否则 ESC 暂停时声音继续播会和倒计时读秒脱节。
        private AudioSource _countdownSource;
        private bool _countdownPaused;

        public void SetCountdownSource(AudioSource src)
        {
            _countdownSource = src;
            _countdownPaused = false;
        }

        public void StopCountdownSource()
        {
            if (_countdownSource != null) _countdownSource.Stop();
            _countdownSource = null;
            _countdownPaused = false;
        }

        private void Update()
        {
            // 脚步声切片到期收尾（独立声部，不参与通用池抢占）
            float now = Time.unscaledTime;
            for (int i = 0; i < _footstepVoices.Count; i++)
            {
                var v = _footstepVoices[i];
                if (v.src != null && v.src.isPlaying && now >= v.stopAt) v.src.Stop();
            }

            // 倒计时跟随暂停
            if (_countdownSource == null) return;
            bool paused = Time.timeScale <= 0.0001f;
            if (paused == _countdownPaused) return;

            _countdownPaused = paused;
            if (paused) _countdownSource.Pause();
            else _countdownSource.UnPause();
        }

        public AudioSource Play2D(AudioClip clip, float volume, float pitch)
        {
            AudioSource src = GetSource(_sources2D, Max2DSources, spatial: false);
            src.transform.position = transform.position;
            src.spatialBlend = 0f;
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Mathf.Clamp(pitch, 0.3f, 3f);
            src.loop = false;
            src.Play();
            return src;
        }

        // ================================================================
        // 【2026-12-06】脚步声专用声部池
        // 脚步素材是整段循环，需要"从随机起点播 0.32s 后截断"。不能用通用池 +
        // 协程收尾：通用池抢音源时会把声部改作他用，旧协程到点会把新声音剪断。
        // 这里用独立固定声部 + Update 到期 Stop，最多 9 路同时重叠（1 玩家 + 8 AI）。
        // ================================================================
        // 0 号声部专用于玩家自己的脚步（2D），1..8 号给 AI（3D）——
        // 尸潮时 AI 抢声部也不会把玩家自己的脚步声剪断
        private const int MaxFootstepVoices = 9;

        private sealed class FootstepVoice
        {
            public AudioSource src;
            public float stopAt;
        }

        private readonly List<FootstepVoice> _footstepVoices = new List<FootstepVoice>(MaxFootstepVoices);

        private AudioSource CreateFootstepSource()
        {
            var go = new GameObject("FootstepVoice");
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            return src;
        }

        public void PrewarmFootsteps()
        {
            while (_footstepVoices.Count < MaxFootstepVoices)
                _footstepVoices.Add(new FootstepVoice { src = CreateFootstepSource() });
        }

        /// <summary>播放一段脚步切片（人类玩家 2D / AI 3D 共用）</summary>
        public void PlayFootstepSlice(AudioClip clip, Vector3 position, bool spatial,
            float volume, float pitch, float startTime, float slice)
        {
            if (clip == null || slice <= 0f) return;
            if (_footstepVoices.Count == 0) PrewarmFootsteps();

            float now = Time.unscaledTime;
            FootstepVoice voice;

            if (!spatial)
            {
                // 玩家自己的脚步固定用 0 号声部
                voice = _footstepVoices[0];
                if (voice.src == null) voice.src = CreateFootstepSource();
                if (voice.src.isPlaying) voice.src.Stop();
            }
            else
            {
                voice = null;
                // 1) 已停播/已到期的 AI 声部优先
                for (int i = 1; i < _footstepVoices.Count; i++)
                {
                    var v = _footstepVoices[i];
                    if (v.src != null && (!v.src.isPlaying || now >= v.stopAt)) { voice = v; break; }
                }
                // 2) 未到上限就新建
                if (voice == null && _footstepVoices.Count < MaxFootstepVoices)
                {
                    voice = new FootstepVoice { src = CreateFootstepSource() };
                    _footstepVoices.Add(voice);
                }
                // 3) 全忙 —— 抢占 AI 声部里最早结束的那一路
                if (voice == null)
                {
                    voice = _footstepVoices[1];
                    for (int i = 2; i < _footstepVoices.Count; i++)
                        if (_footstepVoices[i].stopAt < voice.stopAt) voice = _footstepVoices[i];
                    if (voice.src != null) voice.src.Stop();
                }
            }

            AudioSource src = voice.src;
            src.transform.position = position;
            src.spatialBlend = spatial ? 1f : 0f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 3f;
            src.maxDistance = 35f;
            src.dopplerLevel = 0f;
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Mathf.Clamp(pitch, 0.3f, 3f);
            src.loop = false;
            src.time = Mathf.Clamp(startTime, 0f, Mathf.Max(0f, clip.length - 0.01f));
            src.Play();
            voice.stopAt = now + slice / Mathf.Max(0.3f, src.pitch);
        }

        public void Play3D(AudioClip clip, Vector3 position, float volume, float pitch)
        {
            AudioSource src = GetSource(_sources3D, Max3DSources, spatial: true);
            src.transform.position = position;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 4f;
            src.maxDistance = 55f;
            src.dopplerLevel = 0f;
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Mathf.Clamp(pitch, 0.3f, 3f);
            src.loop = false;
            src.Play();
        }

        /// <summary>
        /// 【2026-12-06 卡顿优化】预建全部音源 —— 首次播放不再 new GameObject + AddComponent。
        /// 感染爆发那一刻的第一次 3D 播放（感染/嘶吼/死亡）会一次性建音源，和模型首渲染叠加成尖峰。
        /// </summary>
        public void Prewarm()
        {
            EnsurePool(_sources2D, Max2DSources, spatial: false);
            EnsurePool(_sources3D, Max3DSources, spatial: true);
            PrewarmFootsteps();
        }

        private void EnsurePool(List<AudioSource> list, int max, bool spatial)
        {
            while (list.Count < max)
            {
                var go = new GameObject(spatial ? "Sfx3D" : "Sfx2D");
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                list.Add(src);
            }
        }

        private AudioSource GetSource(List<AudioSource> list, int max, bool spatial)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].isPlaying) return list[i];
            }

            if (list.Count >= max)
            {
                // 池满 —— 抢占剩余时间最短的那一个（最不重要的尾音）
                AudioSource victim = list[0];
                float shortest = float.MaxValue;
                for (int i = 0; i < list.Count; i++)
                {
                    AudioSource s = list[i];
                    if (s.clip == null) return s;
                    float remain = s.clip.length / Mathf.Max(0.01f, s.pitch) - s.time;
                    if (remain < shortest)
                    {
                        shortest = remain;
                        victim = s;
                    }
                }
                victim.Stop();
                return victim;
            }

            var go = new GameObject(spatial ? "Sfx3D" : "Sfx2D");
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            list.Add(src);
            return src;
        }
    }
}
