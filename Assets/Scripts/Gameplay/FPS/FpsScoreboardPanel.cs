/**
 * FpsScoreboardPanel.cs
 * ------------------------------------------------------
 * Tab 战绩面板 —— FPS 对战模式按住 Tab 查看（CS/CF 风格战绩表）。
 *
 * 分流：UIManager.Update 轮询 Tab 键状态直接 Show/Hide 本面板 ——
 *       完全脱离面板栈（不压栈 HUD、不参与暂停恢复链、不发布暂停事件），
 *       根治"按 Tab/ESC 后游戏卡住"：
 *         ① 旧版走 OpenPanel/ClosePanel 边沿事件，同帧按下+松开会漏掉 KeyUp →
 *            战绩卡永不关闭、HUD 被压栈隐藏；
 *         ② 战绩与暂停菜单在栈内交叉压栈，恢复链错位后 timeScale/HUD 状态错乱。
 *       其他模式 Tab 仍是 JournalPanel（线索笔记），不受影响。
 * 交互：按住显示 / 松开关闭（hold）—— HUD 层非模态，不暂停游戏、不动光标。
 *
 * 数据源：BiochemicalMatchController.GetScoreboard()（玩家 + 全部 BOT 行，
 *       含已阵亡 BOT —— 死亡后战绩行保留到比赛结束）。
 * UI：纯代码构建（AutoBuildUI 范式，与 FpsHudPanel 一致）。
 *       每行是独立容器 GameObject —— 隐藏行只关自己的容器。
 *       （旧版 bug：行单元格直接挂在卡片上，隐藏行时 row[0].transform.parent
 *        == 整张卡片 → SetActive(false) 把表全关 → 只剩全屏遮罩。本版已修。）
 */

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Dawn.UI;

namespace Dawn.Gameplay.FPS
{
    public class FpsScoreboardPanel : UIPanel
    {
        /// <summary>预建行数 —— 玩家 1 + BOT（aiCount 默认 16，留余量到 24）</summary>
        private const int MaxRows = 24;

        // ---- 卡片布局常量（单位 px，坐标从卡片顶/底量）----
        // 17 行（玩家+16 BOT）× RowStep 28 = 476px；表头 86 + 476 = 562 → 卡高 600
        private const float CardW = 760f;
        private const float CardH = 600f;
        private const float TitleH = 46f;     // 标题条高
        private const float HeadH = 32f;      // 列头高
        private const float RowTop = 86f;     // 首行距卡片顶部（= TitleH + HeadH + 8 间隙）
        private const float RowH = 26f;       // 行高（17 行压缩排布）
        private const float RowStep = 28f;    // 行步进（RowH + 2 间隙）

        // ---- 列横向分栏（0~1 相对卡片宽）----
        private static readonly Vector2 ColName = new Vector2(0.04f, 0.52f);
        private static readonly Vector2 ColKills = new Vector2(0.52f, 0.66f);
        private static readonly Vector2 ColDeaths = new Vector2(0.66f, 0.80f);
        private static readonly Vector2 ColState = new Vector2(0.80f, 0.96f);

        private bool _built;
        private BiochemicalMatchBase _match;   // 打开时查找一次缓存
        private Text _titleText;               // 标题（每帧刷新模式/地图/回合信息）

        // 行三件套：容器（独立显隐）/ 底色 / 4 列文本 {名字, 击杀, 死亡, 状态}
        private readonly List<RectTransform> _rowRoots = new List<RectTransform>();
        private readonly List<Image> _rowBgs = new List<Image>();
        private readonly List<Text[]> _rows = new List<Text[]>();

        // ================================================================
        // UIPanel 配置 —— HUD 层不暂停（按住 Tab 查战绩不打断战斗）
        // ================================================================
        protected override void Awake()
        {
            base.Awake();                 // 基类负责 CanvasGroup 兜底
            layer = PanelLayer.HUD;
        }

        protected override void OnPanelOpened()
        {
            if (!_built) { AutoBuildUI(); _built = true; }
            if (_match == null) _match = FindObjectOfType<BiochemicalMatchBase>();

            transform.SetAsLastSibling();   // 盖住 HUD（同 Canvas 靠 sibling 顺序）
            Refresh();
        }

        protected override void OnPanelClosed() { }

