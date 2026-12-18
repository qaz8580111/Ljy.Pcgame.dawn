/**
 * MapNavMeshBaker.cs
 * ------------------------------------------------------
 * 运行时 NavMesh 烘焙入口 —— 高智商 BOT 改造 P1 的地基。
 *
 * 为什么运行时烘焙而不是预烘焙：
 *   地图追加加载，挡墙等几何在运行时生成，编辑器预烘焙覆盖不到。
 *   NavMeshSurface.collectObjects = DuringPlay + useGeometry = PhysicsColliders
 *   直接按碰撞体烘焙，static 与否无关，60×60m 地图同步烘焙几十毫秒可接受。
 *
 * 时序约定（调用方责任）：
 *   必须在全部世界几何碰撞体就位（VerifyColliders/挡墙）之后、BOT 出生之前调用。
 *   BOT 出生时 NavMesh 已就绪，SamplePosition 才能贴到网面上。
 *
 * 降级保底：
 *   烘焙异常（包缺失/几何异常）→ IsReady=false，BOT 退回直线移动 + 位置推进，
 *   对战链路绝不因 AI 升级而不可玩。
 */

using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;   // com.unity.ai.navigation 1.1.6

namespace Dawn.Gameplay.FPS
{
    public static class MapNavMeshBaker
    {
        /// <summary>NavMesh 是否已烘焙就绪（BOT 据此选寻路/直线降级）</summary>
        public static bool IsReady { get; private set; }
        internal static bool UsesGoldSrcSpawnProbes { get; private set; }

        /// <summary>出生点相对主地面层的高度容差（米）—— 超出即视为箱顶/集装箱顶/上层结构/地下夹层</summary>
        private const float SpawnGroundTolerance = 0.8f;

        private static NavMeshSurface _surface;

