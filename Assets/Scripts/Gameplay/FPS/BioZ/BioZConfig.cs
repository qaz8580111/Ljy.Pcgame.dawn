/**
 * BioZConfig.cs
 * ------------------------------------------------------
 * 生化Z 全局静态数据表 —— PRD v1.0/v1.1 附录数值全部代码化（单一事实源）
 *
 * 数值换算原则（PRD→项目）：
 *   PRD 用 CF 单位（units/s，1u≈1cm）。本项目保持既有米制手感不动
 *   （人类 4.5/7.5 m/s），只按 PRD 取"比例"：僵尸:人类速度 ≈1.2、母体 ≈1.4、
 *   英雄血量 50 倍人类、士气每 10s +5% 上限 +200% 等直接照抄。
 *
 * 扩展指南（详见 Docs/故事/曙光/生化Z模式设计文档.md）：
 *   加技能 → HumanSkills/ZombieSkills 数组加一行 + 宿主效果接线（见 MutationSkill 注释）
 *   调数值 → 只改本文件；所有系统运行时读这里
 */

using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    // ================================================================
    // 枚举 —— 全 BioZ 系统共用
    // ================================================================

    /// <summary>变异技能的效果类型（宿主按类型聚合读取）</summary>
    public enum MutationEffect
    {
        MaxHpMul,        // 生命上限倍率加成（生命补液）
        ReloadSpeedMul,  // 换弹速度加成（高速填装）
        SpeedMul,        // 移速加成（肾上腺素/暴走）
        MeleeKnockback,  // 近战命中击退强度（重击）
        Taunt,           // 嘲讽 —— 强制范围内僵尸转火自己
        DoubleJump,      // 【2026-12-09 拆分】纯二段跳（原伊卡洛斯，空中可再跳一次）
        Glide,           // 【2026-12-09 拆分】滑翔（原伊卡洛斯的滑翔部分）：下落时垂直缓降 + 水平加速
        RegenGrenade,    // 再生手雷：人类玩家和 BOT 定期补给，间隔由 15s 缩短至 7.5s（LV20）
        RegenPerSec,     // 脱战每秒回复比例（再生/恢复强化）
        AttackSpeedMul,  // 攻击间隔缩短（嗜血狂暴）
        AbsorbShield,    // 致命伤吸收盾（铁壁）
        JumpBoost,       // 强化跳跃（跳袭）
        Stealth,         // 隐身 —— 敌方 AI 命中率下降

        // ---- 技能文档 v2 扩充（技能池文档 v2.0 落地） ----
        ExtraJump,       // 纯二段跳无滑翔（旧版袋鼠语义 —— 2026-11 已改用 JumpHeight）
        JumpHeight,      // 袋鼠：起跳初速加成随等级成长
        ReserveAmmoMul,  // 备弹上限加成（备弹补充）—— 拾取时宿主直接扩仓
        GunDamageMul,    // 枪械伤害加成（突击步枪大师 / 合成·驱逐舰）
        LethalEdge,      // 致命打击 —— 下一次命中处决（无视血量，计近战真杀）
        ZombieBomb,      // 僵尸炸弹 —— 致命伤转爆炸+短无敌（限 2 次）
        BackstabCounter, // 背刺反击 —— 背后被近战时缴械+反伤攻击者
        ShareDamage,     // 分摊伤害 —— 受击时按比例转嫁给近距友军并回血
        ContactInfect,   // 接触感染（机制型）—— 无需攻击，碰到人类即感染
        MeleeCombo,      // 合成·剑圣：每 N 次近战触发强力击

        // ---- 全技能池文档 v2.0 扩充 ----
        KnockbackResist,   // 抗击退（坚持不懈：受到的击退冲量按比例衰减）
        DamageTakenReduce, // 受伤减免（钢铁铠甲）
        CooldownReduce,    // 技能冷却缩减（适应力 / 合成·技能大师）
        XpGainMul,         // 经验获取加成（特别奖励）
        SkillUseRestore,   // 技能使用回复（技能熟练：激活成功回血+充能）
        PistolDamageMul,   // 手枪伤害加成（手枪大师 / 合成·能工巧匠）
        MeleeDamageMul,    // 近战伤害加成（格斗大师）
        ArmorPierce,       // 破甲弹头 —— 无视僵尸铁壁吸收盾的比例
        RecoilReduce,      // 后坐力降低（冲锋推进）
        FrontDamageBonus,  // 从目标正面直击时提高伤害
        SpeedSurge,        // 极速飞奔（主动：限时大幅移速）
        FireballZone,      // 火焰球（主动：目标区域持续伤害）
        WebZone,           // 蜘蛛网（主动：区域定身僵尸）
        HealPulse,         // 治疗（主动：范围友军回血）
        GhostHandPull,     // 鬼手（主动：拉拽最近人类 —— 全僵尸可用）
        CrisisDash,        // 危机冲刺（被动：血量越低移速越高）
        FoulAura,          // 污浊之环（被动：周期光环伤害 —— 僵尸侧）
        AuraDamage,        // 光环伤害（合成·泰坦降临 —— 玩家侧；与 FoulAura 分宿主）
        SlimeZone,         // 粘液兽颅（主动：人类减速区）
        HoundCall,         // 僵尸猎犬（主动：召唤弱化猎犬僵尸）
        GlideLandingBlast, // 合成·动力滑翔翼：滑翔落地 AOE 击退+增伤
        TripleJump,        // 合成·踏空而行：三段跳
        MeleeHeavy,        // 合成·全力重击：近战 ×1.5 且必带击退
        BombShield,        // 合成·兽颅护盾：炸弹触发后获得吸收盾

        // ---- 裁剪技能专项落地（文档 §2.3.1 未落地项，2026-11 补齐） ----
        HeadshotResist,    // 爆头增伤减免（钢铁头盔 —— 僵尸侧，爆头判定见 ZombieEnemy.TakeDamage）
        ShotgunMasterMul,  // 霰弹枪伤害加成（霰弹大师 —— WeaponKind.Shotgun）
        SmgMasterMul,      // 冲锋枪伤害加成（冲锋枪大师 —— WeaponKind.Smg）
        SniperMasterMul,   // 狙击枪伤害加成（狙击大师 —— WeaponKind.Sniper）
        RageBombZone,      // 愤怒炸弹（主动：准星落点爆炸，残血增伤）
        SporeAttach,       // 生化孢子（僵尸被动：爪击命中玩家挂三阶段孢子）
        PocketShop,        // 【2026-11 需求】口袋商店：人类持有后随时按 B 购买主武器（不限倒计时）
        RepelBomb,         // 【2026-12-02】抗拒炸弹（僵尸技能）：闪光弹炸开使范围内敌人定身（无伤害）
        VaccineBomb,       // 【2026-12-02】疫苗炸弹（人类技能）：烟雾弹炸开生成伤害烟雾并回满弹夹
        GlassCannon,       // 枪械增伤，同时提高人类承伤
        InfectionRally,    // 感染成功时治疗附近其他僵尸
        WeaponSwitchReward,
        PainMemory,
        BlackHole,
        HuntingInstinct,
        AlloyClaws,
    }

    public enum SkillKind { Passive, Active, Triggered }
    public enum SkillFaction { Human, Zombie, Shared }

    /// <summary>僵尸兵种（PRD v1.0 §3.2）—— 母体不在此列（独立体系）</summary>
    public enum ZombieClassId { Normal, ShadowBarbie, Butcher, Witch }

    // ================================================================
    // 数据结构
    // ================================================================

    /// <summary>变异技能定义（数据行）—— 效果经 MutationEffect 聚合到宿主，
    /// 具体生效点在宿主控制器（FpsPlayerController / MercAIController / ZombieEnemy）</summary>
    public readonly struct MutationSkillDef
    {
        public readonly string id;
        public readonly string name;
        public readonly string desc;
        public readonly SkillFaction faction;
        public readonly SkillKind kind;
        public readonly MutationEffect effect;
        public readonly float value;        // 效果量（加成类=比例；击退=冲量；护盾=吸收量）
        public readonly float duration;     // Active 持续时间（Passive/Triggered=0）
        public readonly float cooldown;     // Active 冷却（Passive/Triggered=0）
        public readonly int maxStacks;      // 可重复拾取层数（被动累加；主动刷新不叠层）
        /// <summary>【2026-12-09】僵尸专属 —— 混合池下人类（玩家/佣兵）抽取时跳过该技能</summary>
        public readonly bool zombieOnly;

        public MutationSkillDef(string id, string name, string desc, SkillFaction faction,
            SkillKind kind, MutationEffect effect, float value,
            float duration = 0f, float cooldown = 0f, int maxStacks = 1, bool zombieOnly = false)
        {
            this.id = id; this.name = name; this.desc = desc;
            this.faction = faction; this.kind = kind;
            this.effect = effect; this.value = value;
            this.duration = duration; this.cooldown = cooldown; this.maxStacks = maxStacks;
            this.zombieOnly = zombieOnly;
        }

        public bool AppliesTo(SkillFaction hostFaction) => faction == SkillFaction.Shared || faction == hostFaction
            || effect == MutationEffect.SpeedMul || effect == MutationEffect.RegenPerSec
            || effect == MutationEffect.HuntingInstinct;
    }

    /// <summary>僵尸兵种定义 —— 感染链新僵尸按权重 Roll 一种（母体除外）</summary>
    public readonly struct ZombieClassDef
    {
        public readonly ZombieClassId id;
        public readonly string name;
        public readonly string modelPath;   // Resources 下的兵种专属模型（空=沿用 Zombie_Man）
        public readonly float hpMul;
        public readonly float speedMul;
        public readonly float damageMul;
        public readonly float scale;        // 模型+碰撞整体缩放（芭比小体型=更难被点中）
        public readonly Color tint;         // 单模型资产下的视觉区分染色
        public readonly int weight;         // 刷新权重（百分比）

        public ZombieClassDef(ZombieClassId id, string name, float hpMul, float speedMul, float damageMul, float scale, Color tint, int weight, string modelPath = "")
        {
            this.modelPath = modelPath;

            this.id = id; this.name = name; this.hpMul = hpMul; this.speedMul = speedMul;
            this.damageMul = damageMul; this.scale = scale; this.tint = tint; this.weight = weight;
        }
    }

    // ================================================================
    // 配置表
    // ================================================================

    public static class BioZConfig
    {
        // ---------------- 经验与等级（PRD v1.0 §4.1） ----------------
        // 【2026-12-07】升级过快：XP 获取大幅下调 + 需求曲线抬高，整体节奏约放慢 6~7 倍
        public const float XpHumanDamageRate = 0.20f;       // 人类 XP += 输出伤害×0.20
        /// <summary>【2026-12-14】僵尸承伤经验参照人类输出经验取半额：挨打也能涨，但不会
        /// 因为被集火就瞬间升级；0.20×0.5=0.10（原 0.08 偏低）。</summary>
        public const float XpZombieTakenRate = XpHumanDamageRate * 0.5f;
        public const float XpInfectionBonus = 150f;         // 感染成功 +150
        public const int LevelCapBase = 30;                 // 玩家全程等级上限（需求：最高 30 级）
        public const int LevelCapMax = 30;                  // 硬顶 30 级

        /// <summary>
        /// 升到 level+1 所需 XP —— 2026-12-07 再次大幅抬高：
        ///   300 + 130·(L-1) + 8·(L-1)²
        /// 1→30 级累计约 13.4 万 XP（旧曲线约 4.9 万），配合 XP 获取下调，第一回合不再轻松 10 级+。
        /// </summary>
        public static float XpToNext(int level)
        {
            int n = Mathf.Max(0, level - 1);
            return 300f + 130f * n + 8f * n * n;
        }

        /// <summary>等级上限 —— 与回合无关（成长跨回合继承，全程可升到 30 级）</summary>
        public static int LevelCapForRound(int round) => LevelCapMax;

        // ---------------- 战斗能量（PRD v1.0 §4.3） ----------------
        public const float EnergyMax = 100f;
        public const float EnergyDealtRate = 0.05f;         // 输出伤害×0.05
        public const float EnergyTakenRate = 0.08f;         // 承受伤害×0.08
        public const float EnergyRerollCost = 100f;         // 人类满能量 = 三选一 Reroll 一次

        // ---------------- 人类士气（2026-12-06 用户规则改造） ----------------
        // 100% 起步（= 原伤害），每少 1 名存活人类全体人类伤害 +10%，不设上限
        public const float MoralePerDeathBonus = 0.10f;

        // ---------------- 英雄决战（PRD v1.0 §2 / v1.1 §2） ----------------
        public const float HeroTriggerTimeLeft = 30f;       // 剩余 <30s 且有存活人类 → 触发
        public const float HeroPlayerHp = 5000f;            // 英雄 HP（50 倍人类）
        public const float HeroDamageMul = 3f;              // 枪械伤害 ×3
        public const float HeroMeleeDamage = 1500f;         // 英雄近战处决伤害
        public const float HeroMercHp = 2000f;              // AI 英雄血量
        public const float HeroMercDamageMul = 2.5f;        // AI 英雄伤害
        public const float HeroZombieBerserkSpeed = 1.25f;  // 英雄阶段僵尸狂暴（速度）
        public const float HeroZombieBerserkAttack = 1.3f;  // 英雄阶段僵尸攻速（间隔×1/1.3）

        // ---------------- AI 参数（PRD v1.1 附录） ----------------
        public const float AiHumanSkillChance = 0.2f;       // 人类 Bot 遇况放技能概率 20%
        public const float AiZombieSkillChance = 0.4f;      // 僵尸 Bot 放技能概率 40%
        public const float AiFleeHpRatio = 0.3f;            // 撤退血线 30%

        // ---------------- DDA 动态难度（PRD v1.1 §5.2） ----------------
        public const float DdaStepPerSignal = 0.08f;        // 每个难度信号 ±8%
        public const float DdaMin = 0.8f;
        public const float DdaMax = 1.3f;
        public const float DdaLowHpThreshold = 0.3f;        // 回合末血量低于此 → 降难度信号

        // ---------------- 补给箱僵尸化（PRD v1.0 §5） ----------------
        public const float CrateZombieConvertSeconds = 15f; // 15s 未被人类拾取 → 僵尸补给箱
        public const float CrateAmmoRefillRatio = 0.5f;     // 佣兵拾箱补弹比例（FindAmmo 行为的意义）

        // ---------------- 僵尸血量（2026-12-06 三级形态：普通 / 进化 / 母体） ----------------
        // 标定依据：AWP 躯干 300 / 爆头 600；感染者普通级 2400 = 4 枪爆头 / 8 枪躯干。
        // 实际血量 = 等级基础值 × 兵种 hpMul（感染者1.0 / 芭比0.6 / 屠夫2.0 / 术尸1.3）
        public const float NormalZombieHp = 2400f;          // 普通级基础血量
        public const float EvolvedZombieHp = 4000f;         // 进化级基础血量
        public const float MotherZombieHp = 6000f;          // 母体级基础血量
        public const float HoundHp = 800f;                  // 猎犬（召唤物）血量

        // ---------------- 僵尸基础机动（2026-12-13 用户需求：僵尸基础速度/跳跃高于人类） ----------------
        // 人类基准：WalkSpeed=4.5 m/s / SprintSpeed=7 m/s / JumpForce=5（约 1.27m 跳高）。
        // 僵尸作为"追猎方"，基础移速高于人类步行、低于人类冲刺；跳跃可跨越 1.8m 矮障碍（人类 1.27m）。
        // 实际移速还会再乘兵种 speedMul（感染者1.0 / 芭比1.3 / 屠夫0.9 / 术尸1.0）。
        public const float ZombieSpeedNormal = 5.0f;        // 普通级基础移速
        public const float ZombieSpeedEvolved = 5.6f;       // 进化级基础移速
        public const float ZombieSpeedMother = 6.2f;        // 母体级基础移速
        public const float ZombieJumpHeight = 1.8f;         // 可跨越的矮障碍高度（人类跳跃约 1.27m）

        // ---------------- 终结者模式（2026-12-03 用户需求） ----------------
        public const float HumanHpTerminator = 1000f;       // 终结者模式人类基础血量（生化模式通用设定）
        public const float TerminatorHp = 20000f;           // 终结者血量（Boss 位，普通僵尸 8 倍）
        public const float TerminatorSpeed = 5.2f;          // 终结者移速（僵尸基础档，略高于人类步行）
        public const float TerminatorLight = 1000f;         // 终结者轻击伤害
        public const float TerminatorHeavy = 4000f;         // 终结者重击伤害
        public const float TermZombieLight = 1000f;         // 终结者模式普通/母体僵尸轻击
        public const float TermZombieHeavy = 2000f;         // 终结者模式普通/母体僵尸重击
        public const int TermZombieHeavyEveryN = 3;         // 每 3 次攻击第 3 次为重击
        public const int TermEvolveKills = 3;               // 终结者模式每级进化阈值：普通→进化 / 进化→母体
        public const float GhostHunterHp = 8000f;           // 幽灵猎手血量
        public const float HunterMeleeLight = 1000f;        // 猎手近战轻击
        public const float HunterMeleeHeavy = 4000f;        // 猎手近战重击

        // ---------------- 僵尸 G 键主动技能（终结者/母体） ----------------
        public const float SkillGDuration = 5f;             // 护盾/加速持续时间
        public const float SkillGCooldown = 15f;            // 共用冷却
        public const float SkillGShieldReduce = 0.5f;       // 终结者护盾减伤 50%
        public const float SkillGSpeedMul = 1.5f;           // 母体加速 ×1.5
        // 【2026-12-11】AI 僵尸（进化级/母体）自动放 G 的概率：2s 检查一次，
        // 原 25% 在 15s CD 下观感偏"从不放"，上调到 40% 后基本每次 CD 好都会用出来。
        public const float AiZombieGSkillChance = 0.40f;

        // ---------------- 僵尸静止回血（两套生化模式共用） ----------------
        // 【2026-12-06 用户规则】移动中 / 受伤后 5s 内绝不回血；必须“静止 + 未受伤”连续 5s，
        // 之后按每秒 10% 最大生命恢复（脱战恢复能力，鼓励玩家持续压制）。
        public const float ZombieRegenDelay = 5f;           // 连续静止且未受伤 5s 后才开始回血
        public const float ZombieRegenRate = 0.10f;         // 每秒回最大生命的 10%
        public const float ZombieRegenMoveThreshold = 0.1f; // agent 速度低于此视为"静止"

        // ---------------- 堆叠/跳跃点（PRD v1.1 §3.2） ----------------
        public const float ClimbPointRadius = 6f;           // 僵尸多远的跳跃点值得绕
        public const float StackAllyRadius = 1.2f;          // 跳跃点内同伴判定半径
        public const float StackExemptSeconds = 2f;         // 堆叠时分离豁免窗口（防推挤打断人梯）

        // ---------------- 垂直追击 / 上屋顶（2026-12-09 用户需求） ----------------
        // 玩家站屋顶/高台时，NavMesh 直连不可达。旧版把屋顶坐标交给 SetDestination
        // 后 agent 停在正下方且 remainingDistance 归零 → 卡死检测不启动 → 原地站桩。
        // 新流程：周期性用 NavMesh.CalculatePath 判可达性；不可达就改道"攀爬点/包围点"，
        // 到点后允许更大落差的攀爬跳（常规低障碍跳仍限 1.1m，不受影响）。
        public const float RoofChaseProbeInterval = 0.5f;   // 可达性重算间隔（秒）
        public const float RoofApproachRadius = 30f;        // 搜索可上高台点的半径
        public const float MaxVerticalHopRise = 3.5f;       // 垂直追击时允许的攀爬落差（米，与跳跃点扫描上限一致）
        public const float SkillLeapRise = 7f;              // 【2026-12-09】"跳袭"激活时的技能跳落差上限（光墙兜底）
        public const float VerticalHopCooldown = 1.2f;      // 攀爬尝试冷却（秒）
        /// <summary>无路可上时绕目标找"建筑外侧"的候选半径（从小到大取第一个头顶开阔的点）</summary>
        public static readonly float[] RoofSiegeRingRadii = { 5f, 8f, 11f, 15f, 20f };
        public const float VerticalClimbArriveDist = 1.6f;  // 判定"已到攀爬点"的水平距离

        // ---------------- 人梯堆叠（2026-12-09 用户需求） ----------------
        // 高屋顶/光墙：一只僵尸站定当踏板，同伴踩到它头顶再跳；总高度 = 层数×1.8m + 单段跳。
        public const float StackBoostPerZombie = 1.8f;      // 每垫一只僵尸额外提供的起始高度（米）
        public const int StackMaxBases = 2;                 // 一次攀爬最多踩几只同伴（合计 3 层 ≈ 5.4m）
        public const float StackAllySearchRadius = 2.4f;    // 找垫脚同伴的半径（聚拢人群密度）
        public const float StackBraceSeconds = 2.2f;        // 垫脚者保持站定的时长
        public const float StackTryCooldown = 3f;           // 人梯尝试冷却（秒）
        public const float StackWaitSeconds = 1.2f;         // 攀爬失败后原地等待同伴聚集的时长

        // ---------------- 爆头判定（钢铁头盔的前置 —— 僵尸受击部位检测） ----------------
        public const float HeadshotDamageMul = 2f;          // 枪械命中头部 = ×2
        /// <summary>【2026-12-06】无头骨回退口径：只取胶囊顶部 10%（旧 25% 会连脖子/肩一起算）</summary>
        public const float HeadZoneRatio = 0.10f;
        /// <summary>头部球体半径（米，按体型缩放）—— 射线穿过这个球才判定爆头</summary>
        public const float HeadHitRadius = 0.28f;
        /// <summary>【2026-12-06】头部高度带兜底：命中点距头骨中心该高度内也算爆头（保证爆头数字可见）</summary>
        public const float HeadVerticalBand = 0.14f;
        /// <summary>无头骨时头部球心 = 胶囊顶下方该比例高度处</summary>
        public const float HeadFallbackTopRatio = 0.08f;

        // ---------------- 武器大师口径（2026-11 武器类型扩充后） ----------------
        // 冲锋枪/霰弹/狙击大师 = 对应 WeaponKind 的伤害加成（与步枪/手枪大师同构，
        // 接线点 FpsPlayerController.FireOnce 的 Kind 分流；机枪无大师技能 —— CF 口径）

        // ---------------- 愤怒炸弹（准星落点即时爆炸，残血增伤） ----------------
        public const float RageBombRadius = 4f;             // 爆炸半径
        public const float RageBombBaseDamage = 150f;       // 满血基础伤害
        public const float RageBombLowHpExtraMul = 2f;      // 残血系数：×(1 + 损血比×2)，空血 = ×3

        // ---------------- 近战轻/重击（CF 经典左轻右重，2026-11） ----------------
        public const float MeleeHeavyDamageMul = 2f;        // 右键重击伤害 ×2（40→80，吃格斗大师再乘）
        public const float MeleeHeavyInterval = 1.4f;       // 重击挥击间隔（轻击=1/FireRate≈0.83s）

        // ---------------- 投掷武器（4 号槽位：手雷/闪光/烟雾/燃烧瓶） ----------------
        public const float ThrowMaxDist = 22f;              // 投掷最远瞄准距离（米）
        public const float FragRadius = 4.5f;               // 手雷爆炸半径
        // 【2026-12-09 用户需求】手雷伤害大幅上调：中心 120→800，边缘系数 0.4→0.6（边缘 480）。
        // 原 120 相对普通僵尸 2400 血几乎无感；现在中心约 1/3 血、边缘 1/5 血，手雷才有投掷价值。
        public const float FragDamage = 800f;               // 手雷中心伤害
        public const float FragEdgeDamageMul = 0.6f;        // 边缘伤害系数（中心→边缘线性衰减）
        public const float FlashRadius = 6f;                // 闪光弹致盲半径
        public const float FlashStunSeconds = 3f;           // 僵尸被致盲定身时长
        public const float SmokeRadius = 6f;                // 烟雾弹遮蔽半径
        public const float SmokeSeconds = 8f;               // 烟幕存活时长（区内人类不被僵尸锁定）
        public const float MolotovRadius = 5f;              // 燃烧瓶区域半径（= 火焰球口径）

        // ---------------- 生化孢子（三阶段进化子系统，实体见 BioZSpore） ----------------
        public const float SporeStageSeconds = 10f;         // 每阶段时长（阶段1=0-10s，阶段2=10-20s，20s 爆裂）
        public const float SporeDotStage1 = 4f;             // 阶段1 每秒伤害
        public const float SporeDotStage2 = 8f;             // 阶段2 每秒伤害
        public const float SporeBurstDamage = 80f;          // 爆裂伤害
        public const float SporeInvertSeconds = 4f;         // 爆裂毒气：输入反转时长


        // ================================================================
        // 技能池（PRD v1.0 §4.2 + v1.1 §4.2 交互逻辑）
        // 宿主效果接线点：
        //   人类被动 → FpsPlayerController/MercAIController 读 prog.GetXxxMul
        //   人类主动 → 玩家 G/V/B 键（FpsInput Skill1~3）；Bot 按概率自动
        //   僵尸   → ZombieEnemy 读 prog.GetXxx + 自动释放
        // ================================================================

        public const float GlassCannonTakenRatio = 5f / 6f; // 承伤以同一成长值折算：12% → 10%
        public const float InfectionRallyRadius = 6f;

        public static readonly MutationSkillDef[] SharedSkills =
        {
            new MutationSkillDef("life_fluid", "生命补液", "生命上限 +20%（随等级成长）",
                SkillFaction.Shared, SkillKind.Passive, MutationEffect.MaxHpMul, 0.2f, maxStacks: 3),
            new MutationSkillDef("steel_armor", "钢铁铠甲", "受到的所有伤害 -8%（随等级成长）",
                SkillFaction.Shared, SkillKind.Passive, MutationEffect.DamageTakenReduce, 0.08f, maxStacks: 3),
            new MutationSkillDef("special_bonus", "特别奖励", "经验获取 +15%（随等级成长）",
                SkillFaction.Shared, SkillKind.Passive, MutationEffect.XpGainMul, 0.15f, maxStacks: 2),
        };

        public static readonly MutationSkillDef[] HumanSkills =
        {
            new MutationSkillDef("hunting_instinct", "狩猎本能", "直接命中后标记单一敌人 3 秒，触发间隔 6 秒；遮挡时隐藏，仅真人可用。",
                SkillFaction.Human, SkillKind.Triggered, MutationEffect.HuntingInstinct, 1f),
            new MutationSkillDef("weapon_switch_reward", "切枪奖励", $"主副枪互切后 {WeaponSwitchRewardWindow:0} 秒内的下一发枪伤提升（打空也消耗）；触发冷却 {WeaponSwitchRewardCooldown:0} 秒。",
                SkillFaction.Human, SkillKind.Triggered, MutationEffect.WeaponSwitchReward, 0.15f),
            new MutationSkillDef("glass_cannon", "玻璃大炮", "提高直接枪械命中伤害，同时提高自身承伤；仅人类玩家和佣兵生效。",
                SkillFaction.Human, SkillKind.Passive, MutationEffect.GlassCannon, 0.12f),
            new MutationSkillDef("fast_reload", "高速填装", "换弹速度 +50%（随等级成长，满 100% 后无需换弹）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.ReloadSpeedMul, 0.5f, maxStacks: 2),
            new MutationSkillDef("adrenaline",  "肾上腺素", "移动速度 +15%（随等级成长）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.SpeedMul, 0.15f, maxStacks: 2),
            new MutationSkillDef("heavy_strike","重击",     "近战命中把僵尸击退（触发即生效）",
                SkillFaction.Human, SkillKind.Triggered,
                MutationEffect.MeleeKnockback, 9f),
            // 【2026-12-09 用户需求】原「伊卡洛斯」拆成两个通用技能：
            //   ① 二段跳 = 空中可再跳一次（保留原 id "icarus"，跨回合旧存档技能不丢）；
            //   ② 滑翔   = 原伊卡洛斯的滑翔部分独立成技能（下落时按住跳跃缓降 + 水平加速）。
            new MutationSkillDef("icarus",      "二段跳",   "解锁二段跳：空中可以再跳一次",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.DoubleJump, 1f),
            new MutationSkillDef("glide",       "滑翔",     "下落时按住跳跃键滑翔：垂直缓慢下落，水平移动速度加快",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.Glide, 1f),
            new MutationSkillDef("regen_grenade", "再生手雷", "人类玩家和 BOT 定期获得 1 枚手雷，补给间隔由 15 秒缩短至 LV20 的 7.5 秒，回合结束后重置",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.RegenGrenade, 1f),

            // ---- 技能文档 v2 扩充（人类侧） ----
            new MutationSkillDef("regen_boost",  "恢复强化", "脱战 3 秒后，每秒回复 0.5% 最大生命，LV20 提升至 1%",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.RegenPerSec, 0.005f, maxStacks: 2),
            new MutationSkillDef("kangaroo",     "袋鼠",     "起跳初速 +30%，LV20 提升至 +60%",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.JumpHeight, 0.3f),
            new MutationSkillDef("ammo_logistics","备弹补充", "备弹上限 +50%（随等级成长，满 100% 后无限备弹）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.ReserveAmmoMul, 0.5f, maxStacks: 2),
            new MutationSkillDef("rifle_master", "步枪大师", "枪械伤害 +20%（随等级成长，近战不吃）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.GunDamageMul, 0.2f, maxStacks: 2),

            // ---- 全技能池文档 v2.0 扩充（人类侧） ----
            // 【2026-11 技能审计】"适应力"（技能冷却 -10%）已从人类池移除 ——
            // 人类主动技能全部取消后 CooldownReduce 在人类侧没有任何消费点（学了不生效）。
            // 僵尸侧 z_adaptability 保留（僵尸有 8 个自动释放的主动技能，真实生效）
            // 【2026-12-09 用户需求】「坚持不懈」改为僵尸专属（效果是受到击退 -40%，
            // 只对僵尸有实际意义）—— 人类侧重复定义已删除，统一使用 ZombieSkills 的 z_perseverance。
            new MutationSkillDef("pistol_master",   "手枪大师",   "手枪伤害 +30%（随等级成长）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.PistolDamageMul, 0.3f, maxStacks: 2),
            new MutationSkillDef("melee_master",    "格斗大师",   "近战伤害 +50%（随等级成长，范围不缩放）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.MeleeDamageMul, 0.5f, maxStacks: 2),
            new MutationSkillDef("armor_pierce",    "破甲弹头",   "射击无视僵尸铁壁护盾 30%（随等级成长）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.ArmorPierce, 0.3f, maxStacks: 2),
            new MutationSkillDef("charge_advance",  "冲锋推进",   "后坐力 -20%（随等级成长）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.RecoilReduce, 0.2f, maxStacks: 2),
            new MutationSkillDef("front_assault",   "正面突击",   "从目标正面命中时伤害 +15%（随等级成长）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.FrontDamageBonus, 0.15f, maxStacks: 2),

            // ---- 武器大师（对应枪械类型伤害加成） ----
            new MutationSkillDef("shotgun_master",  "霰弹大师",   "霰弹枪伤害 +40%（随等级成长）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.ShotgunMasterMul, 0.4f, maxStacks: 2),
            new MutationSkillDef("smg_master",      "冲锋枪大师", "冲锋枪伤害 +25%（随等级成长）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.SmgMasterMul, 0.25f, maxStacks: 2),
            new MutationSkillDef("sniper_master",   "狙击大师",   "狙击枪伤害 +50%（随等级成长）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.SniperMasterMul, 0.5f, maxStacks: 2),

            // ---- 【2026-12-02 需求】口袋商店 ----
            new MutationSkillDef("pocket_shop",     "口袋商店",   "战斗中随时按 B 购买/更换主武器（不限倒计时）",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.PocketShop, 1f),

            // ---- 【2026-12-02 需求】炸弹类技能（默认不带闪光弹/烟雾弹，学会技能各补 1 枚）----
            // 疫苗炸弹（人类）：疫苗弹（复用烟雾弹模型）—— 炸开处生成疫苗雾：
            // 对僵尸持续少量伤害，并持续恢复范围内人类的武器弹夹；爆炸瞬间回满投掷者弹夹
            new MutationSkillDef("vaccine_bomb",    "疫苗炸弹",   "获得疫苗弹（烟雾弹模型）：炸开生成疫苗雾，对僵尸持续伤害并恢复范围内人类弹夹",
                SkillFaction.Human, SkillKind.Passive,
                MutationEffect.VaccineBomb, 1f),
        };

        public const float WeaponSwitchRewardWindow = 3f;
        public const float WeaponSwitchRewardCooldown = 5f;

        public static readonly MutationSkillDef[] ZombieSkills =
        {
            new MutationSkillDef("black_hole", "黑洞", "在死亡原点预警 1 秒，再短时牵引 4 米内同层人类；不造成伤害或感染。",
                SkillFaction.Zombie, SkillKind.Triggered, MutationEffect.BlackHole, 1f, zombieOnly: true),
            new MutationSkillDef("alloy_claws", "合金利爪", "延长擦伤距离，不扩大贴身感染距离；擦伤不能致死。",
                SkillFaction.Zombie, SkillKind.Passive, MutationEffect.AlloyClaws, 0.1f, zombieOnly: true),
            new MutationSkillDef("pain_memory", "痛苦记忆", "复活后，仅减免最近一次直接枪击致死来源的枪伤；匿名或间接致死会清除记忆。",
                SkillFaction.Zombie, SkillKind.Triggered, MutationEffect.PainMemory, 0.08f, zombieOnly: true),
            new MutationSkillDef("infection_rally", "战地恢复", $"感染成功时治疗 {InfectionRallyRadius:0} 米内其他存活僵尸，不含猎犬和新感染者。",
                SkillFaction.Zombie, SkillKind.Passive, MutationEffect.InfectionRally, 0.015f),
            new MutationSkillDef("regen",      "再生",     "静止且脱战 5 秒后，每秒回复 0.25% 最大生命，LV20 提升至 0.5%",
                SkillFaction.Zombie, SkillKind.Passive,
                MutationEffect.RegenPerSec, 0.0025f, maxStacks: 3),
            new MutationSkillDef("iron_wall",  "铁壁",     "受到致命伤害时吸收 500 点（随等级成长）",
                SkillFaction.Zombie, SkillKind.Triggered,
                MutationEffect.AbsorbShield, 500f, maxStacks: 2),

            // ---- 技能文档 v2 扩充（僵尸侧） ----
            new MutationSkillDef("backstab_counter", "背刺反击", "被近战背击时，使攻击者缴械 5 秒并造成反击伤害（随等级成长）",
                SkillFaction.Zombie, SkillKind.Triggered,
                MutationEffect.BackstabCounter, 1f),
            new MutationSkillDef("share_damage", "分摊伤害", "受击时将 10% 伤害转嫁给 4 米内友军，并回复转嫁量的一半；转嫁比例在 LV20 提升至 20%",
                SkillFaction.Zombie, SkillKind.Passive,
                MutationEffect.ShareDamage, 0.1f, maxStacks: 2),
            // 【2026-12-16】机制型、无成长：学会即解锁"触碰即感染"，不再有任何阈值
            new MutationSkillDef("contact_infection", "接触感染", "机制型：无需攻击，僵尸触碰到人类即感染（无成长）",
                SkillFaction.Zombie, SkillKind.Passive,
                MutationEffect.ContactInfect, 1f),

            // ---- 全技能池文档 v2.0 扩充（僵尸侧） ----
            new MutationSkillDef("z_adaptability",  "适应力",     "技能冷却时间 -10%（随等级成长）",
                SkillFaction.Zombie, SkillKind.Passive,
                MutationEffect.CooldownReduce, 0.1f, maxStacks: 2),
            new MutationSkillDef("z_skill_prof",    "技能熟练",   "主动技能成功使用后充能 20；回复 1.5% 最大生命，LV20 提升至 3%（回血每 6 秒最多一次）",
                SkillFaction.Zombie, SkillKind.Passive,
                MutationEffect.SkillUseRestore, 0.015f, maxStacks: 2),
            new MutationSkillDef("z_perseverance",  "坚持不懈",   "受到的击退效果 -40%（随等级成长）",
                SkillFaction.Zombie, SkillKind.Passive,
                MutationEffect.KnockbackResist, 0.4f, maxStacks: 2, zombieOnly: true),
            new MutationSkillDef("crisis_dash",     "危机冲刺",   "血量越低移速越高：每损失 1% 生命，移速 +0.5%，LV20 提升至 +1%",
                SkillFaction.Zombie, SkillKind.Passive,
                MutationEffect.CrisisDash, 0.5f),
            new MutationSkillDef("slime_skull",     "粘液兽颅",   "按 4 使用兽颅：爆炸并炸飞范围内所有人类和僵尸（CD18）",
                SkillFaction.Zombie, SkillKind.Active,
                MutationEffect.SlimeZone, 1f, duration: 0.1f, cooldown: 18f),
            new MutationSkillDef("hound_call",      "僵尸猎犬",   "定期召唤 2 只猎犬撕咬最近的人类（最多存活 4 只），间隔随等级缩短",
                SkillFaction.Zombie, SkillKind.Passive,
                MutationEffect.HoundCall, 1f),

            // ---- 裁剪技能专项落地（爆头系统配套 + 孢子子系统） ----
            new MutationSkillDef("steel_helmet",    "钢铁头盔",   "受到爆头增伤减免 35%（随等级成长，爆头判定见 ZombieEnemy）",
                SkillFaction.Zombie, SkillKind.Passive,
                MutationEffect.HeadshotResist, 0.35f, maxStacks: 2),
        };

        /// <summary>
        /// 【2026-12-02 混合池】技能抽取不再按阵营隔离 —— 人类/僵尸技能全部混合进同一池子：
        /// 人类可抽到僵尸技能（如再生/铁壁），僵尸也可抽到人类技能（如高速填装/步枪大师）。
        /// 跨形态通用被动（生命补液/铠甲/特别奖励等）两侧都有消费点，直接生效；
        /// 形态专属技能学了暂时无消费点时，变身后（感染/复活）仍随技能表保留生效。
        /// 【2026-12-09】僵尸专属技能（zombieOnly，目前=坚持不懈）在人类侧抽取时过滤。
        /// </summary>
        static MutationSkillDef[] _mixedPool;
        static MutationSkillDef[] _humanPool;   // 【2026-12-09】人类侧缓存（过滤 zombieOnly）—— 避免每次调用分配
        public static MutationSkillDef[] PoolFor(SkillFaction f)
        {
            if (_mixedPool == null)
            {
                var list = new List<MutationSkillDef>(SharedSkills.Length + HumanSkills.Length + ZombieSkills.Length);
                list.AddRange(SharedSkills);
                list.AddRange(HumanSkills);
                list.AddRange(ZombieSkills);
                _mixedPool = list.ToArray();

                // 僵尸专属技能（坚持不懈）不进入人类抽取池 —— 混合池其余规则不变
                var human = new List<MutationSkillDef>(_mixedPool.Length);
                for (int i = 0; i < _mixedPool.Length; i++)
                    if (!_mixedPool[i].zombieOnly) human.Add(_mixedPool[i]);
                _humanPool = human.ToArray();
            }
            return f == SkillFaction.Human ? _humanPool : _mixedPool;
        }

        public static MutationSkillDef FindDef(string id)
        {
            foreach (var s in SharedSkills) if (s.id == id) return s;
            foreach (var s in HumanSkills) if (s.id == id) return s;
            foreach (var s in ZombieSkills) if (s.id == id) return s;
            return default;
        }

        // ================================================================
        // 兵种表（PRD v1.0 §3.2 四类；单模型资产 → 染色+缩放差异化）
        // ================================================================

        public static readonly ZombieClassDef[] ZombieClasses =
        {
            // hpMul 在三级血量基础上再乘：普通级 2400 / 进化级 4000 / 母体级 6000
            new ZombieClassDef(ZombieClassId.Normal, "感染者",
                1f, 1f, 1f, 1f, new Color(0.75f, 0.85f, 0.75f), 60),
            new ZombieClassDef(ZombieClassId.ShadowBarbie, "暗影芭比",
                0.6f, 1.3f, 0.8f, 0.78f, new Color(0.75f, 0.55f, 0.95f), 15,
                "Zombies/ShadowBarbie"),
            // 【2026-12-16】屠夫原生模型已比感染者宽约 38%，旧 1.3 倍会放大到近 2.5m 见方，
            // 与同屏其他僵尸严重失衡；改为 1.0，只保留宽肩体型，血量/伤害仍按重甲兵种口径。
            new ZombieClassDef(ZombieClassId.Butcher, "憎恶屠夫",
                2f, 0.9f, 1.6f, 1.0f, new Color(0.85f, 0.35f, 0.3f), 15,
                "Zombies/Butcher"),
            new ZombieClassDef(ZombieClassId.Witch, "巫蛊术尸",
                1.3f, 0.95f, 0.9f, 1f, new Color(0.6f, 0.95f, 0.45f), 10,
                "Zombies/Witch"),
        };

        private static int _classWeightSum;
        private static readonly List<int> _weights = new List<int>(4);

        /// <summary>按权重 Roll 一个兵种（感染链新僵尸用；母体不走这里）</summary>
        public static ZombieClassDef RollZombieClass()
        {
            if (_classWeightSum == 0)
            {
                foreach (var c in ZombieClasses) { _weights.Add(c.weight); _classWeightSum += c.weight; }
            }
            int roll = Random.Range(0, _classWeightSum);
            for (int i = 0; i < ZombieClasses.Length; i++)
            {
                roll -= ZombieClasses[i].weight;
                if (roll < 0) return ZombieClasses[i];
            }
            return ZombieClasses[0];
        }

        public static ZombieClassDef GetClass(ZombieClassId id)
        {
            foreach (var c in ZombieClasses) if (c.id == id) return c;
            return ZombieClasses[0];
        }
    }
}
