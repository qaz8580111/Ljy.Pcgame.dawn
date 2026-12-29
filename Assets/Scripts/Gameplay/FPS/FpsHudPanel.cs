using System;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Dawn.Gameplay.FPS
{
	public class FpsHudPanel : UIPanel
	{
		private sealed class CrateTrackerItem
		{
			public RectTransform root;

			public Image arrow;

			public Text text;

			public bool visible;

			public string lastText;
		}

		private Text _hpText;

		private Text _ammoText;

		private Text _weaponText;

		private Text _boostText;

		private RectTransform _crossRect;

		private bool _crosshairHideRequested;

		private bool _crosshairApplied = true;

		private BiochemicalMatchBase _scoreMatch;

		private Text _combatBanner;

		private float _combatBannerUntil;

		private Action _combatFeedbackUnsub;

		private Text _levelUpBanner;

		private Image _levelUpFlash;

		private float _levelUpBannerStart;

		private float _levelUpBannerUntil;

		private bool _xpPulseActive;

		private float _xpPulseUntil;

		private Action _levelUpFeedbackUnsub;

		private static readonly Color XpBaseColor = new Color(0.55f, 0.88f, 1f, 0.95f);

		private static readonly Color ProgressBaseColor = new Color(0.35f, 0.9f, 0.75f, 0.95f);

		private static readonly Color LevelUpGold = new Color(1f, 0.85f, 0.3f, 1f);

		private RawImage _minimapImage;

		private RectTransform _minimapArrow;

		private FpsMinimapRenderer _minimap;

		private BiochemicalMatchBase _minimapMatch;

		private Image[] _zombieDots;

		private const int MaxZombieDots = 16;

		private readonly List<Text> _botLabels = new List<Text>();

		private readonly List<string> _botLabelTexts = new List<string>();

		private readonly List<bool> _botLabelZombie = new List<bool>();

		private readonly List<BiochemicalMatchBase.BotNameplate> _botNameplates = new List<BiochemicalMatchBase.BotNameplate>();

		private readonly List<Text> _huntingMarkers = new List<Text>();

		private readonly List<Vector3> _huntingAnchors = new List<Vector3>();

		private int _lastHpShown = -1;

		private string _lastAmmoShown;

		private string _lastWeaponShown;

		private bool _lastBoosted;

		private bool _lastDead;

		private const int FeedMaxLines = 6;

		private const float FeedLifeSeconds = 7f;

		private readonly Text[] _feedLines = new Text[6];

		private readonly Image[] _feedSkulls = new Image[6];

		private int _feedLastVersion = -1;

		private float _feedRefreshTimer;

		private static Sprite _skullSprite;

		private Text _sbHuman;

		private Text _sbRound;

		private Text _sbZombie;

		private Text _sbAlive;

		private Text _sbTime;

		private Text _sbInfected;

		private int _sbLastHuman = -1;

		private int _sbLastRound = -1;

		private int _sbLastZombie = -1;

		private int _sbLastAlive = -1;

		private int _sbLastSec = -1;

		private int _sbLastInfected = -1;

		private bool _sbLastWarmup;

		private bool _sbLastMissing;

		private static Sprite _sharedDotSprite;

		private readonly Vector2[] _dotLastPos = new Vector2[16];

		private readonly float[] _dotLastSize = new float[16];

		private readonly bool[] _dotLastMother = new bool[16];

		private static Sprite _uiWhiteSprite;

		private Text _xpText;

		private Image _levelProgressFill;

		private Text _levelProgressText;

		private Text _moraleText;

		private Text _heroBanner;

		private Text _spectateText;

		private Text _crateHintText;

		private Text _dropHintText;

		private bool _dropHintShown;

		private string _dropHintLast = "";

		private bool _crateHintShown;

		private Text _activeSkillsText;

		private FpsPlayerController _activeSkillsPlayer;

		private BioZProgression _activeSkillsProg;

		private int _activeSkillsCount = -1;

		private SkillFaction _activeSkillsFaction;

		private const int MaxCrateTrackers = 16;

		private readonly List<CrateTrackerItem> _crateTrackers = new List<CrateTrackerItem>(16);

		private readonly List<Vector3> _cratePositions = new List<Vector3>(16);

		private Camera _crateTrackerCam;

		private int _bzLastMoralePct = -1;

		private bool _bzLastHero;

		private bool _bzLastSpectate;

		private string _bzLastSpectateWho;

		private int _bzLastPoints = -1;

		private int _bzLastLevel = -1;

		private int _bzLastLevelPct = -1;

		private RectTransform _zgRoot;

		private Image _zgIconBg;

		private Text _zgIconText;

		private GameObject _zgCooldownRoot;

		private Image _zgCooldownFill;

		private bool _zgShown;

		private string _zgLastCache;

		private RectTransform _evolveRoot;

		private Text _evolveChain;

		private string _evolveLastCache;

		private static Sprite _crateArrowSprite;

		private static Sprite UiWhiteSprite
		{
			get
			{
				if (_uiWhiteSprite == null)
				{
					Texture2D texture2D = new Texture2D(1, 1, TextureFormat.RGBA32, mipChain: false);
					texture2D.SetPixel(0, 0, Color.white);
					texture2D.Apply();
					texture2D.hideFlags = HideFlags.HideAndDontSave;
					_uiWhiteSprite = Sprite.Create(texture2D, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 100f);
					_uiWhiteSprite.hideFlags = HideFlags.HideAndDontSave;
				}
				return _uiWhiteSprite;
			}
		}

		protected override void Awake()
		{
			layer = PanelLayer.HUD;
			base.Awake();
			BuildUi();
		}

		protected override void OnPanelOpened()
		{
			EnsureMinimapBound();
			if (_combatFeedbackUnsub == null)
			{
				_combatFeedbackUnsub = EventBus.Subscribe<OnCombatFeedbackEvent>(OnCombatFeedback);
			}
			if (_levelUpFeedbackUnsub == null)
			{
				_levelUpFeedbackUnsub = EventBus.Subscribe<OnLevelUpFeedbackEvent>(OnLevelUpFeedback);
			}
		}

		private void LateUpdate()
		{
			UpdateBotNameplates();
			foreach (Text huntingMarker in _huntingMarkers)
			{
				huntingMarker.enabled = false;
			}
			BiochemicalZMatch biochemicalZMatch = _scoreMatch as BiochemicalZMatch;
			if ((object)biochemicalZMatch == null || biochemicalZMatch == null || biochemicalZMatch.IsEnded || biochemicalZMatch.InWarmup)
			{
				return;
			}
			Camera main = Camera.main;
			if (main == null)
			{
				return;
			}
			biochemicalZMatch.CollectHuntingMarks(_huntingAnchors);
			RectTransform rectTransform = (RectTransform)base.transform;
			int num = 0;
			foreach (Vector3 huntingAnchor in _huntingAnchors)
			{
				Vector3 vector = main.WorldToViewportPoint(huntingAnchor);
				if (!(vector.z <= 0f) && !(vector.x <= 0f) && !(vector.x >= 1f) && !(vector.y <= 0f) && !(vector.y >= 1f) && RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, main.WorldToScreenPoint(huntingAnchor), null, out var localPoint))
				{
					if (num == _huntingMarkers.Count)
					{
						GameObject obj = new GameObject("Hunting Mark", typeof(RectTransform));
						obj.transform.SetParent(rectTransform, worldPositionStays: false);
						Text text = obj.AddComponent<Text>();
						text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
						text.text = "◆";
						text.fontSize = 20;
						text.color = new Color(1f, 0.55f, 0.15f);
						text.alignment = TextAnchor.MiddleCenter;
						text.raycastTarget = false;
						text.rectTransform.sizeDelta = new Vector2(32f, 32f);
						_huntingMarkers.Add(text);
					}
					Text text2 = _huntingMarkers[num++];
					text2.rectTransform.localPosition = localPoint + Vector2.up * 20f;
					text2.enabled = true;
				}
			}
		}

		private void UpdateBotNameplates()
		{
			for (int i = 0; i < _botLabels.Count; i++)
			{
				_botLabels[i].enabled = false;
			}
			if (_scoreMatch == null)
			{
				_scoreMatch = UnityEngine.Object.FindObjectOfType<BiochemicalMatchBase>();
			}
			if (_scoreMatch == null)
			{
				return;
			}
			Camera main = Camera.main;
			if (main == null)
			{
				return;
			}
			_scoreMatch.CollectBotNameplates(_botNameplates);
			RectTransform rectTransform = (RectTransform)base.transform;
			Vector3 position = main.transform.position;
			int num = 0;
			for (int j = 0; j < _botNameplates.Count; j++)
			{
				BiochemicalMatchBase.BotNameplate botNameplate = _botNameplates[j];
				Vector3 vector = main.WorldToViewportPoint(botNameplate.anchor);
				if (!(vector.z <= 0f) && !(vector.x <= 0f) && !(vector.x >= 1f) && !(vector.y <= 0f) && !(vector.y >= 1f) && BotPerception.HasLineOfSight(position, botNameplate.visibilityPoint) && RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, main.WorldToScreenPoint(botNameplate.anchor), null, out var localPoint))
				{
					if (num == _botLabels.Count)
					{
						GameObject obj = new GameObject("Bot Nameplate", typeof(RectTransform));
						obj.transform.SetParent(rectTransform, worldPositionStays: false);
						Text text = obj.AddComponent<Text>();
						text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
						text.fontSize = 15;
						text.fontStyle = FontStyle.Bold;
						text.alignment = TextAnchor.MiddleCenter;
						text.raycastTarget = false;
						text.rectTransform.sizeDelta = new Vector2(220f, 24f);
						text.color = new Color(1f, 0.72f, 0.72f, 1f);
						AddTextOutline(text);
						_botLabels.Add(text);
						_botLabelTexts.Add(null);
						_botLabelZombie.Add(item: true);
					}
					Text text2 = _botLabels[num];
					if (_botLabelTexts[num] != botNameplate.text)
					{
						_botLabelTexts[num] = botNameplate.text;
						text2.text = botNameplate.text;
					}
					if (_botLabelZombie[num] != botNameplate.isZombie)
					{
						_botLabelZombie[num] = botNameplate.isZombie;
						text2.color = (botNameplate.isZombie ? new Color(1f, 0.72f, 0.72f, 1f) : new Color(0.82f, 0.92f, 1f, 1f));
					}
					text2.rectTransform.localPosition = localPoint + Vector2.up * 14f;
					text2.enabled = true;
					num++;
				}
			}
		}

		protected override void OnPanelClosed()
		{
			if (_combatFeedbackUnsub != null)
			{
				_combatFeedbackUnsub();
				_combatFeedbackUnsub = null;
			}
			if (_levelUpFeedbackUnsub != null)
			{
				_levelUpFeedbackUnsub();
				_levelUpFeedbackUnsub = null;
			}
		}

		private void UpdateDropHint()
		{
			if (_dropHintText == null)
			{
				return;
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			string text = null;
			if (instance != null && !instance.IsDead && !instance.IsZombieForm)
			{
				DroppedWeapon droppedWeapon = DroppedWeapon.Nearest(instance.transform.position);
				if (droppedWeapon != null && droppedWeapon.Weapon != null && !droppedWeapon.RequiresExitBeforePickup)
				{
					int num = DroppedWeapon.SlotOf(droppedWeapon.Weapon.Kind);
					WeaponBase currentWeapon = instance.CurrentWeapon;
					if (num >= 0 && instance.GetWeaponInSlot(num) != null && currentWeapon != null && !currentWeapon.IsMelee && currentWeapon.Kind != WeaponKind.Throwable && DroppedWeapon.SlotOf(currentWeapon.Kind) == num)
					{
						text = "按 [G] 丢弃当前武器，拾取 " + droppedWeapon.Weapon.Name;
					}
				}
			}
			bool flag = text != null;
			if (flag && _dropHintLast != text)
			{
				_dropHintLast = text;
				_dropHintText.text = text;
			}
			if (flag != _dropHintShown)
			{
				_dropHintShown = flag;
				_dropHintText.gameObject.SetActive(flag);
			}
		}

		private void OnCombatFeedback(OnCombatFeedbackEvent e)
		{
			if (e != null && !(_combatBanner == null))
			{
				_combatBanner.text = e.text;
				switch (e.kind)
				{
				case OnCombatFeedbackEvent.Kind.Kill:
					_combatBanner.color = new Color(0.55f, 1f, 0.62f, 1f);
					break;
				case OnCombatFeedbackEvent.Kind.Infect:
					_combatBanner.color = new Color(1f, 0.45f, 0.45f, 1f);
					break;
				case OnCombatFeedbackEvent.Kind.Infected:
					_combatBanner.color = new Color(1f, 0.3f, 0.3f, 1f);
					break;
				default:
					_combatBanner.color = new Color(0.85f, 0.85f, 0.9f, 1f);
					break;
				}
				_combatBanner.gameObject.SetActive(value: true);
				_combatBannerUntil = Time.unscaledTime + 1.8f;
			}
		}

		private void OnLevelUpFeedback(OnLevelUpFeedbackEvent e)
		{
			if (e != null)
			{
				float unscaledTime = Time.unscaledTime;
				if (_levelUpBanner != null)
				{
					string arg = (string.IsNullOrEmpty(e.skillName) ? "" : ("  ·  学会「" + e.skillName + "」"));
					_levelUpBanner.text = $"⬆ 升级 LV.{e.level}{arg}";
					_levelUpBanner.gameObject.SetActive(value: true);
					_levelUpBannerStart = unscaledTime;
					_levelUpBannerUntil = unscaledTime + 2.2f;
					_levelUpBanner.rectTransform.localScale = new Vector3(0.55f, 0.55f, 1f);
				}
				if (_levelUpFlash != null)
				{
					_levelUpFlash.gameObject.SetActive(value: true);
					_levelUpFlash.color = new Color(1f, 0.86f, 0.4f, 0.34f);
				}
				_xpPulseActive = true;
				_xpPulseUntil = unscaledTime + 0.85f;
			}
		}

		private void UpdateLevelUpEffect()
		{
			float unscaledTime = Time.unscaledTime;
			if (_levelUpBanner != null && _levelUpBanner.gameObject.activeSelf)
			{
				float num = unscaledTime - _levelUpBannerStart;
				float num2 = ((num < 0.28f) ? Mathf.Lerp(0.55f, 1.15f, Mathf.Clamp01(num / 0.28f)) : ((num < 0.45f) ? Mathf.Lerp(1.15f, 1f, (num - 0.28f) / 0.17f) : 1f));
				_levelUpBanner.rectTransform.localScale = new Vector3(num2, num2, 1f);
				float a = ((num > _levelUpBannerUntil - _levelUpBannerStart - 0.45f) ? Mathf.Clamp01((_levelUpBannerUntil - unscaledTime) / 0.45f) : 1f);
				Color color = _levelUpBanner.color;
				color.a = a;
				_levelUpBanner.color = color;
				if (unscaledTime >= _levelUpBannerUntil)
				{
					_levelUpBanner.gameObject.SetActive(value: false);
				}
			}
			if (_levelUpFlash != null && _levelUpFlash.gameObject.activeSelf)
			{
				float num3 = unscaledTime - _levelUpBannerStart;
				float num4 = Mathf.Clamp01(1f - num3 / 0.55f) * 0.34f;
				Color color2 = _levelUpFlash.color;
				color2.a = num4;
				_levelUpFlash.color = color2;
				if (num4 <= 0.001f)
				{
					_levelUpFlash.gameObject.SetActive(value: false);
				}
			}
			if (!_xpPulseActive)
			{
				return;
			}
			float num5 = Mathf.Clamp01((_xpPulseUntil - unscaledTime) / 0.85f);
			float num6 = 1f + 0.3f * num5;
			if (_xpText != null)
			{
				_xpText.rectTransform.localScale = new Vector3(num6, num6, 1f);
				_xpText.color = Color.Lerp(XpBaseColor, LevelUpGold, num5);
			}
			if (_levelProgressFill != null)
			{
				_levelProgressFill.color = Color.Lerp(ProgressBaseColor, LevelUpGold, num5);
			}
			if (num5 <= 0f)
			{
				_xpPulseActive = false;
				if (_xpText != null)
				{
					_xpText.rectTransform.localScale = Vector3.one;
					_xpText.color = XpBaseColor;
				}
				if (_levelProgressFill != null)
				{
					_levelProgressFill.color = ProgressBaseColor;
				}
			}
		}

		private void Update()
		{
			if (_minimapImage != null && _minimap == null)
			{
				EnsureMinimapBound();
			}
			if (_minimapArrow != null && FpsPlayerController.Instance != null)
			{
				float y = FpsPlayerController.Instance.transform.eulerAngles.y;
				_minimapArrow.localRotation = Quaternion.Euler(0f, 0f, 0f - y);
			}
			UpdateZombieDots();
			UpdateScoreboard();
			UpdateBioZHud();
			UpdateLevelUpEffect();
			UpdateActiveSkillsList();
			UpdateCrateTracker();
			UpdateKillFeed();
			UpdateDropHint();
			if (_combatBanner != null && _combatBanner.gameObject.activeSelf && Time.unscaledTime >= _combatBannerUntil)
			{
				_combatBanner.gameObject.SetActive(value: false);
			}
		}

		private void EnsureMinimapBound()
		{
			if (!(_minimapImage == null))
			{
				if (_minimapMatch == null)
				{
					_minimapMatch = UnityEngine.Object.FindObjectOfType<BiochemicalMatchBase>();
				}
				if (_minimap == null && _minimapMatch != null)
				{
					_minimap = FpsMinimapRenderer.Create(base.transform, _minimapMatch.MapBounds);
				}
				if (_minimap != null)
				{
					_minimapImage.texture = _minimap.Texture;
				}
			}
		}

		public void SetState(float hp, string ammoText, string weaponName, bool boosted)
		{
			if (!(_hpText == null))
			{
				bool flag = hp <= 0f;
				if (flag != _lastDead)
				{
					_lastDead = flag;
					_hpText.color = (flag ? new Color(1f, 0.3f, 0.3f) : Color.white);
					ApplyCrosshairVisibility();
				}
				int num = Mathf.CeilToInt(Mathf.Max(0f, hp));
				if (num != _lastHpShown)
				{
					_lastHpShown = num;
					_hpText.text = num.ToString();
				}
				if (ammoText != _lastAmmoShown)
				{
					_lastAmmoShown = ammoText;
					_ammoText.text = ammoText;
				}
				if (weaponName != _lastWeaponShown)
				{
					_lastWeaponShown = weaponName;
					_weaponText.text = weaponName;
				}
				if (boosted != _lastBoosted)
				{
					_lastBoosted = boosted;
					_boostText.gameObject.SetActive(boosted);
				}
			}
		}

		public void SetCrosshairVisible(bool visible)
		{
			bool flag = !visible;
			if (flag != _crosshairHideRequested)
			{
				_crosshairHideRequested = flag;
				ApplyCrosshairVisibility();
			}
		}

		private void ApplyCrosshairVisibility()
		{
			if (!(_crossRect == null))
			{
				bool flag = !_lastDead && !_crosshairHideRequested;
				if (flag != _crosshairApplied || _crossRect.gameObject.activeSelf != flag)
				{
					_crosshairApplied = flag;
					_crossRect.gameObject.SetActive(flag);
				}
			}
		}

		public void SetCrateHint(bool show)
		{
			if (!(_crateHintText == null) && show != _crateHintShown)
			{
				_crateHintShown = show;
				_crateHintText.gameObject.SetActive(show);
			}
		}

		private void BuildUi()
		{
			base.transform.localScale = Vector3.one;
			RectTransform component = GetComponent<RectTransform>();
			component.anchorMin = Vector2.zero;
			component.anchorMax = Vector2.one;
			component.offsetMin = Vector2.zero;
			component.offsetMax = Vector2.zero;
			_levelUpFlash = MakeBar((RectTransform)base.transform, "LevelUpFlash", Vector2.zero, new Color(1f, 0.86f, 0.4f, 0f));
			RectTransform rectTransform = _levelUpFlash.rectTransform;
			rectTransform.anchorMin = Vector2.zero;
			rectTransform.anchorMax = Vector2.one;
			rectTransform.offsetMin = Vector2.zero;
			rectTransform.offsetMax = Vector2.zero;
			_levelUpFlash.gameObject.SetActive(value: false);
			BuildCrosshair();
			BuildHpBar();
			BuildAmmoBlock();
			BuildMinimap();
			BuildScoreboard();
			BuildBioZBlock();
			BuildCrateTracker();
			BuildKillFeed();
		}

		private void BuildKillFeed()
		{
			RectTransform component = new GameObject("KillFeed", typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(base.transform, worldPositionStays: false);
			Vector2 vector2 = (component.pivot = new Vector2(1f, 1f));
			Vector2 vector5 = (component.anchorMin = (component.anchorMax = vector2));
			component.anchoredPosition = new Vector2(-20f, -20f);
			component.sizeDelta = new Vector2(460f, 156f);
			for (int i = 0; i < 6; i++)
			{
				Text text = CreateText(component, "Line" + i, "", 16, TextAnchor.UpperRight, Vector2.zero);
				RectTransform rectTransform = text.rectTransform;
				rectTransform.anchorMin = new Vector2(0f, 1f);
				rectTransform.anchorMax = new Vector2(1f, 1f);
				rectTransform.pivot = new Vector2(1f, 1f);
				rectTransform.anchoredPosition = new Vector2(0f, (float)(-i) * 26f);
				rectTransform.sizeDelta = new Vector2(0f, 24f);
				text.horizontalOverflow = HorizontalWrapMode.Overflow;
				text.text = "";
				text.gameObject.SetActive(value: false);
				AddTextOutline(text);
				_feedLines[i] = text;
				GameObject obj = new GameObject("Skull" + i, typeof(RectTransform));
				Image image = obj.AddComponent<Image>();
				image.sprite = GetSkullSprite();
				image.raycastTarget = false;
				RectTransform rectTransform2 = image.rectTransform;
				rectTransform2.SetParent(component, worldPositionStays: false);
				vector5 = (rectTransform2.anchorMin = (rectTransform2.anchorMax = new Vector2(1f, 1f)));
				rectTransform2.pivot = new Vector2(1f, 0.5f);
				rectTransform2.sizeDelta = new Vector2(16f, 16f);
				obj.SetActive(value: false);
				_feedSkulls[i] = image;
			}
		}

		private void UpdateKillFeed()
		{
			if (_feedLines[0] == null)
			{
				return;
			}
			if (_scoreMatch == null)
			{
				_scoreMatch = UnityEngine.Object.FindObjectOfType<BiochemicalMatchBase>();
			}
			if (_scoreMatch == null)
			{
				return;
			}
			_feedRefreshTimer -= Time.deltaTime;
			if (_scoreMatch.FeedVersion == _feedLastVersion && _feedRefreshTimer > 0f)
			{
				return;
			}
			_feedRefreshTimer = 0.25f;
			_feedLastVersion = _scoreMatch.FeedVersion;
			IReadOnlyList<BiochemicalMatchBase.FeedEntry> feed = _scoreMatch.Feed;
			int num = 0;
			int num2 = feed.Count - 1;
			while (num2 >= 0 && num < 6)
			{
				BiochemicalMatchBase.FeedEntry feedEntry = feed[num2];
				if (!(Time.time - feedEntry.time > 7f))
				{
					int num3 = num;
					Text text = _feedLines[num3];
					num++;
					text.text = feedEntry.text;
					text.color = FeedColor(feedEntry.kind);
					if (!text.gameObject.activeSelf)
					{
						text.gameObject.SetActive(value: true);
					}
					Image image = _feedSkulls[num3];
					if (image != null)
					{
						if (feedEntry.skull)
						{
							float num4 = Mathf.Max(0f, text.preferredWidth);
							image.rectTransform.anchoredPosition = new Vector2(0f - (num4 + 5f), (float)(-num3) * 26f - 12f);
							if (!image.gameObject.activeSelf)
							{
								image.gameObject.SetActive(value: true);
							}
						}
						else if (image.gameObject.activeSelf)
						{
							image.gameObject.SetActive(value: false);
						}
					}
				}
				num2--;
			}
			for (int i = num; i < 6; i++)
			{
				if (_feedLines[i].gameObject.activeSelf)
				{
					_feedLines[i].gameObject.SetActive(value: false);
				}
				if (_feedSkulls[i] != null && _feedSkulls[i].gameObject.activeSelf)
				{
					_feedSkulls[i].gameObject.SetActive(value: false);
				}
			}
		}

		private static Sprite GetSkullSprite()
		{
			if (_skullSprite != null)
			{
				return _skullSprite;
			}
			Texture2D texture2D = new Texture2D(32, 32, TextureFormat.RGBA32, mipChain: false)
			{
				filterMode = FilterMode.Bilinear
			};
			Color32[] array = new Color32[1024];
			Color32 color = new Color32(0, 0, 0, 0);
			Color32 color2 = new Color32(240, 240, 240, byte.MaxValue);
			Color32 color3 = new Color32(20, 20, 20, byte.MaxValue);
			for (int i = 0; i < 32; i++)
			{
				for (int j = 0; j < 32; j++)
				{
					float num = ((float)j + 0.5f - 16f) / 16f;
					float num2 = ((float)i + 0.5f - 16f) / 16f;
					Color32 color4 = color;
					bool num3 = num * num / 0.78f + (num2 - 0.12f) * (num2 - 0.12f) / 0.68f <= 1f;
					bool flag = Mathf.Abs(num) <= 0.4f && num2 <= -0.12f && num2 >= -0.78f;
					if (num3 || flag)
					{
						color4 = color2;
					}
					float num4 = (num + 0.3f) * (num + 0.3f) / 0.055f + (num2 - 0.16f) * (num2 - 0.16f) / 0.075f;
					float num5 = (num - 0.3f) * (num - 0.3f) / 0.055f + (num2 - 0.16f) * (num2 - 0.16f) / 0.075f;
					if (num4 <= 1f || num5 <= 1f)
					{
						color4 = color3;
					}
					if (num * num / 0.01f + (num2 + 0.06f) * (num2 + 0.06f) / 0.02f <= 1f)
					{
						color4 = color3;
					}
					if (num2 <= -0.12f && num2 >= -0.7f && Mathf.Abs(Mathf.Abs(num) - 0.14f) < 0.035f)
					{
						color4 = color3;
					}
					array[i * 32 + j] = color4;
				}
			}
			texture2D.SetPixels32(array);
			texture2D.Apply();
			_skullSprite = Sprite.Create(texture2D, new Rect(0f, 0f, 32f, 32f), new Vector2(0.5f, 0.5f));
			_skullSprite.name = "SkullIcon";
			return _skullSprite;
		}

		private static Color FeedColor(BiochemicalMatchBase.FeedKind kind)
		{
			return kind switch
			{
				BiochemicalMatchBase.FeedKind.Infect => new Color(1f, 0.45f, 0.45f), 
				BiochemicalMatchBase.FeedKind.Death => new Color(0.75f, 0.75f, 0.8f), 
				BiochemicalMatchBase.FeedKind.Kill => new Color(0.7f, 0.95f, 0.75f), 
				_ => new Color(1f, 0.9f, 0.6f), 
			};
		}

		private void BuildScoreboard()
		{
			RectTransform component = new GameObject("RoundScore", typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(base.transform, worldPositionStays: false);
			component.anchorMin = new Vector2(0.5f, 1f);
			component.anchorMax = new Vector2(0.5f, 1f);
			component.pivot = new Vector2(0.5f, 1f);
			component.anchoredPosition = new Vector2(0f, -12f);
			component.sizeDelta = new Vector2(340f, 64f);
			Image image = component.gameObject.AddComponent<Image>();
			image.color = new Color(0f, 0f, 0f, 0.6f);
			image.raycastTarget = false;
			(float, float)[] array = new(float, float)[3]
			{
				(0f, 0.33333334f),
				(0.33333334f, 2f / 3f),
				(2f / 3f, 1f)
			};
			TextAnchor[] array2 = new TextAnchor[3]
			{
				TextAnchor.MiddleLeft,
				TextAnchor.MiddleCenter,
				TextAnchor.MiddleRight
			};
			_sbHuman = BuildScoreCell(component, "Human", array[0].Item1, 0.42f, array[0].Item2, 1f, 20f, array2[0]);
			_sbRound = BuildScoreCell(component, "Round", array[1].Item1, 0.42f, array[1].Item2, 1f, 20f, array2[1]);
			_sbZombie = BuildScoreCell(component, "Zombie", array[2].Item1, 0.42f, array[2].Item2, 1f, 20f, array2[2]);
			_sbAlive = BuildScoreCell(component, "Alive", array[0].Item1, 0f, array[0].Item2, 0.42f, 15f, array2[0]);
			_sbTime = BuildScoreCell(component, "Time", array[1].Item1, 0f, array[1].Item2, 0.42f, 15f, array2[1]);
			_sbInfected = BuildScoreCell(component, "Infected", array[2].Item1, 0f, array[2].Item2, 0.42f, 15f, array2[2]);
		}

		private Text BuildScoreCell(RectTransform parent, string name, float xMin, float yMin, float xMax, float yMax, float fontSize, TextAnchor align)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			RectTransform component = obj.GetComponent<RectTransform>();
			component.anchorMin = new Vector2(xMin, yMin);
			component.anchorMax = new Vector2(xMax, yMax);
			component.offsetMin = new Vector2((xMin <= 0.01f) ? 14f : 4f, 0f);
			component.offsetMax = new Vector2((xMax >= 0.99f) ? (-14f) : (-4f), 0f);
			Text text = obj.AddComponent<Text>();
			text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			text.fontSize = Mathf.RoundToInt(fontSize);
			text.alignment = align;
			text.raycastTarget = false;
			text.text = "";
			return text;
		}

		private void UpdateScoreboard()
		{
			if (_sbHuman == null)
			{
				return;
			}
			if (_scoreMatch == null)
			{
				_scoreMatch = UnityEngine.Object.FindObjectOfType<BiochemicalMatchBase>();
			}
			if (_scoreMatch == null)
			{
				if (!_sbLastMissing)
				{
					_sbLastMissing = true;
					Text sbHuman = _sbHuman;
					Text sbRound = _sbRound;
					string text2 = (_sbZombie.text = "");
					string text5 = (sbHuman.text = (sbRound.text = text2));
					Text sbAlive = _sbAlive;
					Text sbTime = _sbTime;
					text2 = (_sbInfected.text = "");
					text5 = (sbAlive.text = (sbTime.text = text2));
				}
				return;
			}
			_sbLastMissing = false;
			int num = Mathf.CeilToInt(_scoreMatch.PhaseTimeRemaining);
			bool inWarmup = _scoreMatch.InWarmup;
			int num2 = Mathf.Min(_scoreMatch.currentRound, _scoreMatch.totalRounds);
			if (_scoreMatch.humanRoundWins != _sbLastHuman || num2 != _sbLastRound || _scoreMatch.zombieRoundWins != _sbLastZombie || _scoreMatch.AliveHumanCount != _sbLastAlive || num != _sbLastSec || _scoreMatch.AliveZombieCount != _sbLastInfected || inWarmup != _sbLastWarmup)
			{
				_sbLastHuman = _scoreMatch.humanRoundWins;
				_sbLastRound = num2;
				_sbLastZombie = _scoreMatch.zombieRoundWins;
				_sbLastAlive = _scoreMatch.AliveHumanCount;
				_sbLastSec = num;
				_sbLastInfected = _scoreMatch.AliveZombieCount;
				_sbLastWarmup = inWarmup;
				_sbHuman.text = $"<color=#6EC6FF>人类 {_scoreMatch.humanRoundWins}</color>";
				_sbRound.text = $"第<color=#FFD966>{num2}</color>回合";
				_sbZombie.text = $"<color=#FF6E6E>僵尸 {_scoreMatch.zombieRoundWins}</color>";
				_sbAlive.text = $"<color=#6EC6FF>存活 {_scoreMatch.AliveHumanCount}</color>";
				_sbTime.text = (inWarmup ? $"<color=#FFD966>感染 {num}s</color>" : $"<color=#FFD966>倒计时 {num / 60:0}:{num % 60:00}</color>");
				_sbInfected.text = $"<color=#FF6E6E>僵尸 {_scoreMatch.AliveZombieCount}</color>";
			}
		}

		private void BuildMinimap()
		{
			RectTransform component = new GameObject("Minimap", typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(base.transform, worldPositionStays: false);
			Vector2 vector2 = (component.pivot = new Vector2(0f, 1f));
			Vector2 vector5 = (component.anchorMin = (component.anchorMax = vector2));
			component.anchoredPosition = new Vector2(20f, -20f);
			component.sizeDelta = new Vector2(200f, 200f);
			Image image = component.gameObject.AddComponent<Image>();
			image.color = new Color(0f, 0f, 0f, 0.55f);
			image.raycastTarget = false;
			GameObject gameObject = new GameObject("View", typeof(RectTransform));
			gameObject.transform.SetParent(component, worldPositionStays: false);
			RectTransform component2 = gameObject.GetComponent<RectTransform>();
			component2.anchorMin = Vector2.zero;
			component2.anchorMax = Vector2.one;
			component2.offsetMin = new Vector2(3f, 3f);
			component2.offsetMax = new Vector2(-3f, -3f);
			_minimapImage = gameObject.AddComponent<RawImage>();
			_minimapImage.raycastTarget = false;
			_minimapImage.color = Color.white;
			GameObject gameObject2 = new GameObject("Arrow", typeof(RectTransform));
			gameObject2.transform.SetParent(component, worldPositionStays: false);
			_minimapArrow = gameObject2.GetComponent<RectTransform>();
			RectTransform minimapArrow = _minimapArrow;
			RectTransform minimapArrow2 = _minimapArrow;
			vector2 = (_minimapArrow.pivot = new Vector2(0.5f, 0.5f));
			vector5 = (minimapArrow.anchorMin = (minimapArrow2.anchorMax = vector2));
			_minimapArrow.sizeDelta = new Vector2(14f, 14f);
			_minimapArrow.anchoredPosition = Vector2.zero;
			Image image2 = gameObject2.AddComponent<Image>();
			image2.color = new Color(1f, 0.85f, 0.3f, 0.95f);
			image2.raycastTarget = false;
			image2.type = Image.Type.Filled;
			image2.fillMethod = Image.FillMethod.Vertical;
			image2.fillAmount = 0.5f;
			image2.fillOrigin = 1;
			BuildZombieDots(component);
		}

		private void BuildZombieDots(RectTransform root)
		{
			GameObject gameObject = new GameObject("ZombieDots", typeof(RectTransform));
			gameObject.transform.SetParent(root, worldPositionStays: false);
			RectTransform component = gameObject.GetComponent<RectTransform>();
			Vector2 vector2 = (component.pivot = new Vector2(0.5f, 0.5f));
			Vector2 vector5 = (component.anchorMin = (component.anchorMax = vector2));
			component.sizeDelta = Vector2.zero;
			Sprite sprite = MakeDotSprite();
			_zombieDots = new Image[16];
			for (int i = 0; i < 16; i++)
			{
				GameObject obj = new GameObject("Dot" + i, typeof(RectTransform));
				obj.transform.SetParent(gameObject.transform, worldPositionStays: false);
				Image image = obj.AddComponent<Image>();
				image.sprite = sprite;
				image.raycastTarget = false;
				image.enabled = false;
				_zombieDots[i] = image;
			}
		}

		private static Sprite MakeDotSprite()
		{
			if (_sharedDotSprite != null)
			{
				return _sharedDotSprite;
			}
			Texture2D texture2D = new Texture2D(32, 32, TextureFormat.RGBA32, mipChain: false);
			Color32[] array = new Color32[1024];
			float num = 16f;
			float num2 = 15f;
			for (int i = 0; i < 32; i++)
			{
				for (int j = 0; j < 32; j++)
				{
					float num3 = Mathf.Sqrt(((float)j - num) * ((float)j - num) + ((float)i - num) * ((float)i - num));
					byte a = (byte)((num3 <= num2 - 1f) ? byte.MaxValue : ((!(num3 >= num2 + 1f)) ? ((byte)(255f * (num2 + 1f - num3) / 2f)) : 0));
					array[i * 32 + j] = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, a);
				}
			}
			texture2D.SetPixels32(array);
			texture2D.Apply();
			texture2D.hideFlags = HideFlags.HideAndDontSave;
			_sharedDotSprite = Sprite.Create(texture2D, new Rect(0f, 0f, 32f, 32f), new Vector2(0.5f, 0.5f), 32f);
			return _sharedDotSprite;
		}

		private void UpdateZombieDots()
		{
			if (_zombieDots == null)
			{
				return;
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			bool num = _minimapMatch != null && instance != null && !instance.IsDead && _minimapImage != null && _minimapImage.gameObject.activeInHierarchy;
			IReadOnlyList<ZombieEnemy> readOnlyList = (num ? _minimapMatch.Zombies : null);
			Vector3 vector = (num ? instance.transform.position : Vector3.zero);
			for (int i = 0; i < _zombieDots.Length; i++)
			{
				Image image = _zombieDots[i];
				if (image == null)
				{
					continue;
				}
				if (readOnlyList == null || i >= readOnlyList.Count || readOnlyList[i] == null || readOnlyList[i].IsDead)
				{
					if (image.enabled)
					{
						image.enabled = false;
					}
					continue;
				}
				Vector3 vector2 = readOnlyList[i].transform.position - vector;
				float num2 = vector2.x / 50f * 194f;
				float num3 = vector2.z / 50f * 194f;
				if (Mathf.Abs(num2) > 92f || Mathf.Abs(num3) > 92f)
				{
					if (image.enabled)
					{
						image.enabled = false;
					}
					continue;
				}
				bool isMother = readOnlyList[i].IsMother;
				RectTransform rectTransform = image.rectTransform;
				float num4 = (isMother ? 13f : 9f);
				if (!image.enabled || Mathf.Abs(rectTransform.anchoredPosition.x - _dotLastPos[i].x) > 2f || Mathf.Abs(rectTransform.anchoredPosition.y - _dotLastPos[i].y) > 2f || num4 != _dotLastSize[i] || isMother != _dotLastMother[i])
				{
					rectTransform.anchoredPosition = new Vector2(num2, num3);
					rectTransform.sizeDelta = new Vector2(num4, num4);
					image.color = (isMother ? new Color(1f, 0.12f, 0.12f) : new Color(1f, 0.35f, 0.3f));
					image.enabled = true;
					_dotLastPos[i] = rectTransform.anchoredPosition;
					_dotLastSize[i] = num4;
					_dotLastMother[i] = isMother;
				}
			}
		}

		private void BuildCrosshair()
		{
			_crosshairHideRequested = false;
			_crosshairApplied = true;
			_crossRect = new GameObject("Crosshair", typeof(RectTransform)).GetComponent<RectTransform>();
			_crossRect.SetParent(base.transform, worldPositionStays: false);
			RectTransform crossRect = _crossRect;
			RectTransform crossRect2 = _crossRect;
			Vector2 vector2 = (_crossRect.pivot = new Vector2(0.5f, 0.5f));
			Vector2 vector5 = (crossRect.anchorMin = (crossRect2.anchorMax = vector2));
			_crossRect.sizeDelta = new Vector2(24f, 24f);
			_crossRect.localPosition = Vector3.zero;
			Color color = new Color(0f, 0f, 0f, 0.85f);
			Color color2 = new Color(1f, 1f, 1f, 0.95f);
			MakeBar(_crossRect, "H_Outline", new Vector2(24f, 6f), color);
			MakeBar(_crossRect, "V_Outline", new Vector2(6f, 24f), color);
			MakeBar(_crossRect, "H", new Vector2(24f, 2f), color2);
			MakeBar(_crossRect, "V", new Vector2(2f, 24f), color2);
			MakeBar(_crossRect, "Dot_Outline", new Vector2(8f, 8f), color);
			MakeBar(_crossRect, "Dot", new Vector2(3f, 3f), color2);
		}

		private static Image MakeBar(RectTransform parent, string name, Vector2 size, Color color)
		{
			RectTransform component = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(parent, worldPositionStays: false);
			Vector2 vector2 = (component.pivot = new Vector2(0.5f, 0.5f));
			Vector2 vector5 = (component.anchorMin = (component.anchorMax = vector2));
			component.sizeDelta = size;
			component.localPosition = Vector3.zero;
			Image image = component.gameObject.AddComponent<Image>();
			image.color = color;
			image.raycastTarget = false;
			return image;
		}

		private void BuildHpBar()
		{
			RectTransform component = new GameObject("HpBlock", typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(base.transform, worldPositionStays: false);
			Vector2 vector2 = (component.pivot = new Vector2(0f, 0f));
			Vector2 vector5 = (component.anchorMin = (component.anchorMax = vector2));
			component.anchoredPosition = new Vector2(28f, 20f);
			component.sizeDelta = new Vector2(180f, 44f);
			_hpText = CreateText(component, "HpText", "100", 34, TextAnchor.LowerLeft, Vector2.zero);
			_hpText.fontStyle = FontStyle.Bold;
			RectTransform rectTransform = _hpText.rectTransform;
			vector2 = (rectTransform.pivot = new Vector2(0f, 0f));
			vector5 = (rectTransform.anchorMin = (rectTransform.anchorMax = vector2));
			rectTransform.anchoredPosition = Vector2.zero;
			rectTransform.sizeDelta = new Vector2(180f, 44f);
			AddTextOutline(_hpText);
		}

		private void BuildAmmoBlock()
		{
			RectTransform component = new GameObject("AmmoBlock", typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(base.transform, worldPositionStays: false);
			Vector2 vector2 = (component.pivot = new Vector2(1f, 0f));
			Vector2 vector5 = (component.anchorMin = (component.anchorMax = vector2));
			component.anchoredPosition = new Vector2(-28f, 20f);
			component.sizeDelta = new Vector2(240f, 118f);
			_weaponText = CreateText(component, "WeaponText", "AK47", 16, TextAnchor.UpperRight, new Vector2(0f, 64f));
			_ammoText = CreateText(component, "AmmoText", "35/140", 30, TextAnchor.UpperRight, new Vector2(0f, 28f));
			_ammoText.fontStyle = FontStyle.Bold;
			_boostText = CreateText(component, "BoostText", "英雄武器强化中！", 18, TextAnchor.UpperRight, new Vector2(0f, 0f));
			_boostText.color = new Color(1f, 0.85f, 0.15f);
			_boostText.gameObject.SetActive(value: false);
			SetupRightText(_boostText, 0f, 22f);
			SetupRightText(_weaponText, 48f, 22f);
			SetupRightText(_ammoText, 70f, 44f);
		}

		private static void SetupRightText(Text t, float topOffset, float height)
		{
			RectTransform rectTransform = t.rectTransform;
			rectTransform.anchorMin = new Vector2(0f, 1f);
			rectTransform.anchorMax = new Vector2(1f, 1f);
			rectTransform.pivot = new Vector2(1f, 1f);
			rectTransform.anchoredPosition = new Vector2(0f, 0f - topOffset);
			rectTransform.sizeDelta = new Vector2(0f, height);
			t.horizontalOverflow = HorizontalWrapMode.Overflow;
			t.verticalOverflow = VerticalWrapMode.Overflow;
			AddTextOutline(t);
		}

		private static void AddTextOutline(Text t)
		{
			if (!(t == null) && !(t.GetComponent<Outline>() != null))
			{
				Outline outline = t.gameObject.AddComponent<Outline>();
				outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
				outline.effectDistance = new Vector2(1.6f, -1.6f);
			}
		}

		private static Text CreateText(RectTransform parent, string name, string content, int fontSize, TextAnchor anchor, Vector2 localPos)
		{
			RectTransform component = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(parent, worldPositionStays: false);
			component.localPosition = localPos;
			Text text = component.gameObject.AddComponent<Text>();
			text.text = content;
			text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			text.fontSize = fontSize;
			text.alignment = anchor;
			text.color = Color.white;
			text.raycastTarget = false;
			return text;
		}

		private void BuildBioZBlock()
		{
			_xpText = CreateText((RectTransform)base.transform, "XpText", "技能点 0 / LV.1", 20, TextAnchor.MiddleCenter, Vector2.zero);
			RectTransform rectTransform = _xpText.rectTransform;
			Vector2 vector3 = (rectTransform.anchorMin = (rectTransform.anchorMax = new Vector2(0.5f, 0f)));
			rectTransform.pivot = new Vector2(0.5f, 0f);
			rectTransform.anchoredPosition = new Vector2(0f, 26f);
			rectTransform.sizeDelta = new Vector2(760f, 30f);
			_xpText.color = new Color(0.55f, 0.88f, 1f, 0.95f);
			AddTextOutline(_xpText);
			RectTransform component = new GameObject("LevelProgressBlock", typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent((RectTransform)base.transform, worldPositionStays: false);
			Vector2 vector5 = (component.pivot = new Vector2(0.5f, 0f));
			vector3 = (component.anchorMin = (component.anchorMax = vector5));
			component.anchoredPosition = new Vector2(0f, 8f);
			component.sizeDelta = new Vector2(300f, 20f);
			Image image = component.gameObject.AddComponent<Image>();
			image.color = new Color(0.32f, 0.32f, 0.32f, 0.9f);
			image.raycastTarget = false;
			_levelProgressFill = MakeBar(component, "LevelProgressFill", new Vector2(292f, 16f), new Color(0.35f, 0.9f, 0.75f, 0.95f));
			_levelProgressFill.sprite = UiWhiteSprite;
			RectTransform rectTransform2 = _levelProgressFill.rectTransform;
			rectTransform2.anchorMin = Vector2.zero;
			rectTransform2.anchorMax = Vector2.one;
			rectTransform2.pivot = new Vector2(0.5f, 0.5f);
			rectTransform2.offsetMin = new Vector2(4f, 2f);
			rectTransform2.offsetMax = new Vector2(-4f, -2f);
			_levelProgressFill.type = Image.Type.Filled;
			_levelProgressFill.fillMethod = Image.FillMethod.Horizontal;
			_levelProgressFill.fillOrigin = 0;
			_levelProgressFill.fillAmount = 0f;
			_levelProgressText = CreateText(component, "LevelProgressText", "0%", 14, TextAnchor.MiddleCenter, Vector2.zero);
			_levelProgressText.verticalOverflow = VerticalWrapMode.Overflow;
			RectTransform rectTransform3 = _levelProgressText.rectTransform;
			rectTransform3.anchorMin = Vector2.zero;
			rectTransform3.anchorMax = Vector2.one;
			rectTransform3.offsetMin = Vector2.zero;
			rectTransform3.offsetMax = Vector2.zero;
			_levelProgressText.color = Color.white;
			_levelProgressText.fontStyle = FontStyle.Bold;
			AddTextOutline(_levelProgressText);
			_crateHintText = CreateText((RectTransform)base.transform, "CrateHint", "按 [E] 拾取补给箱", 20, TextAnchor.MiddleCenter, Vector2.zero);
			RectTransform rectTransform4 = _crateHintText.rectTransform;
			vector3 = (rectTransform4.anchorMin = (rectTransform4.anchorMax = new Vector2(0.5f, 0f)));
			rectTransform4.pivot = new Vector2(0.5f, 0f);
			rectTransform4.anchoredPosition = new Vector2(0f, 62f);
			rectTransform4.sizeDelta = new Vector2(520f, 30f);
			_crateHintText.color = new Color(1f, 0.9f, 0.35f, 1f);
			_crateHintText.fontStyle = FontStyle.Bold;
			AddTextOutline(_crateHintText);
			_crateHintText.gameObject.SetActive(value: false);
			_crateHintShown = false;
			_dropHintText = CreateText((RectTransform)base.transform, "DropWeaponHint", "", 20, TextAnchor.MiddleCenter, Vector2.zero);
			RectTransform rectTransform5 = _dropHintText.rectTransform;
			vector3 = (rectTransform5.anchorMin = (rectTransform5.anchorMax = new Vector2(0.5f, 0f)));
			rectTransform5.pivot = new Vector2(0.5f, 0f);
			rectTransform5.anchoredPosition = new Vector2(0f, 92f);
			rectTransform5.sizeDelta = new Vector2(560f, 30f);
			_dropHintText.color = new Color(0.75f, 0.95f, 1f, 1f);
			_dropHintText.fontStyle = FontStyle.Bold;
			AddTextOutline(_dropHintText);
			_dropHintText.gameObject.SetActive(value: false);
			_dropHintShown = false;
			_dropHintLast = "";
			_activeSkillsText = CreateText((RectTransform)base.transform, "ActiveSkills", "", 14, TextAnchor.LowerRight, Vector2.zero);
			RectTransform rectTransform6 = _activeSkillsText.rectTransform;
			vector5 = (rectTransform6.pivot = new Vector2(1f, 0f));
			vector3 = (rectTransform6.anchorMin = (rectTransform6.anchorMax = vector5));
			rectTransform6.anchoredPosition = new Vector2(-24f, 150f);
			rectTransform6.sizeDelta = new Vector2(360f, 640f);
			_activeSkillsText.horizontalOverflow = HorizontalWrapMode.Overflow;
			_activeSkillsText.verticalOverflow = VerticalWrapMode.Overflow;
			_activeSkillsText.color = new Color(0.88f, 0.93f, 1f, 0.9f);
			AddTextOutline(_activeSkillsText);
			_activeSkillsText.gameObject.SetActive(value: false);
			_moraleText = CreateText((RectTransform)base.transform, "Morale", "士气 100%", 18, TextAnchor.MiddleCenter, Vector2.zero);
			RectTransform rectTransform7 = _moraleText.rectTransform;
			vector3 = (rectTransform7.anchorMin = (rectTransform7.anchorMax = new Vector2(0.5f, 1f)));
			rectTransform7.pivot = new Vector2(0.5f, 1f);
			rectTransform7.anchoredPosition = new Vector2(0f, -84f);
			rectTransform7.sizeDelta = new Vector2(520f, 24f);
			_moraleText.horizontalOverflow = HorizontalWrapMode.Overflow;
			_moraleText.color = new Color(1f, 0.85f, 0.35f, 1f);
			_moraleText.fontStyle = FontStyle.Bold;
			AddTextOutline(_moraleText);
			_heroBanner = CreateText((RectTransform)base.transform, "HeroBanner", "⚡ 英雄决战 —— 僵尸陷入狂暴！⚡", 30, TextAnchor.MiddleCenter, Vector2.zero);
			RectTransform rectTransform8 = _heroBanner.rectTransform;
			vector3 = (rectTransform8.anchorMin = (rectTransform8.anchorMax = new Vector2(0.5f, 1f)));
			rectTransform8.pivot = new Vector2(0.5f, 1f);
			rectTransform8.anchoredPosition = new Vector2(0f, -92f);
			rectTransform8.sizeDelta = new Vector2(600f, 40f);
			_heroBanner.color = new Color(1f, 0.75f, 0.2f);
			_heroBanner.gameObject.SetActive(value: false);
			AddTextOutline(_heroBanner);
			_combatBanner = CreateText((RectTransform)base.transform, "CombatFeedbackBanner", "", 42, TextAnchor.MiddleCenter, Vector2.zero);
			RectTransform rectTransform9 = _combatBanner.rectTransform;
			vector3 = (rectTransform9.anchorMin = (rectTransform9.anchorMax = new Vector2(0.5f, 0.5f)));
			rectTransform9.pivot = new Vector2(0.5f, 0.5f);
			rectTransform9.anchoredPosition = new Vector2(0f, 110f);
			rectTransform9.sizeDelta = new Vector2(900f, 64f);
			_combatBanner.fontStyle = FontStyle.Bold;
			_combatBanner.gameObject.SetActive(value: false);
			AddTextOutline(_combatBanner);
			_levelUpBanner = CreateText((RectTransform)base.transform, "LevelUpBanner", "", 46, TextAnchor.MiddleCenter, Vector2.zero);
			RectTransform rectTransform10 = _levelUpBanner.rectTransform;
			vector5 = (rectTransform10.pivot = new Vector2(0.5f, 0.5f));
			vector3 = (rectTransform10.anchorMin = (rectTransform10.anchorMax = vector5));
			rectTransform10.anchoredPosition = new Vector2(0f, 195f);
			rectTransform10.sizeDelta = new Vector2(1100f, 72f);
			_levelUpBanner.color = LevelUpGold;
			_levelUpBanner.fontStyle = FontStyle.Bold;
			_levelUpBanner.gameObject.SetActive(value: false);
			AddTextOutline(_levelUpBanner);
			_spectateText = CreateText((RectTransform)base.transform, "SpectateBanner", "\ud83d\udc41 观战中 —— 同阵营视角", 24, TextAnchor.MiddleCenter, Vector2.zero);
			RectTransform rectTransform11 = _spectateText.rectTransform;
			vector3 = (rectTransform11.anchorMin = (rectTransform11.anchorMax = new Vector2(0.5f, 1f)));
			rectTransform11.pivot = new Vector2(0.5f, 1f);
			rectTransform11.anchoredPosition = new Vector2(0f, -136f);
			rectTransform11.sizeDelta = new Vector2(700f, 36f);
			_spectateText.color = new Color(0.6f, 0.85f, 1f, 0.95f);
			_spectateText.gameObject.SetActive(value: false);
			AddTextOutline(_spectateText);
			BuildZombieGSkillBlock();
			BuildZombieEvolveBlock();
		}

		private void BuildZombieGSkillBlock()
		{
			_zgRoot = new GameObject("ZombieSkillG", typeof(RectTransform)).GetComponent<RectTransform>();
			_zgRoot.SetParent(base.transform, worldPositionStays: false);
			Vector2 vector3 = (_zgRoot.anchorMin = (_zgRoot.anchorMax = new Vector2(0.5f, 0f)));
			_zgRoot.pivot = new Vector2(0.5f, 0f);
			_zgRoot.anchoredPosition = new Vector2(0f, 84f);
			_zgRoot.sizeDelta = new Vector2(56f, 56f);
			RectTransform component = new GameObject("Icon", typeof(RectTransform)).GetComponent<RectTransform>();
			component.SetParent(_zgRoot, worldPositionStays: false);
			Vector2 vector5 = (component.pivot = new Vector2(0.5f, 0.5f));
			vector3 = (component.anchorMin = (component.anchorMax = vector5));
			component.anchoredPosition = Vector2.zero;
			component.sizeDelta = new Vector2(52f, 52f);
			_zgIconBg = component.gameObject.AddComponent<Image>();
			_zgIconBg.raycastTarget = false;
			_zgIconBg.color = new Color(0.3f, 0.88f, 0.42f, 0.92f);
			Outline outline = component.gameObject.AddComponent<Outline>();
			outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
			outline.effectDistance = new Vector2(2f, -2f);
			_zgIconText = CreateText(component, "IconText", "»", 32, TextAnchor.MiddleCenter, Vector2.zero);
			RectTransform rectTransform = _zgIconText.rectTransform;
			rectTransform.anchorMin = Vector2.zero;
			rectTransform.anchorMax = Vector2.one;
			rectTransform.offsetMin = Vector2.zero;
			rectTransform.offsetMax = Vector2.zero;
			_zgIconText.color = new Color(0.08f, 0.08f, 0.08f, 1f);
			_zgIconText.fontStyle = FontStyle.Bold;
			RectTransform component2 = new GameObject("CooldownProgress", typeof(RectTransform)).GetComponent<RectTransform>();
			component2.SetParent(component, worldPositionStays: false);
			component2.anchorMin = Vector2.zero;
			component2.anchorMax = new Vector2(1f, 0f);
			component2.pivot = new Vector2(0.5f, 0f);
			component2.offsetMin = new Vector2(3f, 3f);
			component2.offsetMax = new Vector2(-3f, 9f);
			Image image = component2.gameObject.AddComponent<Image>();
			image.raycastTarget = false;
			image.color = new Color(0.08f, 0.08f, 0.1f, 0.7f);
			_zgCooldownFill = MakeBar(component2, "CooldownFill", new Vector2(46f, 6f), new Color(0.55f, 0.9f, 0.6f, 0.95f));
			_zgCooldownFill.sprite = UiWhiteSprite;
			RectTransform rectTransform2 = _zgCooldownFill.rectTransform;
			rectTransform2.anchorMin = Vector2.zero;
			rectTransform2.anchorMax = Vector2.one;
			rectTransform2.pivot = new Vector2(0.5f, 0.5f);
			rectTransform2.offsetMin = Vector2.zero;
			rectTransform2.offsetMax = Vector2.zero;
			_zgCooldownFill.type = Image.Type.Filled;
			_zgCooldownFill.fillMethod = Image.FillMethod.Horizontal;
			_zgCooldownFill.fillOrigin = 0;
			_zgCooldownFill.fillAmount = 0f;
			_zgCooldownRoot = component2.gameObject;
			_zgCooldownRoot.SetActive(value: false);
			_zgShown = false;
			_zgLastCache = null;
			_zgRoot.gameObject.SetActive(value: false);
		}

		private void BuildZombieEvolveBlock()
		{
			_evolveRoot = new GameObject("ZombieEvolve", typeof(RectTransform)).GetComponent<RectTransform>();
			_evolveRoot.SetParent(base.transform, worldPositionStays: false);
			Vector2 vector3 = (_evolveRoot.anchorMin = (_evolveRoot.anchorMax = new Vector2(0.5f, 0f)));
			_evolveRoot.pivot = new Vector2(0.5f, 0.5f);
			_evolveRoot.anchoredPosition = new Vector2(0f, 64f);
			_evolveRoot.sizeDelta = new Vector2(440f, 28f);
			_evolveChain = CreateText(_evolveRoot, "EvolveChain", "普通  →  进化  →  母体", 17, TextAnchor.MiddleCenter, Vector2.zero);
			RectTransform rectTransform = _evolveChain.rectTransform;
			rectTransform.anchorMin = Vector2.zero;
			rectTransform.anchorMax = Vector2.one;
			rectTransform.offsetMin = Vector2.zero;
			rectTransform.offsetMax = Vector2.zero;
			_evolveChain.color = Color.white;
			_evolveChain.fontStyle = FontStyle.Bold;
			AddTextOutline(_evolveChain);
			_evolveLastCache = null;
			_evolveRoot.gameObject.SetActive(value: false);
		}

		private void UpdateZombieEvolveHud()
		{
			if (_evolveRoot == null)
			{
				return;
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			ZombieEnemy zombieEnemy = ((instance != null && !instance.IsDead && instance.IsZombieForm) ? instance.ZombieProxy : null);
			bool flag = zombieEnemy != null;
			if (flag != _evolveRoot.gameObject.activeSelf)
			{
				_evolveRoot.gameObject.SetActive(flag);
			}
			if (!flag)
			{
				_evolveLastCache = null;
				return;
			}
			int num = ((_scoreMatch != null) ? _scoreMatch.ZombieEvolveKills : 3);
			if (num < 1)
			{
				num = 1;
			}
			ZombieForm form = zombieEnemy.Form;
			int num2 = Mathf.Clamp(zombieEnemy.MercKills, 0, num - 1);
			string text = ((form == ZombieForm.Normal) ? $"<color=#FF6B5B><b>普通[{num2}/{num}]</b></color>" : "<color=#FF6B5B>普通</color>");
			string text2 = form switch
			{
				ZombieForm.Mother => "<color=#D07BFF>进化</color>", 
				ZombieForm.Evolved => $"<color=#D07BFF><b>进化[{num2}/{num}]</b></color>", 
				_ => "<color=#999999>进化</color>", 
			};
			string text3 = ((form == ZombieForm.Mother) ? "<color=#FFD24D><b>母体</b></color>" : "<color=#999999>母体</color>");
			string text4 = form.ToString() + "|" + num2 + "|" + num;
			if (!(text4 == _evolveLastCache))
			{
				_evolveLastCache = text4;
				_evolveChain.text = text + "  →  " + text2 + "  →  " + text3;
			}
		}

		private void UpdateBioZHud()
		{
			FpsPlayerController instance = FpsPlayerController.Instance;
			BioZProgression bioZProgression = ((instance != null) ? instance.ActiveProgression : null);
			if (_scoreMatch == null)
			{
				_scoreMatch = UnityEngine.Object.FindObjectOfType<BiochemicalMatchBase>();
			}
			if (bioZProgression != null)
			{
				int skillPoints = bioZProgression.SkillPoints;
				int level = bioZProgression.Level;
				if (skillPoints != _bzLastPoints || level != _bzLastLevel)
				{
					_bzLastPoints = skillPoints;
					_bzLastLevel = level;
					_xpText.text = $"技能点 {skillPoints} / LV.{level}";
				}
				int num = ((!bioZProgression.SkillsEnabled) ? 100 : Mathf.Clamp(Mathf.RoundToInt(bioZProgression.XpIntoLevel / bioZProgression.XpToNext * 100f), 0, 100));
				if (num != _bzLastLevelPct)
				{
					_bzLastLevelPct = num;
					_levelProgressFill.fillAmount = (float)num / 100f;
					_levelProgressText.text = $"{num}%";
				}
			}
			else if (_bzLastPoints != -1)
			{
				_bzLastPoints = -1;
				_bzLastLevel = -1;
				_bzLastLevelPct = -1;
				_xpText.text = "技能点 0 / LV.1";
				_levelProgressFill.fillAmount = 0f;
				_levelProgressText.text = "0%";
			}
			int num2 = ((_scoreMatch != null) ? Mathf.RoundToInt(_scoreMatch.MoraleBonusMul * 100f) : 100);
			if (num2 != _bzLastMoralePct)
			{
				_bzLastMoralePct = num2;
				_moraleText.text = $"士气 {num2}% · 伤害 ×{(float)num2 / 100f:0.00}";
				_moraleText.color = ((num2 >= 110) ? new Color(1f, 0.55f, 0.2f, 1f) : new Color(1f, 0.85f, 0.35f, 1f));
			}
			bool flag = _scoreMatch != null && _scoreMatch.IsHeroPhase;
			if (flag != _bzLastHero)
			{
				_bzLastHero = flag;
				_heroBanner.gameObject.SetActive(flag);
			}
			bool flag2 = _scoreMatch != null && _scoreMatch.IsSpectating;
			if (flag2 != _bzLastSpectate)
			{
				_bzLastSpectate = flag2;
				_spectateText.gameObject.SetActive(flag2);
				_bzLastSpectateWho = "\u0001";
			}
			if (flag2)
			{
				string spectateTargetName = _scoreMatch.SpectateTargetName;
				if (spectateTargetName != _bzLastSpectateWho)
				{
					_bzLastSpectateWho = spectateTargetName;
					_spectateText.text = ((spectateTargetName != null) ? ("\ud83d\udc41 观战中 —— " + spectateTargetName) : "\ud83d\udc41 观战中");
				}
			}
			else
			{
				_bzLastSpectateWho = null;
			}
			UpdateZombieGSkillHud();
			UpdateZombieEvolveHud();
		}

		private void UpdateZombieGSkillHud()
		{
			if (_zgRoot == null)
			{
				return;
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			ZombieEnemy zombieEnemy = ((instance != null && !instance.IsDead && instance.IsZombieForm) ? instance.ZombieProxy : null);
			bool flag = zombieEnemy != null && zombieEnemy.HasSkillG;
			if (flag != _zgShown)
			{
				_zgShown = flag;
				_zgRoot.gameObject.SetActive(flag);
			}
			if (!flag)
			{
				return;
			}
			float skillGCooldownRemaining = zombieEnemy.SkillGCooldownRemaining;
			bool skillGActive = zombieEnemy.SkillGActive;
			float skillGBuffRemaining = zombieEnemy.SkillGBuffRemaining;
			bool flag2 = !skillGActive && skillGCooldownRemaining > 0f;
			int num = 0;
			string text;
			Color color;
			Color color2;
			if (skillGActive)
			{
				text = Mathf.CeilToInt(skillGBuffRemaining).ToString();
				color = new Color(0.22f, 0.95f, 0.48f, 0.95f);
				color2 = new Color(0.06f, 0.16f, 0.08f, 1f);
			}
			else if (flag2)
			{
				text = Mathf.CeilToInt(skillGCooldownRemaining).ToString();
				color = new Color(0.32f, 0.32f, 0.36f, 0.9f);
				color2 = Color.white;
				float skillGCooldownTotal = zombieEnemy.SkillGCooldownTotal;
				num = ((skillGCooldownTotal > 0f) ? Mathf.Clamp(Mathf.RoundToInt((1f - skillGCooldownRemaining / skillGCooldownTotal) * 100f), 0, 100) : 0);
			}
			else
			{
				text = zombieEnemy.SkillGIcon;
				color = new Color(0.3f, 0.88f, 0.42f, 0.92f);
				color2 = new Color(0.08f, 0.08f, 0.08f, 1f);
			}
			string text2 = text + "|" + num + "|" + skillGActive;
			if (text2 == _zgLastCache)
			{
				return;
			}
			_zgLastCache = text2;
			_zgIconText.text = text;
			_zgIconText.fontSize = (flag2 ? 22 : ((text == "»") ? 32 : 24));
			_zgIconText.color = color2;
			_zgIconBg.color = color;
			if (_zgCooldownRoot != null)
			{
				_zgCooldownRoot.SetActive(flag2);
				if (flag2)
				{
					_zgCooldownFill.fillAmount = (float)num / 100f;
				}
			}
		}

		private void UpdateActiveSkillsList()
		{
			if (_activeSkillsText == null)
			{
				return;
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance == null || instance.IsDead)
			{
				HideActiveSkills();
				return;
			}
			BioZProgression activeProgression = instance.ActiveProgression;
			if (activeProgression == null || activeProgression.Skills.Count == 0)
			{
				HideActiveSkills();
			}
			else
			{
				if (instance == _activeSkillsPlayer && activeProgression == _activeSkillsProg && activeProgression.Skills.Count == _activeSkillsCount && activeProgression.Faction == _activeSkillsFaction)
				{
					return;
				}
				_activeSkillsPlayer = instance;
				_activeSkillsProg = activeProgression;
				_activeSkillsCount = activeProgression.Skills.Count;
				_activeSkillsFaction = activeProgression.Faction;
				string text = "";
				int num = 0;
				for (int i = 0; i < activeProgression.Skills.Count; i++)
				{
					MutationSkillInstance mutationSkillInstance = activeProgression.Skills[i];
					if (mutationSkillInstance != null && activeProgression.IsSkillEffectiveForHost(mutationSkillInstance.Def))
					{
						text = text + ((num == 0) ? "" : "\n") + mutationSkillInstance.Def.name;
						num++;
					}
				}
				if (num == 0)
				{
					HideActiveSkills();
					return;
				}
				_activeSkillsText.text = text;
				if (!_activeSkillsText.gameObject.activeSelf)
				{
					_activeSkillsText.gameObject.SetActive(value: true);
				}
			}
		}

		private void HideActiveSkills()
		{
			if (_activeSkillsText != null && _activeSkillsText.gameObject.activeSelf)
			{
				_activeSkillsText.gameObject.SetActive(value: false);
			}
			_activeSkillsPlayer = null;
			_activeSkillsProg = null;
			_activeSkillsCount = -1;
		}

		private void BuildCrateTracker()
		{
			for (int i = 0; i < 16; i++)
			{
				RectTransform component = new GameObject($"CrateTracker_{i}", typeof(RectTransform)).GetComponent<RectTransform>();
				component.SetParent(base.transform, worldPositionStays: false);
				Vector2 vector2 = (component.pivot = new Vector2(0.5f, 0.5f));
				Vector2 vector5 = (component.anchorMin = (component.anchorMax = vector2));
				component.sizeDelta = new Vector2(140f, 60f);
				component.anchoredPosition = Vector2.zero;
				Image image = new GameObject("Arrow", typeof(RectTransform)).AddComponent<Image>();
				image.sprite = GetCrateArrowSprite();
				image.color = new Color(1f, 0.85f, 0.25f, 0.95f);
				image.raycastTarget = false;
				RectTransform rectTransform = image.rectTransform;
				rectTransform.SetParent(component, worldPositionStays: false);
				vector2 = (rectTransform.pivot = new Vector2(0.5f, 0.5f));
				vector5 = (rectTransform.anchorMin = (rectTransform.anchorMax = vector2));
				rectTransform.sizeDelta = new Vector2(26f, 26f);
				rectTransform.anchoredPosition = Vector2.zero;
				Text text = CreateText(component, "Dist", "", 18, TextAnchor.MiddleCenter, Vector2.zero);
				RectTransform rectTransform2 = text.rectTransform;
				vector2 = (rectTransform2.pivot = new Vector2(0.5f, 0.5f));
				vector5 = (rectTransform2.anchorMin = (rectTransform2.anchorMax = vector2));
				rectTransform2.anchoredPosition = new Vector2(0f, -26f);
				rectTransform2.sizeDelta = new Vector2(240f, 24f);
				text.color = new Color(1f, 0.9f, 0.45f, 1f);
				text.fontStyle = FontStyle.Bold;
				text.horizontalOverflow = HorizontalWrapMode.Overflow;
				AddTextOutline(text);
				component.gameObject.SetActive(value: false);
				_crateTrackers.Add(new CrateTrackerItem
				{
					root = component,
					arrow = image,
					text = text,
					visible = false,
					lastText = null
				});
			}
		}

		private void UpdateCrateTracker()
		{
			if (_crateTrackers.Count == 0)
			{
				return;
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance == null || instance.IsDead || instance.IsZombieForm)
			{
				HideAllCrateTrackers();
				return;
			}
			if (_scoreMatch == null)
			{
				_scoreMatch = UnityEngine.Object.FindObjectOfType<BiochemicalMatchBase>();
			}
			if (_scoreMatch == null || _scoreMatch.IsEnded)
			{
				HideAllCrateTrackers();
				return;
			}
			_scoreMatch.GetSupplyCratePositions(_cratePositions);
			if (_cratePositions.Count == 0)
			{
				HideAllCrateTrackers();
				return;
			}
			Camera camera = _crateTrackerCam;
			if (camera == null)
			{
				camera = (_crateTrackerCam = Camera.main);
			}
			if (camera == null)
			{
				HideAllCrateTrackers();
				return;
			}
			RectTransform rectTransform = (RectTransform)base.transform;
			Vector2 vector = rectTransform.rect.size * 0.5f;
			Vector2 vector2 = new Vector2(Mathf.Max(1f, vector.x - 80f), Mathf.Max(1f, vector.y - 80f));
			Vector3 position = instance.transform.position;
			int num = 0;
			for (int i = 0; i < _cratePositions.Count; i++)
			{
				if (num >= _crateTrackers.Count)
				{
					break;
				}
				Vector3 position2 = _cratePositions[i] + Vector3.up * 0.6f;
				bool flag = camera.WorldToViewportPoint(position2).z <= 0f;
				Vector3 vector3 = camera.transform.InverseTransformPoint(position2);
				Vector2 vector4 = new Vector2(vector3.x, vector3.y);
				if (vector4.sqrMagnitude < 0.0001f)
				{
					vector4 = Vector2.down;
				}
				vector4.Normalize();
				Vector2 screenPoint = (flag ? (new Vector2(Screen.width, Screen.height) * 0.5f + vector4 * Mathf.Max(Screen.width, Screen.height)) : ((Vector2)camera.WorldToScreenPoint(position2)));
				if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, null, out var localPoint))
				{
					continue;
				}
				Vector2 vector5;
				Vector2 vector6;
				if (!flag && Mathf.Abs(localPoint.x) <= vector2.x && Mathf.Abs(localPoint.y) <= vector2.y)
				{
					vector5 = new Vector2(Mathf.Clamp(localPoint.x, 0f - vector2.x, vector2.x), Mathf.Clamp(localPoint.y + 52f, 0f - vector2.y, vector2.y));
					vector6 = Vector2.down;
				}
				else
				{
					vector5 = new Vector2(Mathf.Clamp(localPoint.x, 0f - vector2.x, vector2.x), Mathf.Clamp(localPoint.y, 0f - vector2.y, vector2.y));
					vector6 = localPoint - vector5;
					if (vector6.sqrMagnitude < 0.0001f)
					{
						vector6 = vector4;
					}
					vector6.Normalize();
				}
				CrateTrackerItem crateTrackerItem = _crateTrackers[num];
				crateTrackerItem.root.anchoredPosition = vector5;
				crateTrackerItem.text.rectTransform.anchoredPosition = new Vector2(0f, (vector5.y < 0f) ? 26f : (-26f));
				float z = Mathf.Atan2(vector6.y, vector6.x) * 57.29578f - 90f;
				crateTrackerItem.arrow.rectTransform.localEulerAngles = new Vector3(0f, 0f, z);
				float f = Vector2.Distance(new Vector2(position.x, position.z), new Vector2(_cratePositions[i].x, _cratePositions[i].z));
				string text = $"箱 {Mathf.RoundToInt(f)}m";
				if (crateTrackerItem.lastText != text)
				{
					crateTrackerItem.lastText = text;
					crateTrackerItem.text.text = text;
				}
				if (!crateTrackerItem.visible)
				{
					crateTrackerItem.visible = true;
					crateTrackerItem.root.gameObject.SetActive(value: true);
				}
				num++;
			}
			for (int j = num; j < _crateTrackers.Count; j++)
			{
				HideCrateTracker(_crateTrackers[j]);
			}
		}

		private void HideAllCrateTrackers()
		{
			for (int i = 0; i < _crateTrackers.Count; i++)
			{
				HideCrateTracker(_crateTrackers[i]);
			}
		}

		private static void HideCrateTracker(CrateTrackerItem item)
		{
			if (item != null && item.visible)
			{
				item.visible = false;
				item.root.gameObject.SetActive(value: false);
			}
		}

		private static Sprite GetCrateArrowSprite()
		{
			if (_crateArrowSprite != null)
			{
				return _crateArrowSprite;
			}
			Texture2D texture2D = new Texture2D(32, 32, TextureFormat.RGBA32, mipChain: false)
			{
				filterMode = FilterMode.Bilinear
			};
			Color32[] array = new Color32[1024];
			Color32 color = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);
			for (int i = 0; i < 32; i++)
			{
				for (int j = 0; j < 32; j++)
				{
					float f = ((float)j + 0.5f - 16f) / 16f;
					float num = ((float)i + 0.5f - 16f) / 16f;
					if (!(num < -0.55f) && !(num > 0.82f))
					{
						float t = Mathf.InverseLerp(-0.55f, 0.82f, num);
						float num2 = Mathf.Lerp(0.72f, 0.05f, t);
						if (Mathf.Abs(f) <= num2)
						{
							array[i * 32 + j] = color;
						}
					}
				}
			}
			texture2D.SetPixels32(array);
			texture2D.Apply();
			_crateArrowSprite = Sprite.Create(texture2D, new Rect(0f, 0f, 32f, 32f), new Vector2(0.5f, 0.5f));
			_crateArrowSprite.name = "CrateArrowIcon";
			return _crateArrowSprite;
		}
	}
}
