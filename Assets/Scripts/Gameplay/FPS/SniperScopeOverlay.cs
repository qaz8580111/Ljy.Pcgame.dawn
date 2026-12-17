/**
 * SniperScopeOverlay.cs
 * ------------------------------------------------------
 * 狙击镜遮罩 —— 全屏圆形视窗（2026-11）
 *
 * 表现目标（参考 CSOL/CS 狙击镜）：
 *   · 屏幕四周纯黑，中央留一个接近满高的圆形视窗
 *   · 视窗内有黑色十字准心（中心留空 + 中心小点）
 *   · 镜圈边缘做 1~2px 抗锯齿过渡，避免锯齿
 *
 * 实现：纯代码 + 运行时程序化贴图（无素材依赖，符合本项目"拷代码即拷方案"惯例）：
 *   按当前屏幕宽高比生成一张 H=512 的 RGBA 贴图（圆永远是真圆，不会被拉伸成椭圆），
 *   用铺满全屏的 RawImage 显示。裁剪/画线全部在生成时一次算完，运行时零开销。
 *
 * 层级：sortingOrder = -1（HUD = 0 之下）—— 小地图/血条/弹药压在黑边上，
 *       与参考图"HUD 浮在镜子之上"的观感一致。
 *
 * 生命周期：不 DontDestroyOnLoad —— 换场景/重开回合随场景销毁，不会残留在菜单。
 *           FpsPlayerController 负责调用 SetVisible（变焦档 >1 显示、切枪/感染/死亡隐藏）。
 */

using UnityEngine;
using UnityEngine.UI;

namespace Dawn.Gameplay.FPS
{
    public class SniperScopeOverlay : MonoBehaviour
    {
        /// <summary>镜面是否正在显示（供玩家控制器/HUD 查询）</summary>
        public static bool IsVisible { get; private set; }

        private static SniperScopeOverlay _inst;

        private Canvas _canvas;
        private RawImage _image;
        private Texture2D _tex;
        private float _texAspect = -1f;   // 贴图生成时的屏幕宽高比（变化时重建）

        // 贴图高度（宽度按屏幕比例算）—— 512 足够平滑，拉伸后边缘略柔（镜圈观感更自然）
        private const int TexHeight = 512;

        // ================================================================
        // 静态入口
        // ================================================================

        public static void SetVisible(bool on)
        {
            if (on)
            {
                if (_inst == null) _inst = CreateInstance();
                _inst.Show();
            }
            else if (_inst != null)
            {
                _inst.Hide();
            }
        }

        private static SniperScopeOverlay CreateInstance()
        {
            var go = new GameObject("SniperScopeOverlay");
            return go.AddComponent<SniperScopeOverlay>();
        }

        /// <summary>
        /// 【2026-12-06 卡顿优化】预生成镜面 Canvas + 512 高程序化贴图 ——
        /// 第一次开镜（AWP/狙击）才生成会明显卡一下，加载遮罩期间先算好。
        /// </summary>
        public static void Prewarm()
        {
            if (_inst == null) _inst = CreateInstance();
            _inst.EnsureCanvas();
            _inst.EnsureTexture();
        }

        // ================================================================
        // 构建 / 显隐
        // ================================================================

        private void EnsureCanvas()
        {
            if (_canvas != null) return;

            var go = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            _canvas = go.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = -1;   // HUD 之下（小地图/血条压在黑边上）

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;   // 等比，贴图不改形

            var rect = new GameObject("Scope", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(go.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            _image = rect.gameObject.AddComponent<RawImage>();
            _image.raycastTarget = false;   // 不吃 UI 点击（暂停/技能面板仍可操作）
            _image.enabled = false;
        }

        private void Show()
        {
            if (IsVisible) return;   // 每帧兜底调用时零开销
            EnsureCanvas();
            EnsureTexture();
            _image.enabled = true;
            IsVisible = true;
        }

        private void Hide()
        {
            if (!IsVisible) return;
            if (_image != null) _image.enabled = false;
            IsVisible = false;
        }

        private void OnDestroy()
        {
            if (_inst == this) _inst = null;
            IsVisible = false;
            if (_tex != null) Destroy(_tex);
        }

        // ================================================================
        // 程序化贴图 —— 黑色遮罩 + 圆形透明视窗 + 十字准心
        // ================================================================

        private void EnsureTexture()
        {
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1920f / 1080f;
            if (_tex != null && Mathf.Abs(aspect - _texAspect) < 0.01f) return;
            _texAspect = aspect;

            int h = TexHeight;
            int w = Mathf.Max(64, Mathf.RoundToInt(h * aspect));

            if (_tex != null) Destroy(_tex);
            _tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            _tex.wrapMode = TextureWrapMode.Clamp;
            _tex.filterMode = FilterMode.Bilinear;

            float cx = w * 0.5f;
            float cy = h * 0.5f;
            float radius = h * 0.485f;                          // 视窗半径 ≈ 屏幕高度的 97%
            float edge = Mathf.Max(1.2f, h * 0.0035f);          // 圆边抗锯齿过渡
            float lineW = Mathf.Max(1f, h * 0.0022f);           // 准心线宽（1080 下约 2px）
            float gap = radius * 0.05f;                         // 中心留空（不遮挡落点）
            float dotR = lineW * 1.4f;                          // 中心小点

            var px = new Color32[w * h];
            var black = new Color32(0, 0, 0, 255);

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    float dx = x + 0.5f - cx;
                    float dy = y + 0.5f - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);

                    // 圆外：纯黑（alpha 1）；圆内：透明（alpha 0）
                    float outside = Mathf.Clamp01((d - radius) / edge + 0.5f);
                    if (outside >= 0.999f) { px[row + x] = black; continue; }

                    // 圆内十字准心（黑色实心）：上下左右四段，中心留 gap，另加中心点
                    bool onCross =
                        (Mathf.Abs(dx) <= lineW && Mathf.Abs(dy) >= gap) ||
                        (Mathf.Abs(dy) <= lineW && Mathf.Abs(dx) >= gap) ||
                        (d <= dotR);
                    if (onCross && d <= radius - edge)
                    {
                        px[row + x] = black;
                        continue;
                    }

                    px[row + x] = new Color32(0, 0, 0, (byte)(outside * 255f));
                }
            }

            _tex.SetPixels32(px);
            _tex.Apply(false, true);   // 上传后不再保留 CPU 副本
            _image.texture = _tex;
        }
    }
}
