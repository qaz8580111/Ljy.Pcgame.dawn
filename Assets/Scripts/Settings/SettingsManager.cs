using System;
using Dawn.Core;
using UnityEngine;

namespace Dawn.Settings
{
	public class SettingsManager : MonoBehaviour
	{
		private static SettingsManager _instance;

		private const string PREF_KEY = "FictionWorld.Settings.JSON";

		private const int SETTINGS_VERSION = 1;

		private GameSettings _settings;

		private GameSettings _lastAppliedSettings;

		public static SettingsManager Instance
		{
			get
			{
				if (_instance == null)
				{
					_instance = UnityEngine.Object.FindObjectOfType<SettingsManager>();
					if (_instance == null)
					{
						_instance = new GameObject("[SettingsManager]").AddComponent<SettingsManager>();
					}
				}
				return _instance;
			}
		}

		public static GameSettings Current
		{
			get
			{
				if (Instance._settings == null)
				{
					Instance.Load();
				}
				return Instance._settings;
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
			Load();
			if (!PlayerPrefs.HasKey("fw_default_fullscreen_v1"))
			{
				_settings.video.fullScreenMode = FullScreenMode.FullScreenWindow;
				_settings.video.resolutionWidth = 0;
				_settings.video.resolutionHeight = 0;
				PlayerPrefs.SetInt("fw_default_fullscreen_v1", 1);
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

		public void Load()
		{
			if (PlayerPrefs.HasKey("FictionWorld.Settings.JSON"))
			{
				string @string = PlayerPrefs.GetString("FictionWorld.Settings.JSON");
				try
				{
					_settings = JsonUtility.FromJson<GameSettings>(@string);
					if (_settings == null)
					{
						_settings = new GameSettings();
					}
					MigrateIfNeeded();
				}
				catch (Exception ex)
				{
					Debug.LogWarning("[SettingsManager] 设置存档损坏，使用默认值: " + ex.Message);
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

		private void MigrateIfNeeded()
		{
			if (_settings.version < 2)
			{
				_settings.controls.mouseSensitivity = Mathf.Clamp(_settings.controls.mouseSensitivity * 4f, 1f, 20f);
				_settings.version = 2;
				Debug.Log("[SettingsManager] 设置存档已迁移到 v2（鼠标灵敏度区间 1~20）");
			}
		}

		public void Save(bool flushToDisk = true)
		{
			_lastAppliedSettings = Clone(_settings);
			string value = JsonUtility.ToJson(_settings, prettyPrint: true);
			PlayerPrefs.SetString("FictionWorld.Settings.JSON", value);
			if (flushToDisk)
			{
				PlayerPrefs.Save();
			}
		}

		public void ResetAll()
		{
			_settings.ResetAll();
			Save();
			ApplyAll();
			BroadcastChanged();
		}

		public void ApplyAll()
		{
			ApplyVideoSettings();
			ApplyAudioSettings();
			ApplyControlSettings();
			ApplyGeneralSettings();
		}

		public void ApplyVideoSettings()
		{
			VideoSettings video = _settings.video;
			int num = ((video.resolutionWidth > 0) ? video.resolutionWidth : Screen.currentResolution.width);
			int num2 = ((video.resolutionHeight > 0) ? video.resolutionHeight : Screen.currentResolution.height);
			if (num != Screen.width || num2 != Screen.height || video.fullScreenMode != Screen.fullScreenMode)
			{
				Screen.SetResolution(num, num2, video.fullScreenMode);
			}
			Application.targetFrameRate = video.targetFrameRate;
			QualitySettings.vSyncCount = (video.vSync ? 1 : 0);
			int[] array = new int[4] { 0, 1, 2, 3 };
			int num3 = array[Mathf.Clamp((int)video.qualityTier, 0, array.Length - 1)];
			if (QualitySettings.GetQualityLevel() != num3)
			{
				QualitySettings.SetQualityLevel(num3, applyExpensiveChanges: true);
			}
		}

		public void ApplyAudioSettings()
		{
		}

		public void ApplyControlSettings()
		{
		}

		public void ApplyGeneralSettings()
		{
		}

		public static void SetMasterVolume(float v)
		{
			Current.audio.masterVolume = Mathf.Clamp01(v);
			Instance.Save(flushToDisk: false);
			Instance.BroadcastChanged();
		}

		public static void SetMusicVolume(float v)
		{
			Current.audio.musicVolume = Mathf.Clamp01(v);
			Instance.Save(flushToDisk: false);
			Instance.BroadcastChanged();
		}

		public static void SetSFXVolume(float v)
		{
			Current.audio.sfxVolume = Mathf.Clamp01(v);
			Instance.Save(flushToDisk: false);
			Instance.BroadcastChanged();
		}

		public static void SetResolution(int w, int h, FullScreenMode mode)
		{
			Current.video.resolutionWidth = w;
			Current.video.resolutionHeight = h;
			Current.video.fullScreenMode = mode;
			Instance.Save(flushToDisk: false);
			Instance.ApplyVideoSettings();
			Instance.BroadcastChanged();
		}

		public static void SetTargetFrameRate(int rate)
		{
			Current.video.targetFrameRate = Mathf.Max(0, rate);
			Instance.Save(flushToDisk: false);
			Instance.ApplyVideoSettings();
			Instance.BroadcastChanged();
		}

		public static void SetMouseSensitivity(float v)
		{
			Current.controls.mouseSensitivity = Mathf.Clamp(v, 1f, 20f);
			Instance.Save(flushToDisk: false);
			Instance.BroadcastChanged();
		}

		public static void SetGamepadSensitivity(float v)
		{
			Current.controls.gamepadSensitivity = Mathf.Clamp(v, 0.1f, 5f);
			Instance.Save(flushToDisk: false);
			Instance.BroadcastChanged();
		}

		public static void SetHapticsEnabled(bool enabled)
		{
			Current.controls.hapticsEnabled = enabled;
			Instance.Save(flushToDisk: false);
			Instance.BroadcastChanged();
		}

		public static void SetLanguage(string code)
		{
			Current.general.languageCode = code;
			Instance.Save(flushToDisk: false);
			Instance.BroadcastChanged();
		}

		public static void SetDawnRoundCount(int rounds)
		{
			int[] obj = new int[5] { 7, 9, 11, 13, 17 };
			bool flag = false;
			int[] array = obj;
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i] == rounds)
				{
					flag = true;
					break;
				}
			}
			Current.general.dawnRoundCount = (flag ? rounds : 9);
			Instance.Save(flushToDisk: false);
			Instance.BroadcastChanged();
		}

		public static void SaveAndBroadcast(bool applyVideo = false)
		{
			Instance.Save(flushToDisk: false);
			if (applyVideo)
			{
				Instance.ApplyVideoSettings();
			}
			Instance.BroadcastChanged();
		}

		private void BroadcastChanged()
		{
			EventBus.Publish(new OnSettingsChangedEvent
			{
				settings = Clone(_settings)
			});
		}

		private static GameSettings Clone(GameSettings src)
		{
			if (src == null)
			{
				return new GameSettings();
			}
			return JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(src)) ?? new GameSettings();
		}
	}
}
