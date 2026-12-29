using System;
using Dawn.Settings;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public static class FpsSfx
	{
		private const int SampleRate = 44100;

		private const float CountdownTenLeadSeconds = 10.3f;

		private const float AiFootstepMaxDistance = 22f;

		private const string AkShoot1Path = "Dawn/Weapons/AK47/Sounds/G_SHOOT_AK47_1";

		private const string AkShoot2Path = "Dawn/Weapons/AK47/Sounds/G_SHOOT_AK47_2";

		private const string AkReloadPath = "Dawn/Weapons/AK47/Sounds/G_RELOAD_AK47";

		private const string KnifePath = "Dawn/Weapons/AK47/Sounds/KNIFE_ATTACK_AK47";

		private const string DeagleShootPath = "Dawn/Weapons/DESERT/Sounds/G_SHOOT_DEAGLE";

		private const string DeagleShoot1Path = "Dawn/Weapons/DESERT/Sounds/G_SHOOT_DEAGLE_1";

		private const string DeagleShoot2Path = "Dawn/Weapons/DESERT/Sounds/G_SHOOT_DEAGLE_2";

		private const string DeagleReloadPath = "Dawn/Weapons/DESERT/Sounds/G_RELOAD_DEAGLE";

		private const string ExplosionPath = "Dawn/Weapons/Throwables/Grenade_Mobile/Other/explosion_01";

		private const string CountdownTenPath = "Dawn/Sfx/10sec_countdown";

		private const string FootstepLoopPath = "Dawn/Sfx/footsteps-loop";

		private const string HelicopterPath = "Dawn/Sfx/helicopterraw";

		private const string GunCockPath = "Dawn/Sfx/gun-cock-cut";

		private static AudioClip _akShoot1;

		private static AudioClip _akShoot2;

		private static AudioClip _akReload;

		private static AudioClip _knife;

		private static AudioClip _deagle0;

		private static AudioClip _deagle1;

		private static AudioClip _deagle2;

		private static AudioClip _deagleReload;

		private static AudioClip _explosion;

		private static bool _akLoaded;

		private static bool _deagleLoaded;

		private static bool _knifeLoaded;

		private static bool _explosionLoaded;

		private static AudioClip _countdownTen;

		private static AudioClip _footstepLoop;

		private static AudioClip _helicopter;

		private static bool _countdownTenLoaded;

		private static bool _footstepLoopLoaded;

		private static bool _helicopterLoaded;

		private static AudioClip _gunCock;

		private static bool _gunCockLoaded;

		private static AudioSource _countdownSource;

		private static bool _countdownTenStarted;

		private static AudioClip[] _footsteps;

		private static AudioClip _zombieDeath;

		private static AudioClip _infection;

		private static AudioClip _countdownTick;

		private static AudioClip _countdownFinal;

		private static AudioClip _crateSpawn;

		private static AudioClip _whoosh;

		private static AudioClip _fallbackShot;

		private static AudioClip _fallbackWeaponSwitch;

		private static AudioClip _levelUp;

		private static FpsSfxHost _host;

		private static int _lastCountdownSec = int.MinValue;

		private static bool _countdownWarmup;

		private static FpsSfxHost Host
		{
			get
			{
				if (_host == null)
				{
					_host = UnityEngine.Object.FindObjectOfType<FpsSfxHost>();
					if (_host == null)
					{
						GameObject gameObject = new GameObject("[FpsSfx]");
						_host = gameObject.AddComponent<FpsSfxHost>();
						UnityEngine.Object.DontDestroyOnLoad(gameObject);
					}
				}
				return _host;
			}
		}

		private static float SfxVolume
		{
			get
			{
				if (SettingsManager.Instance == null)
				{
					return 1f;
				}
				Dawn.Settings.AudioSettings audio = SettingsManager.Current.audio;
				return Mathf.Clamp01(audio.masterVolume) * (audio.masterMuted ? 0f : 1f) * Mathf.Clamp01(audio.sfxVolume);
			}
		}

		private static AudioClip ZombieDeathClip
		{
			get
			{
				if (_zombieDeath == null)
				{
					_zombieDeath = BuildZombieDeath();
				}
				return _zombieDeath;
			}
		}

		private static AudioClip InfectionClip
		{
			get
			{
				if (_infection == null)
				{
					_infection = BuildInfection();
				}
				return _infection;
			}
		}

		private static AudioClip CountdownTickClip
		{
			get
			{
				if (_countdownTick == null)
				{
					_countdownTick = BuildCountdownTick();
				}
				return _countdownTick;
			}
		}

		private static AudioClip CountdownFinalClip
		{
			get
			{
				if (_countdownFinal == null)
				{
					_countdownFinal = BuildCountdownFinal();
				}
				return _countdownFinal;
			}
		}

		private static AudioClip CrateClip
		{
			get
			{
				if (_crateSpawn == null)
				{
					_crateSpawn = BuildCrateSpawn();
				}
				return _crateSpawn;
			}
		}

		private static AudioClip WhooshClip
		{
			get
			{
				if (_whoosh == null)
				{
					_whoosh = BuildWhoosh();
				}
				return _whoosh;
			}
		}

		private static AudioClip FallbackShot
		{
			get
			{
				if (_fallbackShot == null)
				{
					_fallbackShot = BuildFallbackShot();
				}
				return _fallbackShot;
			}
		}

		private static AudioClip LevelUpClip
		{
			get
			{
				if (_levelUp == null)
				{
					_levelUp = BuildLevelUp();
				}
				return _levelUp;
			}
		}

		private static AudioClip WeaponSwitchClip
		{
			get
			{
				if (!_gunCockLoaded)
				{
					_gunCockLoaded = true;
					_gunCock = Resources.Load<AudioClip>("Dawn/Sfx/gun-cock-cut");
					if (_gunCock == null)
					{
						Debug.LogWarning("[FpsSfx] 切枪音效缺失: Resources/Dawn/Sfx/gun-cock-cut（已回退程序化切枪声）");
					}
					else
					{
						Debug.Log(string.Format("[FpsSfx] ✅ 切枪音效已加载: {0}（{1:0.00}s）", "Dawn/Sfx/gun-cock-cut", _gunCock.length));
					}
				}
				if (_gunCock != null)
				{
					return _gunCock;
				}
				if (_fallbackWeaponSwitch == null)
				{
					_fallbackWeaponSwitch = BuildWeaponSwitch();
				}
				return _fallbackWeaponSwitch;
			}
		}

		public static void PlayWeaponFire(WeaponBase weapon, bool heavyMelee = false)
		{
			if (weapon != null)
			{
				switch (weapon.Kind)
				{
				case WeaponKind.Melee:
					Play2D(KnifeClip(), 0.6f, UnityEngine.Random.Range(0.92f, 1.08f) * (heavyMelee ? 0.82f : 1f));
					break;
				case WeaponKind.Pistol:
					Play2D(PickDeagleShoot(), 0.72f, UnityEngine.Random.Range(0.97f, 1.03f));
					break;
				case WeaponKind.Smg:
					Play2D(PickAkShoot(), 0.42f, 1.16f);
					break;
				case WeaponKind.Shotgun:
					Play2D(PickAkShoot(), 0.78f, 0.8f);
					break;
				case WeaponKind.Sniper:
					Play2D(PickDeagleShoot(), 0.85f, 0.66f);
					break;
				case WeaponKind.Lmg:
					Play2D(PickAkShoot(), 0.6f, 0.9f);
					break;
				case WeaponKind.Rifle:
					Play2D(PickAkShoot(), 0.58f, UnityEngine.Random.Range(0.97f, 1.03f));
					break;
				default:
					Play2D(PickAkShoot(), 0.58f, UnityEngine.Random.Range(0.97f, 1.03f));
					break;
				}
			}
		}

		public static void PlayReload(WeaponBase weapon)
		{
			if (weapon == null || weapon.IsMelee)
			{
				return;
			}
			if (weapon.Kind == WeaponKind.Pistol)
			{
				EnsureDeagleClips();
				Play2D(_deagleReload, 0.55f);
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
				Play2D(_akReload, 0.5f);
				break;
			}
		}

		public static void PlayCustom2D(AudioClip clip, float volume = 1f, float pitch = 1f)
		{
			Play2D(clip, volume, pitch);
		}

		public static void PlayCustom3D(AudioClip clip, Vector3 position, float volume = 1f, float pitch = 1f)
		{
			Play3D(clip, position, volume, pitch);
		}

		public static void PlayThrowWhoosh()
		{
			Play2D(WhooshClip, 0.45f, UnityEngine.Random.Range(0.92f, 1.08f));
		}

		public static void PlayClawWhoosh()
		{
			Play2D(WhooshClip, 0.55f, UnityEngine.Random.Range(0.72f, 0.86f));
		}

		public static void PlayThrowableExplosion(Vector3 position, ThrowableKind kind)
		{
			switch (kind)
			{
			case ThrowableKind.Frag:
				Play3D(ExplosionClip(), position, 0.9f, UnityEngine.Random.Range(0.95f, 1.05f));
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

		public static void PlayBotGunshot(Vector3 position)
		{
			Play3D(PickAkShoot(), position, 0.5f, UnityEngine.Random.Range(0.94f, 1.06f));
		}

		public static void PlayWeaponSwitch()
		{
			Play2D(WeaponSwitchClip, 0.55f, UnityEngine.Random.Range(0.95f, 1.06f));
		}

		public static void PlayFootstep(bool crouched, bool sprinting, bool zombieForm)
		{
			float volume = (zombieForm ? 0.55f : (crouched ? 0.24f : (sprinting ? 0.5f : 0.36f)));
			float pitch = UnityEngine.Random.Range(0.96f, 1.04f) * (zombieForm ? 0.8f : 1f);
			AudioClip audioClip = FootstepLoopClip();
			if (audioClip != null)
			{
				PlayFootstepClip(audioClip, Vector3.zero, spatial: false, volume, pitch);
			}
			else
			{
				Play2D(FootstepClip(), volume, pitch);
			}
		}

		public static void PlayFootstepAt(Vector3 position, bool zombieForm, float volumeScale = 1f)
		{
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (!(instance != null) || !((instance.transform.position - position).sqrMagnitude > 484f))
			{
				float volume = (zombieForm ? 0.4f : 0.28f) * volumeScale;
				float pitch = UnityEngine.Random.Range(0.94f, 1.06f) * (zombieForm ? 0.8f : 1f);
				AudioClip audioClip = FootstepLoopClip();
				if (audioClip != null)
				{
					PlayFootstepClip(audioClip, position, spatial: true, volume, pitch);
				}
				else
				{
					Play3D(FootstepClip(), position, volume, pitch);
				}
			}
		}

		private static void PlayFootstepClip(AudioClip loop, Vector3 position, bool spatial, float volume, float pitch)
		{
			float num = volume * SfxVolume;
			if (!(num <= 0.0001f))
			{
				float num2 = Mathf.Max(0f, loop.length - 0.32f - 0.02f);
				float startTime = ((num2 > 0f) ? UnityEngine.Random.Range(0f, num2) : 0f);
				Host.PlayFootstepSlice(loop, position, spatial, num, pitch, startTime, 0.32f);
			}
		}

		public static void PlayZombieDeath(Vector3 position, bool mother)
		{
			Play3D(ZombieDeathClip, position, mother ? 0.95f : 0.75f, mother ? 0.78f : UnityEngine.Random.Range(0.95f, 1.05f));
		}

		public static void PlayInfection(Vector3 position)
		{
			Play3D(InfectionClip, position, 0.8f, UnityEngine.Random.Range(0.96f, 1.04f));
		}

		public static void PlayPlayerInfected()
		{
			Play2D(InfectionClip, 1f, 0.9f);
		}

		public static void PlayLevelUp()
		{
			Play2D(LevelUpClip, 0.85f);
		}

		public static void PlayCrateSpawn(Vector3 position)
		{
			AudioClip audioClip = HelicopterClip();
			if (audioClip != null)
			{
				Play2D(audioClip, 0.85f);
			}
			else
			{
				Play3D(CrateClip, position, 0.85f);
			}
		}

		public static void UpdateCountdown(float secondsLeft, bool warmup)
		{
			if (warmup != _countdownWarmup)
			{
				_countdownWarmup = warmup;
				_lastCountdownSec = int.MinValue;
				_countdownTenStarted = false;
				StopCountdown();
			}
			if (secondsLeft < 0f)
			{
				_lastCountdownSec = int.MinValue;
				_countdownTenStarted = false;
				return;
			}
			int num = Mathf.CeilToInt(secondsLeft);
			AudioClip audioClip = CountdownTenClip();
			if (audioClip != null)
			{
				if (secondsLeft > 10.3f)
				{
					_lastCountdownSec = num;
					_countdownTenStarted = false;
					return;
				}
				if (secondsLeft > 0f && !_countdownTenStarted)
				{
					StopCountdown();
					_countdownSource = Play2D(audioClip, 0.75f);
					_countdownTenStarted = true;
					Host.SetCountdownSource(_countdownSource);
				}
				_lastCountdownSec = num;
				return;
			}
			int num2 = (warmup ? 5 : 10);
			if (num <= 0)
			{
				if (_lastCountdownSec > 0)
				{
					Play2D(CountdownFinalClip, 0.7f, warmup ? 0.9f : 0.7f);
				}
				_lastCountdownSec = 0;
			}
			else if (num > num2)
			{
				_lastCountdownSec = num;
			}
			else if (num != _lastCountdownSec)
			{
				_lastCountdownSec = num;
				Play2D(CountdownTickClip, 0.4f, warmup ? 1.1f : 0.82f);
			}
		}

		public static void StopCountdown()
		{
			if (_host != null)
			{
				_host.StopCountdownSource();
			}
			_countdownSource = null;
			_countdownTenStarted = false;
		}

		public static void Prewarm()
		{
			_ = Host;
			Host.Prewarm();
			_ = InfectionClip;
			_ = ZombieDeathClip;
			_ = CountdownTickClip;
			_ = CountdownFinalClip;
			_ = CrateClip;
			_ = WhooshClip;
			FootstepClip();
			_ = FallbackShot;
			_ = WeaponSwitchClip;
			EnsureAkClips();
			EnsureDeagleClips();
			EnsureKnifeClip();
			ExplosionClip();
			CountdownTenClip();
			FootstepLoopClip();
			HelicopterClip();
		}

		private static AudioSource Play2D(AudioClip clip, float volume, float pitch = 1f)
		{
			if (clip == null)
			{
				return null;
			}
			float num = volume * SfxVolume;
			if (num <= 0.0001f)
			{
				return null;
			}
			return Host.Play2D(clip, num, pitch);
		}

		private static void Play3D(AudioClip clip, Vector3 position, float volume, float pitch = 1f)
		{
			if (!(clip == null))
			{
				float num = volume * SfxVolume;
				if (!(num <= 0.0001f))
				{
					Host.Play3D(clip, position, num, pitch);
				}
			}
		}

		private static void EnsureAkClips()
		{
			if (!_akLoaded)
			{
				_akLoaded = true;
				_akShoot1 = Resources.Load<AudioClip>("Dawn/Weapons/AK47/Sounds/G_SHOOT_AK47_1");
				_akShoot2 = Resources.Load<AudioClip>("Dawn/Weapons/AK47/Sounds/G_SHOOT_AK47_2");
				_akReload = Resources.Load<AudioClip>("Dawn/Weapons/AK47/Sounds/G_RELOAD_AK47");
				if (_akShoot1 == null || _akShoot2 == null)
				{
					Debug.LogWarning("[FpsSfx] AK47 枪声素材缺失，将使用程序化枪声兜底");
				}
			}
		}

		private static void EnsureDeagleClips()
		{
			if (!_deagleLoaded)
			{
				_deagleLoaded = true;
				_deagle0 = Resources.Load<AudioClip>("Dawn/Weapons/DESERT/Sounds/G_SHOOT_DEAGLE");
				_deagle1 = Resources.Load<AudioClip>("Dawn/Weapons/DESERT/Sounds/G_SHOOT_DEAGLE_1");
				_deagle2 = Resources.Load<AudioClip>("Dawn/Weapons/DESERT/Sounds/G_SHOOT_DEAGLE_2");
				_deagleReload = Resources.Load<AudioClip>("Dawn/Weapons/DESERT/Sounds/G_RELOAD_DEAGLE");
			}
		}

		private static void EnsureKnifeClip()
		{
			if (!_knifeLoaded)
			{
				_knifeLoaded = true;
				_knife = Resources.Load<AudioClip>("Dawn/Weapons/AK47/Sounds/KNIFE_ATTACK_AK47");
			}
		}

		private static AudioClip CountdownTenClip()
		{
			if (!_countdownTenLoaded)
			{
				_countdownTenLoaded = true;
				_countdownTen = Resources.Load<AudioClip>("Dawn/Sfx/10sec_countdown");
				if (_countdownTen == null)
				{
					Debug.LogWarning("[FpsSfx] 倒计时音效缺失: Resources/Dawn/Sfx/10sec_countdown（已回退旧滴答音）");
				}
			}
			return _countdownTen;
		}

		private static AudioClip FootstepLoopClip()
		{
			if (!_footstepLoopLoaded)
			{
				_footstepLoopLoaded = true;
				_footstepLoop = Resources.Load<AudioClip>("Dawn/Sfx/footsteps-loop");
				if (_footstepLoop == null)
				{
					Debug.LogWarning("[FpsSfx] 脚步音效缺失: Resources/Dawn/Sfx/footsteps-loop（已回退程序化脚步）");
				}
			}
			return _footstepLoop;
		}

		private static AudioClip HelicopterClip()
		{
			if (!_helicopterLoaded)
			{
				_helicopterLoaded = true;
				_helicopter = Resources.Load<AudioClip>("Dawn/Sfx/helicopterraw");
				if (_helicopter == null)
				{
					Debug.LogWarning("[FpsSfx] 直升机音效缺失: Resources/Dawn/Sfx/helicopterraw（已回退旧补给箱提示音）");
				}
				else
				{
					Debug.Log(string.Format("[FpsSfx] ✅ 直升机音效已加载: {0}（{1:0.0}s，补给箱投放时 2D 播报）", "Dawn/Sfx/helicopterraw", _helicopter.length));
				}
			}
			return _helicopter;
		}

		private static AudioClip PickAkShoot()
		{
			EnsureAkClips();
			if (_akShoot1 == null && _akShoot2 == null)
			{
				return FallbackShot;
			}
			if (_akShoot1 == null)
			{
				return _akShoot2;
			}
			if (_akShoot2 == null)
			{
				return _akShoot1;
			}
			if (!(UnityEngine.Random.value < 0.5f))
			{
				return _akShoot2;
			}
			return _akShoot1;
		}

		private static AudioClip PickDeagleShoot()
		{
			EnsureDeagleClips();
			AudioClip audioClip = UnityEngine.Random.Range(0, 3) switch
			{
				1 => _deagle1, 
				0 => _deagle0, 
				_ => _deagle2, 
			};
			if (audioClip != null)
			{
				return audioClip;
			}
			if (_deagle0 != null)
			{
				return _deagle0;
			}
			if (_deagle1 != null)
			{
				return _deagle1;
			}
			if (_deagle2 != null)
			{
				return _deagle2;
			}
			return FallbackShot;
		}

		private static AudioClip KnifeClip()
		{
			EnsureKnifeClip();
			if (!(_knife != null))
			{
				return FallbackShot;
			}
			return _knife;
		}

		private static AudioClip ExplosionClip()
		{
			if (!_explosionLoaded)
			{
				_explosionLoaded = true;
				_explosion = Resources.Load<AudioClip>("Dawn/Weapons/Throwables/Grenade_Mobile/Other/explosion_01");
			}
			if (!(_explosion != null))
			{
				return FallbackShot;
			}
			return _explosion;
		}

		private static AudioClip FootstepClip()
		{
			if (_footsteps == null)
			{
				_footsteps = new AudioClip[3];
				for (int i = 0; i < _footsteps.Length; i++)
				{
					_footsteps[i] = BuildFootstep(i);
				}
			}
			return _footsteps[UnityEngine.Random.Range(0, _footsteps.Length)];
		}

		private static AudioClip BuildFootstep(int variant)
		{
			float num = 0.14f + (float)variant * 0.012f;
			int num2 = Mathf.Max(16, Mathf.RoundToInt(44100f * num));
			float[] array = new float[num2];
			System.Random random = new System.Random(7001 + variant * 131);
			float num3 = 0f;
			float num4 = 108f + (float)variant * 18f;
			for (int i = 0; i < num2; i++)
			{
				float num5 = (float)i / 44100f;
				float num6 = (float)(random.NextDouble() * 2.0 - 1.0);
				num3 = num3 * 0.62f + num6 * 0.38f;
				float num7 = num6 - num3;
				float num8 = Mathf.Sin(MathF.PI * 2f * (num4 - 35f * num5) * num5);
				float num9 = num3 * Mathf.Exp(-38f * num5);
				float num10 = num7 * Mathf.Exp(-52f * num5);
				float num11 = Mathf.Sin(MathF.PI * 2f * (900f + (float)variant * 120f) * num5) * Mathf.Exp(-70f * num5);
				array[i] = num8 * Mathf.Exp(-26f * num5) * 0.5f + num9 * 0.55f + num10 * 0.8f + num11 * 0.35f;
			}
			NormalizeAndFade(array, 0.92f);
			return MakeClip("FpsFootstep" + variant, array);
		}

		private static AudioClip BuildZombieDeath()
		{
			float num = 0.95f;
			int num2 = Mathf.RoundToInt(44100f * num);
			float[] array = new float[num2];
			System.Random random = new System.Random(90210);
			float num3 = 0f;
			float num4 = 0f;
			for (int i = 0; i < num2; i++)
			{
				float num5 = (float)i / 44100f;
				float num6 = Mathf.Lerp(155f, 48f, Mathf.Clamp01(num5 / 0.7f));
				num3 += MathF.PI * 2f * num6 / 44100f;
				float num7 = Mathf.Sin(num3) * 0.6f + Mathf.Sin(num3 * 2.01f) * 0.25f + Mathf.Sin(num3 * 3.03f) * 0.12f;
				float num8 = (float)(random.NextDouble() * 2.0 - 1.0);
				num4 = num4 * 0.85f + num8 * 0.15f;
				float num9 = num4 * (0.35f + 0.25f * Mathf.Sin(MathF.PI * 14f * num5));
				float num10 = Mathf.Clamp01(num5 / 0.03f) * Mathf.Exp(-2.6f * num5);
				array[i] = (num7 + num9) * num10 * 0.7f;
			}
			NormalizeAndFade(array, 0.8f);
			return MakeClip("FpsZombieDeath", array);
		}

		private static AudioClip BuildInfection()
		{
			float num = 1.35f;
			int num2 = Mathf.RoundToInt(44100f * num);
			float[] array = new float[num2];
			System.Random random = new System.Random(31337);
			float num3 = 0f;
			float num4 = 0f;
			for (int i = 0; i < num2; i++)
			{
				float num5 = (float)i / 44100f;
				float t = Mathf.Clamp01(num5 / num);
				float num6 = Mathf.Lerp(760f, 90f, t) * (1f + 0.03f * Mathf.Sin(MathF.PI * 12f * num5));
				num3 += MathF.PI * 2f * num6 / 44100f;
				float num7 = Mathf.Sin(num3) * 0.45f + Mathf.Sin(num3 * 2.01f) * 0.18f;
				float num8 = (float)(random.NextDouble() * 2.0 - 1.0);
				num4 = num4 * 0.82f + num8 * 0.18f;
				float num9 = num4 * 0.25f;
				float num10 = Mathf.Sin(MathF.PI * 110f * num5) * Mathf.Exp(-4f * num5) * 0.5f;
				float num11 = Mathf.Clamp01(num5 / 0.012f) * Mathf.Exp(-2.2f * num5);
				array[i] = (num7 + num9 + num10) * num11;
			}
			NormalizeAndFade(array, 0.85f);
			return MakeClip("FpsInfection", array);
		}

		private static AudioClip BuildCountdownTick()
		{
			float num = 0.09f;
			int num2 = Mathf.RoundToInt(44100f * num);
			float[] array = new float[num2];
			for (int i = 0; i < num2; i++)
			{
				float num3 = (float)i / 44100f;
				float num4 = Mathf.Clamp01(num3 / 0.003f) * Mathf.Exp(-38f * num3);
				array[i] = Mathf.Sin(MathF.PI * 2100f * num3) * num4 * 0.7f;
			}
			FadeEdges(array);
			return MakeClip("FpsCountdownTick", array);
		}

		private static AudioClip BuildCountdownFinal()
		{
			float num = 0.6f;
			int num2 = Mathf.RoundToInt(44100f * num);
			float[] array = new float[num2];
			for (int i = 0; i < num2; i++)
			{
				float num3 = (float)i / 44100f;
				float t = Mathf.Clamp01(num3 / num);
				float num4 = Mathf.Lerp(600f, 1100f, t);
				float num5 = 0.6f + 0.4f * Mathf.Sin(MathF.PI * 20f * num3);
				float num6 = Mathf.Clamp01(num3 / 0.01f) * Mathf.Exp(-3f * num3);
				array[i] = Mathf.Sin(MathF.PI * 2f * num4 * num3) * num5 * num6 * 0.75f;
			}
			FadeEdges(array);
			return MakeClip("FpsCountdownFinal", array);
		}

		private static AudioClip BuildCrateSpawn()
		{
			float num = 0.9f;
			int num2 = Mathf.RoundToInt(44100f * num);
			float[] array = new float[num2];
			for (int i = 0; i < num2; i++)
			{
				float num3 = (float)i / 44100f;
				float num4;
				float num5;
				if (num3 < 0.3f)
				{
					num4 = 0f;
					num5 = 880f;
				}
				else if (num3 < 0.6f)
				{
					num4 = 0.3f;
					num5 = 1174.7f;
				}
				else
				{
					num4 = 0.6f;
					num5 = 1568f;
				}
				float num6 = num3 - num4;
				float num7 = Mathf.Clamp01(num6 / 0.005f) * Mathf.Exp(-6f * num6);
				array[i] = (Mathf.Sin(MathF.PI * 2f * num5 * num3) + 0.3f * Mathf.Sin(MathF.PI * 2f * num5 * 2f * num3)) * num7 * 0.38f;
			}
			FadeEdges(array);
			return MakeClip("FpsCrateSpawn", array);
		}

		private static AudioClip BuildWhoosh()
		{
			float num = 0.3f;
			int num2 = Mathf.RoundToInt(44100f * num);
			float[] array = new float[num2];
			System.Random random = new System.Random(4242);
			float num3 = 0f;
			for (int i = 0; i < num2; i++)
			{
				float num4 = (float)i / 44100f;
				float num5 = (float)(random.NextDouble() * 2.0 - 1.0);
				num3 = num3 * 0.88f + num5 * 0.12f;
				float num6 = Mathf.Sin(MathF.PI * Mathf.Clamp01(num4 / num));
				array[i] = num3 * num6 * 0.9f;
			}
			NormalizeAndFade(array, 0.85f);
			return MakeClip("FpsWhoosh", array);
		}

		private static AudioClip BuildFallbackShot()
		{
			float num = 0.22f;
			int num2 = Mathf.RoundToInt(44100f * num);
			float[] array = new float[num2];
			System.Random random = new System.Random(8080);
			float num3 = 0f;
			for (int i = 0; i < num2; i++)
			{
				float num4 = (float)i / 44100f;
				float num5 = (float)(random.NextDouble() * 2.0 - 1.0);
				num3 = num3 * 0.6f + num5 * 0.4f;
				float num6 = num3 * Mathf.Exp(-18f * num4);
				float num7 = Mathf.Sin(MathF.PI * 2f * (95f - 180f * num4) * num4) * Mathf.Exp(-14f * num4);
				array[i] = num6 * 0.8f + num7 * 0.5f;
			}
			NormalizeAndFade(array, 0.9f);
			return MakeClip("FpsFallbackShot", array);
		}

		private static AudioClip BuildWeaponSwitch()
		{
			float num = 0.26f;
			int num2 = Mathf.RoundToInt(44100f * num);
			float[] array = new float[num2];
			System.Random random = new System.Random(24680);
			float num3 = 0f;
			for (int i = 0; i < num2; i++)
			{
				float num4 = (float)i / 44100f;
				float num5 = (float)(random.NextDouble() * 2.0 - 1.0);
				num3 = num3 * 0.72f + num5 * 0.28f;
				float num6 = num5 - num3;
				float num7 = num6 * Mathf.Exp(-60f * num4) * 0.9f + Mathf.Sin(MathF.PI * 4200f * num4) * Mathf.Exp(-55f * num4) * 0.5f;
				float num8 = num4 - 0.1f;
				float num9 = 0f;
				if (num8 >= 0f)
				{
					num9 = num6 * Mathf.Exp(-55f * num8) * 0.85f + Mathf.Sin(MathF.PI * 5300f * num8) * Mathf.Exp(-48f * num8) * 0.45f;
				}
				float num10 = num3 * 0.12f * Mathf.Sin(MathF.PI * Mathf.Clamp01(num4 / num));
				array[i] = num7 + num9 + num10;
			}
			NormalizeAndFade(array, 0.85f);
			return MakeClip("FpsWeaponSwitch", array);
		}

		private static AudioClip BuildLevelUp()
		{
			float num = 0.68f;
			int num2 = Mathf.RoundToInt(44100f * num);
			float[] array = new float[num2];
			float[] array2 = new float[4] { 0f, 0.1f, 0.2f, 0.32f };
			float[] array3 = new float[4] { 523.25f, 659.25f, 783.99f, 1046.5f };
			for (int i = 0; i < array2.Length; i++)
			{
				float num3 = array2[i];
				float num4 = array3[i];
				int num5 = Mathf.RoundToInt(num3 * 44100f);
				float num6 = ((i == array2.Length - 1) ? 4.2f : 7f);
				for (int j = num5; j < num2; j++)
				{
					float num7 = (float)(j - num5) / 44100f;
					float num8 = Mathf.Min(1f, num7 / 0.008f) * Mathf.Exp((0f - num6) * num7);
					float num9 = Mathf.Sin(MathF.PI * 2f * num4 * num7) + 0.28f * Mathf.Sin(MathF.PI * 2f * num4 * 2f * num7) + 0.1f * Mathf.Sin(MathF.PI * 2f * num4 * 3f * num7);
					array[j] += num9 * num8 * 0.55f;
				}
			}
			NormalizeAndFade(array, 0.75f);
			return MakeClip("FpsLevelUp", array);
		}

		private static AudioClip MakeClip(string name, float[] data)
		{
			AudioClip audioClip = AudioClip.Create(name, data.Length, 1, 44100, stream: false);
			audioClip.SetData(data, 0);
			return audioClip;
		}

		private static void NormalizeAndFade(float[] data, float peak)
		{
			float num = 0.0001f;
			for (int i = 0; i < data.Length; i++)
			{
				float num2 = Mathf.Abs(data[i]);
				if (num2 > num)
				{
					num = num2;
				}
			}
			float num3 = peak / num;
			for (int j = 0; j < data.Length; j++)
			{
				data[j] = Mathf.Clamp(data[j] * num3, -1f, 1f);
			}
			FadeEdges(data);
		}

		private static void FadeEdges(float[] data)
		{
			int num = Mathf.Min(Mathf.RoundToInt(88.200005f), data.Length / 4);
			for (int i = 0; i < num; i++)
			{
				float num2 = (float)i / (float)num;
				data[i] *= num2;
				data[data.Length - 1 - i] *= num2;
			}
		}
	}
}
