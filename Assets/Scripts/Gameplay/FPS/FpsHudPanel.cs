/**
 * FpsHudPanel.cs
 * ------------------------------------------------------
 * FPS 模式 HUD —— UIPanel 子类（PanelLayer.HUD），纯代码构建（AutoBuildUI 范式）
 *
 * 布局与规范（项目 UI 三原则：不遮挡主视野 / 无大块不透明背景 / 全部不可点击）：
 *   · 居中准星    —— 两条 2px 细 Image 交叉（不打准星贴图，纯色矩形即可）
 *   · 左下 HP 条  —— 背景+Filled 前景+数值文本
 *   · 右下 弹药   —— "35/140" 大字 + 武器名小字；换弹中显示"换弹中…"，Z 强化加黄色提示
 *   · 底部中央    —— Q/F 两个技能框（文本图标+冷却百分比，简化实现）
 *   · 顶部消息行  —— 波次/拾取/结算提示，5 秒后隐藏（不做 alpha 淡出，框架阶段从简）
 *
 * 数据流：轮询拉取（FpsPlayerController 每帧 SetState 推）——
 *   不订阅事件的原因：HP/弹药/冷却都是高频连续量，事件化反而引入节流复杂度；
 *   玩家对象是全局单例（Instance），HUD 拿不到玩家时显示空态（加载期/死亡销毁期）。
 */

using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;   // 补给箱追踪：位置缓冲 + UI 项池
using Dawn.UI;              // UIPanel / PanelLayer —— 面板基类契约

namespace Dawn.Gameplay.FPS
{
    public class FpsHudPanel : UIPanel
    {
        // ---- 组件引用（BuildUi 创建）----
        private Text _hpText;            // 左下生命数字（2026-11：血条已移除）
        private Text _ammoText;          // 右下 "35/140"
        private Text _weaponText;        // 右下 "AK47"
        private Text _boostText;         // "英雄武器强化中！"（Z 箱生效时显示）
        private Text _reloadText;        // "换弹中…"（R 换弹进行时显示）
        private RectTransform _crossRect; // 准星（死亡时隐藏）

        // ---- 回合比分板（顶部居中，回合制 2026-11）----
        private BiochemicalMatchBase _scoreMatch;   // 比分数据源（场景重建后自愈重查）

        // ---- 小地图（右上角俯视实拍）----
        private RawImage _minimapImage;          // 显示 MinimapRenderer 的 RT
        private RectTransform _minimapArrow;     // 中心自己箭头（随视角旋转）
        private FpsMinimapRenderer _minimap;     // 俯视相机（惰性创建，场景重建后自愈）
        private BiochemicalMatchBase _minimapMatch;   // 缓存控制器 —— 僵尸红点数据源
        private UnityEngine.UI.Image[] _zombieDots;         // 僵尸红点叠加层（母体大深红/普通小亮红）
        private const int MaxZombieDots = 16;

        // ================================================================
        // 生命周期 —— layer 必须在 base.Awake 前设（UIPanel.Show 读 layer 排序）
        // ================================================================

        protected override void Awake()
        {
            layer = PanelLayer.HUD;
            base.Awake();
            BuildUi();
        }

        protected override void OnPanelOpened()
        {
            EnsureMinimapBound();
        }

        private Text _huntingMarker;

