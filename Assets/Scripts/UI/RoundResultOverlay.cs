using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Gameplay.FPS;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class RoundResultOverlay : MonoBehaviour
	{
		private static RoundResultOverlay _inst;

		private const int SortOrder = 520;

		private const float FadeOutSec = 0.4f;

		private const float SeriesResultDelay = 1.2f;

		private const float SeriesFadeSec = 1.6f;

		private const int MaxSeriesRows = 24;

		private CanvasGroup _cg;

		private Text _resultText;

		private Image _bgImage;

		private bool _visible;

		private bool _holdThroughLoad;

		private float _seriesHideAt = -1f;

		private Coroutine _fadeCo;

		private Coroutine _seriesCo;

		private GameObject _seriesPanel;

		private Text _seriesTitle;

		private Text _seriesScore;

		private readonly List<RectTransform> _seriesRowRoots = new List<RectTransform>();

		private readonly List<Image> _seriesRowBgs = new List<Image>();

		private readonly List<Text[]> _seriesRows = new List<Text[]>();

		private readonly List<BiochemicalMatchBase.ScoreRow> _seriesScoreRows = new List<BiochemicalMatchBase.ScoreRow>();

		private int _humanWins;

		private int _zombieWins;

		private bool _humanWon;

		private bool _seriesVisible;

		private static readonly Color VictoryTextColor = new Color(1f, 0.85f, 0.4f, 1f);

		public static bool IsSeriesResultVisible
		{
			get
			{
				if (_inst != null)
				{
					return _inst._seriesVisible;
				}
				return false;
			}
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void Bootstrap()
		{
			if (!(_inst != null))
			{
				GameObject obj = new GameObject("[RoundResultOverlay]");
				_inst = obj.AddComponent<RoundResultOverlay>();
				Object.DontDestroyOnLoad(obj);
				EventBus.Subscribe<OnRoundResultEvent>(_inst.OnRoundResult);
				EventBus.Subscribe<OnSceneChangedEvent>(_inst.OnSceneChanged);
				EventBus.Subscribe<OnSceneLoadedEvent>(_inst.OnSceneLoaded);
			}
		}

		private void OnRoundResult(OnRoundResultEvent e)
		{
			if (e == null)
			{
				return;
			}
			if (_cg == null)
			{
				BuildUI();
			}
			_resultText.text = (e.humanWon ? "人类胜利" : "僵尸胜利");
			_resultText.color = VictoryTextColor;
			if (_bgImage != null)
			{
				_bgImage.color = new Color(0.02f, 0.02f, 0.03f, 0f);
			}
			_holdThroughLoad = !e.seriesOver;
			_seriesHideAt = -1f;
			_visible = true;
			if (_fadeCo != null)
			{
				StopCoroutine(_fadeCo);
				_fadeCo = null;
			}
			if (_seriesCo != null)
			{
				StopCoroutine(_seriesCo);
				_seriesCo = null;
			}
			HideSeriesPanel();
			_cg.alpha = 1f;
			if (e.seriesOver)
			{
				_humanWon = e.humanWon;
				_seriesScoreRows.Clear();
				BiochemicalMatchBase biochemicalMatchBase = Object.FindObjectOfType<BiochemicalMatchBase>();
				if (biochemicalMatchBase != null)
				{
					_humanWins = biochemicalMatchBase.humanRoundWins;
					_zombieWins = biochemicalMatchBase.zombieRoundWins;
					_seriesScoreRows.AddRange(biochemicalMatchBase.GetScoreboard());
				}
				_seriesCo = StartCoroutine(SeriesFinishRoutine());
			}
		}

		private void OnSceneChanged(OnSceneChangedEvent e)
		{
			if (_holdThroughLoad)
			{
				if (_bgImage != null)
				{
					_bgImage.color = new Color(0.02f, 0.02f, 0.03f, 1f);
				}
			}
			else
			{
				ForceHideImmediate();
			}
		}

		private void OnSceneLoaded(OnSceneLoadedEvent e)
		{
			if (_visible && _holdThroughLoad)
			{
				_holdThroughLoad = false;
				StartFadeOut();
			}
		}

		private void Update()
		{
			if (_visible && _seriesHideAt > 0f && Time.unscaledTime >= _seriesHideAt)
			{
				_seriesHideAt = -1f;
				StartFadeOut();
			}
		}

		private IEnumerator SeriesFinishRoutine()
		{
			yield return new WaitForSecondsRealtime(1.2f);
			float t = 0f;
			while (t < 1.6f)
			{
				t += Time.unscaledDeltaTime;
				if (_bgImage != null)
				{
					_bgImage.color = new Color(0.02f, 0.02f, 0.03f, Mathf.Clamp01(t / 1.6f));
				}
				yield return null;
			}
			if (_bgImage != null)
			{
				_bgImage.color = new Color(0.02f, 0.02f, 0.03f, 1f);
			}
			if (_seriesPanel == null)
			{
				BuildSeriesUI();
			}
			PopulateSeriesResult();
			_seriesPanel.SetActive(value: true);
			_seriesVisible = true;
			_cg.blocksRaycasts = true;
			_cg.alpha = 1f;
			CursorManager.PushUnlock(this);
			_seriesCo = null;
		}

		private void StartFadeOut()
		{
			if (_visible)
			{
				if (_fadeCo != null)
				{
					StopCoroutine(_fadeCo);
				}
				_fadeCo = StartCoroutine(FadeOutRoutine());
			}
		}

		private IEnumerator FadeOutRoutine()
		{
			float t = 0f;
			while (t < 0.4f)
			{
				t += Time.unscaledDeltaTime;
				_cg.alpha = 1f - Mathf.Clamp01(t / 0.4f);
				yield return null;
			}
			_cg.alpha = 0f;
			_visible = false;
			_fadeCo = null;
		}

		public static void HandleEscape()
		{
			if (IsSeriesResultVisible)
			{
				_inst.OnBackToMenu();
			}
		}

		public static void ForceHideImmediate()
		{
			if (!(_inst == null))
			{
				if (_inst._fadeCo != null)
				{
					_inst.StopCoroutine(_inst._fadeCo);
					_inst._fadeCo = null;
				}
				if (_inst._seriesCo != null)
				{
					_inst.StopCoroutine(_inst._seriesCo);
					_inst._seriesCo = null;
				}
				_inst._visible = false;
				_inst._holdThroughLoad = false;
				_inst._seriesHideAt = -1f;
				_inst.HideSeriesPanel();
				if (_inst._cg != null)
				{
					_inst._cg.alpha = 0f;
					_inst._cg.blocksRaycasts = false;
				}
				if (_inst._bgImage != null)
				{
					_inst._bgImage.color = new Color(0.02f, 0.02f, 0.03f, 0f);
				}
			}
		}

		private void HideSeriesPanel()
		{
			if (_seriesVisible)
			{
				CursorManager.PopUnlock(this);
			}
			_seriesVisible = false;
			if (_seriesPanel != null)
			{
				_seriesPanel.SetActive(value: false);
			}
			if (_cg != null)
			{
				_cg.blocksRaycasts = false;
			}
		}

		private void OnRestartSeries()
		{
			ForceHideImmediate();
			GameManager instance = GameManager.Instance;
			if (instance != null)
			{
				instance.ExitGameplayMode();
			}
			UIManager.Instance.ClearAll();
			Time.timeScale = 1f;
			CursorManager.ResetToMenu();
			if (instance != null)
			{
				instance.ChangeState(GameState.Menu);
				instance.StartGame();
			}
		}

		private void OnBackToMenu()
		{
			ForceHideImmediate();
			GameManager instance = GameManager.Instance;
			if (instance != null)
			{
				instance.ExitGameplayMode();
			}
			UIManager.Instance.ClearAll();
			Time.timeScale = 1f;
			CursorManager.ResetToMenu();
			if (instance != null)
			{
				instance.ChangeState(GameState.Menu);
			}
			UIManager.Instance.OpenPanel<MainMenuPanel>();
		}

		private void BuildUI()
		{
			GameObject gameObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			Canvas component = gameObject.GetComponent<Canvas>();
			component.renderMode = RenderMode.ScreenSpaceOverlay;
			component.sortingOrder = 520;
			gameObject.AddComponent<GraphicRaycaster>();
			CanvasScaler component2 = gameObject.GetComponent<CanvasScaler>();
			component2.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			component2.referenceResolution = new Vector2(1920f, 1080f);
			_cg = gameObject.AddComponent<CanvasGroup>();
			_cg.alpha = 0f;
			_cg.blocksRaycasts = false;
			Transform parent = gameObject.transform;
			RectTransform component3 = new GameObject("Bg", typeof(RectTransform)).GetComponent<RectTransform>();
			component3.SetParent(parent, worldPositionStays: false);
			component3.anchorMin = Vector2.zero;
			component3.anchorMax = Vector2.one;
			component3.offsetMin = Vector2.zero;
			component3.offsetMax = Vector2.zero;
			Image image = component3.gameObject.AddComponent<Image>();
			image.color = new Color(0.02f, 0.02f, 0.03f, 0f);
			image.raycastTarget = false;
			_bgImage = image;
			GameObject gameObject2 = new GameObject("Result", typeof(RectTransform));
			gameObject2.transform.SetParent(parent, worldPositionStays: false);
			RectTransform obj = (RectTransform)gameObject2.transform;
			Vector2 vector3 = (obj.anchorMin = (obj.anchorMax = new Vector2(0.5f, 0.5f)));
			obj.sizeDelta = new Vector2(1200f, 160f);
			_resultText = gameObject2.AddComponent<Text>();
			_resultText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			_resultText.fontSize = 96;
			_resultText.fontStyle = FontStyle.Bold;
			_resultText.alignment = TextAnchor.MiddleCenter;
			_resultText.raycastTarget = false;
			Outline outline = gameObject2.AddComponent<Outline>();
			outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
			outline.effectDistance = new Vector2(3f, -3f);
		}

		private void BuildSeriesUI()
		{
			GameObject gameObject = new GameObject("SeriesResult", typeof(RectTransform));
			gameObject.transform.SetParent(_cg.transform, worldPositionStays: false);
			RectTransform rectTransform = (RectTransform)gameObject.transform;
			Vector2 vector3 = (rectTransform.anchorMin = (rectTransform.anchorMax = new Vector2(0.5f, 0.5f)));
			rectTransform.sizeDelta = new Vector2(900f, 700f);
			gameObject.AddComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.98f);
			_seriesPanel = gameObject;
			_seriesTitle = AddText(rectTransform, "Title", "", 40, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, 305f), new Vector2(820f, 58f), TextAnchor.MiddleCenter);
			_seriesTitle.fontStyle = FontStyle.Bold;
			_seriesScore = AddText(rectTransform, "Score", "", 30, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(820f, 46f), TextAnchor.MiddleCenter);
			AddText(rectTransform, "H_Name", "名 称", 17, new Color(0.72f, 0.76f, 0.85f), new Vector2(0.5f, 0.5f), new Vector2(-230f, 190f), new Vector2(380f, 24f), TextAnchor.MiddleLeft);
			AddText(rectTransform, "H_Kills", "击杀", 17, new Color(0.72f, 0.76f, 0.85f), new Vector2(0.5f, 0.5f), new Vector2(0f, 190f), new Vector2(80f, 24f), TextAnchor.MiddleCenter);
			AddText(rectTransform, "H_Deaths", "死亡", 17, new Color(0.72f, 0.76f, 0.85f), new Vector2(0.5f, 0.5f), new Vector2(80f, 190f), new Vector2(80f, 24f), TextAnchor.MiddleCenter);
			AddText(rectTransform, "H_State", "状态", 17, new Color(0.72f, 0.76f, 0.85f), new Vector2(0.5f, 0.5f), new Vector2(270f, 190f), new Vector2(300f, 24f), TextAnchor.MiddleCenter);
			for (int i = 0; i < 24; i++)
			{
				float y = 160f - (float)i * 19f;
				GameObject obj = new GameObject($"Row{i}", typeof(RectTransform));
				obj.transform.SetParent(rectTransform, worldPositionStays: false);
				RectTransform rectTransform2 = (RectTransform)obj.transform;
				vector3 = (rectTransform2.anchorMin = (rectTransform2.anchorMax = new Vector2(0.5f, 0.5f)));
				rectTransform2.anchoredPosition = new Vector2(0f, y);
				rectTransform2.sizeDelta = new Vector2(840f, 17f);
				Image image = obj.AddComponent<Image>();
				image.color = ((i % 2 == 0) ? new Color(0.125f, 0.135f, 0.165f) : new Color(0.095f, 0.1f, 0.13f));
				image.raycastTarget = false;
				_seriesRowBgs.Add(image);
				_seriesRowRoots.Add(rectTransform2);
				Text[] item = new Text[4]
				{
					AddText(rectTransform2, "Name", "", 15, Color.white, new Vector2(0.5f, 0.5f), new Vector2(-230f, 0f), new Vector2(380f, 17f), TextAnchor.MiddleLeft),
					AddText(rectTransform2, "Kills", "", 15, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(80f, 17f), TextAnchor.MiddleCenter),
					AddText(rectTransform2, "Deaths", "", 15, Color.white, new Vector2(0.5f, 0.5f), new Vector2(80f, 0f), new Vector2(80f, 17f), TextAnchor.MiddleCenter),
					AddText(rectTransform2, "State", "", 15, Color.white, new Vector2(0.5f, 0.5f), new Vector2(270f, 0f), new Vector2(300f, 17f), TextAnchor.MiddleCenter)
				};
				_seriesRows.Add(item);
			}
			AddButton(rectTransform, "BtnRestart", "再来一局", new Vector2(-160f, -322f), OnRestartSeries);
			AddButton(rectTransform, "BtnMenu", "回到主菜单", new Vector2(160f, -322f), OnBackToMenu);
			_seriesPanel.SetActive(value: false);
		}

		private void PopulateSeriesResult()
		{
			_seriesTitle.text = (_humanWon ? "人类胜利" : "僵尸胜利");
			_seriesTitle.color = VictoryTextColor;
			_seriesScore.text = $"人类 {_humanWins}  :  {_zombieWins} 僵尸";
			_seriesScore.color = VictoryTextColor;
			int num = Mathf.Min(_seriesScoreRows.Count, 24);
			for (int i = 0; i < 24; i++)
			{
				bool flag = i < num;
				_seriesRowRoots[i].gameObject.SetActive(flag);
				if (flag)
				{
					BiochemicalMatchBase.ScoreRow scoreRow = _seriesScoreRows[i];
					Text[] array = _seriesRows[i];
					array[0].text = (scoreRow.isPlayer ? "▶ " : "") + scoreRow.name;
					array[1].text = scoreRow.kills.ToString();
					array[2].text = scoreRow.deaths.ToString();
					array[3].text = (scoreRow.dead ? "阵亡" : (scoreRow.infected ? "感染" : (scoreRow.alive ? "存活" : "阵亡")));
					Color color;
					Color color2;
					if (scoreRow.dead || !scoreRow.alive)
					{
						color = new Color(0.1f, 0.1f, 0.11f);
						color2 = new Color(0.52f, 0.52f, 0.56f);
					}
					else if (scoreRow.infected)
					{
						color = new Color(0.3f, 0.1f, 0.1f);
						color2 = new Color(1f, 0.45f, 0.45f);
					}
					else if (scoreRow.isPlayer)
					{
						color = new Color(0.26f, 0.21f, 0.09f);
						color2 = new Color(1f, 0.85f, 0.4f);
					}
					else
					{
						color = ((i % 2 == 0) ? new Color(0.125f, 0.135f, 0.165f) : new Color(0.095f, 0.1f, 0.13f));
						color2 = new Color(0.88f, 0.91f, 0.96f);
					}
					_seriesRowBgs[i].color = color;
					for (int j = 0; j < 4; j++)
					{
						array[j].color = color2;
					}
					array[3].color = ((scoreRow.dead || !scoreRow.alive) ? new Color(0.6f, 0.6f, 0.64f) : (scoreRow.infected ? new Color(1f, 0.45f, 0.45f) : new Color(0.45f, 0.85f, 0.55f)));
				}
			}
		}

		private static Text AddText(Transform parent, string name, string content, int fontSize, Color color, Vector2 anchor, Vector2 pos, Vector2 size, TextAnchor align)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			RectTransform obj2 = (RectTransform)obj.transform;
			Vector2 vector3 = (obj2.anchorMin = (obj2.anchorMax = anchor));
			obj2.anchoredPosition = pos;
			obj2.sizeDelta = size;
			Text text = obj.AddComponent<Text>();
			text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			text.fontSize = fontSize;
			text.color = color;
			text.alignment = align;
			text.text = content;
			text.raycastTarget = false;
			return text;
		}

		private static void AddButton(Transform parent, string name, string label, Vector2 pos, UnityAction onClick)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			RectTransform rectTransform = (RectTransform)obj.transform;
			Vector2 vector3 = (rectTransform.anchorMin = (rectTransform.anchorMax = new Vector2(0.5f, 0.5f)));
			rectTransform.anchoredPosition = pos;
			rectTransform.sizeDelta = new Vector2(240f, 56f);
			Image image = obj.AddComponent<Image>();
			image.color = new Color(0.16f, 0.32f, 0.55f, 1f);
			Button button = obj.AddComponent<Button>();
			button.targetGraphic = image;
			button.transition = Selectable.Transition.ColorTint;
			AddText(rectTransform, "Label", label, 26, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(228f, 52f), TextAnchor.MiddleCenter);
			button.onClick.AddListener(onClick);
		}
	}
}
