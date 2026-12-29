using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Gameplay.FPS;
using Dawn.Player;
using Dawn.Stories.Dawn;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dawn.Scene
{
	public class SceneManager : MonoBehaviour
	{
		private static SceneManager _instance;

		private string _currentSceneName;

		private SceneTheme _currentTheme;

		private bool _isLoading;

		private bool _reqUseSpawn;

		private float _reqSpawnX;

		private float _reqSpawnY;

		private float _reqSpawnZ;

		private float _reqSpawnYaw;

		private bool _suppressLoadingThisLoad;

		private static readonly Dictionary<string, Func<GameObject, IEnumerator>> _proceduralScenes = new Dictionary<string, Func<GameObject, IEnumerator>>();

		private Action _unsubSceneLoadRequest;

		public static SceneManager Instance
		{
			get
			{
				if (_instance == null)
				{
					_instance = UnityEngine.Object.FindObjectOfType<SceneManager>();
				}
				return _instance;
			}
		}

		public string CurrentSceneName => _currentSceneName;

		public SceneTheme CurrentTheme => _currentTheme;

		public bool IsLoading => _isLoading;

		public static void RegisterProceduralScene(string sceneName, Action<GameObject> builder)
		{
			if (!string.IsNullOrEmpty(sceneName) && builder != null)
			{
				_proceduralScenes[sceneName] = WrapSyncBuilder(builder);
				Debug.Log("[SceneManager] 注册程序化场景（同步）: " + sceneName);
			}
		}

		private static Func<GameObject, IEnumerator> WrapSyncBuilder(Action<GameObject> builder)
		{
			return (GameObject root) => SyncWrapper(builder, root);
		}

		private static IEnumerator SyncWrapper(Action<GameObject> builder, GameObject root)
		{
			builder(root);
			yield break;
		}

		public static void RegisterProceduralScene(string sceneName, Func<GameObject, IEnumerator> builder)
		{
			if (!string.IsNullOrEmpty(sceneName) && builder != null)
			{
				_proceduralScenes[sceneName] = builder;
				Debug.Log("[SceneManager] 注册程序化场景（协程）: " + sceneName);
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
			_unsubSceneLoadRequest = EventBus.Subscribe<OnSceneLoadRequestEvent>(OnLoadRequest);
		}

		private void OnDestroy()
		{
			_unsubSceneLoadRequest?.Invoke();
		}

		public void LoadScene(string sceneName)
		{
			if (!_isLoading)
			{
				_reqUseSpawn = false;
				_suppressLoadingThisLoad = false;
				StartCoroutine(LoadSceneRoutine(sceneName));
			}
		}

		private void OnLoadRequest(OnSceneLoadRequestEvent e)
		{
			Debug.Log("[SceneManager] 收到场景加载请求: '" + e.sceneName + "'");
			_reqUseSpawn = e.useSpawn;
			_reqSpawnX = e.spawnX;
			_reqSpawnY = e.spawnY;
			_reqSpawnZ = e.spawnZ;
			_reqSpawnYaw = e.spawnYaw;
			_suppressLoadingThisLoad = e.suppressLoadingScreen;
			if (!string.IsNullOrEmpty(e.sceneName))
			{
				StartCoroutine(LoadSceneRoutine(e.sceneName));
			}
			else
			{
				EventBus.Publish(new OnSceneLoadedEvent());
			}
		}

		private IEnumerator LoadSceneRoutine(string sceneName)
		{
			_isLoading = true;
			EventBus.Publish(new OnGamePauseEvent
			{
				isPaused = true
			});
			EventBus.Publish(new OnSceneChangedEvent
			{
				sceneName = sceneName,
				themeId = _currentTheme.ToString(),
				suppressLoadingScreen = _suppressLoadingThisLoad
			});
			Func<GameObject, IEnumerator> value;
			bool flag = _proceduralScenes.TryGetValue(sceneName, out value);
			Debug.Log($"[SceneManager] 场景 '{sceneName}' 注册表命中={flag}" + (flag ? "" : ("（已注册场景: [" + string.Join(", ", _proceduralScenes.Keys) + "]）")));
			if (flag)
			{
				if (sceneName == _currentSceneName && PlayerController.Instance != null)
				{
					SceneTriggerable[] array = UnityEngine.Object.FindObjectsOfType<SceneTriggerable>();
					foreach (SceneTriggerable obj in array)
					{
						obj.ResetTriggerState();
						obj.Activate();
					}
					ApplySpawnToPlayer();
					_isLoading = false;
					EventBus.Publish(new OnGamePauseEvent
					{
						isPaused = false
					});
					EventBus.Publish(new OnSceneLoadedEvent());
					Debug.Log("[SceneManager] 连续空间复用场景 '" + sceneName + "' —— 触发器已重置，玩家已传送至本幕出生点");
					yield break;
				}
				yield return BuildProceduralSceneRoutine(sceneName, value);
				yield return Resources.UnloadUnusedAssets();
				FpsPlayerController.PrewarmCleanup();
				GameObject gameObject = GameObject.Find("[ProceduralScene]");
				if (gameObject == null || gameObject.GetComponent<DawnBuiltMarker>() == null)
				{
					ApplySpawnToPlayer();
				}
				else
				{
					_reqUseSpawn = false;
					Debug.Log("[SceneManager] 跳过 ApplySpawnToPlayer —— FPS 模式玩家已在正确出生点");
				}
				_currentSceneName = sceneName;
				_isLoading = false;
				EventBus.Publish(new OnGamePauseEvent
				{
					isPaused = false
				});
				EventBus.Publish(new OnSceneLoadedEvent());
				Debug.Log("[SceneManager] 程序化场景构建完成: " + sceneName);
				yield break;
			}
			AsyncOperation loadOp = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(sceneName);
			if (loadOp == null)
			{
				Debug.LogError("[SceneManager] 场景 '" + sceneName + "' 既不在程序化注册表，也不是有效 Unity 场景 —— 降级继续剧情");
				_isLoading = false;
				EventBus.Publish(new OnSceneLoadedEvent());
				yield break;
			}
			loadOp.allowSceneActivation = false;
			while (loadOp.progress < 0.9f)
			{
				yield return null;
			}
			loadOp.allowSceneActivation = true;
			yield return loadOp;
			yield return null;
			SceneBootstrap sceneBootstrap = UnityEngine.Object.FindObjectOfType<SceneBootstrap>();
			if (sceneBootstrap != null)
			{
				sceneBootstrap.InitializeScene();
			}
			else
			{
				Debug.LogWarning("[SceneManager] 场景 '" + sceneName + "' 没有 SceneBootstrap —— 场景内的触发器/NPC 不会被初始化");
			}
			_currentSceneName = sceneName;
			_isLoading = false;
			EventBus.Publish(new OnGamePauseEvent
			{
				isPaused = false
			});
			EventBus.Publish(new OnSceneLoadedEvent());
			Debug.Log("[SceneManager] 场景加载完成: " + sceneName);
		}

		private IEnumerator BuildProceduralSceneRoutine(string sceneName, Func<GameObject, IEnumerator> builder)
		{
			GameObject gameObject = GameObject.Find("[ProceduralScene]");
			if (gameObject != null)
			{
				UnityEngine.Object.Destroy(gameObject);
			}
			yield return null;
			GameObject gameObject2 = new GameObject("[ProceduralScene]");
			UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject2, UnityEngine.SceneManagement.SceneManager.GetActiveScene());
			IEnumerator inner = tryBuilderCreate(builder, gameObject2, sceneName);
			if (inner == null)
			{
				yield break;
			}
			while (true)
			{
				bool? flag = tryMoveNext(inner, sceneName);
				if (flag == false || !flag.HasValue)
				{
					break;
				}
				yield return inner.Current;
			}
		}

		private static IEnumerator tryBuilderCreate(Func<GameObject, IEnumerator> builder, GameObject container, string sceneName)
		{
			try
			{
				return builder(container);
			}
			catch (Exception ex)
			{
				Debug.LogError("[SceneManager] 程序化场景 '" + sceneName + "' 创建失败: " + ex.Message + "\n" + ex.StackTrace);
				return null;
			}
		}

		private static bool? tryMoveNext(IEnumerator inner, string sceneName)
		{
			try
			{
				return inner.MoveNext();
			}
			catch (Exception ex)
			{
				Debug.LogError("[SceneManager] 程序化场景 '" + sceneName + "' 构建中抛异常: " + ex.Message + "\n" + ex.StackTrace);
				return null;
			}
		}

		private void ApplySpawnToPlayer()
		{
			if (!_reqUseSpawn)
			{
				return;
			}
			_reqUseSpawn = false;
			PlayerController instance = PlayerController.Instance;
			GameObject gameObject = ((instance != null) ? instance.gameObject : GameObject.FindWithTag("Player"));
			if (gameObject == null)
			{
				Debug.LogWarning("[SceneManager] spawn 落位失败 —— 场景里找不到玩家，保留生成器默认位置");
				return;
			}
			CharacterController component = gameObject.GetComponent<CharacterController>();
			if (component != null)
			{
				component.enabled = false;
			}
			gameObject.transform.position = new Vector3(_reqSpawnX, _reqSpawnY, _reqSpawnZ);
			gameObject.transform.rotation = Quaternion.Euler(0f, _reqSpawnYaw, 0f);
			if (component != null)
			{
				component.enabled = true;
			}
			if (instance != null)
			{
				instance.SnapYaw(_reqSpawnYaw);
			}
			Debug.Log($"[SceneManager] 玩家已落位 ({_reqSpawnX}, {_reqSpawnY}, {_reqSpawnZ}) yaw={_reqSpawnYaw}");
		}
	}
}
