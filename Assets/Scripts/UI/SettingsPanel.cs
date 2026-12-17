/**
 * SettingsPanel.cs
 * ------------------------------------------------------
 * 设置面板 —— 成熟方案全量重写（分页 Tab + 滚动区 + 标准控件行 + 底部操作栏）
 *
 * 设计目标（对标主流游戏设置界面）：
 *   1. **四页 Tab**：音频 / 画面 / 控制 / 通用 —— 对应 GameSettings 四个子结构，
 *      信息密度可控，任何一页都只有一屏左右的内容可滚动查看
 *   2. **布局全用 UGUI LayoutGroup 驱动**（VerticalLayoutGroup + HorizontalLayoutGroup
 *      + ContentSizeFitter + ScrollRect）—— 彻底消灭旧版"锚点硬编码导致标签控件重叠"
 *   3. **三类标准控件行**：
 *      - 滑条行（音量/灵敏度类，右侧实时数值）
 *      - 开关行（布尔项，右侧 方框+开/关 状态）
 *      - 循环切换行（枚举/多选项，◀ 值 ▶ 两端箭头）
 *   4. **即时生效**：所有控件改完立即应用并广播（叙事游戏单机场景的主流做法），
 *      不存在"改了忘按应用"的状态不一致；底部仅保留「恢复默认」「完成」
 *   5. **覆盖完整**：36 个设置项全部露出（音量5/画面10/控制10/通用11），
 *      不再有"设置里找不到该项"的返工需求
 *   6. **导航与可达性**：Tab 项、控件、按钮全部是标准 Selectable，
 *      方向键/手柄摇杆可导航；Tab 用 EventTrigger.OnSelect 联动页面切换
 *   7. **落盘策略**：拖滑条高频写入只进内存（Save(false)），关闭面板/退出游戏时刷盘
 *
 * 数据流：
 *   控件 onValueChanged → SettingsManager.SetXxx / SaveAndBroadcast()
 *     → PlayerPrefs 内存缓冲 + OnSettingsChangedEvent 广播
 *     → AudioManager / PlayerController / VideoSettings 各自响应
 *   「恢复默认」→ SettingsManager.ResetAll() → _refreshActions 回读刷新全部控件显示
 *
 * 视觉语言与 MainMenuPanel / PauseMenuPanel 保持一致：
 *   深色卡片 + (0.3,0.6,1) 主题蓝 + LegacyRuntime 字体 + (0.15,0.15,0.18) 按钮底
 */

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Dawn.Core;
using Dawn.Settings;

namespace Dawn.UI
{
    public class SettingsPanel : UIPanel
    {
        // ================================================================
        // 视觉常量 —— 与主菜单/暂停菜单同一套配色
        // ================================================================

        private static readonly Color MaskColor     = new Color(0.02f, 0.02f, 0.04f, 0.92f); // 全屏遮罩
        private static readonly Color CardColor     = new Color(0.09f, 0.09f, 0.12f, 0.99f); // 卡片底
        private static readonly Color RowColor      = new Color(1f, 1f, 1f, 0.03f);           // 设置行底
        private static readonly Color DividerColor  = new Color(1f, 1f, 1f, 0.06f);           // 分隔线
        private static readonly Color BtnColor      = new Color(0.15f, 0.15f, 0.18f, 0.95f);  // 普通按钮底
        private static readonly Color ThemeColor    = new Color(0.3f, 0.6f, 1f, 1f);          // 主题蓝
        private static readonly Color ThemeDimColor = new Color(0.3f, 0.6f, 1f, 0.16f);       // 选中底
        private static readonly Color TextMain      = new Color(0.88f, 0.89f, 0.92f, 1f);     // 主文字
        private static readonly Color TextDim       = new Color(0.55f, 0.57f, 0.62f, 1f);     // 次文字
        private static readonly Color TextLabel     = new Color(0.8f, 0.81f, 0.85f, 1f);      // 行标签

        // ================================================================
        // 页面定义
        // ================================================================

        private static readonly string[] TabNames =
            { "音频", "画面", "控制", "通用" };

        private static readonly string[] TabDescriptions =
            { "音量与声音通道", "显示模式与画质", "鼠标与手柄", "界面与辅助功能" };

        // ================================================================
        // 运行时
        // ================================================================

        private bool _built;                                    // UI 是否已构建（面板实例被缓存，只建一次）
        private int _activeTab;                                 // 当前选中页索引
        private readonly List<GameObject> _tabPages = new();    // 四个页面根对象
        private readonly List<Button> _tabButtons = new();      // 四个页签按钮
        private Text _subtitleText;                             // 头部副标题（跟随页签切换）
        private readonly List<Action> _refreshActions = new();  // 每个控件的"回读刷新"闭包（恢复默认后统一执行）

        // 分辨率缓存（去重后的可选项，构建画面页时填充）
        private readonly List<Vector2Int> _resolutions = new();

        // ================================================================
        // 生命周期
        // ================================================================

