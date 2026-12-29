using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dawn.Gameplay.FPS
{
	public class BioZSkillHub : MonoBehaviour
	{
		private static BioZSkillHub _inst;

		private BioZProgression _prog;

		private Text _pointsText;

		private Text _hintText;

		private RectTransform _listRoot;

		private int _page;

		private float _learnRepeatAt;

		private const int RowsPerCol = 9;

		private const int Cols = 3;

		public static bool IsOpen { get; private set; }

		public static int LastClosedFrame { get; private set; } = -1;


		public static int EscConsumedFrame { get; private set; } = -1;


		public static void Toggle(BioZProgression prog)
		{
			if (IsOpen)
			{
				ForceClose();
			}
			else if (!(prog == null) && !BioZCardUI.IsOpen)
			{
				if (_inst == null)
				{
					GameObject obj = new GameObject("BioZ_SkillHub");
					_inst = obj.AddComponent<BioZSkillHub>();
					Object.DontDestroyOnLoad(obj);
				}
				_inst.Show(prog);
			}
		}

		public static void ForceClose()
		{
			if (IsOpen)
			{
				if (_inst != null)
				{
					_inst.gameObject.SetActive(value: false);
				}
				IsOpen = false;
				LastClosedFrame = Time.frameCount;
				if (_inst != null)
				{
					CursorManager.PopUnlock(_inst);
				}
			}
		}

		public static IEnumerator PrewarmRoutine(BioZProgression prog)
		{
			if (!IsOpen && !(prog == null))
			{
				if (_inst == null)
				{
					GameObject obj = new GameObject("BioZ_SkillHub");
					_inst = obj.AddComponent<BioZSkillHub>();
					Object.DontDestroyOnLoad(obj);
				}
				_inst._prog = prog;
				_inst._page = 0;
				if (_inst._pointsText == null)
				{
					_inst.BuildLayout();
				}
				_inst.RefreshPointsText();
				_inst.RebuildList();
				_inst.gameObject.SetActive(value: true);
				yield return null;
				_inst.gameObject.SetActive(value: false);
				_inst._prog = null;
			}
		}

		private void Show(BioZProgression prog)
		{
			_prog = prog;
			_page = 0;
			if (_pointsText == null)
			{
				BuildLayout();
			}
			RefreshPointsText();
			RebuildList();
			_learnRepeatAt = Time.unscaledTime + 0.4f;
			base.gameObject.SetActive(value: true);
			CursorManager.PushUnlock(this);
			IsOpen = true;
		}

		private void RefreshPointsText()
		{
			if (!(_pointsText == null) && !(_prog == null))
			{
				_pointsText.text = $"LV.{_prog.Level} · 技能点 {_prog.SkillPoints}" + $" · 已拥有 {_prog.Skills.Count} 个技能";
			}
		}

		private void RebuildList()
		{
			foreach (Transform item in _listRoot)
			{
				Object.Destroy(item.gameObject);
			}
			List<MutationSkillInstance> list = new List<MutationSkillInstance>(_prog.Skills.Count);
			for (int i = 0; i < _prog.Skills.Count; i++)
			{
				if (_prog.Skills[i].Def.faction == SkillFaction.Human)
				{
					list.Add(_prog.Skills[i]);
				}
			}
			for (int j = 0; j < _prog.Skills.Count; j++)
			{
				if (_prog.Skills[j].Def.faction != 0)
				{
					list.Add(_prog.Skills[j]);
				}
			}
			int count = list.Count;
			int num = 27;
			int num2 = Mathf.Max(1, Mathf.CeilToInt((float)count / (float)num));
			_page = Mathf.Clamp(_page, 0, num2 - 1);
			int num3 = _page * num;
			int num4 = 0;
			int num5 = num3;
			while (num5 < count && num4 < num)
			{
				BuildRow(list[num5], num4);
				num5++;
				num4++;
			}
			_hintText.text = ((count == 0) ? "尚未学会任何技能 —— 按 U 消耗 1 技能点升级并学 1 个技能" : ((num2 > 1) ? $"第 {_page + 1}/{num2} 页 · PgUp/PgDn 翻页 · U=升级(1技能点升1级+学1技能) · O/ESC=关闭" : "U=升级(1技能点升1级+学1技能) · O/ESC=关闭"));
		}

		private void BuildRow(MutationSkillInstance inst, int indexInPage)
		{
			MutationSkillDef def = inst.Def;
			bool flag = _prog != null && !_prog.IsSkillEffectiveForHost(def);
			int num = indexInPage / 9;
			int num2 = indexInPage % 9;
			RectTransform component = new GameObject("Row_" + def.id, typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(_listRoot, worldPositionStays: false);
			Vector2 vector3 = (component.anchorMin = (component.anchorMax = new Vector2(0.5f, 1f)));
			component.pivot = new Vector2(0.5f, 1f);
			component.anchoredPosition = new Vector2((float)(num - 1) * 490f, (float)(-num2) * 88f);
			component.sizeDelta = new Vector2(470f, 80f);
			Image image = component.gameObject.AddComponent<Image>();
			image.color = (flag ? new Color(0.055f, 0.06f, 0.07f, 0.95f) : new Color(0.09f, 0.1f, 0.13f, 0.95f));
			image.raycastTarget = false;
			RectTransform component2 = new GameObject("Border", typeof(RectTransform)).GetComponent<RectTransform>();
			component2.SetParent(component, worldPositionStays: false);
			component2.anchorMin = Vector2.zero;
			component2.anchorMax = Vector2.one;
			component2.offsetMin = new Vector2(2f, 2f);
			component2.offsetMax = new Vector2(-2f, -2f);
			Image image2 = component2.gameObject.AddComponent<Image>();
			image2.color = (flag ? new Color(0.28f, 0.29f, 0.32f, 0.5f) : new Color(0.72f, 0.72f, 0.72f, 0.7f));
			image2.raycastTarget = false;
			RectTransform component3 = new GameObject("Inner", typeof(RectTransform)).GetComponent<RectTransform>();
			component3.SetParent(component, worldPositionStays: false);
			component3.anchorMin = Vector2.zero;
			component3.anchorMax = Vector2.one;
			component3.offsetMin = new Vector2(4f, 4f);
			component3.offsetMax = new Vector2(-4f, -4f);
			Image image3 = component3.gameObject.AddComponent<Image>();
			image3.color = new Color(0.09f, 0.1f, 0.13f, 1f);
			image3.raycastTarget = false;
			Color color = (flag ? new Color(0.42f, 0.44f, 0.48f) : Color.white);
			Text text = BioZCardUI.CreateText(component, "Name", def.name, 20, new Vector2(0f, 1f), new Vector2(190f, 26f), color);
			text.alignment = TextAnchor.MiddleLeft;
			text.horizontalOverflow = HorizontalWrapMode.Overflow;
			RectTransform rectTransform = text.rectTransform;
			Vector2 vector5 = (rectTransform.pivot = new Vector2(0f, 1f));
			vector3 = (rectTransform.anchorMin = (rectTransform.anchorMax = vector5));
			rectTransform.anchoredPosition = new Vector2(14f, -6f);
			string content = ((_prog != null) ? _prog.SkillValueText(def) : BioZProgression.SkillValueText(def, 1));
			Text text2 = BioZCardUI.CreateText(component, "Value", content, 13, new Vector2(1f, 1f), new Vector2(235f, 24f), flag ? new Color(0.36f, 0.38f, 0.42f) : new Color(0.92f, 0.92f, 0.92f));
			text2.alignment = TextAnchor.MiddleRight;
			text2.horizontalOverflow = HorizontalWrapMode.Overflow;
			RectTransform rectTransform2 = text2.rectTransform;
			vector5 = (rectTransform2.pivot = new Vector2(1f, 1f));
			vector3 = (rectTransform2.anchorMin = (rectTransform2.anchorMax = vector5));
			rectTransform2.anchoredPosition = new Vector2(-14f, -7f);
			Text text3 = BioZCardUI.CreateText(component, "Desc", def.desc, 13, new Vector2(0f, 0f), new Vector2(440f, 36f), flag ? new Color(0.38f, 0.4f, 0.44f) : new Color(0.8f, 0.83f, 0.87f));
			text3.alignment = TextAnchor.UpperLeft;
			text3.horizontalOverflow = HorizontalWrapMode.Wrap;
			text3.verticalOverflow = VerticalWrapMode.Truncate;
			RectTransform rectTransform3 = text3.rectTransform;
			vector5 = (rectTransform3.pivot = new Vector2(0f, 0f));
			vector3 = (rectTransform3.anchorMin = (rectTransform3.anchorMax = vector5));
			rectTransform3.anchoredPosition = new Vector2(14f, 8f);
		}

		private void BuildLayout()
		{
			GameObject gameObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			Canvas component = gameObject.GetComponent<Canvas>();
			component.renderMode = RenderMode.ScreenSpaceOverlay;
			component.sortingOrder = 200;
			CanvasScaler component2 = gameObject.GetComponent<CanvasScaler>();
			component2.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			component2.referenceResolution = new Vector2(1920f, 1080f);
			BioZCardUI.CreateImage(gameObject.transform, "Mask", new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.62f)).raycastTarget = true;
			_pointsText = BioZCardUI.CreateText(gameObject.transform, "Points", "", 24, new Vector2(0.5f, 0.955f), new Vector2(900f, 34f), new Color(1f, 0.85f, 0.2f));
			_hintText = BioZCardUI.CreateText(gameObject.transform, "Hint", "", 16, new Vector2(0.5f, 0.915f), new Vector2(1400f, 28f), new Color(1f, 1f, 1f, 0.55f));
			_hintText.horizontalOverflow = HorizontalWrapMode.Wrap;
			_listRoot = new GameObject("SkillList", typeof(RectTransform)).GetComponent<RectTransform>();
			_listRoot.SetParent(gameObject.transform, worldPositionStays: false);
			RectTransform listRoot = _listRoot;
			RectTransform listRoot2 = _listRoot;
			Vector2 vector2 = (_listRoot.pivot = new Vector2(0.5f, 1f));
			Vector2 vector5 = (listRoot.anchorMin = (listRoot2.anchorMax = vector2));
			_listRoot.anchoredPosition = new Vector2(0f, -92f);
			_listRoot.sizeDelta = new Vector2(1460f, 860f);
			if (Object.FindObjectOfType<EventSystem>() == null)
			{
				GameObject obj = new GameObject("EventSystem");
				obj.transform.SetParent(base.transform, worldPositionStays: false);
				obj.AddComponent<EventSystem>();
				obj.AddComponent<StandaloneInputModule>();
			}
		}

		private void Update()
		{
			if (!IsOpen)
			{
				return;
			}
			if (Input.GetKeyDown(KeyCode.O) || Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Escape))
			{
				if (Input.GetKeyDown(KeyCode.Escape))
				{
					EscConsumedFrame = Time.frameCount;
				}
				ForceClose();
				return;
			}
			bool num = Input.GetKeyDown(KeyCode.U) || Input.GetKeyDown(KeyCode.Alpha5);
			bool flag = Input.GetKey(KeyCode.U) || Input.GetKey(KeyCode.Alpha5);
			if (num)
			{
				_learnRepeatAt = Time.unscaledTime + 0.4f;
				LearnOne();
			}
			else if (flag && Time.unscaledTime >= _learnRepeatAt)
			{
				_learnRepeatAt = Time.unscaledTime + 0.12f;
				LearnOne();
			}
			if (Input.GetKeyDown(KeyCode.PageDown))
			{
				_page++;
				RebuildList();
			}
			else if (Input.GetKeyDown(KeyCode.PageUp))
			{
				_page--;
				RebuildList();
			}
		}

		private void LearnOne()
		{
			if (!(_prog == null))
			{
				if (_prog.TryLevelUp())
				{
					RefreshPointsText();
					RebuildList();
				}
				else
				{
					_learnRepeatAt = float.PositiveInfinity;
				}
			}
		}
	}
}
