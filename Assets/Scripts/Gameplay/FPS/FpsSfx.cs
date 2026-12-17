/**
 * FpsSfx.cs
 * ------------------------------------------------------
 * 《曙光》FPS 模式音效入口 —— 真实枪声复用 + 缺失音效程序化生成
 *
 * 素材策略（与项目现有 MuzzleFxPool / ShellEjectPool / ZombieFx 的"零素材依赖"一致）：
 *   1. 枪械开火/换弹/近战：复用 Dawn 武器包自带的真实 WAV
 *      （AK47 / DESERT 两套素材；MP5/M3/AWP/M60 用同一素材做音高差异化）
 *   2. 脚步、僵尸死亡、人类感染、倒计时、补给箱、投掷破空、枪声兜底：
 *      运行时用 AudioClip.Create 合成，不依赖任何外部音频资源
 *   3. 2D 音效（第一人称开火/脚步）走独立音频池；世界事件（僵尸死亡/感染/箱子）
 *      走 3D 音频池，带距离衰减
 *   4. 音量跟随设置面板：masterVolume × sfxVolume × 静音开关
 *
 * 生命周期：首次调用音频时创建一个 DontDestroyOnLoad 的 [FpsSfx] 宿主，
 *   跨场景/跨回合常驻；音源池按播放完成自动复用，不会随对局增长。
 */

using UnityEngine;
using Dawn.Settings;

namespace Dawn.Gameplay.FPS
{
    public static class FpsSfx
    {
        private const int SampleRate = 44100;

        /// <summary>
        /// 10 秒倒计时素材的起播提前量 —— 实测报数声分布在 t≈0~10s，末尾约 0.5s 为尾音。
        /// 从剩余 10.3 秒起播，最后一个报数正好落在归零附近且尾音不会被换阶段切掉。
        /// </summary>
        private const float CountdownTenLeadSeconds = 10.3f;

        /// <summary>AI 脚步声最远可听距离 —— 尸潮期 30+ 单位同时迈步时，远处直接跳过避免声部被抢空</summary>
        private const float AiFootstepMaxDistance = 22f;

        // ================================================================
        // 真实素材路径（Resources 根 = Assets/Stories/Dawn/Art/Resources）
        // ================================================================
        private const string AkShoot1Path = "Dawn/Weapons/AK47/Sounds/G_SHOOT_AK47_1";
        private const string AkShoot2Path = "Dawn/Weapons/AK47/Sounds/G_SHOOT_AK47_2";
        private const string AkReloadPath = "Dawn/Weapons/AK47/Sounds/G_RELOAD_AK47";
        private const string KnifePath = "Dawn/Weapons/AK47/Sounds/KNIFE_ATTACK_AK47";
        private const string DeagleShootPath = "Dawn/Weapons/DESERT/Sounds/G_SHOOT_DEAGLE";
        private const string DeagleShoot1Path = "Dawn/Weapons/DESERT/Sounds/G_SHOOT_DEAGLE_1";
        private const string DeagleShoot2Path = "Dawn/Weapons/DESERT/Sounds/G_SHOOT_DEAGLE_2";
        private const string DeagleReloadPath = "Dawn/Weapons/DESERT/Sounds/G_RELOAD_DEAGLE";
        private const string ExplosionPath = "Dawn/Weapons/Throwables/Grenade_Mobile/Other/explosion_01";

        // 【2026-12-06 用户素材】Dawn 专属音效（Assets/Stories/Dawn/Art/Resources/Dawn/Sfx/）
        private const string CountdownTenPath = "Dawn/Sfx/10sec_countdown";   // 10 秒倒计时报数（约 11s）
        private const string FootstepLoopPath = "Dawn/Sfx/footsteps-loop";    // 脚步循环素材（约 4.6s，按步随机截取）
        private const string HelicopterPath = "Dawn/Sfx/helicopterraw";       // 补给箱投放直升机（约 3s）
        // 【2026-12-06 用户素材】切枪：原始 gun-cock.wav 前 1.56s 是近静音底噪，
        // 真正的拉栓/上膛瞬态在 1.56~2.06s，已按该区间截取为 gun-cock-cut.wav（0.5s，带淡入淡出）
        private const string GunCockPath = "Dawn/Sfx/gun-cock-cut";

