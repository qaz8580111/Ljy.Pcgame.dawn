/**
 * SceneLoadingOverlay.cs
 * ------------------------------------------------------
 * 【2026-12-03 用户需求】CS/CF 式全屏加载遮罩 —— 修"进图时 1~2s 绿幕/花屏观感"
 *
 * 根因：《曙光》等程序化场景由构建器协程分帧搭建，期间 FPS 相机已在渲染
 * 半成品场景（空 Skybox/未就绪渲染目标）—— 画面"从无到有"拼出来就是绿幕感。
 *
 * 方案：加载开始（OnSceneChangedEvent）立即用不透明黑色遮罩盖住全屏 +
 *       地图名 + 动态进度条；场景构建完成（OnSceneLoadedEvent）后
 *       最少驻留 0.6s 再 0.35s 淡出 —— 半成品渲染期玩家全程看不到。
 *
 * 实现要点：
 *   · 纯代码构建独立 Canvas（sortingOrder=500 压过 HUD/暂停/技能面板）
 *   · DontDestroyOnLoad 自注册（RuntimeInitializeOnLoadMethod）—— 零场景依赖
 *   · 全程用 unscaled time：加载中 timeScale 可能被暂停链路置 0
 *   · 出错降级路径也会发 OnSceneLoadedEvent —— 遮罩保证必然收回，不会卡黑屏
 */

using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Dawn.Core;

namespace Dawn.Scene
{
    public class SceneLoadingOverlay : MonoBehaviour
    {
        private static SceneLoadingOverlay _inst;

        private const int SortOrder = 500;         // 压过 HUD(100)/BioZ 面板(200)
        private const float MinHoldSec = 0.6f;     // 构建完成后的最短驻留（防闪烁）
        private const float FadeOutSec = 0.35f;    // 淡出时长
        private const float BarSpeed = 0.55f;      // 假进度条推进速度（到 88% 缓行）

        private CanvasGroup _cg;          // 整体透明度
        private Text _titleText;          // 地图名/提示标题
        private Image _barFill;           // 进度条填充
        private float _shownAt;           // 本次显示的 unscaled 时间戳
        private float _barValue;          // 当前假进度 0~1
        private bool _visible;
        private Coroutine _fadeCo;

        // ---- 加载中的滚动点点动画 ----
        private float _dotTimer;
        private int _dotCount;
        private string _titleBase = "";   // 标题不带点点的基础文案（点点动画直接拼接，避免反复裁剪）

        /// <summary>场景显示名映射（注册表键 → 玩家友好的地图名；未命中直接显示键名）</summary>
        private static readonly System.Collections.Generic.Dictionary<string, string> SceneNames
            = new System.Collections.Generic.Dictionary<string, string>
            {
                { "Dawn_Dust", "沙漠" },
            };

        private static readonly string[] Tips =
        {
            "提示：近战轻击快速连点，重击蓄力后伤害与击退更强",
            "提示：爆头造成暴击伤害，搭配高伤害武器快速击杀",
            "提示：感染后获得僵尸技能，按 O 查看技能面板",
            "提示：按 Tab 查看战绩表 —— 战绩整场比赛累计",
            "提示：拾取补给箱可获得伤害强化与新武器",
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (_inst != null) return;
            var go = new GameObject("[SceneLoadingOverlay]");
            _inst = go.AddComponent<SceneLoadingOverlay>();
            DontDestroyOnLoad(go);

            // 【2026-12-03 修"主菜单不显示"】UI 严禁在此刻构建 ——
            // UIManager.EnsureUIInfrastructure 用 FindObjectOfType<Canvas>() 探测主画布，
            // 这时抢先创建 Canvas 会被它误认成 MainCanvas → 主菜单挂到遮罩画布下
            // 继承 alpha=0 → 菜单存在但完全不可见。改为首次加载事件时惰性构建
            // （那时 GameBootstrap/UIManager 早已就绪，不竞争"第一个 Canvas"）。
            EventBus.Subscribe<OnSceneChangedEvent>(_inst.OnSceneChanged);
            EventBus.Subscribe<OnSceneLoadedEvent>(_inst.OnSceneLoaded);
        }

        // ================================================================
        // 事件 —— 加载开始盖屏 / 加载完成收回
        // ================================================================

        private void OnSceneChanged(OnSceneChangedEvent e)
        {
            // 【2026-12-04 用户需求】回合内场景重建不显示加载界面 ——
            // "正在进入 XXX" 只在真正开局/切故事时出现，回合之间交给回合结算文字。
            if (e != null && e.suppressLoadingScreen)
            {
                HideImmediate();
                return;
            }

            // 惰性构建 —— 首次加载时才创建 Canvas（见 Bootstrap 注释）
            if (_cg == null) BuildUI();

            if (_titleText != null)
            {
                string map = e != null && !string.IsNullOrEmpty(e.sceneName)
                    ? (SceneNames.TryGetValue(e.sceneName, out var n) ? n : e.sceneName)
                    : "";
                _titleBase = string.IsNullOrEmpty(map) ? "加 载 中" : $"正在进入  {map}";
                _titleText.text = _titleBase;
            }
            _barValue = 0f;
            _shownAt = Time.unscaledTime;
            _visible = true;

            if (_fadeCo != null) { StopCoroutine(_fadeCo); _fadeCo = null; }
            _cg.alpha = 1f;                       // 立即不透明 —— 一帧都不露半成品画面
            _cg.blocksRaycasts = true;
        }

