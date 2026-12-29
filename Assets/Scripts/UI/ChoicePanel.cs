using System;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Story;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class ChoicePanel : UIPanel
	{
		private Text _promptText;

		private readonly List<Button> _optionButtons = new List<Button>();

		private bool _hasMadeChoice;

		private OnChoiceStartEvent _lastEvent;

		private Action _unsubChoiceStart;

		private Action _unsubNodeEnd;

		private Font _font;

		protected override void Awake()
		{
			base.Awake();
			layer = PanelLayer.GameplayPopup;
			_unsubChoiceStart = EventBus.Subscribe<OnChoiceStartEvent>(OnChoiceStart);
			_unsubNodeEnd = EventBus.Subscribe<OnNodeEndEvent>(OnNodeEnd);
		}

		protected void OnDestroy()
		{
			_unsubChoiceStart?.Invoke();
			_unsubNodeEnd?.Invoke();
		}

		private void OnChoiceStart(OnChoiceStartEvent e)
		{
			_lastEvent = e;
			if (base.IsOpen)
			{
				ClearOptions();
			}
			_hasMadeChoice = false;
			UIManager.Instance.OpenPanel<ChoicePanel>();
			PopulateOptions(e.prompt, e.options);
		}

		private void OnNodeEnd(OnNodeEndEvent e)
		{
			if (e.nodeType == NodeType.Choice && base.IsOpen)
			{
				_hasMadeChoice = true;
				_lastEvent = null;
				UIManager.Instance.ClosePanel();
			}
		}

		protected override void OnPanelOpened()
		{
			if (_promptText == null)
			{
				AutoBuildBase();
			}
			ClearOptions();
			if (!_hasMadeChoice && _lastEvent != null && StoryManager.Instance != null && StoryManager.Instance.IsWaitingForChoice)
			{
				Debug.Log("[ChoicePanel] 重开恢复 —— 用缓存事件重新填充选项");
				PopulateOptions(_lastEvent.prompt, _lastEvent.options);
			}
		}

		protected override void OnPanelClosed()
		{
			if (!_hasMadeChoice && StoryManager.Instance != null && StoryManager.Instance.IsWaitingForChoice)
			{
				Debug.LogWarning("[ChoicePanel] 选择面板被意外关闭（ESC）—— 剧情等待中，重新打开");
				ReopenNextFrame();
			}
			ClearOptions();
		}

		private void ReopenNextFrame()
		{
			GameObject gameObject = UIManager.Instance.gameObject;
			ChoicePanelReopenRunner choicePanelReopenRunner = gameObject.GetComponent<ChoicePanelReopenRunner>();
			if (choicePanelReopenRunner == null)
			{
				choicePanelReopenRunner = gameObject.AddComponent<ChoicePanelReopenRunner>();
			}
			choicePanelReopenRunner.Reopen();
		}

		private void PopulateOptions(string prompt, List<ChoiceOption> options)
		{
			ClearOptions();
			if (_promptText != null)
			{
				_promptText.text = (string.IsNullOrEmpty(prompt) ? "" : prompt);
			}
			if (options == null || options.Count == 0)
			{
				Debug.LogWarning("[ChoicePanel] Choice 节点没有选项 —— 自动继续");
				EventBus.Publish(new OnChoiceMadeEvent
				{
					optionIndex = 0
				});
				return;
			}
			_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			float num = -0.1f;
			float num2 = 0.11f;
			for (int i = 0; i < options.Count; i++)
			{
				StoryManager instance = StoryManager.Instance;
				if (options[i].requireFlags != null && options[i].requireFlags.Count > 0 && (instance == null || !instance.Flags.HasAll(options[i].requireFlags)))
				{
					Debug.Log($"[ChoicePanel] 选项 {i} requireFlags 未满足 —— 隐藏: {options[i].text}");
					continue;
				}
				int index = i;
				Button button = CreateOptionButton(options[i].text, new Vector2(0.5f, 0.5f + num));
				num -= num2;
				button.onClick.AddListener(delegate
				{
					if (!_hasMadeChoice)
					{
						_hasMadeChoice = true;
						Debug.Log($"[ChoicePanel] 玩家选择选项 {index}: {options[index].text}");
						EventBus.Publish(new OnChoiceMadeEvent
						{
							optionIndex = index
						});
					}
				});
				_optionButtons.Add(button);
			}
			for (int j = 0; j < _optionButtons.Count; j++)
			{
				Navigation navigation = default(Navigation);
				navigation.mode = Navigation.Mode.Explicit;
				navigation.selectOnUp = ((j > 0) ? _optionButtons[j - 1] : null);
				navigation.selectOnDown = ((j < _optionButtons.Count - 1) ? _optionButtons[j + 1] : null);
				Navigation navigation2 = navigation;
				_optionButtons[j].navigation = navigation2;
			}
			if (EventSystem.current != null && _optionButtons.Count > 0)
			{
				_optionButtons[0].Select();
			}
		}

		private void ClearOptions()
		{
			foreach (Button optionButton in _optionButtons)
			{
				if (optionButton != null)
				{
					UnityEngine.Object.Destroy(optionButton.gameObject);
				}
			}
			_optionButtons.Clear();
		}

		private void AutoBuildBase()
		{
			RectTransform component = GetComponent<RectTransform>();
			component.anchorMin = new Vector2(0.25f, 0.08f);
			component.anchorMax = new Vector2(0.75f, 0.62f);
			component.offsetMin = Vector2.zero;
			component.offsetMax = Vector2.zero;
			GameObject obj = new GameObject("Background", typeof(RectTransform), typeof(Image));
			obj.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform component2 = obj.GetComponent<RectTransform>();
			component2.anchorMin = Vector2.zero;
			component2.anchorMax = Vector2.one;
			component2.offsetMin = Vector2.zero;
			component2.offsetMax = Vector2.zero;
			obj.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.82f);
			GameObject gameObject = new GameObject("Prompt", typeof(RectTransform), typeof(Text));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform component3 = gameObject.GetComponent<RectTransform>();
			component3.anchorMin = new Vector2(0f, 1f);
			component3.anchorMax = new Vector2(1f, 1f);
			component3.pivot = new Vector2(0.5f, 0f);
			component3.sizeDelta = new Vector2(0f, 70f);
			component3.anchoredPosition = new Vector2(0f, -8f);
			_promptText = gameObject.GetComponent<Text>();
			_promptText.alignment = TextAnchor.UpperCenter;
			_promptText.fontSize = 26;
			_promptText.color = new Color(0.9f, 0.9f, 0.9f);
			_promptText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
		}

		private Button CreateOptionButton(string text, Vector2 anchorPos)
		{
			GameObject gameObject = new GameObject("Choice_" + text, typeof(RectTransform), typeof(Image), typeof(Button));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform component = gameObject.GetComponent<RectTransform>();
			component.anchorMin = anchorPos;
			component.anchorMax = anchorPos;
			component.sizeDelta = new Vector2(440f, 56f);
			component.anchoredPosition = Vector2.zero;
			gameObject.GetComponent<Image>().color = new Color(0.12f, 0.12f, 0.16f, 0.95f);
			Button component2 = gameObject.GetComponent<Button>();
			component2.transition = Selectable.Transition.ColorTint;
			ColorBlock colors = component2.colors;
			colors.normalColor = Color.white;
			colors.highlightedColor = new Color(0.5f, 0.3f, 0.7f, 1f);
			colors.pressedColor = new Color(0.4f, 0.25f, 0.6f, 1f);
			colors.selectedColor = new Color(0.5f, 0.3f, 0.7f, 1f);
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
			component4.font = ((_font != null) ? _font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
			return component2;
		}
	}
}