        /// <summary>
        /// 烘焙地图根下全部碰撞体几何。重复调用安全（先清旧面再烘）。
        /// groundY 可选传入：就绪探测锚到主地面层（避免地下 Collider 把 probeY 拉到管道顶）。
        /// </summary>
        public static float? Bake(GameObject mapRoot, float? groundY = null, bool useGoldSrcSpawnProbes = false)
        {
            UsesGoldSrcSpawnProbes = useGoldSrcSpawnProbes;
            IsReady = false;
            if (mapRoot == null)
            {
                Debug.LogWarning("[MapNavMeshBaker] mapRoot 为空 —— 跳过烘焙，BOT 走直线降级");
                return groundY;
            }

            try
            {
                // 重进对战复用同一根：先摘旧 surface（连带释放其 NavMesh tile）
                if (_surface != null && _surface.gameObject == mapRoot)
                    Object.DestroyImmediate(_surface);
                _surface = mapRoot.AddComponent<NavMeshSurface>();

                // 人类 BOT 体型 0.35 / 母体 0.5 —— 用默认 Humanoid agent（radius 0.5）
                _surface.collectObjects = CollectObjects.Children;
                _surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                _surface.layerMask = ~LayerMask.GetMask("MinimapHidden");
                _surface.BuildNavMesh();   // 同步烘焙

                // 就绪实证：按地图碰撞体包围盒（Collider.bounds 同帧可靠）取主地面层 5 点采样，
                // ≥3 点命中才算就绪。传入 groundY 时锚到 ProbeGroundY 算出的主甲板层；
                // 不传时 fallback bounds.min.y + 1f（被地下 Collider 拉低时可能漏掉甲板层网面）
                int hits = 0;
                var cols = mapRoot.GetComponentsInChildren<Collider>(false);
                if (cols.Length > 0)
                {
                    Bounds mb = cols[0].bounds;
                    foreach (var c in cols) mb.Encapsulate(c.bounds);
                    float probeY = groundY.HasValue ? groundY.Value : mb.min.y + 1f;

                    Vector3[] probes =
                    {
                        new Vector3(mb.center.x, probeY, mb.center.z),
                        new Vector3(mb.center.x - mb.extents.x * 0.5f, probeY, mb.center.z),
                        new Vector3(mb.center.x + mb.extents.x * 0.5f, probeY, mb.center.z),
                        new Vector3(mb.center.x, probeY, mb.center.z - mb.extents.z * 0.5f),
                        new Vector3(mb.center.x, probeY, mb.center.z + mb.extents.z * 0.5f),
                    };
                    foreach (var p in probes)
                        if (UnityEngine.AI.NavMesh.SamplePosition(p, out var h, 12f, UnityEngine.AI.NavMesh.AllAreas)
                            && Mathf.Abs(h.position.y - probeY) < 3f)   // 严格 Y 容差 —— 只认这一层的网面
                            hits++;
                }
                IsReady = hits >= 3;
                if (IsReady || useGoldSrcSpawnProbes) BuildIslandData();
                if (!IsReady && useGoldSrcSpawnProbes && groundY.HasValue && _triIsland != null &&
                    _mainTriCount >= _totalTriCount * 0.05f)
                {
                    // 多层 BSP 的固定探针可能命中屋顶或低层；用原始标记验证同层主岛，不改变出生校验。
                    var samples = new System.Collections.Generic.List<Vector3>();
                    foreach (var marker in mapRoot.GetComponentsInChildren<Transform>(true))
                    {
                        if (marker.parent == null || marker.parent.name != "GoldSrcSpawns") continue;
                        if (!UnityEngine.AI.NavMesh.SamplePosition(marker.position, out var sample, 2f, UnityEngine.AI.NavMesh.AllAreas) ||
                            sample.position.y > marker.position.y + 0.35f || !IsOnMainIsland(sample.position)) continue;
                        if (samples.Exists(point => (point - sample.position).sqrMagnitude < 1f)) continue;
                        samples.Add(sample.position);
                    }
                    int CountLayer(float y) => samples.FindAll(point => Mathf.Abs(point.y - y) <= SpawnGroundTolerance).Count;
                    float anchor = groundY.Value;
                    int count = CountLayer(anchor);
                    if (count < 3)
                    {
                        foreach (var sample in samples)
                        {
                            int support = CountLayer(sample.y);
                            if (support <= count) continue;
                            anchor = sample.y;
                            count = support;
                        }
                    }
                    IsReady = count >= 3;
                    if (IsReady) groundY = anchor;
                    Debug.Log($"[MapNavMeshBaker] GoldSrc 主岛出生探针: {count}/{samples.Count} 地面锚点={groundY:F3}");
                }
#if UNITY_EDITOR
                #region debug-point goldsrc-navmesh
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-dawnBspId") >= 0)
                {
                    var triangles = UnityEngine.AI.NavMesh.CalculateTriangulation();
                    var spawns = System.Array.Find(mapRoot.GetComponentsInChildren<Transform>(true), t => t.name == "GoldSrcSpawns");
                    Debug.Log($"[DawnNavEvidence] colliders={cols.Length} triangles={triangles.indices.Length / 3} groundY={groundY} layerMask={_surface.layerMask.value}");
                    if (cols.Length > 0)
                    {
                        var bounds = cols[0].bounds;
                        foreach (var collider in cols) bounds.Encapsulate(collider.bounds);
                        var center = bounds.center;
                        center.y = groundY ?? (bounds.min.y + 1f);
                        foreach (var offset in new[] { Vector3.zero, Vector3.right * bounds.extents.x * 0.5f,
                                     Vector3.left * bounds.extents.x * 0.5f, Vector3.forward * bounds.extents.z * 0.5f,
                                     Vector3.back * bounds.extents.z * 0.5f })
                        {
                            var point = center + offset;
                            bool found = UnityEngine.AI.NavMesh.SamplePosition(point, out var sample, 12f, UnityEngine.AI.NavMesh.AllAreas);
                            Debug.Log($"[DawnNavEvidence] probe={point:F2} found={found} hit={sample.position:F2}");
                        }
                    }
                    if (spawns != null)
                        foreach (Transform spawn in spawns)
                        {
                            bool found = UnityEngine.AI.NavMesh.SamplePosition(spawn.position, out var sample, 2f, UnityEngine.AI.NavMesh.AllAreas);
                            Debug.Log($"[DawnNavEvidence] spawn={spawn.position:F2} found={found} hit={sample.position:F2}");
                        }
                }
                #endregion
#endif
                Debug.Log($"[MapNavMeshBaker] {(IsReady ? "✅ NavMesh 烘焙完成" : "⚠️ 地面层网面不足")} " +
                          $"(probeY={(groundY.HasValue ? "anchor" : "auto")} 命中 {hits}/5) —— BOT 寻路{(IsReady ? "启用" : "降级直线移动")}");

            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[MapNavMeshBaker] 烘焙异常（BOT 将降级直线移动）: {ex.Message}");
                IsReady = false;
            }
            return groundY;
        }

