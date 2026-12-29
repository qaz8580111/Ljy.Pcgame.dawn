using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public sealed class FpsSfxHost : MonoBehaviour
	{
		private sealed class FootstepVoice
		{
			public AudioSource src;

			public float stopAt;
		}

		private const int Max2DSources = 12;

		private const int Max3DSources = 16;

		private readonly List<AudioSource> _sources2D = new List<AudioSource>();

		private readonly List<AudioSource> _sources3D = new List<AudioSource>();

		private AudioSource _countdownSource;

		private bool _countdownPaused;

		private const int MaxFootstepVoices = 9;

		private readonly List<FootstepVoice> _footstepVoices = new List<FootstepVoice>(9);

		public void SetCountdownSource(AudioSource src)
		{
			_countdownSource = src;
			_countdownPaused = false;
		}

		public void StopCountdownSource()
		{
			if (_countdownSource != null)
			{
				_countdownSource.Stop();
			}
			_countdownSource = null;
			_countdownPaused = false;
		}

		private void Update()
		{
			float unscaledTime = Time.unscaledTime;
			for (int i = 0; i < _footstepVoices.Count; i++)
			{
				FootstepVoice footstepVoice = _footstepVoices[i];
				if (footstepVoice.src != null && footstepVoice.src.isPlaying && unscaledTime >= footstepVoice.stopAt)
				{
					footstepVoice.src.Stop();
				}
			}
			if (_countdownSource == null)
			{
				return;
			}
			bool flag = Time.timeScale <= 0.0001f;
			if (flag != _countdownPaused)
			{
				_countdownPaused = flag;
				if (flag)
				{
					_countdownSource.Pause();
				}
				else
				{
					_countdownSource.UnPause();
				}
			}
		}

		public AudioSource Play2D(AudioClip clip, float volume, float pitch)
		{
			AudioSource source = GetSource(_sources2D, 12, spatial: false);
			source.transform.position = base.transform.position;
			source.spatialBlend = 0f;
			source.clip = clip;
			source.volume = Mathf.Clamp01(volume);
			source.pitch = Mathf.Clamp(pitch, 0.3f, 3f);
			source.loop = false;
			source.Play();
			return source;
		}

		private AudioSource CreateFootstepSource()
		{
			GameObject obj = new GameObject("FootstepVoice");
			obj.transform.SetParent(base.transform, worldPositionStays: false);
			AudioSource audioSource = obj.AddComponent<AudioSource>();
			audioSource.playOnAwake = false;
			return audioSource;
		}

		public void PrewarmFootsteps()
		{
			while (_footstepVoices.Count < 9)
			{
				_footstepVoices.Add(new FootstepVoice
				{
					src = CreateFootstepSource()
				});
			}
		}

		public void PlayFootstepSlice(AudioClip clip, Vector3 position, bool spatial, float volume, float pitch, float startTime, float slice)
		{
			if (clip == null || slice <= 0f)
			{
				return;
			}
			if (_footstepVoices.Count == 0)
			{
				PrewarmFootsteps();
			}
			float unscaledTime = Time.unscaledTime;
			FootstepVoice footstepVoice;
			if (!spatial)
			{
				footstepVoice = _footstepVoices[0];
				if (footstepVoice.src == null)
				{
					footstepVoice.src = CreateFootstepSource();
				}
				if (footstepVoice.src.isPlaying)
				{
					footstepVoice.src.Stop();
				}
			}
			else
			{
				footstepVoice = null;
				for (int i = 1; i < _footstepVoices.Count; i++)
				{
					FootstepVoice footstepVoice2 = _footstepVoices[i];
					if (footstepVoice2.src != null && (!footstepVoice2.src.isPlaying || unscaledTime >= footstepVoice2.stopAt))
					{
						footstepVoice = footstepVoice2;
						break;
					}
				}
				if (footstepVoice == null && _footstepVoices.Count < 9)
				{
					footstepVoice = new FootstepVoice
					{
						src = CreateFootstepSource()
					};
					_footstepVoices.Add(footstepVoice);
				}
				if (footstepVoice == null)
				{
					footstepVoice = _footstepVoices[1];
					for (int j = 2; j < _footstepVoices.Count; j++)
					{
						if (_footstepVoices[j].stopAt < footstepVoice.stopAt)
						{
							footstepVoice = _footstepVoices[j];
						}
					}
					if (footstepVoice.src != null)
					{
						footstepVoice.src.Stop();
					}
				}
			}
			AudioSource src = footstepVoice.src;
			src.transform.position = position;
			src.spatialBlend = (spatial ? 1f : 0f);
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
			footstepVoice.stopAt = unscaledTime + slice / Mathf.Max(0.3f, src.pitch);
		}

		public void Play3D(AudioClip clip, Vector3 position, float volume, float pitch)
		{
			AudioSource source = GetSource(_sources3D, 16, spatial: true);
			source.transform.position = position;
			source.spatialBlend = 1f;
			source.rolloffMode = AudioRolloffMode.Linear;
			source.minDistance = 4f;
			source.maxDistance = 55f;
			source.dopplerLevel = 0f;
			source.clip = clip;
			source.volume = Mathf.Clamp01(volume);
			source.pitch = Mathf.Clamp(pitch, 0.3f, 3f);
			source.loop = false;
			source.Play();
		}

		public void Prewarm()
		{
			EnsurePool(_sources2D, 12, spatial: false);
			EnsurePool(_sources3D, 16, spatial: true);
			PrewarmFootsteps();
		}

		private void EnsurePool(List<AudioSource> list, int max, bool spatial)
		{
			while (list.Count < max)
			{
				GameObject obj = new GameObject(spatial ? "Sfx3D" : "Sfx2D");
				obj.transform.SetParent(base.transform, worldPositionStays: false);
				AudioSource audioSource = obj.AddComponent<AudioSource>();
				audioSource.playOnAwake = false;
				list.Add(audioSource);
			}
		}

		private AudioSource GetSource(List<AudioSource> list, int max, bool spatial)
		{
			for (int i = 0; i < list.Count; i++)
			{
				if (!list[i].isPlaying)
				{
					return list[i];
				}
			}
			if (list.Count >= max)
			{
				AudioSource audioSource = list[0];
				float num = float.MaxValue;
				for (int j = 0; j < list.Count; j++)
				{
					AudioSource audioSource2 = list[j];
					if (audioSource2.clip == null)
					{
						return audioSource2;
					}
					float num2 = audioSource2.clip.length / Mathf.Max(0.01f, audioSource2.pitch) - audioSource2.time;
					if (num2 < num)
					{
						num = num2;
						audioSource = audioSource2;
					}
				}
				audioSource.Stop();
				return audioSource;
			}
			GameObject obj = new GameObject(spatial ? "Sfx3D" : "Sfx2D");
			obj.transform.SetParent(base.transform, worldPositionStays: false);
			AudioSource audioSource3 = obj.AddComponent<AudioSource>();
			audioSource3.playOnAwake = false;
			list.Add(audioSource3);
			return audioSource3;
		}
	}
}