        private static AudioClip _akShoot1, _akShoot2, _akReload, _knife;
        private static AudioClip _deagle0, _deagle1, _deagle2, _deagleReload, _explosion;
        private static bool _akLoaded, _deagleLoaded, _knifeLoaded, _explosionLoaded;

        private static AudioClip _countdownTen, _footstepLoop, _helicopter;
        private static bool _countdownTenLoaded, _footstepLoopLoaded, _helicopterLoaded;
        private static AudioClip _gunCock;
        private static bool _gunCockLoaded;
        private static AudioSource _countdownSource;   // 10 秒倒计时正在播放的音源（换阶段/回合结束可停）
        private static bool _countdownTenStarted;      // 本段倒计时是否已经起播（每段只播一次）

        // ================================================================
        // 程序化音效（首次使用时生成并缓存）
        // ================================================================
        private static AudioClip[] _footsteps;
        private static AudioClip _zombieDeath, _infection, _countdownTick, _countdownFinal;
        private static AudioClip _crateSpawn, _whoosh, _fallbackShot;
        private static AudioClip _fallbackWeaponSwitch;   // 真实切枪素材缺失时的程序化兜底

        private static FpsSfxHost _host;

        // 倒计时状态 —— 只在整数秒变化时响一次；换阶段/归零时复位
        private static int _lastCountdownSec = int.MinValue;
        private static bool _countdownWarmup;

        // ================================================================
        // 对外接口 —— 武器
        // ================================================================

        /// <summary>开火音效（第一人称 2D）—— 按武器类型选择素材/音高</summary>
        public static void PlayWeaponFire(WeaponBase weapon, bool heavyMelee = false)
        {
            if (weapon == null) return;

            switch (weapon.Kind)
            {
                case WeaponKind.Melee:
                    Play2D(KnifeClip(), 0.6f,
                        Random.Range(0.92f, 1.08f) * (heavyMelee ? 0.82f : 1f));
                    break;

                case WeaponKind.Pistol:
                    Play2D(PickDeagleShoot(), 0.72f, Random.Range(0.97f, 1.03f));
                    break;

                case WeaponKind.Smg:
                    // MP5：高射速，用 AK 素材提高音高并压低音量，避免连发糊成一片
                    Play2D(PickAkShoot(), 0.42f, 1.16f);
                    break;

                case WeaponKind.Shotgun:
                    Play2D(PickAkShoot(), 0.78f, 0.8f);
                    break;

                case WeaponKind.Sniper:
                    // AWP：低音高 + 更大音量，单发重炮感
                    Play2D(PickDeagleShoot(), 0.85f, 0.66f);
                    break;

                case WeaponKind.Lmg:
                    Play2D(PickAkShoot(), 0.6f, 0.9f);
                    break;

                case WeaponKind.Rifle:
                    Play2D(PickAkShoot(), 0.58f, Random.Range(0.97f, 1.03f));
                    break;

                default:
                    Play2D(PickAkShoot(), 0.58f, Random.Range(0.97f, 1.03f));
                    break;
            }
        }

        /// <summary>换弹音效（换弹开始时播放一次）</summary>
        public static void PlayReload(WeaponBase weapon)
        {
            if (weapon == null || weapon.IsMelee) return;

            if (weapon.Kind == WeaponKind.Pistol)
            {
                EnsureDeagleClips();
                Play2D(_deagleReload, 0.55f, 1f);
                return;
            }

            EnsureAkClips();
            switch (weapon.Kind)
            {
                case WeaponKind.Smg:
                    Play2D(_akReload, 0.42f, 1.12f);
                    break;
                case WeaponKind.Sniper:
                    Play2D(_akReload, 0.5f, 0.78f);
                    break;
                case WeaponKind.Shotgun:
                case WeaponKind.Lmg:
                    Play2D(_akReload, 0.55f, 0.86f);
                    break;
                default:
                    Play2D(_akReload, 0.5f, 1f);
                    break;
            }
        }

        /// <summary>投掷出手的破空声</summary>
        public static void PlayThrowWhoosh()
        {
            Play2D(WhooshClip, 0.45f, Random.Range(0.92f, 1.08f));
        }

        /// <summary>【2026-12-06】僵尸爪击破空声 —— 空挥也要有攻击反馈</summary>
        public static void PlayClawWhoosh()
        {
            Play2D(WhooshClip, 0.55f, Random.Range(0.72f, 0.86f));
        }

