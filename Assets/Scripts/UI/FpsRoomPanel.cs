using System;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Gameplay.FPS;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class FpsRoomPanel : UIPanel
	{
		private bool _built;

		private Button _startBtn;

		private readonly List<Action> _refreshers = new List<Action>();

		private GameObject _popup;

		private GameObject _popupBlocker;

		protected override void Awake()
		{
			base.Awake();
			layer = PanelLayer.MainMenu;
		}

		protected override void OnPanelOpened()
		{
			if (!_built)
			{
				BuildUI();
				_built = true;
			}
			ClosePopup();
			RefreshAll();
			if (EventSystem.current != null && _startBtn != null)
			{
				_startBtn.Select();
			}
		}

		protected override void OnPanelClosed()
		{
			ClosePopup();
		}

		private void BuildUI()
		{
			GameObject obj = new GameObject("Bg", typeof(RectTransform), typeof(Image));
			obj.transform.SetParent(base.transform, worldPositionStays: false);
			StretchFull(obj.GetComponent<RectTransform>());
			obj.GetComponent<Image>().color = new Color(0.03f, 0.04f, 0.06f, 0.96f);
			obj.transform.SetAsFirstSibling();
			GameObject obj2 = new GameObject("Title", typeof(RectTransform), typeof(Text));
			obj2.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform component = obj2.GetComponent<RectTransform>();
			Vector2 vector3 = (component.anchorMin = (component.anchorMax = new Vector2(0.5f, 0.9f)));
			component.sizeDelta = new Vector2(900f, 60f);
			component.anchoredPosition = Vector2.zero;
			Text component2 = obj2.GetComponent<Text>();
			component2.text = "曙光 — 房间设置";
			component2.alignment = TextAnchor.MiddleCenter;
			component2.fontSize = 36;
			component2.color = Color.white;
			component2.font = Font();
			CreateDropdownRow(0, "地图", () => FpsRoomConfig.AllowedMapNames(FpsRoomConfig.CurrentMode), () => FpsRoomConfig.CurrentAllowedMapSlot, delegate(int i)
			{
				FpsRoomConfig.SelectAllowedMap(FpsRoomConfig.CurrentMode, i);
			});
			CreateDropdownRow(1, "模式", () => FpsRoomConfig.Modes, () => FpsRoomConfig.ModeIndex, delegate(int i)
			{
				FpsRoomConfig.ModeIndex = i;
				FpsRoomConfig.NormalizeMapSelectionForMode();
			});
			CreateDropdownRow(2, "赛制（先赢回合数）", () => Labels(FpsRoomConfig.RoundChoices, "回合"), () => FpsRoomConfig.RoundIndex, delegate(int i)
			{
				FpsRoomConfig.RoundIndex = i;
			});
			CreateDropdownRow(3, "每回合时间", () => LabelsF(FpsRoomConfig.BattleChoices, "秒"), () => FpsRoomConfig.BattleIndex, delegate(int i)
			{
				FpsRoomConfig.BattleIndex = i;
			});
			CreateDropdownRow(4, "感染倒计时", () => LabelsF(FpsRoomConfig.WarmupChoices, "秒"), () => FpsRoomConfig.WarmupIndex, delegate(int i)
			{
				FpsRoomConfig.WarmupIndex = i;
			});
			CreateDropdownRow(5, "阵营", () => new string[2] { "人类", "随机" }, () => FpsRoomConfig.FactionRandom ? 1 : 0, delegate(int i)
			{
				FpsRoomConfig.FactionRandom = i == 1;
			});
			CreateDropdownRow(6, "添加 BOT", () => new string[2] { "否", "是" }, () => FpsRoomConfig.AddBots ? 1 : 0, delegate(int i)
			{
				FpsRoomConfig.AddBots = i == 1;
			});
			CreateDropdownRow(7, "总人数（含玩家）", () => Labels(FpsRoomConfig.BotChoices, "人"), () => FpsRoomConfig.BotIndex, delegate(int i)
			{
				FpsRoomConfig.BotIndex = i;
			});
			CreateDropdownRow(8, "难度", () => FpsRoomConfig.ProfileNames, () => FpsRoomConfig.ProfileIndex, delegate(int i)
			{
				FpsRoomConfig.ProfileIndex = i;
			});
			_startBtn = MakeButton("开始游戏", new Color(0.12f, 0.48f, 0.2f, 1f), new Vector2(0.5f, 0.09f), new Vector2(-150f, 0f), new Vector2(280f, 60f));
			_startBtn.onClick.AddListener(OnStartClicked);
			Button button = MakeButton("返回", new Color(0.18f, 0.19f, 0.23f, 1f), new Vector2(0.5f, 0.09f), new Vector2(160f, 0f), new Vector2(180f, 60f));
			button.onClick.AddListener(delegate
			{
				ClosePopup();
				UIManager.Instance.ClosePanel();
			});
			if (EventSystem.current != null)
			{
				_startBtn.navigation = new Navigation
				{
					mode = Navigation.Mode.Explicit,
					selectOnUp = button,
					selectOnDown = button
				};
				button.navigation = new Navigation
				{
					mode = Navigation.Mode.Explicit,
					selectOnUp = _startBtn,
					selectOnDown = _startBtn
				};
			}
		}

		private void CreateDropdownRow(int index, string label, Func<string[]> options, Func<int> selected, Action<int> pick)
		{
			float y = 0.8f - (float)index * 0.072f;
			GameObject gameObject = new GameObject("Row_" + index, typeof(RectTransform), typeof(Image));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform component = gameObject.GetComponent<RectTransform>();
			Vector2 vector3 = (component.anchorMin = (component.anchorMax = new Vector2(0.5f, y)));
			component.sizeDelta = new Vector2(760f, 52f);
			component.anchoredPosition = Vector2.zero;
			gameObject.GetComponent<Image>().color = new Color(0.1f, 0.11f, 0.14f, 0.92f);
			GameObject obj = new GameObject("Label", typeof(RectTransform), typeof(Text));
			obj.transform.SetParent(gameObject.transform, worldPositionStays: false);
			RectTransform component2 = obj.GetComponent<RectTransform>();
			component2.anchorMin = new Vector2(0f, 0f);
			component2.anchorMax = new Vector2(1f, 1f);
			component2.offsetMin = new Vector2(20f, 0f);
			component2.offsetMax = new Vector2(-280f, 0f);
			Text component3 = obj.GetComponent<Text>();
			component3.text = label;
			component3.fontSize = 22;
			component3.color = new Color(0.85f, 0.88f, 0.95f);
			component3.alignment = TextAnchor.MiddleLeft;
			component3.font = Font();
			component3.raycastTarget = false;
			GameObject gameObject2 = new GameObject("ValueBtn", typeof(RectTransform), typeof(Image), typeof(Button));
			gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			RectTransform brt = gameObject2.GetComponent<RectTransform>();
			vector3 = (brt.anchorMin = (brt.anchorMax = new Vector2(1f, 0.5f)));
			brt.pivot = new Vector2(1f, 0.5f);
			brt.sizeDelta = new Vector2(240f, 40f);
			brt.anchoredPosition = new Vector2(-16f, 0f);
			gameObject2.GetComponent<Image>().color = new Color(0.16f, 0.2f, 0.28f, 1f);
			Button component4 = gameObject2.GetComponent<Button>();
			Text vtext = MakeText(gameObject2.transform, "", 20, Color.white, TextAnchor.MiddleCenter);
			_refreshers.Add(delegate
			{
				string[] array = options();
				int num = FpsRoomConfig.ClampIdx(selected(), array.Length);
				if (vtext != null)
				{
					vtext.text = ((array.Length != 0) ? (array[num] + "  ▾") : "—");
				}
			});
			component4.onClick.AddListener(delegate
			{
				if (_popup != null)
				{
					ClosePopup();
				}
				else
				{
					OpenPopup(brt, options(), FpsRoomConfig.ClampIdx(selected(), options().Length), delegate(int i)
					{
						pick(i);
					});
				}
			});
		}

		private void OpenPopup(RectTransform anchorBtn, string[] options, int selected, Action<int> onPick)
		{
			ClosePopup();
			if (options == null || options.Length == 0)
			{
				return;
			}
			_popupBlocker = new GameObject("PopupBlocker", typeof(RectTransform), typeof(Image));
			_popupBlocker.transform.SetParent(base.transform, worldPositionStays: false);
			StretchFull(_popupBlocker.GetComponent<RectTransform>());
			Image component = _popupBlocker.GetComponent<Image>();
			component.color = new Color(0f, 0f, 0f, 0.001f);
			component.raycastTarget = true;
			Button button = _popupBlocker.AddComponent<Button>();
			button.transition = Selectable.Transition.None;
			button.onClick.AddListener(ClosePopup);
			_popupBlocker.transform.SetAsLastSibling();
			float y = (float)options.Length * 34f;
			_popup = new GameObject("Popup", typeof(RectTransform), typeof(Image));
			_popup.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform component2 = _popup.GetComponent<RectTransform>();
			component2.sizeDelta = new Vector2(240f, y);
			bool flag = anchorBtn.position.y > (float)Screen.height * 0.42f;
			component2.pivot = new Vector2(1f, flag ? 1f : 0f);
			component2.position = anchorBtn.position;
			_popup.GetComponent<Image>().color = new Color(0.1f, 0.12f, 0.16f, 0.99f);
			for (int i = 0; i < options.Length; i++)
			{
				int idx = i;
				GameObject obj = new GameObject("Opt" + i, typeof(RectTransform), typeof(Image), typeof(Button));
				obj.transform.SetParent(_popup.transform, worldPositionStays: false);
				RectTransform component3 = obj.GetComponent<RectTransform>();
				float y2 = (flag ? 1f : 0f);
				component3.anchorMin = new Vector2(0f, y2);
				component3.anchorMax = new Vector2(1f, y2);
				component3.pivot = new Vector2(0.5f, y2);
				component3.sizeDelta = new Vector2(0f, 34f);
				component3.anchoredPosition = new Vector2(0f, flag ? ((float)(-i) * 34f) : ((float)i * 34f));
				obj.GetComponent<Image>().color = ((i == selected) ? new Color(0.2f, 0.42f, 0.3f, 1f) : new Color(0.14f, 0.16f, 0.2f, 1f));
				MakeText(obj.transform, options[i], 18, Color.white, TextAnchor.MiddleCenter);
				obj.GetComponent<Button>().onClick.AddListener(delegate
				{
					onPick(idx);
					ClosePopup();
					RefreshAll();
				});
			}
			_popup.transform.SetAsLastSibling();
		}

		private void ClosePopup()
		{
			if (_popup != null)
			{
				UnityEngine.Object.Destroy(_popup);
				_popup = null;
			}
			if (_popupBlocker != null)
			{
				UnityEngine.Object.Destroy(_popupBlocker);
				_popupBlocker = null;
			}
		}

		private void RefreshAll()
		{
			for (int i = 0; i < _refreshers.Count; i++)
			{
				_refreshers[i]();
			}
		}

		private void OnStartClicked()
		{
			ClosePopup();
			FpsRoomConfig.NormalizeMapSelectionForMode();
			Debug.Log("[FpsRoom] 开始游戏 —— 地图=" + FpsRoomConfig.CurrentMap.name + " 模式=" + FpsRoomConfig.CurrentMode + " " + $"赛制={FpsRoomConfig.Rounds}回合 每回合{FpsRoomConfig.BattleDuration:0}s " + $"热身{FpsRoomConfig.WarmupDuration:0}s BOT={FpsRoomConfig.AiCount} " + $"母体={FpsRoomConfig.MotherCount} 难度={FpsRoomConfig.ProfileName} " + "阵营=" + (FpsRoomConfig.FactionRandom ? "随机" : "人类"));
			UIManager.Instance.ClearAll();
			GameManager.Instance.StartGame();
		}

		private static string[] MapNames()
		{
			string[] array = new string[FpsRoomConfig.Maps.Length];
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = FpsRoomConfig.Maps[i].name;
			}
			return array;
		}

		private static string[] Labels(int[] vals, string unit)
		{
			string[] array = new string[vals.Length];
			for (int i = 0; i < vals.Length; i++)
			{
				array[i] = $"{vals[i]} {unit}";
			}
			return array;
		}

		private static string[] LabelsF(float[] vals, string unit)
		{
			string[] array = new string[vals.Length];
			for (int i = 0; i < vals.Length; i++)
			{
				array[i] = $"{vals[i]:0} {unit}";
			}
			return array;
		}

		private static void StretchFull(RectTransform rt)
		{
			rt.anchorMin = Vector2.zero;
			rt.anchorMax = Vector2.one;
			rt.offsetMin = Vector2.zero;
			rt.offsetMax = Vector2.zero;
		}

		private static Text MakeText(Transform parent, string content, int size, Color color, TextAnchor anchor)
		{
			GameObject obj = new GameObject("Text", typeof(RectTransform), typeof(Text));
			obj.transform.SetParent(parent, worldPositionStays: false);
			StretchFull(obj.GetComponent<RectTransform>());
			Text component = obj.GetComponent<Text>();
			component.text = content;
			component.fontSize = size;
			component.color = color;
			component.alignment = anchor;
			component.font = Font();
			component.raycastTarget = false;
			return component;
		}

		private Button MakeButton(string text, Color color, Vector2 anchor, Vector2 pos, Vector2 size)
		{
			GameObject obj = new GameObject("Btn_" + text, typeof(RectTransform), typeof(Image), typeof(Button));
			obj.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform component = obj.GetComponent<RectTransform>();
			Vector2 vector3 = (component.anchorMin = (component.anchorMax = anchor));
			component.pivot = new Vector2(0.5f, 0.5f);
			component.sizeDelta = size;
			component.anchoredPosition = pos;
			obj.GetComponent<Image>().color = color;
			MakeText(obj.transform, text, 24, Color.white, TextAnchor.MiddleCenter);
			return obj.GetComponent<Button>();
		}

		private static Font Font()
		{
			return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
		}
	}
}
