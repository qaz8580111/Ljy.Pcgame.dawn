/**
 * FallGuard.cs
 * ------------------------------------------------------
 * 掉出地图兜底 —— 挂在玩家与 BOT 身上，通用防掉落（不依赖地图几何）。
 *
 * 为什么需要：外部导入的地图（如 Map_v1）空隙位置不可知，无法逐个补洞。
 * 双保险的第二层（第一层是场景构建器在 bounds 四周建的隐形挡墙 + 接底板）：
 *   记录最近的"安全站立点"，一旦 Y 跌破 killY（bounds 底部再往下）就拉回去。
 *
 * CharacterController 铁律：启用状态下直接改 transform 会被内部碰撞状态回弹，
 * 必须 禁用 → 设置位置 → 再启用（与 SceneManager.ApplySpawnToPlayer 同款手法）。
 *
 * 默认不扣血（fallDamage=0 留配置位）——兜底是救场，不是惩罚。
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public class FallGuard : MonoBehaviour
    {
        /// <summary>跌破此 Y 即判定"掉出地图"（地图 bounds 底部再往下 2m）</summary>
        private float _killY = -1000f;

        /// <summary>最近的安全站立点（grounded 时每 0.5s 采样一次）</summary>
        private Vector3 _lastSafePos;

        /// <summary>出生点 —— 还没采到安全点时的兜底回传位置</summary>
        private Vector3 _spawnPos;

        /// <summary>拉回冷却 —— 防止拉回点本身不合法时每帧复触发</summary>
        private float _cooldown;

        /// <summary>采样计时（0.5s 一次）</summary>
        private float _sampleTimer;

        /// <summary>掉血配置（0 = 不扣血）</summary>
        public float fallDamage = 0f;

        private CharacterController _cc;
        private IDamageable _damageable;
        private UnityEngine.AI.NavMeshAgent _agent;   // BOT 高智商改造后无 CC —— agent 沿网面走不会坠落

        /// <summary>连续悬空计时 —— 超过 MaxAirSeconds 判定"掉进缝隙"，提前拉回</summary>
        private float _airTime;

        /// <summary>上一帧 Y —— 判定"本帧是否真在下降"（空跳上升即清零悬空计时）</summary>
        private float _prevY;

        /// <summary>持续下落多少秒即拉回 —— 不等跌到 killY（地图底部）才救，
        /// 缝隙掉落要坠十几米才触发旧判定，玩家观感就是"掉到地图底部"（2026-11 修复）</summary>
        private const float MaxAirSeconds = 1.5f;

        /// <summary>主甲板高度 —— "甲板下方"救援规则的锚（NaN = 无甲板概念，规则关闭）</summary>
        private float _deckY = float.NaN;

        public void Init(Bounds mapBounds, float groundY = float.NaN)
        {
            float anchor = float.IsNaN(groundY) ? mapBounds.min.y : groundY;
            // 【2026-12-05 修"下层内周期性上下抖动"】多层级地图（下层舱室/地下室等）的主地面
            // groundY 不是地图底部。旧 killY = groundY - 8 会把合法下层（货舱）误判成
            // "掉出地图"，每 2.5s 拉回甲板 → 玩家再掉下去 → 无限上下循环。
            // 现在 killY 同时参考包围盒底部，取更低者，保证合法下层在 killY 之上。
            _killY = Mathf.Min(anchor - 8f, mapBounds.min.y - 2f);
            _deckY = float.IsNaN(groundY) ? float.NaN : groundY;
            _spawnPos = transform.position;
            _lastSafePos = _spawnPos;
            _prevY = _spawnPos.y;
            _cc = GetComponent<CharacterController>();
            _agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            _damageable = GetComponent<IDamageable>();

            Debug.Log($"[FallGuard] {gameObject.name} 防掉落已激活 anchorY={anchor:0.0} killY={_killY:0.0} deckY={_deckY:0.0}");
        }

        private void Update()
        {
            if (Time.time < _cooldown) return;

            Vector3 pos = transform.position;
            bool groundedNow = _cc != null ? (_cc.enabled && _cc.isGrounded) : true;

            // 1. 掉出地图 → 拉回最近安全点
            // 【2026-12-05 修"货舱内周期性上下抖动"】必须同时满足"未接地"或"站在隐形接底板"。
            // 站在货舱/地下室等合法下层时 groundedNow=true 且不是 FallFloor —— 不救，
            // 否则会被每 0.5s 拉回甲板再掉下来，形成无限上-下循环。
            if (pos.y < _killY)
            {
                if (!groundedNow || IsOnFallFloor())
                {
                    PullBack("跌破 killY 掉出地图");
                    return;
                }
            }

            // 【2026-12-05 移除"甲板下方停留超时"规则】
            // 旧规则 pos.y < deckY-1.5 累计 2.5s 就拉回，不区分"站在合法下层"还是"漏进地下"。
            // 地图下层合法空间（主地面下方多层）会被它当成异常区，造成每 2.5s 一次的上下抖动。
            // 真正的坠落由下面第 3 条"未接地 + 持续下降"兜底，不需要这条误伤规则。

            // 2. 安全采样 —— 站在实地上时记住位置（0.5s 一次，省开销）
            // 【2026-11 修复"连跳闪回"】悬空计时清零必须每帧做，不能等 0.5s 采样：
            // 连续跳跃时每次落地窗口只有零点几秒，大概率错过采样时刻 → _airTime 跨跳跃
            // 累积超 1.5s → 误判掉缝 → 拉回上一个采样点（= 玩家看到的"闪回 1 秒前"）
            // 无 CC 的 BOT（NavMeshAgent 沿网面移动）不存在"坠落"语义 —— 视为常站地，
            // 只保留 killY 跌破检查（烘焙失败降级直线移动时 BOT 也不加竖直速度，同样安全）
            if (groundedNow) _airTime = 0f;

            _sampleTimer -= Time.deltaTime;
            if (_sampleTimer <= 0f)
            {
                _sampleTimer = 0.5f;
                if (groundedNow) _lastSafePos = pos;
            }

            // 3. 【缝隙兜底】持续下落超时 → 判定掉进地图缝隙，不等跌到地图底部才救。
            // 【2026-11 修"三段跳闪回"】旧版只按"isGrounded==false 的累计时长"计时：
            // 伊卡洛斯/袋鼠/踏空而行的空跳只是重置竖直速度（人仍不落地），三次跳跃
            // 总滞空轻松超过 1.5s → 误判掉缝 → 拉回 0.5s 前的采样点（观感"闪回"）。
            // 改为"两个条件同时成立"才累计：
            //   ① 已经掉到甲板下方 1.5m —— 任何段数的跳跃都发生在甲板之上，不参与计时
            //   ② 本帧 Y 确实在下降 —— 每次空跳上升都会立刻清零，跨跳跃不可能累积
            // 与上方"逐帧 grounded 清零"配合：连跳、滑翔、从高处跳下都不会再误触发。
            bool descending = pos.y < _prevY - 0.0001f;
            _prevY = pos.y;
            bool belowDeckAir = !float.IsNaN(_deckY) && pos.y < _deckY - 1.5f;
            if (!groundedNow && descending && belowDeckAir)
            {
                _airTime += Time.deltaTime;
                if (_airTime >= MaxAirSeconds) PullBack("持续下落超时（疑似掉入地图缝隙）");
            }
            else
            {
                _airTime = 0f;
            }
        }

        private void PullBack(string reason)
        {
            Vector3 target = _lastSafePos;

            // 【2026-11 修"踩到缝隙直接掉出地图外面"】优先在**当前 XZ 就地**找可站面
            //（甲板层 ±2.5m），把玩家"托回原地地面"而不是瞬移回几秒前的采样点 ——
            // 后者观感是"闪回"，前者像被地面顶回来，体验差别很大。
            if (!float.IsNaN(_deckY))
            {
                int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
                Vector3 from = new Vector3(transform.position.x, _deckY + 2f, transform.position.z);
                var hits = Physics.RaycastAll(from, Vector3.down, 12f, mask, QueryTriggerInteraction.Ignore);
                float bestY = float.NaN, bestDelta = float.MaxValue;
                foreach (var h in hits)
                {
                    if (h.normal.y < 0.55f) continue;
                    if (h.point.y > _deckY + 1.2f) continue;          // 只认甲板及以下
                    float d = Mathf.Abs(h.point.y - _deckY);
                    if (d > 2.5f) continue;                           // 离甲板太远 = 别的地下结构
                    if (d < bestDelta) { bestDelta = d; bestY = h.point.y; }
                }
                if (!float.IsNaN(bestY))
                {
                    Vector3 cand = new Vector3(transform.position.x, bestY + 0.05f, transform.position.z);
                    // 胶囊净空校验 —— 缝隙上方可能是箱体/墙，塞进去会更糟
                    bool blocked = Physics.CheckCapsule(cand + Vector3.up * 0.45f, cand + Vector3.up * 1.35f,
                        0.42f, mask, QueryTriggerInteraction.Ignore);
                    if (!blocked) target = cand;
                }
            }

            // 安全点不能比 killY 还低（异常兜底），否则拉回去又掉
            if (target.y < _killY + 1f) target = _spawnPos;

            // CharacterController 铁律：先禁用再改位置
            bool ccWasEnabled = _cc != null && _cc.enabled;
            if (ccWasEnabled) _cc.enabled = false;
            transform.position = target;
            if (ccWasEnabled) _cc.enabled = true;
            // NavMeshAgent 改位置必须走 Warp，否则内部路径状态还留在旧点（拉回后又走回去）
            if (_cc == null && _agent != null && _agent.enabled) _agent.Warp(target);

            // 掉血配置（默认 0）
            if (fallDamage > 0f && _damageable != null)
                _damageable.TakeDamage(fallDamage, target);

            _airTime = 0f;                // 悬空计时清零
            _cooldown = Time.time + 0.5f; // 冷却防复触发（落地采样需要 0.5s 内完成）
            Debug.LogWarning($"[FallGuard] {gameObject.name} {reason} → 拉回 ({target.x:0.0}, {target.y:0.0}, {target.z:0.0})");
        }

        /// <summary>
        /// 是否站在场景构建器生成的隐形接底板（FallFloor）上。
        /// 只有真正掉到地图底部的接底板才需要救；货舱/地下室等合法下层是普通地面，不救。
        /// </summary>
        private bool IsOnFallFloor()
        {
            int mask = ~LayerMask.GetMask("ViewModel");
            if (Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out var hit, 2f, mask,
                    QueryTriggerInteraction.Ignore))
            {
                return hit.collider != null && hit.collider.gameObject.name == "FallFloor";
            }
            return false;
        }
    }
}
