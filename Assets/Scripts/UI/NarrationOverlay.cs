using System;
using System.Collections;
using Dawn.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class NarrationOverlay : MonoBehaviour
	{
		[Header("UI 绑定")]
		[Tooltip("旁白面板根对象")]
		public GameObject panelRoot;

		[Tooltip("旁白文字 —— 留空则启动时自动构建")]
		public Text narrationText;

		[Header("动画")]
		[Tooltip("文字打字速度 —— 从 GameConfig 读取")]
		public float typingSpeed = 20f;

		[Tooltip("淡入淡出时间")]
		public float fadeDuration = 0.5f;

		[Tooltip("行间距")]
		public float lineSpacing = 1.2f;

		[Header("布局")]
		[Tooltip("距屏幕底部的基准高度 —— 位于交互提示行之上")]
		public float bottomY = 105f;

		[Tooltip("对话面板可见时的抬高高度 —— 避免与对话文字重叠")]
		public float dialogueVisibleY = 255f;

		private Action _unsubNarration;

		private void Start()
		{
			if (panelRoot == null || narrationText == null)
			{
				AutoBuildUI();
			}
			panelRoot.SetActive(value: false);
			typingSpeed = GameConfig.Instance.narrationTypingSpeed;
			_unsubNarration = EventBus.Subscribe<OnNarrationEvent>(OnNarration);
		}

		private void AutoBuildUI()
		{
			GameObject gameObject = new GameObject("NarrationRoot", typeof(RectTransform));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform obj = (RectTransform)gameObject.transform;
			Vector2 vector3 = (obj.anchorMin = (obj.anchorMax = new Vector2(0.5f, 0f)));
			obj.pivot = new Vector2(0.5f, 0f);
			obj.sizeDelta = new Vector2(1000f, 130f);
			obj.anchoredPosition = new Vector2(0f, bottomY);
			panelRoot = gameObject;
			GameObject obj2 = new GameObject("Text", typeof(RectTransform));
			obj2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			RectTransform obj3 = (RectTransform)obj2.transform;
			obj3.anchorMin = Vector2.zero;
			obj3.anchorMax = Vector2.one;
			obj3.offsetMin = Vector2.zero;
			obj3.offsetMax = Vector2.zero;
			Text text = obj2.AddComponent<Text>();
			text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			text.fontSize = 26;
			text.alignment = TextAnchor.MiddleCenter;
			text.color = new Color(0.95f, 0.94f, 0.9f);
			text.horizontalOverflow = HorizontalWrapMode.Wrap;
			text.verticalOverflow = VerticalWrapMode.Overflow;
			Outline outline = obj2.AddComponent<Outline>();
			outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
			outline.effectDistance = new Vector2(1.5f, -1.5f);
			Shadow shadow = obj2.AddComponent<Shadow>();
			shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
			shadow.effectDistance = new Vector2(3f, -3f);
			narrationText = text;
		}

		private void UpdatePosition()
		{
			float y = (DialoguePanel.IsDialogueVisible ? dialogueVisibleY : bottomY);
			((RectTransform)panelRoot.transform).anchoredPosition = new Vector2(0f, y);
		}

		private void OnDestroy()
		{
			_unsubNarration?.Invoke();
		}

		private void OnNarration(OnNarrationEvent e)
		{
			if (!(e.style == "document"))
			{
				StopAllCoroutines();
				StartCoroutine(PlayNarrationRoutine(e.text, Mathf.Max(0.5f, e.duration)));
			}
		}

		private IEnumerator PlayNarrationRoutine(string text, float duration)
		{
			UpdatePosition();
			panelRoot.SetActive(value: true);
			float elapsed2 = 0f;
			while (elapsed2 < fadeDuration)
			{
				elapsed2 += Time.deltaTime;
				SetAlpha(Mathf.Clamp01(elapsed2 / fadeDuration));
				yield return null;
			}
			SetAlpha(1f);
			narrationText.text = "";
			foreach (char c in text)
			{
				narrationText.text += c;
				yield return new WaitForSeconds(1f / Mathf.Max(typingSpeed, 1f));
			}
			float num = duration - (float)text.Length / Mathf.Max(typingSpeed, 1f);
			if (num > 0f)
			{
				yield return new WaitForSeconds(num);
			}
			elapsed2 = 0f;
			while (elapsed2 < fadeDuration)
			{
				elapsed2 += Time.deltaTime;
				SetAlpha(Mathf.Clamp01(1f - elapsed2 / fadeDuration));
				yield return null;
			}
			SetAlpha(0f);
			panelRoot.SetActive(value: false);
		}

		private void SetAlpha(float a)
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
