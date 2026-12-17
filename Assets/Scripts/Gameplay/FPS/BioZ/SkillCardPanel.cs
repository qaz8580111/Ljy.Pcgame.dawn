/**
 * SkillCardPanel.cs (BioZCardUI)
 * ------------------------------------------------------
 * 变异技能三选一卡牌 UI —— 升级时暂停时间弹出（PRD v1.0 §6 / v1.1：单机无倒计时）
 *
 * 交互：鼠标点击卡牌 或 按 1/2/3；满能量按 X Reroll 一次（v1.0 §4.3）。
 * 实现：纯代码构建独立 Canvas（sortingOrder 高于 HUD），不依赖任何预制体 ——
 * 与本项目"故事包自包含、拷代码即拷方案"的惯例一致。
 *
 * timeScale=0 冻结全场逻辑；本面板自己的输入读 unscaled 事件（GetKeyDown 不受影响）。
 */

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Dawn.Core;   // CursorManager —— 全局光标仲裁

namespace Dawn.Gameplay.FPS
{
    public class BioZCardUI : MonoBehaviour
    {
        /// <summary>卡牌界面打开中 —— 玩家控制器据此跳过输入消费/光标重锁</summary>
        public static bool IsOpen { get; private set; }

        static BioZCardUI _inst;

        Canvas _canvas;
        Text _titleText;
        Text _energyText;
        readonly GameObject[] _cards = new GameObject[3];
        readonly Text[] _cardName = new Text[3];
        readonly Text[] _cardDesc = new Text[3];
        readonly Text[] _cardRarity = new Text[3];

        BioZProgression _prog;
        MutationSkillDef?[] _options = new MutationSkillDef?[3];
        Action<MutationSkillDef> _onPicked;
        bool _rerollUsed;

        // ================================================================
        // 入口
        // ================================================================

        public static void OpenForPlayer(MutationSkillDef?[] options, Action<MutationSkillDef> onPicked)
        {
            // 玩家升级入口 —— prog 由调用方经 OpenFor 传入；这里保留兼容签名
            OpenFor(null, options, onPicked);
        }

        /// <summary>打开三选一（prog 用于 Reroll 扣能量，可 null）</summary>
        public static void OpenFor(BioZProgression prog, MutationSkillDef?[] options, Action<MutationSkillDef> onPicked)
        {
            if (_inst == null)
            {
                var go = new GameObject("BioZ_CardUI");
                _inst = go.AddComponent<BioZCardUI>();
                DontDestroyOnLoad(go);   // 跨回合重建场景不闪断
            }
            _inst.Show(prog, options, onPicked);
        }

        void Show(BioZProgression prog, MutationSkillDef?[] options, Action<MutationSkillDef> onPicked)
        {
            _prog = prog;
            _options = options;
            _onPicked = onPicked;
            _rerollUsed = false;

            if (_canvas == null) BuildLayout();
            for (int i = 0; i < 3; i++)
            {
                _cards[i].SetActive(options != null && i < options.Length && options[i].HasValue);
                if (options != null && i < options.Length && options[i].HasValue)
                {
                    var def = options[i].Value;
                    // 【2026-12-06 用户需求】技能不再用稀有度颜色区分 —— 统一白色。
                    _cardName[i].text = def.name;
                    _cardName[i].color = Color.white;
                    // 数值型技能显示「当前值 / 最大值」，能力型显示「学会即满」
                    string valueText = BioZProgression.SkillValueText(def, _prog != null ? _prog.Level : 1);
                    _cardDesc[i].text = def.desc + "\n" + valueText;
                    // 【2026-12-06】技能稀有度已删除 —— 不再显示普通/稀有/史诗
                    _cardRarity[i].text = "";
                    var border = _cards[i].transform.Find("Border").GetComponent<Image>();
                    border.color = new Color(0.72f, 0.72f, 0.72f, 0.9f);
                }
            }
            RefreshEnergyText();

            gameObject.SetActive(true);
            Time.timeScale = 0f;
            CursorManager.PushUnlock(this);
            IsOpen = true;
        }