        /// <summary>投掷物在爆点引爆（手雷/闪光/烟雾/燃烧瓶差异化处理）</summary>
        public static void PlayThrowableExplosion(Vector3 position, ThrowableKind kind)
        {
            switch (kind)
            {
                case ThrowableKind.Frag:
                    Play3D(ExplosionClip(), position, 0.9f, Random.Range(0.95f, 1.05f));
                    break;
                case ThrowableKind.Flash:
                    Play3D(ExplosionClip(), position, 0.6f, 1.55f);
                    break;
                case ThrowableKind.Smoke:
                    Play3D(WhooshClip, position, 0.7f, 0.55f);
                    break;
                case ThrowableKind.Molotov:
                    Play3D(ExplosionClip(), position, 0.7f, 0.9f);
                    break;
            }
        }

        /// <summary>佣兵 BOT 开枪（3D 世界音）</summary>
        public static void PlayBotGunshot(Vector3 position)
        {
            Play3D(PickAkShoot(), position, 0.5f, Random.Range(0.94f, 1.06f));
        }

        /// <summary>切换武器 —— 短促的"咔-嗒"机械声（拔枪/收枪）</summary>
        public static void PlayWeaponSwitch()
        {
            Play2D(WeaponSwitchClip, 0.55f, Random.Range(0.95f, 1.06f));
        }

        // ================================================================
        // 对外接口 —— 脚步 / 僵尸 / 感染
        // ================================================================

        /// <summary>玩家脚步声 —— 蹲伏/行走/冲刺/僵尸形态音量与音高不同</summary>
        public static void PlayFootstep(bool crouched, bool sprinting, bool zombieForm)
        {
            // 脚步必须是"中高频瞬态"才听得见：单纯低频闷响在普通扬声器上几乎无声
            float volume = zombieForm ? 0.55f : (crouched ? 0.24f : (sprinting ? 0.5f : 0.36f));
            float pitch = Random.Range(0.96f, 1.04f) * (zombieForm ? 0.8f : 1f);

            // 【2026-12-06 用户素材】真实脚步循环：每步按随机起点截取约 0.32s 的一小段，
            // 保留游戏原有的"一步一响"节奏；素材缺失时退回旧的程序化 3 变体。
            AudioClip loop = FootstepLoopClip();
            if (loop != null)
            {
                PlayFootstepClip(loop, Vector3.zero, false, volume, pitch);
                return;
            }

            Play2D(FootstepClip(), volume, pitch);
        }

        /// <summary>
        /// AI（佣兵/僵尸）脚步声 —— 3D 世界音。超过 22m 直接跳过：
        /// 尸潮期几十个单位同时迈步，全播会把脚步专用声部占满并盖住枪声。
        /// </summary>
        public static void PlayFootstepAt(Vector3 position, bool zombieForm, float volumeScale = 1f)
        {
            FpsPlayerController listener = FpsPlayerController.Instance;
            if (listener != null)
            {
                Vector3 d = listener.transform.position - position;
                if (d.sqrMagnitude > AiFootstepMaxDistance * AiFootstepMaxDistance) return;
            }

            float volume = (zombieForm ? 0.4f : 0.28f) * volumeScale;
            float pitch = Random.Range(0.94f, 1.06f) * (zombieForm ? 0.8f : 1f);

            AudioClip loop = FootstepLoopClip();
            if (loop != null)
            {
                PlayFootstepClip(loop, position, true, volume, pitch);
                return;
            }

            Play3D(FootstepClip(), position, volume, pitch);
        }

        /// <summary>从整段脚步循环里随机截取一小段播放（人类 2D / AI 3D 共用）</summary>
        private static void PlayFootstepClip(AudioClip loop, Vector3 position, bool spatial,
            float volume, float pitch)
        {
            float v = volume * SfxVolume;
            if (v <= 0.0001f) return;

            const float slice = 0.32f;
            float maxStart = Mathf.Max(0f, loop.length - slice - 0.02f);
            float start = maxStart > 0f ? Random.Range(0f, maxStart) : 0f;
            Host.PlayFootstepSlice(loop, position, spatial, v, pitch, start, slice);
        }

        /// <summary>僵尸被击杀（3D 世界音；母体更低沉）</summary>
        public static void PlayZombieDeath(Vector3 position, bool mother)
        {
            Play3D(ZombieDeathClip, position, mother ? 0.95f : 0.75f,
                mother ? 0.78f : Random.Range(0.95f, 1.05f));
        }

