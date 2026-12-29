using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class DocumentPanel : MonoBehaviour
	{
		private GameObject _root;

		private Image _backdrop;

		private RectTransform _paperRect;

		private Image _paperImage;

		private Text _titleText;

		private Text _contentText;

		private Text _closeHint;

		private const float PaperWidth = 760f;

		private const float PaperHeight = 520f;

		private const float PopDuration = 0.22f;

		private bool _opening;

		private float _paperTilt;

		private static Sprite _paperSprite;

		private Action _unsubNarration;

		private Action _unsubDialogue;

		private readonly Dictionary<Graphic, float> _baseAlphas = new Dictionary<Graphic, float>();

		public static bool IsOpen { get; private set; }

		public static int LastClosedFrame { get; private set; } = -1;


		private void Start()
		{
			AutoBuildUI();
			_root.SetActive(value: false);
			IsOpen = false;
			_unsubNarration = EventBus.Subscribe<OnNarrationEvent>(OnNarration);
			_unsubDialogue = EventBus.Subscribe<OnDialogueStartEvent>(OnDialogue);
		}

		private void OnDestroy()
		{
			_unsubNarration?.Invoke();
			_unsubDialogue?.Invoke();
			CursorManager.PopUnlock(this);
			if (IsOpen)
			{
				Time.timeScale = 1f;
				IsOpen = false;
			}
		}

		private void Update()
		{
			if (IsOpen && !_opening && ((Keyboard.current != null && (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.escapeKey.wasPressedThisFrame)) || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)))
			{
				Close();
			}
		}

		private void OnNarration(OnNarrationEvent e)
		{
			if (e.style == "document")
			{
				Open(e.text, null);
			}
		}

		private void OnDialogue(OnDialogueStartEvent e)
		{
			if (e.style == "document")
			{
				Open(e.text, e.speakerName);
			}
		}

		private void Open(string content, string title)
		{
			if (!IsOpen)
			{
				Time.timeScale = 0f;
				CursorManager.PushUnlock(this);
				_contentText.text = content ?? "";
				bool flag = !string.IsNullOrEmpty(title);
				_titleText.transform.parent.gameObject.SetActive(flag);
				if (flag)
				{
					_titleText.text = title;
				}
				_paperTilt = UnityEngine.Random.Range(-1.5f, 1.5f);
				_paperRect.localRotation = Quaternion.Euler(0f, 0f, _paperTilt);
				_root.SetActive(value: true);
				IsOpen = true;
				_opening = true;
				StartCoroutine(PopInRoutine());
			}
		}

		private void Close()
		{
			IsOpen = false;
			_opening = false;
			LastClosedFrame = Time.frameCount;
			_root.SetActive(value: false);
			if (GameManager.Instance == null || GameManager.Instance.CurrentState != GameState.Paused)
			{
				Time.timeScale = 1f;
			}
			CursorManager.PopUnlock(this);
			EventBus.Publish(new OnDocumentClosedEvent());
		}

		private IEnumerator PopInRoutine()
		{
			try
			{
				_paperRect.localScale = Vector3.one * 0.92f;
				SetAlpha(0f);
				_backdrop.color = new Color(0f, 0f, 0f, 0f);
				float t = 0f;
				while (t < 0.22f)
				{
					t += Time.unscaledDeltaTime;
					float num = Mathf.Clamp01(t / 0.22f);
					float t2 = 1f + 2.7f * Mathf.Pow(num - 1f, 3f) + 1.7f * Mathf.Pow(num - 1f, 2f);
					_paperRect.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, t2);
					SetAlpha(num);
					_backdrop.color = new Color(0f, 0f, 0f, 0.65f * num);
					yield return null;
				}
				_paperRect.localScale = Vector3.one;
				SetAlpha(1f);
				_backdrop.color = new Color(0f, 0f, 0f, 0.65f);
			}
			finally
			{
				_opening = false;
			}
		}

		private void SetAlpha(float a)
		{
			Graphic[] componentsInChildren = _paperRect.GetComponentsInChildren<Graphic>();
			foreach (Graphic graphic in componentsInChildren)
			{
				float value;
				float num = (_baseAlphas.TryGetValue(graphic, out value) ? value : 1f);
				Color color = graphic.color;
				color.a = a * num;
				graphic.color = color;
			}
		}

		private void AutoBuildUI()
		{
			_root = new GameObject("DocumentRoot", typeof(RectTransform));
			_root.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform obj = (RectTransform)_root.transform;
			obj.anchorMin = Vector2.zero;
			obj.anchorMax = Vector2.one;
			obj.offsetMin = Vector2.zero;
			obj.offsetMax = Vector2.zero;
			GameObject gameObject = new GameObject("Backdrop", typeof(RectTransform));
			gameObject.transform.SetParent(_root.transform, worldPositionStays: false);
			RectTransform obj2 = (RectTransform)gameObject.transform;
			obj2.anchorMin = Vector2.zero;
			obj2.anchorMax = Vector2.one;
			obj2.offsetMin = Vector2.zero;
			obj2.offsetMax = Vector2.zero;
			_backdrop = gameObject.AddComponent<Image>();
			_backdrop.color = new Color(0f, 0f, 0f, 0.65f);
			_backdrop.raycastTarget = true;
			GameObject gameObject2 = new GameObject("Paper", typeof(RectTransform));
			gameObject2.transform.SetParent(_root.transform, worldPositionStays: false);
			_paperRect = (RectTransform)gameObject2.transform;
			_paperRect.sizeDelta = new Vector2(760f, 520f);
			_paperImage = gameObject2.AddComponent<Image>();
			_paperImage.sprite = GetPaperSprite();
			_paperImage.type = Image.Type.Sliced;
			GameObject gameObject3 = new GameObject("TitleRow", typeof(RectTransform));
			gameObject3.transform.SetParent(gameObject2.transform, worldPositionStays: false);
			RectTransform obj3 = (RectTransform)gameObject3.transform;
			obj3.anchorMin = new Vector2(0f, 1f);
			obj3.anchorMax = new Vector2(1f, 1f);
			obj3.pivot = new Vector2(0.5f, 1f);
			obj3.sizeDelta = new Vector2(-112f, 64f);
			obj3.anchoredPosition = new Vector2(0f, -33.600002f);
			_titleText = MakeInkText("Title", gameObject3.transform, new Vector2(0f, 0.35f), new Vector2(1f, 1f), 26, new Color(0.24f, 0.16f, 0.1f), TextAnchor.LowerLeft);
			GameObject obj4 = new GameObject("Divider", typeof(RectTransform));
			obj4.transform.SetParent(gameObject3.transform, worldPositionStays: false);
			RectTransform obj5 = (RectTransform)obj4.transform;
			obj5.anchorMin = new Vector2(0f, 0f);
			obj5.anchorMax = new Vector2(1f, 0f);
			obj5.pivot = new Vector2(0.5f, 0f);
			obj5.sizeDelta = new Vector2(0f, 2f);
			Image image = obj4.AddComponent<Image>();
			image.color = new Color(0.45f, 0.35f, 0.24f, 0.55f);
			image.raycastTarget = false;
			_baseAlphas[image] = 0.55f;
			GameObject gameObject4 = new GameObject("Content", typeof(RectTransform));
			gameObject4.transform.SetParent(gameObject2.transform, worldPositionStays: false);
			RectTransform obj6 = (RectTransform)gameObject4.transform;
			obj6.anchorMin = Vector2.zero;
			obj6.anchorMax = Vector2.one;
			obj6.offsetMin = new Vector2(56f, 66f);
			obj6.offsetMax = new Vector2(-56f, -107.600006f);
			_contentText = MakeInkText("Content", gameObject4.transform, Vector2.zero, Vector2.one, 24, new Color(0.22f, 0.15f, 0.1f), TextAnchor.UpperLeft);
			GameObject gameObject5 = new GameObject("CloseHint", typeof(RectTransform));
			gameObject5.transform.SetParent(gameObject2.transform, worldPositionStays: false);
			RectTransform obj7 = (RectTransform)gameObject5.transform;
			obj7.anchorMin = new Vector2(1f, 0f);
			obj7.anchorMax = new Vector2(1f, 0f);
			obj7.pivot = new Vector2(1f, 0f);
			obj7.sizeDelta = new Vector2(300f, 30f);
			obj7.anchoredPosition = new Vector2(-18f, 14f);
			_closeHint = MakeInkText("Hint", gameObject5.transform, Vector2.zero, Vector2.one, 16, new Color(0.35f, 0.28f, 0.2f, 0.8f), TextAnchor.LowerRight);
			_closeHint.text = "按 E / 点击 关闭";
		}

		private Text MakeInkText(string name, Transform parent, Vector2 aMin, Vector2 aMax, int fontSize, Color color, TextAnchor anchor)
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
			text.raycastTarget = false;
			_baseAlphas[text] = color.a;
			return text;
		}

		private static Sprite GetPaperSprite()
		{
			if (_paperSprite != null)
			{
				return _paperSprite;
			}
			Texture2D texture2D = new Texture2D(256, 256, TextureFormat.RGB24, mipChain: false)
			{
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear
			};
			Color color = new Color(0.914f, 0.855f, 0.722f);
			System.Random random = new System.Random(20260101);
			Color[] array = new Color[65536];
			for (int i = 0; i < 256; i++)
			{
				for (int j = 0; j < 256; j++)
				{
					float num = (float)j / 255f;
					float num2 = (float)i / 255f;
					float num3 = (float)(random.NextDouble() - 0.5) * 0.08f;
					float num4 = Mathf.Sin(num * 23.7f + num2 * 11.3f) * 0.018f + Mathf.Sin(num * 5.1f - num2 * 17.9f) * 0.022f;
					float num5 = Mathf.Clamp01(Mathf.Min(Mathf.Min(num, 1f - num), Mathf.Min(num2, 1f - num2)) / 0.18f);
					float num6 = Mathf.Lerp(0.78f, 1f, num5) + num3 + num4;
					Color color2 = (array[i * 256 + j] = new Color(Mathf.Clamp01(color.r * num6 + (1f - num5) * 0.015f), Mathf.Clamp01(color.g * num6), Mathf.Clamp01(color.b * num6 - (1f - num5) * 0.03f)));
				}
			}
			texture2D.SetPixels(array);
			texture2D.Apply();
			_paperSprite = Sprite.Create(texture2D, new Rect(0f, 0f, 256f, 256f), new Vector2(0.5f, 0.5f), 100f);
			_paperSprite.name = "NS_Paper";
			return _paperSprite;
		}
	}
}