        void RefreshEnergyText()
        {
            if (_energyText == null) return;
            bool canReroll = _prog != null && _prog.EnergyFull && !_rerollUsed;
            _energyText.text = canReroll
                ? "能量已满 —— 按 X 重抽三选一"
                : _rerollUsed ? "本局已 Reroll" : $"能量 {(_prog != null ? Mathf.CeilToInt(_prog.Energy) : 0)}/100";
            _energyText.color = canReroll ? new Color(1f, 0.85f, 0.2f) : new Color(0.75f, 0.75f, 0.75f);
        }

        // ================================================================
        // 布局（一次性构建，重复 Show 只换文案）
        // ================================================================

        void BuildLayout()
        {
            var go = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            _canvas = go.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 200;   // 压过 HUD/暂停菜单
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            // 半透明遮罩（PRD：进化界面半透明遮罩）
            var mask = CreateImage(go.transform, "Mask", new Vector2(0, 0), new Vector2(1, 1),
                Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.62f));
            mask.raycastTarget = true;   // 吃掉穿帮点击

            _titleText = CreateText(go.transform, "Title", "变异进化 —— 选择一项强化", 44,
                new Vector2(0.5f, 0.86f), new Vector2(700, 60), Color.white);
            CreateText(go.transform, "Hint", "点击卡牌或按 1 / 2 / 3 选择", 22,
                new Vector2(0.5f, 0.79f), new Vector2(600, 34), new Color(1f, 1f, 1f, 0.65f));
            _energyText = CreateText(go.transform, "Energy", "", 22,
                new Vector2(0.5f, 0.16f), new Vector2(600, 34), Color.white);

            // 三张卡（居中横排 300×420，间距 40）
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * 340f;
                var card = new GameObject($"Card{i}", typeof(RectTransform)).GetComponent<RectTransform>();
                card.SetParent(go.transform, false);
                card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
                card.anchoredPosition = new Vector2(x, 20f);
                card.sizeDelta = new Vector2(300f, 420f);
                _cards[i] = card.gameObject;

                var bg = card.gameObject.AddComponent<Image>();
                bg.color = new Color(0.09f, 0.1f, 0.13f, 0.97f);
                bg.raycastTarget = true;

                var borderRect = new GameObject("Border", typeof(RectTransform)).GetComponent<RectTransform>();
                borderRect.SetParent(card, false);
                borderRect.anchorMin = Vector2.zero; borderRect.anchorMax = Vector2.one;
                borderRect.offsetMin = new Vector2(3, 3); borderRect.offsetMax = new Vector2(-3, -3);
                var border = borderRect.gameObject.AddComponent<Image>();
                border.color = Color.white;
                border.raycastTarget = false;
                // 描边 = 外框图 + 内缩深色盖层镂空（无 shader 依赖的土办法）
                var innerRect = new GameObject("Inner", typeof(RectTransform)).GetComponent<RectTransform>();
                innerRect.SetParent(card, false);
                innerRect.anchorMin = Vector2.zero; innerRect.anchorMax = Vector2.one;
                innerRect.offsetMin = new Vector2(8, 8); innerRect.offsetMax = new Vector2(-8, -8);
                var inner = innerRect.gameObject.AddComponent<Image>();
                inner.color = new Color(0.09f, 0.1f, 0.13f, 1f);
                inner.raycastTarget = false;

                _cardRarity[i] = CreateText(card, "Rarity", "", 24, new Vector2(0.5f, 0.9f),
                    new Vector2(260, 36), Color.white);
                _cardName[i] = CreateText(card, "Name", "", 36, new Vector2(0.5f, 0.76f),
                    new Vector2(260, 48), Color.white);
                _cardDesc[i] = CreateText(card, "Desc", "", 20, new Vector2(0.5f, 0.52f),
                    new Vector2(240, 150), new Color(0.85f, 0.87f, 0.9f));
                _cardDesc[i].alignment = TextAnchor.UpperCenter;
                CreateText(card, "Key", (i + 1).ToString(), 30, new Vector2(0.5f, 0.1f),
                    new Vector2(80, 44), new Color(1f, 1f, 1f, 0.55f));

                int idx = i;   // 闭包捕获
                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = bg;
                btn.onClick.AddListener(() => Pick(idx));
            }

