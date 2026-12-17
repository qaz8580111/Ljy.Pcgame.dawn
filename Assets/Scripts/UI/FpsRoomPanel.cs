/**
 * FpsRoomPanel.cs
 * ------------------------------------------------------
 * 【2026-11】FPS 房间界面（单机版，无联网）
 *
 * 流程：故事选择点《曙光》（gameplayMode=FPS）→ 打开本房间面板 →
 *       下拉选择 地图/模式/赛制/每回合时间/感染倒计时/阵营/是否加BOT/BOT数量/难度 →
 *       点「开始游戏」→ 写入 FpsRoomConfig → GameManager.StartGame(storyId)
 *
 * 全部为下拉选择：点“值”按钮弹出选项列表，选中即生效。
 * 纯代码构建 UGUI（LegacyRuntime.ttf），零预制体依赖。
 */

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Dawn.Core;            // GameManager
using Dawn.Gameplay.FPS;    // FpsRoomConfig

namespace Dawn.UI
{
    public class FpsRoomPanel : UIPanel
    {
        /// <summary>由故事选择面板写入 —— 本次要开始的故事 id（FPS 故事）</summary>
        public static string PendingStoryId;

        private bool _built;
        private Button _startBtn;
        private readonly List<Action> _refreshers = new List<Action>();

        private GameObject _popup;          // 当前打开的下拉列表
        private GameObject _popupBlocker;   // 点击空白关闭下拉的透明遮罩

        protected override void Awake()
        {
            base.Awake();
            layer = PanelLayer.MainMenu;
        }

        protected override void OnPanelOpened()
        {
            if (!_built) { BuildUI(); _built = true; }
            ClosePopup();
            RefreshAll();
            if (EventSystem.current != null && _startBtn != null) _startBtn.Select();
        }

        protected override void OnPanelClosed()
        {
            ClosePopup();   // 关面板时收掉下拉
        }

        // ================================================================
        // UI 构建
        // ================================================================

        private void BuildUI()
        {
            var bg = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(transform, false);
            StretchFull(bg.GetComponent<RectTransform>());
            bg.GetComponent<Image>().color = new Color(0.03f, 0.04f, 0.06f, 0.96f);
            bg.transform.SetAsFirstSibling();

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(transform, false);
            var trt = titleGo.GetComponent<RectTransform>();
            trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0.90f);
            trt.sizeDelta = new Vector2(900, 60);
            trt.anchoredPosition = Vector2.zero;
            var title = titleGo.GetComponent<Text>();
            title.text = "曙光 — 房间设置";
            title.alignment = TextAnchor.MiddleCenter;
            title.fontSize = 36;
            title.color = Color.white;
            title.font = Font();

            // ---- 下拉设置行 ----
            // 【2026-12-16】地图按模式过滤：下拉序号 ≠ Maps 全局索引，必须用 SelectAllowedMap 映射
            CreateDropdownRow(0, "地图",
                () => FpsRoomConfig.AllowedMapNames(FpsRoomConfig.CurrentMode),
                () => FpsRoomConfig.CurrentAllowedMapSlot,
                i => FpsRoomConfig.SelectAllowedMap(FpsRoomConfig.CurrentMode, i));

            CreateDropdownRow(1, "模式",
                () => FpsRoomConfig.Modes, () => FpsRoomConfig.ModeIndex,
                i =>
                {
                    FpsRoomConfig.ModeIndex = i;
                    FpsRoomConfig.NormalizeMapSelectionForMode();
                });

            CreateDropdownRow(2, "赛制（先赢回合数）",
                () => Labels(FpsRoomConfig.RoundChoices, "回合"), () => FpsRoomConfig.RoundIndex, i => FpsRoomConfig.RoundIndex = i);

            CreateDropdownRow(3, "每回合时间",
                () => LabelsF(FpsRoomConfig.BattleChoices, "秒"), () => FpsRoomConfig.BattleIndex, i => FpsRoomConfig.BattleIndex = i);

            CreateDropdownRow(4, "感染倒计时",
                () => LabelsF(FpsRoomConfig.WarmupChoices, "秒"), () => FpsRoomConfig.WarmupIndex, i => FpsRoomConfig.WarmupIndex = i);

            CreateDropdownRow(5, "阵营",
                () => new[] { "人类", "随机" }, () => FpsRoomConfig.FactionRandom ? 1 : 0,
                i => FpsRoomConfig.FactionRandom = (i == 1));

            CreateDropdownRow(6, "添加 BOT",
                () => new[] { "否", "是" }, () => FpsRoomConfig.AddBots ? 1 : 0,
                i => FpsRoomConfig.AddBots = (i == 1));