        /// <summary>
        /// 把出生点吸附到 NavMesh 上（容器顶/挡墙斜面等"网面外"点位贴回最近可走面）。
        /// 找不到 2m 内网面时返回原位 —— 交给 BOT 的降级逻辑处理。
        /// </summary>
        public static Vector3 WarpToNavMesh(Vector3 pos)
        {
            if (!IsReady) return pos;
            if (UnityEngine.AI.NavMesh.SamplePosition(pos, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas))
                return hit.position;
            // 出生点悬在半空（safeY 落在钢架顶）—— 向下再找一次
            if (UnityEngine.AI.NavMesh.SamplePosition(pos + Vector3.down * 1.5f, out var hit2, 3f, UnityEngine.AI.NavMesh.AllAreas))
                return hit2.position;
            return pos;
        }

        // ================================================================
        // 【2026-11 修"出生在进不去的房间"] NavMesh 连通岛分析
        // 封闭房间/集装箱内部同样能烘出 NavMesh（烘焙只看几何，不看有没有门），
        // 所以"贴着网面 + 胶囊净空"挡不住出生在密室里。
        // 做法：把 NavMesh 三角网按共享边做连通分量，只允许出生在**最大连通岛**
        //（= 地图主活动区域）上，密室天然是孤岛，自动被排除。
        // ================================================================
        private static Vector3[] _nv;              // NavMesh 顶点
        private static int[] _nt;                  // NavMesh 三角形索引
        private static int[] _triIsland;           // 每个三角形：0=主岛 1=孤岛
        private static int _mainTriCount;
        private static int _totalTriCount;
        private static readonly System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>> _triGrid
            = new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>>();
        private const float IslandCellSize = 8f;

        private static int FindRoot(int[] parent, int x)
        {
            while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
            return x;
        }

