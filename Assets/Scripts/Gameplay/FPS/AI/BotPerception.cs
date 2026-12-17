/**
 * BotPerception.cs
 * ------------------------------------------------------
 * BOT 感知静态工具 —— 视锥 / 视线 / 分离转向三件套。
 * MercAIController 与 ZombieEnemy 共用，保证"谁能看见谁"的判定口径一致。
 *
 * 性能约定：
 *   调用方负责节流（10Hz 感知 tick + botId 哈希错帧），本类每次调用只做
 *   一次 RaycastNonAlloc / OverlapSphereNonAlloc，无 GC。
 *
 * 友军过滤口径（沿用 2026-11 智能度修复的教训）：
 *   佣兵/玩家/僵尸的碰撞体一律不挡视线、不截弹道 —— 只有世界几何算遮挡。
 */

using UnityEngine;
using UnityEngine.AI;

namespace Dawn.Gameplay.FPS
{
    public static class BotPerception
    {
        public const float VisionRange = 45f;        // 视锥距离（米）
        public const float VisionAngleDeg = 110f;    // 视锥水平角（度）
        public const float LostSightMemory = 6f;     // 丢失视野后记忆时长（秒）—— 追击最后已知位置

        private static readonly RaycastHit[] _losBuf = new RaycastHit[32];
        private static readonly Collider[] _geomBuf = new Collider[32];
        private static readonly RaycastHit[] _geomHits = new RaycastHit[24];

        /// <summary>两点间视线是否通畅（BOT 实体不遮挡，只有世界几何算挡住）</summary>
        public static bool HasLineOfSight(Vector3 from, Vector3 to)
        {
            Vector3 dir = to - from;
            float dist = dir.magnitude;
            if (dist < 0.001f) return true;
            dir /= dist;

            // 【2026-12-05 修穿墙】边界防坠墙挂在 MinimapHidden 层，不能再整体排除；
            // 角色实体（僵尸/佣兵/玩家）在下面逐条过滤，不影响原"实体不挡视线"口径
            int n = Physics.RaycastNonAlloc(from, dir, _losBuf, dist,
                ~LayerMask.GetMask("ViewModel"), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = _losBuf[i].collider;
                if (IsCharacterCollider(h)) continue;
                return false;   // 真实遮挡物
            }
            return true;
        }

        /// <summary>
        /// 世界几何胶囊遮挡 —— from→to 之间扫一个半径 radius 的胶囊。
        /// 包含 MinimapHidden（防坠边界墙），但过滤僵尸/佣兵/玩家实体与触发器。
        /// 用于鬼手、翻越、降级移动、分离让位等所有"禁止穿墙"的位移前置校验。
        /// </summary>
        public static bool WorldCapsuleBlocked(Vector3 from, Vector3 to, float radius)
        {
            int mask = ~LayerMask.GetMask("ViewModel");
            int n = Physics.OverlapCapsuleNonAlloc(from, to, Mathf.Max(0.05f, radius), _geomBuf, mask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = _geomBuf[i];
                if (c == null || IsCharacterCollider(c)) continue;
                return true;
            }
            return false;
        }

        // 两类 BOT 以相同的世界坐标弧线做预检和实际移动。
        internal static Vector3 JumpPoint(Vector3 from, Vector3 to, float arc, float p)
        {
            Vector3 point = Vector3.Lerp(from, to, p * p * (3f - 2f * p));
            point.y = Mathf.Lerp(from.y, to.y, p) + arc * 4f * p * (1f - p);
            return point;
        }

        internal static bool JumpPathClear(Vector3 from, Vector3 to, float arc, float radius, float height)
        {
            const float skin = 0.04f;
            radius = Mathf.Max(0.05f, radius - skin);
            Vector3 lower = Vector3.up * (radius + skin);
            Vector3 upper = Vector3.up * Mathf.Max(radius + skin, height - radius);
            int mask = ~LayerMask.GetMask("ViewModel");
            for (int i = 0; i < 12; i++)
            {
                Vector3 a = JumpPoint(from, to, arc, i / 12f);
                Vector3 b = JumpPoint(from, to, arc, (i + 1) / 12f);
                Vector3 delta = b - a;
                float length = delta.magnitude;
                // 检查采样端点的重叠，再扫过两点之间；薄网不能从采样间隙漏过。
                if (WorldCapsuleBlocked(b + lower, b + upper, radius)) return false;
                if (length < 0.001f) continue;
                int count = Physics.CapsuleCastNonAlloc(a + lower, a + upper, radius, delta / length,
                    _geomHits, length, mask, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < count; k++)
                    if (!IsCharacterCollider(_geomHits[k].collider)) return false;
            }
            return true;
        }