        /// <summary>人类（BOT）被感染（3D 世界音）</summary>
        public static void PlayInfection(Vector3 position)
        {
            Play3D(InfectionClip, position, 0.8f, Random.Range(0.96f, 1.04f));
        }

        /// <summary>玩家本人被感染（第一人称 2D，音量更足）</summary>
        public static void PlayPlayerInfected()
        {
            Play2D(InfectionClip, 1f, 0.9f);
        }

        /// <summary>
        /// 补给箱投放提示 —— 优先直升机素材（2D 播报，保证无论箱子刷多远都能听见；
        /// 素材为立体声，2D 播放也避免 3D 空间化对立体声不生效的问题）。
        /// 素材缺失时退回旧的 3D 提示音。
        /// </summary>
        public static void PlayCrateSpawn(Vector3 position)
        {
            AudioClip helicopter = HelicopterClip();
            if (helicopter != null)
            {
                Play2D(helicopter, 0.85f, 1f);
                return;
            }
            Play3D(CrateClip, position, 0.85f, 1f);
        }

        // ================================================================
        // 对外接口 —— 倒计时
        // ================================================================

        /// <summary>
        /// 每帧调用 —— 进入最后 10 秒时播放一次完整的 10 秒倒计时素材（内含报数）；
        /// 素材缺失时退回旧的"最后 5/10 秒每秒滴答 + 归零长鸣"。
        /// </summary>
        public static void UpdateCountdown(float secondsLeft, bool warmup)
        {
            if (warmup != _countdownWarmup)
            {
                _countdownWarmup = warmup;
                _lastCountdownSec = int.MinValue;
                _countdownTenStarted = false;
                StopCountdown();          // 换阶段：上一段倒计时尾音立即收掉
            }

            if (secondsLeft < 0f)
            {
                _lastCountdownSec = int.MinValue;
                _countdownTenStarted = false;
                return;
            }

            int sec = Mathf.CeilToInt(secondsLeft);

            // ---- 真实 10 秒倒计时素材 ----
            AudioClip full = CountdownTenClip();
            if (full != null)
            {
                if (secondsLeft > CountdownTenLeadSeconds)
                {
                    _lastCountdownSec = sec;
                    _countdownTenStarted = false;   // 还没到最后 10 秒（新一段倒计时）
                    return;
                }
                if (secondsLeft > 0f && !_countdownTenStarted)
                {
                    StopCountdown();
                    _countdownSource = Play2D(full, 0.75f, 1f);
                    _countdownTenStarted = true;    // 每段倒计时只播一次
                    Host.SetCountdownSource(_countdownSource);   // 跟随 ESC 暂停一起暂停
                }
                _lastCountdownSec = sec;
                return;
            }

            // ---- 兜底：素材缺失 → 旧逻辑 ----
            int threshold = warmup ? 5 : 10;
            if (sec <= 0)
            {
                if (_lastCountdownSec > 0)
                    Play2D(CountdownFinalClip, 0.7f, warmup ? 0.9f : 0.7f);
                _lastCountdownSec = 0;
                return;
            }
            if (sec > threshold)
            {
                _lastCountdownSec = sec;
                return;
            }
            if (sec != _lastCountdownSec)
            {
                _lastCountdownSec = sec;
                Play2D(CountdownTickClip, 0.4f, warmup ? 1.1f : 0.82f);
            }
        }

        /// <summary>立即停止 10 秒倒计时音效（回合结束 / 换阶段 / 退出模式）</summary>
        public static void StopCountdown()
        {
            if (_host != null) _host.StopCountdownSource();
            _countdownSource = null;
            _countdownTenStarted = false;   // 下一回合（感染倒计时）可以重新起播
        }

        // ================================================================
        // 播放 / 音量
        // ================================================================

        private static FpsSfxHost Host
        {
            get
            {
                if (_host == null)
                {
                    _host = Object.FindObjectOfType<FpsSfxHost>();
                    if (_host == null)
                    {
                        var go = new GameObject("[FpsSfx]");
                        _host = go.AddComponent<FpsSfxHost>();
                        Object.DontDestroyOnLoad(go);
                    }
                }
                return _host;
            }
        }

