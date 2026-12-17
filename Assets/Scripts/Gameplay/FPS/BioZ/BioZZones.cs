/**
 * BioZZones.cs
 * ------------------------------------------------------
 * 变异技能区域实体（全技能池文档 v2.0 —— 火焰球/蜘蛛网/粘液兽颅 的落地形态）
 *
 * 裁剪口径：文档要求"投掷物"，项目无投掷物理系统 —— 实现为
 * "激活即在瞄准点（射线找地面/定距离）生成区域"，弹道省略、效果完整。
 * 视觉 = WhiteboxFactory 半透明发光方块（与 Z 补给箱同风格），零资产依赖。
 *
 * 三种区域：
 *   Fire  —— 5m，僵尸每秒 50 伤害，持续 5s（玩家火焰球）
 *   Web   —— 5m，僵尸定身 2s（进入即定），存活 4s（玩家蜘蛛网）
 *   Slime —— 4m，人类减速 50%（离场恢复），区域内停留 ≥2s 禁锢 2s（僵尸粘液兽颅）
 *   Smoke —— 6m，无伤害，区内人类不被僵尸锁定（烟雾弹，2026-11 投掷武器）
 */

using System.Collections.Generic;
using UnityEngine;
using Dawn.Scene;   // WhiteboxFactory

namespace Dawn.Gameplay.FPS
{
    public class BioZZone : MonoBehaviour
    {
        public enum Kind { Fire, Web, Slime, Smoke, Vaccine }

        Kind _kind;
        float _radius;
        float _lifeUntil;
        float _tickTimer;
        float _fxTimer;          // 高频视觉 tick（0.12s）—— 火焰/雾持续舔舐，与伤害结算解耦
        Color _fxColor = Color.white;

        // 粘液区"停留计时" —— key 用 Transform 实例，离场即移除
        readonly Dictionary<Transform, float> _dwell = new Dictionary<Transform, float>();

        // ---- 烟幕注册表（烟雾弹 —— 僵尸索敌时查询"这个人类是否藏在烟里"）----
        static readonly List<BioZZone> _smokes = new List<BioZZone>(4);

        /// <summary>世界坐标是否处于任一存活烟幕的水平半径内（僵尸锁定/攻击人类前的遮蔽判定）</summary>
        public static bool IsConcealed(Vector3 worldPos)
        {
            for (int i = 0; i < _smokes.Count; i++)
            {
                var s = _smokes[i];
                if (s == null) continue;
                Vector3 d = worldPos - s.transform.position; d.y = 0f;
                if (d.sqrMagnitude <= s._radius * s._radius) return true;
            }
            return false;
        }

        internal static bool CrossesSmoke(Vector3 from, Vector3 to)
        {
            Vector2 start = new Vector2(from.x, from.z);
            Vector2 segment = new Vector2(to.x - from.x, to.z - from.z);
            float lengthSq = segment.sqrMagnitude;
            foreach (var smoke in _smokes)
            {
                if (smoke == null) continue;
                Vector3 pos = smoke.transform.position;
                Vector2 offset = new Vector2(pos.x, pos.z) - start;
                float t = lengthSq > 0f ? Mathf.Clamp01(Vector2.Dot(offset, segment) / lengthSq) : 0f;
                if ((offset - segment * t).sqrMagnitude <= smoke._radius * smoke._radius) return true;
            }
            return false;
        }