        /// <summary>世界几何直线遮挡（细检查，用于翻越点高墙判定）—— 实体不挡</summary>
        public static bool WorldLineBlocked(Vector3 from, Vector3 to)
        {
            Vector3 dir = to - from;
            float dist = dir.magnitude;
            if (dist < 0.01f) return false;
            int mask = ~LayerMask.GetMask("ViewModel");
            int n = Physics.RaycastNonAlloc(from, dir / dist, _geomHits, dist, mask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = _geomHits[i].collider;
                if (h == null || IsCharacterCollider(h)) continue;
                return true;
            }
            return false;
        }

        /// <summary>是否为角色实体碰撞体（僵尸/佣兵/玩家）—— 世界几何校验统一豁免</summary>
        public static bool IsCharacterCollider(Collider c)
        {
            if (c == null) return false;
            if (c.GetComponentInParent<ZombieEnemy>() != null) return true;
            if (c.GetComponentInParent<MercAIController>() != null) return true;
            if (c.GetComponentInParent<FpsPlayerController>() != null) return true;
            return false;
        }

        /// <summary>视锥判定：距离 + 朝向角 + 视线，三关全过才算"看见"</summary>
        public static bool CanSee(Transform eye, Vector3 targetCenter)
        {
            Vector3 to = targetCenter - eye.position;
            float dist = to.magnitude;
            if (dist > VisionRange) return false;
            to /= Mathf.Max(dist, 0.001f);
            if (Vector3.Angle(eye.forward, to) > VisionAngleDeg * 0.5f) return false;
            return HasLineOfSight(eye.position, targetCenter);
        }

        /// <summary>
        /// 分离转向 —— 遍历友军位置列表累加排斥偏移，加进寻路目的地，
        /// 根治"16 个 BOT 挤成一坨/贴脸叠模型"。返回叠加后的 destination。
        /// 用列表而不是 OverlapSphere：佣兵改造后没有碰撞体（NavMeshAgent 非 collider），
        /// 且列表 ≤16 时 O(n) 比物理查询更便宜。调用方传同阵营存活 BOT 的 transform。
        /// </summary>
        public static Vector3 WithSeparation(UnityEngine.Transform self, Vector3 destination,
            System.Collections.Generic.IReadOnlyList<UnityEngine.Transform> friendlies, float radius = 1.2f)
        {
            if (!MapNavMeshBaker.IsReady || self == null || friendlies == null) return destination;

            Vector3 selfPos = self.position;
            Vector3 push = Vector3.zero;
            int counted = 0;
            for (int i = 0; i < friendlies.Count && counted < 6; i++)
            {
                var t = friendlies[i];
                if (t == null || t == self) continue;
                Vector3 away = selfPos - t.position;
                away.y = 0f;
                float d = away.magnitude;
                if (d >= radius) continue;
                if (d < 0.01f) { push += new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f); counted++; continue; }
                push += (away / d) * (radius - d);   // 越近推力越大
                counted++;
            }
            if (counted == 0) return destination;
            return destination + push.normalized * Mathf.Min(push.magnitude * 2.5f, 2.5f);
        }

        // ================================================================
        // 人群位置分离（2026-11 修"僵尸堆叠走路/穿玩家"）
        // ================================================================