        /// <summary>
        /// 【2026-12-05 卡顿优化】战斗音效预热 —— 在场景构建阶段主动创建宿主并合成/加载常用音效，
        /// 避免"感染爆发第一秒"才首次合成感染/死亡音效 + 首次创建音频池的尖峰。
        /// </summary>
        public static void Prewarm()
        {
            _ = Host;
            Host.Prewarm();   // 预建 2D/3D 音源池（首次播放不再 new AudioSource）
            _ = InfectionClip;
            _ = ZombieDeathClip;
            _ = CountdownTickClip;
            _ = CountdownFinalClip;
            _ = CrateClip;
            _ = WhooshClip;
            _ = FootstepClip();
            _ = FallbackShot;
            _ = WeaponSwitchClip;
            EnsureAkClips();
            EnsureDeagleClips();
            EnsureKnifeClip();
            _ = ExplosionClip();
            // 【2026-12-06 用户素材】Dawn 专属音效一并预热，避免首次倒计时/脚步/补给箱才读盘
            _ = CountdownTenClip();
            _ = FootstepLoopClip();
            _ = HelicopterClip();
        }

        /// <summary>设置面板的音效总音量（主音量 × 音效音量 × 静音）</summary>
        private static float SfxVolume
        {
            get
            {
                if (SettingsManager.Instance == null) return 1f;
                // 注意：AudioSettings 与 UnityEngine.AudioSettings 同名，必须全限定
                Dawn.Settings.AudioSettings a = SettingsManager.Current.audio;
                return Mathf.Clamp01(a.masterVolume) * (a.masterMuted ? 0f : 1f)
                    * Mathf.Clamp01(a.sfxVolume);
            }
        }

        private static AudioSource Play2D(AudioClip clip, float volume, float pitch = 1f)
        {
            if (clip == null) return null;
            float v = volume * SfxVolume;
            if (v <= 0.0001f) return null;
            return Host.Play2D(clip, v, pitch);
        }

        private static void Play3D(AudioClip clip, Vector3 position, float volume, float pitch = 1f)
        {
            if (clip == null) return;
            float v = volume * SfxVolume;
            if (v <= 0.0001f) return;
            Host.Play3D(clip, position, v, pitch);
        }

        // ================================================================
        // 真实素材加载
        // ================================================================

        private static void EnsureAkClips()
        {
            if (_akLoaded) return;
            _akLoaded = true;
            _akShoot1 = Resources.Load<AudioClip>(AkShoot1Path);
            _akShoot2 = Resources.Load<AudioClip>(AkShoot2Path);
            _akReload = Resources.Load<AudioClip>(AkReloadPath);
            if (_akShoot1 == null || _akShoot2 == null)
                Debug.LogWarning("[FpsSfx] AK47 枪声素材缺失，将使用程序化枪声兜底");
        }

        private static void EnsureDeagleClips()
        {
            if (_deagleLoaded) return;
            _deagleLoaded = true;
            _deagle0 = Resources.Load<AudioClip>(DeagleShootPath);
            _deagle1 = Resources.Load<AudioClip>(DeagleShoot1Path);
            _deagle2 = Resources.Load<AudioClip>(DeagleShoot2Path);
            _deagleReload = Resources.Load<AudioClip>(DeagleReloadPath);
        }

        private static void EnsureKnifeClip()
        {
            if (_knifeLoaded) return;
            _knifeLoaded = true;
            _knife = Resources.Load<AudioClip>(KnifePath);
        }

        // ---- 【2026-12-06 用户素材】Dawn 专属音效加载（缺失时各调用点自动回退旧音效） ----

        private static AudioClip CountdownTenClip()
        {
            if (!_countdownTenLoaded)
            {
                _countdownTenLoaded = true;
                _countdownTen = Resources.Load<AudioClip>(CountdownTenPath);
                if (_countdownTen == null)
                    Debug.LogWarning("[FpsSfx] 倒计时音效缺失: Resources/" + CountdownTenPath + "（已回退旧滴答音）");
            }
            return _countdownTen;
        }

        private static AudioClip FootstepLoopClip()
        {
            if (!_footstepLoopLoaded)
            {
                _footstepLoopLoaded = true;
                _footstepLoop = Resources.Load<AudioClip>(FootstepLoopPath);
                if (_footstepLoop == null)
                    Debug.LogWarning("[FpsSfx] 脚步音效缺失: Resources/" + FootstepLoopPath + "（已回退程序化脚步）");
            }
            return _footstepLoop;
        }