        /// <summary>生成区域（pos 已含贴地偏移）</summary>
        public static BioZZone Spawn(Kind kind, Vector3 pos, float vaccineScale = 1f)
        {
            var go = new GameObject($"BioZZone_{kind}");
            var zone = go.AddComponent<BioZZone>();
            go.transform.position = pos;

            Color c; float h;
            switch (kind)
            {
                case Kind.Fire:  c = new Color(1f, 0.45f, 0.1f);  h = 1.2f; zone._radius = 5f; zone._lifeUntil = Time.time + 8f; break;
                case Kind.Web:   c = new Color(0.85f, 0.9f, 1f);  h = 0.6f; zone._radius = 5f; zone._lifeUntil = Time.time + 4f; break;
                case Kind.Smoke: c = new Color(0.72f, 0.75f, 0.8f); h = 2.6f; zone._radius = BioZConfig.SmokeRadius; zone._lifeUntil = Time.time + BioZConfig.SmokeSeconds; break;
                // 【2026-12-02 疫苗炸弹】绿色伤害烟雾：半径/时长同烟幕，周期性对僵尸造成伤害
                case Kind.Vaccine: c = new Color(0.35f, 0.95f, 0.45f); h = 2.6f; zone._radius = BioZConfig.SmokeRadius; zone._lifeUntil = Time.time + BioZConfig.SmokeSeconds * vaccineScale; break;
                default:         c = new Color(0.4f, 0.85f, 0.3f); h = 0.8f; zone._radius = 4f; zone._lifeUntil = Time.time + 6f; break;
            }
            zone._kind = kind;
            zone._fxColor = c;
            if (kind == Kind.Smoke) _smokes.Add(zone);   // 烟幕入注册表（OnDestroy 移除）

            // 【2026-12-04 持续动画・确定可见】自发光"火舌"网格组 —— 尺寸脉动 + 上下舔舐 + 缓慢自转。
            // 粒子系统在此资源/管线组合下存在"看不见"风险（材质/剔除），自发光网格与区域盒同口径，
            // 保证任何情况下都有明显的持续燃烧动画；粒子只作为补充。
            if (kind == Kind.Fire || kind == Kind.Vaccine || kind == Kind.Smoke)
            {
                BioZZoneFlame.Attach(go.transform, zone._radius, c);
            }

            // 生成瞬间先来一轮粒子爆发（火焰区橙焰/疫苗绿雾/烟幕灰汽）
            switch (kind)
            {
                case Kind.Fire:    ZombieFx.Flame(go.transform.position, zone._radius * 0.75f, new Color(1f, 0.55f, 0.12f, 0.95f), 34); break;
                case Kind.Vaccine: ZombieFx.Flame(go.transform.position, zone._radius * 0.75f, new Color(0.4f, 0.95f, 0.45f, 0.9f), 30); break;
                case Kind.Smoke:   ZombieFx.Flame(go.transform.position, zone._radius * 0.85f, new Color(0.68f, 0.7f, 0.74f, 0.8f), 26); break;
            }

            // 视觉：半透明发光盒（不吃射线 —— 无碰撞体；小地图隐藏层避免污染）
            int hidden = LayerMask.NameToLayer("MinimapHidden");
            var box = WhiteboxFactory.CreateBox(go, "Zone", PrimitiveType.Cube,
                new Vector3(0f, h * 0.5f, 0f), new Vector3(zone._radius * 2f, h, zone._radius * 2f), c,
                emissive: true, emissiveIntensity: 1.5f);
            if (box != null)
            {
                var col = box.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var mr = box.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.material.SetFloat("_Surface", 1f);   // URP Lit 透明开关（Built-in 下无副作用）
                    mr.material.renderQueue = 3000;
                    var cc = mr.material.color; cc.a = 0.35f; mr.material.color = cc;
                }
                if (hidden >= 0)
                    foreach (var t in box.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = hidden;
                box.transform.SetParent(go.transform, false);
            }
            return zone;
        }

        void OnDestroy()
        {
            if (_kind == Kind.Smoke) _smokes.Remove(this);   // 离场注销（防静态列表悬挂）
        }

