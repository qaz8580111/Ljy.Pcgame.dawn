using System.Collections.Generic;
using Dawn.Audio;
using Dawn.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class PauseMenuPanel : UIPanel
	{
		[Header("按钮")]
		public Button btnResume;

		public Button btnSettings;

		public Button btnReturnToMenu;

		public Button btnQuit;

		[Header("标题")]
		public TMP_Text titleText;

		private void Reset()
		{
			layer = PanelLayer.GameplayPopup;
		}

		protected override void OnPanelOpened()
		{
			if (btnResume == null && btnSettings == null && btnReturnToMenu == null && btnQuit == null)
			{
				AutoBuildUI();
			}
			Time.timeScale = 0f;
			if (GameManager.Instance != null)
			{
				GameManager.Instance.ChangeState(GameState.Paused);
			}
			EventBus.Publish(new OnGamePauseEvent
			{
				isPaused = true
			});
			if (btnResume != null)
			{
				btnResume.onClick.AddListener(OnResume);
			}
			if (btnSettings != null)
			{
				btnSettings.onClick.AddListener(OnSettings);
			}
			if (btnReturnToMenu != null)
			{
				btnReturnToMenu.onClick.AddListener(OnReturnToMenu);
			}
			if (btnQuit != null)
			{
				btnQuit.onClick.AddListener(OnQuit);
			}
			if (titleText != null)
			{
				titleText.text = "游戏暂停";
			}
			List<Button> list = new List<Button> { btnResume, btnSettings, btnReturnToMenu, btnQuit };
			list.RemoveAll((Button b) => b == null);
			for (int i = 0; i < list.Count; i++)
			{
				list[i].GetComponent<RectTransform>();
				Navigation navigation = default(Navigation);
				navigation.mode = Navigation.Mode.Explicit;
				navigation.selectOnUp = ((i > 0) ? list[i - 1] : null);
				navigation.selectOnDown = ((i < list.Count - 1) ? list[i + 1] : null);
				navigation.selectOnLeft = list[i];
				navigation.selectOnRight = list[i];
				Navigation navigation2 = navigation;
				list[i].navigation = navigation2;
			}
			if (btnResume != null && EventSystem.current != null)
			{
				btnResume.Select();
			}
			AudioManager.Instance?.PlayHaptics(0.1f, 0.3f);
			Debug.Log("[PauseMenuPanel] 暂停菜单打开，Time.timeScale=0");
		}

		protected override void OnPanelClosed()
		{
			Time.timeScale = 1f;
			if (GameManager.Instance != null)
			{
				GameManager.Instance.ChangeState(GameState.Playing);
			}
			EventBus.Publish(new OnGamePauseEvent
			{
				isPaused = false
			});
			if (btnResume != null)
			{
				btnResume.onClick.RemoveAllListeners();
			}
			if (btnSettings != null)
			{
				btnSettings.onClick.RemoveAllListeners();
			}
			if (btnReturnToMenu != null)
			{
				btnReturnToMenu.onClick.RemoveAllListeners();
			}
			if (btnQuit != null)
			{
				btnQuit.onClick.RemoveAllListeners();
			}
			Debug.Log("[PauseMenuPanel] 暂停菜单关闭，Time.timeScale=1");
		}

		protected virtual void OnResume()
		{
			UIManager.Instance.ClosePanel();
		}

		protected virtual void OnSettings()
		{
			UIManager.Instance.OpenPanel<SettingsPanel>();
		}

		protected virtual void OnReturnToMenu()
		{
			if (GameManager.Instance != null)
			{
				GameManager.Instance.ExitGameplayMode();
			}
			UIManager.Instance.ClearAll();
			Time.timeScale = 1f;
			CursorManager.ResetToMenu();
			if (GameManager.Instance != null)
			{
				GameManager.Instance.ChangeState(GameState.Menu);
			}
			UIManager.Instance.OpenPanel<MainMenuPanel>();
		}

		protected virtual void OnQuit()
		{
			Debug.Log("[PauseMenuPanel] 退出游戏");
#if UNITY_EDITOR
			UnityEditor.EditorApplication.isPlaying = false;
#else
			Application.Quit();
#endif
		}

		private void AutoBuildUI()
		{
			RectTransform rectTransform = GetComponent<RectTransform>();
			if (rectTransform == null)
			{
				rectTransform = base.gameObject.AddComponent<RectTransform>();
			}
			rectTransform.anchorMin = Vector2.zero;
			rectTransform.anchorMax = Vector2.one;
			rectTransform.offsetMin = Vector2.zero;
			rectTransform.offsetMax = Vector2.zero;
			GameObject obj = new GameObject("Background", typeof(RectTransform), typeof(Image));
			obj.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform component = obj.GetComponent<RectTransform>();
			component.anchorMin = Vector2.zero;
			component.anchorMax = Vector2.one;
			component.offsetMin = Vector2.zero;
			component.offsetMax = Vector2.zero;
			obj.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.75f);
			obj.transform.SetAsFirstSibling();
			GameObject obj2 = new GameObject("Title", typeof(RectTransform), typeof(Text));
			obj2.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform component2 = obj2.GetComponent<RectTransform>();
			Vector2 vector3 = (component2.anchorMin = (component2.anchorMax = new Vector2(0.5f, 0.78f)));
			component2.sizeDelta = new Vector2(600f, 60f);
			component2.anchoredPosition = Vector2.zero;
			Text component3 = obj2.GetComponent<Text>();
			component3.text = "游戏暂停";
			component3.alignment = TextAnchor.MiddleCenter;
			component3.fontSize = 48;
			component3.color = Color.white;
			component3.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			List<(string, int)> obj3 = new List<(string, int)>
			{
				("继续游戏", 0),
				("设置", 1),
				("返回主菜单", 2),
				("退出游戏", 3)
			};
			float num = 0.6f;
			float num2 = 0.1f;
			foreach (var item3 in obj3)
			{
				string item = item3.Item1;
				int item2 = item3.Item2;
				Button button = CreateButton(base.transform, item, new Vector2(0.5f, num - (float)item2 * num2));
				switch (item2)
				{
				case 0:
					btnResume = button;
					break;
				case 1:
					btnSettings = button;
					break;
				case 2:
					btnReturnToMenu = button;
					break;
				case 3:
					btnQuit = button;
					break;
				}
			}
			Debug.Log("[PauseMenuPanel] ✅ 暂停菜单 UI 自动构建完成（4 按钮 + 标题）");
		}

		private Button CreateButton(Transform parent, string text, Vector2 anchorPos)
		{
			GameObject gameObject = new GameObject("Btn_" + text, typeof(RectTransform), typeof(Image), typeof(Button));
			gameObject.transform.SetParent(parent, worldPositionStays: false);
			RectTransform component = gameObject.GetComponent<RectTransform>();
			component.anchorMin = anchorPos;
			component.anchorMax = anchorPos;
			component.sizeDelta = new Vector2(320f, 60f);
			component.anchoredPosition = Vector2.zero;
			gameObject.GetComponent<Image>().color = new Color(0.15f, 0.15f, 0.18f, 0.95f);
			Button component2 = gameObject.GetComponent<Button>();
			component2.transition = Selectable.Transition.ColorTint;
			ColorBlock colors = component2.colors;
			colors.normalColor = Color.white;
			colors.highlightedColor = new Color(0.3f, 0.6f, 1f, 1f);
			colors.pressedColor = new Color(0.2f, 0.5f, 0.9f, 1f);
			colors.selectedColor = new Color(0.3f, 0.6f, 1f, 1f);
			component2.colors = colors;
			GameObject obj = new GameObject("Label", typeof(RectTransform), typeof(Text));
			obj.transform.SetParent(gameObject.transform, worldPositionStays: false);
			RectTransform component3 = obj.GetComponent<RectTransform>();
			component3.anchorMin = Vector2.zero;
			component3.anchorMax = Vector2.one;
			component3.offsetMin = Vector2.zero;
			component3.offsetMax = Vector2.zero;
			Text component4 = obj.GetComponent<Text>();
			component4.text = text;
			component4.alignment = TextAnchor.MiddleCenter;
			component4.fontSize = 24;
			component4.color = Color.white;
			component4.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			return component2;
		}
	}
}