        private static AudioClip HelicopterClip()
        {
            if (!_helicopterLoaded)
            {
                _helicopterLoaded = true;
                _helicopter = Resources.Load<AudioClip>(HelicopterPath);
                if (_helicopter == null)
                    Debug.LogWarning("[FpsSfx] 直升机音效缺失: Resources/" + HelicopterPath + "（已回退旧补给箱提示音）");
                else
                    Debug.Log($"[FpsSfx] ✅ 直升机音效已加载: {HelicopterPath}（{_helicopter.length:0.0}s，补给箱投放时 2D 播报）");
            }
            return _helicopter;
        }

        private static AudioClip PickAkShoot()
        {
            EnsureAkClips();
            if (_akShoot1 == null && _akShoot2 == null) return FallbackShot;
            if (_akShoot1 == null) return _akShoot2;
            if (_akShoot2 == null) return _akShoot1;
            return Random.value < 0.5f ? _akShoot1 : _akShoot2;
        }

        private static AudioClip PickDeagleShoot()
        {
            EnsureDeagleClips();
            int pick = Random.Range(0, 3);
            AudioClip c = pick == 0 ? _deagle0 : (pick == 1 ? _deagle1 : _deagle2);
            if (c != null) return c;
            // 三发素材都缺时退回任意一把已加载的
            if (_deagle0 != null) return _deagle0;
            if (_deagle1 != null) return _deagle1;
            if (_deagle2 != null) return _deagle2;
            return FallbackShot;
        }

        private static AudioClip KnifeClip()
        {
            EnsureKnifeClip();
            return _knife != null ? _knife : FallbackShot;
        }

        private static AudioClip ExplosionClip()
        {
            if (!_explosionLoaded)
            {
                _explosionLoaded = true;
                _explosion = Resources.Load<AudioClip>(ExplosionPath);
            }
            return _explosion != null ? _explosion : FallbackShot;
        }

        // ================================================================
        // 程序化音效生成
        // ================================================================

        private static AudioClip FootstepClip()
        {
            if (_footsteps == null)
            {
                _footsteps = new AudioClip[3];
                for (int i = 0; i < _footsteps.Length; i++) _footsteps[i] = BuildFootstep(i);
            }
            return _footsteps[Random.Range(0, _footsteps.Length)];
        }

        private static AudioClip ZombieDeathClip
        {
            get
            {
                if (_zombieDeath == null) _zombieDeath = BuildZombieDeath();
                return _zombieDeath;
            }
        }

        private static AudioClip InfectionClip
        {
            get
            {
                if (_infection == null) _infection = BuildInfection();
                return _infection;
            }
        }

        private static AudioClip CountdownTickClip
        {
            get
            {
                if (_countdownTick == null) _countdownTick = BuildCountdownTick();
                return _countdownTick;
            }
        }

        private static AudioClip CountdownFinalClip
        {
            get
            {
                if (_countdownFinal == null) _countdownFinal = BuildCountdownFinal();
                return _countdownFinal;
            }
        }

        private static AudioClip CrateClip
        {
            get
            {
                if (_crateSpawn == null) _crateSpawn = BuildCrateSpawn();
                return _crateSpawn;
            }
        }

        private static AudioClip WhooshClip
        {
            get
            {
                if (_whoosh == null) _whoosh = BuildWhoosh();
                return _whoosh;
            }
        }

        private static AudioClip FallbackShot
        {
            get
            {
                if (_fallbackShot == null) _fallbackShot = BuildFallbackShot();
                return _fallbackShot;
            }
        }

        private static AudioClip WeaponSwitchClip
        {
            get
            {
                // 【2026-12-06 用户素材】优先使用真实的拉栓/上膛声（gun-cock-cut.wav，0.5s），
                // 素材缺失时才回退旧的程序化"咔-嗒"。
                if (!_gunCockLoaded)
                {
                    _gunCockLoaded = true;
                    _gunCock = Resources.Load<AudioClip>(GunCockPath);
                    if (_gunCock == null)
                        Debug.LogWarning("[FpsSfx] 切枪音效缺失: Resources/" + GunCockPath + "（已回退程序化切枪声）");
                    else
                        Debug.Log($"[FpsSfx] ✅ 切枪音效已加载: {GunCockPath}（{_gunCock.length:0.00}s）");
                }
                if (_gunCock != null) return _gunCock;

                if (_fallbackWeaponSwitch == null) _fallbackWeaponSwitch = BuildWeaponSwitch();
                return _fallbackWeaponSwitch;
            }
        }