        void Update()
        {
            if (Time.time >= _lifeUntil) { Destroy(gameObject); return; }

            // 【2026-12-04】高频视觉 tick（0.12s，与 0.5s 伤害结算解耦）——
            // 火焰/雾持续舔舐。旧版只在伤害 tick 里发 12 粒，粒子在大半径区域里太稀疏
            // 而几乎看不见；现在频率 ×4、粒子更大，并叠加自发光火舌网格（BioZZoneFlame）
            _fxTimer -= Time.deltaTime;
            if (_fxTimer <= 0f)
            {
                _fxTimer = 0.12f;
                switch (_kind)
                {
                    case Kind.Fire:
                    case Kind.Vaccine:
                        ZombieFx.Flame(transform.position, _radius * 0.72f, _fxColor, 8);
                        break;
                    case Kind.Smoke:
                        ZombieFx.Flame(transform.position, _radius * 0.85f, _fxColor, 6);
                        break;
                }
            }

            if (_kind == Kind.Smoke) return;   // 遮蔽结算走静态 IsConcealed 查询，省 OverlapSphere

            _tickTimer -= Time.deltaTime;
            if (_tickTimer > 0f) return;
            _tickTimer = 0.5f;

            var hits = Physics.OverlapSphere(transform.position, _radius);
            switch (_kind)
            {
                case Kind.Fire:
                    var pcOwner = FpsPlayerController.Instance;
                    foreach (var h in hits)
                    {
                        var z = h.GetComponentInParent<ZombieEnemy>();
                        if (z == null || z.IsDead || z.IsPlayerProxy) continue;   // 玩家僵尸替身不被自己火区灼烧
                        // 【2026-12-04 伤害递减】范围中心→边缘：中心 50/s → 边缘 15/s
                        Vector3 d = z.transform.position - transform.position; d.y = 0f;
                        float mul = Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(d.magnitude / _radius));
                        float dmg = 25f * mul;
                        ZombieFx.Blood(h.ClosestPoint(transform.position), Vector3.up, 4, 0.9f);
                        // 【2026-12-14】持续伤害弹黄色中字，且只弹本地玩家自己的区域伤害
                        z.TakeDamage(dmg, h.ClosestPoint(transform.position), fromMelee: false, pierce01: 0f, fromLocalPlayer: true, isDot: true);
                        // 【2026-11 需求】燃烧瓶持续伤害同样计入玩家经验/能量；烧死算玩家击杀
                        if (pcOwner != null) pcOwner.AddZoneDamageResult(dmg, z.IsDead);
                    }
                    break;

                case Kind.Web:
                    foreach (var h in hits)
                    {
                        var z = h.GetComponentInParent<ZombieEnemy>();
                        if (z != null && !z.IsDead) z.ApplyRoot(2f);
                    }
                    break;

                // 【2026-12-02 疫苗炸弹】绿色烟雾：每 0.5s 对范围内僵尸造成伤害（中心 30/s → 边缘 9/s），计入玩家经验
                case Kind.Vaccine:
                    var pcVac = FpsPlayerController.Instance;
                    foreach (var h in hits)
                    {
                        // 【2026-12-07 用户需求】疫苗烟雾持续恢复佣兵弹匣
                        var ally = h.GetComponentInParent<MercAIController>();
                        if (ally != null && !ally.IsDead) { ally.RefillMagazine(); continue; }
                        // 【2026-12-09 用户需求】疫苗雾内的玩家同样持续回满武器弹夹（人类形态）
                        var pcInZone = h.GetComponentInParent<FpsPlayerController>();
                        if (pcInZone != null && !pcInZone.IsDead && !pcInZone.IsZombieForm)
                        {
                            pcInZone.RefillCurrentMagazine();
                            continue;
                        }
                        var z = h.GetComponentInParent<ZombieEnemy>();
                        if (z == null || z.IsDead || z.IsPlayerProxy) continue;
                        // 【2026-12-04 伤害递减】范围中心→边缘
                        Vector3 d = z.transform.position - transform.position; d.y = 0f;
                        float mul = Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(d.magnitude / _radius));
                        float dmg = 15f * mul;
                        ZombieFx.Blood(h.ClosestPoint(transform.position), Vector3.up, 3, 0.8f);
                        // 【2026-12-14】持续伤害弹黄色中字，且只弹本地玩家自己的区域伤害
                        z.TakeDamage(dmg, h.ClosestPoint(transform.position), fromMelee: false, pierce01: 0f, fromLocalPlayer: true, isDot: true);
                        if (pcVac != null) pcVac.AddZoneDamageResult(dmg, z.IsDead);
                    }
                    break;

