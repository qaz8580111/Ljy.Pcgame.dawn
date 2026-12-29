using System.Collections;
using Dawn.Audio;
using Dawn.Core;
using Dawn.InputAdapter;
using Dawn.Scene;
using Dawn.Settings;
using Dawn.UI;
using Dawn.Video;
using UnityEngine;

namespace Dawn
{
	public class GameBootstrap : MonoBehaviour
	{
		private static bool _bootstrapped;

		private void Awake()
		{
			if (!_bootstrapped)
			{
				_bootstrapped = true;
				Object.DontDestroyOnLoad(base.gameObject);
				Debug.Log("===== 曙光 启动中 =====");
				CreateSettingsManager();
				CreateInputProvider();
				CreateAudioManager();
				CreateVideoSettingsApplier();
				CreateUIManager();
				CreateGameManager();
				CreateSceneManager();
				OpenMainMenu();
				Debug.Log("===== 曙光 启动完成 =====");
			}
		}

		private void CreateSettingsManager()
		{
			_ = SettingsManager.Instance;
			Debug.Log("[Bootstrap] SettingsManager OK");
		}

		private void CreateInputProvider()
		{
			if (!(InputProvider.Instance != null))
			{
				new GameObject("[InputProvider]").AddComponent<InputProvider>();
				Debug.Log("[Bootstrap] InputProvider OK");
			}
		}

		private void CreateAudioManager()
		{
			if (!(AudioManager.Instance != null))
			{
				new GameObject("[AudioManager]").AddComponent<AudioManager>();
				Debug.Log("[Bootstrap] AudioManager OK");
			}
		}

		private void CreateVideoSettingsApplier()
		{
			if (!(VideoSettingsApplier.Instance != null))
			{
				new GameObject("[VideoSettingsApplier]").AddComponent<VideoSettingsApplier>();
				Debug.Log("[Bootstrap] VideoSettingsApplier OK");
			}
		}

		private void CreateUIManager()
		{
			if (UIManager.Instance == null)
			{
				new GameObject("[UIManager]").AddComponent<UIManager>();
			}
			Debug.Log("[Bootstrap] UIManager OK —— Canvas/EventSystem 已就绪");
		}

		private void CreateGameManager()
		{
			if (!(GameManager.Instance != null))
			{
				new GameObject("[GameManager]").AddComponent<GameManager>();
				Debug.Log("[Bootstrap] GameManager OK");
			}
		}

		private void CreateSceneManager()
		{
			if (!(SceneManager.Instance != null))
			{
				new GameObject("[SceneManager]").AddComponent<SceneManager>();
				Debug.Log("[Bootstrap] SceneManager OK —— 场景加载链路已接通");
			}
		}

		private void OpenMainMenu()
		{
			StartCoroutine(OpenMainMenuNextFrame());
		}

		private IEnumerator OpenMainMenuNextFrame()
		{
			yield return null;
			GameManager.Instance?.ChangeState(GameState.Menu);
			Debug.Log("[Bootstrap] 调用 UIManager.OpenPanel<MainMenuPanel>()");
			UIManager.Instance?.OpenPanel<MainMenuPanel>();
			Debug.Log("[Bootstrap] MainMenuPanel 已打开");
		}
	}
}