        /// <summary>脚步：低频闷响 + 中高频鞋底瞬态（3 个变体，避免重复感）</summary>
        private static AudioClip BuildFootstep(int variant)
        {
            float duration = 0.14f + variant * 0.012f;
            int n = Mathf.Max(16, Mathf.RoundToInt(SampleRate * duration));
            var data = new float[n];
            var rng = new System.Random(7001 + variant * 131);
            float low = 0f;
            float baseFreq = 108f + variant * 18f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // 一阶低通 → 低频 body；white - low = 高通成分（鞋底/碎屑的清脆瞬态）
                low = low * 0.62f + white * 0.38f;
                float high = white - low;

                float thump = Mathf.Sin(2f * Mathf.PI * (baseFreq - 35f * t) * t);
                float body = low * Mathf.Exp(-38f * t);
                float crisp = high * Mathf.Exp(-52f * t);
                // 中频"踏"声共振 —— 保证手机/笔记本扬声器也能听到
                float tap = Mathf.Sin(2f * Mathf.PI * (900f + variant * 120f) * t) * Mathf.Exp(-70f * t);

                data[i] = thump * Mathf.Exp(-26f * t) * 0.5f
                    + body * 0.55f
                    + crisp * 0.8f
                    + tap * 0.35f;
            }

            NormalizeAndFade(data, 0.92f);
            return MakeClip("FpsFootstep" + variant, data);
        }

