/**
 * MuzzleFxPool.cs
 * ------------------------------------------------------
 * 枪口火花对象池 —— 开枪瞬间在枪口位置闪一下星芒火花 + 一瞬点光。
 *
 * 设计要点（与 BulletHolePool 同一套模式，零素材依赖）：
 *   1. 单例惰性创建（场景里第一次开枪才建），容量 8，FIFO 指针覆盖最老
 *      —— AK47 射速 10 发/s，单帧最多同时存在 1~2 个火花，8 个槽绰绰有余
 *   2. 程序化贴图（128²：白热光核 + 黄橙径向衰减 + 随机星芒射线）
 *      —— Additive 混合让暗部自然消失，只留亮部，不需要 alpha 裁剪
 *   3. Billboard 朝相机：火花是小面片，生成瞬间直接取相机旋转 + 随机滚转，
 *      寿命只有 0.05s 左右，不值得每帧重新朝向
 *   4. 共享一支闪光灯（单例复用）：每次开枪把灯挪到枪口、强度顶满，Update 里
 *      快速衰减归零。只建一支灯 —— 每发建灯会产生 AddLight 排队和阴影开销
 *   5. 池对象设 MinimapHidden 层 —— 火花在相机跟前，小地图俯视相机不该看到
 *
 * 调用方（FpsPlayerController.FireOnce）每发只调一次：
 *   MuzzleFxPool.Spawn(muzzlePos, muzzleForward);
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public class MuzzleFxPool : MonoBehaviour
    {
        private const int Capacity = 8;
        private const float LightPeakIntensity = 1.6f;   // 闪光灯峰值（Built-in 管线非 HDR，1.6 已够亮）
        private const float LightDecaySpeed = 25f;       // 强度每秒衰减量 —— 0.06s 内从峰值掉到 0

        private static MuzzleFxPool _instance;

        private GameObject[] _slots;
        private bool[] _active;
        private float[] _expireTime;   // 火花过期时刻（Time.time + 寿命）
        private int _cursor;           // FIFO 覆盖指针
        private Material _material;
        private Light _flashLight;     // 共享点光 —— 全场景只有一支，随最近一次开枪移动
        private int _hiddenLayer;      // MinimapHidden 层索引（未配置时 = -1，跳过）

        private static MuzzleFxPool Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("[MuzzleFxPool]");
                    _instance = go.AddComponent<MuzzleFxPool>();
                    _instance.Init();
                }
                return _instance;
            }
        }

        /// <summary>【2026-12-05】预热 —— 构建期提前建池，避免战斗首秒初始化尖峰</summary>
        public static void Prewarm()
        {
            _ = Instance;
        }

        private void Init()
        {
            _slots = new GameObject[Capacity];
            _active = new bool[Capacity];
            _expireTime = new float[Capacity];
            _cursor = 0;

            // 共享材质 —— Additive 混合：黑=透明、亮=叠加，最适合火光
            // Built-in 管线自带 Particles/Additive；缺 shader 时退到移动版/透明 Unlit
            var shader = Shader.Find("Particles/Additive");
            if (shader == null) shader = Shader.Find("Mobile/Particles/Additive");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            _material = new Material(shader) { mainTexture = BuildFlashTexture() };
            // Particles/Additive 的颜色走 _TintColor（= material.color），暖白偏黄
            if (_material.HasProperty("_TintColor")) _material.SetColor("_TintColor", new Color(1f, 0.92f, 0.72f, 1f));
            else _material.color = new Color(1f, 0.92f, 0.72f, 1f);

            _hiddenLayer = LayerMask.NameToLayer("MinimapHidden");

            // 共享闪光灯 —— 无阴影（省开销，火光只闪一瞬不需要影子）
            var lightGo = new GameObject("MuzzleFlashLight");
            lightGo.transform.SetParent(transform, false);
            _flashLight = lightGo.AddComponent<Light>();
            _flashLight.type = LightType.Point;
            _flashLight.range = 5f;
            _flashLight.color = new Color(1f, 0.85f, 0.55f);   // 暖橙 —— 硝烟色温
            _flashLight.shadows = LightShadows.None;
            _flashLight.intensity = 0f;   // 平时熄灭，开枪瞬间顶满
            lightGo.SetActive(true);

            // 预实例化全部槽位（避免战斗中 Instantiate 卡顿）
            for (int i = 0; i < Capacity; i++)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = $"MuzzleFlash_{i}";
                Destroy(quad.GetComponent<Collider>());   // 火花是纯视觉，不能挡子弹/挡路
                quad.GetComponent<MeshRenderer>().sharedMaterial = _material;
                if (_hiddenLayer >= 0) quad.layer = _hiddenLayer;
                quad.SetActive(false);
                _slots[i] = quad;
            }
        }

        /// <summary>
        /// 在枪口位置生成一帧火花并点亮闪光灯。任何射击源都走这里。
        /// </summary>
        /// <param name="point">枪口世界坐标（viewmodel 的 Dummy01 空点）</param>
        /// <param name="dir">枪口朝向（一般取相机前向）—— 决定火花和灯光的偏移方向</param>
        public static void Spawn(Vector3 point, Vector3 dir)
        {
            var pool = Instance;

            // 取槽：优先空闲槽，满了 FIFO 覆盖最老（连发时直接吃掉最旧的火花）
            int idx = -1;
            for (int i = 0; i < Capacity; i++)
            {
                if (!pool._active[i]) { idx = i; break; }
            }
            if (idx < 0)
            {
                idx = pool._cursor;
                pool._cursor = (pool._cursor + 1) % Capacity;
            }

            var go = pool._slots[idx];
            // Billboard：直接抄当前相机旋转，再叠随机滚转让每发火花星芒角度不同
            go.transform.position = point + dir * 0.03f;   // 沿枪口方向微推，避免嵌进枪管
            if (Camera.main != null)
                go.transform.rotation = Camera.main.transform.rotation
                                      * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float s = Random.Range(0.09f, 0.16f);   // viewmodel 贴相机，火花要小才真实
            go.transform.localScale = new Vector3(s, s, s);
            go.SetActive(true);

            pool._active[idx] = true;
            pool._expireTime[idx] = Time.time + Random.Range(0.04f, 0.07f);

            // 闪光灯：挪到枪口前方一点，强度顶满（Update 里每秒衰减 25，一瞬即灭）
            pool._flashLight.transform.position = point + dir * 0.15f;
            pool._flashLight.intensity = LightPeakIntensity;
        }

        private void Update()
        {
            // 火花过期回收（只扫活跃槽，8 个开销可忽略）
            for (int i = 0; i < Capacity; i++)
            {
                if (_active[i] && Time.time >= _expireTime[i])
                {
                    _slots[i].SetActive(false);
                    _active[i] = false;
                }
            }

            // 闪光灯快速衰减 —— 线性降 25/s，峰值 1.6 约 0.06s 后归零再熄灭
            if (_flashLight != null && _flashLight.intensity > 0f)
            {
                _flashLight.intensity -= LightDecaySpeed * Time.deltaTime;
                if (_flashLight.intensity <= 0f) _flashLight.intensity = 0f;
            }
        }

        // ================================================================
        // 程序化星芒贴图 —— 白热光核 + 黄橙径向衰减 + 随机星芒射线
        // ================================================================
        private static Texture2D BuildFlashTexture()
        {
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var pixels = new Color32[S * S];
            var center = new Vector2((S - 1) * 0.5f, (S - 1) * 0.5f);
            float radius = S * 0.42f;

            // 星芒射线：5~8 条随机角度 + 各自随机长度（贴图每次构建都不同，无所谓——
            // 材质是共享的，进程内只建一次；变化靠运行时的滚转随机）
            int spikeCount = Random.Range(5, 9);
            var spikeAngles = new float[spikeCount];
            var spikeLens = new float[spikeCount];
            for (int i = 0; i < spikeCount; i++)
            {
                spikeAngles[i] = i * (Mathf.PI * 2f / spikeCount) + Random.Range(-0.3f, 0.3f);
                spikeLens[i] = radius * Random.Range(0.8f, 1.25f);
            }

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    var p = new Vector2(x, y);
                    float d = Vector2.Distance(p, center);
                    float ang = Mathf.Atan2(y - center.y, x - center.x);

                    // 光核：1-轮廓 → 高斯式 pow 加陡（中心白热、边缘快速衰减）
                    float t = Mathf.Clamp01(1f - d / radius);
                    float intensity = Mathf.Pow(t, 2.4f);

                    // 星芒：与任一射线夹角极小 → 沿射线拉出亮线（越远越淡）
                    for (int c = 0; c < spikeCount; c++)
                    {
                        float da = Mathf.Abs((float)System.Math.IEEERemainder(
                            ang - spikeAngles[c], Mathf.PI * 2f));
                        if (da > Mathf.PI) da = Mathf.PI * 2f - da;   // 归一化到 [0, π]
                        if (da < 0.045f && d < spikeLens[c])
                        {
                            float spike = (1f - d / spikeLens[c]) * Mathf.Lerp(0.9f, 1f, t);
                            if (spike > intensity) intensity = spike;
                        }
                    }

                    // 颜色分层：光核中心偏白（core>0.6），中段黄，外缘橙红
                    float core = Mathf.Pow(t, 1.5f);
                    Color col;
                    if (core > 0.55f) col = Color.Lerp(new Color(1f, 0.85f, 0.4f), new Color(1f, 1f, 0.95f), (core - 0.55f) / 0.45f);
                    else col = Color.Lerp(new Color(1f, 0.45f, 0.15f), new Color(1f, 0.85f, 0.4f), core / 0.55f);

                    // Additive 贴图：alpha 即叠加强度，暗部自然消失
                    pixels[y * S + x] = new Color(col.r, col.g, col.b, intensity);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            tex.name = "MuzzleFlashTex";
            return tex;
        }
    }
}