            CreateDropdownRow(7, "BOT 数量",
                () => Labels(FpsRoomConfig.BotChoices, "个"), () => FpsRoomConfig.BotIndex,
                i => FpsRoomConfig.BotIndex = i);

            CreateDropdownRow(8, "难度",
                () => FpsRoomConfig.ProfileNames, () => FpsRoomConfig.ProfileIndex, i => FpsRoomConfig.ProfileIndex = i);

            // ---- 底部按钮 ----
            _startBtn = MakeButton("开始游戏", new Color(0.12f, 0.48f, 0.20f, 1f),
                new Vector2(0.5f, 0.09f), new Vector2(-150f, 0f), new Vector2(280f, 60f));
            _startBtn.onClick.AddListener(OnStartClicked);

            var backBtn = MakeButton("返回", new Color(0.18f, 0.19f, 0.23f, 1f),
                new Vector2(0.5f, 0.09f), new Vector2(160f, 0f), new Vector2(180f, 60f));
            backBtn.onClick.AddListener(() => { ClosePopup(); UIManager.Instance.ClosePanel(); });

            if (EventSystem.current != null)
            {
                _startBtn.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = backBtn, selectOnDown = backBtn };
                backBtn.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = _startBtn, selectOnDown = _startBtn };
            }
        }

        /// <summary>一行的下拉控件：左侧标签 + 右侧“值”按钮（点击弹出选项列表）</summary>
        private void CreateDropdownRow(int index, string label,
            Func<string[]> options, Func<int> selected, Action<int> pick)
        {
            float y = 0.80f - index * 0.072f;

            var row = new GameObject("Row_" + index, typeof(RectTransform), typeof(Image));
            row.transform.SetParent(transform, false);
            var rt = row.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, y);
            rt.sizeDelta = new Vector2(760, 52);
            rt.anchoredPosition = Vector2.zero;
            row.GetComponent<Image>().color = new Color(0.10f, 0.11f, 0.14f, 0.92f);

            var lbl = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lbl.transform.SetParent(row.transform, false);
            var lrt = lbl.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(1f, 1f);
            lrt.offsetMin = new Vector2(20f, 0f); lrt.offsetMax = new Vector2(-280f, 0f);
            var lt = lbl.GetComponent<Text>();
            lt.text = label; lt.fontSize = 22; lt.color = new Color(0.85f, 0.88f, 0.95f);
            lt.alignment = TextAnchor.MiddleLeft; lt.font = Font(); lt.raycastTarget = false;

            var bgo = new GameObject("ValueBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            bgo.transform.SetParent(row.transform, false);
            var brt = bgo.GetComponent<RectTransform>();
            brt.anchorMin = brt.anchorMax = new Vector2(1f, 0.5f);
            brt.pivot = new Vector2(1f, 0.5f);
            brt.sizeDelta = new Vector2(240f, 40f);
            brt.anchoredPosition = new Vector2(-16f, 0f);
            bgo.GetComponent<Image>().color = new Color(0.16f, 0.20f, 0.28f, 1f);
            var btn = bgo.GetComponent<Button>();

            var vtext = MakeText(bgo.transform, "", 20, Color.white, TextAnchor.MiddleCenter);

            // 值文本刷新
            _refreshers.Add(() =>
            {
                var opts = options();
                int sel = FpsRoomConfig.ClampIdx(selected(), opts.Length);
                if (vtext != null) vtext.text = opts.Length > 0 ? opts[sel] + "  ▾" : "—";
            });

            // 点击弹出下拉
            btn.onClick.AddListener(() =>
            {
                if (_popup != null) { ClosePopup(); return; }   // 再点一次收起
                OpenPopup(brt, options(), FpsRoomConfig.ClampIdx(selected(), options().Length), i =>
                {
                    pick(i);
                });
            });
        }

        // ================================================================
        // 下拉弹层
        // ================================================================

        private void OpenPopup(RectTransform anchorBtn, string[] options, int selected, Action<int> onPick)
        {
            ClosePopup();
            if (options == null || options.Length == 0) return;

            // 透明遮罩 —— 点空白收起下拉
            _popupBlocker = new GameObject("PopupBlocker", typeof(RectTransform), typeof(Image));
            _popupBlocker.transform.SetParent(transform, false);
            StretchFull(_popupBlocker.GetComponent<RectTransform>());
            var bimg = _popupBlocker.GetComponent<Image>();
            bimg.color = new Color(0f, 0f, 0f, 0.001f);
            bimg.raycastTarget = true;
            var bbtn = _popupBlocker.AddComponent<Button>();
            bbtn.transition = Selectable.Transition.None;
            bbtn.onClick.AddListener(ClosePopup);
            _popupBlocker.transform.SetAsLastSibling();

            const float itemH = 34f;
            float h = options.Length * itemH;

            _popup = new GameObject("Popup", typeof(RectTransform), typeof(Image));
            _popup.transform.SetParent(transform, false);
            var prt = _popup.GetComponent<RectTransform>();
            prt.sizeDelta = new Vector2(240f, h);

            // 靠上就往下弹，靠下就往上弹，避免超出屏幕
            bool openDown = anchorBtn.position.y > Screen.height * 0.42f;
            prt.pivot = new Vector2(1f, openDown ? 1f : 0f);
            prt.position = anchorBtn.position;
            _popup.GetComponent<Image>().color = new Color(0.10f, 0.12f, 0.16f, 0.99f);

            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                var og = new GameObject("Opt" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                og.transform.SetParent(_popup.transform, false);
                var ort = og.GetComponent<RectTransform>();
                float anchorY = openDown ? 1f : 0f;
                ort.anchorMin = new Vector2(0f, anchorY);
                ort.anchorMax = new Vector2(1f, anchorY);
                ort.pivot = new Vector2(0.5f, anchorY);
                ort.sizeDelta = new Vector2(0f, itemH);
                ort.anchoredPosition = new Vector2(0f, openDown ? -i * itemH : i * itemH);

                og.GetComponent<Image>().color = (i == selected)
                    ? new Color(0.20f, 0.42f, 0.30f, 1f)
                    : new Color(0.14f, 0.16f, 0.20f, 1f);
                MakeText(og.transform, options[i], 18, Color.white, TextAnchor.MiddleCenter);

                og.GetComponent<Button>().onClick.AddListener(() =>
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
            if (_popup != null) { Destroy(_popup); _popup = null; }
            if (_popupBlocker != null) { Destroy(_popupBlocker); _popupBlocker = null; }
        }

        // ================================================================
        // 工具
        // ================================================================

        private void RefreshAll()
        {
            for (int i = 0; i < _refreshers.Count; i++) _refreshers[i]();
        }

        private void OnStartClicked()
        {
            if (PendingStoryId != GameManager.DawnStoryId)
            {
                Debug.LogError("[FpsRoom] 缺少有效的《曙光》条目，无法开始");
                return;
            }

            ClosePopup();
            FpsRoomConfig.NormalizeMapSelectionForMode();   // 兜底：防止静态字段被外部改出非法组合
            Debug.Log($"[FpsRoom] 开始游戏 —— 地图={FpsRoomConfig.CurrentMap.name} 模式={FpsRoomConfig.CurrentMode} " +
                      $"赛制={FpsRoomConfig.Rounds}回合 每回合{FpsRoomConfig.BattleDuration:0}s " +
                      $"热身{FpsRoomConfig.WarmupDuration:0}s BOT={FpsRoomConfig.AiCount} " +
                      $"母体={FpsRoomConfig.MotherCount} 难度={FpsRoomConfig.ProfileName} " +
                      $"阵营={(FpsRoomConfig.FactionRandom ? "随机" : "人类")}");

            UIManager.Instance.ClearAll();
            GameManager.Instance.StartGame(PendingStoryId);
        }

        private static string[] MapNames()
        {
            var names = new string[FpsRoomConfig.Maps.Length];
            for (int i = 0; i < names.Length; i++) names[i] = FpsRoomConfig.Maps[i].name;
            return names;
        }

        private static string[] Labels(int[] vals, string unit)
        {
            var a = new string[vals.Length];
            for (int i = 0; i < vals.Length; i++) a[i] = $"{vals[i]} {unit}";
            return a;
        }

        private static string[] LabelsF(float[] vals, string unit)
        {
            var a = new string[vals.Length];
            for (int i = 0; i < vals.Length; i++) a[i] = $"{vals[i]:0} {unit}";
            return a;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        private static Text MakeText(Transform parent, string content, int size, Color color, TextAnchor anchor)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            StretchFull(rt);
            var t = go.GetComponent<Text>();
            t.text = content; t.fontSize = size; t.color = color; t.alignment = anchor;
            t.font = Font(); t.raycastTarget = false;
            return t;
        }

        private Button MakeButton(string text, Color color, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject("Btn_" + text, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            go.GetComponent<Image>().color = color;
            MakeText(go.transform, text, 24, Color.white, TextAnchor.MiddleCenter);
            return go.GetComponent<Button>();
        }

        private static Font Font() => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }
}
