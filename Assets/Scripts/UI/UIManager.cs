using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Gameplay.FPS;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class UIManager : MonoBehaviour
	{
		private static UIManager _instance;

		private readonly Stack<UIPanel> _panelStack = new Stack<UIPanel>();

		private readonly Dictionary<Type, UIPanel> _panelCache = new Dictionary<Type, UIPanel>();

		private UIPanel _activePanel;

		private bool _scoreSuppress;

		private Canvas _mainCanvas;

		private Camera _displayFallbackCamera;

		private Camera[] _activeCameras = new Camera[4];

		public static UIManager Instance
		{
			get
			{
				if (_instance == null)
				{
					_instance = UnityEngine.Object.FindObjectOfType<UIManager>();
				}
				return _instance;
			}
		}

		public bool HasOpenPanel
		{
			get
			{
				if (_activePanel != null)
				{
					return _activePanel.IsOpen;
				}
				return false;
			}
		}

		public UIPanel ActivePanel => _activePanel;

		private void Awake()
		{
			if (_instance != null && _instance != this)
			{
				UnityEngine.Object.Destroy(base.gameObject);
				return;
			}
			_instance = this;
			UnityEngine.Object.DontDestroyOnLoad(base.gameObject);
			EnsureUIInfrastructure();
			GameObject gameObject = new GameObject("UI Display Fallback Camera");
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			_displayFallbackCamera = gameObject.AddComponent<Camera>();
			_displayFallbackCamera.targetDisplay = 0;
			_displayFallbackCamera.clearFlags = CameraClearFlags.Color;
			_displayFallbackCamera.backgroundColor = new Color(0.04f, 0.05f, 0.07f);
			_displayFallbackCamera.cullingMask = 0;
			_displayFallbackCamera.depth = -100f;
			EnsureEventOverlays();
		}

		private void LateUpdate()
		{
			int allCamerasCount = Camera.allCamerasCount;
			if (allCamerasCount > _activeCameras.Length)
			{
				Array.Resize(ref _activeCameras, allCamerasCount);
			}
			allCamerasCount = Camera.GetAllCameras(_activeCameras);
			for (int i = 0; i < allCamerasCount; i++)
			{
				Camera camera = _activeCameras[i];
				if (camera != _displayFallbackCamera && camera.targetDisplay == 0 && camera.targetTexture == null)
				{
					_displayFallbackCamera.enabled = false;
					return;
				}
			}
			_displayFallbackCamera.enabled = true;
		}

		private void Update()
		{
			if (DocumentPanel.IsOpen || Time.frameCount == DocumentPanel.LastClosedFrame)
			{
				return;
			}
			bool flag = GameManager.Instance != null && GameManager.Instance.ActiveModeId == "FPS";
			if (!flag && _panelCache.TryGetValue(typeof(FpsScoreboardPanel), out var value) && value != null && value.IsOpen)
			{
				value.Hide();
			}
			if (!DocumentPanel.IsOpen)
			{
				if (flag)
				{
					if (Input.GetKey(KeyCode.Tab))
					{
						FpsScoreboardPanel orCreatePanel = GetOrCreatePanel<FpsScoreboardPanel>();
						if (orCreatePanel != null && !_scoreSuppress)
						{
							orCreatePanel.Show();
						}
					}
					else
					{
						_scoreSuppress = false;
						FpsScoreboardPanel panel = GetPanel<FpsScoreboardPanel>();
						if (panel != null && panel.IsOpen)
						{
							panel.Hide();
						}
					}
				}
				else if (Input.GetKeyDown(KeyCode.Tab))
				{
					JournalPanel orCreatePanel2 = GetOrCreatePanel<JournalPanel>();
					if (orCreatePanel2 != null)
					{
						if (orCreatePanel2.IsOpen)
						{
							ClosePanel();
						}
						else
						{
							OpenPanel<JournalPanel>();
						}
					}
					return;
				}
			}
			if (!Input.GetKeyDown(KeyCode.Escape) || (_activePanel is ChoicePanel && _activePanel.IsOpen))
			{
				return;
			}
			if (RoundResultOverlay.IsSeriesResultVisible)
			{
				RoundResultOverlay.HandleEscape();
			}
			else
			{
				if (BioZSkillHub.IsOpen || Time.frameCount == BioZSkillHub.EscConsumedFrame)
				{
					return;
				}
				if (GameManager.Instance != null && GameManager.Instance.ActiveModeId == "FPS")
				{
					FpsScoreboardPanel panel2 = GetPanel<FpsScoreboardPanel>();
					if (panel2 != null && panel2.IsOpen)
					{
						panel2.Hide();
						_scoreSuppress = true;
						return;
					}
				}
				if (_activePanel != null && _panelStack.Count > 0)
				{
					ClosePanel();
				}
				else if (GameManager.Instance != null && (GameManager.Instance.CurrentState == GameState.Playing || GameManager.Instance.CurrentState == GameState.Dialogue))
				{
					OpenPanel<PauseMenuPanel>();
				}
				else if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused)
				{
					ClosePanel();
				}
			}
		}

		public T OpenPanel<T>() where T : UIPanel
		{
			Debug.Log("[UIManager] OpenPanel<" + typeof(T).Name + ">() called");
			T orCreatePanel = GetOrCreatePanel<T>();
			if ((UnityEngine.Object)orCreatePanel == (UnityEngine.Object)null)
			{
				Debug.LogError("[UIManager] GetOrCreatePanel<" + typeof(T).Name + ">() 返回 null！");
				return null;
			}
			Debug.Log($"[UIManager] Panel found/created: {orCreatePanel.gameObject.name}, IsOpen={orCreatePanel.IsOpen}, activeSelf={orCreatePanel.gameObject.activeSelf}");
			if (_activePanel != null && _activePanel.IsOpen)
			{
				Debug.Log("[UIManager] 压栈当前面板: " + _activePanel.GetType().Name);
				_panelStack.Push(_activePanel);
				_activePanel.Hide();
			}
			_activePanel = orCreatePanel;
			Debug.Log("[UIManager] 调用 panel.Show()...");
			_activePanel.Show();
			Debug.Log($"[UIManager] panel.Show() 返回，IsOpen={orCreatePanel.IsOpen}");
			if (orCreatePanel.layer >= PanelLayer.GameplayPopup)
			{
				EventBus.Publish(new OnGamePauseEvent
				{
					isPaused = true
				});
			}
			return orCreatePanel;
		}

		public void ClosePanel()
		{
			if (_activePanel != null)
			{
				_activePanel.Hide();
				_activePanel = null;
			}
			if (_panelStack.Count > 0)
			{
				UIPanel uIPanel = _panelStack.Pop();
				uIPanel.Show();
				_activePanel = uIPanel;
			}
			else
			{
				EventBus.Publish(new OnGamePauseEvent
				{
					isPaused = false
				});
			}
		}

		public void ClearAll()
		{
			while (_panelStack.Count > 0)
			{
				UIPanel uIPanel = _panelStack.Pop();
				if (uIPanel.IsOpen)
				{
					uIPanel.Hide();
				}
			}
			if (_activePanel != null)
			{
				_activePanel.Hide();
				_activePanel = null;
			}
			EventBus.Publish(new OnGamePauseEvent
			{
				isPaused = false
			});
		}

		public IEnumerator PrewarmHudPanelRoutine<T>() where T : UIPanel
		{
			T panel = GetOrCreatePanel<T>();
			if (!((UnityEngine.Object)panel == (UnityEngine.Object)null) && !panel.IsOpen)
			{
				panel.Show();
				yield return null;
				panel.Hide();
			}
		}

		public T GetPanel<T>() where T : UIPanel
		{
			Type typeFromHandle = typeof(T);
			if (_panelCache.TryGetValue(typeFromHandle, out var value) && value != null)
			{
				return value as T;
			}
			return UnityEngine.Object.FindObjectOfType<T>();
		}

		private T GetOrCreatePanel<T>() where T : UIPanel
		{
			Type typeFromHandle = typeof(T);
			if (_panelCache.TryGetValue(typeFromHandle, out var value))
			{
				return value as T;
			}
			T val = UnityEngine.Object.FindObjectOfType<T>();
			if ((UnityEngine.Object)val != (UnityEngine.Object)null)
			{
				_panelCache[typeFromHandle] = val;
				return val;
			}
			GameObject obj = new GameObject("Panel_" + typeFromHandle.Name);
			obj.transform.SetParent((_mainCanvas != null) ? _mainCanvas.transform : base.transform);
			obj.AddComponent<RectTransform>().anchorMin = Vector2.zero;
			obj.GetComponent<RectTransform>().anchorMax = Vector2.one;
			obj.GetComponent<RectTransform>().offsetMin = Vector2.zero;
			obj.GetComponent<RectTransform>().offsetMax = Vector2.zero;
			T val2 = obj.AddComponent<T>();
			_panelCache[typeFromHandle] = val2;
			return val2;
		}

		private void EnsureEventOverlays()
		{
			if (UnityEngine.Object.FindObjectOfType<NarrationOverlay>() == null)
			{
				GameObject obj = new GameObject("Overlay_Narration", typeof(RectTransform));
				obj.transform.SetParent(_mainCanvas.transform, worldPositionStays: false);
				StretchFull(obj.GetComponent<RectTransform>());
				obj.AddComponent<NarrationOverlay>();
				Debug.Log("[UIManager] 创建 NarrationOverlay（旁白层）");
			}
			if (UnityEngine.Object.FindObjectOfType<DialoguePanel>() == null)
			{
				GameObject obj2 = new GameObject("Panel_Dialogue", typeof(RectTransform));
				obj2.transform.SetParent(_mainCanvas.transform, worldPositionStays: false);
				StretchFull(obj2.GetComponent<RectTransform>());
				obj2.AddComponent<DialoguePanel>();
				Debug.Log("[UIManager] 创建 DialoguePanel（对话层）");
			}
			if (UnityEngine.Object.FindObjectOfType<ChoicePanel>() == null)
			{
				ChoicePanel orCreatePanel = GetOrCreatePanel<ChoicePanel>();
				if (orCreatePanel != null)
				{
					orCreatePanel.gameObject.SetActive(value: false);
				}
				Debug.Log("[UIManager] 预创建 ChoicePanel（待选择事件自动弹出）");
			}
			if (UnityEngine.Object.FindObjectOfType<InteractHint>() == null)
			{
				GameObject obj3 = new GameObject("Overlay_InteractHint", typeof(RectTransform));
				obj3.transform.SetParent(_mainCanvas.transform, worldPositionStays: false);
				StretchFull(obj3.GetComponent<RectTransform>());
				obj3.AddComponent<InteractHint>();
				Debug.Log("[UIManager] 创建 InteractHint（交互提示层）");
			}
			if (UnityEngine.Object.FindObjectOfType<DocumentPanel>() == null)
			{
				GameObject obj4 = new GameObject("Overlay_Document", typeof(RectTransform));
				obj4.transform.SetParent(_mainCanvas.transform, worldPositionStays: false);
				StretchFull(obj4.GetComponent<RectTransform>());
				obj4.AddComponent<DocumentPanel>();
				obj4.transform.SetAsLastSibling();
				Debug.Log("[UIManager] 创建 DocumentPanel（纸面文档弹窗层）");
			}
			if (UnityEngine.Object.FindObjectOfType<JournalPanel>() == null)
			{
				GameObject obj5 = new GameObject("Panel_Journal", typeof(RectTransform));
				obj5.transform.SetParent(_mainCanvas.transform, worldPositionStays: false);
				StretchFull(obj5.GetComponent<RectTransform>());
				obj5.AddComponent<JournalPanel>();
				obj5.SetActive(value: false);
				Debug.Log("[UIManager] 创建 JournalPanel（线索笔记面板）");
			}
		}

		private static void StretchFull(RectTransform rt)
		{
			rt.anchorMin = Vector2.zero;
			rt.anchorMax = Vector2.one;
			rt.offsetMin = Vector2.zero;
			rt.offsetMax = Vector2.zero;
		}

		private void EnsureUIInfrastructure()
		{
			if (EventSystem.current == null)
			{
				GameObject obj = new GameObject("EventSystem");
				obj.AddComponent<EventSystem>();
				obj.AddComponent<StandaloneInputModule>();
				Debug.Log("[UIManager] 自动创建 EventSystem");
			}
			_mainCanvas = UnityEngine.Object.FindObjectOfType<Canvas>();
			if (_mainCanvas == null)
			{
				GameObject gameObject = new GameObject("MainCanvas");
				gameObject.transform.SetParent(base.transform);
				_mainCanvas = gameObject.AddComponent<Canvas>();
				_mainCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
				_mainCanvas.sortingOrder = 0;
				gameObject.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
				gameObject.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1920f, 1080f);
				gameObject.GetComponent<CanvasScaler>().matchWidthOrHeight = 0.5f;
				gameObject.AddComponent<GraphicRaycaster>();
				gameObject.layer = ((LayerMask.NameToLayer("UI") == -1) ? 5 : LayerMask.NameToLayer("UI"));
				Debug.Log("[UIManager] 自动创建 MainCanvas");
			}
		}
	}
}