        private static long CellKey(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        private static void BuildIslandData()
        {
            try
            {
                var tri = UnityEngine.AI.NavMesh.CalculateTriangulation();
                _nv = tri.vertices;
                _nt = tri.indices;
                int triCount = _nt.Length / 3;
                _totalTriCount = triCount;
                if (triCount == 0) { _triIsland = null; return; }

                var parent = new int[triCount];
                for (int i = 0; i < triCount; i++) parent[i] = i;

                // 共享边合并 —— 【关键】必须按**世界坐标量化**建顶点 ID。
                // NavMesh.CalculateTriangulation 的三角形是按多边形分组的，相邻多边形的
                // 顶点是**各自复制**的（索引不同、坐标相同）。旧版按顶点索引判共享边，
                // 结果每个多边形自成一个"岛"：实测 1635 个三角形，最大岛只有 4 个 → 检查形同虚设。
                const float Weld = 0.05f;   // 5cm 内视为同一顶点
                var vertIds = new System.Collections.Generic.Dictionary<Vector3Int, int>(4096);
                int NextVid(Vector3 p)
                {
                    var k = new Vector3Int(Mathf.RoundToInt(p.x / Weld),
                                           Mathf.RoundToInt(p.y / Weld),
                                           Mathf.RoundToInt(p.z / Weld));
                    if (!vertIds.TryGetValue(k, out int id)) { id = vertIds.Count; vertIds[k] = id; }
                    return id;
                }
                var vids = new int[triCount * 3];
                for (int i = 0; i < triCount * 3; i++) vids[i] = NextVid(_nv[_nt[i]]);

                var edgeOwner = new System.Collections.Generic.Dictionary<long, int>(triCount * 3);
                for (int t = 0; t < triCount; t++)
                {
                    for (int e = 0; e < 3; e++)
                    {
                        int v0 = vids[t * 3 + e];
                        int v1 = vids[t * 3 + (e + 1) % 3];
                        long key = v0 < v1 ? ((long)v0 << 32) | (uint)v1 : ((long)v1 << 32) | (uint)v0;
                        if (edgeOwner.TryGetValue(key, out int other))
                        {
                            int ra = FindRoot(parent, t), rb = FindRoot(parent, other);
                            if (ra != rb) parent[rb] = ra;
                        }
                        else edgeOwner[key] = t;
                    }
                }

                var size = new System.Collections.Generic.Dictionary<int, int>();
                for (int t = 0; t < triCount; t++)
                {
                    int r = FindRoot(parent, t);
                    size.TryGetValue(r, out int c);
                    size[r] = c + 1;
                }
                int mainRoot = -1, best = -1;
                foreach (var kv in size) if (kv.Value > best) { best = kv.Value; mainRoot = kv.Key; }

                _triIsland = new int[triCount];
                for (int t = 0; t < triCount; t++) _triIsland[t] = FindRoot(parent, t) == mainRoot ? 0 : 1;
                _mainTriCount = best;

                // 空间网格（XZ 8m 格）—— 出生点验证时快速定位候选三角形
                _triGrid.Clear();
                for (int t = 0; t < triCount; t++)
                {
                    Vector3 a = _nv[_nt[t * 3]], b = _nv[_nt[t * 3 + 1]], c = _nv[_nt[t * 3 + 2]];
                    Vector3 ctr = (a + b + c) / 3f;
                    long key = CellKey(Mathf.FloorToInt(ctr.x / IslandCellSize), Mathf.FloorToInt(ctr.z / IslandCellSize));
                    if (!_triGrid.TryGetValue(key, out var list)) { list = new System.Collections.Generic.List<int>(16); _triGrid[key] = list; }
                    list.Add(t);
                }

                Debug.Log($"[MapNavMeshBaker] NavMesh 连通岛: 三角 {triCount}，主岛 {best} 个" +
                          $"（{best * 100f / Mathf.Max(1, triCount):0}%）—— 封闭房间/孤岛不再作为出生点");
            }
            catch (System.Exception ex)
            {
                _triIsland = null;   // 分析失败 → 关闭该检查，不影响其它流程
                Debug.LogWarning($"[MapNavMeshBaker] NavMesh 连通岛分析失败（跳过封闭空间检查）: {ex.Message}");
            }
        }

        /// <summary>
        /// 从**主连通岛**采样出生点 —— 从根本上保证出生在"地图主活动区域"，
        /// 而不是"随机撒点再一个个否决"（否决失败时会退回原位，就会出生在密室里）。
        /// 只在 NavMesh 就绪且主岛有效时返回；否则返回 null，调用方退回随机散布。
        /// </summary>
        public static Vector3[] GetMainIslandSpawnPoints(int count, float groundY, float minSpacing = 8f)
        {
            if (_triIsland == null || _totalTriCount == 0) return null;
            if (_mainTriCount < _totalTriCount * 0.3f)
            {
                Debug.LogWarning($"[MapNavMeshBaker] ⚠ 主岛仅占 {_mainTriCount}/{_totalTriCount}，" +
                                 "不用于出生点采样（NavMesh 可能被墙体碰撞缺失切碎）");
                return null;
            }

            // 收集主岛上"接近主地面层"的三角形中心
            var cands = new System.Collections.Generic.List<Vector3>(_mainTriCount);
            for (int t = 0; t < _triIsland.Length; t++)
            {
                if (_triIsland[t] != 0) continue;
                Vector3 a = _nv[_nt[t * 3]], b = _nv[_nt[t * 3 + 1]], c = _nv[_nt[t * 3 + 2]];
                Vector3 ctr = (a + b + c) / 3f;
                // 【2026-12-09 修"出生在箱顶/集装箱顶"】容差从 2.5m 收紧到 0.8m：
                // 木箱顶(y≈1.0、groundY≈2.0)、集装箱顶、上层甲板都会被剔除，只留主地面层
                if (Mathf.Abs(ctr.y - groundY) > SpawnGroundTolerance) continue;
                // 三角形太小的边角不要（容易卡在栏杆/缝隙边）
                float minEdge = Mathf.Min(Vector3.Distance(a, b),
                                 Mathf.Min(Vector3.Distance(b, c), Vector3.Distance(c, a)));
                if (minEdge < 0.8f) continue;
                cands.Add(ctr);
            }
            if (cands.Count == 0) return null;

            // 洗牌后按最小间距贪心挑选
            for (int i = cands.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                var tmp = cands[i]; cands[i] = cands[j]; cands[j] = tmp;
            }

            // 【2026-12-13 修"僵尸在屋内出生"】只收露天候选点：
            // 主岛三角包含"有门/多开口的房子内部地板"，必须在这里先剔除，
            // 否则僵尸复活点跟着佣兵出生点一起落进屋里。
            int wallMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
            var result = new System.Collections.Generic.List<Vector3>(count);
            float spacing = minSpacing;
            for (int pass = 0; pass < 2 && result.Count < count; pass++)
            {
                for (int i = 0; i < cands.Count && result.Count < count; i++)
                {
                    Vector3 p = cands[i];
                    bool ok = true;
                    for (int k = 0; k < result.Count; k++)
                        if ((result[k] - p).sqrMagnitude < spacing * spacing) { ok = false; break; }
                    if (ok && HasRoofAbove(p, wallMask)) ok = false;   // 室内/棚下 → 不做出生点
                    if (ok) result.Add(p);
                }
                spacing *= 0.6f;   // 第二轮放宽间距
            }
            if (result.Count == 0) return null;

            for (int i = 0; i < result.Count; i++)
                result[i] = new Vector3(result[i].x, result[i].y + 0.05f, result[i].z);
            Debug.Log($"[MapNavMeshBaker] 主岛采样出生点 {result.Count}/{count} 个（间距 {minSpacing:0}m 起）");
            return result.ToArray();
        }

        /// <summary>该点是否位于 NavMesh 的最大连通岛（地图主活动区域）</summary>
        public static bool IsOnMainIsland(Vector3 pos)
        {
            if (_triIsland == null || _totalTriCount == 0) return true;         // 未分析成功 → 不拦截
            if (_mainTriCount < _totalTriCount * 0.05f) return true;            // 主岛异常小 → 不拦截

            int cx = Mathf.FloorToInt(pos.x / IslandCellSize);
            int cz = Mathf.FloorToInt(pos.z / IslandCellSize);
            int bestTri = -1;
            float bestDist = float.MaxValue;
            for (int ox = -1; ox <= 1; ox++)
                for (int oz = -1; oz <= 1; oz++)
                {
                    if (!_triGrid.TryGetValue(CellKey(cx + ox, cz + oz), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        int t = list[i];
                        Vector3 a = _nv[_nt[t * 3]], b = _nv[_nt[t * 3 + 1]], c = _nv[_nt[t * 3 + 2]];
                        if (Mathf.Abs((a.y + b.y + c.y) / 3f - pos.y) > 3f) continue;   // 层高粗筛
                        if (PointInTriangleXZ(pos, a, b, c)) return _triIsland[t] == 0;
                        Vector3 ctr = (a + b + c) / 3f;
                        float d = (ctr.x - pos.x) * (ctr.x - pos.x) + (ctr.z - pos.z) * (ctr.z - pos.z);
                        if (d < bestDist) { bestDist = d; bestTri = t; }
                    }
                }
            if (bestTri >= 0 && bestDist <= 4f) return _triIsland[bestTri] == 0;   // 2m 内最近三角
            // 【2026-12-09】找不到匹配三角 → 保守拒绝。原先"放行"会让未经主岛分析的点位
            // 混进出生链（箱子夹缝/密室/台面的静默逃逸口）；分析不可用时函数开头已提前放行。
            return false;
        }

        /// <summary>
        /// 胶囊净空（过滤角色实体）—— 出生验证可能在玩家 Start 审计阶段再次调用，
        /// 此时 BOT/僵尸已存在；CheckCapsule 无法过滤，会把身边的实体误判成"卡住"。
        /// </summary>
        private static readonly Collider[] _spawnBuf = new Collider[32];

        private static bool CapsuleBlocked(Vector3 a, Vector3 b, float radius, int mask)
        {
            int n = Physics.OverlapCapsuleNonAlloc(a, b, radius, _spawnBuf, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = _spawnBuf[i];
                if (c == null) continue;
                if (BotPerception.IsCharacterCollider(c)) continue;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 【2026-12-09 修"出生在箱子中间出不来"】可脱身检查 ——
        /// 从脚踝高度沿 8 个方向各扫 2.2m 胶囊（半径 0.38），至少 2 个方向畅通才算能走出去。
        /// 夹在两箱之间/开放容器内部时 8 向几乎全被挡住 → 否决。
        /// </summary>
        private static bool HasEscapeRoute(Vector3 ground, int wallMask)
        {
            return CountOpenDirections(ground, wallMask, 2.2f) >= 2;
        }

        /// <summary>8 方向胶囊扫掠，返回无遮挡的方向数（开阔度打分用）</summary>
        private static int CountOpenDirections(Vector3 ground, int wallMask, float dist)
        {
            Vector3 foot = ground + Vector3.up * 0.55f;
            int free = 0;
            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                if (!CapsuleBlocked(foot, foot + dir * dist, 0.38f, wallMask))
                    free++;
            }
            return free;
        }

        /// <summary>
        /// 封闭空间体检 —— 从站立高度向 8 个水平方向打 3.2m 射线，
        /// ≥7 个方向都撞墙即判定为"封闭小房间"。开放场地/走廊最多 2~4 个方向有墙。
        /// </summary>
        private static bool IsEnclosedSpot(Vector3 ground, int wallMask)
        {
            Vector3 eye = ground + Vector3.up * 1.0f;
            int hits = 0;
            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                if (Physics.Raycast(eye, dir, 3.2f, wallMask, QueryTriggerInteraction.Ignore)) hits++;
            }
            return hits >= 7;
        }

        /// <summary>
        /// 【2026-12-13 修"僵尸在屋内出生/复活"】头顶露天体检 ——
        /// 8 方向 3.2m 射线判不出"大房间/多开口"的室内：宽过 6.4m 或有两个门的房间，
        /// 室内地板照样算主岛可站点，佣兵/母体/复活僵尸就会刷在屋里。
        /// 做法：从头顶向上做细胶囊重叠检测（比 Raycast 稳，MeshCollider 单面屋顶也能测到）。
        /// 命中任何高于头顶 0.4m 的实体面 → 判为有屋顶，否决该出生点。
        /// </summary>
        private static bool HasRoofAbove(Vector3 ground, int wallMask)
        {
            Vector3 a = ground + Vector3.up * RoofProbeStartHeight;
            Vector3 b = a + Vector3.up * RoofProbeHeight;
            int n = Physics.OverlapCapsuleNonAlloc(a, b, RoofProbeRadius, _roofBuf, wallMask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = _roofBuf[i];
                if (c != null && c.bounds.max.y > a.y + 0.4f) return true;
            }
            return false;
        }

        /// <summary>头顶体检：胶囊起点（米，站立头高 + 余量）、向上长度与半径</summary>
        private const float RoofProbeStartHeight = 1.6f;
        private const float RoofProbeHeight = 6f;
        private const float RoofProbeRadius = 0.12f;
        private static readonly Collider[] _roofBuf = new Collider[8];

        /// <summary>XZ 平面点是否在三角形内（含边界容差）</summary>
        private static bool PointInTriangleXZ(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            float d1 = (p.x - b.x) * (a.z - b.z) - (a.x - b.x) * (p.z - b.z);
            float d2 = (p.x - c.x) * (b.z - c.z) - (b.x - c.x) * (p.z - c.z);
            float d3 = (p.x - a.x) * (c.z - a.z) - (c.x - a.x) * (p.z - a.z);
            bool hasNeg = d1 < -1e-4f || d2 < -1e-4f || d3 < -1e-4f;
            bool hasPos = d1 > 1e-4f || d2 > 1e-4f || d3 > 1e-4f;
            return !(hasNeg && hasPos);
        }

        // ================================================================
        // 【2026-11 修"出生点在物体里/到不了的地方"】出生点可站性验证
        // ================================================================

        /// <summary>原有点位修正入口；不支持拒绝生成的调用方维持原有兜底。</summary>
        public static Vector3 ValidateSpawnPoint(Vector3 candidate, float groundY = float.NaN)
        {
            if (TryFindValidatedSpawnPoint(candidate, groundY, out Vector3 valid)) return valid;

            Debug.LogError($"[MapNavMeshBaker] 出生点 ({candidate.x:0.0},{candidate.z:0.0}) " +
                           "螺旋 + 主岛全局扫描均找不到合法点 —— 保持原值（FallGuard 兜底）");
            return candidate;
        }

        /// <summary>
        /// 验证出生点的主地面高度、NavMesh 主岛、胶囊净空和脱身通道。
        /// 先检查原位及周围 30m，再扫描主岛；均失败时返回 false，不放行原坐标。
        /// </summary>
        public static bool TryValidateSpawnPoint(Vector3 candidate, float groundY, out Vector3 valid)
        {
            // 佣兵必须能验证主岛连通性，不能降级成仅用射线贴地。
            if (!IsReady || _triIsland == null || _totalTriCount == 0)
            {
                valid = default;
                return false;
            }

            return TryFindValidatedSpawnPoint(candidate, groundY, out valid);
        }

        private static bool TryFindValidatedSpawnPoint(Vector3 candidate, float groundY, out Vector3 valid)
        {
            int wallMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");

            // 螺旋候选：原位优先，再逐环外扩（1.5~30m × 8 方向）。
            // 【2026-11】环数从 8 提到 20：出生点若落在封闭房间中央，最近的"主区域可站点"
            // 可能隔着墙有十几米，搜索半径必须够大才能逃出房间
            for (int ring = 0; ring <= 20; ring++)
            {
                float radius = ring * 1.5f;
                int steps = ring == 0 ? 1 : 8;
                for (int s = 0; s < steps; s++)
                {
                    float ang = s * 45f * Mathf.Deg2Rad;
                    Vector3 probe = ring == 0
                        ? candidate
                        : candidate + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * radius;

                    if (TryStandPointNear(probe, wallMask, groundY, out valid))
                        return true;
                }
            }

            // 【2026-12-09 修"出生在箱顶/夹层出不来"】螺旋失败不再原样返回未验证点（P5 静默逃逸）：
            // 遍历 NavMesh 主岛三角，取"最开阔且通过全部体检"的合法地面点。
            if (TryFindMainIslandStandPoint(wallMask, groundY, out valid))
            {
                Debug.LogWarning($"[MapNavMeshBaker] 出生点 ({candidate.x:0.0},{candidate.z:0.0}) 30m 内无合法点 " +
                                 $"→ 启用主岛全局兜底点 ({valid.x:0.0},{valid.y:0.0},{valid.z:0.0})");
                return true;
            }

            return false;
        }

        /// <summary>螺旋失败后的主岛全局兜底 —— 遍历主岛三角中心，取开阔度最高的合法点</summary>
        private static bool TryFindMainIslandStandPoint(int wallMask, float groundY, out Vector3 valid)
        {
            valid = default;
            if (_triIsland == null || _totalTriCount == 0) return false;

            bool found = false;
            float bestScore = float.NegativeInfinity;
            Vector3 best = default;
            int step = Mathf.Max(1, _triIsland.Length / 400);   // 最多体检 ~400 个候选点
            for (int t = 0; t < _triIsland.Length; t += step)
            {
                if (_triIsland[t] != 0) continue;
                Vector3 a = _nv[_nt[t * 3]], b = _nv[_nt[t * 3 + 1]], c = _nv[_nt[t * 3 + 2]];
                Vector3 ctr = (a + b + c) / 3f;
                if (!float.IsNaN(groundY) && Mathf.Abs(ctr.y - groundY) > SpawnGroundTolerance) continue;
                if (!TryStandPointNear(ctr, wallMask, groundY, out var stand)) continue;

                int open = CountOpenDirections(stand, wallMask, 4f);
                float score = open * 10f - Mathf.Abs(stand.y - (float.IsNaN(groundY) ? stand.y : groundY));
                if (score > bestScore) { bestScore = score; best = stand; found = true; }
            }
            if (found) valid = best;
            return found;
        }

        /// <summary>probe 附近找一个"网面合法 + 胶囊净空 + 能走出去"的可站点</summary>
        private static bool TryStandPointNear(Vector3 probe, int wallMask, float groundY, out Vector3 valid)
        {
            // 1. 贴到可走面
            Vector3 ground;
            if (IsReady)
            {
                if (!UnityEngine.AI.NavMesh.SamplePosition(probe, out var nav, 2f,
                        UnityEngine.AI.NavMesh.AllAreas))
                {
                    valid = default;
                    return false;
                }
                // 吸附过远 = 抓到了另一层/别处的网面（容器顶→甲板横向漂移 10m+ 不算"附近"）；
                // Y 差过大 = 上下层穿越（出生到别的楼层）。
                // 【2026-11 修"出生点漂浮"】严格禁止**向上**吸附超过 0.35m ——
                // SamplePosition 会把 2m 内的上层网面（集装箱顶/棚顶）当成最近点，
                // 出生点被抬到半空就是这条漏的
                Vector3 flat = new Vector3(probe.x, nav.position.y, probe.z);
                if (Vector3.Distance(flat, nav.position) > 2.5f
                    || nav.position.y > probe.y + 0.35f
                    || nav.position.y < probe.y - 2.5f)
                {
                    valid = default;
                    return false;
                }
                ground = nav.position;

                // 【2026-11 修"出生在进不去的房间"】只允许落在 NavMesh 最大连通岛上。
                // 封闭房间/集装箱内部是独立孤岛（没有门 → 与主区域不连通），
                // 贴在网面上也照样会被这里拦掉，螺旋搜索会继续往外找主区域的可站点。
                if (!IsOnMainIsland(ground))
                {
                    valid = default;
                    return false;
                }
            }
            else
            {
                // 烘焙未就绪（船图构建期）：向下射线贴地，命中面必须接近水平
                if (!Physics.Raycast(probe + Vector3.up * 1f, Vector3.down, out var hit, 3f, wallMask,
                        QueryTriggerInteraction.Ignore) || hit.normal.y < 0.7f)
                {
                    valid = default;
                    return false;
                }
                ground = hit.point;
            }

            // 【2026-12-09】出生点 Y 必须锚定主地面层（±0.8m）——
            // 箱顶/集装箱顶/上层甲板/地下夹层一律否决（日志实锤：木箱顶 y=0.9 被当成了出生点）
            if (!float.IsNaN(groundY) && Mathf.Abs(ground.y - groundY) > SpawnGroundTolerance)
            {
                valid = default;
                return false;
            }

            // 2. 站立胶囊净空 —— 按真实玩家 CC 口径（半径 0.42、脚底~头顶 1.8m）严格体检，
            // 防止出生点落在集装箱/管道等的包围体积内部
            if (CapsuleBlocked(ground + Vector3.up * 0.45f, ground + Vector3.up * 1.35f,
                    0.42f, wallMask))
            {
                valid = default;
                return false;
            }

            // 2.5 【2026-12-09 修"出生在箱子中间出不来"】可走出检查 ——
            // 胶囊净空只保证"站得住"，不保证"走得出去"：夹在两箱之间/开放容器内部
            // 照样能通过净空体检。这里沿 8 方向做 2.2m 胶囊扫掠，至少 2 向畅通才算可脱身
            //（1m 宽走廊沿走廊方向天然有 2 向，不会被误杀）。
            if (!HasEscapeRoute(ground, wallMask))
            {
                valid = default;
                return false;
            }

            // 3. 【2026-11 修"出生在进不去的房间"】封闭空间体检（兜底）——
            // 万一墙体碰撞缺失导致 NavMesh 把室内和室外连成一片，连通岛检查就失效了。
            // 这里用最直白的几何判据：从站立高度向 8 个方向打 3.2m 射线，
            // ≥7 个方向都撞墙 = 站在一个封闭小房间里 → 否决。
            // 开放场地/走廊最多 2~4 个方向有墙，不会误杀。
            if (IsEnclosedSpot(ground, wallMask))
            {
                valid = default;
                return false;
            }

            // 4. 【2026-12-13 修"僵尸在屋内出生/复活"】头顶露天体检（兜住大房间/多开口室内）
            if (HasRoofAbove(ground, wallMask))
            {
                valid = default;
                return false;
            }

            valid = ground + Vector3.up * 0.05f;   // 微抬防与地面共面抖动物理
            return true;
        }
    }
}
