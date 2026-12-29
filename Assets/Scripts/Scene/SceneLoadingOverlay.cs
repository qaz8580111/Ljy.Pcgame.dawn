using System.Collections;
using Dawn.Core;
using Dawn.Gameplay.FPS;
using UnityEngine;
using UnityEngine.UI;

namespace Dawn.Scene
{
	public class SceneLoadingOverlay : MonoBehaviour
	{
		private static SceneLoadingOverlay _inst;

		private const int SortOrder = 500;

		private const float MinHoldSec = 0.6f;

		private const float FadeOutSec = 0.35f;

		private const float BarSpeed = 0.55f;

		private CanvasGroup _cg;

		private Text _titleText;

		private Image _barFill;

		private float _shownAt;

		private float _barValue;

		private bool _visible;

		private Coroutine _fadeCo;

		private float _dotTimer;

		private int _dotCount;

		private string _titleBase = "";

		private static readonly string[] Tips = new string[5] { "提示：近战轻击快速连点，重击蓄力后伤害与击退更强", "提示：爆头造成暴击伤害，搭配高伤害武器快速击杀", "提示：感染后获得僵尸技能，按 O 查看技能面板", "提示：按 Tab 查看战绩表 —— 战绩整场比赛累计", "提示：拾取补给箱可获得伤害强化与新武器" };

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void Bootstrap()
		{
			if (!(_inst != null))
			{
				GameObject obj = new GameObject("[SceneLoadingOverlay]");
				_inst = obj.AddComponent<SceneLoadingOverlay>();
				Object.DontDestroyOnLoad(obj);
				EventBus.Subscribe<OnSceneChangedEvent>(_inst.OnSceneChanged);
				EventBus.Subscribe<OnSceneLoadedEvent>(_inst.OnSceneLoaded);
			}
		}

		private void OnSceneChanged(OnSceneChangedEvent e)
		{
			if (e != null && e.suppressLoadingScreen)
			{
				HideImmediate();
				return;
			}
			if (_cg == null)
			{
				BuildUI();
			}
			if (_titleText != null)
			{
				string mapDisplayName = FpsRoomConfig.GetMapDisplayName(e?.sceneName);
				_titleBase = (string.IsNullOrEmpty(mapDisplayName) ? "加 载 中" : ("正在进入  " + mapDisplayName));
				_titleText.text = _titleBase;
			}
			_barValue = 0f;
			_shownAt = Time.unscaledTime;
			_visible = true;
			if (_fadeCo != null)
			{
				StopCoroutine(_fadeCo);
				_fadeCo = null;
			}
			_cg.alpha = 1f;
			_cg.blocksRaycasts = true;
		}

		private void OnSceneLoaded(OnSceneLoadedEvent e)
		{
			if (_visible)
			{
				_barValue = 1f;
				float wait = Mathf.Max(0f, 0.6f - (Time.unscaledTime - _shownAt));
				if (_fadeCo != null)
				{
					StopCoroutine(_fadeCo);
				}
				_fadeCo = StartCoroutine(FadeOutAfter(wait));
			}
		}

		private IEnumerator FadeOutAfter(float wait)
		{
			if (wait > 0f)
			{
				yield return new WaitForSecondsRealtime(wait);
			}
			float t = 0f;
			while (t < 0.35f)
			{
				t += Time.unscaledDeltaTime;
				_cg.alpha = 1f - Mathf.Clamp01(t / 0.35f);
				yield return null;
			}
			_cg.alpha = 0f;
			_cg.blocksRaycasts = false;
			_visible = false;
			_fadeCo = null;
		}

		private void HideImmediate()
		{
			if (_fadeCo != null)
			{
				StopCoroutine(_fadeCo);
				_fadeCo = null;
			}
			_visible = false;
			if (_cg != null)
			{
				_cg.alpha = 0f;
				_cg.blocksRaycasts = false;
			}
		}

		private void BuildUI()
		{
			GameObject gameObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			Canvas component = gameObject.GetComponent<Canvas>();
			component.renderMode = RenderMode.ScreenSpaceOverlay;
			component.sortingOrder = 500;
			CanvasScaler component2 = gameObject.GetComponent<CanvasScaler>();
			component2.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			component2.referenceResolution = new Vector2(1920f, 1080f);
			_cg = gameObject.AddComponent<CanvasGroup>();
			_cg.alpha = 0f;
			_cg.blocksRaycasts = false;
			Transform parent = gameObject.transform;
			NewRect(parent, "Bg", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>().color = new Color(0.03f, 0.04f, 0.06f, 1f);
			_titleText = NewText(parent, "Title", 40, Color.white, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.62f), new Vector2(1200f, 60f));
			_titleText.fontStyle = FontStyle.Bold;
			RectTransform rectTransform = NewRect(parent, "BarBg", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(560f, 10f), new Vector2(0f, 0f));
			rectTransform.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.12f);
			RectTransform rectTransform2 = NewRect(rectTransform, "Fill", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
			rectTransform2.pivot = new Vector2(0f, 0.5f);
			rectTransform2.anchorMin = new Vector2(0f, 0f);
			rectTransform2.anchorMax = new Vector2(0f, 1f);
			rectTransform2.offsetMin = Vector2.zero;
			rectTransform2.offsetMax = Vector2.zero;
			_barFill = rectTransform2.gameObject.AddComponent<Image>();
			_barFill.color = new Color(0.32f, 0.58f, 1f, 0.95f);
			NewText(parent, "Tip", 18, new Color(1f, 1f, 1f, 0.45f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.2f), new Vector2(1400f, 30f)).text = Tips[Random.Range(0, Tips.Length)];
		}

		private void Update()
		{
			if (!_visible)
			{
				return;
			}
			if (_barValue < 0.88f)
			{
				_barValue = Mathf.Min(0.88f, _barValue + 0.55f * Time.unscaledDeltaTime);
			}
			else
			{
				_barValue = Mathf.Min(0.97f, _barValue + 0.03f * Time.unscaledDeltaTime);
			}
			if (_barFill != null)
			{
				_barFill.rectTransform.anchorMax = new Vector2(_barValue, 1f);
			}
			_dotTimer += Time.unscaledDeltaTime;
			if (_dotTimer > 0.4f)
			{
				_dotTimer = 0f;
				_dotCount = (_dotCount + 1) % 4;
				if (_titleText != null)
				{
					_titleText.text = _titleBase + new string('·', _dotCount);
				}
			}
		}

		private static RectTransform NewRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 sizeDelta, Vector2 pos)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			RectTransform obj2 = (RectTransform)obj.transform;
			obj2.anchorMin = anchorMin;
			obj2.anchorMax = anchorMax;
			obj2.sizeDelta = sizeDelta;
			obj2.anchoredPosition = pos;
			return obj2;
		}

		private static Text NewText(Transform parent, string name, int size, Color color, TextAnchor align, Vector2 anchor, Vector2 sizeDelta)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			RectTransform obj2 = (RectTransform)obj.transform;
			Vector2 vector3 = (obj2.anchorMin = (obj2.anchorMax = anchor));
			obj2.sizeDelta = sizeDelta;
			Text text = obj.AddComponent<Text>();
			text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			text.fontSize = size;
			text.alignment = align;
			text.color = color;
			text.raycastTarget = false;
			return text;
		}
	}
}