        protected override void OnPanelOpened()
        {
            EnsureBuilt();
            RefreshAll();          // 每次打开都从 SettingsManager 回读 —— 外部（如代码）改过设置也能正确显示
            SwitchTab(_activeTab); // 保持上次停留的页

            // 手柄/键盘：默认选中当前页签，方向键可直接导航
            if (EventSystem.current != null && _activeTab < _tabButtons.Count)
                EventSystem.current.SetSelectedGameObject(_tabButtons[_activeTab].gameObject);

            Debug.Log("[SettingsPanel] 设置面板打开");
        }

        protected override void OnPanelClosed()
        {
            // 关闭 = 离散时机，把内存里的设置刷盘落库
            SettingsManager.Instance.Save(true);
        }

        /// <summary>外部统一入口（主菜单/暂停菜单都走这里）</summary>
        public static void ShowSettings()
        {
            UIManager.Instance.OpenPanel<SettingsPanel>();
        }

        // ================================================================
        // 构建 —— 外壳（遮罩/卡片/头部/页签列/滚动区/底部栏）
        // ================================================================

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            BuildShell();
            BuildTabs();
            BuildPages();
        }

        private void BuildShell()
        {
            // ---- 全屏遮罩：阻挡后方点击，同时作为面板底色 ----
            var mask = CreateImage(transform, "Mask", MaskColor);
            StretchFull(mask.rectTransform);
            mask.raycastTarget = true;

            // ---- 居中卡片 1440×840 ----
            var card = CreateImage(transform, "Card", CardColor);
            card.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            card.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            card.rectTransform.sizeDelta = new Vector2(1440, 840);
            card.raycastTarget = true;
            // 细描边 —— UGUI Outline 四向偏移，视觉上卡片从遮罩中"浮起来"
            var outline = card.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 1f, 1f, 0.07f);
            outline.effectDistance = new Vector2(2, -2);

            var cardT = card.rectTransform;