        private void Update()
        {
            // 打开期间每帧刷新 —— 击杀/阵亡实时变化，同时置顶防止被顶下去
            if (!IsOpen) return;
            transform.SetAsLastSibling();
            Refresh();
        }

        // ================================================================
        // 数据刷新
        // ================================================================

        private void Refresh()
        {
            // 【2026-12-03 用户需求】标题动态显示 —— 模式 · 地图 · 第X回合（无 match 时退回默认文案）
            if (_titleText != null)
            {
                string modeName = FpsRoomConfig.CurrentMode;
                string mapName = FpsRoomConfig.CurrentMap.name;
                _titleText.text = _match != null
                    ? $"{modeName}  ·  {mapName}  ·  第{_match.currentRound}回合"
                    : "战 绩 表";
            }

            var rows = _match != null ? _match.GetScoreboard() : null;
            int count = rows == null ? 0 : Mathf.Min(rows.Count, MaxRows);

            for (int i = 0; i < _rowRoots.Count; i++)
            {
                bool active = i < count;
                // 只开关"行容器"自己 —— 卡片/表头永远不动
                // （旧版这里写的是 row[0].transform.parent == 卡片，把整张表关了）
                _rowRoots[i].gameObject.SetActive(active);
                if (!active) continue;

                var r = rows[i];
                var row = _rows[i];
                row[0].text = (r.isPlayer ? "▶ " : "") + r.name;
                row[1].text = r.kills.ToString();
                row[2].text = r.deaths.ToString();
                // 【2026-11 状态口径】真死亡（人类阵亡/感染体被近战处决）优先"阵亡"，
                // 只有还在场上作战的感染体才显示"感染"
                row[3].text = r.dead ? "阵亡" : r.infected ? "感染" : r.alive ? "存活" : "阵亡";

                // CS/CF 式配色：交替底色 / 玩家行金底金字 / 感染行红底红字（人尸区分）/ 阵亡行灰暗
                Color bg, fg;
                if (r.dead || !r.alive)
                {
                    bg = new Color(0.10f, 0.10f, 0.11f);
                    fg = new Color(0.52f, 0.52f, 0.56f);
                }
                else if (r.infected)
                {
                    bg = new Color(0.30f, 0.10f, 0.10f);
                    fg = new Color(1f, 0.45f, 0.45f);
                }
                else if (r.isPlayer)
                {
                    bg = new Color(0.26f, 0.21f, 0.09f);
                    fg = new Color(1f, 0.85f, 0.4f);
                }
                else
                {
                    bg = (i % 2 == 0) ? new Color(0.125f, 0.135f, 0.165f)
                                      : new Color(0.095f, 0.10f, 0.13f);
                    fg = new Color(0.88f, 0.91f, 0.96f);
                }
                _rowBgs[i].color = bg;
                for (int c = 0; c < 4; c++) row[c].color = fg;

                // 状态列单独着色：存活绿 / 感染亮红 / 阵亡灰（一眼分清三种状态）
                row[3].color = r.dead ? new Color(0.6f, 0.6f, 0.64f)
                    : r.infected ? new Color(1f, 0.45f, 0.45f)
                    : r.alive ? new Color(0.45f, 0.85f, 0.55f)
                    : new Color(0.6f, 0.6f, 0.64f);
            }
        }

        // ================================================================
        // UI 构建
        // ================================================================

