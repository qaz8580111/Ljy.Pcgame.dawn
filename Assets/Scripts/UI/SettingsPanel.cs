using System;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Settings;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dawn.UI
{
	public class SettingsPanel : UIPanel
	{
		private class CycleState
		{
			public string[] options;

			public int index;
		}

		private static readonly Color MaskColor = new Color(0.02f, 0.02f, 0.04f, 0.92f);

		private static readonly Color CardColor = new Color(0.09f, 0.09f, 0.12f, 0.99f);

		private static readonly Color RowColor = new Color(1f, 1f, 1f, 0.03f);

		private static readonly Color DividerColor = new Color(1f, 1f, 1f, 0.06f);

		private static readonly Color BtnColor = new Color(0.15f, 0.15f, 0.18f, 0.95f);

		private static readonly Color ThemeColor = new Color(0.3f, 0.6f, 1f, 1f);

		private static readonly Color ThemeDimColor = new Color(0.3f, 0.6f, 1f, 0.16f);

		private static readonly Color TextMain = new Color(0.88f, 0.89f, 0.92f, 1f);

		private static readonly Color TextDim = new Color(0.55f, 0.57f, 0.62f, 1f);

		private static readonly Color TextLabel = new Color(0.8f, 0.81f, 0.85f, 1f);

		private static readonly string[] TabNames = new string[4] { "音频", "画面", "控制", "通用" };

		private static readonly string[] TabDescriptions = new string[4] { "音量与声音通道", "显示模式与画质", "鼠标与手柄", "界面与辅助功能" };

		private bool _built;

		private int _activeTab;

		private readonly List<GameObject> _tabPages = new List<GameObject>();

		private readonly List<Button> _tabButtons = new List<Button>();

		private Text _subtitleText;

		private readonly List<Action> _refreshActions = new List<Action>();

		private readonly List<Vector2Int> _resolutions = new List<Vector2Int>();

		private static Font _font;

		protected override void OnPanelOpened()
		{
			EnsureBuilt();
			RefreshAll();
			SwitchTab(_activeTab);
			if (EventSystem.current != null && _activeTab < _tabButtons.Count)
			{
				EventSystem.current.SetSelectedGameObject(_tabButtons[_activeTab].gameObject);
			}
			Debug.Log("[SettingsPanel] 设置面板打开");
		}

		protected override void OnPanelClosed()
		{
			SettingsManager.Instance.Save();
		}

		public static void ShowSettings()
		{
			UIManager.Instance.OpenPanel<SettingsPanel>();
		}

		private void EnsureBuilt()
		{
			if (!_built)
			{
				_built = true;
				BuildShell();
				BuildTabs();
				BuildPages();
			}
		}

		private void BuildShell()
		{
			Image image = CreateImage(base.transform, "Mask", MaskColor);
			StretchFull(image.rectTransform);
			image.raycastTarget = true;
			Image image2 = CreateImage(base.transform, "Card", CardColor);
			image2.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
			image2.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
			image2.rectTransform.pivot = new Vector2(0.5f, 0.5f);
			image2.rectTransform.sizeDelta = new Vector2(1440f, 840f);
			image2.raycastTarget = true;
			Outline outline = image2.gameObject.AddComponent<Outline>();
			outline.effectColor = new Color(1f, 1f, 1f, 0.07f);
			outline.effectDistance = new Vector2(2f, -2f);
			RectTransform rectTransform = image2.rectTransform;
			Text text = CreateText(rectTransform, "Title", "设  置", 34, TextMain, TextAnchor.MiddleLeft);
			text.rectTransform.anchorMin = new Vector2(0f, 1f);
			text.rectTransform.anchorMax = new Vector2(0f, 1f);
			text.rectTransform.pivot = new Vector2(0f, 1f);
			text.rectTransform.anchoredPosition = new Vector2(36f, -18f);
			text.rectTransform.sizeDelta = new Vector2(360f, 44f);
			_subtitleText = CreateText(rectTransform, "Subtitle", TabDescriptions[0], 17, TextDim, TextAnchor.MiddleLeft);
			_subtitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
			_subtitleText.rectTransform.anchorMax = new Vector2(0f, 1f);
			_subtitleText.rectTransform.pivot = new Vector2(0f, 1f);
			_subtitleText.rectTransform.anchoredPosition = new Vector2(38f, -62f);
			_subtitleText.rectTransform.sizeDelta = new Vector2(360f, 24f);
			Image image3 = CreateImage(rectTransform, "HeadDivider", DividerColor);
			image3.rectTransform.anchorMin = new Vector2(0f, 1f);
			image3.rectTransform.anchorMax = new Vector2(1f, 1f);
			image3.rectTransform.pivot = new Vector2(0.5f, 1f);
			image3.rectTransform.anchoredPosition = Vector2.zero;
			image3.rectTransform.sizeDelta = new Vector2(0f, 2f);
			Button button = CreateButton(rectTransform, "✕", 24, BtnColor);
			button.GetComponent<RectTransform>().anchorMin = new Vector2(1f, 1f);
			button.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 1f);
			button.GetComponent<RectTransform>().pivot = new Vector2(1f, 1f);
			button.GetComponent<RectTransform>().anchoredPosition = new Vector2(-24f, -14f);
			button.GetComponent<RectTransform>().sizeDelta = new Vector2(48f, 48f);
			button.onClick.AddListener(delegate
			{
				UIManager.Instance.ClosePanel();
			});
			GameObject obj = new GameObject("TabHost", typeof(RectTransform));
			obj.transform.SetParent(rectTransform, worldPositionStays: false);
			RectTransform component = obj.GetComponent<RectTransform>();
			component.anchorMin = new Vector2(0f, 0f);
			component.anchorMax = new Vector2(0f, 1f);
			component.offsetMin = new Vector2(24f, 108f);
			component.offsetMax = new Vector2(240f, -100f);
			VerticalLayoutGroup verticalLayoutGroup = obj.AddComponent<VerticalLayoutGroup>();
			verticalLayoutGroup.spacing = 8f;
			verticalLayoutGroup.childAlignment = TextAnchor.UpperLeft;
			verticalLayoutGroup.childControlWidth = true;
			verticalLayoutGroup.childControlHeight = true;
			verticalLayoutGroup.childForceExpandWidth = true;
			verticalLayoutGroup.childForceExpandHeight = false;
			BuildScrollArea(rectTransform);
			Image image4 = CreateImage(rectTransform, "FootDivider", DividerColor);
			image4.rectTransform.anchorMin = new Vector2(0f, 0f);
			image4.rectTransform.anchorMax = new Vector2(1f, 0f);
			image4.rectTransform.pivot = new Vector2(0.5f, 0f);
			image4.rectTransform.anchoredPosition = Vector2.zero;
			image4.rectTransform.sizeDelta = new Vector2(0f, 2f);
			Button button2 = CreateButton(rectTransform, "恢复默认", 20, BtnColor);
			button2.GetComponent<RectTransform>().anchorMin = new Vector2(1f, 0f);
			button2.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 0f);
			button2.GetComponent<RectTransform>().pivot = new Vector2(1f, 0f);
			button2.GetComponent<RectTransform>().anchoredPosition = new Vector2(-240f, 16f);
			button2.GetComponent<RectTransform>().sizeDelta = new Vector2(176f, 52f);
			button2.onClick.AddListener(OnResetClicked);
			Button button3 = CreateButton(rectTransform, "完  成", 20, ThemeColor, textWhite: true);
			button3.GetComponent<RectTransform>().anchorMin = new Vector2(1f, 0f);
			button3.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 0f);
			button3.GetComponent<RectTransform>().pivot = new Vector2(1f, 0f);
			button3.GetComponent<RectTransform>().anchoredPosition = new Vector2(-24f, 16f);
			button3.GetComponent<RectTransform>().sizeDelta = new Vector2(184f, 52f);
			button3.onClick.AddListener(delegate
			{
				UIManager.Instance.ClosePanel();
			});
		}

		private void BuildScrollArea(RectTransform cardT)
		{
			GameObject gameObject = new GameObject("Scroll", typeof(RectTransform));
			gameObject.transform.SetParent(cardT, worldPositionStays: false);
			RectTransform component = gameObject.GetComponent<RectTransform>();
			component.anchorMin = Vector2.zero;
			component.anchorMax = Vector2.one;
			component.offsetMin = new Vector2(264f, 108f);
			component.offsetMax = new Vector2(-24f, -100f);
			GameObject gameObject2 = new GameObject("Viewport", typeof(RectTransform));
			gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			StretchFull(gameObject2.GetComponent<RectTransform>());
			Image image = gameObject2.AddComponent<Image>();
			image.color = new Color(0f, 0f, 0f, 0f);
			image.raycastTarget = true;
			gameObject2.AddComponent<RectMask2D>();
			GameObject obj = new GameObject("Content", typeof(RectTransform));
			obj.transform.SetParent(gameObject2.transform, worldPositionStays: false);
			RectTransform component2 = obj.GetComponent<RectTransform>();
			component2.anchorMin = new Vector2(0f, 1f);
			component2.anchorMax = new Vector2(1f, 1f);
			component2.pivot = new Vector2(0.5f, 1f);
			component2.anchoredPosition = Vector2.zero;
			component2.sizeDelta = Vector2.zero;
			VerticalLayoutGroup verticalLayoutGroup = obj.AddComponent<VerticalLayoutGroup>();
			verticalLayoutGroup.padding = new RectOffset(0, 0, 8, 16);
			verticalLayoutGroup.spacing = 8f;
			verticalLayoutGroup.childAlignment = TextAnchor.UpperLeft;
			verticalLayoutGroup.childControlWidth = true;
			verticalLayoutGroup.childControlHeight = true;
			verticalLayoutGroup.childForceExpandWidth = true;
			verticalLayoutGroup.childForceExpandHeight = false;
			obj.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			ScrollRect scrollRect = gameObject.AddComponent<ScrollRect>();
			scrollRect.viewport = gameObject2.GetComponent<RectTransform>();
			scrollRect.content = component2;
			scrollRect.horizontal = false;
			scrollRect.vertical = true;
			scrollRect.movementType = ScrollRect.MovementType.Clamped;
			scrollRect.inertia = true;
			scrollRect.decelerationRate = 0.1f;
			scrollRect.scrollSensitivity = 35f;
		}

		private void BuildTabs()
		{
			Transform parent = base.transform.Find("Card/TabHost");
			for (int i = 0; i < TabNames.Length; i++)
			{
				int index = i;
				Button item = CreateTabButton(parent, TabNames[i], index);
				_tabButtons.Add(item);
			}
		}

		private Button CreateTabButton(Transform parent, string label, int index)
		{
			GameObject gameObject = new GameObject("Tab_" + label, typeof(RectTransform));
			gameObject.transform.SetParent(parent, worldPositionStays: false);
			LayoutElement layoutElement = gameObject.AddComponent<LayoutElement>();
			layoutElement.minHeight = 64f;
			layoutElement.preferredHeight = 64f;
			Image image = gameObject.AddComponent<Image>();
			image.color = new Color(0f, 0f, 0f, 0f);
			image.raycastTarget = true;
			Button button = gameObject.AddComponent<Button>();
			button.targetGraphic = image;
			button.transition = Selectable.Transition.ColorTint;
			ColorBlock colors = button.colors;
			colors.normalColor = new Color(0f, 0f, 0f, 0f);
			colors.highlightedColor = new Color(1f, 1f, 1f, 0.06f);
			colors.pressedColor = ThemeDimColor;
			colors.selectedColor = ThemeDimColor;
			colors.disabledColor = new Color(0f, 0f, 0f, 0.3f);
			colors.colorMultiplier = 1f;
			button.colors = colors;
			Image image2 = CreateImage(gameObject.transform, "Bar", new Color(ThemeColor.r, ThemeColor.g, ThemeColor.b, 0f));
			image2.rectTransform.anchorMin = new Vector2(0f, 0.5f);
			image2.rectTransform.anchorMax = new Vector2(0f, 0.5f);
			image2.rectTransform.pivot = new Vector2(0f, 0.5f);
			image2.rectTransform.anchoredPosition = Vector2.zero;
			image2.rectTransform.sizeDelta = new Vector2(4f, 64f);
			image2.raycastTarget = false;
			Text text = CreateText(gameObject.transform, "Label", label, 20, TextDim, TextAnchor.MiddleLeft);
			text.rectTransform.anchorMin = Vector2.zero;
			text.rectTransform.anchorMax = Vector2.one;
			text.rectTransform.offsetMin = new Vector2(24f, 0f);
			text.rectTransform.offsetMax = new Vector2(-8f, 0f);
			text.raycastTarget = false;
			button.onClick.AddListener(delegate
			{
				SwitchTab(index);
			});
			EventTrigger eventTrigger = gameObject.AddComponent<EventTrigger>();
			EventTrigger.Entry entry = new EventTrigger.Entry
			{
				eventID = EventTriggerType.Select
			};
			entry.callback.AddListener(delegate
			{
				SwitchTab(index);
			});
			eventTrigger.triggers.Add(entry);
			return button;
		}

		private void SwitchTab(int index)
		{
			if (index < 0 || index >= _tabPages.Count)
			{
				return;
			}
			_activeTab = index;
			for (int i = 0; i < _tabPages.Count; i++)
			{
				_tabPages[i].SetActive(i == index);
				GameObject obj = _tabButtons[i].gameObject;
				Image image = obj.transform.Find("Bar")?.GetComponent<Image>();
				Text text = obj.transform.Find("Label")?.GetComponent<Text>();
				bool flag = i == index;
				if (image != null)
				{
					image.color = (flag ? ThemeColor : new Color(ThemeColor.r, ThemeColor.g, ThemeColor.b, 0f));
				}
				if (text != null)
				{
					text.color = (flag ? ThemeColor : TextDim);
				}
			}
			if (_subtitleText != null)
			{
				_subtitleText.text = TabDescriptions[index];
			}
		}

		private void BuildPages()
		{
			Transform parent = base.transform.Find("Card/Scroll/Viewport/Content");
			string[] array = new string[4] { "Page_Audio", "Page_Video", "Page_Controls", "Page_General" };
			for (int i = 0; i < array.Length; i++)
			{
				GameObject gameObject = new GameObject(array[i], typeof(RectTransform));
				gameObject.transform.SetParent(parent, worldPositionStays: false);
				StretchFull(gameObject.GetComponent<RectTransform>());
				VerticalLayoutGroup verticalLayoutGroup = gameObject.AddComponent<VerticalLayoutGroup>();
				verticalLayoutGroup.padding = new RectOffset(4, 4, 0, 0);
				verticalLayoutGroup.spacing = 8f;
				verticalLayoutGroup.childAlignment = TextAnchor.UpperLeft;
				verticalLayoutGroup.childControlWidth = true;
				verticalLayoutGroup.childControlHeight = true;
				verticalLayoutGroup.childForceExpandWidth = true;
				verticalLayoutGroup.childForceExpandHeight = false;
				gameObject.SetActive(value: false);
				_tabPages.Add(gameObject);
			}
			BuildAudioPage(_tabPages[0].transform);
			BuildVideoPage(_tabPages[1].transform);
			BuildControlsPage(_tabPages[2].transform);
			BuildGeneralPage(_tabPages[3].transform);
		}

		private void BuildAudioPage(Transform page)
		{
			AddGroup(page, "主音量");
			AddSlider(page, "主音量", 0f, 1f, () => SettingsManager.Current.audio.masterVolume, delegate(float v)
			{
				SettingsManager.SetMasterVolume(v);
			}, (float v) => $"{Mathf.RoundToInt(v * 100f)}%");
			AddToggle(page, "静音（一键关闭所有声音）", () => SettingsManager.Current.audio.masterMuted, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.audio.masterMuted = v;
				});
			});
			AddGroup(page, "声音通道");
			AddSlider(page, "音乐 BGM", 0f, 1f, () => SettingsManager.Current.audio.musicVolume, delegate(float v)
			{
				SettingsManager.SetMusicVolume(v);
			}, (float v) => $"{Mathf.RoundToInt(v * 100f)}%");
			AddSlider(page, "音效 SFX", 0f, 1f, () => SettingsManager.Current.audio.sfxVolume, delegate(float v)
			{
				SettingsManager.SetSFXVolume(v);
			}, (float v) => $"{Mathf.RoundToInt(v * 100f)}%");
			AddSlider(page, "语音（对话配音）", 0f, 1f, () => SettingsManager.Current.audio.voiceVolume, delegate(float v)
			{
				Write(delegate(GameSettings s)
				{
					s.audio.voiceVolume = v;
				});
			}, (float v) => $"{Mathf.RoundToInt(v * 100f)}%");
			AddSlider(page, "环境音", 0f, 1f, () => SettingsManager.Current.audio.ambientVolume, delegate(float v)
			{
				Write(delegate(GameSettings s)
				{
					s.audio.ambientVolume = v;
				});
			}, (float v) => $"{Mathf.RoundToInt(v * 100f)}%");
		}

		private void BuildVideoPage(Transform page)
		{
			_resolutions.Clear();
			Resolution[] resolutions = Screen.resolutions;
			for (int i = 0; i < resolutions.Length; i++)
			{
				Resolution resolution = resolutions[i];
				Vector2Int item = new Vector2Int(resolution.width, resolution.height);
				if (!_resolutions.Contains(item))
				{
					_resolutions.Add(item);
				}
			}
			string[] array = new string[_resolutions.Count + 1];
			array[0] = "自动（原生）";
			for (int j = 0; j < _resolutions.Count; j++)
			{
				array[j + 1] = $"{_resolutions[j].x} × {_resolutions[j].y}";
			}
			AddGroup(page, "显示");
			AddCycle(page, "分辨率", array, delegate
			{
				VideoSettings video3 = SettingsManager.Current.video;
				if (video3.resolutionWidth <= 0)
				{
					return 0;
				}
				for (int m = 0; m < _resolutions.Count; m++)
				{
					if (_resolutions[m].x == video3.resolutionWidth && _resolutions[m].y == video3.resolutionHeight)
					{
						return m + 1;
					}
				}
				return 0;
			}, delegate(int idx)
			{
				VideoSettings video2 = SettingsManager.Current.video;
				if (idx <= 0)
				{
					SettingsManager.SetResolution(0, 0, video2.fullScreenMode);
				}
				else
				{
					SettingsManager.SetResolution(_resolutions[idx - 1].x, _resolutions[idx - 1].y, video2.fullScreenMode);
				}
			});
			string[] options = new string[3] { "独占全屏", "无边框窗口", "窗口化" };
			FullScreenMode[] fsModes = new FullScreenMode[3]
			{
				FullScreenMode.ExclusiveFullScreen,
				FullScreenMode.FullScreenWindow,
				FullScreenMode.Windowed
			};
			AddCycle(page, "全屏模式", options, delegate
			{
				FullScreenMode fullScreenMode = SettingsManager.Current.video.fullScreenMode;
				for (int l = 0; l < fsModes.Length; l++)
				{
					if (fsModes[l] == fullScreenMode)
					{
						return l;
					}
				}
				return 1;
			}, delegate(int idx)
			{
				VideoSettings video = SettingsManager.Current.video;
				SettingsManager.SetResolution(video.resolutionWidth, video.resolutionHeight, fsModes[idx]);
			});
			AddGroup(page, "画质");
			AddCycle(page, "画质档位", new string[4] { "低", "中", "高", "极致" }, () => (int)SettingsManager.Current.video.qualityTier, delegate(int idx)
			{
				Write(delegate(GameSettings s)
				{
					s.video.qualityTier = (QualityTier)idx;
				}, applyVideo: true);
			});
			AddSlider(page, "渲染缩放", 0.5f, 2f, () => SettingsManager.Current.video.renderScale, delegate(float v)
			{
				Write(delegate(GameSettings s)
				{
					s.video.renderScale = v;
				}, applyVideo: true);
			}, (float v) => $"{v:F1}×");
			AddToggle(page, "垂直同步 VSync", () => SettingsManager.Current.video.vSync, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.video.vSync = v;
				}, applyVideo: true);
			});
			AddToggle(page, "抗锯齿", () => SettingsManager.Current.video.antiAliasing, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.video.antiAliasing = v;
				});
			});
			AddToggle(page, "HDR 高动态范围", () => SettingsManager.Current.video.hdr, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.video.hdr = v;
				});
			});
			AddToggle(page, "运动模糊", () => SettingsManager.Current.video.motionBlur, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.video.motionBlur = v;
				});
			});
			AddToggle(page, "色差（镜头边缘色散）", () => SettingsManager.Current.video.chromaticAberration, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.video.chromaticAberration = v;
				});
			});
			AddGroup(page, "性能");
			int[] fpsValues = new int[5] { 30, 60, 120, 144, 0 };
			AddCycle(page, "帧率上限", new string[5] { "30 FPS", "60 FPS", "120 FPS", "144 FPS", "不限" }, delegate
			{
				int targetFrameRate = SettingsManager.Current.video.targetFrameRate;
				for (int k = 0; k < fpsValues.Length; k++)
				{
					if (fpsValues[k] == targetFrameRate)
					{
						return k;
					}
				}
				return 1;
			}, delegate(int idx)
			{
				SettingsManager.SetTargetFrameRate(fpsValues[idx]);
			});
		}

		private void BuildControlsPage(Transform page)
		{
			AddGroup(page, "鼠标");
			AddSlider(page, "鼠标灵敏度", 1f, 20f, () => SettingsManager.Current.controls.mouseSensitivity, delegate(float v)
			{
				SettingsManager.SetMouseSensitivity(v);
			}, (float v) => $"{v:F1}");
			AddToggle(page, "反转鼠标 Y 轴", () => SettingsManager.Current.controls.invertMouseY, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.controls.invertMouseY = v;
				});
			});
			AddToggle(page, "反转鼠标 X 轴", () => SettingsManager.Current.controls.invertMouseX, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.controls.invertMouseX = v;
				});
			});
			AddGroup(page, "手柄");
			AddSlider(page, "摇杆灵敏度", 0.1f, 5f, () => SettingsManager.Current.controls.gamepadSensitivity, delegate(float v)
			{
				SettingsManager.SetGamepadSensitivity(v);
			}, (float v) => $"{v:F1}");
			AddSlider(page, "摇杆死区", 0f, 1f, () => SettingsManager.Current.controls.gamepadDeadZone, delegate(float v)
			{
				Write(delegate(GameSettings s)
				{
					s.controls.gamepadDeadZone = v;
				});
			}, (float v) => $"{Mathf.RoundToInt(v * 100f)}%");
			AddToggle(page, "手柄震动", () => SettingsManager.Current.controls.hapticsEnabled, delegate(bool v)
			{
				SettingsManager.SetHapticsEnabled(v);
			});
			AddSlider(page, "震动强度", 0f, 1f, () => SettingsManager.Current.controls.hapticsIntensity, delegate(float v)
			{
				Write(delegate(GameSettings s)
				{
					s.controls.hapticsIntensity = v;
				});
			}, (float v) => $"{Mathf.RoundToInt(v * 100f)}%");
			AddGroup(page, "操作");
			AddCycle(page, "冲刺模式", new string[2] { "按住冲刺", "切换冲刺" }, () => (int)SettingsManager.Current.controls.runMode, delegate(int idx)
			{
				Write(delegate(GameSettings s)
				{
					s.controls.runMode = (RunMode)idx;
				});
			});
			AddCycle(page, "默认视角", new string[2] { "第一人称", "第三人称" }, () => (int)SettingsManager.Current.controls.defaultViewMode, delegate(int idx)
			{
				Write(delegate(GameSettings s)
				{
					s.controls.defaultViewMode = (ViewMode)idx;
				});
			});
			AddToggle(page, "允许游戏中按 V 切换视角", () => SettingsManager.Current.controls.allowViewSwitch, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.controls.allowViewSwitch = v;
				});
			});
		}

		private void BuildGeneralPage(Transform page)
		{
			AddGroup(page, "界面");
			AddSlider(page, "UI 缩放", 0.8f, 1.5f, () => SettingsManager.Current.general.uiScale, delegate(float v)
			{
				Write(delegate(GameSettings s)
				{
					s.general.uiScale = v;
				});
			}, (float v) => $"{v:F2}×");
			AddToggle(page, "字幕", () => SettingsManager.Current.general.subtitlesEnabled, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.general.subtitlesEnabled = v;
				});
			});
			AddToggle(page, "字幕黑底（提升可读性）", () => SettingsManager.Current.general.subtitleBackground, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.general.subtitleBackground = v;
				});
			});
			AddCycle(page, "字幕文字大小", new string[4] { "小", "中", "大", "特大" }, () => (int)SettingsManager.Current.general.subtitleSize, delegate(int idx)
			{
				Write(delegate(GameSettings s)
				{
					s.general.subtitleSize = (SubtitleSize)idx;
				});
			});
			AddCycle(page, "语言", new string[2] { "简体中文", "English" }, () => (SettingsManager.Current.general.languageCode == "en-US") ? 1 : 0, delegate(int idx)
			{
				SettingsManager.SetLanguage((idx == 0) ? "zh-CN" : "en-US");
			});
			AddGroup(page, "辅助功能");
			AddCycle(page, "色盲模式", new string[4] { "关闭", "红色弱", "绿色弱", "蓝色弱" }, () => (int)SettingsManager.Current.general.colorBlindMode, delegate(int idx)
			{
				Write(delegate(GameSettings s)
				{
					s.general.colorBlindMode = (ColorBlindMode)idx;
				});
			});
			AddSlider(page, "屏幕抖动强度", 0f, 1f, () => SettingsManager.Current.general.screenShakeIntensity, delegate(float v)
			{
				Write(delegate(GameSettings s)
				{
					s.general.screenShakeIntensity = v;
				});
			}, (float v) => $"{Mathf.RoundToInt(v * 100f)}%");
			AddSlider(page, "眩晕效果强度", 0f, 1f, () => SettingsManager.Current.general.dizzinessIntensity, delegate(float v)
			{
				Write(delegate(GameSettings s)
				{
					s.general.dizzinessIntensity = v;
				});
			}, (float v) => $"{Mathf.RoundToInt(v * 100f)}%");
			AddToggle(page, "自动跳过已读对话", () => SettingsManager.Current.general.autoSkipReadDialogue, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.general.autoSkipReadDialogue = v;
				});
			});
			AddGroup(page, "其他");
			AddToggle(page, "显示 FPS 计数", () => SettingsManager.Current.general.showFPS, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.general.showFPS = v;
				});
			});
			AddToggle(page, "启动时播放主菜单音乐", () => SettingsManager.Current.general.playMenuMusic, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.general.playMenuMusic = v;
				});
			});
			AddToggle(page, "启动时继续上次的故事", () => SettingsManager.Current.general.autoContinue, delegate(bool v)
			{
				Write(delegate(GameSettings s)
				{
					s.general.autoContinue = v;
				});
			});
			AddGroup(page, "《曙光》生化战");
			int[] roundOptions = new int[5] { 7, 9, 11, 13, 17 };
			AddCycle(page, "回合数", new string[5] { "7 回合", "9 回合", "11 回合", "13 回合", "17 回合" }, delegate
			{
				int dawnRoundCount = SettingsManager.Current.general.dawnRoundCount;
				for (int i = 0; i < roundOptions.Length; i++)
				{
					if (roundOptions[i] == dawnRoundCount)
					{
						return i;
					}
				}
				return 1;
			}, delegate(int idx)
			{
				SettingsManager.SetDawnRoundCount(roundOptions[idx]);
			});
		}

		private void AddGroup(Transform page, string title)
		{
			GameObject gameObject = new GameObject("Group_" + title, typeof(RectTransform));
			gameObject.transform.SetParent(page, worldPositionStays: false);
			gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;
			Image image = gameObject.AddComponent<Image>();
			image.color = new Color(1f, 1f, 1f, 0.02f);
			image.raycastTarget = false;
			Text text = CreateText(gameObject.transform, "Title", title, 18, ThemeColor, TextAnchor.MiddleLeft);
			text.rectTransform.anchorMin = Vector2.zero;
			text.rectTransform.anchorMax = Vector2.one;
			text.rectTransform.offsetMin = new Vector2(24f, 0f);
			text.rectTransform.offsetMax = new Vector2(-8f, 0f);
			text.raycastTarget = false;
		}

		private RectTransform CreateRow(Transform page, string label, out RectTransform host)
		{
			GameObject gameObject = new GameObject("Row_" + label, typeof(RectTransform));
			gameObject.transform.SetParent(page, worldPositionStays: false);
			LayoutElement layoutElement = gameObject.AddComponent<LayoutElement>();
			layoutElement.minHeight = 64f;
			layoutElement.preferredHeight = 64f;
			Image image = gameObject.AddComponent<Image>();
			image.color = RowColor;
			image.raycastTarget = false;
			HorizontalLayoutGroup horizontalLayoutGroup = gameObject.AddComponent<HorizontalLayoutGroup>();
			horizontalLayoutGroup.padding = new RectOffset(24, 16, 0, 0);
			horizontalLayoutGroup.spacing = 16f;
			horizontalLayoutGroup.childAlignment = TextAnchor.MiddleLeft;
			horizontalLayoutGroup.childControlWidth = true;
			horizontalLayoutGroup.childControlHeight = true;
			horizontalLayoutGroup.childForceExpandWidth = false;
			horizontalLayoutGroup.childForceExpandHeight = false;
			GameObject obj = new GameObject("Label", typeof(RectTransform));
			obj.transform.SetParent(gameObject.transform, worldPositionStays: false);
			Text text = obj.AddComponent<Text>();
			text.text = label;
			text.font = GetFont();
			text.fontSize = 20;
			text.color = TextLabel;
			text.alignment = TextAnchor.MiddleLeft;
			text.horizontalOverflow = HorizontalWrapMode.Wrap;
			text.verticalOverflow = VerticalWrapMode.Truncate;
			text.raycastTarget = false;
			obj.AddComponent<LayoutElement>().flexibleWidth = 1f;
			GameObject gameObject2 = new GameObject("Host", typeof(RectTransform));
			gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			LayoutElement layoutElement2 = gameObject2.AddComponent<LayoutElement>();
			layoutElement2.preferredWidth = 420f;
			layoutElement2.preferredHeight = 44f;
			HorizontalLayoutGroup horizontalLayoutGroup2 = gameObject2.AddComponent<HorizontalLayoutGroup>();
			horizontalLayoutGroup2.spacing = 12f;
			horizontalLayoutGroup2.childAlignment = TextAnchor.MiddleLeft;
			horizontalLayoutGroup2.childControlWidth = true;
			horizontalLayoutGroup2.childControlHeight = true;
			horizontalLayoutGroup2.childForceExpandWidth = false;
			horizontalLayoutGroup2.childForceExpandHeight = false;
			host = gameObject2.GetComponent<RectTransform>();
			return gameObject.GetComponent<RectTransform>();
		}

		private void AddSlider(Transform page, string label, float min, float max, Func<float> getter, Action<float> setter, Func<float, string> fmt)
		{
			CreateRow(page, label, out var host);
			GameObject gameObject = new GameObject("Slider", typeof(RectTransform));
			gameObject.transform.SetParent(host, worldPositionStays: false);
			LayoutElement layoutElement = gameObject.AddComponent<LayoutElement>();
			layoutElement.preferredWidth = 264f;
			layoutElement.preferredHeight = 44f;
			Slider slider = gameObject.AddComponent<Slider>();
			Image image = CreateImage(gameObject.transform, "Background", new Color(1f, 1f, 1f, 0.12f));
			AnchorH(image.rectTransform, 6f);
			image.raycastTarget = false;
			GameObject gameObject2 = new GameObject("Fill Area", typeof(RectTransform));
			gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			AnchorH(gameObject2.GetComponent<RectTransform>(), 6f, 9f);
			Image image2 = CreateImage(gameObject2.transform, "Fill", ThemeColor);
			StretchFull(image2.rectTransform);
			image2.raycastTarget = false;
			GameObject gameObject3 = new GameObject("Handle Slide Area", typeof(RectTransform));
			gameObject3.transform.SetParent(gameObject.transform, worldPositionStays: false);
			AnchorH(gameObject3.GetComponent<RectTransform>(), 20f, 9f);
			Image image3 = CreateImage(gameObject3.transform, "Handle", new Color(0.95f, 0.96f, 1f, 1f));
			image3.rectTransform.anchorMin = new Vector2(0f, 0f);
			image3.rectTransform.anchorMax = new Vector2(0f, 1f);
			image3.rectTransform.sizeDelta = new Vector2(20f, 0f);
			image3.raycastTarget = true;
			slider.fillRect = image2.rectTransform;
			slider.handleRect = image3.rectTransform;
			slider.targetGraphic = image3;
			slider.direction = Slider.Direction.LeftToRight;
			slider.minValue = min;
			slider.maxValue = max;
			slider.wholeNumbers = false;
			Text valText = CreateText(host, "Value", "", 19, ThemeColor, TextAnchor.MiddleRight);
			valText.gameObject.AddComponent<LayoutElement>().preferredWidth = 96f;
			valText.raycastTarget = false;
			slider.onValueChanged.AddListener(delegate(float v)
			{
				setter(v);
				valText.text = fmt(v);
			});
			_refreshActions.Add(delegate
			{
				float num = getter();
				slider.SetValueWithoutNotify(num);
				valText.text = fmt(num);
			});
		}

		private void AddToggle(Transform page, string label, Func<bool> getter, Action<bool> setter)
		{
			CreateRow(page, label, out var host);
			GameObject gameObject = new GameObject("Toggle", typeof(RectTransform));
			gameObject.transform.SetParent(host, worldPositionStays: false);
			LayoutElement layoutElement = gameObject.AddComponent<LayoutElement>();
			layoutElement.preferredWidth = 116f;
			layoutElement.preferredHeight = 44f;
			Toggle toggle = gameObject.AddComponent<Toggle>();
			Image image = CreateImage(gameObject.transform, "Box", new Color(1f, 1f, 1f, 0.1f));
			image.rectTransform.anchorMin = new Vector2(0f, 0.5f);
			image.rectTransform.anchorMax = new Vector2(0f, 0.5f);
			image.rectTransform.pivot = new Vector2(0f, 0.5f);
			image.rectTransform.anchoredPosition = new Vector2(0f, 0f);
			image.rectTransform.sizeDelta = new Vector2(26f, 26f);
			image.raycastTarget = true;
			Image image2 = CreateImage(image.rectTransform, "Check", ThemeColor);
			image2.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
			image2.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
			image2.rectTransform.sizeDelta = new Vector2(14f, 14f);
			image2.raycastTarget = false;
			Text stateText = CreateText(gameObject.transform, "State", "", 19, TextDim, TextAnchor.MiddleLeft);
			stateText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
			stateText.rectTransform.anchorMax = new Vector2(0f, 0.5f);
			stateText.rectTransform.pivot = new Vector2(0f, 0.5f);
			stateText.rectTransform.anchoredPosition = new Vector2(38f, 0f);
			stateText.rectTransform.sizeDelta = new Vector2(60f, 32f);
			stateText.raycastTarget = false;
			toggle.targetGraphic = image;
			toggle.graphic = image2;
			toggle.onValueChanged.AddListener(delegate(bool v)
			{
				stateText.text = (v ? "开" : "关");
				stateText.color = (v ? ThemeColor : TextDim);
				setter(v);
			});
			_refreshActions.Add(delegate
			{
				bool flag = getter();
				toggle.SetIsOnWithoutNotify(flag);
				stateText.text = (flag ? "开" : "关");
				stateText.color = (flag ? ThemeColor : TextDim);
			});
		}

		private void AddCycle(Transform page, string label, string[] options, Func<int> getter, Action<int> setter)
		{
			CreateRow(page, label, out var host);
			CycleState state = new CycleState
			{
				options = options,
				index = 0
			};
			Button button = CreateButton(host, "◀", 20, BtnColor);
			LayoutElement layoutElement = button.gameObject.AddComponent<LayoutElement>();
			layoutElement.preferredWidth = 46f;
			layoutElement.preferredHeight = 44f;
			Text valText = CreateText(host, "Value", options[0], 19, TextMain, TextAnchor.MiddleCenter);
			valText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
			valText.raycastTarget = false;
			Button button2 = CreateButton(host, "▶", 20, BtnColor);
			LayoutElement layoutElement2 = button2.gameObject.AddComponent<LayoutElement>();
			layoutElement2.preferredWidth = 46f;
			layoutElement2.preferredHeight = 44f;
			button.onClick.AddListener(delegate
			{
				Apply(state.index - 1);
			});
			button2.onClick.AddListener(delegate
			{
				Apply(state.index + 1);
			});
			_refreshActions.Add(delegate
			{
				int num = getter();
				if (num < 0 || num >= options.Length)
				{
					num = 0;
				}
				state.index = num;
				valText.text = options[num];
			});
			void Apply(int idx)
			{
				state.index = (idx % options.Length + options.Length) % options.Length;
				valText.text = options[state.index];
				setter(state.index);
			}
		}

		private void OnResetClicked()
		{
			SettingsManager.Instance.ResetAll();
			RefreshAll();
			Debug.Log("[SettingsPanel] 已恢复全部默认设置");
		}

		private void RefreshAll()
		{
			for (int i = 0; i < _refreshActions.Count; i++)
			{
				try
				{
					_refreshActions[i]?.Invoke();
				}
				catch (Exception exception)
				{
					Debug.LogException(exception);
				}
			}
		}

		private static void Write(Action<GameSettings> mutate, bool applyVideo = false)
		{
			mutate(SettingsManager.Current);
			SettingsManager.SaveAndBroadcast(applyVideo);
		}

		private static Font GetFont()
		{
			if (_font == null)
			{
				_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			}
			return _font;
		}

		private Image CreateImage(Transform parent, string name, Color color)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			Image image = obj.AddComponent<Image>();
			image.color = color;
			image.raycastTarget = false;
			return image;
		}

		private Text CreateText(Transform parent, string name, string content, int fontSize, Color color, TextAnchor anchor)
		{
			GameObject obj = new GameObject(name, typeof(RectTransform));
			obj.transform.SetParent(parent, worldPositionStays: false);
			Text text = obj.AddComponent<Text>();
			text.text = content;
			text.font = GetFont();
			text.fontSize = fontSize;
			text.color = color;
			text.alignment = anchor;
			text.horizontalOverflow = HorizontalWrapMode.Overflow;
			text.verticalOverflow = VerticalWrapMode.Truncate;
			text.raycastTarget = false;
			return text;
		}

		private Button CreateButton(Transform parent, string label, int fontSize, Color bgColor, bool textWhite = false)
		{
			GameObject gameObject = new GameObject("Btn_" + label, typeof(RectTransform));
			gameObject.transform.SetParent(parent, worldPositionStays: false);
			Image image = gameObject.AddComponent<Image>();
			image.color = bgColor;
			image.raycastTarget = true;
			Button button = gameObject.AddComponent<Button>();
			button.targetGraphic = image;
			button.transition = Selectable.Transition.ColorTint;
			ColorBlock colors = button.colors;
			colors.normalColor = Color.white;
			colors.highlightedColor = new Color(1.15f, 1.15f, 1.2f, 1f);
			colors.pressedColor = new Color(0.85f, 0.85f, 0.88f, 1f);
			colors.selectedColor = colors.highlightedColor;
			colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
			button.colors = colors;
			Text text = CreateText(gameObject.transform, "Label", label, fontSize, textWhite ? Color.white : TextMain, TextAnchor.MiddleCenter);
			StretchFull(text.rectTransform);
			text.raycastTarget = false;
			return button;
		}

		private static void AnchorH(RectTransform rt, float height, float inset = 0f)
		{
			rt.anchorMin = new Vector2(0f, 0.5f);
			rt.anchorMax = new Vector2(1f, 0.5f);
			rt.pivot = new Vector2(0.5f, 0.5f);
			rt.anchoredPosition = Vector2.zero;
			rt.sizeDelta = new Vector2((0f - inset) * 2f, height);
		}

		private static void StretchFull(RectTransform rt)
		{
			rt.anchorMin = Vector2.zero;
			rt.anchorMax = Vector2.one;
			rt.offsetMin = Vector2.zero;
			rt.offsetMax = Vector2.zero;
		}
	}
}
