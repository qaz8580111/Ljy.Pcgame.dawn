using System;
using System.Collections;
using Dawn.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class DialoguePanel : MonoBehaviour
	{
		[Header("UI 绑定")]
		[Tooltip("整个对话面板的根对象 —— 用来 Show/Hide")]
		public GameObject panelRoot;

		[Tooltip("说话者名字 —— 留空则启动时自动构建")]
		public Text speakerNameText;

		[Tooltip("对话内容 —— 支持多行，留空则自动构建")]
		public Text dialogueText;

		[Tooltip("提示文字 —— 比如「按 E 继续」")]
		public Text continueHintText;

		[Header("动画")]
		[Tooltip("打字速度 —— 从 GameConfig 读取")]
		public float typingSpeed = 30f;

		[Tooltip("面板淡入淡出时间")]
		public float fadeDuration = 0.2f;

		[Tooltip("打字时是否显示「按E跳过」提示")]
		public bool showSkipHint = true;

		private Coroutine _typingCoroutine;

		private bool _isTyping;

		private string _fullText;

		private float _alpha;

		private Action _unsubStart;

		private Action _unsubAdvance;

		public static bool IsDialogueVisible { get; private set; }

		private void Start()
		{
			if (panelRoot == null || dialogueText == null)
			{
				AutoBuildUI();
			}
			_alpha = 0f;
			panelRoot.SetActive(value: false);
			typingSpeed = GameConfig.Instance.dialogueTypingSpeed;
			continueHintText?.gameObject.SetActive(value: false);
			_unsubStart = EventBus.Subscribe<OnDialogueStartEvent>(OnDialogueStart);
			_unsubAdvance = EventBus.Subscribe<OnPlayerInteractEvent>(OnAdvance);
		}

		private void AutoBuildUI()
		{
			GameObject gameObject = new GameObject("DialogueRoot", typeof(RectTransform));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform obj = (RectTransform)gameObject.transform;
			Vector2 vector3 = (obj.anchorMin = (obj.anchorMax = new Vector2(0.5f, 0f)));
			obj.pivot = new Vector2(0.5f, 0f);
			obj.sizeDelta = new Vector2(1100f, 200f);
			obj.anchoredPosition = new Vector2(0f, 30f);
			panelRoot = gameObject;
			speakerNameText = CreateLabel("SpeakerName", gameObject.transform, new Vector2(0.02f, 0.78f), new Vector2(0.6f, 1f), 20, new Color(0.9f, 0.8f, 0.45f), TextAnchor.LowerLeft);
			dialogueText = CreateLabel("DialogueText", gameObject.transform, new Vector2(0.02f, 0.1f), new Vector2(0.98f, 0.76f), 24, new Color(0.95f, 0.94f, 0.9f), TextAnchor.UpperLeft);
			continueHintText = CreateLabel("ContinueHint", gameObject.transform, new Vector2(0.7f, 0f), new Vector2(0.98f, 0.1f), 16, new Color(0.75f, 0.75f, 0.75f), TextAnchor.MiddleRight);
		}

		private Text CreateLabel(string name, Transform parent, Vector2 aMin, Vector2 aMax, int fontSize, Color color, TextAnchor anchor)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			RectTransform obj2 = (RectTransform)obj.transform;
			obj2.anchorMin = aMin;
			obj2.anchorMax = aMax;
			obj2.offsetMin = Vector2.zero;
			obj2.offsetMax = Vector2.zero;
			Text text = obj.AddComponent<Text>();
			text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			text.fontSize = fontSize;
			text.alignment = anchor;
			text.color = color;
			text.horizontalOverflow = HorizontalWrapMode.Wrap;
			text.verticalOverflow = VerticalWrapMode.Overflow;
			Outline outline = obj.AddComponent<Outline>();
			outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
			outline.effectDistance = new Vector2(1.5f, -1.5f);
			Shadow shadow = obj.AddComponent<Shadow>();
			shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
			shadow.effectDistance = new Vector2(2.5f, -2.5f);
			return text;
		}

		private void OnDestroy()
		{
			_unsubStart?.Invoke();
			_unsubAdvance?.Invoke();
		}

		private void OnDialogueStart(OnDialogueStartEvent e)
		{
			if (!(e.style == "document") && !(e.style == "keypad"))
			{
				StopAllCoroutines();
				StartCoroutine(FadePanel(fadeIn: true));
				if (speakerNameText != null)
				{
					speakerNameText.text = (string.IsNullOrEmpty(e.speakerName) ? "???" : e.speakerName);
				}
				_fullText = e.text ?? "";
				if (_typingCoroutine != null)
				{
					StopCoroutine(_typingCoroutine);
				}
				_typingCoroutine = StartCoroutine(TypeTextRoutine(_fullText));
			}
		}

		private void OnAdvance(OnPlayerInteractEvent e)
		{
			if (_isTyping)
			{
				FinishTyping();
			}
			else
			{
				StartCoroutine(FadePanel(fadeIn: false));
			}
		}

		private IEnumerator TypeTextRoutine(string text)
		{
			_isTyping = true;
			dialogueText.text = "";
			if (showSkipHint && continueHintText != null)
			{
				continueHintText.gameObject.SetActive(value: true);
			}
			foreach (char c in text)
			{
				dialogueText.text += c;
				yield return new WaitForSeconds(1f / Mathf.Max(typingSpeed, 1f));
			}
			_isTyping = false;
			if (continueHintText != null)
			{
				continueHintText.text = "按 E 继续";
			}
		}

		private void FinishTyping()
		{
			if (_typingCoroutine != null)
			{
				StopCoroutine(_typingCoroutine);
			}
			dialogueText.text = _fullText;
			_isTyping = false;
			if (continueHintText != null)
			{
				continueHintText.text = "按 E 继续";
			}
		}

		private IEnumerator FadePanel(bool fadeIn)
		{
			if (fadeIn)
			{
				IsDialogueVisible = true;
				panelRoot.SetActive(value: true);
				float elapsed2 = 0f;
				while (elapsed2 < fadeDuration)
				{
					elapsed2 += Time.deltaTime;
					_alpha = Mathf.Clamp01(elapsed2 / fadeDuration);
					SetPanelAlpha(_alpha);
					yield return null;
				}
				SetPanelAlpha(1f);
			}
			else
			{
				float elapsed2 = 0f;
				while (elapsed2 < fadeDuration)
				{
					elapsed2 += Time.deltaTime;
					_alpha = Mathf.Clamp01(1f - elapsed2 / fadeDuration);
					SetPanelAlpha(_alpha);
					yield return null;
				}
				panelRoot.SetActive(value: false);
				SetPanelAlpha(0f);
				IsDialogueVisible = false;
			}
		}

		private void SetPanelAlpha(float a)
		{
			Graphic[] componentsInChildren = panelRoot.GetComponentsInChildren<Graphic>();
			foreach (Graphic obj in componentsInChildren)
			{
				Color color = obj.color;
				color.a = a;
				obj.color = color;
			}
		}
	}
}