                case Kind.Slime:
                    foreach (var h in hits)
                    {
                        var merc = h.GetComponentInParent<MercAIController>();
                        if (merc != null && !merc.IsDead) { merc.ApplySlimeSlow(); DwellCheck(merc.transform, 2f, () => merc.ApplySlimeRoot(2f)); continue; }
                        var pc = h.GetComponentInParent<FpsPlayerController>();
                        if (pc != null && !pc.IsDead && !pc.IsZombieForm) { pc.ApplySlimeSlow(); DwellCheck(pc.transform, 2f, () => pc.ApplySlimeRoot(2f)); }
                    }
                    // 离场清理：不在区域内的记录删除
                    CleanupDwell(hits);
                    break;
            }
        }

        /// <summary>停留计时 —— 目标在粘液中累计 rootAfter 秒触发 rootFn</summary>
        void DwellCheck(Transform t, float rootAfter, System.Action rootFn)
        {
            _dwell.TryGetValue(t, out float acc);
            acc += 0.5f;   // tick 周期
            if (acc >= rootAfter) { rootFn(); _dwell[t] = 0f; }
            else _dwell[t] = acc;
        }

        void CleanupDwell(UnityEngine.Collider[] inZone)
        {
            if (_dwell.Count == 0) return;
            _liveBuf.Clear();
            foreach (var c in inZone)
            {
                var owner = c.transform.root;
                if (owner != null && !_liveBuf.Contains(owner)) _liveBuf.Add(owner);
            }
            var keys = _dwell.Keys;
            _staleBuf.Clear();
            foreach (var k in keys)
                if (k == null || !_liveBuf.Contains(k.root)) _staleBuf.Add(k);
            foreach (var k in _staleBuf) _dwell.Remove(k);
        }

        readonly List<Transform> _liveBuf = new List<Transform>(16);
        readonly List<Transform> _staleBuf = new List<Transform>(16);
    }

    /// <summary>
    /// 【2026-12-04 持续燃烧动画・确定可见】区域自发光"火舌"组 ——
    /// 一组自发光椭球在区域内做尺寸脉动（Perlin 平滑抖动）+ 上下舔舐 + 缓慢自转。
    /// 为什么不用粒子做主视觉：粒子系统在本项目的资源/管线组合下存在"看不见"风险
    /// （SMR AABB 剔除、材质 shader 缺失等），而自发光网格与区域盒完全同口径
    /// （WhiteboxFactory.MakeEmissiveMaterial），任何环境下都确定可见。
    /// 对象是区域的子节点，随区域销毁自动清理。
    /// </summary>
    internal class BioZZoneFlame : MonoBehaviour
    {
        private Transform[] _parts;
        private Vector3[] _baseScale;
        private float[] _phase;
        private const float BaseY = 0.15f;

        public static void Attach(Transform parent, float radius, Color c)
        {
            var go = new GameObject("FlameFx");
            go.transform.SetParent(parent, false);
            var fx = go.AddComponent<BioZZoneFlame>();
            fx.Build(radius, c);
        }

        private void Build(float radius, Color c)
        {
            const int N = 12;
            _parts = new Transform[N];
            _baseScale = new Vector3[N];
            _phase = new float[N];
            int hidden = LayerMask.NameToLayer("MinimapHidden");
            for (int i = 0; i < N; i++)
            {
                float ang = i * Mathf.PI * 2f / N + Random.Range(-0.25f, 0.25f);
                float rr = Mathf.Sqrt(Random.value) * radius * 0.82f;
                Vector3 pos = new Vector3(Mathf.Cos(ang) * rr, BaseY, Mathf.Sin(ang) * rr);
                Vector3 s = new Vector3(Random.Range(0.3f, 0.5f), Random.Range(0.55f, 1.15f), Random.Range(0.3f, 0.5f));
                var part = WhiteboxFactory.CreateBox(gameObject, "Tongue" + i, PrimitiveType.Sphere,
                    pos, s, c, emissive: true, emissiveIntensity: 2.4f);
                if (part == null) continue;
                var col = part.GetComponent<Collider>();
                if (col != null) Destroy(col);
                if (hidden >= 0) part.layer = hidden;
                _parts[i] = part.transform;
                _baseScale[i] = s;
                _phase[i] = Random.Range(0f, 20f);
            }
        }

        private void Update()
        {
            if (_parts == null) return;
            float t = Time.time;
            for (int i = 0; i < _parts.Length; i++)
            {
                var p = _parts[i];
                if (p == null) continue;
                float n = Mathf.PerlinNoise(_phase[i], t * 2.6f);   // 0~1 平滑抖动
                p.localScale = new Vector3(
                    _baseScale[i].x * (0.72f + 0.55f * n),
                    _baseScale[i].y * (0.55f + 1.0f * n),
                    _baseScale[i].z * (0.72f + 0.55f * n));
                Vector3 lp = p.localPosition;
                lp.y = BaseY + 0.3f * n;                             // 火苗上下舔舐
                p.localPosition = lp;
                p.Rotate(0f, 30f * Time.deltaTime, 0f, Space.Self);
            }
        }
    }
}