        private void AutoBuildUI()
        {
            // 半透明全屏底（压暗战斗画面）—— 只挡渲染不挡点击（面板纯键盘交互）
            var bg = MakeRect("Bg", transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var bgImg = bg.gameObject.AddComponent<Image>();
            bgImg.color = new Color(0.03f, 0.04f, 0.06f, 0.72f);
            bgImg.raycastTarget = false;

            // 中央卡片
            var card = MakeRect("Card", transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(CardW, CardH), Vector2.zero);
            var cardImg = card.gameObject.AddComponent<Image>();
            cardImg.color = new Color(0.075f, 0.085f, 0.11f, 0.97f);
            cardImg.raycastTarget = false;

            // ---- 标题条（CS/CF 式蓝色横条 + 底部高亮线）----
            var titleBar = MakeRect("TitleBar", card, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            SetAnchors(titleBar, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -TitleH), new Vector2(0f, 0f));
            var titleBarImg = titleBar.gameObject.AddComponent<Image>();
            titleBarImg.color = new Color(0.11f, 0.24f, 0.42f, 0.97f);
            titleBarImg.raycastTarget = false;

            var accent = MakeRect("Accent", titleBar, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            SetAnchors(accent, new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(0f, -3f), new Vector2(0f, 0f));
            var accentImg = accent.gameObject.AddComponent<Image>();
            accentImg.color = new Color(0.32f, 0.58f, 1f, 0.9f);
            accentImg.raycastTarget = false;

            var title = MakeText(titleBar, "Title", 26, Color.white, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            SetAnchors(title.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(16f, 0f), new Vector2(-220f, 0f));
            title.text = "战 绩 表";
            _titleText = title;

            var hint = MakeText(titleBar, "Hint", 16, new Color(0.72f, 0.82f, 0.95f), TextAnchor.MiddleRight);
            SetAnchors(hint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(0f, 0f), new Vector2(-16f, 0f));
            hint.text = "松开 TAB 关闭";

            // ---- 列头条 ----
            var headBar = MakeRect("HeadBar", card, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            SetAnchors(headBar, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -(TitleH + HeadH)), new Vector2(0f, -TitleH));
            var headBarImg = headBar.gameObject.AddComponent<Image>();
            headBarImg.color = new Color(0.15f, 0.17f, 0.22f, 1f);
            headBarImg.raycastTarget = false;

            Color headFg = new Color(0.72f, 0.76f, 0.85f);
            MakeColText(headBar, "H_Name", "名 称", ColName, TextAnchor.MiddleLeft, 14f, headFg, true);
            MakeColText(headBar, "H_Kills", "击杀", ColKills, TextAnchor.MiddleCenter, 0f, headFg, true);
            MakeColText(headBar, "H_Deaths", "死亡", ColDeaths, TextAnchor.MiddleCenter, 0f, headFg, true);
            MakeColText(headBar, "H_State", "状态", ColState, TextAnchor.MiddleCenter, 0f, headFg, true);

            // ---- 数据行（预建复用；每行独立容器）----
            for (int i = 0; i < MaxRows; i++)
            {
                float top = RowTop + i * RowStep;   // 行顶距卡片顶部

                var root = MakeRect($"Row{i}", card, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                SetAnchors(root, new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(0f, -(top + RowH)), new Vector2(0f, -top));

                var rowBg = root.gameObject.AddComponent<Image>();
                rowBg.color = (i % 2 == 0) ? new Color(0.125f, 0.135f, 0.165f)
                                           : new Color(0.095f, 0.10f, 0.13f);
                rowBg.raycastTarget = false;

                var row = new Text[4];
                row[0] = MakeColText(root, "Name", "", ColName, TextAnchor.MiddleLeft, 14f, Color.white, false);
                row[1] = MakeColText(root, "Kills", "", ColKills, TextAnchor.MiddleCenter, 0f, Color.white, false);
                row[2] = MakeColText(root, "Deaths", "", ColDeaths, TextAnchor.MiddleCenter, 0f, Color.white, false);
                row[3] = MakeColText(root, "State", "", ColState, TextAnchor.MiddleCenter, 0f, Color.white, false);

                _rowRoots.Add(root);
                _rowBgs.Add(rowBg);
                _rows.Add(row);
            }
        }

        /// <summary>建一个列单元格文本（锚定父级横向分栏、纵向全高居中）</summary>
        private Text MakeColText(Transform parent, string colName, string content,
            Vector2 colRange, TextAnchor align, float leftPad, Color color, bool bold)
        {
            var t = MakeText(parent, colName, bold ? 16 : 18, color, align);
            if (bold) t.fontStyle = FontStyle.Bold;
            t.text = content;
            SetAnchors(t.rectTransform, new Vector2(colRange.x, 0f), new Vector2(colRange.y, 1f),
                new Vector2(leftPad, 0f), new Vector2(0f, 0f));
            return t;
        }

        private Text MakeText(Transform parent, string name, int fontSize, Color color, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            return t;
        }

        private RectTransform MakeRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 sizeDelta, Vector2 anchoredPos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = anchoredPos;
            return rt;
        }

        private void SetAnchors(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }
    }
}