        private void LateUpdate()
        {
            if (_huntingMarker != null) _huntingMarker.enabled = false;
            if (!(_scoreMatch is BiochemicalZMatch bioZ) || bioZ == null || bioZ.IsEnded || bioZ.InWarmup) return;
            Camera cam = Camera.main;
            if (!bioZ.TryGetHuntingMark(cam, out var anchor)) return;
            Vector3 vp = cam.WorldToViewportPoint(anchor);
            if (vp.z <= 0f || vp.x <= 0f || vp.x >= 1f || vp.y <= 0f || vp.y >= 1f) return;
            var root = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, cam.WorldToScreenPoint(anchor), null, out var local)) return;
            if (_huntingMarker == null)
            {
                var go = new GameObject("Hunting Mark", typeof(RectTransform));
                go.transform.SetParent(root, false);
                _huntingMarker = go.AddComponent<Text>();
                _huntingMarker.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                _huntingMarker.text = "◆";
                _huntingMarker.fontSize = 20;
                _huntingMarker.color = new Color(1f, 0.55f, 0.15f);
                _huntingMarker.alignment = TextAnchor.MiddleCenter;
                _huntingMarker.raycastTarget = false;
                _huntingMarker.rectTransform.sizeDelta = new Vector2(32f, 32f);
            }
            _huntingMarker.rectTransform.localPosition = local + Vector2.up * 20f;
            _huntingMarker.enabled = true;
        }

        protected override void OnPanelClosed() { }

        private void Update()
        {
            // 小地图：RT 绑定守护（场景重建后 _minimap 被销毁 → 自愈重建）
            if (_minimapImage != null && _minimap == null) EnsureMinimapBound();

            // 自己箭头 —— RT 固定朝北，yaw 转屏幕：z = -yaw（yaw 90 朝东 = 屏幕右）
            if (_minimapArrow != null && FpsPlayerController.Instance != null)
            {
                float yaw = FpsPlayerController.Instance.transform.eulerAngles.y;
                _minimapArrow.localRotation = Quaternion.Euler(0f, 0f, -yaw);
            }

            UpdateZombieDots();   // 僵尸红点（MinimapHidden 层不进 RT，UI 叠加补齐）
            UpdateScoreboard();   // 回合比分板（场景重建后 _scoreMatch 自愈重查）
            UpdateBioZHud();      // 生化Z：技能点/能量/士气/英雄横幅（脏检查）
            UpdateActiveSkillsList(); // 【2026-12-06】右下角当前阵营生效技能清单
            UpdateCrateTracker(); // 【2026-12-06】最近补给箱距离 + 方向箭头（每帧跟随视角）
            UpdateKillFeed();     // 右上角击杀/感染信息流（2026-11）
        }

        /// <summary>
        /// 惰性创建小地图相机并绑定 RT —— OnPanelOpened 调用，
        /// Update 里检测到 _minimap 被销毁（场景重建）时也会重入（自愈）
        /// </summary>
        private void EnsureMinimapBound()
        {
            if (_minimapImage == null) return;
            // 控制器缓存失效（场景重建销毁）→ 重新查找
            if (_minimapMatch == null) _minimapMatch = FindObjectOfType<BiochemicalMatchBase>();
            if (_minimap == null && _minimapMatch != null)
                _minimap = FpsMinimapRenderer.Create(transform, _minimapMatch.MapBounds);
            if (_minimap != null)
                _minimapImage.texture = _minimap.Texture;
        }

        // ================================================================
        // 数据推送入口 —— FpsPlayerController 每帧调用
        // ================================================================

        // ---- 【2026-11 卡顿修复】HUD 脏检查缓存 ----
        // Text.text / fillAmount / SetActive 每帧无差别写入会触发 Canvas 全量重批
        // （本项目"GPU 不满但体感卡顿"的首因），全部改为值变化才写。
        private int _lastHpShown = -1;
        private string _lastAmmoShown, _lastWeaponShown;
        private bool _lastBoosted, _lastReloading, _lastDead;

        /// <summary>
        /// 推送一帧 HUD 状态
        /// </summary>
        /// <param name="hp">当前生命值（原始数值，人类=100 / 僵尸=兵种血量）</param>
        /// <param name="ammoText">弹药显示串（近战 "--"，投掷 "×N"）</param>
        /// <param name="weaponName">当前武器名</param>
        /// <param name="boosted">Z 箱强化生效中</param>
        /// <param name="reloading">换弹进行中（显示"换弹中…"反馈）</param>
        public void SetState(float hp, string ammoText, string weaponName,
            bool boosted, bool reloading)
        {
            if (_hpText == null) return;

            // 死亡态（准星隐藏 + HP 文本变红）—— 只在翻转时写
            bool dead = hp <= 0f;
            if (dead != _lastDead)
            {
                _lastDead = dead;
                _hpText.color = dead ? new Color(1f, 0.3f, 0.3f) : Color.white;
                if (_crossRect != null) _crossRect.gameObject.SetActive(!dead);
            }

            // 生命数值 —— 【2026-12-04 用户需求】显示真实血量而不是百分比：
            // 人类基础 100 显示"100"，感染成僵尸后显示 2400/4800 等实际兵种血量。
            int hpInt = Mathf.CeilToInt(Mathf.Max(0f, hp));
            if (hpInt != _lastHpShown)
            {
                _lastHpShown = hpInt;
                _hpText.text = hpInt.ToString();
            }

            // 弹药与武器名（调用方已做字符串缓存，引用比较即 O(1)）
            if (ammoText != _lastAmmoShown) { _lastAmmoShown = ammoText; _ammoText.text = ammoText; }
            if (weaponName != _lastWeaponShown) { _lastWeaponShown = weaponName; _weaponText.text = weaponName; }

            // Z 强化提示（黄色醒目，生化Z 的"英雄时刻"反馈）
            if (boosted != _lastBoosted) { _lastBoosted = boosted; _boostText.gameObject.SetActive(boosted); }

            // 换弹反馈 —— 按 R 后的可见确认（动作在 viewmodel 换弹动画，这里是文字提示）
            if (reloading != _lastReloading && _reloadText != null)
            {
                _lastReloading = reloading;
                _reloadText.gameObject.SetActive(reloading);
            }
            // （2026-11：初始疾跑/护盾技能已删除 —— E/F 冷却格随之移除）
        }

        /// <summary>狙击镜显示时隐藏常规准星（镜内自带十字，叠在一起会重影）</summary>
        public void SetCrosshairVisible(bool visible)
        {
            if (_crossRect != null) _crossRect.gameObject.SetActive(visible);
        }

        /// <summary>【2026-12-05】补给箱交互提示显隐（脏检查，避免每帧 SetActive）</summary>
        public void SetCrateHint(bool show)
        {
            if (_crateHintText == null || show == _crateHintShown) return;
            _crateHintShown = show;
            _crateHintText.gameObject.SetActive(show);
        }

        // ================================================================
        // 纯代码构建 —— AutoBuildUI 范式（参考 DocumentPanel 手法）
        // ================================================================

        private void BuildUi()
        {
            transform.localScale = Vector3.one;

            // 填满全屏（HUD 元素各自锚定，面板本体铺满）
            var rt = GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            BuildCrosshair();
            BuildHpBar();
            BuildAmmoBlock();
            BuildMinimap();
            BuildScoreboard();
            BuildBioZBlock();
            BuildCrateTracker();   // 【2026-12-06】补给箱距离/方向追踪
            BuildKillFeed();
        }

        // ================================================================
        // 右上角击杀/感染信息流（2026-11 需求）—— 最新一条在最上方
        // 数据源：BiochemicalMatchController.Feed（击杀/感染/变异/阵亡事件）
        // ================================================================

        private const int FeedMaxLines = 6;
        private const float FeedLifeSeconds = 7f;
        private readonly Text[] _feedLines = new Text[FeedMaxLines];
        private readonly Image[] _feedSkulls = new Image[FeedMaxLines];   // 【2026-11】真死亡骷髅图标（字库没有 ☠，用程序化贴图）
        private int _feedLastVersion = -1;
        private float _feedRefreshTimer;

        private void BuildKillFeed()
        {
            var root = new GameObject("KillFeed", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, 1f);
            root.anchoredPosition = new Vector2(-20f, -20f);   // 右上角（小地图移走后空出）
            root.sizeDelta = new Vector2(460f, FeedMaxLines * 26f);

            for (int i = 0; i < FeedMaxLines; i++)
            {
                var t = CreateText(root, "Line" + i, "", 16, TextAnchor.UpperRight, Vector2.zero);
                var rt = t.rectTransform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 1f);
                rt.anchoredPosition = new Vector2(0f, -i * 26f);
                rt.sizeDelta = new Vector2(0f, 24f);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.text = "";
                t.gameObject.SetActive(false);
                AddTextOutline(t);   // 右上角对着天空/亮场景 —— 必须有描边
                _feedLines[i] = t;

                // 骷髅图标（真死亡标记）—— 挂在文字左侧，位置在刷新时按文字宽度动态算
                var iconGo = new GameObject("Skull" + i, typeof(RectTransform));
                var ic = iconGo.AddComponent<Image>();
                ic.sprite = GetSkullSprite();
                ic.raycastTarget = false;
                var irt = ic.rectTransform;
                irt.SetParent(root, false);
                irt.anchorMin = irt.anchorMax = new Vector2(1f, 1f);
                irt.pivot = new Vector2(1f, 0.5f);
                irt.sizeDelta = new Vector2(16f, 16f);
                iconGo.SetActive(false);
                _feedSkulls[i] = ic;
            }
        }

        /// <summary>刷新信息流 —— 版本号变化或 0.25s 定时（处理条目过期消失）</summary>
        private void UpdateKillFeed()
        {
            if (_feedLines[0] == null) return;
            if (_scoreMatch == null) _scoreMatch = FindObjectOfType<BiochemicalMatchBase>();
            if (_scoreMatch == null) return;

            _feedRefreshTimer -= Time.deltaTime;
            bool versionChanged = _scoreMatch.FeedVersion != _feedLastVersion;
            if (!versionChanged && _feedRefreshTimer > 0f) return;
            _feedRefreshTimer = 0.25f;
            _feedLastVersion = _scoreMatch.FeedVersion;

            var feed = _scoreMatch.Feed;
            int shown = 0;
            for (int i = feed.Count - 1; i >= 0 && shown < FeedMaxLines; i--)
            {
                var e = feed[i];
                if (Time.time - e.time > FeedLifeSeconds) continue;   // 过期条目不再展示
                int line = shown;
                var t = _feedLines[line];
                shown++;
                t.text = e.text;
                t.color = FeedColor(e.kind);
                if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);

                // 【2026-11】真死亡（近战处决不可复活）→ 行首骷髅图标。
                // 文字右对齐、宽度不定，所以按 preferredWidth 把图标摆到文字左侧。
                var skull = _feedSkulls[line];
                if (skull != null)
                {
                    if (e.skull)
                    {
                        float w = Mathf.Max(0f, t.preferredWidth);
                        skull.rectTransform.anchoredPosition = new Vector2(-(w + 5f), -line * 26f - 12f);
                        if (!skull.gameObject.activeSelf) skull.gameObject.SetActive(true);
                    }
                    else if (skull.gameObject.activeSelf) skull.gameObject.SetActive(false);
                }
            }
            for (int i = shown; i < FeedMaxLines; i++)
            {
                if (_feedLines[i].gameObject.activeSelf) _feedLines[i].gameObject.SetActive(false);
                if (_feedSkulls[i] != null && _feedSkulls[i].gameObject.activeSelf) _feedSkulls[i].gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 程序化骷髅图标 —— 内置字体（LegacyRuntime）没有 ☠ 字形，
        /// 直接画贴图：圆头骨 + 收窄下颌 + 两个眼窝 + 鼻孔 + 牙缝。
        /// </summary>
        private static Sprite _skullSprite;
        private static Sprite GetSkullSprite()
        {
            if (_skullSprite != null) return _skullSprite;
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[S * S];
            var clear = new Color32(0, 0, 0, 0);
            var white = new Color32(240, 240, 240, 255);
            var dark = new Color32(20, 20, 20, 255);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float nx = (x + 0.5f - S * 0.5f) / (S * 0.5f);
                    float ny = (y + 0.5f - S * 0.5f) / (S * 0.5f);
                    Color32 c = clear;

                    // 头骨轮廓：上部大圆 + 下部收窄的下颌
                    bool cranium = (nx * nx / 0.78f + (ny - 0.12f) * (ny - 0.12f) / 0.68f) <= 1f;
                    bool jaw = Mathf.Abs(nx) <= 0.40f && ny <= -0.12f && ny >= -0.78f;
                    if (cranium || jaw) c = white;

                    // 眼窝（两个椭圆）
                    float e1 = (nx + 0.30f) * (nx + 0.30f) / 0.055f + (ny - 0.16f) * (ny - 0.16f) / 0.075f;
                    float e2 = (nx - 0.30f) * (nx - 0.30f) / 0.055f + (ny - 0.16f) * (ny - 0.16f) / 0.075f;
                    if (e1 <= 1f || e2 <= 1f) c = dark;

                    // 鼻孔
                    if ((nx * nx) / 0.010f + (ny + 0.06f) * (ny + 0.06f) / 0.020f <= 1f) c = dark;

                    // 牙缝（下颌处三道竖线）
                    if (ny <= -0.12f && ny >= -0.70f && Mathf.Abs(Mathf.Abs(nx) - 0.14f) < 0.035f) c = dark;

                    px[y * S + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply();
            _skullSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
            _skullSprite.name = "SkullIcon";
            return _skullSprite;
        }

        private static Color FeedColor(BiochemicalMatchBase.FeedKind kind) => kind switch
        {
            BiochemicalMatchBase.FeedKind.Infect => new Color(1f, 0.45f, 0.45f),   // 感染/变异 —— 红
            BiochemicalMatchBase.FeedKind.Death => new Color(0.75f, 0.75f, 0.8f),  // 阵亡 —— 灰
            BiochemicalMatchBase.FeedKind.Kill => new Color(0.7f, 0.95f, 0.75f),   // 击杀 —— 淡绿
            _ => new Color(1f, 0.9f, 0.6f),
        };

        /// <summary>
        /// 【回合制】屏幕正上方比分板 —— 两行三列网格：
        ///   第一行：人类 X   第Y回合   僵尸 Z（回合比分）
        ///   第二行：存活 N   mm:ss     感染 N（人类存活数 / 本局剩余时长 / 僵尸数量）
        /// 三列左右对齐、上下同列对中 —— 整块 340×74，上下两行互不重叠。
        /// Update 每帧从 MatchController 拉取（场景重建后 _match 自愈重查）
        /// </summary>
        private Text _sbHuman, _sbRound, _sbZombie;     // 第一行
        private Text _sbAlive, _sbTime, _sbInfected;    // 第二行

        private void BuildScoreboard()
        {
            var root = new GameObject("RoundScore", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            // 顶部居中（小地图已移至左上，互不遮挡）
            root.anchorMin = new Vector2(0.5f, 1f);
            root.anchorMax = new Vector2(0.5f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.anchoredPosition = new Vector2(0f, -12f);
            root.sizeDelta = new Vector2(340f, 64f);

            var bg = root.gameObject.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.6f);
            bg.raycastTarget = false;

            // 三列列界（面板宽度的分数）：左 0→1/3，中 1/3→2/3，右 2/3→1
            // 第二行与第一行同列同宽 + 同对齐方式 → 上下严格对齐
            (float min, float max)[] cols = { (0f, 1f / 3f), (1f / 3f, 2f / 3f), (2f / 3f, 1f) };
            TextAnchor[] aligns = { TextAnchor.MiddleLeft, TextAnchor.MiddleCenter, TextAnchor.MiddleRight };

            // ---- 第一行（上半区 42%~100%）：回合比分 ----
            _sbHuman  = BuildScoreCell(root, "Human",  cols[0].min, 0.42f, cols[0].max, 1f,    20f, aligns[0]);
            _sbRound  = BuildScoreCell(root, "Round",  cols[1].min, 0.42f, cols[1].max, 1f,    20f, aligns[1]);
            _sbZombie = BuildScoreCell(root, "Zombie", cols[2].min, 0.42f, cols[2].max, 1f,    20f, aligns[2]);

            // ---- 第二行（下半区 0~42%）：存活 / 倒计时 / 感染 ----
            _sbAlive    = BuildScoreCell(root, "Alive",    cols[0].min, 0f, cols[0].max, 0.42f, 15f, aligns[0]);
            _sbTime     = BuildScoreCell(root, "Time",     cols[1].min, 0f, cols[1].max, 0.42f, 15f, aligns[1]);
            _sbInfected = BuildScoreCell(root, "Infected", cols[2].min, 0f, cols[2].max, 0.42f, 15f, aligns[2]);
        }

        /// <summary>
        /// 比分板单元格 —— 显式行列锚点（x/y 均为面板内分数），上下两行、左右三列互不重叠；
        /// 左右列留 14px 内边距，文字不贴边。
        /// </summary>
        private Text BuildScoreCell(RectTransform parent, string name,
            float xMin, float yMin, float xMax, float yMax, float fontSize, TextAnchor align)
        {
            var cell = new GameObject(name, typeof(RectTransform));
            cell.transform.SetParent(parent, false);
            var rt = cell.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(xMin, yMin);
            rt.anchorMax = new Vector2(xMax, yMax);
            rt.offsetMin = new Vector2(xMin <= 0.01f ? 14f : 4f, 0f);
            rt.offsetMax = new Vector2(xMax >= 0.99f ? -14f : -4f, 0f);

            var t = cell.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = Mathf.RoundToInt(fontSize);
            t.alignment = align;
            t.raycastTarget = false;
            t.text = "";
            return t;
        }

        /// <summary>比分板刷新 —— Update 每帧拉（场景重建后 _scoreMatch 也要自愈重查）</summary>
        // ---- 【2026-11 卡顿修复】比分板脏检查缓存 —— 旧版每帧重建 6 个富文本串
        // （6 次 $ 插值分配 + 6 次 Text.text 赋值 = 6 次重批），现只在底层值变化时重建
        private int _sbLastHuman = -1, _sbLastRound = -1, _sbLastZombie = -1,
            _sbLastAlive = -1, _sbLastSec = -1, _sbLastInfected = -1;
        private bool _sbLastWarmup, _sbLastMissing;

        private void UpdateScoreboard()
        {
            if (_sbHuman == null) return;
            if (_scoreMatch == null) _scoreMatch = FindObjectOfType<BiochemicalMatchBase>();
            if (_scoreMatch == null)
            {
                if (!_sbLastMissing)
                {
                    _sbLastMissing = true;
                    _sbHuman.text = _sbRound.text = _sbZombie.text = "";
                    _sbAlive.text = _sbTime.text = _sbInfected.text = "";
                }
                return;
            }
            _sbLastMissing = false;

            int sec = Mathf.CeilToInt(_scoreMatch.PhaseTimeRemaining);
            bool warmup = _scoreMatch.InWarmup;
            if (_scoreMatch.humanRoundWins == _sbLastHuman && _scoreMatch.currentRound == _sbLastRound &&
                _scoreMatch.zombieRoundWins == _sbLastZombie && _scoreMatch.AliveHumanCount == _sbLastAlive &&
                sec == _sbLastSec && _scoreMatch.AliveZombieCount == _sbLastInfected && warmup == _sbLastWarmup)
                return;   // 全部未变 —— 零分配零重批

            _sbLastHuman = _scoreMatch.humanRoundWins; _sbLastRound = _scoreMatch.currentRound;
            _sbLastZombie = _scoreMatch.zombieRoundWins; _sbLastAlive = _scoreMatch.AliveHumanCount;
            _sbLastSec = sec; _sbLastInfected = _scoreMatch.AliveZombieCount; _sbLastWarmup = warmup;

            // 第一行：回合比分
            _sbHuman.text  = $"<color=#6EC6FF>人类 {_scoreMatch.humanRoundWins}</color>";
            _sbRound.text  = $"第<color=#FFD966>{_scoreMatch.currentRound}</color>回合";
            _sbZombie.text = $"<color=#FF6E6E>僵尸 {_scoreMatch.zombieRoundWins}</color>";

            // 第二行：人类存活数 / 本回合倒计时（Warmup=感染倒计时，Battle=坚持倒计时） / 存活僵尸数
            _sbAlive.text    = $"<color=#6EC6FF>存活 {_scoreMatch.AliveHumanCount}</color>";
            _sbTime.text     = warmup
                ? $"<color=#FFD966>感染 {sec}s</color>"
                : $"<color=#FFD966>倒计时 {sec / 60:0}:{sec % 60:00}</color>";
            _sbInfected.text = $"<color=#FF6E6E>僵尸 {_scoreMatch.AliveZombieCount}</color>";
        }

        /// <summary>
        /// 左上角小地图 —— RawImage 显示俯视相机 RT + 中心自己箭头（2026-11 从右上移至左上）。
        /// 图层顺序：放在 HUD 最后建（sibling 靠后盖住其他 HUD 元素）
        /// </summary>
        private void BuildMinimap()
        {
            var root = new GameObject("Minimap", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0f, 1f);
            root.anchoredPosition = new Vector2(20f, -20f);   // 左上角内缩 20px
            root.sizeDelta = new Vector2(200f, 200f);

            // 外框（细边，视觉收边）
            var frame = root.gameObject.AddComponent<Image>();
            frame.color = new Color(0f, 0f, 0f, 0.55f);
            frame.raycastTarget = false;

            // 实拍画面
            var imgGo = new GameObject("View", typeof(RectTransform));
            imgGo.transform.SetParent(root, false);
            var imgRt = imgGo.GetComponent<RectTransform>();
            imgRt.anchorMin = Vector2.zero;
            imgRt.anchorMax = Vector2.one;
            imgRt.offsetMin = new Vector2(3f, 3f);
            imgRt.offsetMax = new Vector2(-3f, -3f);
            _minimapImage = imgGo.AddComponent<RawImage>();
            _minimapImage.raycastTarget = false;
            _minimapImage.color = Color.white;

            // 中心自己箭头（朝上的小三角 —— 纯色 Image 旋转，不打贴图）
            var arrowGo = new GameObject("Arrow", typeof(RectTransform));
            arrowGo.transform.SetParent(root, false);
            _minimapArrow = arrowGo.GetComponent<RectTransform>();
            _minimapArrow.anchorMin = _minimapArrow.anchorMax = _minimapArrow.pivot = new Vector2(0.5f, 0.5f);
            _minimapArrow.sizeDelta = new Vector2(14f, 14f);
            _minimapArrow.anchoredPosition = Vector2.zero;
            var arrow = arrowGo.AddComponent<Image>();
            arrow.color = new Color(1f, 0.85f, 0.3f, 0.95f);   // 金色箭头（玩家）
            arrow.raycastTarget = false;
            // 三角近似：用 Filled 三角形（Filled + 顶点填充做不了真三角 → 用旋转45°方块近似指针）
            arrow.type = Image.Type.Filled;
            arrow.fillMethod = Image.FillMethod.Vertical;
            arrow.fillAmount = 0.5f;
            arrow.fillOrigin = (int)Image.OriginVertical.Top;

            // 僵尸红点叠加层（sibling 靠后盖在实拍画面上）
            BuildZombieDots(root);

            // 相机创建与 RT 绑定延迟到 OnPanelOpened（此时 MatchController 已就位）
        }

        // ================================================================
        // 小地图僵尸红点 —— 僵尸在 MinimapHidden 层不进 RT，UI 叠加补齐
        // ================================================================

        private void BuildZombieDots(RectTransform root)
        {
            var layerGo = new GameObject("ZombieDots", typeof(RectTransform));
            layerGo.transform.SetParent(root, false);
            var lr = layerGo.GetComponent<RectTransform>();
            lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(0.5f, 0.5f);
            lr.sizeDelta = Vector2.zero;

            var sprite = MakeDotSprite();
            _zombieDots = new UnityEngine.UI.Image[MaxZombieDots];
            for (int i = 0; i < MaxZombieDots; i++)
            {
                var go = new GameObject("Dot" + i, typeof(RectTransform));
                go.transform.SetParent(layerGo.transform, false);
                var img = go.AddComponent<UnityEngine.UI.Image>();
                img.sprite = sprite;
                img.raycastTarget = false;
                img.enabled = false;
                _zombieDots[i] = img;
            }
        }

        /// <summary>程序化圆点精灵（32px 抗锯齿圆）—— 全 HUD 共享一份，不落资产</summary>
        private static Sprite _sharedDotSprite;
        private static Sprite MakeDotSprite()
        {
            if (_sharedDotSprite != null) return _sharedDotSprite;
            const int N = 32;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var px = new Color32[N * N];
            float c = N * 0.5f, r = N * 0.5f - 1f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    byte a = d <= r - 1f ? (byte)255
                         : d >= r + 1f ? (byte)0
                         : (byte)(255f * (r + 1f - d) / 2f);
                    px[y * N + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            _sharedDotSprite = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
            return _sharedDotSprite;
        }

        // ---- 【2026-11 卡顿修复】红点脏检查缓存 —— 旧版每帧写 sizeDelta/anchoredPosition/color
        // （RectTransform 写触发 layout dirty、color 写触发 Canvas 重批），位移 <2px 且状态未变则跳过
        private readonly Vector2[] _dotLastPos = new Vector2[MaxZombieDots];
        private readonly float[] _dotLastSize = new float[MaxZombieDots];
        private readonly bool[] _dotLastMother = new bool[MaxZombieDots];

        private void UpdateZombieDots()
        {
            if (_zombieDots == null) return;
            var player = FpsPlayerController.Instance;
            bool show = _minimapMatch != null && player != null && !player.IsDead
                        && _minimapImage != null && _minimapImage.gameObject.activeInHierarchy;
            var zs = show ? _minimapMatch.Zombies : null;
            Vector3 pp = show ? player.transform.position : Vector3.zero;

            for (int i = 0; i < _zombieDots.Length; i++)
            {
                var img = _zombieDots[i];
                if (img == null) continue;
                if (zs == null || i >= zs.Count || zs[i] == null || zs[i].IsDead)
                {
                    if (img.enabled) img.enabled = false;
                    continue;
                }

                // RT 视场 50×50m、固定朝北 → 世界偏移直接线性映射到 194px 画面
                Vector3 d = zs[i].transform.position - pp;
                float px = d.x / 50f * 194f, py = d.z / 50f * 194f;
                if (Mathf.Abs(px) > 92f || Mathf.Abs(py) > 92f)
                {
                    if (img.enabled) img.enabled = false;   // 出界
                    continue;
                }

                bool mother = zs[i].IsMother;
                var rt = img.rectTransform;
                float size = mother ? 13f : 9f;
                bool needWrite = !img.enabled ||
                    Mathf.Abs(rt.anchoredPosition.x - _dotLastPos[i].x) > 2f ||
                    Mathf.Abs(rt.anchoredPosition.y - _dotLastPos[i].y) > 2f ||
                    size != _dotLastSize[i] || mother != _dotLastMother[i];
                if (!needWrite) continue;

                rt.anchoredPosition = new Vector2(px, py);
                rt.sizeDelta = new Vector2(size, size);
                img.color = mother ? new Color(1f, 0.12f, 0.12f) : new Color(1f, 0.35f, 0.3f);
                img.enabled = true;
                _dotLastPos[i] = rt.anchoredPosition;
                _dotLastSize[i] = size;
                _dotLastMother[i] = mother;
            }
        }

        /// <summary>居中准星 —— 横竖两条 2px 白线（80% 不透明度，不打贴图）</summary>
        private void BuildCrosshair()
        {
            _crossRect = new GameObject("Crosshair", typeof(RectTransform)).GetComponent<RectTransform>();
            _crossRect.SetParent(transform, false);
            _crossRect.anchorMin = _crossRect.anchorMax = _crossRect.pivot = new Vector2(0.5f, 0.5f);
            _crossRect.sizeDelta = new Vector2(20f, 20f);
            _crossRect.localPosition = Vector3.zero;

            Color lineColor = new Color(1f, 1f, 1f, 0.8f);
            MakeBar(_crossRect, "H", new Vector2(20f, 2f), lineColor);   // 横线
            MakeBar(_crossRect, "V", new Vector2(2f, 20f), lineColor);   // 竖线
        }

        /// <summary>快捷创建一条纯色 Image（准星/条形基元共用）</summary>
        private static Image MakeBar(RectTransform parent, string name, Vector2 size, Color color)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.localPosition = Vector3.zero;
            var img = rect.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;   // HUD 不拦截点击 —— 铁律级 UI 规范
            return img;
        }

        /// <summary>左下生命数值 —— 【2026-11 需求】移除血条，仅保留大号数字（如 100）</summary>
        private void BuildHpBar()
        {
            var root = new GameObject("HpBlock", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0f, 0f);
            root.anchoredPosition = new Vector2(28f, 20f);
            root.sizeDelta = new Vector2(180f, 44f);

            // 数值（大号、带描边；无背景条/填充条）
            _hpText = CreateText(root, "HpText", "100", 34,
                TextAnchor.LowerLeft, Vector2.zero);
            _hpText.fontStyle = FontStyle.Bold;
            var hrt = _hpText.rectTransform;
            hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0f, 0f);
            hrt.anchoredPosition = Vector2.zero;
            hrt.sizeDelta = new Vector2(180f, 44f);
            AddTextOutline(_hpText);
        }

        /// <summary>右下弹药块 —— "35/140" 大字 + 武器名 + 强化提示</summary>
        private void BuildAmmoBlock()
        {
            var root = new GameObject("AmmoBlock", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, 0f);
            root.anchoredPosition = new Vector2(-28f, 20f);
            root.sizeDelta = new Vector2(240f, 118f);   // 加高到 118：顶部腾出"换弹中…"一行

            _weaponText = CreateText(root, "WeaponText", "AK47", 16,
                TextAnchor.UpperRight, new Vector2(0f, 64f));
            _ammoText = CreateText(root, "AmmoText", "35/140", 30,
                TextAnchor.UpperRight, new Vector2(0f, 28f));
            _ammoText.fontStyle = FontStyle.Bold;

            // 换弹提示 —— 弹药块顶部（y94 在武器名上方，与 y0 的强化提示互不冲突）
            _reloadText = CreateText(root, "ReloadText", "换弹中…", 16,
                TextAnchor.UpperRight, new Vector2(0f, 94f));
            _reloadText.color = new Color(1f, 0.75f, 0.3f);
            _reloadText.gameObject.SetActive(false);

            _boostText = CreateText(root, "BoostText", "英雄武器强化中！", 18,
                TextAnchor.UpperRight, new Vector2(0f, 0f));
            _boostText.color = new Color(1f, 0.85f, 0.15f);
            _boostText.gameObject.SetActive(false);

            // 【2026-11 修"子弹数显示不全/看不清"】CreateText 默认 100×100 居中盒 +
            // Wrap 会截断 "35/140"；显式拉成整块宽度、右上锚定、溢出可见，并加深色描边
            SetupRightText(_boostText, 0f, 22f);
            SetupRightText(_reloadText, 24f, 22f);
            SetupRightText(_weaponText, 48f, 22f);
            SetupRightText(_ammoText, 70f, 44f);
        }

        /// <summary>把弹药块的文本改成"右上锚定、整块宽、不截断"并加深色描边（亮场景可读性）</summary>
        private static void SetupRightText(Text t, float topOffset, float height)
        {
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(0f, -topOffset);
            rt.sizeDelta = new Vector2(0f, height);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            AddTextOutline(t);
        }

        /// <summary>HUD 文字深色描边 —— 强光/天空背景下保证可读（2026-11）</summary>
        private static void AddTextOutline(Text t)
        {
            if (t == null || t.GetComponent<Outline>() != null) return;
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.9f);
            o.effectDistance = new Vector2(1.6f, -1.6f);
        }

        /// <summary>
        /// 快捷创建 Text —— 字体走项目惯例 LegacyRuntime.ttf（DialoguePanel/ChoicePanel 同款），
        /// 全部 raycastTarget=false（HUD 元素绝不拦截鼠标）
        /// </summary>
        private static Text CreateText(RectTransform parent, string name, string content,
            int fontSize, TextAnchor anchor, Vector2 localPos)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.localPosition = localPos;   // 先放局部位置，锚定细节由调用方按需覆盖

            var text = rect.gameObject.AddComponent<Text>();
            text.text = content;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        // ================================================================
        // 【生化Z】技能点/能量/士气/英雄横幅（PRD v1.0 §6 UI 布局）
        //   正下方居中：技能点 可用/总获得（总获得 = 等级）
        //   HP 条下方：能量条
        //   技能清单：统一在 O 技能面板查看（2026-11：右下图标行已移除，避免与面板不一致）
        //   左上：士气百分比；顶部中央：英雄决战横幅
        // 全部脏检查 —— 值不变不写（本项目 HUD 性能铁律）
        // ================================================================

        private Image _energyFill;
        private Text _xpText;
        private Text _moraleText;
        private Text _heroBanner;
        private Text _spectateText;        // 【2026-11 观战】玩家死亡后的观战提示
        private Text _crateHintText;       // 【2026-12-05】补给箱 E 交互提示（站到箱旁才显示）
        private bool _crateHintShown;

        // ---- 【2026-12-06 用户需求】右下角「当前阵营生效技能」清单 ----
        private Text _activeSkillsText;
        private FpsPlayerController _activeSkillsPlayer;
        private BioZProgression _activeSkillsProg;
        private int _activeSkillsCount = -1;
        private SkillFaction _activeSkillsFaction;

        // ---- 【2026-12-06 用户需求】补给箱追踪 HUD（每个箱子一条：距离 + 方向箭头）----
        private const int MaxCrateTrackers = 16;
        private sealed class CrateTrackerItem
        {
            public RectTransform root;
            public Image arrow;
            public Text text;
            public bool visible;
            public string lastText;
        }
        private readonly List<CrateTrackerItem> _crateTrackers = new List<CrateTrackerItem>(MaxCrateTrackers);
        private readonly List<Vector3> _cratePositions = new List<Vector3>(MaxCrateTrackers);
        private Camera _crateTrackerCam;

        private int _bzLastEnergyPct = -1;
        private int _bzLastMoralePct = -1;
        private bool _bzLastHero;
        private bool _bzLastSpectate;
        private string _bzLastSpectateWho;   // 【2026-12-05】观战对象名脏检查（旧版每帧写字符串 → 每帧 GC + Canvas 重批）
        private int _bzLastPoints = -1;
        private int _bzLastLevel = -1;

        // ---- 【2026-12-09 用户需求】僵尸形态 G 技能 HUD（名称 + 图标 + 冷却/生效倒计时）----
        private RectTransform _zgRoot;
        private Image _zgIconBg;
        private Text _zgIconText;
        private Text _zgNameText;
        private Text _zgStateText;
        private bool _zgShown;
        private string _zgLastCache;   // 名称|图标文字|状态 —— 不变不写（HUD 脏检查铁律）

        private void BuildBioZBlock()
        {
            // ---- 技能点（屏幕正下方居中 —— 2026-12-06 用户需求：经验等级已移除，这里只显示技能点）----
            _xpText = CreateText((RectTransform)transform, "XpText", "技能点 0/0", 20,
                TextAnchor.MiddleCenter, Vector2.zero);
            var xrt = _xpText.rectTransform;
            xrt.anchorMin = xrt.anchorMax = new Vector2(0.5f, 0f);
            xrt.pivot = new Vector2(0.5f, 0f);
            xrt.anchoredPosition = new Vector2(0f, 26f);
            xrt.sizeDelta = new Vector2(760f, 30f);
            _xpText.color = new Color(0.55f, 0.88f, 1f, 0.95f);
            AddTextOutline(_xpText);

            // ---- 【2026-12-05】补给箱 E 交互提示（XP 上方，站到箱旁才显示）----
            _crateHintText = CreateText((RectTransform)transform, "CrateHint", "按 [E] 拾取补给箱", 20,
                TextAnchor.MiddleCenter, Vector2.zero);
            var crt = _crateHintText.rectTransform;
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0f);
            crt.pivot = new Vector2(0.5f, 0f);
            crt.anchoredPosition = new Vector2(0f, 62f);
            crt.sizeDelta = new Vector2(520f, 30f);
            _crateHintText.color = new Color(1f, 0.9f, 0.35f, 1f);
            _crateHintText.fontStyle = FontStyle.Bold;
            AddTextOutline(_crateHintText);
            _crateHintText.gameObject.SetActive(false);
            _crateHintShown = false;

            // ---- 【2026-12-06 用户需求】右下角：当前阵营生效技能（全部列出，弹药块上方）----
            _activeSkillsText = CreateText((RectTransform)transform, "ActiveSkills", "", 14,
                TextAnchor.LowerRight, Vector2.zero);
            var asrt = _activeSkillsText.rectTransform;
            asrt.anchorMin = asrt.anchorMax = asrt.pivot = new Vector2(1f, 0f);
            asrt.anchoredPosition = new Vector2(-24f, 150f);   // 上移 —— 不遮挡武器名/子弹数
            asrt.sizeDelta = new Vector2(360f, 640f);
            _activeSkillsText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _activeSkillsText.verticalOverflow = VerticalWrapMode.Overflow;
            _activeSkillsText.color = new Color(0.88f, 0.93f, 1f, 0.9f);
            AddTextOutline(_activeSkillsText);
            _activeSkillsText.gameObject.SetActive(false);

            // ---- 能量条（HP 条正下方）----
            var enRoot = new GameObject("EnergyBlock", typeof(RectTransform)).GetComponent<RectTransform>();
            enRoot.SetParent(transform, false);
            enRoot.anchorMin = enRoot.anchorMax = enRoot.pivot = new Vector2(0f, 0f);
            enRoot.anchoredPosition = new Vector2(28f, 8f);
            enRoot.sizeDelta = new Vector2(280f, 8f);
            var enBg = enRoot.gameObject.AddComponent<Image>();
            enBg.color = new Color(0f, 0f, 0f, 0.45f); enBg.raycastTarget = false;
            _energyFill = MakeBar(enRoot, "EnergyFill", new Vector2(280f, 8f), new Color(1f, 0.8f, 0.2f, 0.95f));
            _energyFill.rectTransform.anchorMin = new Vector2(0f, 0f);
            _energyFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            _energyFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            _energyFill.rectTransform.offsetMin = Vector2.zero;
            _energyFill.rectTransform.offsetMax = Vector2.zero;
            _energyFill.type = Image.Type.Filled;
            _energyFill.fillMethod = Image.FillMethod.Horizontal;
            _energyFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _energyFill.fillAmount = 0f;

            // （2026-11：右下技能图标行已移除 —— 技能清单统一在 O 面板查看，避免两处不一致）

            // ---- 士气（正上方，回合战绩比分板正下方居中 —— 2026-12-06 用户需求）----
            _moraleText = CreateText((RectTransform)transform, "Morale", "士气 100%", 18,
                TextAnchor.MiddleCenter, Vector2.zero);
            var mrt = _moraleText.rectTransform;
            mrt.anchorMin = mrt.anchorMax = new Vector2(0.5f, 1f);
            mrt.pivot = new Vector2(0.5f, 1f);
            mrt.anchoredPosition = new Vector2(0f, -84f);   // 比分板（y-12，高64）下方 8px
            mrt.sizeDelta = new Vector2(520f, 24f);   // 【2026-12-09】加宽：容纳“士气 110% · 伤害 ×1.10”
            _moraleText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _moraleText.color = new Color(1f, 0.85f, 0.35f, 1f);
            _moraleText.fontStyle = FontStyle.Bold;
            AddTextOutline(_moraleText);

            // ---- 英雄决战横幅（比分板下方居中）----
            _heroBanner = CreateText((RectTransform)transform, "HeroBanner", "⚡ 英雄决战 —— 僵尸陷入狂暴！⚡", 30,
                TextAnchor.MiddleCenter, Vector2.zero);
            var hrt = _heroBanner.rectTransform;
            hrt.anchorMin = hrt.anchorMax = new Vector2(0.5f, 1f);
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.anchoredPosition = new Vector2(0f, -92f);
            hrt.sizeDelta = new Vector2(600f, 40f);
            _heroBanner.color = new Color(1f, 0.75f, 0.2f);
            _heroBanner.gameObject.SetActive(false);
            AddTextOutline(_heroBanner);

            // ---- 观战提示（英雄横幅下方居中；玩家死亡后显示）----
            _spectateText = CreateText((RectTransform)transform, "SpectateBanner",
                "👁 观战中 —— 同阵营视角", 24, TextAnchor.MiddleCenter, Vector2.zero);
            var srt = _spectateText.rectTransform;
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 1f);
            srt.pivot = new Vector2(0.5f, 1f);
            srt.anchoredPosition = new Vector2(0f, -136f);
            srt.sizeDelta = new Vector2(700f, 36f);
            _spectateText.color = new Color(0.6f, 0.85f, 1f, 0.95f);
            _spectateText.gameObject.SetActive(false);
            AddTextOutline(_spectateText);

            BuildZombieGSkillBlock();
        }

        /// <summary>
        /// 【2026-12-09 用户需求】僵尸形态 G 技能 HUD —— 左下 HP 上方：
        /// 图标（就绪显示 G / 冷却显示剩余秒数 / 生效显示剩余秒数）+ 技能名 + 状态。
        /// 人类形态或普通级僵尸（无 G 技能）自动隐藏。
        /// </summary>
        private void BuildZombieGSkillBlock()
        {
            _zgRoot = new GameObject("ZombieSkillG", typeof(RectTransform)).GetComponent<RectTransform>();
            _zgRoot.SetParent(transform, false);
            _zgRoot.anchorMin = _zgRoot.anchorMax = _zgRoot.pivot = new Vector2(0f, 0f);
            _zgRoot.anchoredPosition = new Vector2(28f, 72f);   // HP 块上方
            _zgRoot.sizeDelta = new Vector2(300f, 56f);

            // 图标底 —— 方形技能图标（就绪金黄 / 冷却灰 / 生效绿）
            var icon = new GameObject("Icon", typeof(RectTransform)).GetComponent<RectTransform>();
            icon.SetParent(_zgRoot, false);
            icon.anchorMin = icon.anchorMax = icon.pivot = new Vector2(0f, 0.5f);
            icon.anchoredPosition = new Vector2(26f, 0f);
            icon.sizeDelta = new Vector2(52f, 52f);
            _zgIconBg = icon.gameObject.AddComponent<Image>();
            _zgIconBg.raycastTarget = false;
            _zgIconBg.color = new Color(0.95f, 0.75f, 0.2f, 0.9f);

            var iconOutline = icon.gameObject.AddComponent<Outline>();
            iconOutline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            iconOutline.effectDistance = new Vector2(2f, -2f);

            _zgIconText = CreateText(icon, "IconText", "G", 24, TextAnchor.MiddleCenter, Vector2.zero);
            var it = _zgIconText.rectTransform;
            it.anchorMin = Vector2.zero;
            it.anchorMax = Vector2.one;
            it.offsetMin = Vector2.zero;
            it.offsetMax = Vector2.zero;
            _zgIconText.color = new Color(0.08f, 0.08f, 0.08f, 1f);
            _zgIconText.fontStyle = FontStyle.Bold;

            // 技能名（图标右侧上方）
            _zgNameText = CreateText(_zgRoot, "SkillName", "狂暴疾行", 18,
                TextAnchor.MiddleLeft, Vector2.zero);
            var nr = _zgNameText.rectTransform;
            nr.anchorMin = nr.anchorMax = nr.pivot = new Vector2(0f, 0.5f);
            nr.anchoredPosition = new Vector2(60f, 10f);
            nr.sizeDelta = new Vector2(234f, 24f);
            _zgNameText.color = new Color(1f, 0.9f, 0.55f, 1f);
            _zgNameText.fontStyle = FontStyle.Bold;
            AddTextOutline(_zgNameText);

            // 状态（就绪 / 冷却 12s / 生效中 4s）
            _zgStateText = CreateText(_zgRoot, "SkillState", "就绪", 14,
                TextAnchor.MiddleLeft, Vector2.zero);
            var sr = _zgStateText.rectTransform;
            sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(0f, 0.5f);
            sr.anchoredPosition = new Vector2(60f, -12f);
            sr.sizeDelta = new Vector2(234f, 20f);
            _zgStateText.color = new Color(0.75f, 0.85f, 0.75f, 1f);
            AddTextOutline(_zgStateText);

            _zgShown = false;
            _zgLastCache = null;
            _zgRoot.gameObject.SetActive(false);
        }

        /// <summary>每帧轮询玩家 progression + 比赛状态（脏检查写 UI）</summary>
        private void UpdateBioZHud()
        {
            var player = FpsPlayerController.Instance;
            // 【2026-12-13 修"感染后可用技能点归零"】僵尸形态实际持有技能点的是替身成长表；
            // 人类表在感染时已被 TakeAllSkillPoints 清零（总点数=等级仍正常）→ HUD 必须读 ActiveProgression
            var prog = player != null ? player.ActiveProgression : null;
            if (_scoreMatch == null) _scoreMatch = FindObjectOfType<BiochemicalMatchBase>();

            // 技能点（正下方居中文字：2026-12-06 用户需求 —— 经验等级已移除，改为只显示技能点）
            if (prog != null)
            {
                // 技能点（可用/总获得 = 等级；点数或等级变化才写 —— HUD 脏检查铁律）
                int pts = prog.SkillPoints;
                int total = prog.TotalEarnedSkillPoints;
                if (pts != _bzLastPoints || total != _bzLastLevel)
                {
                    _bzLastPoints = pts;
                    _bzLastLevel = total;
                    string suffix = prog.AllSkillsLearned ? "（已学完）" : "";
                    _xpText.text = $"技能点 {pts}/{total}{suffix}";
                }

                int enPct = Mathf.CeilToInt(prog.Energy / BioZConfig.EnergyMax * 100f);
                if (enPct != _bzLastEnergyPct)
                {
                    _bzLastEnergyPct = enPct;
                    _energyFill.fillAmount = Mathf.Clamp01(enPct / 100f);
                }
            }
            else if (_bzLastPoints != -1)
            {
                // 玩家销毁期（场景重建）—— 归位空态一次
                _bzLastEnergyPct = -1; _bzLastPoints = -1; _bzLastLevel = -1;
                _xpText.text = "技能点 0/0";
                _energyFill.fillAmount = 0f;
            }

            // 士气（总百分比，常驻显示：100% = 原伤害，每少 1 名人类 +10%）
            // 【2026-12-09 用户需求】直接显示“伤害倍率”，让增益一眼可见；≥110% 时变为橙红高亮。
            int moralePct = _scoreMatch != null ? Mathf.RoundToInt(_scoreMatch.MoraleBonusMul * 100f) : 100;
            if (moralePct != _bzLastMoralePct)
            {
                _bzLastMoralePct = moralePct;
                _moraleText.text = $"士气 {moralePct}% · 伤害 ×{moralePct / 100f:0.00}";
                _moraleText.color = moralePct >= 110
                    ? new Color(1f, 0.55f, 0.2f, 1f)
                    : new Color(1f, 0.85f, 0.35f, 1f);
            }

            // 英雄横幅
            bool hero = _scoreMatch != null && _scoreMatch.IsHeroPhase;
            if (hero != _bzLastHero)
            {
                _bzLastHero = hero;
                _heroBanner.gameObject.SetActive(hero);
            }

            // 【2026-11 观战】玩家死亡后显示观战提示（含当前跟随对象名）
            bool spectating = _scoreMatch != null && _scoreMatch.IsSpectating;
            if (spectating != _bzLastSpectate)
            {
                _bzLastSpectate = spectating;
                _spectateText.gameObject.SetActive(spectating);
                _bzLastSpectateWho = "\u0001";   // 哨兵值 —— 进入观战后第一帧必定刷新一次文本
            }
            if (spectating)
            {
                string who = _scoreMatch.SpectateTargetName;
                if (who != _bzLastSpectateWho)
                {
                    _bzLastSpectateWho = who;
                    _spectateText.text = who != null ? $"👁 观战中 —— {who}" : "👁 观战中";
                }
            }
            else
            {
                _bzLastSpectateWho = null;   // 退出观战 —— 下次进入强制刷新一次
            }

            UpdateZombieGSkillHud();
        }

        /// <summary>
        /// 【2026-12-09 用户需求】僵尸 G 技能 HUD：
        ///   · 玩家为僵尸形态且当前形态有 G 技能（进化级/母体/终结者）时显示；
        ///   · 图标：就绪显示 G / 冷却显示剩余整秒 / 生效中显示增益剩余整秒；
        ///   · 右侧显示技能名与状态文字，全部脏检查（数值不变不写 UI）。
        /// </summary>
        private void UpdateZombieGSkillHud()
        {
            if (_zgRoot == null) return;

            var player = FpsPlayerController.Instance;
            ZombieEnemy z = (player != null && !player.IsDead && player.IsZombieForm)
                ? player.ZombieProxy : null;
            bool show = z != null && z.HasSkillG;
            if (show != _zgShown)
            {
                _zgShown = show;
                _zgRoot.gameObject.SetActive(show);
            }
            if (!show) return;

            float cd = z.SkillGCooldownRemaining;
            bool active = z.SkillGActive;
            float buff = z.SkillGBuffRemaining;

            string iconStr;
            string state;
            Color iconColor;
            Color stateColor;
            if (active)
            {
                iconStr = Mathf.CeilToInt(buff).ToString();
                state = "生效中";
                iconColor = new Color(0.3f, 0.9f, 0.4f, 0.92f);
                stateColor = new Color(0.45f, 1f, 0.55f, 1f);
            }
            else if (cd > 0f)
            {
                iconStr = Mathf.CeilToInt(cd).ToString();
                state = "冷却中";
                iconColor = new Color(0.32f, 0.32f, 0.36f, 0.9f);
                stateColor = new Color(0.7f, 0.72f, 0.75f, 1f);
            }
            else
            {
                iconStr = "G";
                state = "就绪";
                iconColor = new Color(0.95f, 0.75f, 0.2f, 0.92f);
                stateColor = new Color(1f, 0.9f, 0.5f, 1f);
            }

            string name = z.SkillGName;
            string cache = name + "|" + iconStr + "|" + state;
            if (cache == _zgLastCache) return;
            _zgLastCache = cache;
            _zgNameText.text = name;
            _zgIconText.text = iconStr;
            _zgIconText.color = (active || cd > 0f) ? Color.white : new Color(0.08f, 0.08f, 0.08f, 1f);
            _zgIconBg.color = iconColor;
            _zgStateText.text = state;
            _zgStateText.color = stateColor;
        }

        // ================================================================
        // 【2026-12-06 用户需求】右下角「当前阵营生效技能」清单
        //   · 人类形态列人类技能（随迁过来的僵尸技能休眠，不展示）
        //   · 僵尸形态列僵尸技能
        //   · 技能数量/阵营/玩家变化时才重建文本（HUD 脏检查铁律）
        // ================================================================

        private void UpdateActiveSkillsList()
        {
            if (_activeSkillsText == null) return;

            FpsPlayerController player = FpsPlayerController.Instance;
            if (player == null || player.IsDead)
            {
                HideActiveSkills();
                return;
            }

            BioZProgression prog = player.ActiveProgression;
            if (prog == null || prog.Skills.Count == 0)
            {
                HideActiveSkills();
                return;
            }

            // 已是最新（同一玩家/同一进度表/数量与阵营未变）→ 不重建
            if (player == _activeSkillsPlayer && prog == _activeSkillsProg
                && prog.Skills.Count == _activeSkillsCount
                && prog.Faction == _activeSkillsFaction)
            {
                return;
            }

            _activeSkillsPlayer = player;
            _activeSkillsProg = prog;
            _activeSkillsCount = prog.Skills.Count;
            _activeSkillsFaction = prog.Faction;

            string text = "";
            int shown = 0;
            for (int i = 0; i < prog.Skills.Count; i++)
            {
                MutationSkillInstance inst = prog.Skills[i];
                if (inst == null || !prog.IsSkillEffectiveForHost(inst.Def)) continue;
                text += (shown == 0 ? "" : "\n") + inst.Def.name;   // 不再显示"生效技能"标题行
                shown++;
            }

            if (shown == 0)
            {
                HideActiveSkills();
                return;
            }

            _activeSkillsText.text = text;
            if (!_activeSkillsText.gameObject.activeSelf)
                _activeSkillsText.gameObject.SetActive(true);
        }

        private void HideActiveSkills()
        {
            if (_activeSkillsText != null && _activeSkillsText.gameObject.activeSelf)
                _activeSkillsText.gameObject.SetActive(false);
            _activeSkillsPlayer = null;
            _activeSkillsProg = null;
            _activeSkillsCount = -1;
        }

        // ================================================================
        // 【2026-12-06 用户需求】补给箱追踪 HUD
        //   · 始终追踪"最近的补给箱"，显示水平距离（米）
        //   · 箱子在屏幕内：图标浮在箱子正上方，箭头朝下指箱子
        //   · 箱子在屏幕外/身后：图标贴屏幕边缘，箭头指向该转头的方向
        //   · 每帧跟随视角变化；没有箱子 / 玩家是僵尸或死亡时隐藏
        // ================================================================

        private void BuildCrateTracker()
        {
            // 预建 16 条追踪项（每个箱子一条）—— 运行时只改位置/文案
            for (int i = 0; i < MaxCrateTrackers; i++)
            {
                var root = new GameObject($"CrateTracker_{i}", typeof(RectTransform)).GetComponent<RectTransform>();
                root.SetParent(transform, false);
                root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
                root.sizeDelta = new Vector2(140f, 60f);
                root.anchoredPosition = Vector2.zero;

                var arrowGo = new GameObject("Arrow", typeof(RectTransform));
                var arrow = arrowGo.AddComponent<Image>();
                arrow.sprite = GetCrateArrowSprite();
                arrow.color = new Color(1f, 0.85f, 0.25f, 0.95f);
                arrow.raycastTarget = false;
                var art = arrow.rectTransform;
                art.SetParent(root, false);
                art.anchorMin = art.anchorMax = art.pivot = new Vector2(0.5f, 0.5f);
                art.sizeDelta = new Vector2(26f, 26f);
                art.anchoredPosition = Vector2.zero;

                var text = CreateText(root, "Dist", "", 18, TextAnchor.MiddleCenter, Vector2.zero);
                var trt = text.rectTransform;
                trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 0.5f);
                trt.anchoredPosition = new Vector2(0f, -26f);
                trt.sizeDelta = new Vector2(240f, 24f);
                text.color = new Color(1f, 0.9f, 0.45f, 1f);
                text.fontStyle = FontStyle.Bold;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                AddTextOutline(text);

                root.gameObject.SetActive(false);
                _crateTrackers.Add(new CrateTrackerItem
                {
                    root = root, arrow = arrow, text = text, visible = false, lastText = null
                });
            }
        }

        private void UpdateCrateTracker()
        {
            if (_crateTrackers.Count == 0) return;

            FpsPlayerController player = FpsPlayerController.Instance;
            if (player == null || player.IsDead || player.IsZombieForm)
            {
                HideAllCrateTrackers();
                return;
            }

            if (_scoreMatch == null) _scoreMatch = FindObjectOfType<BiochemicalMatchBase>();
            if (_scoreMatch == null || _scoreMatch.IsEnded)
            {
                HideAllCrateTrackers();
                return;
            }

            // 【2026-12-06 用户需求】显示场上每一个补给箱的距离，而不是只显示最近一个
            _scoreMatch.GetSupplyCratePositions(_cratePositions);
            if (_cratePositions.Count == 0)
            {
                HideAllCrateTrackers();
                return;
            }

            Camera cam = _crateTrackerCam;
            if (cam == null) { cam = Camera.main; _crateTrackerCam = cam; }
            if (cam == null)
            {
                HideAllCrateTrackers();
                return;
            }

            var hudRect = (RectTransform)transform;
            // 面板半尺寸 + 边缘留白（HUD 局部单位）
            Vector2 half = hudRect.rect.size * 0.5f;
            const float margin = 80f;
            Vector2 limit = new Vector2(Mathf.Max(1f, half.x - margin), Mathf.Max(1f, half.y - margin));
            Vector3 playerPos = player.transform.position;

            int shown = 0;
            for (int i = 0; i < _cratePositions.Count && shown < _crateTrackers.Count; i++)
            {
                Vector3 cratePos = _cratePositions[i] + Vector3.up * 0.6f;   // 箱子中心稍上
                Vector3 vp = cam.WorldToViewportPoint(cratePos);
                bool behind = vp.z <= 0f;

                // 相机空间方向（右/上）—— 正后方也能得到正确的左右/上下指向
                Vector3 localDir = cam.transform.InverseTransformPoint(cratePos);
                Vector2 dir = new Vector2(localDir.x, localDir.y);
                if (dir.sqrMagnitude < 0.0001f) dir = Vector2.down;
                dir.Normalize();

                // 背后目标：从屏幕中心沿方向推到屏幕外，再交给下面的边缘钳制
                Vector2 screenPoint = behind
                    ? new Vector2(Screen.width, Screen.height) * 0.5f + dir * Mathf.Max(Screen.width, Screen.height)
                    : (Vector2)cam.WorldToScreenPoint(cratePos);

                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        hudRect, screenPoint, null, out Vector2 targetLocal))
                {
                    continue;
                }

                bool onScreen = !behind
                    && Mathf.Abs(targetLocal.x) <= limit.x
                    && Mathf.Abs(targetLocal.y) <= limit.y;

                Vector2 anchored;
                Vector2 arrowDir;
                if (onScreen)
                {
                    anchored = new Vector2(
                        Mathf.Clamp(targetLocal.x, -limit.x, limit.x),
                        Mathf.Clamp(targetLocal.y + 52f, -limit.y, limit.y));   // 浮在箱子上方
                    arrowDir = Vector2.down;   // 箭头朝下指箱子
                }
                else
                {
                    anchored = new Vector2(
                        Mathf.Clamp(targetLocal.x, -limit.x, limit.x),
                        Mathf.Clamp(targetLocal.y, -limit.y, limit.y));
                    arrowDir = targetLocal - anchored;
                    if (arrowDir.sqrMagnitude < 0.0001f) arrowDir = dir;
                    arrowDir.Normalize();
                }

                CrateTrackerItem item = _crateTrackers[shown];
                item.root.anchoredPosition = anchored;

                // 贴到屏幕下边缘时把距离文字翻到箭头上方，避免被裁掉
                item.text.rectTransform.anchoredPosition = new Vector2(0f, anchored.y < 0f ? 26f : -26f);

                // 箭头默认朝上 → 旋转到目标方向
                float angle = Mathf.Atan2(arrowDir.y, arrowDir.x) * Mathf.Rad2Deg - 90f;
                item.arrow.rectTransform.localEulerAngles = new Vector3(0f, 0f, angle);

                // 距离用水平距离（跑图直觉），文本变化才写（HUD 脏检查铁律）
                float dist = Vector2.Distance(
                    new Vector2(playerPos.x, playerPos.z),
                    new Vector2(_cratePositions[i].x, _cratePositions[i].z));
                string label = $"箱 {Mathf.RoundToInt(dist)}m";
                if (item.lastText != label)
                {
                    item.lastText = label;
                    item.text.text = label;
                }

                if (!item.visible)
                {
                    item.visible = true;
                    item.root.gameObject.SetActive(true);
                }
                shown++;
            }

            // 本帧没用到的追踪项隐藏（箱子被拾取/数量减少）
            for (int i = shown; i < _crateTrackers.Count; i++)
                HideCrateTracker(_crateTrackers[i]);
        }

        private void HideAllCrateTrackers()
        {
            for (int i = 0; i < _crateTrackers.Count; i++)
                HideCrateTracker(_crateTrackers[i]);
        }

        private static void HideCrateTracker(CrateTrackerItem item)
        {
            if (item == null || !item.visible) return;
            item.visible = false;
            item.root.gameObject.SetActive(false);
        }

        /// <summary>程序化箭头图标（默认朝上）—— 内置字体没有可靠的箭头字形</summary>
        private static Sprite _crateArrowSprite;
        private static Sprite GetCrateArrowSprite()
        {
            if (_crateArrowSprite != null) return _crateArrowSprite;

            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[S * S];
            var white = new Color32(255, 255, 255, 255);

            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float nx = (x + 0.5f - S * 0.5f) / (S * 0.5f);
                    float ny = (y + 0.5f - S * 0.5f) / (S * 0.5f);
                    if (ny < -0.55f || ny > 0.82f) continue;

                    // 底宽顶尖的三角箭头（y 向上）
                    float t = Mathf.InverseLerp(-0.55f, 0.82f, ny);
                    float halfWidth = Mathf.Lerp(0.72f, 0.05f, t);
                    if (Mathf.Abs(nx) <= halfWidth) px[y * S + x] = white;
                }

            tex.SetPixels32(px);
            tex.Apply();
            _crateArrowSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
            _crateArrowSprite.name = "CrateArrowIcon";
            return _crateArrowSprite;
        }
    }
}
