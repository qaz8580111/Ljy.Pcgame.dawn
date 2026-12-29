using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Settings;
using UnityEngine;
using UnityEngine.Audio;

namespace Dawn.Audio
{
	public class AudioManager : MonoBehaviour
	{
		private static AudioManager _instance;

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

		private readonly Queue<AudioSource> _sfxPool = new Queue<AudioSource>();

		private AudioSource _crossFadeSource;

		private Action _unsubSettingsChanged;

		public static AudioManager Instance
		{
			get
			{
				if (_instance == null)
				{
					_instance = UnityEngine.Object.FindObjectOfType<AudioManager>();
				}
				return _instance;
			}
		}

		private void Awake()
		{
			if (_instance != null && _instance != this)
			{
				UnityEngine.Object.Destroy(base.gameObject);
				return;
			}
			_instance = this;
			UnityEngine.Object.DontDestroyOnLoad(base.gameObject);
			if (bgmSource == null)
			{
				GameObject gameObject = new GameObject("BGM_Source");
				gameObject.transform.SetParent(base.transform);
				bgmSource = gameObject.AddComponent<AudioSource>();
				bgmSource.loop = true;
				bgmSource.playOnAwake = false;
				bgmSource.outputAudioMixerGroup = musicGroup;
			}
			if (_crossFadeSource == null)
			{
				GameObject gameObject2 = new GameObject("BGM_FadeSource");
				gameObject2.transform.SetParent(base.transform);
				_crossFadeSource = gameObject2.AddComponent<AudioSource>();
				_crossFadeSource.loop = true;
				_crossFadeSource.playOnAwake = false;
				_crossFadeSource.outputAudioMixerGroup = musicGroup;
			}
			for (int i = 0; i < sfxPoolSize; i++)
			{
				GameObject obj = new GameObject($"SFX_{i}");
				obj.transform.SetParent(base.transform);
				AudioSource audioSource = obj.AddComponent<AudioSource>();
				audioSource.playOnAwake = false;
				audioSource.outputAudioMixerGroup = sfxGroup;
				_sfxPool.Enqueue(audioSource);
			}
			_unsubSettingsChanged = EventBus.Subscribe<OnSettingsChangedEvent>(OnSettingsChanged);
			if (SettingsManager.Instance != null)
			{
				ApplySettings(SettingsManager.Current);
			}
		}

		private void OnDestroy()
		{
			_unsubSettingsChanged?.Invoke();
		}

		private void OnSettingsChanged(OnSettingsChangedEvent e)
		{
			ApplySettings(e.settings);
		}

		private void ApplySettings(GameSettings settings)
		{
			if (!(audioMixer == null))
			{
				Dawn.Settings.AudioSettings audio = settings.audio;
				SetGroupVolume("MasterVolume", audio.masterVolume * (audio.masterMuted ? 0f : 1f));
				SetGroupVolume("MusicVolume", audio.musicVolume);
				SetGroupVolume("SFXVolume", audio.sfxVolume);
				SetGroupVolume("VoiceVolume", audio.voiceVolume);
				SetGroupVolume("AmbientVolume", audio.ambientVolume);
				if (bgmSource != null)
				{
					bgmSource.loop = settings.audio.bgmLoop;
				}
			}
		}

		private void SetGroupVolume(string paramName, float linearVolume)
		{
			if (linearVolume <= 0.001f)
			{
				audioMixer.SetFloat(paramName, -80f);
				return;
			}
			float value = Mathf.Log10(linearVolume) * 20f;
			audioMixer.SetFloat(paramName, Mathf.Clamp(value, -40f, 0f));
		}

		public void PlayBGM(AudioClip clip)
		{
			if (!(clip == null) && (!(bgmSource.clip == clip) || !bgmSource.isPlaying))
			{
				if (bgmSource.isPlaying && bgmSource.clip != null)
				{
					_crossFadeSource.clip = bgmSource.clip;
					_crossFadeSource.volume = bgmSource.volume;
					_crossFadeSource.Play();
					StartCoroutine(CrossFadeOldBgm(_crossFadeSource, bgmFadeDuration));
				}
				bgmSource.clip = clip;
				bgmSource.volume = 0f;
				bgmSource.Play();
				StartCoroutine(FadeInBgm(bgmSource, bgmFadeDuration));
			}
		}

		public AudioSource PlaySFX(AudioClip clip, float volumeScale = 1f, bool loop = false, float pitch = 1f)
		{
			if (clip == null)
			{
				return null;
			}
			AudioSource fromPool = GetFromPool();
			fromPool.clip = clip;
			fromPool.volume = volumeScale;
			fromPool.pitch = pitch;
			fromPool.loop = loop;
			fromPool.Play();
			if (!loop)
			{
				StartCoroutine(ReturnToPoolAfter(fromPool, clip.length + 0.1f));
			}
			return fromPool;
		}

		public void PlayVoice(AudioClip clip, float volumeScale = 1f)
		{
			if (!(clip == null))
			{
				AudioSource audioSource = PlaySFX(clip, volumeScale);
				if (audioSource != null && voiceGroup != null)
				{
					audioSource.outputAudioMixerGroup = voiceGroup;
				}
			}
		}

		public AudioSource PlayAmbient(AudioClip clip, float volumeScale = 0.8f)
		{
			if (clip == null)
			{
				return null;
			}
			AudioSource audioSource = PlaySFX(clip, volumeScale, loop: true);
			if (audioSource != null && ambientGroup != null)
			{
				audioSource.outputAudioMixerGroup = ambientGroup;
			}
			return audioSource;
		}

		public void StopSFX(AudioSource source)
		{
			if (!(source == null))
			{
				source.Stop();
				ReturnToPool(source);
			}
		}

		public void PlayHaptics(float duration = 0.2f, float intensity = 0.5f)
		{
			if (SettingsManager.Current.controls.hapticsEnabled)
			{
				intensity *= SettingsManager.Current.controls.hapticsIntensity;
				_ = 0f;
			}
		}

		private AudioSource GetFromPool()
		{
			if (_sfxPool.Count > 0)
			{
				return _sfxPool.Dequeue();
			}
			GameObject obj = new GameObject("SFX_Overflow");
			obj.transform.SetParent(base.transform);
			AudioSource audioSource = obj.AddComponent<AudioSource>();
			audioSource.playOnAwake = false;
			audioSource.outputAudioMixerGroup = sfxGroup;
			return audioSource;
		}

		private void ReturnToPool(AudioSource source)
		{
			if (!(source == null))
			{
				source.Stop();
				source.clip = null;
				source.volume = 1f;
				source.pitch = 1f;
				source.loop = false;
				_sfxPool.Enqueue(source);
			}
		}

		private IEnumerator CrossFadeOldBgm(AudioSource oldSource, float duration)
		{
			float elapsed = 0f;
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

		private IEnumerator FadeInBgm(AudioSource source, float duration)
		{
			float elapsed = 0f;
			while (elapsed < duration)
			{
				elapsed += Time.deltaTime;
				source.volume = Mathf.Lerp(0f, 1f, elapsed / duration);
				yield return null;
			}
			source.volume = 1f;
		}

		private IEnumerator ReturnToPoolAfter(AudioSource source, float delay)
		{
			yield return new WaitForSeconds(delay);
			ReturnToPool(source);
		}
	}
}
