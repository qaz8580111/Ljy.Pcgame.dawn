using Dawn.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class InteractHint : MonoBehaviour
	{
		[Header("UI 绑定")]
		[Tooltip("整个提示面板 —— 用来 Show/Hide，留空则启动时自动构建")]
		public GameObject hintPanel;

		[Tooltip("提示文字 —— 如 '[E] 对话'，留空则启动时自动构建")]
		public Text hintText;

		[Header("布局")]
		[Tooltip("距屏幕底部的高度 —— 应低于旁白字幕行（bottomY=105）")]
		public float bottomY = 45f;

		private PlayerInteractor _interactor;

		private float _nextFindTime;

		private void Start()
		{
			if (hintPanel == null || hintText == null)
			{
				AutoBuildUI();
			}
			hintPanel.SetActive(value: false);
		}

		private void AutoBuildUI()
		{
			GameObject gameObject = new GameObject("InteractHintRoot", typeof(RectTransform));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform obj = (RectTransform)gameObject.transform;
			Vector2 vector3 = (obj.anchorMin = (obj.anchorMax = new Vector2(0.5f, 0f)));
			obj.pivot = new Vector2(0.5f, 0f);
			obj.sizeDelta = new Vector2(600f, 36f);
			obj.anchoredPosition = new Vector2(0f, bottomY);
			hintPanel = gameObject;
			GameObject obj2 = new GameObject("HintText", typeof(RectTransform));
			obj2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			RectTransform obj3 = (RectTransform)obj2.transform;
			obj3.anchorMin = Vector2.zero;
			obj3.anchorMax = Vector2.one;
			obj3.offsetMin = Vector2.zero;
			obj3.offsetMax = Vector2.zero;
			Text text = obj2.AddComponent<Text>();
			text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			text.fontSize = 20;
			text.alignment = TextAnchor.MiddleCenter;
			text.color = new Color(0.95f, 0.94f, 0.9f);
			text.horizontalOverflow = HorizontalWrapMode.Wrap;
			text.verticalOverflow = VerticalWrapMode.Overflow;
			Outline outline = obj2.AddComponent<Outline>();
			outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
			outline.effectDistance = new Vector2(1.5f, -1.5f);
			Shadow shadow = obj2.AddComponent<Shadow>();
			shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
			shadow.effectDistance = new Vector2(2.5f, -2.5f);
			hintText = text;
		}

		private void LateUpdate()
		{
			if (_interactor == null)
			{
				if (Time.unscaledTime < _nextFindTime)
				{
					return;
				}
				_nextFindTime = Time.unscaledTime + 0.5f;
				GameObject gameObject = GameObject.FindWithTag("Player");
				if (gameObject != null)
				{
					_interactor = gameObject.GetComponent<PlayerInteractor>();
				}
				if (_interactor == null)
				{
					return;
				}
			}
			IInteractable currentTarget = _interactor.CurrentTarget;
			if (currentTarget != null && currentTarget.CanInteract() && !DocumentPanel.IsOpen)
			{
				hintPanel.SetActive(value: true);
				hintText.text = "[E] " + currentTarget.GetInteractPrompt();
			}
			else
			{
				hintPanel.SetActive(value: false);
			}
		}
	}
}
