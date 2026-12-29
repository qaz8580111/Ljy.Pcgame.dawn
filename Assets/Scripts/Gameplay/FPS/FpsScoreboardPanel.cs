using System.Collections.Generic;
using Dawn.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Dawn.Gameplay.FPS
{
	public class FpsScoreboardPanel : UIPanel
	{
		private const int MaxRows = 24;

		private const float CardW = 760f;

		private const float CardH = 600f;

		private const float TitleH = 46f;

		private const float HeadH = 32f;

		private const float RowTop = 86f;

		private const float RowH = 26f;

		private const float RowStep = 28f;

		private static readonly Vector2 ColName = new Vector2(0.04f, 0.52f);

		private static readonly Vector2 ColKills = new Vector2(0.52f, 0.66f);

		private static readonly Vector2 ColDeaths = new Vector2(0.66f, 0.8f);

		private static readonly Vector2 ColState = new Vector2(0.8f, 0.96f);

		private bool _built;

		private BiochemicalMatchBase _match;

		private Text _titleText;

		private readonly List<RectTransform> _rowRoots = new List<RectTransform>();

		private readonly List<Image> _rowBgs = new List<Image>();

		private readonly List<Text[]> _rows = new List<Text[]>();

		protected override void Awake()
		{
			base.Awake();
			layer = PanelLayer.HUD;
		}

		protected override void OnPanelOpened()
		{
			if (!_built)
			{
				AutoBuildUI();
				_built = true;
			}
			if (_match == null)
			{
				_match = Object.FindObjectOfType<BiochemicalMatchBase>();
			}
			base.transform.SetAsLastSibling();
			Refresh();
		}

		protected override void OnPanelClosed()
		{
		}

		private void Update()
		{
			if (base.IsOpen)
			{
				base.transform.SetAsLastSibling();
				Refresh();
			}
		}

		private void Refresh()
		{
			if (_titleText != null)
			{
				string currentMode = FpsRoomConfig.CurrentMode;
				string arg = FpsRoomConfig.CurrentMap.name;
				int num = ((_match != null) ? Mathf.Min(_match.currentRound, _match.totalRounds) : 0);
				_titleText.text = ((_match != null) ? $"{currentMode}  ·  {arg}  ·  第{num}回合" : "战 绩 表");
			}
			IReadOnlyList<BiochemicalMatchBase.ScoreRow> readOnlyList = ((_match != null) ? _match.GetScoreboard() : null);
			int num2 = ((readOnlyList != null) ? Mathf.Min(readOnlyList.Count, 24) : 0);
			for (int i = 0; i < _rowRoots.Count; i++)
			{
				bool flag = i < num2;
				_rowRoots[i].gameObject.SetActive(flag);
				if (flag)
				{
					BiochemicalMatchBase.ScoreRow scoreRow = readOnlyList[i];
					Text[] array = _rows[i];
					array[0].text = (scoreRow.isPlayer ? "▶ " : "") + $"LV.{scoreRow.level} {scoreRow.name}";
					array[1].text = scoreRow.kills.ToString();
					array[2].text = scoreRow.deaths.ToString();
					array[3].text = (scoreRow.dead ? "阵亡" : (scoreRow.infected ? "感染" : (scoreRow.alive ? "存活" : "阵亡")));
					Color color = (scoreRow.isPlayer ? new Color(0.26f, 0.21f, 0.09f) : new Color(0.11f, 0.12f, 0.15f));
					Color color2 = (scoreRow.isPlayer ? new Color(1f, 0.85f, 0.4f) : ((scoreRow.dead || !scoreRow.alive) ? new Color(0.52f, 0.52f, 0.56f) : new Color(0.88f, 0.91f, 0.96f)));
					_rowBgs[i].color = color;
					for (int j = 0; j < 4; j++)
					{
						array[j].color = color2;
					}
					array[3].color = (scoreRow.dead ? new Color(0.6f, 0.6f, 0.64f) : (scoreRow.infected ? new Color(1f, 0.45f, 0.45f) : (scoreRow.alive ? new Color(0.45f, 0.85f, 0.55f) : new Color(0.6f, 0.6f, 0.64f))));
				}
			}
		}

		private void AutoBuildUI()
		{
			Image image = MakeRect("Bg", base.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
			image.color = new Color(0.03f, 0.04f, 0.06f, 0.72f);
			image.raycastTarget = false;
			RectTransform rectTransform = MakeRect("Card", base.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(760f, 600f), Vector2.zero);
			Image image2 = rectTransform.gameObject.AddComponent<Image>();
			image2.color = new Color(0.075f, 0.085f, 0.11f, 0.97f);
			image2.raycastTarget = false;
			RectTransform rectTransform2 = MakeRect("TitleBar", rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
			SetAnchors(rectTransform2, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -46f), new Vector2(0f, 0f));
			Image image3 = rectTransform2.gameObject.AddComponent<Image>();
			image3.color = new Color(0.11f, 0.24f, 0.42f, 0.97f);
			image3.raycastTarget = false;
			RectTransform rectTransform3 = MakeRect("Accent", rectTransform2, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
			SetAnchors(rectTransform3, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, -3f), new Vector2(0f, 0f));
			Image image4 = rectTransform3.gameObject.AddComponent<Image>();
			image4.color = new Color(0.32f, 0.58f, 1f, 0.9f);
			image4.raycastTarget = false;
			Text text = MakeText(rectTransform2, "Title", 26, Color.white, TextAnchor.MiddleLeft);
			text.fontStyle = FontStyle.Bold;
			SetAnchors(text.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(16f, 0f), new Vector2(-220f, 0f));
			text.text = "战 绩 表";
			_titleText = text;
			Text text2 = MakeText(rectTransform2, "Hint", 16, new Color(0.72f, 0.82f, 0.95f), TextAnchor.MiddleRight);
			SetAnchors(text2.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(-16f, 0f));
			text2.text = "松开 TAB 关闭";
			RectTransform rectTransform4 = MakeRect("HeadBar", rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
			SetAnchors(rectTransform4, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -78f), new Vector2(0f, -46f));
			Image image5 = rectTransform4.gameObject.AddComponent<Image>();
			image5.color = new Color(0.15f, 0.17f, 0.22f, 1f);
			image5.raycastTarget = false;
			Color color = new Color(0.72f, 0.76f, 0.85f);
			MakeColText(rectTransform4, "H_Name", "名称 / 等级", ColName, TextAnchor.MiddleLeft, 14f, color, bold: true);
			MakeColText(rectTransform4, "H_Kills", "击杀", ColKills, TextAnchor.MiddleCenter, 0f, color, bold: true);
			MakeColText(rectTransform4, "H_Deaths", "死亡", ColDeaths, TextAnchor.MiddleCenter, 0f, color, bold: true);
			MakeColText(rectTransform4, "H_State", "状态", ColState, TextAnchor.MiddleCenter, 0f, color, bold: true);
			for (int i = 0; i < 24; i++)
			{
				float num = 86f + (float)i * 28f;
				RectTransform rectTransform5 = MakeRect($"Row{i}", rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
				SetAnchors(rectTransform5, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f - (num + 26f)), new Vector2(0f, 0f - num));
				Image image6 = rectTransform5.gameObject.AddComponent<Image>();
				image6.color = new Color(0.11f, 0.12f, 0.15f);
				image6.raycastTarget = false;
				Text[] item = new Text[4]
				{
					MakeColText(rectTransform5, "Name", "", ColName, TextAnchor.MiddleLeft, 14f, Color.white, bold: false),
					MakeColText(rectTransform5, "Kills", "", ColKills, TextAnchor.MiddleCenter, 0f, Color.white, bold: false),
					MakeColText(rectTransform5, "Deaths", "", ColDeaths, TextAnchor.MiddleCenter, 0f, Color.white, bold: false),
					MakeColText(rectTransform5, "State", "", ColState, TextAnchor.MiddleCenter, 0f, Color.white, bold: false)
				};
				_rowRoots.Add(rectTransform5);
				_rowBgs.Add(image6);
				_rows.Add(item);
			}
		}

		private Text MakeColText(Transform parent, string colName, string content, Vector2 colRange, TextAnchor align, float leftPad, Color color, bool bold)
		{
			Text text = MakeText(parent, colName, bold ? 16 : 18, color, align);
			if (bold)
			{
				text.fontStyle = FontStyle.Bold;
			}
			text.text = content;
			SetAnchors(text.rectTransform, new Vector2(colRange.x, 0f), new Vector2(colRange.y, 1f), new Vector2(leftPad, 0f), new Vector2(0f, 0f));
			return text;
		}

		private Text MakeText(Transform parent, string name, int fontSize, Color color, TextAnchor align)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			Text text = obj.AddComponent<Text>();
			text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			text.fontSize = fontSize;
			text.alignment = align;
			text.color = color;
			text.raycastTarget = false;
			return text;
		}

		private RectTransform MakeRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 sizeDelta, Vector2 anchoredPos)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			RectTransform obj2 = (RectTransform)obj.transform;
			obj2.anchorMin = anchorMin;
			obj2.anchorMax = anchorMax;
			obj2.sizeDelta = sizeDelta;
			obj2.anchoredPosition = anchoredPos;
			return obj2;
		}

		private void SetAnchors(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
		{
			rt.anchorMin = anchorMin;
			rt.anchorMax = anchorMax;
			rt.offsetMin = offsetMin;
			rt.offsetMax = offsetMax;
		}
	}
}