            // EventSystem（点击必需；UIManager 已建则不重复）
            if (FindObjectOfType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.transform.SetParent(transform, false);
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }
        }

        internal static Image CreateImage(Transform parent, string name, Vector2 aMin, Vector2 aMax,
            Vector2 offMin, Vector2 offMax, Color color)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = aMin; rect.anchorMax = aMax;
            rect.offsetMin = offMin; rect.offsetMax = offMax;
            var img = rect.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        internal static Text CreateText(Transform parent, string name, string content, int size,
            Vector2 anchor, Vector2 size2, Color color)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size2;
            // anchor 语义：屏幕锚点（0.5,0.5=中心）
            rect.anchorMin = rect.anchorMax = anchor;
            var t = rect.gameObject.AddComponent<Text>();
            t.text = content;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        // ================================================================
        // 选择 / 关闭
        // ================================================================

        /// <summary>回合重建等异常路径强制收场 —— 保证 timeScale 一定恢复 1</summary>
        public static void ForceClose()
        {
            if (!IsOpen) return;
            if (_inst != null) _inst.gameObject.SetActive(false);
            IsOpen = false;
            Time.timeScale = 1f;
            if (_inst != null) CursorManager.PopUnlock(_inst);
        }

        void Pick(int idx)
        {
            if (!IsOpen || _options == null || idx >= _options.Length) return;
            if (!_options[idx].HasValue) return;
            Close(_options[idx].Value);
        }

        void Close(MutationSkillDef picked)
        {
            IsOpen = false;
            Time.timeScale = 1f;
            gameObject.SetActive(false);
            // 归还光标解锁申请 —— 锁回与否由 CursorManager 按游玩状态统一决定
            CursorManager.PopUnlock(this);
            _onPicked?.Invoke(picked);
        }

        void Update()
        {
            if (!IsOpen) return;
            if (Input.GetKeyDown(KeyCode.Alpha1)) Pick(0);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) Pick(1);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) Pick(2);
            else if (Input.GetKeyDown(KeyCode.X)) TryReroll();
        }

        void TryReroll()
        {
            if (_rerollUsed || _prog == null) return;
            var fresh = _prog.Reroll();
            if (fresh == null) return;   // 能量不足
            _rerollUsed = true;
            _options = fresh;
            Show(_prog, _options, _onPicked);   // 重刷卡面（Show 内部重设 timeScale=0 无害）
            _energyText.text = "本局已 Reroll";
            _energyText.color = new Color(0.75f, 0.75f, 0.75f);
        }
    }

    // ================================================================
    // BioZSkillHub —— 技能面板（2026-11 改造：纯查看，O 键开关）
    //
    // 技能点的消费不再经过面板（无三选一、无选择弹窗）：
    //   数字5 → 直接随机学一个尚未获取的技能；P → 直接随机进化一项未满层可叠被动。
    //   本面板只负责"看"：已学技能清单（稀有度/层数/主动按键与冷却）+ 技能点余额。
    // 关闭：再按 O / 0 / ESC（无关闭按钮）；【2026-12-06】面板不暂停游戏，世界照常进行。
    // ================================================================

    public class BioZSkillHub : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        static BioZSkillHub _inst;

        /// <summary>关闭发生的帧 —— 玩家控制器同帧不再重开（O 键开/关竞态防护）</summary>
        public static int LastClosedFrame { get; private set; } = -1;

        /// <summary>ESC 被本面板消费的帧 —— UIManager 据此同帧不弹暂停菜单</summary>
        public static int EscConsumedFrame { get; private set; } = -1;

        BioZProgression _prog;
        Text _pointsText;
        Text _hintText;
        RectTransform _listRoot;     // 技能清单（每次 Show / 翻页重建）
        int _page;                   // 当前页（0 起）
        float _learnRepeatAt;        // 【2026-12-06】长按 5 连续学技能 —— 下一次触发时刻
        const int RowsPerCol = 9;    // 每列行数（3 列 → 每页 27 项；标题缩字后腾出更多行）
        const int Cols = 3;          // 列数（2026-11：2 列太挤，名称与描述重叠）

        /// <summary>O 键语义：开 → 关，关 → 开</summary>
        public static void Toggle(BioZProgression prog)
        {
            if (IsOpen) { ForceClose(); return; }
            if (prog == null || BioZCardUI.IsOpen) return;
            if (_inst == null)
            {
                var go = new GameObject("BioZ_SkillHub");
                _inst = go.AddComponent<BioZSkillHub>();
                DontDestroyOnLoad(go);   // 与卡牌同口径：跨回合重建不闪断
            }
            _inst.Show(prog);
        }

        /// <summary>强制收场 —— 关闭面板（O 面板不冻结时间，这里不做 timeScale 恢复）</summary>
        public static void ForceClose()
        {
            if (!IsOpen) return;
            if (_inst != null) _inst.gameObject.SetActive(false);
            IsOpen = false;
            LastClosedFrame = Time.frameCount;
            if (_inst != null) CursorManager.PopUnlock(_inst);
        }

        /// <summary>
        /// 【2026-12-06 卡顿优化】首次按 O 才 BuildLayout（Canvas + 技能清单大量中文 Text）——
        /// 加载遮罩期间预建并渲染一帧。不置 IsOpen / 不动 timeScale / 不动光标。
        /// </summary>
        public static IEnumerator PrewarmRoutine(BioZProgression prog)
        {
            if (IsOpen || prog == null) yield break;
            if (_inst == null)
            {
                var go = new GameObject("BioZ_SkillHub");
                _inst = go.AddComponent<BioZSkillHub>();
                DontDestroyOnLoad(go);
            }

            _inst._prog = prog;
            _inst._page = 0;
            if (_inst._pointsText == null) _inst.BuildLayout();
            _inst.RefreshPointsText();
            _inst.RebuildList();
            _inst.gameObject.SetActive(true);
            yield return null;   // 渲染一帧 —— 中文字体图集在这里生成
            _inst.gameObject.SetActive(false);
            _inst._prog = null;  // 不跨场景持有玩家进度引用
        }

        void Show(BioZProgression prog)
        {
            _prog = prog;
            _page = 0;
            if (_pointsText == null) BuildLayout();
            RefreshPointsText();
            RebuildList();
            _learnRepeatAt = Time.unscaledTime + 0.4f;   // 打开时若 5 已按住，也先等 0.4s 再连发

            gameObject.SetActive(true);
            // 【2026-12-06 用户需求】O 技能面板不再冻结时间 —— 世界照常进行（僵尸/佣兵继续行动）
            CursorManager.PushUnlock(this);
            IsOpen = true;
        }

        /// <summary>【2026-12-02 精简】顶部单行：等级 · 技能点 · 已拥有技能数</summary>
        private void RefreshPointsText()
        {
            if (_pointsText == null || _prog == null) return;
            _pointsText.text = $"Lv{_prog.Level} · 技能点 {_prog.SkillPoints}/{_prog.TotalEarnedSkillPoints}"
                             + $" · 已拥有 {_prog.Skills.Count} 个技能";
        }

        /// <summary>技能清单重建 —— 展示全部已学技能（3 列 × 9 行分页，每页 27 项，不截断）。
        /// 【2026-11 需求】人类/僵尸技能分区展示：人类技能排前面、僵尸技能排后面，
        /// 每行名称前加【人类】/【僵尸】彩色标签，一眼可区分</summary>
        void RebuildList()
        {
            foreach (Transform child in _listRoot) Destroy(child.gameObject);

            // 先按阵营分组排序（人类 → 僵尸），再分页
            var ordered = new List<MutationSkillInstance>(_prog.Skills.Count);
            for (int i = 0; i < _prog.Skills.Count; i++)
                if (_prog.Skills[i].Def.faction == SkillFaction.Human) ordered.Add(_prog.Skills[i]);
            for (int i = 0; i < _prog.Skills.Count; i++)
                if (_prog.Skills[i].Def.faction != SkillFaction.Human) ordered.Add(_prog.Skills[i]);

            int total = ordered.Count;
            int perPage = RowsPerCol * Cols;
            int pages = Mathf.Max(1, Mathf.CeilToInt(total / (float)perPage));
            _page = Mathf.Clamp(_page, 0, pages - 1);
            int start = _page * perPage;

            int shown = 0;
            for (int i = start; i < total && shown < perPage; i++, shown++)
                BuildRow(ordered[i], shown);

            // 【2026-12-02 精简】底部提示压缩为一行操作说明；翻页时才附加页码
            _hintText.text = total == 0
                ? "尚未学会任何技能 —— 按 5 用技能点随机学一个"
                : pages > 1
                    ? $"第 {_page + 1}/{pages} 页 · PgUp/PgDn 翻页 · 5=随机学新技能 · O/ESC=关闭"
                    : "5=随机学新技能 · O/ESC=关闭";
        }

        void BuildRow(MutationSkillInstance inst, int indexInPage)
        {
            var def = inst.Def;
            // 按当前宿主是否实际生效置灰；跨阵营通用技能保持可用显示。
            bool disabled = _prog != null && !_prog.IsSkillEffectiveForHost(def);
            int col = indexInPage / RowsPerCol;
            int row = indexInPage % RowsPerCol;

            var rect = new GameObject($"Row_{def.id}", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(_listRoot, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            // 3 列 × 8 行：行高 80（名称/描述各占一半并留 6px 间隔），列间距 20
            rect.anchoredPosition = new Vector2((col - 1) * 490f, -row * 88f);
            rect.sizeDelta = new Vector2(470f, 80f);

            var bg = rect.gameObject.AddComponent<Image>();
            bg.color = disabled ? new Color(0.055f, 0.06f, 0.07f, 0.95f)
                                : new Color(0.09f, 0.1f, 0.13f, 0.95f);
            bg.raycastTarget = false;

            // 【2026-12-06 用户需求】取消稀有度配色 —— 边框/名称统一中性色
            var border = new GameObject("Border", typeof(RectTransform)).GetComponent<RectTransform>();
            border.SetParent(rect, false);
            border.anchorMin = Vector2.zero; border.anchorMax = Vector2.one;
            border.offsetMin = new Vector2(2, 2); border.offsetMax = new Vector2(-2, -2);
            var bi = border.gameObject.AddComponent<Image>();
            bi.color = disabled ? new Color(0.28f, 0.29f, 0.32f, 0.5f)
                                : new Color(0.72f, 0.72f, 0.72f, 0.7f);
            bi.raycastTarget = false;
            var inner = new GameObject("Inner", typeof(RectTransform)).GetComponent<RectTransform>();
            inner.SetParent(rect, false);
            inner.anchorMin = Vector2.zero; inner.anchorMax = Vector2.one;
            inner.offsetMin = new Vector2(4, 4); inner.offsetMax = new Vector2(-4, -4);
            var ii = inner.gameObject.AddComponent<Image>();
            ii.color = new Color(0.09f, 0.1f, 0.13f, 1f);
            ii.raycastTarget = false;

            // 名称（左上，统一白色；不可用整行灰化）
            Color nameColor = disabled ? new Color(0.42f, 0.44f, 0.48f) : Color.white;
            var nameT = BioZCardUI.CreateText(rect, "Name", def.name, 20,
                new Vector2(0f, 1f), new Vector2(190f, 26f), nameColor);
            nameT.alignment = TextAnchor.MiddleLeft;
            nameT.horizontalOverflow = HorizontalWrapMode.Overflow;
            var nt = nameT.rectTransform;
            nt.anchorMin = nt.anchorMax = nt.pivot = new Vector2(0f, 1f);
            nt.anchoredPosition = new Vector2(14f, -6f);

            // 【2026-12-06 用户需求】右上角显示「当前值 / 最大值」；能力型显示「学会即满」
            string valueText = _prog != null
                ? _prog.SkillValueText(def)
                : BioZProgression.SkillValueText(def, 1);
            var st = BioZCardUI.CreateText(rect, "Value", valueText, 13,
                new Vector2(1f, 1f), new Vector2(235f, 24f),
                disabled ? new Color(0.36f, 0.38f, 0.42f) : new Color(0.92f, 0.92f, 0.92f));
            st.alignment = TextAnchor.MiddleRight;
            st.horizontalOverflow = HorizontalWrapMode.Overflow;
            var stt = st.rectTransform;
            stt.anchorMin = stt.anchorMax = stt.pivot = new Vector2(1f, 1f);
            stt.anchoredPosition = new Vector2(-14f, -7f);

            // 描述（左下，小字，最多两行）—— 与名称分上下两带，中间留 6px 间隔
            var descT = BioZCardUI.CreateText(rect, "Desc", def.desc, 13,
                new Vector2(0f, 0f), new Vector2(440f, 36f),
                disabled ? new Color(0.38f, 0.4f, 0.44f) : new Color(0.8f, 0.83f, 0.87f));
            descT.alignment = TextAnchor.UpperLeft;
            descT.horizontalOverflow = HorizontalWrapMode.Wrap;
            descT.verticalOverflow = VerticalWrapMode.Truncate;
            var dt = descT.rectTransform;
            dt.anchorMin = dt.anchorMax = dt.pivot = new Vector2(0f, 0f);
            dt.anchoredPosition = new Vector2(14f, 8f);
        }

        // ---------------- 布局（一次性构建，Show 只刷新文案/列表） ----------------

        void BuildLayout()
        {
            var go = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;   // 与卡牌同级（互斥打开，不会叠影）
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var mask = BioZCardUI.CreateImage(go.transform, "Mask", new Vector2(0, 0), new Vector2(1, 1),
                Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.62f));
            mask.raycastTarget = true;

            // 【2026-12-02 布局精简】去掉"变异技能面板"标题；等级/技能点/技能数合并为一行放在顶部，
            // 底部提示行上移，技能清单整体上移（腾出更多可视区域）
            _pointsText = BioZCardUI.CreateText(go.transform, "Points", "", 24,
                new Vector2(0.5f, 0.955f), new Vector2(900, 34), new Color(1f, 0.85f, 0.2f));
            _hintText = BioZCardUI.CreateText(go.transform, "Hint", "", 16,
                new Vector2(0.5f, 0.915f), new Vector2(1400f, 28f), new Color(1f, 1f, 1f, 0.55f));
            _hintText.horizontalOverflow = HorizontalWrapMode.Wrap;   // 长提示不冲出屏幕

            // ---- 技能清单容器（每次 Show / 翻页重建） ----
            _listRoot = new GameObject("SkillList", typeof(RectTransform)).GetComponent<RectTransform>();
            _listRoot.SetParent(go.transform, false);
            _listRoot.anchorMin = _listRoot.anchorMax = _listRoot.pivot = new Vector2(0.5f, 1f);
            _listRoot.anchoredPosition = new Vector2(0f, -92f);   // 顶部两行文字之后立即开始
            _listRoot.sizeDelta = new Vector2(1460f, 860f);   // 3 列 × 9 行

            // （2026-11）底部关闭按钮与 "O/0/ESC=关闭" 提示已移除 —— 直接用 O / 0 / ESC 关闭

            if (FindObjectOfType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.transform.SetParent(transform, false);
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }
        }

        void Update()
        {
            if (!IsOpen) return;

            // 关闭键：O / 0 / ESC（2026-11 需求；ESC 同时抑制暂停菜单弹出）
            if (Input.GetKeyDown(KeyCode.O) || Input.GetKeyDown(KeyCode.Alpha0)
                || Input.GetKeyDown(KeyCode.Escape))
            {
                if (Input.GetKeyDown(KeyCode.Escape)) EscConsumedFrame = Time.frameCount;
                ForceClose();
                return;
            }

            // 面板内也可直接用点数（不必关面板再按）：5 随机学新（支持按住连续学）
            // 【2026-12-02 改制】P 进化已移除 —— 技能只有一级，效果随角色等级成长
            if (Input.GetKeyDown(KeyCode.Alpha5))
            {
                _learnRepeatAt = Time.unscaledTime + 0.4f;   // 按住 0.4s 后开始连发
                LearnOne();
            }
            else if (Input.GetKey(KeyCode.Alpha5) && Time.unscaledTime >= _learnRepeatAt)
            {
                _learnRepeatAt = Time.unscaledTime + 0.12f;  // 连发间隔
                LearnOne();
            }

            // 翻页
            if (Input.GetKeyDown(KeyCode.PageDown)) { _page++; RebuildList(); }
            else if (Input.GetKeyDown(KeyCode.PageUp)) { _page--; RebuildList(); }
        }

        /// <summary>随机学一个新技能；学不动（点数/池子耗尽）时停掉本轮长按连发</summary>
        void LearnOne()
        {
            if (_prog == null) return;
            if (_prog.TryAcquireRandomNewSkill())
            {
                RefreshPointsText();
                RebuildList();
            }
            else
            {
                _learnRepeatAt = float.PositiveInfinity;   // 松开前不再重试，避免日志刷屏
            }
        }
    }
}
