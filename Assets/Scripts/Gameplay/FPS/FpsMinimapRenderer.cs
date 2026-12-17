/**
 * FpsMinimapRenderer.cs
 * ------------------------------------------------------
 * 小地图俯视相机 —— 正交相机渲染到 RenderTexture，HUD RawImage 实拍显示。
 * （用户拍板方案：实拍地图轮廓 + 只显示自己和队友，僵尸位置不显示）
 *
 * 关键设计：
 *   1. 固定朝北（Euler 90,0,0）—— RT 里地图方位稳定，玩家朝向由 UI 层箭头旋转表达
 *   2. 僵尸不显示 = cullingMask 排除 MinimapHidden 层（ZombieEnemy/枪模/弹痕都在该层）
 *      佣兵胶囊在 Default 层 → RT 里直接显示为队友点，零 UI 换算成本
 *   3. 手动 Render 每 0.1s 一次（256² RT，半秒一渲肉眼无感），相机 enabled=false
 *   4. 不设 MainCamera tag（不能抢主相机）、不带 AudioListener（AddComponent<Camera> 不自动加）
 *   5. 生命周期跟随 HUD 面板（SetParent），OnDestroy 释放 RT 防泄漏
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public class FpsMinimapRenderer : MonoBehaviour
    {
        private const float RenderInterval = 0.1f;   // 渲染节流（秒）
        private const float FollowHeight = 40f;      // 相机高度 = 地图顶 + 40m

        /// <summary>渲染目标 —— HUD RawImage 显示它</summary>
        public RenderTexture Texture { get; private set; }

        private Camera _cam;
        private Bounds _mapBounds;
        private float _timer;

        /// <summary>
        /// 创建小地图相机（挂在 parent 下，跟随 parent 生命周期）
        /// </summary>
        public static FpsMinimapRenderer Create(Transform parent, Bounds mapBounds)
        {
            var go = new GameObject("[MinimapCamera]");
            go.transform.SetParent(parent, false);

            var r = go.AddComponent<FpsMinimapRenderer>();
            r._mapBounds = mapBounds;

            // RT —— 256×256 够用（HUD 上 200×200 显示）
            r.Texture = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32);
            r.Texture.name = "MinimapRT";

            // 正交俯视相机
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 25f;                       // 视野 50m × 50m
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // 固定朝北俯视
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.10f, 0.11f, 0.13f);    // 深灰底（未拍到处）
            cam.targetTexture = r.Texture;
            cam.useOcclusionCulling = false;
            cam.depth = 10;
            cam.enabled = false;                              // 手动 Render 节流

            // 僵尸不显示 —— 排除 MinimapHidden 层；枪模挂 ViewModel 层（双相机穿模方案）
            // 也要排除，否则枪悬在小地图中心（未配置时退化为显示全部）
            int hidden = LayerMask.NameToLayer("MinimapHidden");
            int vmLayer = LayerMask.NameToLayer("ViewModel");
            int mask = ~0;
            if (hidden >= 0) mask &= ~(1 << hidden);
            if (vmLayer >= 0) mask &= ~(1 << vmLayer);
            cam.cullingMask = mask;

            r._cam = cam;
            Debug.Log($"[FpsMinimap] 小地图相机已创建（layer hidden={hidden}）");
            return r;
        }

        private void Update()
        {
            if (_cam == null) return;

            // 跟随玩家（加载期/死亡后玩家不存在 → 停渲省电）
            var player = FpsPlayerController.Instance;
            if (player == null) return;

            Vector3 p = player.transform.position;
            _cam.transform.position = new Vector3(p.x, _mapBounds.max.y + FollowHeight, p.z);

            _timer -= Time.unscaledDeltaTime;
            if (_timer <= 0f)
            {
                _timer = RenderInterval;
                _cam.Render();
            }
        }

        private void OnDestroy()
        {
            // RT 泄漏会顶高内存 —— 面板销毁/退出游戏时必须释放
            if (_cam != null) _cam.targetTexture = null;
            if (Texture != null)
            {
                Texture.Release();
                Destroy(Texture);
            }
        }
    }
}
