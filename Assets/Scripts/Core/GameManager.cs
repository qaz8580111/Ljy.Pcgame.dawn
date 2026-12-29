using System;
using Dawn.Gameplay.FPS;
using Dawn.Scene;
using Dawn.Stories.Dawn;
using Dawn.UI;
using UnityEngine;

namespace Dawn.Core
{
	public class GameManager : MonoBehaviour
	{
		public const string DawnStoryId = "Dawn";

		private static GameManager _instance;

		private IGameplayMode _activeGameplayMode;

		private Action _unsubInitialLoad;

		public static GameManager Instance
		{
			get
			{
				if (_instance == null)
				{
					_instance = UnityEngine.Object.FindObjectOfType<GameManager>();
				}
				return _instance;
			}
		}

		public GameState CurrentState { get; private set; }

		public string ActiveModeId => _activeGameplayMode?.ModeId;

		private void Awake()
		{
			if (_instance != null && _instance != this)
			{
				UnityEngine.Object.Destroy(base.gameObject);
				return;
			}
			_instance = this;
			UnityEngine.Object.DontDestroyOnLoad(base.gameObject);
			EnsureSubsystems();
		}

		private void OnDestroy()
		{
			_unsubInitialLoad?.Invoke();
		}

		public void StartGame()
		{
			SceneManager scenes = SceneManager.Instance;
			if (CurrentState != 0 || scenes.IsLoading)
			{
				return;
			}
			string sceneId = FpsRoomConfig.CurrentMap.sceneId;
			ChangeState(GameState.Loading);
			EnterGameplayMode();
			_unsubInitialLoad = EventBus.Subscribe<OnSceneLoadedEvent>(delegate
			{
				_unsubInitialLoad?.Invoke();
				_unsubInitialLoad = null;
				if (scenes.CurrentSceneName == sceneId && UnityEngine.Object.FindObjectOfType<DawnBuiltMarker>() != null && UnityEngine.Object.FindObjectOfType<FpsPlayerController>() != null)
				{
					ChangeState(GameState.Playing);
					EventBus.Publish(new OnGameStartEvent());
				}
				else
				{
					ExitGameplayMode();
					ChangeState(GameState.Menu);
					UIManager.Instance.OpenPanel<MainMenuPanel>();
				}
			});
			scenes.LoadScene(sceneId);
		}

		public void TogglePause()
		{
			if (CurrentState == GameState.Paused)
			{
				ChangeState(GameState.Playing);
				EventBus.Publish(new OnGamePauseEvent
				{
					isPaused = false
				});
			}
			else if (CurrentState == GameState.Playing || CurrentState == GameState.Dialogue)
			{
				ChangeState(GameState.Paused);
				EventBus.Publish(new OnGamePauseEvent
				{
					isPaused = true
				});
			}
		}

		private void EnterGameplayMode()
		{
			ExitGameplayMode();
			FpsGameplayMode fpsGameplayMode = new FpsGameplayMode();
			fpsGameplayMode.OnEnter("Dawn");
			_activeGameplayMode = fpsGameplayMode;
			Debug.Log("[GameManager] 玩法模式生效: " + fpsGameplayMode.ModeId + "（故事: Dawn）");
		}

		public void ExitGameplayMode()
		{
			if (_activeGameplayMode != null)
			{
				Debug.Log("[GameManager] 显式退出玩法模式: " + _activeGameplayMode.ModeId);
				_activeGameplayMode.OnExit();
				_activeGameplayMode = null;
			}
		}

		public void ChangeState(GameState newState)
		{
			if (CurrentState != newState)
			{
				Debug.Log($"[GameManager] 状态: {CurrentState} → {newState}");
				CurrentState = newState;
			}
		}

		private void EnsureSubsystems()
		{
			if (SceneManager.Instance == null)
			{
				new GameObject("[SceneManager]").AddComponent<SceneManager>();
			}
		}
	}
}
