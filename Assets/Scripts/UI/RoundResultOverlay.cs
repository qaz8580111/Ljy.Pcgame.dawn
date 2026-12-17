/**
 * RoundResultOverlay.cs
 * ------------------------------------------------------
 * 【2026-12-04 用户需求】回合结算结果覆盖层
 *
 * 行为：
 *   · 回合结束（MatchController.FinishMatch 发布 OnRoundResultEvent）→ **直接在游戏画面中央**
 *     显示绿色"游戏胜利" / 红色"游戏失败"（背景透明，不另起过场画面）
 *   · 2.5s 后再开始场景重建；重建期间背景转黑（遮住半成品场景），结果文字继续保留；
 *     同时 SceneLoadingOverlay 被标记 suppressLoadingScreen —— 不再出现"正在进入 XXX"
 *   · 系列赛结束（不再重建）文字显示 5s 后自动淡出
 *
 * 实现：纯代码 Canvas + DontDestroyOnLoad 自注册，零场景依赖；
 *       排序 520 压过加载遮罩(500)。
 */

using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Dawn.Core;

namespace Dawn.UI
{
    public class RoundResultOverlay : MonoBehaviour
    {
        private static RoundResultOverlay _inst;

        private const int SortOrder = 520;         // 压过加载遮罩（500）
        private const float FadeOutSec = 0.4f;     // 淡出时长
        private const float SeriesHoldSec = 5f;    // 系列赛结束后的停留时长（之后自动淡出）

        private CanvasGroup _cg;
        private Text _resultText;
        private Image _bgImage;                    // 仅回合重建期间变黑（遮住半成品场景）
        private bool _visible;
        private bool _holdThroughLoad;             // true = 回合重建中，保持覆盖
        private float _seriesHideAt = -1f;         // 系列赛结束自动淡出时刻（unscaled）
        private Coroutine _fadeCo;

        private static readonly Color WinColor = new Color(0.22f, 0.91f, 0.37f, 1f);   // 绿色
        private static readonly Color LoseColor = new Color(1f, 0.30f, 0.30f, 1f);     // 红色

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (_inst != null) return;
            var go = new GameObject("[RoundResultOverlay]");
            _inst = go.AddComponent<RoundResultOverlay>();
            DontDestroyOnLoad(go);

            EventBus.Subscribe<OnRoundResultEvent>(_inst.OnRoundResult);
            EventBus.Subscribe<OnSceneChangedEvent>(_inst.OnSceneChanged);
            EventBus.Subscribe<OnSceneLoadedEvent>(_inst.OnSceneLoaded);
        }

        // ================================================================
        // 事件
        // ================================================================

        private void OnRoundResult(OnRoundResultEvent e)
        {
            if (e == null) return;
            if (_cg == null) BuildUI();

            _resultText.text = e.playerWon ? "游戏胜利" : "游戏失败";
            _resultText.color = e.playerWon ? WinColor : LoseColor;

            // 【2026-12-04】回合结束时文字直接显示在游戏画面中央（透明背景），
            // 只有真正开始重建场景时才把背景变黑（遮住半成品场景，且不显示加载过场）。
            if (_bgImage != null)
                _bgImage.color = new Color(0.02f, 0.02f, 0.03f, 0f);

            _holdThroughLoad = !e.seriesOver;
            _seriesHideAt = e.seriesOver ? Time.unscaledTime + SeriesHoldSec : -1f;

            _visible = true;
            if (_fadeCo != null) { StopCoroutine(_fadeCo); _fadeCo = null; }
            _cg.alpha = 1f;
        }

        private void OnSceneChanged(OnSceneChangedEvent e)
        {
            // 回合重建 → 结果文字保留，并切到全黑背景遮住场景重建/加载界面
            if (_holdThroughLoad)
            {
                if (_bgImage != null)
                    _bgImage.color = new Color(0.02f, 0.02f, 0.03f, 1f);
                return;
            }
            // 其他场景切换（开新游戏/返回主菜单）→ 立即收起
            ForceHideImmediate();
        }

        private void OnSceneLoaded(OnSceneLoadedEvent e)
        {
            if (!_visible || !_holdThroughLoad) return;
            _holdThroughLoad = false;
            StartFadeOut();
        }

        // ================================================================
        // 运行时
        // ================================================================

        private void Update()
        {
            if (!_visible) return;
            if (_seriesHideAt > 0f && Time.unscaledTime >= _seriesHideAt)
            {
                _seriesHideAt = -1f;
                StartFadeOut();
            }
        }

        private void StartFadeOut()
        {
            if (!_visible) return;
            if (_fadeCo != null) StopCoroutine(_fadeCo);
            _fadeCo = StartCoroutine(FadeOutRoutine());
        }

        private IEnumerator FadeOutRoutine()
        {
            float t = 0f;
            while (t < FadeOutSec)
            {
                t += Time.unscaledDeltaTime;
                _cg.alpha = 1f - Mathf.Clamp01(t / FadeOutSec);
                yield return null;
            }
            _cg.alpha = 0f;
            _visible = false;
            _fadeCo = null;
        }

        /// <summary>立即收起（不淡出）—— 退出玩法/新游戏开始时清理残留</summary>
        public static void ForceHideImmediate()
        {
            if (_inst == null) return;
            if (_inst._fadeCo != null) { _inst.StopCoroutine(_inst._fadeCo); _inst._fadeCo = null; }
            _inst._visible = false;
            _inst._holdThroughLoad = false;
            _inst._seriesHideAt = -1f;
            if (_inst._cg != null) _inst._cg.alpha = 0f;
        }

        // ================================================================
        // UI 构建（惰性，一次）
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
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            _cg = canvasGo.AddComponent<CanvasGroup>();
            _cg.alpha = 0f;
            _cg.blocksRaycasts = false;   // 不挡 ESC/暂停菜单点击

            var root = canvasGo.transform;

            // 全屏不透明黑底 —— 回合重建期间完全遮住加载过场
            var bg = new GameObject("Bg", typeof(RectTransform)).GetComponent<RectTransform>();
            bg.SetParent(root, false);
            bg.anchorMin = Vector2.zero;
            bg.anchorMax = Vector2.one;
            bg.offsetMin = Vector2.zero;
            bg.offsetMax = Vector2.zero;
            var bgImg = bg.gameObject.AddComponent<Image>();
            bgImg.color = new Color(0.02f, 0.02f, 0.03f, 0f);   // 默认透明：结果文字直接叠在游戏画面上
            bgImg.raycastTarget = false;
            _bgImage = bgImg;

            // 居中结果文字
            var textGo = new GameObject("Result", typeof(RectTransform));
            textGo.transform.SetParent(root, false);
            var rt = (RectTransform)textGo.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(1200f, 160f);
            _resultText = textGo.AddComponent<Text>();
            _resultText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _resultText.fontSize = 96;
            _resultText.fontStyle = FontStyle.Bold;
            _resultText.alignment = TextAnchor.MiddleCenter;
            _resultText.raycastTarget = false;

            var outline = textGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(3f, -3f);
        }
    }
}
