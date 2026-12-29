using System;
using System.Collections.Generic;
using Dawn.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class JournalPanel : UIPanel
	{
		private Text _titleText;

		private Text _progressText;

		private RectTransform _listContent;

		private Text _detailText;

		private Text _emptyHint;

		private readonly List<GameObject> _listItems = new List<GameObject>();

		private readonly List<Button> _listButtons = new List<Button>();

		private readonly List<string> _evidenceIds = new List<string>();

		private readonly List<string> _evidenceTitles = new List<string>();

		private static readonly Dictionary<string, string> _bodyCache = new Dictionary<string, string>();

		private int _goalMet;

		private int _goalRequired;

		private bool _goalCompleted;

		private string _goalHint;

		private Action _unsubCollected;

		private Action _unsubGoalProgress;

		private Action _unsubDocDialogue;

		private string _pendingTitle;

		private string _pendingBody;

		protected override void Awake()
		{
			base.Awake();
			layer = PanelLayer.HUD;
		}

		protected override void OnPanelOpened()
		{
			if (_titleText == null)
			{
				AutoBuildUI();
			}
			RefreshList();
			RefreshProgress();
			CursorManager.PushUnlock(this);
		}

		protected override void OnPanelClosed()
		{
			CursorManager.PopUnlock(this);
		}

		private void Start()
		{
			if (_titleText == null)
			{
				AutoBuildUI();
			}
			_unsubCollected = EventBus.Subscribe<OnEvidenceCollectedEvent>(OnEvidenceCollected);
			_unsubGoalProgress = EventBus.Subscribe<OnGoalProgressEvent>(OnGoalProgress);
			_unsubDocDialogue = EventBus.Subscribe<OnDialogueStartEvent>(OnDocDialogue);
		}

		private void OnDestroy()
		{
			_unsubCollected?.Invoke();
			_unsubGoalProgress?.Invoke();
			_unsubDocDialogue?.Invoke();
		}

		private void OnEvidenceCollected(OnEvidenceCollectedEvent e)
		{
			if (string.IsNullOrEmpty(e.evidenceId) || _evidenceIds.Contains(e.evidenceId))
			{
				return;
			}
			_evidenceIds.Add(e.evidenceId);
			_evidenceTitles.Add(string.IsNullOrEmpty(e.title) ? e.evidenceId : e.title);
			if (_pendingTitle == e.title && !string.IsNullOrEmpty(_pendingBody))
			{
				if (!_bodyCache.ContainsKey(e.evidenceId))
				{
					_bodyCache[e.evidenceId] = _pendingBody;
				}
				_pendingTitle = null;
				_pendingBody = null;
			}
			if (base.IsOpen)
			{
				RefreshList();
			}
		}

		private void OnGoalProgress(OnGoalProgressEvent e)
		{
			_goalMet = e.met;
			_goalRequired = e.required;
			_goalCompleted = e.completed;
			if (!string.IsNullOrEmpty(e.hintText))
			{
				_goalHint = e.hintText;
			}
			if (base.IsOpen)
			{
				RefreshProgress();
			}
		}

		private void OnDocDialogue(OnDialogueStartEvent e)
		{
			if (e.style != "document" || string.IsNullOrEmpty(e.speakerName) || string.IsNullOrEmpty(e.text))
			{
				return;
			}
			for (int i = 0; i < _evidenceTitles.Count; i++)
			{
				if (_evidenceTitles[i] == e.speakerName && !_bodyCache.ContainsKey(_evidenceIds[i]))
				{
					_bodyCache[_evidenceIds[i]] = e.text;
					return;
				}
			}
			_pendingTitle = e.speakerName;
			_pendingBody = e.text;
		}

		private void RefreshList()
		{
			foreach (GameObject listItem in _listItems)
			{
				UnityEngine.Object.Destroy(listItem);
			}
			_listItems.Clear();
			_listButtons.Clear();
			bool flag = _evidenceIds.Count == 0;
			if (_emptyHint != null)
			{
				_emptyHint.gameObject.SetActive(flag);
			}
			if (flag)
			{
				return;
			}
			for (int i = 0; i < _evidenceIds.Count; i++)
			{
				string text = _evidenceIds[i];
				string text2 = _evidenceTitles[i];
				GameObject gameObject = new GameObject("Item_" + text, typeof(RectTransform));
				gameObject.transform.SetParent(_listContent, worldPositionStays: false);
				((RectTransform)gameObject.transform).sizeDelta = new Vector2(0f, 44f);
				Button button = gameObject.AddComponent<Button>();
				Image image = gameObject.AddComponent<Image>();
				image.color = new Color(1f, 1f, 1f, 0.06f);
				button.targetGraphic = image;
				GameObject obj = new GameObject("Label", typeof(RectTransform));
				obj.transform.SetParent(gameObject.transform, worldPositionStays: false);
				RectTransform obj2 = (RectTransform)obj.transform;
				obj2.anchorMin = Vector2.zero;
				obj2.anchorMax = Vector2.one;
				obj2.offsetMin = new Vector2(14f, 0f);
				obj2.offsetMax = new Vector2(-14f, 0f);
				Text text3 = obj.AddComponent<Text>();
				text3.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
				text3.fontSize = 20;
				text3.alignment = TextAnchor.MiddleLeft;
				text3.color = new Color(0.92f, 0.88f, 0.78f);
				text3.text = text2;
				text3.raycastTarget = false;
				string capturedId = text;
				string capturedTitle = text2;
				button.onClick.AddListener(delegate
				{
					ShowDetail(capturedId, capturedTitle);
				});
				_listItems.Add(gameObject);
				_listButtons.Add(button);
			}
		}

		private void ShowDetail(string id, string title)
		{
			if (!(_detailText == null))
			{
				if (_bodyCache.TryGetValue(id, out var value))
				{
					_detailText.text = "—— " + title + " ——\n\n" + value;
				}
				else
				{
					_detailText.text = "—— " + title + " ——\n\n（按 Tab 关闭笔记后，在场景中重新查看该证物可再次阅读）";
				}
			}
		}

		private void RefreshProgress()
		{
			if (_progressText == null)
			{
				return;
			}
			if (_goalRequired <= 0)
			{
				_progressText.text = ((_evidenceIds.Count > 0) ? $"已收集线索 {_evidenceIds.Count} 条" : "");
				_progressText.gameObject.SetActive(_evidenceIds.Count > 0);
				return;
			}
			string arg = (_goalCompleted ? " ✓ 已达成" : "");
			_progressText.text = $"线索 {_goalMet}/{_goalRequired}{arg}";
			if (!_goalCompleted && !string.IsNullOrEmpty(_goalHint))
			{
				Text progressText = _progressText;
				progressText.text = progressText.text + "\n" + _goalHint;
			}
			_progressText.gameObject.SetActive(value: true);
		}

		private void AutoBuildUI()
		{
			GameObject obj = new GameObject("Bg", typeof(RectTransform));
			obj.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform obj2 = (RectTransform)obj.transform;
			obj2.anchorMin = Vector2.zero;
			obj2.anchorMax = Vector2.one;
			obj2.offsetMin = Vector2.zero;
			obj2.offsetMax = Vector2.zero;
			Image image = obj.AddComponent<Image>();
			image.color = new Color(0.06f, 0.07f, 0.09f, 0.92f);
			image.raycastTarget = true;
			GameObject gameObject = new GameObject("Card", typeof(RectTransform));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform obj3 = (RectTransform)gameObject.transform;
			Vector2 vector3 = (obj3.anchorMin = (obj3.anchorMax = new Vector2(0.5f, 0.5f)));
			obj3.sizeDelta = new Vector2(900f, 560f);
			gameObject.AddComponent<Image>().color = new Color(0.12f, 0.13f, 0.16f, 0.98f);
			GameObject gameObject2 = new GameObject("Title", typeof(RectTransform));
			gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			RectTransform obj4 = (RectTransform)gameObject2.transform;
			obj4.anchorMin = new Vector2(0f, 1f);
			obj4.anchorMax = new Vector2(1f, 1f);
			obj4.pivot = new Vector2(0.5f, 1f);
			obj4.sizeDelta = new Vector2(-48f, 56f);
			obj4.anchoredPosition = new Vector2(0f, -16f);
			_titleText = MakeText("TitleText", gameObject2.transform, 30, new Color(0.95f, 0.9f, 0.8f), TextAnchor.MiddleLeft);
			_titleText.text = "线 索 笔 记\u3000（Tab 关闭）";
			GameObject gameObject3 = new GameObject("Progress", typeof(RectTransform));
			gameObject3.transform.SetParent(gameObject.transform, worldPositionStays: false);
			RectTransform obj5 = (RectTransform)gameObject3.transform;
			obj5.anchorMin = new Vector2(1f, 1f);
			obj5.anchorMax = new Vector2(1f, 1f);
			obj5.pivot = new Vector2(1f, 1f);
			obj5.sizeDelta = new Vector2(360f, 56f);
			obj5.anchoredPosition = new Vector2(-24f, -16f);
			_progressText = MakeText("ProgressText", gameObject3.transform, 18, new Color(0.85f, 0.72f, 0.45f), TextAnchor.UpperRight);
			_progressText.gameObject.SetActive(value: false);
			GameObject gameObject4 = new GameObject("ListPanel", typeof(RectTransform));
			gameObject4.transform.SetParent(gameObject.transform, worldPositionStays: false);
			RectTransform obj6 = (RectTransform)gameObject4.transform;
			obj6.anchorMin = new Vector2(0f, 0f);
			obj6.anchorMax = new Vector2(0f, 1f);
			obj6.pivot = new Vector2(0f, 0.5f);
			obj6.sizeDelta = new Vector2(340f, -130f);
			obj6.anchoredPosition = new Vector2(24f, 0f);
			gameObject4.AddComponent<RectMask2D>();
			ScrollRect scrollRect = gameObject4.AddComponent<ScrollRect>();
			gameObject4.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.04f);
			GameObject gameObject5 = new GameObject("Viewport", typeof(RectTransform));
			gameObject5.transform.SetParent(gameObject4.transform, worldPositionStays: false);
			RectTransform rectTransform = (RectTransform)gameObject5.transform;
			rectTransform.anchorMin = Vector2.zero;
			rectTransform.anchorMax = Vector2.one;
			rectTransform.offsetMin = Vector2.zero;
			rectTransform.offsetMax = Vector2.zero;
			rectTransform.AddComponent<RectMask2D>();
			GameObject obj7 = new GameObject("Content", typeof(RectTransform));
			obj7.transform.SetParent(gameObject5.transform, worldPositionStays: false);
			RectTransform rectTransform2 = (RectTransform)obj7.transform;
			rectTransform2.anchorMin = new Vector2(0f, 1f);
			rectTransform2.anchorMax = new Vector2(1f, 1f);
			rectTransform2.pivot = new Vector2(0.5f, 1f);
			rectTransform2.sizeDelta = new Vector2(0f, 0f);
			VerticalLayoutGroup verticalLayoutGroup = obj7.AddComponent<VerticalLayoutGroup>();
			verticalLayoutGroup.spacing = 6f;
			verticalLayoutGroup.padding = new RectOffset(0, 0, 8, 8);
			verticalLayoutGroup.childControlHeight = false;
			verticalLayoutGroup.childForceExpandHeight = false;
			verticalLayoutGroup.childForceExpandWidth = true;
			verticalLayoutGroup.childControlWidth = true;
			obj7.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			scrollRect.viewport = rectTransform;
			scrollRect.content = rectTransform2;
			scrollRect.horizontal = false;
			scrollRect.movementType = ScrollRect.MovementType.Clamped;
			scrollRect.scrollSensitivity = 24f;
			_listContent = rectTransform2;
			GameObject gameObject6 = new GameObject("EmptyHint", typeof(RectTransform));
			gameObject6.transform.SetParent(gameObject4.transform, worldPositionStays: false);
			RectTransform obj8 = (RectTransform)gameObject6.transform;
			obj8.anchorMin = Vector2.zero;
			obj8.anchorMax = Vector2.one;
			obj8.offsetMin = Vector2.zero;
			obj8.offsetMax = Vector2.zero;
			_emptyHint = MakeText("EmptyText", gameObject6.transform, 18, new Color(0.6f, 0.6f, 0.62f), TextAnchor.MiddleCenter);
			_emptyHint.text = "还没有收集到任何线索\n\n留意场景中可以查看的物件\n（按 Tab 关闭本面板）";
			GameObject gameObject7 = new GameObject("DetailPanel", typeof(RectTransform));
			gameObject7.transform.SetParent(gameObject.transform, worldPositionStays: false);
			RectTransform obj9 = (RectTransform)gameObject7.transform;
			obj9.anchorMin = new Vector2(1f, 0f);
			obj9.anchorMax = new Vector2(1f, 1f);
			obj9.pivot = new Vector2(1f, 0.5f);
			obj9.sizeDelta = new Vector2(-420f, -130f);
			obj9.anchoredPosition = new Vector2(-24f, 0f);
			gameObject7.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.04f);
			GameObject gameObject8 = new GameObject("DetailContent", typeof(RectTransform));
			gameObject8.transform.SetParent(gameObject7.transform, worldPositionStays: false);
			RectTransform obj10 = (RectTransform)gameObject8.transform;
			obj10.anchorMin = Vector2.zero;
			obj10.anchorMax = Vector2.one;
			obj10.offsetMin = new Vector2(18f, 16f);
			obj10.offsetMax = new Vector2(-18f, -16f);
			_detailText = MakeText("DetailText", gameObject8.transform, 20, new Color(0.9f, 0.87f, 0.8f), TextAnchor.UpperLeft);
			_detailText.text = "点击左侧线索查看详情";
		}

		private Text MakeText(string name, Transform parent, int fontSize, Color color, TextAnchor anchor)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			RectTransform obj2 = (RectTransform)obj.transform;
			obj2.anchorMin = Vector2.zero;
			obj2.anchorMax = Vector2.one;
			obj2.offsetMin = Vector2.zero;
			obj2.offsetMax = Vector2.zero;
			Text text = obj.AddComponent<Text>();
			text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			text.fontSize = fontSize;
			text.alignment = anchor;
			text.color = color;
			text.horizontalOverflow = HorizontalWrapMode.Wrap;
			text.verticalOverflow = VerticalWrapMode.Overflow;
			text.raycastTarget = false;
			return text;
		}
	}
}