        /// <summary>
        /// 位置级分离 —— 把重叠的同伴水平推开。WithSeparation 只微调寻路目的地，
        /// 攻击 isStopped / 降级直线移动时完全失效，是"一堆僵尸叠着走"的根因；
        /// 本方法直接修正实际位置，全状态生效。调用方自行节流（建议 0.1s），无 GC。
        /// </summary>
        /// <param name="agent">自身 NavMeshAgent（null/离线 = 降级模式直接挪 transform）</param>
        /// <param name="self">自身 transform</param>
        /// <param name="myRadius">自身分离半径</param>
        /// <param name="others">同伴列表（null 项自动跳过）</param>
        /// <param name="otherRadius">同伴分离半径（统一值）</param>
        /// <param name="selfIdle">【2026-11 修"推着不动的人走"】自身此刻静止 → 不参与分离。
        /// 旧版双向互推：A 走向静止的 B，B 也被 Warp 推开 = "被推着走"。现在只有"移动方"
        /// 被推离静止方身体（等效模型互撞、不推动另一方）；静止但重叠的罕见出生重叠
        /// 由环形布点兜底，不做补偿</param>
        public static void Separate(NavMeshAgent agent, UnityEngine.Transform self, float myRadius,
            System.Collections.Generic.IReadOnlyList<UnityEngine.Transform> others, float otherRadius,
            bool selfIdle = false)
        {
            if (self == null || others == null) return;
            if (selfIdle) return;
            Vector3 pos = self.position;
            Vector3 push = Vector3.zero;
            float minDist = myRadius + otherRadius + 0.12f;   // 0.12m 间隙 —— 模型不贴面
            for (int i = 0; i < others.Count; i++)
            {
                var o = others[i];
                if (o == null || o == self) continue;
                Vector3 d = pos - o.position;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist >= minDist) continue;
                if (dist < 0.01f)   // 完全重合 → 随机方向脱困
                {
                    push += new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f);
                    continue;
                }
                push += (d / dist) * (minDist - dist);   // 越近推越多
            }
            if (push.sqrMagnitude < 1e-6f) return;
            push = Vector3.ClampMagnitude(push, 0.5f);    // 单次修正上限 —— 防大跳变
            Vector3 target = pos + push;
            target.y = pos.y;

            // 推挤落点被世界几何挡住（墙/箱子/边界墙）→ 本帧放弃，宁重叠不卡进墙
            // 【2026-12-05】改用统一世界几何校验：包含 MinimapHidden 边界墙，过滤角色实体
            if (WorldCapsuleBlocked(pos + Vector3.up, target + Vector3.up, myRadius))
                return;

            // 【2026-12-13 修"僵尸原地打转/一分钟只走十米"】不能用 Warp：
            // Warp 会清空当前寻路路径并把 destination 重置到脚下（日志实证 dest==pos、hasPath=False），
            // 而本方法 0.1s 调一次 —— 每次刚算好的路径立刻被清空，僵尸永远重新起步、原地互推。
            // Move 只施加相对位移、保留路径，分离与追击可以同时进行。
            if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Move(push);
            else self.position = target;
        }

        // ================================================================
        // 【2026-12-04 修"碰撞推人"】实体 vs 玩家 每帧贴体让位钳制
        // ================================================================

        private static readonly Collider[] _ejectBuf = new Collider[24];

        /// <summary>
        /// 实体贴体让位 —— 发现自己胶囊与玩家胶囊真实重叠时，把自己挪回接触面外。
        /// 根因：NavMeshAgent 的运动学位移无视物理，会把静态胶囊压进玩家
        /// CharacterController；CC.Move 的 depenetration 便每帧把玩家顶开
        /// （观感"被僵尸/佣兵推着走"）。本钳制保证玩家胶囊永不被侵入 →
        /// depenetration 不触发；碰撞体积保留（玩家走向实体仍被物理挡停）。
        /// 【2026-12-04 二次修复】落点校验改为 OverlapCapsule+实体过滤 —— 旧
        /// CheckCapsule 的 mask 含实体层，尸潮中邻伴胶囊会把"合法让位落点"误判
        /// 成卡墙 → 让位被放弃 → 玩家照样被顶。现在只有世界几何才挡让位。
        /// 注意：只处理玩家对 —— 实体之间物理上互不施力（双方均为无 Rigidbody 的
        /// 静态胶囊），实体间防重叠由 Separate（移动方让位）负责。
        /// 调用方每帧调用，无 GC。
        /// </summary>
        public static bool ClampToPlayer(NavMeshAgent agent, Transform self, float myRadius)
        {
            return ClampToPlayerCore(agent, self, myRadius, self != null ? self.position : Vector3.zero);
        }

        /// <summary>【2026-12-16】按真实 Collider.bounds 取半径与中心（含贴墙推离造成的胶囊中心偏移）。
        /// 旧的固定 SeparationRadius 0.44/0.62 与进化/母体/终结者实际胶囊半径不一致，
        /// 会让玩家 CC 仍被物理挤开；这里统一用实际碰撞体口径，且仍然只移动实体自身。</summary>
        public static bool ClampToPlayer(NavMeshAgent agent, Transform self, Collider bodyCollider)
        {
            if (bodyCollider == null) return ClampToPlayer(agent, self, 0.44f);
            return ClampToPlayerCore(agent, self, Mathf.Max(bodyCollider.bounds.extents.x, 0.01f),
                bodyCollider.bounds.center);
        }

        private static bool ClampToPlayerCore(NavMeshAgent agent, Transform self, float myRadius, Vector3 colliderCenter)
        {
            var pc = FpsPlayerController.Instance;
            if (pc == null || pc.IsDead || self == null) return false;
            Vector3 pp = pc.transform.position;
            Vector3 away = new Vector3(colliderCenter.x - pp.x, 0f, colliderCenter.z - pp.z);
            float contact = myRadius + pc.BodyRadius;   // 两胶囊恰好接触的中心距
            float dist = away.magnitude;
            if (dist >= contact) return false;          // 未重叠（含贴面）→ 不干预，站定不退让
            if (dist < 0.01f) away = self.forward;      // 完全重合 → 沿自身朝向脱困
            else away /= dist;
            Vector3 targetCenter = pp + away * (contact + 0.02f);
            targetCenter.y = colliderCenter.y;

            // 落点被世界几何挡住（玩家把实体顶进墙）→ 本帧放弃，宁重叠不卡进墙。
            // 实体胶囊（其他 BOT/玩家）不算几何 —— 尸潮中让位不再被邻伴误挡
            // 【2026-12-05】查询包含 MinimapHidden：边界防坠墙也要参与，否则可被顶出地图
            int wallMask = ~LayerMask.GetMask("ViewModel");
            Vector3 lo = new Vector3(targetCenter.x, self.position.y + 1f, targetCenter.z);
            int n = Physics.OverlapCapsuleNonAlloc(lo, lo, myRadius, _ejectBuf, wallMask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = _ejectBuf[i];
                if (c == null) continue;
                // 实体与玩家胶囊全部豁免（玩家 CC 也在此列 —— 让位落点贴着玩家是常态）
                if (c.GetComponentInParent<ZombieEnemy>() != null) continue;
                if (c.GetComponentInParent<MercAIController>() != null) continue;
                if (c.GetComponentInParent<FpsPlayerController>() != null) continue;
                return false;   // 真实世界几何阻塞 → 放弃本帧让位
            }

            // 【2026-12-13】贴体让位同样改用 Move —— Warp 会清空寻路路径，导致僵尸每帧重新起步。
            // 【2026-12-16】只移动自己：把碰撞体中心推回接触面，玩家 CC 完全不参与位移。
            Vector3 delta = targetCenter - colliderCenter;
            delta.y = 0f;
            if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Move(delta);
            else self.position += delta;
            return true;
        }

        /// <summary>
        /// NavMesh 安全落位 —— agent 出生/传送时把点吸到网面（烘焙未就绪原样返回）。
        /// </summary>
        public static bool SampleNavPoint(Vector3 pos, out Vector3 snapped)
        {
            if (MapNavMeshBaker.IsReady &&
                NavMesh.SamplePosition(pos, out var hit, 2.5f, NavMesh.AllAreas))
            {
                snapped = hit.position;
                return true;
            }
            snapped = pos;
            return false;
        }

        private static readonly Collider[] _vaultBuf = new Collider[24];
        // 多段攀爬候选台面（同一竖直列可能同时有窗台/箱子/屋檐）
        private static readonly float[] _ledgeH = new float[16];
        private static readonly float[] _ledgeD = new float[16];
        private static readonly RaycastHit[] _ledgeHits = new RaycastHit[32];

        /// <summary>
        /// 【2026-12-04 修"跳到头上站住/跳跃闪回"】翻越/低跳落点实体净空检查 ——
        /// 玩家/佣兵/僵尸的胶囊占位也算占用（CharacterController 也是 Collider），
        /// 落点在任一活实体 0.85m 内 → 拒绝（BOT 不许跳到别人头顶/贴脸落位）。
        /// </summary>
        public static bool IsPointNearEntity(Vector3 p, float radius = 0.85f)
        {
            Vector3 c = p + Vector3.up * 0.9f;
            // 【2026-12-05】僵尸本体挂 MinimapHidden 层 —— 旧 mask 把该层整体排除，
            // 导致"落点压在僵尸身上"检测不到。现在包含该层，靠下面的实体过滤区分。
            int mask = ~LayerMask.GetMask("ViewModel");
            int n = Physics.OverlapSphereNonAlloc(c, radius, _vaultBuf, mask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var col = _vaultBuf[i];
                if (col == null) continue;
                if (col.GetComponentInParent<ZombieEnemy>() != null) return true;
                if (col.GetComponentInParent<MercAIController>() != null) return true;
                if (col.GetComponentInParent<FpsPlayerController>() != null) return true;
            }
            return false;
        }

        /// <summary>
        /// 【2026-12-09 多段攀爬】低障碍/高台跨越探测 —— 不依赖竖直碰撞。
        /// 从前进方向多个点上方往下 RaycastNonAlloc，收集脚底 minRise~maxRise 的所有可站台面，
        /// **按高度从低到高**逐个尝试 NavMesh 落点：5~7m 的高屋顶会先跳中间窗台/箱子，
        /// 下一跳再从那里继续上（多段攀爬）；一次跳不上也不会直接失败。
        /// </summary>
        public static bool TryFindLedgeCrossing(Vector3 feet, Vector3 dir, float maxRise,
            out Vector3 landing, out float rise, float probeHeight = 3f, float minRise = 0.35f)
        {
            landing = feet;
            rise = 0f;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.04f) return false;
            dir.Normalize();

            int mask = ~LayerMask.GetMask("ViewModel");
            probeHeight = Mathf.Max(probeHeight, maxRise);

            // 1) 收集所有可站台面（旧版只取第一个命中 = 最高面，会漏掉屋檐下的窗台）
            int candN = 0;
            for (int i = 0; i < 3 && candN < _ledgeH.Length; i++)
            {
                float d = 1.0f + i * 0.7f;   // 1.0 / 1.7 / 2.4
                Vector3 from = feet + dir * d + Vector3.up * probeHeight;
                int hn = Physics.RaycastNonAlloc(from, Vector3.down, _ledgeHits,
                    probeHeight + 1.5f, mask, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < hn && candN < _ledgeH.Length; k++)
                {
                    var hit = _ledgeHits[k];
                    if (hit.normal.y < 0.6f) continue;                // 只要可站台面
                    if (IsCharacterCollider(hit.collider)) continue;  // 实体不是障碍
                    float h = hit.point.y - feet.y;
                    if (h < minRise || h > maxRise) continue;         // 台阶/矮墙窗口
                    // 同一高度只保留最近的一列（远近两列打到同一屋檐时去重）
                    bool dup = false;
                    for (int c = 0; c < candN; c++)
                        if (Mathf.Abs(_ledgeH[c] - h) < 0.05f) { dup = true; break; }
                    if (dup) continue;
                    _ledgeH[candN] = h;
                    _ledgeD[candN] = d;
                    candN++;
                }
            }
            if (candN == 0) return false;

            // 2) 按高度升序（多段攀爬：先跳最低的可站台面，再继续往上）
            for (int i = 1; i < candN; i++)
            {
                float h = _ledgeH[i], d = _ledgeD[i];
                int j = i - 1;
                while (j >= 0 && _ledgeH[j] > h)
                {
                    _ledgeH[j + 1] = _ledgeH[j];
                    _ledgeD[j + 1] = _ledgeD[j];
                    j--;
                }
                _ledgeH[j + 1] = h;
                _ledgeD[j + 1] = d;
            }

            // 3) 逐个候选台面找 NavMesh 落点（低 → 高）
            for (int ci = 0; ci < candN; ci++)
            {
                rise = _ledgeH[ci];
                float dLedge = _ledgeD[ci];
                for (int i = 0; i < 3; i++)
                {
                    float d = dLedge + 1.2f + i * 0.7f;   // 台面后方 1.2/1.9/2.6
                    Vector3 cand = feet + dir * d;
                    // 高台顶常比脚下高 2.5m+，默认垂直搜索半径吸不到 → 按台面抬升后采网面
                    if (!MapNavMeshBaker.IsReady
                        || !NavMesh.SamplePosition(cand + Vector3.up * rise, out var onHit, 2.5f,
                            NavMesh.AllAreas))
                        continue;
                    Vector3 on = onHit.position;
                    Vector3 flat = on - feet; flat.y = 0f;
                    if (flat.magnitude < 1.6f) continue;                // 必须真的跨过去
                    float dy = on.y - feet.y;
                    if (dy > maxRise + 0.4f || dy < -2.5f) continue;    // 落点高度合理
                    if (on.y < feet.y + rise - 1.0f) continue;          // 落点必须在候选台面附近，别回落到地面
                    if (IsPointNearEntity(on)) continue;                // 落点不压实体

                    // 落点上方净空 —— 别跳进箱体/墙里
                    Vector3 c = on + Vector3.up * 0.9f;
                    int n = Physics.OverlapSphereNonAlloc(c, 0.4f, _vaultBuf, mask,
                        QueryTriggerInteraction.Ignore);
                    bool blocked = false;
                    for (int k = 0; k < n; k++)
                    {
                        var col = _vaultBuf[k];
                        if (col == null || IsCharacterCollider(col)) continue;
                        blocked = true;
                        break;
                    }
                    if (blocked) continue;

                    landing = on;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 【卡死翻越】找"障碍物另一侧"的可达点 —— BOT 被障碍物挡住时调用：
        /// 朝目的地方向试 正前 / 右前 / 左前 三处 2.5m 外的网面点，
        /// 任意命中即可 Warp 翻过去（配合跳跃视觉 = 翻栏观感）
        /// </summary>
        public static bool FindVaultPoint(Vector3 from, Vector3 dest, out Vector3 vault)
        {
            Vector3 dir = dest - from; dir.y = 0f;
            if (dir.sqrMagnitude < 0.04f) dir = Random.insideUnitSphere; else dir.Normalize();
            Vector3 right = Vector3.Cross(dir, Vector3.up).normalized;

            vault = from;
            // 顺序：右前 → 左前 → 正前（侧绕成功率最高，正前大概率还在障碍上）
            Vector3[] probes =
            {
                from + (dir + right * 1.4f).normalized * 2.6f,
                from + (dir - right * 1.4f).normalized * 2.6f,
                from + dir * 2.8f,
            };
            foreach (var p in probes)
            {
                if (SampleNavPoint(p, out var on))
                {
                    // 翻越点必须离卡点 1m 以上 —— 太近等于没挪，会立刻再次卡死
                    if (Vector3.Distance(on, from) < 1f) continue;
                    if (IsPointNearEntity(on)) continue;   // 落点不压在任何实体身上

                    // 【2026-12-05 修"隔墙 Warp"】旧版只做 NavMesh 采样：卡在墙边时
                    // SamplePosition 会吸到墙另一侧的网面点 → Warp 直接穿墙。
                    // 现在只允许"低障碍翻越"：
                    //   ① 落点不能比当前高 1.2m 以上（不许翻高墙/爬平台）
                    //   ② 1.2m 高度处从当前点到落点必须无遮挡（≤1.1m 的矮箱/矮墙可翻）
                    float rise = on.y - from.y;
                    if (rise > 1.2f || rise < -2.5f) continue;
                    if (WorldLineBlocked(from + Vector3.up * 1.2f, on + Vector3.up * 1.2f)) continue;

                    vault = on;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 【掩体利用】找"威胁看不见我"的掩体点 —— 从自身出发环形采样网面点，
        /// 取第一个与威胁间视线被真实几何挡住的点（空地没掩体返回 false，调用方走原行为）。
        /// 探头射击的实现基础：躲进掩体 → 视线断开 → 间歇结束探头（离开掩体视线恢复）重新接战。
        /// </summary>
        public static bool FindCoverPoint(Vector3 self, Vector3 threat, out Vector3 cover)
        {
            cover = self;
            if (!MapNavMeshBaker.IsReady) return false;

            Vector3 dir = threat - self; dir.y = 0f;
            if (dir.sqrMagnitude < 0.04f) dir = Random.insideUnitSphere; else dir.Normalize();
            Vector3 right = Vector3.Cross(dir, Vector3.up).normalized;
            Vector3 back = -dir;

            // 采样顺序：侧后 ×2 → 正后 → 正侧 ×2（掩体常在身侧，侧后最安全）
            Vector3[] probes =
            {
                self + (back + right * 1.2f).normalized * 3f,
                self + (back - right * 1.2f).normalized * 3f,
                self + back * 3.2f,
                self + right * 2.8f,
                self - right * 2.8f,
            };
            for (int i = 0; i < probes.Length; i++)
            {
                if (!SampleNavPoint(probes[i], out var p)) continue;
                if (Vector3.Distance(p, self) < 1.2f) continue;
                // 掩体判据：从这个点的胸口高度看威胁，视线被世界几何挡住
                if (!HasLineOfSight(p + Vector3.up * 1.2f, threat + Vector3.up * 1.2f))
                {
                    cover = p;
                    return true;
                }
            }
            return false;
        }
    }
}