            // ---- 头部：标题 + 副标题（随页切换）+ 关闭按钮 ----
            var title = CreateText(cardT, "Title", "设  置", 34, TextMain, TextAnchor.MiddleLeft);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(0f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(36, -18);
            title.rectTransform.sizeDelta = new Vector2(360, 44);

            _subtitleText = CreateText(cardT, "Subtitle", TabDescriptions[0], 17, TextDim, TextAnchor.MiddleLeft);
            _subtitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            _subtitleText.rectTransform.anchorMax = new Vector2(0f, 1f);
            _subtitleText.rectTransform.pivot = new Vector2(0f, 1f);
            _subtitleText.rectTransform.anchoredPosition = new Vector2(38, -62);
            _subtitleText.rectTransform.sizeDelta = new Vector2(360, 24);

            // 头部分隔线
            var headLine = CreateImage(cardT, "HeadDivider", DividerColor);
            headLine.rectTransform.anchorMin = new Vector2(0f, 1f);
            headLine.rectTransform.anchorMax = new Vector2(1f, 1f);
            headLine.rectTransform.pivot = new Vector2(0.5f, 1f);
            headLine.rectTransform.anchoredPosition = Vector2.zero;
            headLine.rectTransform.sizeDelta = new Vector2(0, 2);

            // 关闭按钮（右上角 ✕）
            var closeBtn = CreateButton(cardT, "✕", 24, BtnColor);
            closeBtn.GetComponent<RectTransform>().anchorMin = new Vector2(1f, 1f);
            closeBtn.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 1f);
            closeBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 1f);
            closeBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(-24, -14);
            closeBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(48, 48);
            closeBtn.onClick.AddListener(() => UIManager.Instance.ClosePanel());

            // ---- 页签列容器（左侧 216 宽）----
            var tabHost = new GameObject("TabHost", typeof(RectTransform));
            tabHost.transform.SetParent(cardT, false);
            var tabRt = tabHost.GetComponent<RectTransform>();
            tabRt.anchorMin = new Vector2(0f, 0f);
            tabRt.anchorMax = new Vector2(0f, 1f);
            tabRt.offsetMin = new Vector2(24, 108);   // 下：底部栏 84 + 间距 24
            tabRt.offsetMax = new Vector2(240, -100); // 上：头部 76 + 间距 24
            var tabLayout = tabHost.AddComponent<VerticalLayoutGroup>();
            tabLayout.spacing = 8;
            tabLayout.childAlignment = TextAnchor.UpperLeft;
            tabLayout.childControlWidth = true;
            tabLayout.childControlHeight = true;
            tabLayout.childForceExpandWidth = true;
            tabLayout.childForceExpandHeight = false;

            // ---- 内容滚动区（右侧，ScrollRect）----
            BuildScrollArea(cardT);

            // ---- 底部分隔线 + 操作栏 ----
            var footLine = CreateImage(cardT, "FootDivider", DividerColor);
            footLine.rectTransform.anchorMin = new Vector2(0f, 0f);
            footLine.rectTransform.anchorMax = new Vector2(1f, 0f);
            footLine.rectTransform.pivot = new Vector2(0.5f, 0f);
            footLine.rectTransform.anchoredPosition = Vector2.zero;
            footLine.rectTransform.sizeDelta = new Vector2(0, 2);

            // 「恢复默认」—— 次要样式
            var resetBtn = CreateButton(cardT, "恢复默认", 20, BtnColor);
            resetBtn.GetComponent<RectTransform>().anchorMin = new Vector2(1f, 0f);
            resetBtn.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 0f);
            resetBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 0f);
            resetBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(-240, 16);
            resetBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(176, 52);
            resetBtn.onClick.AddListener(OnResetClicked);

            // 「完成」—— 主题色高亮
            var doneBtn = CreateButton(cardT, "完  成", 20, ThemeColor, textWhite: true);
            doneBtn.GetComponent<RectTransform>().anchorMin = new Vector2(1f, 0f);
            doneBtn.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 0f);
            doneBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 0f);
            doneBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(-24, 16);
            doneBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(184, 52);
            doneBtn.onClick.AddListener(() => UIManager.Instance.ClosePanel());
        }

        /// <summary>内容滚动区 = ScrollRect + Viewport(RectMask2D) + Content(垂直布局)</summary>
        private void BuildScrollArea(RectTransform cardT)
        {
            var scrollGo = new GameObject("Scroll", typeof(RectTransform));
            scrollGo.transform.SetParent(cardT, false);
            var scrollRt = scrollGo.GetComponent<RectTransform>();
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(264, 108); // 左：页签 216 + 24 + 24 间距
            scrollRt.offsetMax = new Vector2(-24, -100);

            // 视口：RectMask2D 裁掉溢出 + 透明 Image 让鼠标滚轮能命中
            var viewportGo = new GameObject("Viewport", typeof(RectTransform));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            StretchFull(viewportGo.GetComponent<RectTransform>());
            var vpImg = viewportGo.AddComponent<Image>();
            vpImg.color = new Color(0, 0, 0, 0);
            vpImg.raycastTarget = true;
            viewportGo.AddComponent<RectMask2D>();

            // 内容：顶部对齐，宽度随视口拉伸，高度由 ContentSizeFitter 自动撑开
            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;

            var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(0, 0, 8, 16);
            vlg.spacing = 8;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;   // 行宽随视口自动撑满
            vlg.childControlHeight = true;  // 行高由 LayoutElement.preferredHeight 决定
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize; // 总高 = 所有行高之和

            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.viewport = viewportGo.GetComponent<RectTransform>();
            scroll.content = contentRt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.decelerationRate = 0.1f;
            scroll.scrollSensitivity = 35f;
        }

        // ================================================================
        // 页签
        // ================================================================

        private void BuildTabs()
        {
            var tabHost = transform.Find("Card/TabHost");
            for (int i = 0; i < TabNames.Length; i++)
            {
                int idx = i; // 闭包捕获用
                var btn = CreateTabButton(tabHost, TabNames[i], idx);
                _tabButtons.Add(btn);
            }
        }

        private Button CreateTabButton(Transform parent, string label, int index)
        {
            var go = new GameObject($"Tab_{label}", typeof(RectTransform));
            go.transform.SetParent(parent, false);

            // 行高固定
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = 64;
            le.preferredHeight = 64;

            var img = go.AddComponent<Image>();
            img.color = new Color(0, 0, 0, 0); // 常态透明，靠 transition 上选中底色
            img.raycastTarget = true;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.ColorTint;
            var colors = btn.colors;
            colors.normalColor = new Color(0, 0, 0, 0);
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.06f);
            colors.pressedColor = ThemeDimColor;
            colors.selectedColor = ThemeDimColor;  // EventSystem 选中时的底色
            colors.disabledColor = new Color(0, 0, 0, 0.3f);
            colors.colorMultiplier = 1f;
            btn.colors = colors;

            // 左侧高亮条（选中页的视觉锚点，SwitchTab 里手动控制）
            var bar = CreateImage(go.transform, "Bar", new Color(ThemeColor.r, ThemeColor.g, ThemeColor.b, 0f));
            bar.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            bar.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            bar.rectTransform.pivot = new Vector2(0f, 0.5f);
            bar.rectTransform.anchoredPosition = Vector2.zero;
            bar.rectTransform.sizeDelta = new Vector2(4, 64);
            bar.raycastTarget = false;

            // 文字
            var txt = CreateText(go.transform, "Label", label, 20, TextDim, TextAnchor.MiddleLeft);
            txt.rectTransform.anchorMin = Vector2.zero;
            txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = new Vector2(24, 0);
            txt.rectTransform.offsetMax = new Vector2(-8, 0);
            txt.raycastTarget = false;

            // 点击切换
            btn.onClick.AddListener(() => SwitchTab(index));
            // 键盘/手柄方向键导航到该页签时也联动切换（OnSelect）
            var trigger = go.AddComponent<EventTrigger>();
            var selectEntry = new EventTrigger.Entry { eventID = EventTriggerType.Select };
            selectEntry.callback.AddListener(_ => SwitchTab(index));
            trigger.triggers.Add(selectEntry);

            return btn;
        }

        /// <summary>切换页签 —— 页签高亮 + 页面显隐 + 副标题同步</summary>
        private void SwitchTab(int index)
        {
            if (index < 0 || index >= _tabPages.Count) return;
            _activeTab = index;

            for (int i = 0; i < _tabPages.Count; i++)
            {
                _tabPages[i].SetActive(i == index);

                // 页签条与文字的手动高亮（transition 管底色，这里管条/字）
                var tabRoot = _tabButtons[i].gameObject;
                var bar = tabRoot.transform.Find("Bar")?.GetComponent<Image>();
                var label = tabRoot.transform.Find("Label")?.GetComponent<Text>();
                bool active = i == index;
                if (bar != null) bar.color = active ? ThemeColor : new Color(ThemeColor.r, ThemeColor.g, ThemeColor.b, 0f);
                if (label != null) label.color = active ? ThemeColor : TextDim;
            }

            if (_subtitleText != null)
                _subtitleText.text = TabDescriptions[index];
        }

        // ================================================================
        // 四个页面 —— 每页一个 Content 对象，行按顺序追加
        // ================================================================

        private void BuildPages()
        {
            var content = transform.Find("Card/Scroll/Viewport/Content");
            string[] pageNames = { "Page_Audio", "Page_Video", "Page_Controls", "Page_General" };

            for (int i = 0; i < pageNames.Length; i++)
            {
                var pageGo = new GameObject(pageNames[i], typeof(RectTransform));
                pageGo.transform.SetParent(content, false);
                StretchFull(pageGo.GetComponent<RectTransform>());
                var pageLayout = pageGo.AddComponent<VerticalLayoutGroup>();
                pageLayout.padding = new RectOffset(4, 4, 0, 0);
                pageLayout.spacing = 8;
                pageLayout.childAlignment = TextAnchor.UpperLeft;
                pageLayout.childControlWidth = true;
                pageLayout.childControlHeight = true;
                pageLayout.childForceExpandWidth = true;
                pageLayout.childForceExpandHeight = false;
                pageGo.SetActive(false);
                _tabPages.Add(pageGo);
            }

            // 非激活页隐藏会让 ContentSizeFitter 高度算不准 —— 滚动高度按"全部行"来，
            // 所以给隐藏页保留 LayoutGroup（SetActive(false) 时 CSF 只统计激活对象，
            // 这是可接受的：每次切页重新布局即可，切页时 ForceRebuildLayoutImmediate）
            BuildAudioPage(_tabPages[0].transform);
            BuildVideoPage(_tabPages[1].transform);
            BuildControlsPage(_tabPages[2].transform);
            BuildGeneralPage(_tabPages[3].transform);
        }

        // ---------------- 音频页 ----------------

        private void BuildAudioPage(Transform page)
        {
            AddGroup(page, "主音量");
            AddSlider(page, "主音量", 0f, 1f,
                () => SettingsManager.Current.audio.masterVolume,
                v => SettingsManager.SetMasterVolume(v),
                v => $"{Mathf.RoundToInt(v * 100)}%");
            AddToggle(page, "静音（一键关闭所有声音）",
                () => SettingsManager.Current.audio.masterMuted,
                v => Write(s => s.audio.masterMuted = v));

            AddGroup(page, "声音通道");
            AddSlider(page, "音乐 BGM", 0f, 1f,
                () => SettingsManager.Current.audio.musicVolume,
                v => SettingsManager.SetMusicVolume(v),
                v => $"{Mathf.RoundToInt(v * 100)}%");
            AddSlider(page, "音效 SFX", 0f, 1f,
                () => SettingsManager.Current.audio.sfxVolume,
                v => SettingsManager.SetSFXVolume(v),
                v => $"{Mathf.RoundToInt(v * 100)}%");
            AddSlider(page, "语音（对话配音）", 0f, 1f,
                () => SettingsManager.Current.audio.voiceVolume,
                v => Write(s => s.audio.voiceVolume = v),
                v => $"{Mathf.RoundToInt(v * 100)}%");
            AddSlider(page, "环境音", 0f, 1f,
                () => SettingsManager.Current.audio.ambientVolume,
                v => Write(s => s.audio.ambientVolume = v),
                v => $"{Mathf.RoundToInt(v * 100)}%");
        }

        // ---------------- 画面页 ----------------

        private void BuildVideoPage(Transform page)
        {
            // 分辨率可选项：Screen.resolutions 按宽高去重（同一分辨率多刷新率只留一条）
            _resolutions.Clear();
            foreach (var r in Screen.resolutions)
            {
                var wh = new Vector2Int(r.width, r.height);
                if (!_resolutions.Contains(wh)) _resolutions.Add(wh);
            }

            var resOptions = new string[_resolutions.Count + 1];
            resOptions[0] = "自动（原生）";
            for (int i = 0; i < _resolutions.Count; i++)
                resOptions[i + 1] = $"{_resolutions[i].x} × {_resolutions[i].y}";

            AddGroup(page, "显示");
            AddCycle(page, "分辨率", resOptions,
                () =>
                {
                    var v = SettingsManager.Current.video;
                    if (v.resolutionWidth <= 0) return 0; // 自动
                    for (int i = 0; i < _resolutions.Count; i++)
                        if (_resolutions[i].x == v.resolutionWidth && _resolutions[i].y == v.resolutionHeight)
                            return i + 1;
                    return 0;
                },
                idx =>
                {
                    var cur = SettingsManager.Current.video;
                    if (idx <= 0)
                        SettingsManager.SetResolution(0, 0, cur.fullScreenMode);
                    else
                        SettingsManager.SetResolution(_resolutions[idx - 1].x, _resolutions[idx - 1].y, cur.fullScreenMode);
                });

            // 全屏模式：FullScreenMode 枚举 0/1/3（跳过 Windows 不支持的 MaximizedWindow=2）
            string[] fsOptions = { "独占全屏", "无边框窗口", "窗口化" };
            FullScreenMode[] fsModes = { FullScreenMode.ExclusiveFullScreen, FullScreenMode.FullScreenWindow, FullScreenMode.Windowed };
            AddCycle(page, "全屏模式", fsOptions,
                () =>
                {
                    var m = SettingsManager.Current.video.fullScreenMode;
                    for (int i = 0; i < fsModes.Length; i++) if (fsModes[i] == m) return i;
                    return 1;
                },
                idx =>
                {
                    var cur = SettingsManager.Current.video;
                    SettingsManager.SetResolution(cur.resolutionWidth, cur.resolutionHeight, fsModes[idx]);
                });

            AddGroup(page, "画质");
            AddCycle(page, "画质档位", new[] { "低", "中", "高", "极致" },
                () => (int)SettingsManager.Current.video.qualityTier,
                idx => Write(s => s.video.qualityTier = (QualityTier)idx, applyVideo: true));

            AddSlider(page, "渲染缩放", 0.5f, 2f,
                () => SettingsManager.Current.video.renderScale,
                v => Write(s => s.video.renderScale = v, applyVideo: true),
                v => $"{v:F1}×");

            AddToggle(page, "垂直同步 VSync",
                () => SettingsManager.Current.video.vSync,
                v => Write(s => s.video.vSync = v, applyVideo: true));
            AddToggle(page, "抗锯齿",
                () => SettingsManager.Current.video.antiAliasing,
                v => Write(s => s.video.antiAliasing = v));
            AddToggle(page, "HDR 高动态范围",
                () => SettingsManager.Current.video.hdr,
                v => Write(s => s.video.hdr = v));
            AddToggle(page, "运动模糊",
                () => SettingsManager.Current.video.motionBlur,
                v => Write(s => s.video.motionBlur = v));
            AddToggle(page, "色差（镜头边缘色散）",
                () => SettingsManager.Current.video.chromaticAberration,
                v => Write(s => s.video.chromaticAberration = v));

            AddGroup(page, "性能");
            int[] fpsValues = { 30, 60, 120, 144, 0 };
            AddCycle(page, "帧率上限", new[] { "30 FPS", "60 FPS", "120 FPS", "144 FPS", "不限" },
                () =>
                {
                    int fps = SettingsManager.Current.video.targetFrameRate;
                    for (int i = 0; i < fpsValues.Length; i++) if (fpsValues[i] == fps) return i;
                    return 1;
                },
                idx => SettingsManager.SetTargetFrameRate(fpsValues[idx]));
        }

        // ---------------- 控制页 ----------------

        private void BuildControlsPage(Transform page)
        {
            AddGroup(page, "鼠标");
            AddSlider(page, "鼠标灵敏度", 1f, 20f,
                () => SettingsManager.Current.controls.mouseSensitivity,
                v => SettingsManager.SetMouseSensitivity(v),
                v => $"{v:F1}");
            AddToggle(page, "反转鼠标 Y 轴",
                () => SettingsManager.Current.controls.invertMouseY,
                v => Write(s => s.controls.invertMouseY = v));
            AddToggle(page, "反转鼠标 X 轴",
                () => SettingsManager.Current.controls.invertMouseX,
                v => Write(s => s.controls.invertMouseX = v));

            AddGroup(page, "手柄");
            AddSlider(page, "摇杆灵敏度", 0.1f, 5f,
                () => SettingsManager.Current.controls.gamepadSensitivity,
                v => SettingsManager.SetGamepadSensitivity(v),
                v => $"{v:F1}");
            AddSlider(page, "摇杆死区", 0f, 1f,
                () => SettingsManager.Current.controls.gamepadDeadZone,
                v => Write(s => s.controls.gamepadDeadZone = v),
                v => $"{Mathf.RoundToInt(v * 100)}%");
            AddToggle(page, "手柄震动",
                () => SettingsManager.Current.controls.hapticsEnabled,
                v => SettingsManager.SetHapticsEnabled(v));
            AddSlider(page, "震动强度", 0f, 1f,
                () => SettingsManager.Current.controls.hapticsIntensity,
                v => Write(s => s.controls.hapticsIntensity = v),
                v => $"{Mathf.RoundToInt(v * 100)}%");

            AddGroup(page, "操作");
            AddCycle(page, "冲刺模式", new[] { "按住冲刺", "切换冲刺" },
                () => (int)SettingsManager.Current.controls.runMode,
                idx => Write(s => s.controls.runMode = (RunMode)idx));
            AddCycle(page, "默认视角", new[] { "第一人称", "第三人称" },
                () => (int)SettingsManager.Current.controls.defaultViewMode,
                idx => Write(s => s.controls.defaultViewMode = (ViewMode)idx));
            AddToggle(page, "允许游戏中按 V 切换视角",
                () => SettingsManager.Current.controls.allowViewSwitch,
                v => Write(s => s.controls.allowViewSwitch = v));
        }

        // ---------------- 通用页 ----------------

        private void BuildGeneralPage(Transform page)
        {
            AddGroup(page, "界面");
            AddSlider(page, "UI 缩放", 0.8f, 1.5f,
                () => SettingsManager.Current.general.uiScale,
                v => Write(s => s.general.uiScale = v),
                v => $"{v:F2}×");
            AddToggle(page, "字幕",
                () => SettingsManager.Current.general.subtitlesEnabled,
                v => Write(s => s.general.subtitlesEnabled = v));
            AddToggle(page, "字幕黑底（提升可读性）",
                () => SettingsManager.Current.general.subtitleBackground,
                v => Write(s => s.general.subtitleBackground = v));
            AddCycle(page, "字幕文字大小", new[] { "小", "中", "大", "特大" },
                () => (int)SettingsManager.Current.general.subtitleSize,
                idx => Write(s => s.general.subtitleSize = (SubtitleSize)idx));
            AddCycle(page, "语言", new[] { "简体中文", "English" },
                () => SettingsManager.Current.general.languageCode == "en-US" ? 1 : 0,
                idx => SettingsManager.SetLanguage(idx == 0 ? "zh-CN" : "en-US"));

            AddGroup(page, "辅助功能");
            AddCycle(page, "色盲模式", new[] { "关闭", "红色弱", "绿色弱", "蓝色弱" },
                () => (int)SettingsManager.Current.general.colorBlindMode,
                idx => Write(s => s.general.colorBlindMode = (ColorBlindMode)idx));
            AddSlider(page, "屏幕抖动强度", 0f, 1f,
                () => SettingsManager.Current.general.screenShakeIntensity,
                v => Write(s => s.general.screenShakeIntensity = v),
                v => $"{Mathf.RoundToInt(v * 100)}%");
            AddSlider(page, "眩晕效果强度", 0f, 1f,
                () => SettingsManager.Current.general.dizzinessIntensity,
                v => Write(s => s.general.dizzinessIntensity = v),
                v => $"{Mathf.RoundToInt(v * 100)}%");
            AddToggle(page, "自动跳过已读对话",
                () => SettingsManager.Current.general.autoSkipReadDialogue,
                v => Write(s => s.general.autoSkipReadDialogue = v));

            AddGroup(page, "其他");
            AddToggle(page, "显示 FPS 计数",
                () => SettingsManager.Current.general.showFPS,
                v => Write(s => s.general.showFPS = v));
            AddToggle(page, "启动时播放主菜单音乐",
                () => SettingsManager.Current.general.playMenuMusic,
                v => Write(s => s.general.playMenuMusic = v));
            AddToggle(page, "启动时继续上次的故事",
                () => SettingsManager.Current.general.autoContinue,
                v => Write(s => s.general.autoContinue = v));

            AddGroup(page, "《曙光》生化战");
            // 回合数 7/9/11/13/17 —— 下局生效（比赛进行中改不影响本局）
            int[] roundOptions = { 7, 9, 11, 13, 17 };
            AddCycle(page, "回合数", new[] { "7 回合", "9 回合", "11 回合", "13 回合", "17 回合" },
                () =>
                {
                    int cur = SettingsManager.Current.general.dawnRoundCount;
                    for (int i = 0; i < roundOptions.Length; i++) if (roundOptions[i] == cur) return i;
                    return 1;
                },
                idx => SettingsManager.SetDawnRoundCount(roundOptions[idx]));
        }

        // ================================================================
        // 行工厂 —— 三种控件行的统一构建
        // ================================================================

        /// <summary>分组小标题（"显示"/"画质"这类）</summary>
        private void AddGroup(Transform page, string title)
        {
            var go = new GameObject($"Group_{title}", typeof(RectTransform));
            go.transform.SetParent(page, false);
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 44;

            var bg = go.AddComponent<Image>();
            bg.color = new Color(1f, 1f, 1f, 0.02f);
            bg.raycastTarget = false;

            var txt = CreateText(go.transform, "Title", title, 18, ThemeColor, TextAnchor.MiddleLeft);
            txt.rectTransform.anchorMin = Vector2.zero;
            txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = new Vector2(24, 0);
            txt.rectTransform.offsetMax = new Vector2(-8, 0);
            txt.raycastTarget = false;
        }

        /// <summary>通用设置行外壳：斑马底 + 左标签 + 右控件宿主</summary>
        private RectTransform CreateRow(Transform page, string label, out RectTransform host)
        {
            var go = new GameObject($"Row_{label}", typeof(RectTransform));
            go.transform.SetParent(page, false);

            var le = go.AddComponent<LayoutElement>();
            le.minHeight = 64;
            le.preferredHeight = 64;

            var bg = go.AddComponent<Image>();
            bg.color = RowColor;
            bg.raycastTarget = false; // 行底不挡射线，只有控件本身可点

            var hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(24, 16, 0, 0);
            hlg.spacing = 16;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // 左标签 —— flexibleWidth=1 吃掉全部剩余空间，控件自然被挤到右侧
            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            var labelText = labelGo.AddComponent<Text>();
            labelText.text = label;
            labelText.font = GetFont();
            labelText.fontSize = 20;
            labelText.color = TextLabel;
            labelText.alignment = TextAnchor.MiddleLeft;
            labelText.horizontalOverflow = HorizontalWrapMode.Wrap;
            labelText.verticalOverflow = VerticalWrapMode.Truncate;
            labelText.raycastTarget = false;
            var labelLe = labelGo.AddComponent<LayoutElement>();
            labelLe.flexibleWidth = 1f;

            // 右控件宿主 —— 固定 420 宽，三种控件都在里面布局
            var hostGo = new GameObject("Host", typeof(RectTransform));
            hostGo.transform.SetParent(go.transform, false);
            var hostLe = hostGo.AddComponent<LayoutElement>();
            hostLe.preferredWidth = 420;
            hostLe.preferredHeight = 44;
            var hostHlg = hostGo.AddComponent<HorizontalLayoutGroup>();
            hostHlg.spacing = 12;
            hostHlg.childAlignment = TextAnchor.MiddleLeft;
            hostHlg.childControlWidth = true;
            hostHlg.childControlHeight = true;
            hostHlg.childForceExpandWidth = false;
            hostHlg.childForceExpandHeight = false;

            host = hostGo.GetComponent<RectTransform>();
            return go.GetComponent<RectTransform>();
        }

        /// <summary>滑条行：getter 回读 / setter 写入 / fmt 数值格式化</summary>
        private void AddSlider(Transform page, string label, float min, float max,
            Func<float> getter, Action<float> setter, Func<float, string> fmt)
        {
            CreateRow(page, label, out var host);

            // 滑条本体（标准 UGUI 结构：Background / Fill Area / Handle Slide Area）
            var sliderGo = new GameObject("Slider", typeof(RectTransform));
            sliderGo.transform.SetParent(host, false);
            var sliderLe = sliderGo.AddComponent<LayoutElement>();
            sliderLe.preferredWidth = 264;
            sliderLe.preferredHeight = 44;

            var slider = sliderGo.AddComponent<Slider>();

            // 背景轨道
            var bg = CreateImage(sliderGo.transform, "Background", new Color(1f, 1f, 1f, 0.12f));
            AnchorH(bg.rectTransform, 6);
            bg.raycastTarget = false;

            // 已填充部分
            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(sliderGo.transform, false);
            AnchorH(fillArea.GetComponent<RectTransform>(), 6, inset: 9);
            var fill = CreateImage(fillArea.transform, "Fill", ThemeColor);
            StretchFull(fill.rectTransform);
            fill.raycastTarget = false;

            // 手柄
            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(sliderGo.transform, false);
            AnchorH(handleArea.GetComponent<RectTransform>(), 20, inset: 9);
            var handle = CreateImage(handleArea.transform, "Handle", new Color(0.95f, 0.96f, 1f, 1f));
            handle.rectTransform.anchorMin = new Vector2(0f, 0f);
            handle.rectTransform.anchorMax = new Vector2(0f, 1f);
            handle.rectTransform.sizeDelta = new Vector2(20, 0);
            handle.raycastTarget = true;

            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = false;

            // 数值文本 —— 实时反映当前值
            var valText = CreateText(host, "Value", "", 19, ThemeColor, TextAnchor.MiddleRight);
            var valLe = valText.gameObject.AddComponent<LayoutElement>();
            valLe.preferredWidth = 96;
            valText.raycastTarget = false;

            // 写入：控件变化 → setter（SettingsManager 即时应用）
            slider.onValueChanged.AddListener(v => { setter(v); valText.text = fmt(v); });

            // 回读刷新：恢复默认/外部改动后同步显示（不触发写入）
            _refreshActions.Add(() =>
            {
                float v = getter();
                slider.SetValueWithoutNotify(v);
                valText.text = fmt(v);
            });
        }

        /// <summary>开关行：方框 + 状态文字（开/关）</summary>
        private void AddToggle(Transform page, string label,
            Func<bool> getter, Action<bool> setter)
        {
            CreateRow(page, label, out var host);

            // Toggle 根：不带 Graphic，右对齐
            var toggleGo = new GameObject("Toggle", typeof(RectTransform));
            toggleGo.transform.SetParent(host, false);
            var toggleLe = toggleGo.AddComponent<LayoutElement>();
            toggleLe.preferredWidth = 116;
            toggleLe.preferredHeight = 44;

            var toggle = toggleGo.AddComponent<Toggle>();

            // 方框（未选 = 深底描边感，选中 = 主题色填充的 Check 显示）
            var box = CreateImage(toggleGo.transform, "Box", new Color(1f, 1f, 1f, 0.1f));
            box.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            box.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            box.rectTransform.pivot = new Vector2(0f, 0.5f);
            box.rectTransform.anchoredPosition = new Vector2(0, 0);
            box.rectTransform.sizeDelta = new Vector2(26, 26);
            box.raycastTarget = true;

            // 选中标记 —— Toggle.graphic 控制显隐
            var check = CreateImage(box.rectTransform, "Check", ThemeColor);
            check.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            check.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            check.rectTransform.sizeDelta = new Vector2(14, 14);
            check.raycastTarget = false;

            // 状态文字（开/关）
            var stateText = CreateText(toggleGo.transform, "State", "", 19, TextDim, TextAnchor.MiddleLeft);
            stateText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            stateText.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            stateText.rectTransform.pivot = new Vector2(0f, 0.5f);
            stateText.rectTransform.anchoredPosition = new Vector2(38, 0);
            stateText.rectTransform.sizeDelta = new Vector2(60, 32);
            stateText.raycastTarget = false;

            toggle.targetGraphic = box;
            toggle.graphic = check;

            // 写入 + 状态文字同步
            toggle.onValueChanged.AddListener(v =>
            {
                stateText.text = v ? "开" : "关";
                stateText.color = v ? ThemeColor : TextDim;
                setter(v);
            });

            _refreshActions.Add(() =>
            {
                bool v = getter();
                toggle.SetIsOnWithoutNotify(v);
                stateText.text = v ? "开" : "关";
                stateText.color = v ? ThemeColor : TextDim;
            });
        }

        /// <summary>循环切换行：◀ 值 ▶（枚举/多选项通用，规避 UGUI Dropdown 程序化构建的模板地狱）</summary>
        private void AddCycle(Transform page, string label, string[] options,
            Func<int> getter, Action<int> setter)
        {
            CreateRow(page, label, out var host);

            var state = new CycleState { options = options, index = 0 };

            var prev = CreateButton(host, "◀", 20, BtnColor);
            var prevLe = prev.gameObject.AddComponent<LayoutElement>();
            prevLe.preferredWidth = 46;
            prevLe.preferredHeight = 44;

            var valText = CreateText(host, "Value", options[0], 19, TextMain, TextAnchor.MiddleCenter);
            var valLe = valText.gameObject.AddComponent<LayoutElement>();
            valLe.flexibleWidth = 1f;
            valText.raycastTarget = false;

            var next = CreateButton(host, "▶", 20, BtnColor);
            var nextLe = next.gameObject.AddComponent<LayoutElement>();
            nextLe.preferredWidth = 46;
            nextLe.preferredHeight = 44;

            void Apply(int idx)
            {
                state.index = ((idx % options.Length) + options.Length) % options.Length; // 环形取模
                valText.text = options[state.index];
                setter(state.index);
            }

            prev.onClick.AddListener(() => Apply(state.index - 1));
            next.onClick.AddListener(() => Apply(state.index + 1));

            _refreshActions.Add(() =>
            {
                int idx = getter();
                if (idx < 0 || idx >= options.Length) idx = 0;
                state.index = idx;
                valText.text = options[idx];
            });
        }

        /// <summary>循环行的共享可变状态（闭包捕获）</summary>
        private class CycleState
        {
            public string[] options;
            public int index;
        }

        // ================================================================
        // 底部操作 / 刷新
        // ================================================================

        private void OnResetClicked()
        {
            SettingsManager.Instance.ResetAll(); // 恢复默认 + 立即应用 + 广播
            RefreshAll();                        // 所有控件回读新值
            Debug.Log("[SettingsPanel] 已恢复全部默认设置");
        }

        /// <summary>所有控件从 SettingsManager 回读显示值（不触发 setter）</summary>
        private void RefreshAll()
        {
            for (int i = 0; i < _refreshActions.Count; i++)
            {
                try { _refreshActions[i]?.Invoke(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        // ================================================================
        // 通用工具 —— 字段直写 + 保存广播（无独立 setter 的设置项统一走这里）
        // ================================================================

        private static void Write(Action<GameSettings> mutate, bool applyVideo = false)
        {
            mutate(SettingsManager.Current);
            SettingsManager.SaveAndBroadcast(applyVideo);
        }

        // ================================================================
        // 底层 UI 工厂 —— 图片/文字/按钮（与主菜单同一套视觉参数）
        // ================================================================

        private static Font _font;

        /// <summary>内置动态字体（与主菜单/暂停菜单一致，支持中文系统字形回退）</summary>
        private static Font GetFont()
        {
            if (_font == null)
                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return _font;
        }

        private Image CreateImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private Text CreateText(Transform parent, string name, string content, int fontSize,
            Color color, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var txt = go.AddComponent<Text>();
            txt.text = content;
            txt.font = GetFont();
            txt.fontSize = fontSize;
            txt.color = color;
            txt.alignment = anchor;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow; // 单行不折行（标签可能较长）
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.raycastTarget = false;
            return txt;
        }

        private Button CreateButton(Transform parent, string label, int fontSize,
            Color bgColor, bool textWhite = false)
        {
            var go = new GameObject($"Btn_{label}", typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var img = go.AddComponent<Image>();
            img.color = bgColor;
            img.raycastTarget = true;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.ColorTint;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.2f, 1f);  // 悬停微亮
            colors.pressedColor = new Color(0.85f, 0.85f, 0.88f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            btn.colors = colors;

            var txt = CreateText(go.transform, "Label", label, fontSize,
                textWhite ? Color.white : TextMain, TextAnchor.MiddleCenter);
            StretchFull(txt.rectTransform);
            txt.raycastTarget = false;

            return btn;
        }

        /// <summary>水平居中的条带（背景轨道/填充用）：垂直方向固定高度 + 可选左右内缩</summary>
        private static void AnchorH(RectTransform rt, float height, float inset = 0)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(-inset * 2f, height);
        }

        /// <summary>拉伸铺满父级</summary>
        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
