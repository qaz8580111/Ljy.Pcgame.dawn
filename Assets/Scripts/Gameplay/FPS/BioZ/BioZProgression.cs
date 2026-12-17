/**
 * BioZProgression.cs
 * ------------------------------------------------------
 * 生化Z 成长组件 —— XP / 等级 / 战斗能量 / 变异技能持有（挂玩家/佣兵/僵尸）
 *
 * 数据流（PRD v1.0 §4.1 / v1.1 §4.1 + 2026-11 技能点改造）：
 *   人类 XP += 输出伤害×0.20         ← FireOnce / FireAt 命中时调 AddDamageXp
 *   僵尸 XP += 承伤×0.10 + 感染×150  ← TakeDamage / 感染转化时调（承伤取人类输出半额）
 *   升级      → 玩家：+1 技能点（上限 40；按 5 随机学新技能，O 面板查看。技能只有一级
 *                不再进化/叠层，效果随等级成长：Lv1 基础值 → Lv20 拉满 ×2）；
 *                Bot：权重随机直接学（不弹 UI）
 *   能量      → 输出×0.05 / 承伤×0.08；玩家满能量在卡牌界面按 X Reroll
 *
 * 宿主接线：Awake/Setup 里填 HostTransform + 三个钩子委托（Heal/GetMaxHp/MarkCombat），
 * 效果读回全部走本类的 GetXxx 聚合器（被动层数 + 主动激活态一次算清）。
 */

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    [DisallowMultipleComponent]
    public class BioZProgression : MonoBehaviour
    {
        // ================================================================
        // 宿主钩子（由 FpsPlayerController / MercAIController / ZombieEnemy 注入）
        // ================================================================
        public Transform HostTransform;
        public Action<float> HealHook;          // 回血（再生/术尸治疗走这里）
        public Func<float> GetMaxHpHook;        // 当前最大血（再生按百分比用）
        public Action OnMaxHpGrew;              // 生命补液学了 → 宿主重算上限并等量补差
        public Func<bool> InCombatHook;         // 主动技能自动释放条件（附近有意义目标）
        /// <summary>【2026-12-06】僵尸再生额外门禁 —— 移动中/受伤后 5s 内必须返回 false。
        /// 人类侧可为 null（沿用 InCombatHook 的脱战判定）。</summary>
        public Func<bool> RegenAllowedHook;

        public SkillFaction Faction = SkillFaction.Human;
        public bool IsPlayerControlled;          // true=玩家（弹卡牌 UI），false=Bot（权重随机）
        /// <summary>【2026-12-06】是否允许 Bot 自动释放主动技能。
        /// 玩家僵尸替身设为 false —— 主动技能（兽颅）由玩家按 4 手动释放。</summary>
        public bool AutoCastActiveSkills = true;

        // ================================================================
        // 成长状态
        // ================================================================
        public int Level { get; private set; } = 1;
        public float XpIntoLevel { get; private set; }
        public float XpToNext => BioZConfig.XpToNext(Level);
        public int LevelCap = BioZConfig.LevelCapBase;    // MatchController 按回合注入
        public float Energy { get; private set; }
        public float AiXpRateMul = 1f;                     // DDA 调节的 AI 成长速率

        /// <summary>
        /// 【2026-12-07】技能点/技能数上限 = 等级上限（30）；总获得 = 等级，不再使用旧的 40 上限。
        /// 技能只有一级不进化，效果随角色等级成长（见 SkillLevelScale）
        /// </summary>
        public static int MaxSkillPoints => BioZConfig.LevelCapMax;

        /// <summary>每升 1 级 +1 点（上限 = 等级上限 30）；玩家按 5 消费学新技能。Bot 不走这里（升级直接自动学）</summary>
        public int SkillPoints { get; private set; }
        /// <summary>【2026-12-07】总获得技能点 = 等级（Lv1 起每级 1 点）—— HUD 显示“可用/总计”用</summary>
        public int TotalEarnedSkillPoints => Level;
        /// <summary>【2026-12-07】当前池子里还剩多少个未持有技能（同名双版会去重）</summary>
        public int RemainingSkillCount
        {
            get
            {
                int n = 0;
                foreach (var s in BioZConfig.PoolFor(Faction))
                    if (CanDraw(s)) n++;
                return n;
            }
        }
        public bool AllSkillsLearned => RemainingSkillCount == 0;
        /// <summary>最近一次按 5 学技能失败的原因（HUD/日志用）</summary>
        public string LastSkillLearnFail { get; private set; } = "";

        /// <summary>注入技能点（玩家转僵尸时把未花的人类技能点转给僵尸成长）—— 上限 40</summary>
        public void AddSkillPoints(int n)
        {
            if (!SkillsEnabled) return;   // 【终结者模式】技能池关闭 —— 点数转移无效
            if (n > 0) SkillPoints = Mathf.Min(SkillPoints + n, MaxSkillPoints);
        }

        /// <summary>
        /// 【2026-12-02 修"等级7却学了12个技能"】技能点在形态切换时必须**转移**而非复制。
        /// 旧实现变僵尸时 `AddSkillPoints(_prog.SkillPoints)` 只给对方加、不扣自己 →
        /// 每次人类↔僵尸来回一次点数就翻倍（用户反馈"10 点学出 20 个技能"）。
        /// 本方法取走全部未花点数并清零，配合对方 AddSkillPoints 完成真正的转移。
        /// </summary>
        public int TakeAllSkillPoints()
        {
            int n = SkillPoints;
            SkillPoints = 0;
            return n;
        }

        /// <summary>
        /// 【2026-12-13 修"感染后可学点数清零"】形态切换时同步等级/经验。
        /// 只搬技能不搬等级会让代理 Level=1 却已经持有多个技能，
        /// 下次学技能按 Level-技能数 钳制时可用点直接变 0（总点数显示仍正常）。
        /// 取较大等级，避免形态来回切换时掉级。
        /// </summary>
        public void ImportLevelFrom(BioZProgression src)
        {
            if (src == null) return;
            int want = Mathf.Clamp(src.Level, 1, LevelCap);
            if (want >= Level)
            {
                Level = want;
                XpIntoLevel = src.XpIntoLevel;
            }
        }

        readonly List<MutationSkillInstance> _skills = new List<MutationSkillInstance>(8);
        readonly Dictionary<MutationEffect, float> _passive = new Dictionary<MutationEffect, float>(8);
        readonly Dictionary<MutationEffect, float> _active = new Dictionary<MutationEffect, float>(8);

        /// <summary>铁壁吸收盾余量（Triggered 池）</summary>
        float _absorbPool; // 以 LV1 基础值记账，消费时换算成当前等级的护盾量。
        /// <summary>【2026-12-06 平衡】技能熟练回血内置冷却 —— 防 Bot 高频自动放技能无限回血</summary>
        float _skillRestoreReadyAt;
        /// <summary>嘲讽生效截止（TauntUntil > now 时僵尸强制转火本宿主）</summary>
        public float TauntUntil { get; private set; }

        /// <summary>已学技能快照（HUD 图标行数据源）</summary>
        public IReadOnlyList<MutationSkillInstance> Skills => _skills;

        /// <summary>技能习得/合成事件（宿主做一次性扩仓等结算，如备弹补充）</summary>
        public event Action<MutationSkillDef> OnSkillGranted;

        /// <summary>主动技能激活事件（动作类技能：火焰球/治疗/鬼手/猎犬/粘液 —— 宿主执行实体行为）</summary>
        public event Action<MutationSkillDef> OnActiveActivated;

        /// <summary>
        /// 【2026-12-03 终结者模式】技能成长开关 —— false=无技能点/无变异技能：
        /// 加点/学技能/升级弹卡全部关闭，XP 停止累计（Level 冻结，HUD 不跳）。
        /// 组件本体保留 —— 30+ GetXxx 聚合器读空字典天然中性（减伤/加速等加成为 0），
        /// 不移除组件可避免宿主接线全链连锁改动。
        /// </summary>
        public bool SkillsEnabled = true;

        // ================================================================
        // XP / 升级
        // ================================================================

        /// <summary>输出伤害经验（人类阵营口径）</summary>
        public void AddDamageXp(float dmg) => AddXp(dmg * BioZConfig.XpHumanDamageRate);
        /// <summary>承伤经验（僵尸阵营口径）</summary>
        public void AddTakenXp(float dmg) => AddXp(dmg * BioZConfig.XpZombieTakenRate);
        /// <summary>感染成功经验</summary>
        public void AddInfectionXp() => AddXp(BioZConfig.XpInfectionBonus);

        public void AddXp(float raw)
        {
            if (raw <= 0f || _dead) return;
            if (!SkillsEnabled) return;   // 【终结者模式】无技能成长 —— XP 冻结，等级不涨
            float v = raw * (IsPlayerControlled ? 1f : Mathf.Max(0.5f, AiXpRateMul));
            v *= 1f + GetXpGainMul();   // 特别奖励：经验获取加成
            XpIntoLevel += v;
            AddEnergy(v * 0.1f);   // 经验同源微量充能（保持能量条"一直有事在涨"的节奏）

            while (Level < LevelCap && XpIntoLevel >= XpToNext)
            {
                // 【2026-11】每级从 0% 重新开始：升级后不再把溢出经验带入下一级
                XpIntoLevel = 0f;
                Level++;
                OnLevelUp();
            }
            if (Level >= LevelCap) XpIntoLevel = 0f;   // 满级：HUD 固定显示 100%
        }

        void OnLevelUp()
        {
            if (IsPlayerControlled)
            {
                // 【2026-12-02 改制】恢复技能点累计（上限 40）—— 玩家按 5 消费学新技能；
                // 技能本身只有一级不进化，强弱由等级曲线（SkillLevelScale）自动调节，
                // 防止前期抽到强势技能组合破坏平衡
                SkillPoints = Mathf.Min(SkillPoints + 1, MaxSkillPoints);
            }
            else
            {
                // AI：权重随机直接学（v1.1 §4.1 —— 不为 Bot 弹 UI）
                var pick = WeightedRandomPick(BuildDrawPool());
                if (pick.HasValue) GrantSkill(pick.Value);
            }
        }

        /// <summary>
        /// 【5 键】消耗 1 技能点 → 直接随机学一个"尚未获取"的技能（无三选一弹窗）。
        /// 池抽空或已达技能上限时不扣点；已持有的技能按 ID 或显示名排除。
        /// </summary>
        public bool TryAcquireRandomNewSkill()
        {
            LastSkillLearnFail = "";
            if (!SkillsEnabled) { LastSkillLearnFail = "技能成长已关闭"; return false; }   // 【终结者模式】技能池关闭
            if (_dead) { LastSkillLearnFail = "角色已死亡"; return false; }
            // 【2026-12-07】运行时也强制“可用 + 已学 = 等级”，避免旧档/跨形态残留导致点数学超
            int expectedAvailable = Mathf.Max(0, Level - _skills.Count);
            if (SkillPoints > expectedAvailable) SkillPoints = expectedAvailable;
            if (SkillPoints <= 0) { LastSkillLearnFail = "技能点不足"; return false; }
            if (_skills.Count >= MaxSkillPoints) { LastSkillLearnFail = "技能栏已满"; return false; }
            var pool = BuildDrawPool();
            if (pool.Count == 0) { LastSkillLearnFail = "所有技能已学会"; return false; }
            var pick = WeightedRandomPick(pool);
            if (!pick.HasValue) { LastSkillLearnFail = "没有可抽取的技能"; return false; }
            SkillPoints--;
            GrantSkill(pick.Value);
            return true;
        }

        /// <summary>按 id 或【显示名】判断技能是否已持有 —— 同名等价技能（跨阵营双版本）视为同一技能</summary>
        public bool IsSkillOwned(MutationSkillDef def)
        {
            if (FindInstance(def.id) != null) return true;
            foreach (var s in _skills)
                if (s.Def.name == def.name) return true;
            return false;
        }

        /// <summary>【2026-12-07】是否持有某个效果的技能（兽颅按键诊断/宿主判定用）</summary>
        public bool HasSkill(MutationEffect effect)
        {
            foreach (var s in _skills)
                if (s.Def.effect == effect) return true;
            return false;
        }

        // 【2026-12-02 改制】TryEvolveRandomSkill（P 键进化）已删除 ——
        // 技能只有一级，不再叠层；强度成长改由等级曲线 SkillLevelScale 承担

        // ================================================================
        // 【2026-12-02 技能表随迁】人类↔僵尸形态切换时整表携带：
        // 每个形态只激活有消费点的技能（人类技能在僵尸形态无消费点 = 自然休眠，
        // 反之亦然），所以随迁无需任何"休眠标记"——直接复制 def 列表即可
        // ================================================================

        /// <summary>导出当前技能表（def 列表快照，供形态切换随迁）</summary>
        public List<MutationSkillDef> ExportSkillDefs()
        {
            var list = new List<MutationSkillDef>(_skills.Count);
            foreach (var s in _skills) list.Add(s.Def);
            return list;
        }

        /// <summary>
        /// 导入一张技能表（形态切换随迁）。按 id 去重（已持有的不覆盖）；
        /// 被动/触发照 GrantSkill 口径累加（吸收盾按当前等级缩放发放）。
        /// 合成系统已删除，不再有"随迁触发配方"的问题
        /// </summary>
        public void ImportSkills(List<MutationSkillDef> defs)
        {
            if (defs == null || defs.Count == 0) return;
            int added = 0;
            foreach (var def in defs)
            {
                if (string.IsNullOrEmpty(def.id) || IsSkillOwned(def)) continue;
                var inst = new MutationSkillInstance(def);
                _skills.Add(inst);
                if (def.kind == SkillKind.Passive)
                {
                    Accumulate(_passive, def.effect, def.value);
                    if (def.effect == MutationEffect.MaxHpMul) OnMaxHpGrew?.Invoke();
                }
                else if (def.kind == SkillKind.Triggered)
                {
                    if (def.effect == MutationEffect.AbsorbShield)
                        _absorbPool += def.value;
                    else Accumulate(_passive, def.effect, def.value);
                }
                OnSkillGranted?.Invoke(def);
                added++;
            }
            if (added > 0)
                Debug.Log($"[BioZ] 形态切换随迁：导入 {added} 项技能（现持有 {_skills.Count} 项）");
        }

        // ================================================================
        // 跨回合 Carry（2026-11：技能/等级/技能点整局比赛有效，回合重建不清空）
        //   回合结束（系列赛未分胜负）→ MatchController 调 CapturePlayerCarry；
        //   新回合玩家 Initialize → RestorePlayerCarry；
        //   系列赛结束 / 退出模式 → ClearPlayerCarry（下次进《曙光》是全新成长）
        // ================================================================

        public class CarryData
        {
            public int level;
            public float xpIntoLevel;
            public int skillPoints;
            public readonly List<(string id, int stacks)> skills = new List<(string id, int stacks)>();
        }

        static CarryData _playerCarry;

        public static void ClearPlayerCarry() => _playerCarry = null;

        /// <summary>回合结束快照玩家成长（Bot/僵尸不快照 —— 它们随回合重建重头成长）</summary>
        public static void CapturePlayerCarry(BioZProgression prog)
        {
            if (prog == null) return;
            var c = new CarryData
            {
                level = prog.Level,
                xpIntoLevel = prog.XpIntoLevel,
                skillPoints = prog.SkillPoints,
            };
            foreach (var s in prog._skills) c.skills.Add((s.Def.id, s.Stacks));
            _playerCarry = c;
        }

        /// <summary>
        /// 新回合玩家恢复成长 —— 直接重建技能表（不走 GrantSkill，避免合成把
        /// 上回合已消耗的材料"复活"再合成一次）；被动表整体重算后，
        /// 一次性结算类（备弹扩仓）按层数重放事件。血量由调用方复位满值
        /// </summary>
        public void RestorePlayerCarry()
        {
            // 【2026-12-03 终结者模式】无技能成长 —— 不恢复技能/不补技能点（等级同步冻结）
            if (!SkillsEnabled)
            {
                _skills.Clear();
                RebuildPassive();
                return;
            }
            if (_playerCarry == null)
            {
                // 【2026-12-07】新局 Lv1 保底 1 点：总获得 = 等级（Lv1=1 点），之后每升 1 级 +1
                AddSkillPoints(1);
                return;
            }

            Level = Mathf.Min(_playerCarry.level, LevelCap);
            XpIntoLevel = _playerCarry.xpIntoLevel;
            SkillPoints = _playerCarry.skillPoints;
            // 【2026-12-07 用户需求】每进入新回合：自动 +1 级并 +1 技能点（两者一一对应）。
            // 第一回合仍从 Lv1 / 1 点起步；之后每个新回合都升 1 级，避免“只给点不升级”。
            if (Level < LevelCap)
            {
                Level++;
                XpIntoLevel = 0f;
                OnLevelUp();   // 玩家：+1 技能点；Bot 不会走 RestorePlayerCarry
                Debug.Log($"[BioZ] 回合成长：自动升级至 Lv{Level}，+1 技能点");
            }
            else
            {
                Debug.Log("[BioZ] 已达等级上限，新回合不再自动升级");
            }

            _skills.Clear();
            foreach (var (id, _) in _playerCarry.skills)
            {
                var def = BioZConfig.FindDef(id);
                if (string.IsNullOrEmpty(def.id)) continue;
                // 【2026-12-06】技能单级制：旧存档的层数一律归一为 1 层，
                // 效果成长完全交给等级曲线（避免旧档 2 层与新数值叠加超上限）
                _skills.Add(new MutationSkillInstance(def));
            }

            // 【2026-12-07】旧档校正：总获得技能点必须 = 等级 → 可用点 = 等级 - 已学技能数。
            // 旧机制“每回合额外 +1”会导致可用点偏多；形态切换转移也可能导致偏少，这里统一校正。
            // 若已学技能数本身已超过等级（旧机制造成），可用点归 0 并提示，无法无损回滚技能。
            int expectedAvailable = Mathf.Max(0, Level - _skills.Count);
            if (SkillPoints != expectedAvailable)
            {
                Debug.LogWarning($"[BioZ] 技能点与等级不一致：Lv{Level} 已学{_skills.Count} 可用{SkillPoints} → 校正为{expectedAvailable}");
                SkillPoints = expectedAvailable;
            }
            if (_skills.Count > Level)
                Debug.LogWarning($"[BioZ] 旧档已学技能数({_skills.Count}) > 等级({Level})，建议新开一局获得一致成长");

            RebuildPassive();

            Debug.Log($"[BioZ] ⟳ 跨回合成长继承：Lv{Level} 技能点×{SkillPoints} 技能{_skills.Count}项");
        }

        // ================================================================
        // 能量（PRD v1.0 §4.3）
        // ================================================================

        public void AddEnergyDealt(float dmg) => AddEnergy(dmg * BioZConfig.EnergyDealtRate);
        public void AddEnergyTaken(float dmg) => AddEnergy(dmg * BioZConfig.EnergyTakenRate);

        public void AddEnergy(float v)
        {
            if (v <= 0f) return;
            Energy = Mathf.Min(BioZConfig.EnergyMax, Energy + v);
        }

        public bool EnergyFull => Energy >= BioZConfig.EnergyMax - 0.01f;

        /// <summary>消耗满能量 —— 成功返回 true（玩家卡牌 Reroll / 僵尸 Bot 大招的门票）</summary>
        public bool ConsumeEnergy()
        {
            if (!EnergyFull) return false;
            Energy = 0f;
            return true;
        }

        // ================================================================
        // 技能抽取与授予
        // ================================================================

        bool CanDraw(MutationSkillDef def) => !IsSkillOwned(def)
            && (def.effect != MutationEffect.HuntingInstinct || IsPlayerControlled)
            && (def.effect != MutationEffect.WeaponSwitchReward || (IsPlayerControlled && Faction == SkillFaction.Human));

        public bool IsSkillEffectiveForHost(MutationSkillDef def)
        {
            if (!def.AppliesTo(Faction)) return false;
            if (IsPlayerControlled) return true;
            switch (def.effect)
            {
                case MutationEffect.HuntingInstinct:
                case MutationEffect.WeaponSwitchReward:
                    return false;
                case MutationEffect.MaxHpMul: // 佣兵不读取生命上限倍率
                case MutationEffect.MeleeKnockback:
                case MutationEffect.DoubleJump:
                case MutationEffect.Glide:
                case MutationEffect.JumpHeight:
                case MutationEffect.PistolDamageMul:
                case MutationEffect.MeleeDamageMul:
                case MutationEffect.RecoilReduce:
                case MutationEffect.ShotgunMasterMul:
                case MutationEffect.SmgMasterMul:
                case MutationEffect.SniperMasterMul:
                case MutationEffect.PocketShop:
                case MutationEffect.VaccineBomb:
                    return Faction != SkillFaction.Human;
                default:
                    return true;
            }
        }

        List<MutationSkillDef> BuildDrawPool()
        {
            var pool = new List<MutationSkillDef>();
            foreach (var s in BioZConfig.PoolFor(Faction))
                if (CanDraw(s)) pool.Add(s);
            return pool;
        }

        /// <summary>候选按当前宿主生效状态加权，不重复抽取已持有或已入选技能。</summary>
        public MutationSkillDef?[] DrawThree()
        {
            var pool = BuildDrawPool();
            var result = new MutationSkillDef?[Mathf.Min(3, pool.Count)];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = WeightedRandomPick(pool);
                if (!result[i].HasValue) break;   // 池抽空（理论上不会）—— 剩余槽位留空
                pool.Remove(result[i].Value);
            }
            return result;
        }

        // 整数票数 4:3 等价于权重 1:0.75，避免浮点抽样的边界问题。
        int DrawTickets(MutationSkillDef def) => IsSkillEffectiveForHost(def) ? 4 : 3;

        MutationSkillDef? WeightedRandomPick(List<MutationSkillDef> pool)
        {
            if (pool.Count == 0) return null;
            int sum = 0;
            foreach (var s in pool) sum += DrawTickets(s);
            int roll = UnityEngine.Random.Range(0, sum);
            foreach (var s in pool)
            {
                roll -= DrawTickets(s);
                if (roll < 0) return s;
            }
            return pool[pool.Count - 1];
        }

        /// <summary>学习技能 —— 被动累加 / 主动入列 / 触发进池。
        /// 【2026-12-02 改制】技能只有一级：重复获取已学技能 = 无效果（不再叠层进化）</summary>
        public void GrantSkill(MutationSkillDef def)
        {
            // 【2026-12-02 同名去重兜底】人类/僵尸池有同名同效果的等价技能（双 id），
            // 任一入口（学新/Bot 抽取/随迁）出现同名技能时一律视为已持有
            var inst = FindInstance(def.id);
            if (inst == null && IsSkillOwned(def))
            {
                return;
            }
            if (inst != null)
            {
                if (def.kind == SkillKind.Active)
                {
                    inst.CooldownRemaining = 0f;   // 重复拾取主动 = 立即转好一次（爽点）
                }
                // 被动/触发：已持有 → 不做任何事（单级技能，重复获取无意义）
                return;
            }

            inst = new MutationSkillInstance(def);
            _skills.Add(inst);
            if (def.kind == SkillKind.Passive)
            {
                Accumulate(_passive, def.effect, def.value);
                if (def.effect == MutationEffect.MaxHpMul) OnMaxHpGrew?.Invoke();
            }
            else if (def.kind == SkillKind.Triggered)
            {
                // 【2026-12-02】吸收盾为数值型 → 按当前等级缩放发放（Lv1 半额，Lv20 全额×2）
                if (def.effect == MutationEffect.AbsorbShield) _absorbPool += def.value;
                else Accumulate(_passive, def.effect, def.value);
            }
            Debug.Log($"[BioZ] {(IsPlayerControlled ? "玩家" : name)} 学会变异技能：{def.name}");
            OnSkillGranted?.Invoke(def);
        }

        /// <summary>被动/触发效果表整体重建（跨回合恢复 / 形态随迁后调用）</summary>
        void RebuildPassive()
        {
            _passive.Clear();
            _absorbPool = 0f;
            foreach (var s in _skills)
            {
                if (s.Def.effect == MutationEffect.AbsorbShield) _absorbPool += s.Def.value * s.Stacks;
                else if (s.Def.kind == SkillKind.Passive || s.Def.kind == SkillKind.Triggered)
                    Accumulate(_passive, s.Def.effect, s.Def.value * s.Stacks);
            }
        }

        static void Accumulate(Dictionary<MutationEffect, float> dict, MutationEffect key, float v)
        {
            dict.TryGetValue(key, out float cur);
            dict[key] = cur + v;
        }

        MutationSkillInstance FindInstance(string id)
        {
            foreach (var s in _skills) if (s.Def.id == id) return s;
            return null;
        }

        /// <summary>按 key 触发主动技能（玩家按键）—— 返回是否成功激活。
        /// 同效果可能既有被动（肾上腺素）又有主动（极速飞奔）实例 —— 逐个尝试直到激活成功</summary>
        public bool ActivateByEffect(MutationEffect effect)
        {
            foreach (var s in _skills)
                if (s.Def.effect == effect && DoActivate(s)) return true;
            return false;
        }

        /// <summary>
        /// 激活统一入口 —— TryActivate 成功后：
        ///   1. 嘲讽写转火窗口；2. 技能熟练回复生命/能量；3. 广播 OnActiveActivated（动作类宿主执行）
        /// </summary>
        bool DoActivate(MutationSkillInstance s)
        {
            if (!s.TryActivate()) return false;
            if (s.Def.effect == MutationEffect.Taunt) TauntUntil = Time.time + s.Def.duration;

            float restore = Bonus(MutationEffect.SkillUseRestore);
            if (restore > 0f)
            {
                // 充能每次生效；生命回复 5s 内最多一次（防 Bot 高频自动放技能无限回血）
                AddEnergy(20f);
                if (Time.time >= _skillRestoreReadyAt)
                {
                    _skillRestoreReadyAt = Time.time + 6f;   // 6s 内最多回一次
                    if (Faction == SkillFaction.Zombie) HealHook?.Invoke((GetMaxHpHook != null ? GetMaxHpHook() : 0f) * restore);
                    else HealHook?.Invoke(restore);
                }
            }
            OnActiveActivated?.Invoke(s.Def);
            return true;
        }

        /// <summary>玩家 Reroll（消耗满能量重抽三选一）—— 卡牌 UI 调用</summary>
        public MutationSkillDef?[] Reroll()
        {
            if (!ConsumeEnergy()) return null;
            return DrawThree();
        }

        // ================================================================
        // 效果聚合器（宿主每帧读取）
        // ================================================================

        /// <summary>技能数值和配套参数统一在角色 LV20 达到上限。</summary>
        public const int SkillMaxLevel = 20;
        public static bool EffectScalesWithLevel(MutationEffect e)
        {
            switch (e)
            {
                // —— 数值型：走成长曲线 ——
                case MutationEffect.MaxHpMul:
                case MutationEffect.ReloadSpeedMul:
                case MutationEffect.SpeedMul:
                case MutationEffect.ReserveAmmoMul:
                case MutationEffect.GunDamageMul:
                case MutationEffect.PistolDamageMul:
                case MutationEffect.MeleeDamageMul:
                case MutationEffect.ShotgunMasterMul:
                case MutationEffect.SmgMasterMul:
                case MutationEffect.SniperMasterMul:
                case MutationEffect.DamageTakenReduce:
                case MutationEffect.FrontDamageBonus:
                case MutationEffect.KnockbackResist:
                case MutationEffect.HeadshotResist:
                case MutationEffect.ArmorPierce:
                case MutationEffect.CooldownReduce:
                case MutationEffect.RecoilReduce:
                case MutationEffect.XpGainMul:
                case MutationEffect.AttackSpeedMul:
                case MutationEffect.Stealth:
                case MutationEffect.JumpBoost:
                case MutationEffect.AbsorbShield:
                case MutationEffect.BombShield:
                case MutationEffect.AuraDamage:
                case MutationEffect.RegenPerSec:
                case MutationEffect.SkillUseRestore:
                case MutationEffect.ShareDamage:
                case MutationEffect.ContactInfect:
                case MutationEffect.CrisisDash:
                case MutationEffect.JumpHeight:
                case MutationEffect.GlassCannon:
                case MutationEffect.InfectionRally:
                case MutationEffect.WeaponSwitchReward:
                case MutationEffect.PainMemory:
                case MutationEffect.AlloyClaws:
                case MutationEffect.MeleeKnockback:
                    return true;
                // 解锁型技能的成长参数由各自的消费点读取，不缩放开关本身。
                default:
                    return false;
            }
        }

        /// <summary>运行时和面板共用同一条 LV1 到 LV20 的线性成长曲线。</summary>
        static float SkillLevelScale(int level) => 1f + Mathf.Clamp01((level - 1f) / (SkillMaxLevel - 1));

        public float SkillLevelScale() => SkillLevelScale(Level);

        /// <summary>按效果类型判断显示为百分比还是绝对值</summary>
        public static bool IsPercentEffect(MutationEffect e)
        {
            switch (e)
            {
                case MutationEffect.AbsorbShield:
                case MutationEffect.BombShield:
                case MutationEffect.FoulAura:
                case MutationEffect.AuraDamage:
                case MutationEffect.HealPulse:
                    return false;   // 数值型（护盾量/伤害/回血）
                default:
                    return true;    // 倍率/减免/比例型
            }
        }

        /// <summary>技能面板展示实际成长参数；能力解锁和参数成长相互独立。</summary>
        public static string SkillValueText(MutationSkillDef def, int level)
        {
            float scale = SkillLevelScale(level);
            switch (def.effect)
            {
                case MutationEffect.GlassCannon:
                    float taken = def.value * BioZConfig.GlassCannonTakenRatio;
                    return $"枪伤 +{def.value * scale:0.#%} / +{def.value * 2f:0.#%}；承伤 +{taken * scale:0.#%} / +{taken * 2f:0.#%}";
                case MutationEffect.WeaponSwitchReward:
                    return $"首发枪伤 +{def.value * scale:0.#%} / +{def.value * 2f:0.#%}";
                case MutationEffect.PainMemory:
                    return $"记忆来源枪伤减免 {def.value * scale:0.#%} / {def.value * 2f:0.#%}";
                case MutationEffect.InfectionRally:
                    return $"回复最大生命 {def.value * scale:0.##%} / {def.value * 2f:0.##%}";
                case MutationEffect.RegenGrenade: return $"补给间隔 {15f / scale:0.0}s / 7.5s";
                case MutationEffect.DoubleJump: return $"额外跳起跳速度 ×{1f + 0.25f * (scale - 1f):0.00} / ×1.25";
                case MutationEffect.Glide: return $"滑翔下降 {Mathf.Lerp(1.6f, 0.8f, scale - 1f):0.00}m/s / 0.80m/s";
                case MutationEffect.PocketShop: return $"战斗换装冷却 {12f * (2f - scale):0.0}s / 0s";
                case MutationEffect.VaccineBomb: return $"疫苗雾时长 ×{scale:0.00} / ×2.00";
                case MutationEffect.BackstabCounter: return $"反击伤害 {25f * scale:0.0} / 50";
                case MutationEffect.SlimeZone: return $"击飞力度 ×{scale:0.00} / ×2.00";
                case MutationEffect.HoundCall: return $"召唤间隔 {Mathf.Lerp(30f, 15f, scale - 1f):0.0}s / 15s";
            }
            if (!EffectScalesWithLevel(def.effect)) return "能力已解锁";
            float cur = def.value * scale;
            float max = def.value * 2f;
            if (def.effect == MutationEffect.ReloadSpeedMul || def.effect == MutationEffect.ReserveAmmoMul)
            {
                cur = Mathf.Min(cur, 1f);
                max = Mathf.Min(max, 1f);
            }

            string c = IsPercentEffect(def.effect)
                ? $"+{Mathf.RoundToInt(cur * 100f)}%"
                : Mathf.RoundToInt(cur).ToString();
            string m = IsPercentEffect(def.effect)
                ? $"+{Mathf.RoundToInt(max * 100f)}%"
                : Mathf.RoundToInt(max).ToString();
            return $"当前 {c} / 最大 {m}";
        }

        public string SkillValueText(MutationSkillDef def) => SkillValueText(def, Level);

        /// <summary>被动+主动效果聚合 ——【2026-12-02】数值型效果乘等级成长系数，开关型不缩放</summary>
        float Bonus(MutationEffect e)
        {
            float v = 0f;
            if (_passive.TryGetValue(e, out float p)) v += p;
            if (_active.TryGetValue(e, out float a)) v += a;
            return EffectScalesWithLevel(e) ? v * SkillLevelScale() : v;
        }

        public float GetSpeedMul() => 1f + Bonus(MutationEffect.SpeedMul);
        /// <summary>换弹速度倍率 —— 封顶 100% 加成（Lv20 满值）；满值时 HasInstantReload=true</summary>
        public float GetReloadSpeedMul() => 1f + Mathf.Min(Bonus(MutationEffect.ReloadSpeedMul), 1f);
        public float GetMaxHpMul() => 1f + Bonus(MutationEffect.MaxHpMul);
        public float GetRegenPerSec() => Bonus(MutationEffect.RegenPerSec);
        public float GetMeleeKnockback() => Bonus(MutationEffect.MeleeKnockback);
        public bool HasDoubleJump => _passive.ContainsKey(MutationEffect.DoubleJump);
        /// <summary>【2026-12-09】滑翔能力（原伊卡洛斯滑翔部分独立成技能）</summary>
        public bool HasGlide => _passive.ContainsKey(MutationEffect.Glide);
        public bool HasRegenGrenade => _passive.ContainsKey(MutationEffect.RegenGrenade);

        /// <summary>再生手雷补给间隔；未持有或不是人类时返回 0。</summary>
        public float GetRegenGrenadeInterval() => Faction == SkillFaction.Human && HasRegenGrenade
            ? 15f / SkillLevelScale() : 0f;
        public float GetJumpBoost() => 1f + Bonus(MutationEffect.JumpBoost);

        /// <summary>【2026-11 袋鼠】跳跃高度倍率 —— 每层 +30% 起跳初速（可叠 2 层）</summary>
        public float GetJumpHeightMul() => 1f + Bonus(MutationEffect.JumpHeight);

        // ---- 技能文档 v2 新增聚合器 ----
        /// <summary>空中跳（二段跳）能力 —— 二段跳（原伊卡洛斯）/ 合成·踏空而行
        /// 【2026-11 改制】袋鼠改为"跳跃高度加成"（JumpHeight），不再附带空跳；
        /// 踏空而行 1 层=二段跳、2 层=三段跳</summary>
        public bool CanExtraJump => _passive.ContainsKey(MutationEffect.DoubleJump)
                                    || _passive.ContainsKey(MutationEffect.TripleJump);
        /// <summary>枪械伤害加成（步枪大师）</summary>
        public float GetGunDamageMul() => Bonus(MutationEffect.GunDamageMul);
        public float GetGlassCannonGunMultiplier() => SkillsEnabled && Faction == SkillFaction.Human
            ? 1f + Bonus(MutationEffect.GlassCannon) : 1f;
        internal float GetWeaponSwitchReward() => SkillsEnabled && IsPlayerControlled && Faction == SkillFaction.Human
            ? Bonus(MutationEffect.WeaponSwitchReward) : 0f;

        internal bool HasBlackHole => SkillsEnabled && Faction == SkillFaction.Zombie && Bonus(MutationEffect.BlackHole) > 0f;
        internal bool HasHuntingInstinct => SkillsEnabled && IsPlayerControlled && Bonus(MutationEffect.HuntingInstinct) > 0f;
        internal float ScratchReach(float baseReach) => baseReach * (1f + (SkillsEnabled && Faction == SkillFaction.Zombie
            ? Bonus(MutationEffect.AlloyClaws) : 0f));

        internal float GetPainMemoryMultiplier() => SkillsEnabled && Faction == SkillFaction.Zombie
            ? 1f - Bonus(MutationEffect.PainMemory) : 1f;

        internal MutationSkillDef? ExportPainMemorySkill()
        {
            if (!SkillsEnabled) return null;
            foreach (var skill in _skills)
                if (skill.Def.effect == MutationEffect.PainMemory) return skill.Def;
            return null;
        }

        public float GetGlassCannonTakenMultiplier() => 1f + (GetGlassCannonGunMultiplier() - 1f) * BioZConfig.GlassCannonTakenRatio;
        public float GetInfectionRallyHealRatio() => SkillsEnabled && Faction == SkillFaction.Zombie
            ? Bonus(MutationEffect.InfectionRally) : 0f;
        /// <summary>备弹上限加成 —— 封顶 100%（Lv20 满值）；满值时 HasInfiniteReserve=true</summary>
        public float GetReserveAmmoMul() => Mathf.Min(Bonus(MutationEffect.ReserveAmmoMul), 1f);

        /// <summary>高速填装达到 100% —— 换弹瞬间完成（仍需按 R/自动补弹，但没有换弹等待）</summary>
        public bool HasInstantReload => Bonus(MutationEffect.ReloadSpeedMul) >= 1f - 0.0001f;
        /// <summary>备弹补充满 100% —— 备弹无限（HUD 显示「无限」），仍保留正常换弹节奏</summary>
        public bool HasInfiniteReserve => Bonus(MutationEffect.ReserveAmmoMul) >= 1f - 0.0001f;
        /// <summary>近战连击阈值（合成·剑圣；0=未持有）</summary>
        public float GetMeleeComboEvery() => Bonus(MutationEffect.MeleeCombo);
        /// <summary>被动/触发效果是否存在（僵尸炸弹/背刺反击/接触感染等开关查询）</summary>
        public bool HasPassive(MutationEffect e) => _passive.ContainsKey(e);
        /// <summary>分摊比例（固定上限 20%，不再随等级翻倍 —— 防"分摊回血 > 伤害"）</summary>
        public float GetShareDamageRatio() => Mathf.Min(Bonus(MutationEffect.ShareDamage), 0.2f);
        /// <summary>主动效果是否处于激活窗口（致命打击等"下一次命中"类技能）</summary>
        public bool HasActive(MutationEffect e)
        {
            for (int i = 0; i < _skills.Count; i++)
            {
                var s = _skills[i];
                if (s.Def.effect == e && s.IsActiveNow) return true;
            }
            return false;
        }

        /// <summary>消费主动激活态（致命打击命中后作废）—— 成功消费返回 true</summary>
        public bool TryConsumeActive(MutationEffect e)
        {
            for (int i = 0; i < _skills.Count; i++)
            {
                var s = _skills[i];
                if (s.Def.effect == e && s.IsActiveNow)
                {
                    s.ActiveUntil = 0f;
                    return true;
                }
            }
            return false;
        }

        // ---- 全技能池文档 v2.0 新增聚合器 ----
        public float GetKnockbackResist() => Mathf.Clamp01(Bonus(MutationEffect.KnockbackResist));
        public float GetDamageTakenReduce() => Mathf.Clamp01(Bonus(MutationEffect.DamageTakenReduce));
        /// <summary>直击目标正面（水平夹角不超过 60°）才获得出伤加成。</summary>
        public float GetFrontAssaultMultiplier(Transform target, Vector3 attackerPosition)
        {
            float bonus = Bonus(MutationEffect.FrontDamageBonus);
            if (bonus <= 0f || Faction != SkillFaction.Human) return 1f;
            Vector3 towardAttacker = attackerPosition - target.position;
            towardAttacker.y = 0f;
            Vector3 facing = target.forward;
            facing.y = 0f;
            return Vector3.Dot(facing.normalized, towardAttacker.normalized) >= 0.5f ? 1f + bonus : 1f;
        }
        public float GetCooldownReduce() => Mathf.Clamp01(Bonus(MutationEffect.CooldownReduce));
        public float GetXpGainMul() => Bonus(MutationEffect.XpGainMul);
        public float GetPistolDamageMul() => Bonus(MutationEffect.PistolDamageMul);
        public float GetMeleeDamageMul() => Bonus(MutationEffect.MeleeDamageMul);
        public float GetArmorPierce() => Mathf.Clamp01(Bonus(MutationEffect.ArmorPierce));
        public float GetRecoilReduce() => Mathf.Clamp01(Bonus(MutationEffect.RecoilReduce));
        public float GetCrisisDashPerMissingPercent() => Bonus(MutationEffect.CrisisDash);
        /// <summary>仅保留独立职业机制的光环伤害。</summary>
        public float GetAuraDamage() => Bonus(MutationEffect.AuraDamage);
        public bool HasGlideLanding => _passive.ContainsKey(MutationEffect.GlideLandingBlast);
        public bool HasMeleeHeavy => _passive.ContainsKey(MutationEffect.MeleeHeavy);
        public float GetMeleeHeavyMul()
        {
            float v = Bonus(MutationEffect.MeleeHeavy);
            return v > 0f ? v : 1f;
        }
        public bool HasBombShield => _passive.ContainsKey(MutationEffect.BombShield);
        /// <summary>空中跳跃次数上限 —— 踏空而行 1 层=1 段（二段跳）、2 层=2 段（三段跳）；
        /// 二段跳（原伊卡洛斯）1 段</summary>
        public int GetMaxAirJumps()
        {
            for (int i = 0; i < _skills.Count; i++)
                if (_skills[i].Def.effect == MutationEffect.TripleJump)
                    return Mathf.Clamp(_skills[i].Stacks, 1, 2);
            return 1;
        }

        // ---- 裁剪技能专项落地（爆头头盔 / 武器大师） ----
        /// <summary>爆头增伤减免比例（钢铁头盔层数×0.35，僵尸侧受击时消费）</summary>
        public float GetHeadshotResist() => Mathf.Clamp01(Bonus(MutationEffect.HeadshotResist));
        /// <summary>霰弹枪伤害加成（霰弹大师 —— WeaponKind.Shotgun）</summary>
        public float GetShotgunMasterMul() => Bonus(MutationEffect.ShotgunMasterMul);
        /// <summary>冲锋枪伤害加成（冲锋枪大师 —— WeaponKind.Smg）</summary>
        public float GetSmgMasterMul() => Bonus(MutationEffect.SmgMasterMul);
        /// <summary>狙击枪伤害加成（狙击大师 —— WeaponKind.Sniper）</summary>
        public float GetSniperMasterMul() => Bonus(MutationEffect.SniperMasterMul);

        /// <summary>【2026-11 口袋商店】持有后战斗中随时可购买/更换主武器</summary>
        public bool HasPocketShop => _passive.ContainsKey(MutationEffect.PocketShop);

        /// <summary>外部注入吸收盾（合成·兽颅护盾在炸弹触发时调用）</summary>
        public void GrantAbsorb(float v) => _absorbPool += v / SkillLevelScale();

        /// <summary>攻击间隔倍率（嗜血狂暴 +50% 攻速 → 间隔 ×1/1.5）</summary>
        public float GetAttackIntervalMul()
        {
            float mul = Bonus(MutationEffect.AttackSpeedMul);
            return mul > 0f ? 1f / (1f + mul) : 1f;
        }

        /// <summary>隐身强度 0~1（>0 = 处于隐身，敌方 AI 命中率按此打折）</summary>
        public float GetStealthFactor() => Bonus(MutationEffect.Stealth);

        /// <summary>铁壁护盾 —— 受击前调用，返回被吸收后的剩余伤害（pierce01=破甲弹头比例）</summary>
        public float ConsumeAbsorb(float dmg, float pierce01 = 0f)
        {
            if (_absorbPool <= 0f) return dmg;
            float absorbable = dmg * (1f - Mathf.Clamp01(pierce01));   // 破甲部分无视护盾
            float scale = SkillLevelScale();
            float used = Mathf.Min(_absorbPool * scale, absorbable);
            _absorbPool -= used / scale;
            return dmg - used;
        }
        public float AbsorbPool => _absorbPool * SkillLevelScale();

        /// <summary>本宿主是否正在嘲讽吸引僵尸</summary>
        public bool TauntActive => Time.time < TauntUntil;

        // ================================================================
        // 帧推进
        // ================================================================

        bool _dead;
        float _botSkillTimer;
        float _regenTimer;

        void OnEnable() { _dead = false; }

        public void MarkDead() { _dead = true; }

        void Update()
        {
            if (_dead) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;   // 卡牌暂停（timeScale=0）：冷却/回血全部冻结

            // 主动技能冷却 + 激活态聚合（适应力/技能大师：冷却按缩减比例快进）
            _active.Clear();
            float cdScale = 1f + GetCooldownReduce();
            for (int i = 0; i < _skills.Count; i++)
            {
                var s = _skills[i];
                s.Tick(dt * cdScale);
                if (s.IsActiveNow) Accumulate(_active, s.Def.effect, s.BonusValue);
            }

            // 再生（僵尸口径：必须静止 + 脱战 5s；人类沿用脱战 5s）
            float regen = GetRegenPerSec();
            bool regenAllowed = RegenAllowedHook != null
                ? RegenAllowedHook()
                : (InCombatHook == null || !InCombatHook());
            if (regen > 0f && regenAllowed)
            {
                _regenTimer += dt;
                if (_regenTimer >= 1f)
                {
                    _regenTimer = 0f;
                    float maxHp = GetMaxHpHook != null ? GetMaxHpHook() : 0f;
                    if (maxHp > 0f) HealHook?.Invoke(maxHp * regen);
                }
            }
            else _regenTimer = 0f;

            // Bot 自动释放主动技能（v1.1：概率制）
            if (!IsPlayerControlled && AutoCastActiveSkills)
            {
                _botSkillTimer -= dt;
                if (_botSkillTimer <= 0f)
                {
                    _botSkillTimer = 0.5f;
                    BotSkillRoll();
                }
            }
        }

        void BotSkillRoll()
        {
            float chance = (Faction == SkillFaction.Zombie
                ? BioZConfig.AiZombieSkillChance : BioZConfig.AiHumanSkillChance) * 0.5f;   // 0.5s 检查一次 → 概率折半
            if (UnityEngine.Random.value > chance) return;
            if (InCombatHook != null && !InCombatHook()) return;
            foreach (var s in _skills)
            {
                if (s.IsReady && DoActivate(s)) break;
            }

            // 僵尸满能量大招（v1.0 §4.3）：全技能立即转好 + 短暂无敌式爆发（这里=三围爆发 3s）
            if (Faction == SkillFaction.Zombie && EnergyFull && AutoCastActiveSkills)
            {
                ConsumeEnergy();
                foreach (var s in _skills)
                    if (s.Def.kind == SkillKind.Active) { s.ActiveUntil = Time.time + 3f; s.CooldownRemaining = 6f; }
            }
        }
    }
}
