using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Dawn.Gameplay.FPS
{
	public class BioZLoadoutPanel : MonoBehaviour
	{
		private static BioZLoadoutPanel _inst;

		private static readonly string[] EntryNames = new string[5] { "AK47", "MP5", "M3", "AWP", "M60" };

		private static readonly string[] EntryKinds = new string[5] { "步枪", "冲锋枪", "霰弹枪", "狙击枪", "机枪" };

		private static readonly string[] EntryStats = new string[5] { "28 伤害 · 10/s · 35/140 · 均衡主力", "17 伤害 · 13/s · 30/150 · 高射速近战泼洒", "8×24 弹丸 · 1.1/s · 7/28 · 贴脸爆发", "300 伤害 · 0.9/s · 10/30 · 两枪爆头", "20 伤害 · 8/s · 100/200 · 大弹匣压制" };

		private FpsPlayerController _player;

		private BiochemicalMatchBase _match;

		private Text _titleText;

		private Text _hintText;

		private readonly Text[] _rowTexts = new Text[5];

		private bool _shopMode;

		public static bool IsOpen { get; private set; }

		public static int LastClosedFrame { get; private set; } = -1;


		public static void Toggle(FpsPlayerController player)
		{
			Toggle(player, shopMode: false);
		}

		public static void Toggle(FpsPlayerController player, bool shopMode)
		{
			if (IsOpen)
			{
				ForceClose();
			}
			else if (!(player == null))
			{
				if (_inst == null)
				{
					GameObject obj = new GameObject("BioZ_LoadoutPanel");
					_inst = obj.AddComponent<BioZLoadoutPanel>();
					Object.DontDestroyOnLoad(obj);
				}
				_inst.Show(player, shopMode);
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
			}
		}

		public static IEnumerator PrewarmRoutine(FpsPlayerController player)
		{
			if (!IsOpen && !(player == null))
			{
				if (_inst == null)
				{
					GameObject obj = new GameObject("BioZ_LoadoutPanel");
					_inst = obj.AddComponent<BioZLoadoutPanel>();
					Object.DontDestroyOnLoad(obj);
				}
				_inst._player = player;
				_inst._shopMode = false;
				if (_inst._hintText == null)
				{
					_inst.BuildLayout();
				}
				_inst._titleText.text = "选择主武器（倒计时内有效）";
				_inst.RefreshRows();
				_inst.gameObject.SetActive(value: true);
				yield return null;
				_inst.gameObject.SetActive(value: false);
			}
		}

		private void Show(FpsPlayerController player, bool shopMode = false)
		{
			_player = player;
			_shopMode = shopMode;
			if (_match == null)
			{
				_match = Object.FindObjectOfType<BiochemicalMatchBase>();
			}
			if (_hintText == null)
			{
				BuildLayout();
			}
			_titleText.text = (shopMode ? "口袋商店 —— 随时购买主武器" : "选择主武器（倒计时内有效）");
			RefreshRows();
			base.gameObject.SetActive(value: true);
			IsOpen = true;
		}

		private void RefreshRows()
		{
			string text = ((_player != null) ? _player.PrimaryWeaponName : null);
			for (int i = 0; i < EntryNames.Length; i++)
			{
				bool flag = EntryNames[i] == text;
				_rowTexts[i].text = string.Format("{0}{1}. {2}  [{3}]\n      {4}", flag ? "▶ " : "", i + 1, EntryNames[i], EntryKinds[i], EntryStats[i]);
				_rowTexts[i].color = (flag ? new Color(1f, 0.85f, 0.2f) : Color.white);
			}
		}

		private void BuildLayout()
		{
			GameObject gameObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			Canvas component = gameObject.GetComponent<Canvas>();
			component.renderMode = RenderMode.ScreenSpaceOverlay;
			component.sortingOrder = 180;
			CanvasScaler component2 = gameObject.GetComponent<CanvasScaler>();
			component2.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			component2.referenceResolution = new Vector2(1920f, 1080f);
			BioZCardUI.CreateImage(gameObject.transform, "Mask", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.55f)).raycastTarget = false;
			_titleText = BioZCardUI.CreateText(gameObject.transform, "Title", "选择主武器（倒计时内有效）", 40, new Vector2(0.5f, 0.86f), new Vector2(900f, 56f), Color.white);
			for (int i = 0; i < _rowTexts.Length; i++)
			{
				Text text = BioZCardUI.CreateText(gameObject.transform, $"Row{i}", "", 24, new Vector2(0.5f, 0.72f - (float)i * 0.105f), new Vector2(820f, 88f), Color.white);
				text.alignment = TextAnchor.MiddleLeft;
				text.horizontalOverflow = HorizontalWrapMode.Overflow;
				text.verticalOverflow = VerticalWrapMode.Overflow;
				_rowTexts[i] = text;
			}
			_hintText = BioZCardUI.CreateText(gameObject.transform, "Hint", "按 1~5 选择 · 按 B 关闭", 22, new Vector2(0.5f, 0.12f), new Vector2(800f, 34f), new Color(1f, 1f, 1f, 0.7f));
		}

		private void Update()
		{
			if (!IsOpen)
			{
				return;
			}
			if (_player == null || _player.IsDead || _player.IsZombieForm || _match == null || _match.IsEnded || (!_shopMode && !_match.InWarmup))
			{
				ForceClose();
				return;
			}
			if (Input.GetKeyDown(KeyCode.B))
			{
				ForceClose();
				return;
			}
			for (int i = 0; i < EntryNames.Length; i++)
			{
				if (Input.GetKeyDown((KeyCode)(49 + i)))
				{
					Pick(i);
					break;
				}
			}
		}

		private void Pick(int index)
		{
			if (!(_player == null) && index >= 0 && index < EntryNames.Length)
			{
				_player.SwapPrimary(Create(index));
				ForceClose();
			}
		}

		private static WeaponBase Create(int index)
		{
			return index switch
			{
				0 => FpsWeaponFactory.CreateAk47(), 
				1 => FpsWeaponFactory.CreateMp5(), 
				2 => FpsWeaponFactory.CreateM3(), 
				3 => FpsWeaponFactory.CreateAwp(), 
				_ => FpsWeaponFactory.CreateM60(), 
			};
		}
	}
}