        /// <summary>僵尸死亡：低频嘶吼（下滑音高 + 粗糙谐波 + 噪声）</summary>
        private static AudioClip BuildZombieDeath()
        {
            float duration = 0.95f;
            int n = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[n];
            var rng = new System.Random(90210);
            float phase = 0f;
            float low = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float f = Mathf.Lerp(155f, 48f, Mathf.Clamp01(t / 0.7f));
                phase += 2f * Mathf.PI * f / SampleRate;

                float growl = Mathf.Sin(phase) * 0.6f
                    + Mathf.Sin(phase * 2.01f) * 0.25f
                    + Mathf.Sin(phase * 3.03f) * 0.12f;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low = low * 0.85f + white * 0.15f;
                float noise = low * (0.35f + 0.25f * Mathf.Sin(2f * Mathf.PI * 7f * t));

                float env = Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-2.6f * t);
                data[i] = (growl + noise) * env * 0.7f;
            }

            NormalizeAndFade(data, 0.8f);
            return MakeClip("FpsZombieDeath", data);
        }

        /// <summary>人类感染：下滑尖啸 + 低频冲击（恐怖片感染 sting）</summary>
        private static AudioClip BuildInfection()
        {
            float duration = 1.35f;
            int n = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[n];
            var rng = new System.Random(31337);
            float phase = 0f;
            float low = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float k = Mathf.Clamp01(t / duration);
                float f = Mathf.Lerp(760f, 90f, k) * (1f + 0.03f * Mathf.Sin(2f * Mathf.PI * 6f * t));
                phase += 2f * Mathf.PI * f / SampleRate;

                float tone = Mathf.Sin(phase) * 0.45f + Mathf.Sin(phase * 2.01f) * 0.18f;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low = low * 0.82f + white * 0.18f;
                float noise = low * 0.25f;

                float sub = Mathf.Sin(2f * Mathf.PI * 55f * t) * Mathf.Exp(-4f * t) * 0.5f;
                float env = Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-2.2f * t);
                data[i] = (tone + noise + sub) * env;
            }

            NormalizeAndFade(data, 0.85f);
            return MakeClip("FpsInfection", data);
        }

        /// <summary>倒计时滴答：短促高频提示音</summary>
        private static AudioClip BuildCountdownTick()
        {
            float duration = 0.09f;
            int n = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Clamp01(t / 0.003f) * Mathf.Exp(-38f * t);
                data[i] = Mathf.Sin(2f * Mathf.PI * 1050f * t) * env * 0.7f;
            }

            FadeEdges(data);
            return MakeClip("FpsCountdownTick", data);
        }

        /// <summary>倒计时归零：上扬警报长鸣</summary>
        private static AudioClip BuildCountdownFinal()
        {
            float duration = 0.6f;
            int n = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float k = Mathf.Clamp01(t / duration);
                float f = Mathf.Lerp(600f, 1100f, k);
                float tremolo = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 10f * t);
                float env = Mathf.Clamp01(t / 0.01f) * Mathf.Exp(-3f * t);
                data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * tremolo * env * 0.75f;
            }

            FadeEdges(data);
            return MakeClip("FpsCountdownFinal", data);
        }

        /// <summary>补给箱出现：三音上行提示（880 → 1174 → 1568）</summary>
        private static AudioClip BuildCrateSpawn()
        {
            float duration = 0.9f;
            int n = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float noteStart;
                float freq;
                if (t < 0.3f) { noteStart = 0f; freq = 880f; }
                else if (t < 0.6f) { noteStart = 0.3f; freq = 1174.7f; }
                else { noteStart = 0.6f; freq = 1568f; }

                float local = t - noteStart;
                float env = Mathf.Clamp01(local / 0.005f) * Mathf.Exp(-6f * local);
                data[i] = (Mathf.Sin(2f * Mathf.PI * freq * t)
                    + 0.3f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t)) * env * 0.38f;
            }

            FadeEdges(data);
            return MakeClip("FpsCrateSpawn", data);
        }

        /// <summary>投掷破空/烟幕：带包络的低通噪声</summary>
        private static AudioClip BuildWhoosh()
        {
            float duration = 0.3f;
            int n = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[n];
            var rng = new System.Random(4242);
            float low = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low = low * 0.88f + white * 0.12f;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / duration));
                data[i] = low * env * 0.9f;
            }

            NormalizeAndFade(data, 0.85f);
            return MakeClip("FpsWhoosh", data);
        }

        /// <summary>枪声兜底：素材缺失时也能听到"砰"（噪声爆点 + 低频下坠）</summary>
        private static AudioClip BuildFallbackShot()
        {
            float duration = 0.22f;
            int n = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[n];
            var rng = new System.Random(8080);
            float low = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low = low * 0.6f + white * 0.4f;
                float bang = low * Mathf.Exp(-18f * t);
                float thump = Mathf.Sin(2f * Mathf.PI * (95f - 180f * t) * t) * Mathf.Exp(-14f * t);
                data[i] = bang * 0.8f + thump * 0.5f;
            }

            NormalizeAndFade(data, 0.9f);
            return MakeClip("FpsFallbackShot", data);
        }

        /// <summary>切枪：两声金属"咔-嗒"（第 0.10s 第二下，音高略高），带一点衣物摩擦噪声</summary>
        private static AudioClip BuildWeaponSwitch()
        {
            float duration = 0.26f;
            int n = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[n];
            var rng = new System.Random(24680);
            float low = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low = low * 0.72f + white * 0.28f;
                float high = white - low;

                // 第一下：收枪 / 解除握持
                float click1 = (high * Mathf.Exp(-60f * t) * 0.9f
                    + Mathf.Sin(2f * Mathf.PI * 2100f * t) * Mathf.Exp(-55f * t) * 0.5f);
                // 第二下：拔枪 / 上膛到位（0.10s 起）
                float t2 = t - 0.10f;
                float click2 = 0f;
                if (t2 >= 0f)
                {
                    click2 = high * Mathf.Exp(-55f * t2) * 0.85f
                        + Mathf.Sin(2f * Mathf.PI * 2650f * t2) * Mathf.Exp(-48f * t2) * 0.45f;
                }
                // 衣物/枪身摩擦底噪
                float rustle = low * 0.12f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / duration));

                data[i] = click1 + click2 + rustle;
            }

            NormalizeAndFade(data, 0.85f);
            return MakeClip("FpsWeaponSwitch", data);
        }

        // ================================================================
        // 波形工具
        // ================================================================

        private static AudioClip MakeClip(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>峰值归一化 + 首尾淡入淡出（防爆音/点击声）</summary>
        private static void NormalizeAndFade(float[] data, float peak)
        {
            float max = 0.0001f;
            for (int i = 0; i < data.Length; i++)
            {
                float a = Mathf.Abs(data[i]);
                if (a > max) max = a;
            }
            float scale = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i] * scale, -1f, 1f);
            FadeEdges(data);
        }

        private static void FadeEdges(float[] data)
        {
            int fade = Mathf.Min(Mathf.RoundToInt(SampleRate * 0.002f), data.Length / 4);
            for (int i = 0; i < fade; i++)
            {
                float k = (float)i / fade;
                data[i] *= k;
                data[data.Length - 1 - i] *= k;
            }
        }
    }
}
