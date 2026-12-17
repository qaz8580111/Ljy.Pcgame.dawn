/**
 * SkillBase.cs
 * ------------------------------------------------------
 * 技能基类 —— 冷却/持续时间的纯状态机 + 母体具体技能
 *
 * 设计要点：
 *   1. SkillBase 是纯类（非 MonoBehaviour）—— 技能挂在持有者的 Update 里 Tick，
 *      不需要独立 GameObject/协程，生命周期与持有者（母体）完全同步。
 *   2. 效果通过与持有者的组合实现：母体技能持有 ZombieEnemy 引用 ——
 *      效果直接写持有者的增益状态字段，持有者的移动/受伤逻辑读这些字段生效
 *      （数据流单向，无回调纠缠）。
 *   3. 冷却进度 Progress01 供 HUD 图标显示（1=刚开始冷却，0=就绪）。
 *
 * 与 CF 生化/生化Z 的对应（单人裁剪版）：
 *   母体：Rage（狂暴）≈ 生化母体的狂暴化；Stomp（践踏）≈ 母体范围压制。
 *   （2026-11：玩家初始技能 Dash/Shield 已删除 —— 人类成长全部走变异技能池）
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    // ================================================================
    // 技能基类
    // ================================================================

    public abstract class SkillBase
    {
        public string Name;          // HUD/日志显示名
        public float Cooldown;       // 冷却总时长（秒）
        public float Duration;       // 效果持续时间（秒，0=瞬时）

        protected float _cooldownTimer;   // 剩余冷却（<=0 即就绪）

        public SkillBase(string name, float cooldown, float duration)
        {
            Name = name;
            Cooldown = cooldown;
            Duration = duration;
        }

        /// <summary>技能是否就绪（冷却转完）</summary>
        public bool IsReady => _cooldownTimer <= 0f;

        /// <summary>
        /// 冷却进度 0~1（HUD 图标遮罩用）：0=就绪可用，1=刚开始冷却。
        /// 就绪后显示可用态，冷却中按剩余比例显示
        /// </summary>
        public float Progress01 => Cooldown <= 0f ? 0f : Mathf.Clamp01(_cooldownTimer / Cooldown);

        /// <summary>
        /// 尝试激活 —— 冷却中返回 false；激活成功立即进入冷却。
        /// OnActivate 返回 false（条件不满足，如 Stomp 附近无目标）时不进冷却，
        /// 保持"按了没反应但下次还能按"的容错手感
        /// </summary>
        public bool TryActivate()
        {
            if (!IsReady) return false;
            if (!OnActivate()) return false;
            _cooldownTimer = Cooldown;
            return true;
        }

        /// <summary>冷却推进 —— 持有者每帧调用</summary>
        public void Tick(float dt)
        {
            if (_cooldownTimer > 0f) _cooldownTimer -= dt;
        }

        /// <summary>激活效果 —— 子类实现；返回 false 表示条件不满足不进冷却</summary>
        protected abstract bool OnActivate();
    }

    // ================================================================
    // 母体技能一：狂暴（Rage）—— 5s 内移速/攻速 ×1.5，CD 10s
    // ================================================================

    public class RageSkill : SkillBase
    {
        private readonly ZombieEnemy _mother;

        public RageSkill(ZombieEnemy mother)
            : base("狂暴", cooldown: 10f, duration: 5f)
        {
            _mother = mother;
        }

        protected override bool OnActivate()
        {
            if (_mother == null) return false;
            _mother.ApplyRage(Duration, 1.5f);
            return true;
        }
    }

    // ================================================================
    // 母体技能二：践踏（Stomp）—— 半径 4.5m 范围伤害 120（击退已移除），CD 8s
    // ================================================================

    public class StompSkill : SkillBase
    {
        private const float StompRadius = 4.5f;    // 践踏半径
        // 【2026-12-14】改回 35：旧值 120 对 100 血人类一击必杀，跳进人群=附近全部感染。
        // 践踏只压制/削血，真正感染仍走贴身爪击
        private const float StompDamage = 35f;

        private readonly ZombieEnemy _mother;

        public StompSkill(ZombieEnemy mother)
            : base("践踏", cooldown: 8f, duration: 0f)
        {
            _mother = mother;
        }

        protected override bool OnActivate()
        {
            if (_mother == null || _mother.IsHopping) return false;   // 跳跃/攀爬中不踩，避免落地群秒

            // 范围扫描 —— 命中所有 IDamageable（排除母体自身）。
            // 用 OverlapSphere 而不是只打玩家：未来加佣兵 AI 队友/可破坏物时自动纳入
            var center = _mother.transform.position;
            var hits = Physics.OverlapSphere(center, StompRadius);
            bool anyHit = false;

            foreach (var col in hits)
            {
                var target = col.GetComponentInParent<IDamageable>();
                if (target == null || ReferenceEquals(col.GetComponentInParent<ZombieEnemy>(), _mother))
                    continue;   // 无受击体 / 母体自己 —— 跳过

                // 【2026-12-02 用户需求】践踏只结算伤害，不再击退玩家 ——
                // 击退冲量会持续拖动镜头（画面跳动/卡顿感），技能效果保持"直接生效"
                // 【2026-12-14】佣兵走带归属重载，若真被打死也能正确追溯感染者
                if (target is MercAIController merc) merc.TakeDamage(StompDamage, col.ClosestPoint(center), _mother);
                else target.TakeDamage(StompDamage, col.ClosestPoint(center));
                anyHit = true;
            }

            // 视觉反馈 —— 命中才有扬尘环，打空保持"没踩实"的观感
            if (anyHit) _mother.PlayStompShockwave();

            return anyHit;   // 打空不进冷却（母体 AI 的释放条件由它自己把关）
        }
    }
}
