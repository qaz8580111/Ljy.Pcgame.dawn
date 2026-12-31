using Dawn.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class MainMenuPanel : UIPanel
	{
		[Header("按钮（可选，留空则自动创建）")]
		public Button btnNewGame;

		public Button btnSettings;

		public Button btnQuit;

		[Header("标题（可选）")]
		public Text titleText;

		public Text versionText;

		private void Reset()
		{
			layer = PanelLayer.MainMenu;
		}

		protected override void OnPanelOpened()
		{
			Debug.Log("[MainMenuPanel] OnPanelOpened() 被调用了！Panel GO=" + base.gameObject.name);
			CursorManager.ResetToMenu();
			if (GameManager.Instance == null)
			{
				new GameObject("[GameManager]").AddComponent<GameManager>();
				Debug.Log("[MainMenuPanel] 补创建 GameManager");
			}
			bool flag = btnNewGame == null && btnSettings == null && btnQuit == null;
			Debug.Log($"[MainMenuPanel] allNull={flag}  btnNewGame={btnNewGame != null}  Canvas.GetComponentInParent<Canvas>()={GetComponentInParent<Canvas>() != null}");
			if (flag)
			{
				Debug.Log("[MainMenuPanel] >>> 触发 AutoBuildMenu()");
				AutoBuildMenu();
			}
			if (btnNewGame != null)
			{
				btnNewGame.onClick.AddListener(OnNewGame);
				Debug.Log("[MainMenuPanel] btnNewGame 绑定成功");
			}
			if (btnSettings != null)
			{
				btnSettings.onClick.AddListener(OnSettings);
			}
			if (btnQuit != null)
			{
				btnQuit.onClick.AddListener(OnQuit);
			}
			if (titleText != null)
			{
				titleText.text = "曙光";
				titleText.fontSize = 96;
				titleText.fontStyle = FontStyle.Bold;
				titleText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 128f);
			}
			if (versionText != null)
			{
				versionText.text = "v1.2.5";
			}
			if (GameManager.Instance != null)
			{
				GameManager.Instance.ChangeState(GameState.Menu);
			}
			Button button = ((btnNewGame != null) ? btnNewGame : ((btnSettings != null) ? btnSettings : btnQuit));
			if (button != null && EventSystem.current != null)
			{
				button.Select();
			}
			Debug.Log("[MainMenuPanel] ✅ 主菜单已打开（UI 构建完成）");
		}

		protected override void OnPanelClosed()
		{
			if (btnNewGame != null)
			{
				btnNewGame.onClick.RemoveAllListeners();
			}
			if (btnSettings != null)
			{
				btnSettings.onClick.RemoveAllListeners();
			}
			if (btnQuit != null)
			{
				btnQuit.onClick.RemoveAllListeners();
			}
		}

		private void AutoBuildMenu()
		{
			Debug.Log("[MainMenuPanel] 开始自动构建 UI...");
			GameObject gameObject = base.gameObject;
			RectTransform rectTransform = gameObject.GetComponent<RectTransform>();
			if (rectTransform == null)
			{
				rectTransform = gameObject.AddComponent<RectTransform>();
			}
			rectTransform.anchorMin = Vector2.zero;
			rectTransform.anchorMax = Vector2.one;
			rectTransform.offsetMin = Vector2.zero;
			rectTransform.offsetMax = Vector2.zero;
			CreateBackground(rectTransform);
			titleText = CreateLabel(gameObject.transform, "曙光", new Vector2(0.5f, 0.82f), 96, TextAnchor.MiddleCenter, Color.white);
			string[] array = new string[3] { "开始新游戏", "设置", "退出" };
			float num = 0.55f;
			float num2 = 0.08f;
			Button[] array2 = new Button[array.Length];
			for (int i = 0; i < array.Length; i++)
			{
				array2[i] = CreateButton(anchorPos: new Vector2(0.5f, num - (float)i * num2), parent: gameObject.transform, text: array[i]);
			}
			btnNewGame = array2[0];
			btnSettings = array2[1];
			btnQuit = array2[2];
			versionText = CreateLabel(gameObject.transform, "v1.2.5", new Vector2(0.5f, 0.03f), 14, TextAnchor.MiddleCenter, new Color(0.5f, 0.5f, 0.5f));
			for (int j = 0; j < array2.Length; j++)
			{
				Navigation navigation = default(Navigation);
				navigation.mode = Navigation.Mode.Explicit;
				navigation.selectOnUp = ((j > 0) ? array2[j - 1] : null);
				navigation.selectOnDown = ((j < array2.Length - 1) ? array2[j + 1] : null);
				navigation.selectOnLeft = array2[j];
				navigation.selectOnRight = array2[j];
				Navigation navigation2 = navigation;
				array2[j].navigation = navigation2;
			}
			Debug.Log("[MainMenuPanel] UI 自动构建完成（3 按钮 + 2 文字标签）");
		}

		private Button CreateButton(Transform parent, string text, Vector2 anchorPos)
		{
			GameObject gameObject = new GameObject("Btn_" + text, typeof(RectTransform), typeof(Image), typeof(Button));
			gameObject.transform.SetParent(parent, worldPositionStays: false);
			RectTransform component = gameObject.GetComponent<RectTransform>();
			component.anchorMin = anchorPos;
			component.anchorMax = anchorPos;
			component.sizeDelta = new Vector2(280f, 56f);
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
			component4.fontSize = 22;
			component4.color = Color.white;
			component4.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			return component2;
		}

		private Text CreateLabel(Transform parent, string text, Vector2 anchorPos, int fontSize, TextAnchor anchor, Color color)
		{
			GameObject obj = new GameObject("Label_" + text, typeof(RectTransform), typeof(Text));
			obj.transform.SetParent(parent, worldPositionStays: false);
			RectTransform component = obj.GetComponent<RectTransform>();
			component.anchorMin = anchorPos;
			component.anchorMax = anchorPos;
			component.sizeDelta = new Vector2(800f, 40f);
			component.anchoredPosition = Vector2.zero;
			Text component2 = obj.GetComponent<Text>();
			component2.text = text;
			component2.alignment = anchor;
			component2.fontSize = fontSize;
			component2.color = color;
			component2.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			return component2;
		}

		private void CreateBackground(RectTransform parent)
		{
			GameObject obj = new GameObject("Background", typeof(RectTransform), typeof(Image));
			obj.transform.SetParent(parent, worldPositionStays: false);
			RectTransform component = obj.GetComponent<RectTransform>();
			component.anchorMin = Vector2.zero;
			component.anchorMax = Vector2.one;
			component.offsetMin = Vector2.zero;
			component.offsetMax = Vector2.zero;
			obj.GetComponent<Image>().color = new Color(0.05f, 0.05f, 0.08f, 1f);
			obj.transform.SetAsFirstSibling();
		}

		protected virtual void OnNewGame()
		{
			UIManager.Instance.OpenPanel<FpsRoomPanel>();
		}

		protected virtual void OnSettings()
		{
			Debug.Log("[MainMenuPanel] 打开设置");
			UIManager.Instance.OpenPanel<SettingsPanel>();
		}

		protected virtual void OnQuit()
		{
			Debug.Log("[MainMenuPanel] 退出游戏");
#if UNITY_EDITOR
			UnityEditor.EditorApplication.isPlaying = false;
#else
			Application.Quit();
#endif
		}
	}
}
