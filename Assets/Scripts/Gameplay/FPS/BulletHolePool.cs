/**
 * BulletHolePool.cs
 * ------------------------------------------------------
 * 弹痕对象池 —— 枪械打到任何表面（墙/地/箱子/角色）都留弹孔。
 *
 * 为什么用 Quad 贴花而不是 Decal Projector：本项目是 Built-in 管线，
 * URP 的 Decal Projector 不存在；Quad + 法线对齐 + 微偏移是最稳的通用做法。
 *
 * 设计要点：
 *   1. 单例惰性创建（场景里第一次开枪才建），容量 64，FIFO 指针覆盖最老
 *   2. 程序化贴图（128²：高斯衰减弹孔 + 随机裂纹射线 + 边缘噪点）—— 零素材依赖
 *   3. 共享一个 Material（贴图 + Unlit/Transparent 深灰），64 个 Quad 只有 1 个材质
 *   4. 打在角色身上的弹痕 3s 后回收（尸体倒下/移动后弹孔不能浮空）
 *   5. 池对象设 MinimapHidden 层 —— 否则 64 个弹孔会出现在小地图上
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public class BulletHolePool : MonoBehaviour
    {
        private const int Capacity = 64;
        private const float CharacterHoleLifetime = 3f;

        private static BulletHolePool _instance;

        private GameObject[] _slots;
        private bool[] _active;
        private float[] _expireTime;   // 0 = 永久（场景表面）
        private int _cursor;           // FIFO 覆盖指针
        private Material _material;
        private int _hiddenLayer;      // MinimapHidden 层索引（未配置时 = -1，跳过）

        private static BulletHolePool Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("[BulletHolePool]");
                    _instance = go.AddComponent<BulletHolePool>();
                    _instance.Init();
                }
                return _instance;
            }
        }

        /// <summary>【2026-12-05】预热 —— 构建期提前建池（含程序化贴图），避免战斗首枪尖峰</summary>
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

            // 共享材质 —— Built-in 管线的透明 Unlit
            var shader = Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Unlit/Color");   // 后备
            _material = new Material(shader) { mainTexture = BuildHoleTexture() };

            _hiddenLayer = LayerMask.NameToLayer("MinimapHidden");   // 未命名时返回 -1

            // 预实例化全部槽位（避免战斗中 Instantiate 卡顿）
            for (int i = 0; i < Capacity; i++)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = $"BulletHole_{i}";
                Destroy(quad.GetComponent<Collider>());   // 弹痕不能挡子弹/挡路
                quad.GetComponent<MeshRenderer>().sharedMaterial = _material;
                if (_hiddenLayer >= 0) quad.layer = _hiddenLayer;
                quad.SetActive(false);
                _slots[i] = quad;
            }
        }

        /// <summary>
        /// 在命中点生成一个弹痕。任何射击源都走这里。
        /// </summary>
        /// <param name="point">命中点（世界坐标）</param>
        /// <param name="normal">命中面法线</param>
        /// <param name="onCharacter">打在角色身上 → 3s 后回收（防尸体移动后弹孔浮空）</param>
        public static void Spawn(Vector3 point, Vector3 normal, bool onCharacter)
        {
            var pool = Instance;

            // 取槽：优先空闲槽，满了 FIFO 覆盖最老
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
            // 法线对齐（quad 朝向 -normal 贴面）+ 随机滚转 + 微偏移防 z-fighting
            go.transform.position = point + normal * 0.015f;
            go.transform.rotation = Quaternion.LookRotation(-normal)
                                  * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float s = Random.Range(0.12f, 0.18f);
            go.transform.localScale = new Vector3(s, s, s);
            go.SetActive(true);

            pool._active[idx] = true;
            pool._expireTime[idx] = onCharacter ? Time.time + CharacterHoleLifetime : 0f;
        }

        private void Update()
        {
            // 过期回收（只扫活跃槽，64 个开销可忽略）
            for (int i = 0; i < Capacity; i++)
            {
                if (_active[i] && _expireTime[i] > 0f && Time.time >= _expireTime[i])
                {
                    _slots[i].SetActive(false);
                    _active[i] = false;
                    _expireTime[i] = 0f;
                }
            }
        }

        // ================================================================
        // 程序化弹孔贴图 —— 中心高斯暗圆 + 随机裂纹射线 + 边缘噪点
        // ================================================================
        private static Texture2D BuildHoleTexture()
        {
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var pixels = new Color32[S * S];
            var center = new Vector2((S - 1) * 0.5f, (S - 1) * 0.5f);
            float radius = S * 0.45f;

            // 裂纹射线：6~10 条随机角度
            int crackCount = Random.Range(6, 11);
            var crackAngles = new float[crackCount];
            for (int i = 0; i < crackCount; i++)
                crackAngles[i] = Random.value * Mathf.PI * 2f;

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    var p = new Vector2(x, y);
                    float d = Vector2.Distance(p, center);
                    float ang = Mathf.Atan2(y - center.y, x - center.x);

                    // 主体：中心最暗、向外高斯式衰减（pow 加陡边缘）
                    float t = Mathf.Clamp01(1f - d / radius);
                    float alpha = Mathf.Pow(t, 1.6f);

                    // 裂纹：与任一射线夹角极小 → 拉出细线（延伸到 1.15r）
                    if (d < radius * 1.15f)
                    {
                        for (int c = 0; c < crackCount; c++)
                        {
                            float da = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg,
                                                                  crackAngles[c] * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                            if (da < 0.05f && d > radius * 0.25f)
                            {
                                float crackA = Mathf.Clamp01((1f - d / (radius * 1.15f))) * 0.8f;
                                if (crackA > alpha) alpha = crackA;
                            }
                        }
                    }

                    // 边缘噪点：Perlin 让轮廓不规则
                    float noise = Mathf.PerlinNoise(x * 0.35f, y * 0.35f);
                    alpha *= Mathf.Lerp(0.75f, 1f, noise);
                    if (alpha < 0.03f) alpha = 0f;

                    // 颜色：近黑弹孔（中心 25 灰，边缘 70 灰）
                    byte v = (byte)Mathf.Clamp(25 + (1f - alpha) * 45f + noise * 15f, 0, 255);
                    pixels[y * S + x] = new Color32(v, v, (byte)Mathf.Max(0, v - 4), (byte)(alpha * 235f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            tex.name = "BulletHoleTex";
            return tex;
        }
    }
}