        private void OnSceneLoaded(OnSceneLoadedEvent e)
        {
            if (!_visible) return;
            _barValue = 1f;
            float remain = Mathf.Max(0f, MinHoldSec - (Time.unscaledTime - _shownAt));
            if (_fadeCo != null) StopCoroutine(_fadeCo);
            _fadeCo = StartCoroutine(FadeOutAfter(remain));
        }

        private IEnumerator FadeOutAfter(float wait)
        {
            if (wait > 0f) yield return new WaitForSecondsRealtime(wait);
            float t = 0f;
            while (t < FadeOutSec)
            {
                t += Time.unscaledDeltaTime;
                _cg.alpha = 1f - Mathf.Clamp01(t / FadeOutSec);
                yield return null;
            }
            _cg.alpha = 0f;
            _cg.blocksRaycasts = false;
            _visible = false;
            _fadeCo = null;
        }

        /// <summary>立即隐藏（回合重建屏蔽加载界面时调用，不播淡出）</summary>
        private void HideImmediate()
        {
            if (_fadeCo != null) { StopCoroutine(_fadeCo); _fadeCo = null; }
            _visible = false;
            if (_cg != null)
            {
                _cg.alpha = 0f;
                _cg.blocksRaycasts = false;
            }
        }

        // ================================================================
        // UI 构建（一次性）
        // ================================================================

        private void BuildUI()
        {
            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortOrder;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            _cg = canvasGo.AddComponent<CanvasGroup>();
            _cg.alpha = 0f;
            _cg.blocksRaycasts = false;   // 透明时不挡点击
            // Canvas 常驻活动，显隐全靠 CanvasGroup.alpha（SetActive 切换会让 Update 与渲染状态脱节）

            var root = canvasGo.transform;

            // ---- 全屏黑底 ----
            var bg = NewRect(root, "Bg", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var bgImg = bg.gameObject.AddComponent<Image>();
            bgImg.color = new Color(0.03f, 0.04f, 0.06f, 1f);

            // ---- 中央标题（地图名）----
            _titleText = NewText(root, "Title", 40, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.62f), new Vector2(1200f, 60f));
            _titleText.fontStyle = FontStyle.Bold;

            // ---- 进度条（底槽 + 填充）----
            var barBg = NewRect(root, "BarBg", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(560f, 10f), new Vector2(0f, 0f));
            var barBgImg = barBg.gameObject.AddComponent<Image>();
            barBgImg.color = new Color(1f, 1f, 1f, 0.12f);

            var fill = NewRect(barBg, "Fill", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            fill.pivot = new Vector2(0f, 0.5f);
            fill.anchorMin = new Vector2(0f, 0f);
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            _barFill = fill.gameObject.AddComponent<Image>();
            _barFill.color = new Color(0.32f, 0.58f, 1f, 0.95f);   // 与战绩表同款蓝

            // ---- 底部提示（随机一条）----
            var tip = NewText(root, "Tip", 18, new Color(1f, 1f, 1f, 0.45f), TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.2f), new Vector2(1400f, 30f));
            tip.text = Tips[Random.Range(0, Tips.Length)];
        }

        private void Update()
        {
            if (!_visible) return;

            // 假进度：前快后缓，到 88% 后缓慢爬行 —— 加载完成时补满
            if (_barValue < 0.88f)
                _barValue = Mathf.Min(0.88f, _barValue + BarSpeed * Time.unscaledDeltaTime);
            else
                _barValue = Mathf.Min(0.97f, _barValue + 0.03f * Time.unscaledDeltaTime);
            if (_barFill != null)
                _barFill.rectTransform.anchorMax = new Vector2(_barValue, 1f);

            // 标题滚动点点（加载中…）—— 直接用基础文案拼接，避免反复裁剪
            _dotTimer += Time.unscaledDeltaTime;
            if (_dotTimer > 0.4f)
            {
                _dotTimer = 0f;
                _dotCount = (_dotCount + 1) % 4;
                if (_titleText != null)
                    _titleText.text = _titleBase + new string('·', _dotCount);
            }
        }

        // ================================================================
        // 小工具
        // ================================================================

        private static RectTransform NewRect(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 sizeDelta, Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = pos;
            return rt;
        }

        private static Text NewText(Transform parent, string name, int size, Color color,
            TextAnchor align, Vector2 anchor, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = sizeDelta;
            var t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            return t;
        }
    }
}
