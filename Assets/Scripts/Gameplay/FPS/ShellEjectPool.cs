/**
 * ShellEjectPool.cs
 * ------------------------------------------------------
 * 弹壳抛出对象池 —— 开枪瞬间从抛壳口弹出铜壳，抛物线落地、弹跳、翻滚后消失。
 *
 * 为什么手动积分而不是 Rigidbody：弹壳是纯视觉，一秒最多 10 个；
 * Rigidbody 会吃物理步进 + 碰撞检测开销，还可能被角色碰撞体弹飞出诡异轨迹。
 * 手动积分（v += g·dt、p += v·dt）+ 向下短射线落地反弹，行为完全可控且便宜。
 *
 * 设计要点（与 BulletHolePool/MuzzleFxPool 同一套模式）：
 *   1. 单例惰性创建，容量 20，FIFO 指针覆盖最老
 *   2. 壳体 = Cube 程序化缩放（0.022×0.022×0.055 ≈ 手枪弹壳比例）+ 铜黄 Standard 材质
 *      —— Built-in 管线 Standard 自带金属度/高光，铜壳不需要贴图就有金属反光
 *   3. 初速度：相机右 ×(1.2~2.2) + 上 ×(1.4~2.2) + 前微偏 —— 从抛壳口向右前方抛出
 *   4. 落地反弹：向下射线探测地面，v.y 反向 ×0.35、水平 ×0.6、转速 ×0.5，
 *      两三次弹跳后速度归零贴地躺着，寿命 1.4s 到期（末段 0.3s 缩小淡出）
 *   5. 池对象设 MinimapHidden 层 —— 同弹痕/火花，小地图俯视相机不该看到
 *
 * 调用方（FpsPlayerController.FireOnce）每发只调一次：
 *   ShellEjectPool.Spawn(portPos, cameraTransform);
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public class ShellEjectPool : MonoBehaviour
    {
        private const int Capacity = 20;
        private const float Lifetime = 1.4f;        // 弹壳总寿命（含末段缩小淡出）
        private const float FadeSeconds = 0.3f;     // 末段缩小淡出时长
        private const float Gravity = 12f;          // 自定重力 —— 比 9.8 略大让抛物线更利落
        private const float ShellHalfHeight = 0.011f;  // 半厚（缩放 0.022 / 2），落地贴地用

        private static ShellEjectPool _instance;

        private GameObject[] _slots;
        private bool[] _active;
        private float[] _expireTime;     // 到期时刻
        private Vector3[] _velocities;   // 当前速度（世界系）
        private Vector3[] _spinAxes;     // 翻滚轴（单位向量）
        private float[] _spinSpeeds;     // 翻滚角速度（度/s）
        private int _cursor;             // FIFO 覆盖指针
        private Material _material;
        private int _hiddenLayer;        // MinimapHidden 层索引（未配置时 = -1，跳过）

        private static ShellEjectPool Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("[ShellEjectPool]");
                    _instance = go.AddComponent<ShellEjectPool>();
                    _instance.Init();
                }
                return _instance;
            }
        }

        private void Init()
        {
            _slots = new GameObject[Capacity];
            _active = new bool[Capacity];
            _expireTime = new float[Capacity];
            _velocities = new Vector3[Capacity];
            _spinAxes = new Vector3[Capacity];
            _spinSpeeds = new float[Capacity];
            _cursor = 0;

            // 铜壳材质 —— Standard 的金属度/高光滑块让纯色也有金属质感
            // Standard 缺失（极端裁剪）时退到 Unlit/Color，颜色不变只是少高光
            var shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            _material = new Material(shader) { color = new Color(0.72f, 0.55f, 0.18f) };   // 铜黄
            if (_material.HasProperty("_Metallic")) _material.SetFloat("_Metallic", 0.8f);
            if (_material.HasProperty("_Glossiness")) _material.SetFloat("_Glossiness", 0.6f);

            _hiddenLayer = LayerMask.NameToLayer("MinimapHidden");

            // 预实例化全部槽位（避免战斗中 Instantiate 卡顿）
            for (int i = 0; i < Capacity; i++)
            {
                var shell = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shell.name = $"Shell_{i}";
                Destroy(shell.GetComponent<Collider>());   // 纯视觉：不参与物理，挡子弹挡路都不行
                shell.GetComponent<MeshRenderer>().sharedMaterial = _material;
                if (_hiddenLayer >= 0) shell.layer = _hiddenLayer;
                // 手枪弹壳比例：细长方体，视觉上"像弹壳"即可（半透明远景看不出细节）
                shell.transform.localScale = new Vector3(0.022f, 0.022f, 0.055f);
                shell.SetActive(false);
                _slots[i] = shell;
            }
        }

        /// <summary>
        /// 从抛壳口弹出一枚铜壳。任何射击源都走这里。
        /// </summary>
        /// <param name="portPos">抛壳口世界坐标（枪身中段偏右侧，调用方从枪口位置回推）</param>
        /// <param name="cameraTransform">玩家相机 —— 抛射方向取相机的右/上/前，保证"向玩家右侧抛"</param>
        public static void Spawn(Vector3 portPos, Transform cameraTransform)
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
            go.transform.position = portPos;
            go.transform.localScale = new Vector3(0.022f, 0.022f, 0.055f);   // 复位缩放（上一次可能缩小淡出过）
            go.SetActive(true);

            // 初速度（收着版）：向玩家右前方小力抛出 + 随机扰动 ——
            // 原参数（右1.2~2.2/上1.4~2.2）抛得太高太远满地乱飞，整体降约 40% 后
            // 弹壳就近落在脚边半米内，翻滚一两下就停
            Vector3 right = cameraTransform.right;
            Vector3 up = cameraTransform.up;
            Vector3 fwd = cameraTransform.forward;
            pool._velocities[idx] = right * Random.Range(0.7f, 1.3f)
                                  + up * Random.Range(0.85f, 1.3f)
                                  + fwd * Random.Range(-0.12f, 0.18f);

            // 翻滚：随机轴 + 随机转速（200~420 度/s，力度收着后转速也相应放缓）
            pool._spinAxes[idx] = Random.onUnitSphere;
            pool._spinSpeeds[idx] = Random.Range(200f, 420f);

            pool._active[idx] = true;
            pool._expireTime[idx] = Time.time + Lifetime;
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            for (int i = 0; i < Capacity; i++)
            {
                if (!_active[i]) continue;

                // ---- 寿命到期回收（末段 0.3s 先缩小再消失，避免"啪一下凭空没了"）----
                float remain = _expireTime[i] - Time.time;
                if (remain <= 0f)
                {
                    _slots[i].SetActive(false);
                    _active[i] = false;
                    continue;
                }
                if (remain < FadeSeconds)
                {
                    float s = Mathf.Lerp(0.001f, 0.022f, remain / FadeSeconds);   // 线性缩回针尖
                    var l = _slots[i].transform.localScale;
                    _slots[i].transform.localScale = new Vector3(s, s, l.z * Mathf.Clamp01(remain / FadeSeconds));
                }

                var tr = _slots[i].transform;

                // ---- 手动物理积分：重力 + 位移 ----
                var v = _velocities[i];
                v.y -= Gravity * dt;
                tr.position += v * dt;

                // ---- 翻滚：绕随机轴匀速自转 ----
                tr.rotation = Quaternion.AngleAxis(_spinSpeeds[i] * dt, _spinAxes[i]) * tr.rotation;

                // ---- 落地反弹：向下短射线探地面，命中则贴地 + 反向衰减 ----
                // 射线只探脚下 4cm，探不到（悬空/斜面外）就继续飞
                if (v.y < 0f && Physics.Raycast(tr.position, Vector3.down, out var hit, ShellHalfHeight + 0.03f))
                {
                    tr.position = hit.point + Vector3.up * ShellHalfHeight;   // 贴地防穿模
                    v.y = -v.y * 0.35f;      // 垂直反弹保留 35% —— 两三次弹跳后停
                    v.x *= 0.6f; v.z *= 0.6f;   // 水平摩擦
                    _spinSpeeds[i] *= 0.5f;     // 滚动减速
                    if (Mathf.Abs(v.y) < 0.4f) v.y = 0f;   // 微弹跳直接停住，防止原地抖
                }
                _velocities[i] = v;
            }
        }
    }
}
