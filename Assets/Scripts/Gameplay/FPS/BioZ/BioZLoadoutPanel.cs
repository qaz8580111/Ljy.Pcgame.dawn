/**
 * BioZLoadoutPanel.cs
 * ------------------------------------------------------
 * 开局倒计时选武器面板（2026-11 需求：不再默认预设主武器）
 *
 * 交互：倒计时（Warmup）内按 B 打开 → 数字 1~5 任选一种主武器（步枪/冲锋枪/
 *       霰弹/狙击/机枪）→ 直接替换槽位 1；再按 B 关闭。
 * 约束：只在倒计时内可用（比赛开始后换枪走武器箱）；纯键盘操作，不暂停时间、
 *       不动光标（保持锁定），打开期间玩家控制器整帧跳过（防 1~5 同时触发切枪）。
 * 零资产依赖：与技能面板同款代码构建 Canvas。
 */

using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Dawn.Gameplay.FPS
{
    public class BioZLoadoutPanel : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        static BioZLoadoutPanel _inst;

        /// <summary>关闭发生的帧 —— 玩家控制器同帧不再重开（B 键开/关竞态防护）</summary>
        public static int LastClosedFrame { get; private set; } = -1;

        /// <summary>候选主武器（顺序与数字键一致）</summary>
        static readonly string[] EntryNames = { "AK47", "MP5", "M3", "AWP", "M60" };
        static readonly string[] EntryKinds = { "步枪", "冲锋枪", "霰弹枪", "狙击枪", "机枪" };
        static readonly string[] EntryStats =
        {
            "28 伤害 · 10/s · 35/140 · 均衡主力",
            "17 伤害 · 13/s · 30/150 · 高射速近战泼洒",
            "8×24 弹丸 · 1.1/s · 7/28 · 贴脸爆发",
            "300 伤害 · 0.9/s · 10/30 · 两枪爆头",
            "20 伤害 · 8/s · 100/200 · 大弹匣压制",
        };

        FpsPlayerController _player;
        BiochemicalMatchBase _match;
        Text _titleText;
        Text _hintText;
        readonly Text[] _rowTexts = new Text[5];

        // ================================================================
        // 入口
        // ================================================================

        public static void Toggle(FpsPlayerController player) => Toggle(player, false);

        /// <param name="shopMode">true = 口袋商店（战斗中随时开，不要求倒计时）</param>
        public static void Toggle(FpsPlayerController player, bool shopMode)
        {
            if (IsOpen) { ForceClose(); return; }
            if (player == null) return;
            if (_inst == null)
            {
                var go = new GameObject("BioZ_LoadoutPanel");
                _inst = go.AddComponent<BioZLoadoutPanel>();
                DontDestroyOnLoad(go);   // 与技能面板同口径：跨回合重建不闪断
            }
            _inst.Show(player, shopMode);
        }

        public static void ForceClose()
        {
            if (!IsOpen) return;
            if (_inst != null) _inst.gameObject.SetActive(false);
            IsOpen = false;
            LastClosedFrame = Time.frameCount;
        }

        /// <summary>
        /// 【2026-12-06 卡顿优化】首次按 B 才 BuildLayout（Canvas + 6 个中文 Text）——
        /// 加载遮罩期间先建好、填一次文案、渲染一帧再隐藏。不置 IsOpen，不挡输入。
        /// </summary>
        public static IEnumerator PrewarmRoutine(FpsPlayerController player)
        {
            if (IsOpen || player == null) yield break;
            if (_inst == null)
            {
                var go = new GameObject("BioZ_LoadoutPanel");
                _inst = go.AddComponent<BioZLoadoutPanel>();
                DontDestroyOnLoad(go);
            }

            _inst._player = player;
            _inst._shopMode = false;
            if (_inst._hintText == null) _inst.BuildLayout();
            _inst._titleText.text = "选择主武器（倒计时内有效）";
            _inst.RefreshRows();
            _inst.gameObject.SetActive(true);
            yield return null;   // 渲染一帧 —— 中文字体图集在这里生成
            _inst.gameObject.SetActive(false);
        }

        /// <summary>是否口袋商店模式（战斗中购买）</summary>
        private bool _shopMode;

        void Show(FpsPlayerController player, bool shopMode = false)
        {
            _player = player;
            _shopMode = shopMode;
            if (_match == null) _match = FindObjectOfType<BiochemicalMatchBase>();
            if (_hintText == null) BuildLayout();
            _titleText.text = shopMode ? "口袋商店 —— 随时购买主武器" : "选择主武器（倒计时内有效）";
            RefreshRows();
            gameObject.SetActive(true);
            IsOpen = true;
        }

        /// <summary>刷新 5 行文案（当前主武器高亮标记 ▶）</summary>
        void RefreshRows()
        {
            string current = _player != null ? _player.PrimaryWeaponName : null;
            for (int i = 0; i < EntryNames.Length; i++)
            {
                bool on = EntryNames[i] == current;
                _rowTexts[i].text = $"{(on ? "▶ " : "")}{i + 1}. {EntryNames[i]}  [{EntryKinds[i]}]\n      {EntryStats[i]}";
                _rowTexts[i].color = on ? new Color(1f, 0.85f, 0.2f) : Color.white;
            }
        }

        // ================================================================
        // 布局
        // ================================================================

        void BuildLayout()
        {
            var go = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 180;   // 技能面板 200 之下
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var mask = BioZCardUI.CreateImage(go.transform, "Mask", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.55f));
            mask.raycastTarget = false;   // 纯键盘操作，不吃鼠标

            _titleText = BioZCardUI.CreateText(go.transform, "Title", "选择主武器（倒计时内有效）", 40,
                new Vector2(0.5f, 0.86f), new Vector2(900f, 56f), Color.white);

            for (int i = 0; i < _rowTexts.Length; i++)
            {
                var t = BioZCardUI.CreateText(go.transform, $"Row{i}", "", 24,
                    new Vector2(0.5f, 0.72f - i * 0.105f), new Vector2(820f, 88f), Color.white);
                t.alignment = TextAnchor.MiddleLeft;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                _rowTexts[i] = t;
            }

            _hintText = BioZCardUI.CreateText(go.transform, "Hint", "按 1~5 选择 · 按 B 关闭", 22,
                new Vector2(0.5f, 0.12f), new Vector2(800f, 34f), new Color(1f, 1f, 1f, 0.7f));
        }

        // ================================================================
        // 输入（unscaled 无关：面板不暂停时间，普通 GetKeyDown 即可）
        // ================================================================

        void Update()
        {
            if (!IsOpen) return;

            // 倒计时结束（非口袋商店模式）/ 玩家失效 / 回合结束 → 自动收场
            if (_player == null || _player.IsDead || _player.IsZombieForm
                || _match == null || _match.IsEnded
                || (!_shopMode && !_match.InWarmup))
            {
                ForceClose();
                return;
            }

            if (Input.GetKeyDown(KeyCode.B)) { ForceClose(); return; }
            for (int i = 0; i < EntryNames.Length; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) { Pick(i); return; }
            }
        }

        void Pick(int index)
        {
            if (_player == null || index < 0 || index >= EntryNames.Length) return;
            _player.SwapPrimary(Create(index));
            ForceClose();
        }

        static WeaponBase Create(int index) => index switch
        {
            0 => FpsWeaponFactory.CreateAk47(),
            1 => FpsWeaponFactory.CreateMp5(),
            2 => FpsWeaponFactory.CreateM3(),
            3 => FpsWeaponFactory.CreateAwp(),
            _ => FpsWeaponFactory.CreateM60(),
        };
    }
}
