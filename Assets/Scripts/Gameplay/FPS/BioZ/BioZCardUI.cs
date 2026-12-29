using System;
using Dawn.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dawn.Gameplay.FPS
{
	public class BioZCardUI : MonoBehaviour
	{
		private static BioZCardUI _inst;

		private Canvas _canvas;

		private Text _titleText;

		private Text _energyText;

		private readonly GameObject[] _cards = new GameObject[3];

		private readonly Text[] _cardName = new Text[3];

		private readonly Text[] _cardDesc = new Text[3];

		private readonly Text[] _cardRarity = new Text[3];

		private BioZProgression _prog;

		private MutationSkillDef?[] _options = new MutationSkillDef?[3];

		private Action<MutationSkillDef> _onPicked;

		private bool _rerollUsed;

		public static bool IsOpen { get; private set; }

		public static void OpenForPlayer(MutationSkillDef?[] options, Action<MutationSkillDef> onPicked)
		{
			OpenFor(null, options, onPicked);
		}

		public static void OpenFor(BioZProgression prog, MutationSkillDef?[] options, Action<MutationSkillDef> onPicked)
		{
			if (_inst == null)
			{
				GameObject obj = new GameObject("BioZ_CardUI");
				_inst = obj.AddComponent<BioZCardUI>();
				UnityEngine.Object.DontDestroyOnLoad(obj);
			}
			_inst.Show(prog, options, onPicked);
		}

		private void Show(BioZProgression prog, MutationSkillDef?[] options, Action<MutationSkillDef> onPicked)
		{
			_prog = prog;
			_options = options;
			_onPicked = onPicked;
			_rerollUsed = false;
			if (_canvas == null)
			{
				BuildLayout();
			}
			for (int i = 0; i < 3; i++)
			{
				_cards[i].SetActive(options != null && i < options.Length && options[i].HasValue);
				if (options != null && i < options.Length && options[i].HasValue)
				{
					MutationSkillDef value = options[i].Value;
					_cardName[i].text = value.name;
					_cardName[i].color = Color.white;
					string text = BioZProgression.SkillValueText(value, (!(_prog != null)) ? 1 : _prog.Level);
					_cardDesc[i].text = value.desc + "\n" + text;
					_cardRarity[i].text = "";
					_cards[i].transform.Find("Border").GetComponent<Image>().color = new Color(0.72f, 0.72f, 0.72f, 0.9f);
				}
			}
			RefreshEnergyText();
			base.gameObject.SetActive(value: true);
			Time.timeScale = 0f;
			CursorManager.PushUnlock(this);
			IsOpen = true;
		}

		private void RefreshEnergyText()
		{
			if (!(_energyText == null))
			{
				bool flag = _prog != null && _prog.EnergyFull && !_rerollUsed;
				_energyText.text = (flag ? "能量已满 —— 按 X 重抽三选一" : (_rerollUsed ? "本局已 Reroll" : $"能量 {((_prog != null) ? Mathf.CeilToInt(_prog.Energy) : 0)}/100"));
				_energyText.color = (flag ? new Color(1f, 0.85f, 0.2f) : new Color(0.75f, 0.75f, 0.75f));
			}
		}

		private void BuildLayout()
		{
			GameObject gameObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			_canvas = gameObject.GetComponent<Canvas>();
			_canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			_canvas.sortingOrder = 200;
			CanvasScaler component = gameObject.GetComponent<CanvasScaler>();
			component.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			component.referenceResolution = new Vector2(1920f, 1080f);
			CreateImage(gameObject.transform, "Mask", new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.62f)).raycastTarget = true;
			_titleText = CreateText(gameObject.transform, "Title", "变异进化 —— 选择一项强化", 44, new Vector2(0.5f, 0.86f), new Vector2(700f, 60f), Color.white);
			CreateText(gameObject.transform, "Hint", "点击卡牌或按 1 / 2 / 3 选择", 22, new Vector2(0.5f, 0.79f), new Vector2(600f, 34f), new Color(1f, 1f, 1f, 0.65f));
			_energyText = CreateText(gameObject.transform, "Energy", "", 22, new Vector2(0.5f, 0.16f), new Vector2(600f, 34f), Color.white);
			for (int i = 0; i < 3; i++)
			{
				float x = (float)(i - 1) * 340f;
				RectTransform component2 = new GameObject($"Card{i}", typeof(RectTransform)).GetComponent<RectTransform>();
				component2.SetParent(gameObject.transform, worldPositionStays: false);
				Vector2 vector2 = (component2.pivot = new Vector2(0.5f, 0.5f));
				Vector2 vector5 = (component2.anchorMin = (component2.anchorMax = vector2));
				component2.anchoredPosition = new Vector2(x, 20f);
				component2.sizeDelta = new Vector2(300f, 420f);
				_cards[i] = component2.gameObject;
				Image image = component2.gameObject.AddComponent<Image>();
				image.color = new Color(0.09f, 0.1f, 0.13f, 0.97f);
				image.raycastTarget = true;
				RectTransform component3 = new GameObject("Border", typeof(RectTransform)).GetComponent<RectTransform>();
				component3.SetParent(component2, worldPositionStays: false);
				component3.anchorMin = Vector2.zero;
				component3.anchorMax = Vector2.one;
				component3.offsetMin = new Vector2(3f, 3f);
				component3.offsetMax = new Vector2(-3f, -3f);
				Image image2 = component3.gameObject.AddComponent<Image>();
				image2.color = Color.white;
				image2.raycastTarget = false;
				RectTransform component4 = new GameObject("Inner", typeof(RectTransform)).GetComponent<RectTransform>();
				component4.SetParent(component2, worldPositionStays: false);
				component4.anchorMin = Vector2.zero;
				component4.anchorMax = Vector2.one;
				component4.offsetMin = new Vector2(8f, 8f);
				component4.offsetMax = new Vector2(-8f, -8f);
				Image image3 = component4.gameObject.AddComponent<Image>();
				image3.color = new Color(0.09f, 0.1f, 0.13f, 1f);
				image3.raycastTarget = false;
				_cardRarity[i] = CreateText(component2, "Rarity", "", 24, new Vector2(0.5f, 0.9f), new Vector2(260f, 36f), Color.white);
				_cardName[i] = CreateText(component2, "Name", "", 36, new Vector2(0.5f, 0.76f), new Vector2(260f, 48f), Color.white);
				_cardDesc[i] = CreateText(component2, "Desc", "", 20, new Vector2(0.5f, 0.52f), new Vector2(240f, 150f), new Color(0.85f, 0.87f, 0.9f));
				_cardDesc[i].alignment = TextAnchor.UpperCenter;
				CreateText(component2, "Key", (i + 1).ToString(), 30, new Vector2(0.5f, 0.1f), new Vector2(80f, 44f), new Color(1f, 1f, 1f, 0.55f));
				int idx = i;
				Button button = component2.gameObject.AddComponent<Button>();
				button.targetGraphic = image;
				button.onClick.AddListener(delegate
				{
					Pick(idx);
				});
			}
			if (UnityEngine.Object.FindObjectOfType<EventSystem>() == null)
			{
				GameObject obj = new GameObject("EventSystem");
				obj.transform.SetParent(base.transform, worldPositionStays: false);
				obj.AddComponent<EventSystem>();
				obj.AddComponent<StandaloneInputModule>();
			}
		}

		internal static Image CreateImage(Transform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax, Color color)
		{
			RectTransform component = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(parent, worldPositionStays: false);
			component.anchorMin = aMin;
			component.anchorMax = aMax;
			component.offsetMin = offMin;
			component.offsetMax = offMax;
			Image image = component.gameObject.AddComponent<Image>();
			image.color = color;
			return image;
		}

		internal static Text CreateText(Transform parent, string name, string content, int size, Vector2 anchor, Vector2 size2, Color color)
		{
			RectTransform component = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(parent, worldPositionStays: false);
			Vector2 vector2 = (component.pivot = new Vector2(0.5f, 0.5f));
			Vector2 vector5 = (component.anchorMin = (component.anchorMax = vector2));
			component.anchoredPosition = Vector2.zero;
			component.sizeDelta = size2;
			vector5 = (component.anchorMin = (component.anchorMax = anchor));
			Text text = component.gameObject.AddComponent<Text>();
			text.text = content;
			text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			text.fontSize = size;
			text.color = color;
			text.alignment = TextAnchor.MiddleCenter;
			text.horizontalOverflow = HorizontalWrapMode.Overflow;
			text.raycastTarget = false;
			return text;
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
				Time.timeScale = 1f;
				if (_inst != null)
				{
					CursorManager.PopUnlock(_inst);
				}
			}
		}

		private void Pick(int idx)
		{
			if (IsOpen && _options != null && idx < _options.Length && _options[idx].HasValue)
			{
				Close(_options[idx].Value);
			}
		}

		private void Close(MutationSkillDef picked)
		{
			IsOpen = false;
			Time.timeScale = 1f;
			base.gameObject.SetActive(value: false);
			CursorManager.PopUnlock(this);
			_onPicked?.Invoke(picked);
		}

		private void Update()
		{
			if (IsOpen)
			{
				if (Input.GetKeyDown(KeyCode.Alpha1))
				{
					Pick(0);
				}
				else if (Input.GetKeyDown(KeyCode.Alpha2))
				{
					Pick(1);
				}
				else if (Input.GetKeyDown(KeyCode.Alpha3))
				{
					Pick(2);
				}
				else if (Input.GetKeyDown(KeyCode.X))
				{
					TryReroll();
				}
			}
		}

		private void TryReroll()
		{
			if (!_rerollUsed && !(_prog == null))
			{
				MutationSkillDef?[] array = _prog.Reroll();
				if (array != null)
				{
					_rerollUsed = true;
					_options = array;
					Show(_prog, _options, _onPicked);
					_energyText.text = "本局已 Reroll";
					_energyText.color = new Color(0.75f, 0.75f, 0.75f);
				}
			}
		}
	}
}
