/**
 * BiochemicalMatchBase.cs
 * ------------------------------------------------------
 * 【2026-12-03 解耦重构】生化模式通用框架基类 —— 模式规则与对战框架分离
 *
 * 职责分层：
 *   BiochemicalMatchBase   —— 通用：阶段状态机/比分/战绩表/Feed/BOT注册/观战/
 *                             场景重建/胜负判定/僵尸管理（两套生化模式共用）
 *   BiochemicalZMatch      —— 生化Z规则：感染链/母体/进化/技能池/玩家成长
 *   BiochemicalTerminatorMatch —— 终结者规则：无技能池/终结者/幽灵猎手
 *
 * 子类定制点（protected virtual Hook）：
 *   CreateInitialZombiesRoutine() —— Warmup 结束的"感染爆发"协程
 *   ConvertMercToZombie()         —— BOT 死亡后的转化（感染/击杀播报）
 *   HandleBattleExtras()          —— Battle 每帧附加逻辑（刷箱/拾取等）
 *   OnRoundSettledForMode()       —— 回合结算采样（DDA 等）
 *   OnRoundReset()                —— RestartRound 内模式专属复位
 *   FindNearestSupplyCrate()      —— BOT 寻箱目标（无箱模式返回 null）
 *
 * 模式能力位（virtual 属性）：
 *   SupportsSkillProgression —— 是否启用技能成长（技能点/变异技能）
 *   HumanBaseHp              —— 人类基础血量（生化Z=100 / 终结者=1000）
 *   GhostHunterEnabled       —— 是否允许幽灵猎手变身
 *
 * 引用策略（2026-12-03 用户决策）：实体/UI 直接引用本基类（不引入接口）——
 * 单机项目无 mock/热更需求，Base 子类封闭集合，简单方案优先。
 */

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;          // NavMeshObstacle —— 补给箱 carve 绕行（2026-12-09）
using Dawn.Core;
using Dawn.Scene;
using Dawn.Settings;    // SettingsManager —— 回合数设置
using Dawn.Story;       // StoryFlags / OnPlayerTriggerEvent
// MapNavMeshBaker/BotProfile/SquadCoordinator 虽在 AI 目录但同属 Dawn.Gameplay.FPS 命名空间

namespace Dawn.Gameplay.FPS
{
    /// <summary>僵尸形态 —— 普通级 / 进化级 / 母体级（四兵种共用三级成长）+ 终结者（独立 Boss）</summary>
    public enum ZombieForm { Normal, Evolved, Mother, Terminator }

    public abstract class BiochemicalMatchBase : MonoBehaviour
    {
        // ================================================================
        // 阶段与结果
        // ================================================================
        protected enum Phase { Warmup, Battle, End }
        protected enum MatchResult { None, Win, Lose }

        protected Phase _phase = Phase.Warmup;
        protected MatchResult _result = MatchResult.None;

        // ================================================================
        // 回合制 —— 一局比赛 = N 个回合，回合结束整场景重建
        // ================================================================
        public int humanRoundWins { get; protected set; }        // 人类已赢回合数（HUD 比分板左）
        public int zombieRoundWins { get; protected set; }       // 僵尸已赢回合数（HUD 比分板右）
        public int totalRounds { get; protected set; } = 9;      // 总回合数
        public int currentRound { get; protected set; } = 1;     // 当前第几回合（1 起）

        /// <summary>比分注入（场景重建时构建器把跨场景暂存的比分写回新实例）</summary>
        public void RestoreSeriesState(int humanWins, int zombieWins, int round)
        {
            humanRoundWins = humanWins;
            zombieRoundWins = zombieWins;
            currentRound = round;
        }

        /// <summary>夺冠所需回合数 —— 先赢满 totalRounds 个回合者夺冠</summary>
        public int RoundsToWin => totalRounds;

        /// <summary>回合结束事件 —— FpsGameplayMode 订阅，协程延迟重建场景</summary>
        public event System.Action<int, bool> OnRoundEnded;   // (刚结束的回合, 玩家阵营是否胜利)

        /// <summary>比赛结束（某方夺冠）回调 —— 场景构建器注入：清比分暂存</summary>
        public static System.Action OnSeriesOver;

        // 场景注入的重建回调
        protected System.Func<System.Collections.IEnumerator> _sceneRebuilder;

        // ================================================================
        // 参数表（通用对战参数 —— 模式专属参数在子类）
        // ================================================================
        [Header("对战时序")]
        public float warmupDuration = 20f;          // 开局人类就位后的感染倒计时
        public float battleDuration = 180f;         // 佣兵要坚持的时长

        [Header("BOT配置")]
        public int aiCount = 16;                    // AI 佣兵数量
        public string botProfileId = "default";     // 难度档案 id —— BotProfile.Get 解析

        // ================================================================
        // 场景注入
        // ================================================================
        protected Vector3[] _mercSpawns;     // 佣兵出生点（AI 从这里出）
        protected Vector3[] _motherSpawns;   // 感染僵尸出生点（与佣兵出生点同组）
        protected Vector3[] _crateSpawns;    // Z 箱刷点（无箱模式为 null）
        protected FpsPlayerController _player;
        protected Bounds _mapBounds;
        protected float _groundY = float.NaN;

        // ================================================================
        // 阵营状态
        // ================================================================
        protected readonly List<MercAIController> _mercs = new List<MercAIController>();
        protected readonly List<ZombieEnemy> _zombies = new List<ZombieEnemy>();
        protected int _aliveMercCount;       // 存活佣兵数（玩家死=直接败不计入）
        protected bool _infectionStarted;    // 感染是否已爆发
        private int _roundStartHumanCount = -1;   // 士气基准 —— 感染爆发结束后的人类数（-1 = 尚未采样）

        // ================================================================
        // 小队协作中枢
        // ================================================================
        public SquadCoordinator Squad { get; protected set; }
        /// <summary>佣兵列表只读视图</summary>
        public IReadOnlyList<MercAIController> Mercs => _mercs;
        /// <summary>僵尸列表只读视图</summary>
        public IReadOnlyList<ZombieEnemy> Zombies => _zombies;

        // ================================================================
        // 战绩（Tab 战绩面板数据源）—— 整场比赛累计（2026-12-02 战绩跨回合延续）
        // ================================================================
        /// <summary>战绩行 —— 对外只读快照</summary>
        public struct ScoreRow
        {
            public string name;
            public int kills;
            public int deaths;
            public bool alive;
            public bool isPlayer;
            public bool infected;      // 已被感染变僵尸且仍在场上作战
            public bool dead;          // 真死亡（人类阵亡 / 感染体被近战处决不可复活）
        }

        /// <summary>BOT 内部战绩（死亡后从 _mercs 移除，但战绩行保留到比赛结束）</summary>
        protected class BotScore
        {
            public string botId;
            public int kills;
            public int deaths;
            public bool alive;
            public bool infected;
            public bool dead;
        }

        protected readonly List<BotScore> _botScores = new List<BotScore>();
        protected int _playerKills;
        protected int _playerDeaths;

        // 战绩表整局延续 —— 回合结束整场景重建，重建前快照、新实例 Setup 时回填
        protected static readonly Dictionary<string, Vector2Int> _carryBotScores =
            new Dictionary<string, Vector2Int>();
        protected static int _carryPlayerKills;
        protected static int _carryPlayerDeaths;

        protected void CaptureScoreboardCarry()
        {
            _carryPlayerKills = _playerKills;
            _carryPlayerDeaths = _playerDeaths;
            _carryBotScores.Clear();
            for (int i = 0; i < _botScores.Count; i++)
            {
                var b = _botScores[i];
                _carryBotScores[b.botId] = new Vector2Int(b.kills, b.deaths);
            }
        }

        protected static void ClearScoreboardCarry()
        {
            _carryBotScores.Clear();
            _carryPlayerKills = 0;
            _carryPlayerDeaths = 0;
        }

        // ================================================================
        // 右上角击杀/感染信息流（HUD 只读轮询，版本号脏检查）
        // ================================================================
        public enum FeedKind { Kill, Infect, Death, Info }

        public struct FeedEntry
        {
            public string text;
            public FeedKind kind;
            public float time;
            public bool skull;        // 真死亡（近战处决不可复活）—— HUD 前置骷髅图标
        }

        protected readonly List<FeedEntry> _feed = new List<FeedEntry>(8);
        /// <summary>信息流（按时间正序，最新在末尾）</summary>
        public IReadOnlyList<FeedEntry> Feed => _feed;
        /// <summary>信息流版本号 —— 每次压入自增，HUD 据此避免每帧重建字符串</summary>
        public int FeedVersion { get; private set; }

        protected void PushFeed(string text, FeedKind kind, bool skull = false)
        {
            _feed.Add(new FeedEntry { text = text, kind = kind, time = Time.time, skull = skull });
            while (_feed.Count > 6) _feed.RemoveAt(0);   // 只留最近 6 条
            FeedVersion++;
        }

        /// <summary>僵尸 → 来源 BOT 映射（感染链个体身份追溯）</summary>
        protected readonly Dictionary<ZombieEnemy, string> _zombieOriginBot =
            new Dictionary<ZombieEnemy, string>();

        // ================================================================
        // 【2026-12-05 卡顿优化】僵尸生成队列 —— 跨帧分摊
        // ================================================================
        // 感染转化原先在"佣兵死亡回调"里同步 CreateZombie（实例化高模 + 骨架 + 血条 + 组件），
        // 大规模感染（范围伤害/多僵尸同时开饭）会在同一帧实例化多只僵尸 → 明显尖峰。
        // 现在统一入队，Update 每帧最多落地 1 只，把生成成本摊到多帧。
        protected struct PendingZombieSpawn
        {
            public Vector3 pos;
            public ZombieForm form;
            public ZombieClassId classId;
            public float lightDmg;
            public float heavyDmg;
            public string originBot;
            public float roarRadius;
            // 【2026-12-09】重生出生保护时长（秒）—— 普通生成=0，复活生成=1s（无敌且不能出手）
            public float spawnInvuln;
            public UnityEngine.Object painMemorySource;
            public MutationSkillDef? painMemorySkill;
        }

        protected readonly List<PendingZombieSpawn> _pendingZombieSpawns =
            new List<PendingZombieSpawn>(16);

        /// <summary>排队生成一只僵尸（位置/身份在入队时快照，佣兵对象可立即销毁）</summary>
        protected void EnqueueZombieSpawn(Vector3 pos, ZombieForm form, ZombieClassId classId,
            float lightDmg = -1f, float heavyDmg = -1f, string originBot = null, float roarRadius = 35f,
            float spawnInvuln = 0f, UnityEngine.Object painMemorySource = null, MutationSkillDef? painMemorySkill = null)
        {
            if (_phase == Phase.End) return;
            _pendingZombieSpawns.Add(new PendingZombieSpawn
            {
                pos = pos,
                form = form,
                classId = classId,
                lightDmg = lightDmg,
                heavyDmg = heavyDmg,
                originBot = originBot,
                roarRadius = roarRadius,
                spawnInvuln = spawnInvuln,
                painMemorySource = painMemorySource,
                painMemorySkill = painMemorySkill
            });
        }

        /// <summary>每帧最多落地 1 只排队僵尸 —— 感染潮不再同帧叠加实例化开销</summary>
        private void ProcessPendingZombieSpawns()
        {
            if (_pendingZombieSpawns.Count == 0) return;
            if (_player == null)   // 场景重建期 —— 玩家与场景已销毁
            {
                _pendingZombieSpawns.Clear();
                return;
            }

            PendingZombieSpawn p = _pendingZombieSpawns[0];
            _pendingZombieSpawns.RemoveAt(0);

            ZombieEnemy z = CreateZombie(p.pos, p.form, p.classId, p.lightDmg, p.heavyDmg);
            if (z == null) return;
            z.PainMemorySource = p.painMemorySource;
            if (p.painMemorySkill.HasValue && z.Progression != null && z.Progression.SkillsEnabled)
                z.Progression.GrantSkill(p.painMemorySkill.Value);
            // 【2026-12-09】复活生成的僵尸：落地即进入 1 秒出生保护（模型可见、无敌、不能出手）
            if (p.spawnInvuln > 0f) z.BeginSpawnInvulnerability(p.spawnInvuln);
            _zombies.Add(z);
            if (!string.IsNullOrEmpty(p.originBot)) _zombieOriginBot[z] = p.originBot;
            if (p.roarRadius > 0f)
                EventBus.Publish(new ZombieRoarEvent { position = p.pos, radius = p.roarRadius });

            _infectionStarted = true;
            RecalcAliveMercs();
        }

        // ================================================================
        // 计时器
        // ================================================================
        protected float _phaseTimer;       // Warmup 倒计时 / Battle 倒计时
        protected float _crateTimer;

        // ================================================================
        // 模式能力位（子类覆写）
        // ================================================================
        /// <summary>是否启用技能成长（技能点/变异技能/升级弹卡）—— 终结者模式关闭</summary>
        public virtual bool SupportsSkillProgression => true;
        /// <summary>人类基础血量 —— 生化Z=100 / 终结者=1000（2026-12-03 用户设定）</summary>
        public virtual float HumanBaseHp => 100f;
        /// <summary>是否允许幽灵猎手变身 —— 终结者模式开启</summary>
        public virtual bool GhostHunterEnabled => false;

        /// <summary>DDA 动态难度（生化Z/终结者模式提供；无 DDA 的模式为 null）——
        /// ZombieEnemy/MercAI 出生属性与伤害乘区统一从基类读取</summary>
        public virtual BioZDDA Dda => null;

        /// <summary>
        /// 士气伤害倍率（人类阵营共享）—— 100% 起步（= 原伤害），
        /// 每少 1 名存活人类全体人类伤害 +10%，不设上限（2026-12-06 用户规则）。
        /// </summary>
        public float MoraleBonusMul => 1f + MoraleLostHumans * BioZConfig.MoralePerDeathBonus;

        /// <summary>本回合已损失的人类数（基准 = 感染爆发结束后剩余人类数，开局变异不计入）</summary>
        public int MoraleLostHumans =>
            _roundStartHumanCount < 0 ? 0 : Mathf.Max(0, _roundStartHumanCount - AliveHumanCount);

        /// <summary>英雄决战阶段（HUD 横幅数据源）—— 仅生化Z 触发，其余模式恒 false</summary>
        public virtual bool IsHeroPhase { get; protected set; }

        // ================================================================
        // 启动与注入
        // ================================================================

        /// <summary>Setup —— 场景生成器调用；注入完由生成器调 StartMatch</summary>
        public virtual void Setup(FpsPlayerController player, Vector3[] mercSpawns, Vector3[] crateSpawns,
            Bounds mapBounds, float groundY = float.NaN, System.Func<System.Collections.IEnumerator> sceneRebuilder = null)
        {
            _player = player;
            // 整局比赛战绩延续 —— 新场景实例回填上一回合结束时的累计击杀/死亡
            _playerKills = _carryPlayerKills;
            _playerDeaths = _carryPlayerDeaths;
            _mercSpawns = mercSpawns;
            _crateSpawns = crateSpawns;
            _mapBounds = mapBounds;
            _groundY = groundY;
            _sceneRebuilder = sceneRebuilder;
            // 感染僵尸出生点：和佣兵出生点同组（感染源从佣兵站位里挑一个变异）
            _motherSpawns = mercSpawns;
            // 回合数从设置读取（7/9/11/13/17，默认 9）
            totalRounds = SettingsManager.Current.general.dawnRoundCount;
        }

        /// <summary>应用房间界面选择的对局参数 —— 场景构建器在 Setup 之后、StartMatch 之前调用</summary>
        public virtual void ApplyRoomSettings(int roundsToWin, float warmup, float battle,
            int bots, int mothers, string profile)
        {
            if (roundsToWin > 0) totalRounds = roundsToWin;
            if (warmup > 0f) warmupDuration = warmup;
            if (battle > 0f) battleDuration = battle;
            aiCount = Mathf.Max(0, bots);
            if (!string.IsNullOrEmpty(profile)) botProfileId = profile;
            // 【2026-12-03 幽灵猎手阈值】按总人类数（BOT+玩家）1/4 向上取整，clamp 2..4
            _ghostHunterThreshold = Mathf.Clamp(Mathf.CeilToInt((aiCount + 1) / 4f), 2, 4);
            ApplyModeRoomSettings(mothers);
            Debug.Log($"[BioMatch] 房间配置已应用: 回合{totalRounds} 热身{warmupDuration:0}s 对局{battleDuration:0}s " +
                      $"BOT{aiCount} 难度{botProfileId}");
        }

        /// <summary>模式专属房间参数应用（生化Z=母体数量；终结者模式忽略母体数）</summary>
        protected virtual void ApplyModeRoomSettings(int mothers) { }

        /// <summary>地图 bounds（小地图相机定位 / FallGuard 兜底用）</summary>
        public Bounds MapBounds => _mapBounds;

        /// <summary>
        /// 对战开始 —— 生成人类 BOT → Warmup 倒计时 → 感染爆发 → Battle
        /// </summary>
        public virtual void StartMatch()
        {
            _phaseTimer = warmupDuration;
            _phase = Phase.Warmup;

            // 【2026-12-05 卡顿优化】战斗资源预热 —— 在构建期（加载遮罩仍覆盖时）
            // 把音效/曳光/枪口火花/弹痕池初始化完。否则感染爆发第一秒 BOT 首次开火
            // 才惰性建池（Shader.Find + new Material + 循环建对象 + 程序化贴图）= 掉帧。
            FpsSfx.Prewarm();
            BotTracerPool.Prewarm();
            MuzzleFxPool.Prewarm();
            BulletHolePool.Prewarm();

            // 【2026-11 卡顿优化】16 个 BOT 同帧实例化会明显卡顿 —— 协程每帧生成 3 个
            StartCoroutine(SpawnMercsRoutine());
        }

        // ================================================================
        // 主循环 —— 阶段推进
        // ================================================================

        protected virtual void Update()
        {
            if (_phase == Phase.End) return;
            if (_player == null) return;   // 场景重建期 —— 玩家对象已销毁

            // 暂停门禁 —— 暂停中不推进倒计时/不刷箱/不判胜负
            if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused) return;

            // 【2026-12-05 卡顿优化】感染潮排队生成 —— 每帧最多落地 1 只
            ProcessPendingZombieSpawns();

            // 【2026-12-06 用户规则】倒计时音效只在回合开头的感染倒计时（Warmup）启用；
            // 回合结束前的 Battle 倒计时不播放（避免玩家误以为又要开新回合）
            if (_phase == Phase.Warmup)
                FpsSfx.UpdateCountdown(_phaseTimer, true);

            switch (_phase)
            {
                case Phase.Warmup:
                    HandleWarmup();
                    break;
                case Phase.Battle:
                    HandleBattle();
                    break;
            }
        }

        protected virtual void HandleWarmup()
        {
            _phaseTimer -= Time.deltaTime;

            if (_phaseTimer <= 0f)
            {
                // Warmup 结束 —— 先把阶段切到 Battle（士气基准按感染前的人数采样），
                // 再启动感染爆发协程（协程会在首帧同步处理第一个变异者）。
                StartBattlePhase();
                StartCoroutine(CreateInitialZombiesRoutine());
            }
        }

        protected virtual void StartBattlePhase()
        {
            _phase = Phase.Battle;
            _phaseTimer = battleDuration;
            _crateTimer = 45f;   // 【2026-12-06】感染倒计时结束后每 45s 投放一次补给箱（每次 2 个）
            FpsSfx.StopCountdown();   // 感染倒计时结束 —— 立即收掉可能残留的尾音

            // 【2026-12-06 士气】基准人数 = 当前人类数 - 开局即将变异的母体数。
            // 这样感染爆发本身不算"少人"，士气从 100% 起步，只有真正的战斗损失才 +10%。
            _roundStartHumanCount = Mathf.Max(0,
                AliveHumanCount - Mathf.Min(InitialInfectionCount, AliveHumanCount));

            // fps_match_start —— 剧情 Trigger 节点此时刚好在等
            EventBus.Publish(new OnPlayerTriggerEvent { triggerId = "fps_match_start" });
        }

        protected virtual void HandleBattle()
        {
            // 1. Battle 倒计时
            _phaseTimer -= Time.deltaTime;

            // 1.5 【终结者模式】BOT 幽灵猎手自动变身检查（非启用模式立即跳过）
            UpdateGhostHunterBots();

            // 2. 模式专属附加逻辑（士气/Z箱 —— Hook）
            HandleBattleExtras();

            // 3. 胜负判定
            CheckWinCondition();
        }

        /// <summary>Battle 每帧模式附加逻辑（生化Z/终结者=Z箱；Base 空）—— 士气由 Base 统一计算</summary>
        protected virtual void HandleBattleExtras() { }

        // ================================================================
        // 感染爆发 Hook
        // ================================================================

        /// <summary>
        /// Warmup 结束 —— 感染爆发协程（Base 默认=生化Z 母体逻辑：
        /// 从 AI 佣兵里随机抽母体，销毁原 Merc 原地生成母体）
        /// </summary>
        protected virtual IEnumerator CreateInitialZombiesRoutine()
        {
            yield return RandomizeMothersDefault();
        }

        /// <summary>
        /// 【2026-12-06 用户需求】抽取开局感染候选 —— 玩家与全部佣兵同权。
        /// 返回按抽取顺序排列的候选列表（null 表示玩家本人）；
        /// 每个人类被选为母体的概率一致，总数仍为 count。
        /// </summary>
        protected List<MercAIController> PickInitialInfectionVictims(int count)
        {
            var pool = new List<MercAIController>(_mercs.Count + 1);
            pool.AddRange(_mercs);
            bool playerCandidate = _player != null && !_player.IsDead && !_player.IsZombieForm;
            if (playerCandidate) pool.Add(null);   // null = 玩家槽位

            int picks = Mathf.Clamp(count, 0, pool.Count);
            for (int i = 0; i < picks; i++)
            {
                int j = Random.Range(i, pool.Count);
                var tmp = pool[i];
                pool[i] = pool[j];
                pool[j] = tmp;
            }
            return pool.GetRange(0, picks);
        }

        /// <summary>默认感染爆发 —— 抽母体（玩家/佣兵同权）；玩家被抽中则直接变母体</summary>
        protected IEnumerator RandomizeMothersDefault()
        {
            var victims = PickInitialInfectionVictims(InitialInfectionCount);
            for (int i = 0; i < victims.Count; i++)
            {
                var victim = victims[i];
                if (victim == null)
                {
                    if (_player == null) continue;
                    var pClass = BioZConfig.RollZombieClass();
                    _player.InfectAsInitialMother(pClass.id);
                    EventBus.Publish(new ZombieRoarEvent { position = _player.transform.position, radius = 45f });
                    yield return null;
                    continue;
                }
                if (!_mercs.Contains(victim)) continue;

                Vector3 pos = victim.transform.position;
                string victimId = victim.BotId;
                victim.OnMercKilled = null;
                if (Squad != null) Squad.Unassign(victim);
                MarkInfected(victimId);
                // 感染爆发音效 —— 变异点就在原位
                FpsSfx.PlayInfection(pos);
                Destroy(victim.gameObject);
                _mercs.Remove(victim);

                // 跨帧生成：高模实例化耗时几十毫秒，多个同帧叠加 = 明显卡顿
                yield return null;

                // 原地变成母体 —— 【2026-12-06】母体是四兵种的究极形态，出生随机锁定一个家族
                var motherClass = BioZConfig.RollZombieClass();
                var mother = CreateZombie(pos, ZombieForm.Mother, motherClass.id);
                TrackZombieOrigin(mother, victimId);
                PushFeed($"{victimId} 变异为{motherClass.name}母体", FeedKind.Infect);

                EventBus.Publish(new ZombieRoarEvent { position = pos, radius = 45f });
                yield return null;
            }

            RecalcAliveMercs();
            _infectionStarted = _zombies.Count > 0;
        }

        /// <summary>本回合开局感染数量（生化Z=motherCount；终结者模式同）</summary>
        protected virtual int InitialInfectionCount => 2;

        /// <summary>
        /// 统一僵尸创建入口 —— 子类可覆写注入形态/伤害参数（终结者模式传轻重击）
        /// </summary>
        protected virtual ZombieEnemy CreateZombie(Vector3 pos, ZombieForm form,
            ZombieClassId classId = ZombieClassId.Normal, float lightDmg = -1f, float heavyDmg = -1f)
        {
            return ZombieEnemy.Create(transform.parent, pos, form, _player, this, classId, lightDmg, heavyDmg);
        }

        /// <summary>感染链个体身份登记（战绩"感染"标红 / 近战真杀改"阵亡"）</summary>
        protected void TrackZombieOrigin(ZombieEnemy z, string originBotId)
        {
            if (z == null || string.IsNullOrEmpty(originBotId)) return;
            _zombieOriginBot[z] = originBotId;
        }

        // ================================================================
        // BOT 生成
        // ================================================================

        /// <summary>
        /// 生成 AI 佣兵人类 BOT，注册死亡回调与战绩行。逐个容错 + 环形布点 + 跨帧分摊。
        /// </summary>
        protected virtual IEnumerator SpawnMercsRoutine()
        {
            // 运行时新建的碰撞体要 SyncTransforms 后才进物理场景
            Physics.SyncTransforms();

            var profile = BotProfile.Get(botProfileId);
            int spawned = 0;
            const int PerFrame = 3;
            for (int i = 0; i < aiCount; i++)
            {
                try
                {
                    // 环形布点：同点第 k 人按黄金角取位，半径随 k 递增
                    int slot = i % _mercSpawns.Length;
                    int ring = i / _mercSpawns.Length;
                    float angle = ring * 2.399f + slot * 0.7f;
                    float radius = 1.2f + ring * 0.9f;
                    Vector3 pos = _mercSpawns[slot]
                        + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius
                        + new Vector3(Random.Range(-0.3f, 0.3f), 0f, Random.Range(-0.3f, 0.3f));

                    // 出生点贴地兜底
                    if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out var groundHit, 40f))
                        pos = groundHit.point + Vector3.up * 0.1f;
                    pos = MapNavMeshBaker.WarpToNavMesh(pos);
                    if (!MapNavMeshBaker.TryValidateSpawnPoint(pos, _groundY, out Vector3 validSpawn))
                    {
                        Debug.LogWarning($"[BioMatch] BOT_{i + 1} 跳过生成：NavMesh 主岛未就绪或未找到合法出生点，候选坐标 {pos.ToString("F2")}");
                    }
                    else
                    {
                        var mercGo = new GameObject($"Merc_AI_{i + 1}");
                        mercGo.transform.SetParent(transform.parent);
                        mercGo.transform.position = validSpawn;
                        mercGo.tag = "Player";

                        var merc = mercGo.AddComponent<MercAIController>();
                        merc.Setup(this, profile);
                        merc.BotId = $"BOT_{i + 1}";
#if UNITY_EDITOR
                        #region debug-point goldsrc-bot-spawn
                        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-dawnBspId") >= 0)
                        {
                            var agent = mercGo.GetComponent<UnityEngine.AI.NavMeshAgent>();
                            var route = new UnityEngine.AI.NavMeshPath();
                            bool onMesh = agent != null && agent.enabled && agent.isOnNavMesh;
                            bool complete = onMesh && agent.CalculatePath(_mercSpawns[0], route) &&
                                route.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
                            Debug.Log($"[DawnBotEvidence] round={currentRound} bot={merc.BotId} valid={validSpawn:F3} agent={mercGo.transform.position:F3} onMesh={onMesh} complete={complete}");
                        }
                        #endregion
#endif
                        merc.OnMercKilled += OnMercKilled;
                        if (Squad != null) Squad.AssignRole(merc, i);

                        mercGo.AddComponent<FallGuard>().Init(_mapBounds, _groundY);

                        _mercs.Add(merc);
                        // 战绩行按 botId 复用：本局比赛已存在的行保留累计击杀/死亡
                        RegisterBotScore(merc.BotId);
                        spawned++;
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogError($"[BioMatch] BOT_{i + 1} 生成失败: {ex.Message}\n{ex.StackTrace}");
                }

                if ((i + 1) % PerFrame == 0) yield return null;
            }

            RecalcAliveMercs();   // +1 玩家自己（此刻玩家必然是人类）

            Debug.Log($"[BioMatch] 人类 BOT 生成完成 {spawned}/{aiCount}（profile={profile.id}）");
            if (spawned == 0)
                Debug.LogError("[BioMatch] ⚠️ 一个 BOT 都没生成成功 —— 请把上面的错误日志发出来");
        }

        /// <summary>注册/复用 BOT 战绩行（跨回合延续累计击杀/死亡，只复位本回合状态）</summary>
        protected void RegisterBotScore(string botId)
        {
            BotScore score = null;
            for (int s = 0; s < _botScores.Count; s++)
                if (_botScores[s].botId == botId) { score = _botScores[s]; break; }
            if (score == null)
            {
                score = new BotScore { botId = botId };
                if (_carryBotScores.TryGetValue(botId, out var carried))
                {
                    score.kills = carried.x;
                    score.deaths = carried.y;
                }
                _botScores.Add(score);
            }
            score.alive = true;
            score.infected = false;
            score.dead = false;
        }

        // ================================================================
        // BOT 死亡模板 —— 通用部分 + 模式转化 Hook
        // ================================================================

        /// <summary>
        /// BOT HP→0 回调（MercAIController.OnMercKilled 事件）：
        /// 通用清理 + 调 ConvertMercToZombie 让子类决定"变僵尸/死亡"。
        /// </summary>
        protected virtual void OnMercKilled(MercAIController merc, ZombieEnemy killer)
        {
            if (merc == null || !_mercs.Contains(merc)) return;
            if (_phase == Phase.End) return;

            Vector3 pos = merc.transform.position;
            string botId = merc.BotId;
            _mercs.Remove(merc);
            if (Squad != null) Squad.Unassign(merc);
            MarkInfected(botId);
            // 人类被感染音效（3D 世界音）
            FpsSfx.PlayInfection(pos);
            string killerName = killer != null ? ZombieDisplayName(killer) : "未知";
            PushFeed($"{killerName} 感染 {botId}", FeedKind.Infect);
            Destroy(merc.gameObject);

            ConvertMercToZombie(merc, botId, pos, killer, killerName);

            RecalcAliveMercs();

            // 战绩：该 BOT 死亡一次（移出 _mercs 后战绩行仍保留到比赛结束）
            for (int i = 0; i < _botScores.Count; i++)
            {
                if (_botScores[i].botId == botId) { _botScores[i].deaths++; _botScores[i].alive = false; break; }
            }
        }

        /// <summary>
        /// BOT 死亡后的模式转化 —— Base 默认无（纯死亡，播报已在模板里做）；
        /// 生化Z / 终结者 = 原地变僵尸 + 三级进化链。
        /// </summary>
        protected virtual void ConvertMercToZombie(MercAIController merc, string botId, Vector3 pos,
            ZombieEnemy killer, string killerName)
        {
        }

        /// <summary>被感染者的等级 —— 母体/终结者感染=进化级；普通/进化感染=普通级</summary>
        protected static ZombieForm InfectionTier(ZombieEnemy killer)
            => killer != null && (killer.IsMother || killer.Form == ZombieForm.Terminator)
                ? ZombieForm.Evolved : ZombieForm.Normal;

        /// <summary>
        /// 击杀者进化链（2026-12-06 三级形态）：
        ///   普通级感染 N 人 → 进化级；进化级再感染 N 人 → 母体级（母体/终结者封顶）。
        /// 换壳保留兵种家族与来源身份；lightDmg/heavyDmg 供终结者模式延续轻重击口径。
        /// </summary>
        protected void TryEvolveKiller(ZombieEnemy killer, int killsPerTier,
            float lightDmg = -1f, float heavyDmg = -1f)
        {
            if (killer == null || killer.IsPlayerProxy || !_zombies.Contains(killer)) return;
            if (killer.Form == ZombieForm.Mother || killer.Form == ZombieForm.Terminator) return;
            if (!killer.RegisterMercKill(killsPerTier)) return;

            ZombieForm next = killer.Form == ZombieForm.Normal
                ? ZombieForm.Evolved : ZombieForm.Mother;
            Vector3 pos = killer.transform.position;
            ZombieClassId family = killer.ClassId;
            _zombies.Remove(killer);
            _zombieOriginBot.TryGetValue(killer, out string originBot);
            _zombieOriginBot.Remove(killer);
            var painMemorySource = killer.PainMemorySource;
            var painMemorySkill = killer.Progression?.ExportPainMemorySkill();
            Destroy(killer.gameObject);

            EnqueueZombieSpawn(pos, next, family, lightDmg, heavyDmg,
                originBot: originBot, roarRadius: next == ZombieForm.Mother ? 40f : 20f,
                painMemorySource: painMemorySource, painMemorySkill: painMemorySkill);
        }

        /// <summary>重算存活人类数 —— 玩家感染/阵亡后不再 +1</summary>
        protected void RecalcAliveMercs()
        {
            bool playerHuman = _player != null && !_player.IsDead && !_player.IsZombieForm;
            _aliveMercCount = _mercs.Count + (playerHuman ? 1 : 0);
        }

        // ================================================================
        // 玩家阵营（胜负判定口径）
        // ================================================================

        /// <summary>玩家阵亡瞬间的阵营 —— 阵亡后胜负按"阵亡时是哪方"结算</summary>
        protected bool _playerSideZombieAtDeath;

        /// <summary>
        /// 玩家当前所属阵营（zombie=true）。
        /// 已阵亡 → 用阵亡瞬间锁存的阵营；存活 → 用实时形态。
        /// 注意：僵尸玩家倒地复活（IsRespawning）不算阵亡，仍按僵尸阵营。
        /// </summary>
        public bool PlayerIsZombieSide
        {
            get
            {
                if (_player == null) return false;
                bool reallyDead = _player.IsDead && !_player.IsRespawning;
                return reallyDead ? _playerSideZombieAtDeath : _player.IsZombieForm;
            }
        }

        // ================================================================
        // 胜负判定（两模式语义一致）
        // ================================================================

        protected virtual void CheckWinCondition()
        {
            // 【2026-12-04 用户需求】胜负只按"阵营战场结果"结算，再由玩家所在阵营决定
            // 玩家看到的是胜利还是失败（阵亡按阵亡时阵营，见 PlayerIsZombieSide）：
            //   人类方：佣兵全灭=败；僵尸全灭/时间到=胜
            //   僵尸方：佣兵全灭=胜；僵尸全灭/时间到=败
            bool humanFactionWon;

            if (_aliveMercCount <= 0)
            {
                humanFactionWon = false;   // 人类全灭 → 僵尸阵营胜
            }
            // 僵尸全灭 = 人类胜 —— 感染未爆发时不判（防 aiCount=0 开局即胜）。
            // 复活/生成队列非空时不算全灭 —— 防"打死的僵尸还在复活/生成路上"的空窗期误判
            else if (_infectionStarted && _zombies.Count == 0 && _pendingRespawns == 0
                     && _pendingZombieSpawns.Count == 0)
            {
                humanFactionWon = true;
            }
            // 时间到且还有存活佣兵 = 人类拖延成功
            else if (_phaseTimer <= 0f)
            {
                humanFactionWon = true;
            }
            else
            {
                return;
            }

            FinishMatch(humanFactionWon);
        }

        // ================================================================
        // 击杀与结算
        // ================================================================

        /// <summary>僵尸死亡回传（无击杀者）</summary>
        public void OnZombieKilled(ZombieEnemy zombie) => OnZombieKilled(zombie, killedByMelee: false);

        /// <summary>僵尸显示名 —— 感染链个体用来源 BotId，野生僵尸用类型名（击杀播报共用）</summary>
        public string ZombieDisplayName(ZombieEnemy z)
        {
            if (z == null) return "僵尸";
            if (z.IsPlayerProxy) return "你";
            if (_zombieOriginBot.TryGetValue(z, out string origin) && !string.IsNullOrEmpty(origin)) return origin;
            return z.DisplayName;
        }

        /// <summary>僵尸死亡 + 复活调度（枪械打死的僵尸 3s 后复活，近战刀杀=真死亡不复活）</summary>
        public void OnZombieKilled(ZombieEnemy zombie, bool killedByMelee)
            => OnZombieKilled(zombie, killedByMelee, null);

        /// <summary>僵尸死亡（带击杀者显示名）—— 右上角信息流播报</summary>
        public virtual void OnZombieKilled(ZombieEnemy zombie, bool killedByMelee, string killerName)
        {
            if (_zombies.Contains(zombie)) _zombies.Remove(zombie);

            string victim = ZombieDisplayName(zombie);
            string killer = string.IsNullOrEmpty(killerName) ? "未知" : killerName;
            PushFeed($"{killer} 击杀 {victim}", FeedKind.Kill, killedByMelee);

            _zombieOriginBot.TryGetValue(zombie, out string originBot);
            _zombieOriginBot.Remove(zombie);
            if (killedByMelee && originBot != null)
            {
                for (int i = 0; i < _botScores.Count; i++)
                    if (_botScores[i].botId == originBot) { _botScores[i].dead = true; break; }
            }

            // 复活调度 —— 近战击杀不复活；终结者不复活不补位
            if (!killedByMelee && zombie.CanRespawn && _phase != Phase.End
                && _motherSpawns != null && _motherSpawns.Length > 0)
            {
                _pendingRespawns++;
                StartCoroutine(RespawnZombieAfterDelay(zombie.transform.position, zombie.Form, originBot,
                    zombie.PainMemorySource, zombie.Progression?.ExportPainMemorySkill()));
            }

            EventBus.Publish(new OnPlayerTriggerEvent { triggerId = "zombie_killed" });
        }

        protected int _pendingRespawns;   // 等待复活的僵尸数 —— 胜负判定视为"仍存活"
        protected const float ZombieRespawnDelay = 3f;
        // 【2026-12-09 用户需求】重生落地后的无敌时间：模型出现但不能攻击/不能被打
        protected const float ZombieRespawnInvuln = 1f;

        private int _respawnRoundVersion;

        protected System.Collections.IEnumerator RespawnZombieAfterDelay(Vector3 deathPos, ZombieForm wasForm,
            string originBotId = null, UnityEngine.Object painMemorySource = null, MutationSkillDef? painMemorySkill = null)
        {
            int roundVersion = _respawnRoundVersion;
            yield return new WaitForSeconds(ZombieRespawnDelay);
            if (roundVersion != _respawnRoundVersion) yield break;
            _pendingRespawns--;

            if (_phase == Phase.End) yield break;

            // 复活到随机出生点，优先离尸体较远（>10m）的合法点
            Vector3 pos = deathPos;
            if (_motherSpawns != null && _motherSpawns.Length > 0)
            {
                int bestIdx = Random.Range(0, _motherSpawns.Length);
                float bestDist = -1f;
                for (int i = 0; i < _motherSpawns.Length; i++)
                {
                    float d = FlatDist(_motherSpawns[i], deathPos);
                    if (d > bestDist) { bestDist = d; bestIdx = i; }
                }
                int pick = bestDist >= 10f ? bestIdx : Random.Range(0, _motherSpawns.Length);
                pos = MapNavMeshBaker.WarpToNavMesh(_motherSpawns[pick]);
            }

            // 复活保留"新僵尸"语义 —— 重 Roll 兵种；走生成队列（多只同时复活不叠帧）
            // 【2026-12-06】等级形态随迁；轻重击口径按模式补齐（终结者模式覆写下列属性）
            EnqueueZombieSpawn(pos, wasForm, BioZConfig.RollZombieClass().id,
                RespawnLightDmg, RespawnHeavyDmg,
                originBot: originBotId, roarRadius: 0f,
                spawnInvuln: ZombieRespawnInvuln, painMemorySource: painMemorySource, painMemorySkill: painMemorySkill);
        }

        /// <summary>复活僵尸的轻重击口径 —— 生化Z 走单一伤害(-1)，终结者模式覆写为 1000/2000</summary>
        protected virtual float RespawnLightDmg => -1f;
        protected virtual float RespawnHeavyDmg => -1f;

        /// <summary>水平距离（忽略高度）</summary>
        protected static float FlatDist(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        /// <summary>玩家完成一次击杀（FireOnce 打死目标后回调）</summary>
        public void OnPlayerKill()
        {
            _playerKills++;
            EventBus.Publish(new GameModeEvent { key = "fps_kill", value = _playerKills });
        }

        /// <summary>BOT 完成一次击杀（MercAIController 打死僵尸后回调）</summary>
        public void OnBotKill(MercAIController bot)
        {
            for (int i = 0; i < _botScores.Count; i++)
            {
                if (_botScores[i].botId == bot.BotId) { _botScores[i].kills++; return; }
            }
        }

        /// <summary>Warmup 期间佣兵无敌 —— 人类 BOT 没就位就被打乱会搅坏感染链</summary>
        public bool MercDamageAllowed => _phase != Phase.Warmup;

        /// <summary>
        /// 【2026-12-09 用户需求】回合有效战斗窗口 —— Phase.End（时间到/胜负已定）后
        /// 任何伤害一律无效（人类打僵尸、僵尸感染人类都不结算），直到下一回合
        /// RestartRound 重新进入 Warmup/Battle。所有伤害入口统一读这个门禁。
        /// </summary>
        public bool DamageAllowed => _phase != Phase.End;

        /// <summary>战绩行快照（Tab 战绩面板数据源）—— 玩家行 + 全部 BOT 行（含已死亡）</summary>
        public IReadOnlyList<ScoreRow> GetScoreboard()
        {
            var rows = new List<ScoreRow>(_botScores.Count + 1);
            bool playerDead = _player != null && _player.IsDead;
            rows.Add(new ScoreRow
            {
                name = "玩家",
                kills = _playerKills,
                deaths = _playerDeaths,
                alive = _player != null && !_player.IsDead,
                isPlayer = true,
                dead = _player == null || playerDead,
                infected = _player != null && _player.IsZombieForm && !playerDead
            });
            for (int i = 0; i < _botScores.Count; i++)
            {
                var b = _botScores[i];
                rows.Add(new ScoreRow { name = b.botId, kills = b.kills, deaths = b.deaths,
                    alive = b.alive, isPlayer = false,
                    dead = b.dead, infected = b.infected && !b.dead });
            }
            return rows;
        }

        /// <summary>BOT 被感染标记（战绩行标红"感染"）</summary>
        protected void MarkInfected(string botId)
        {
            for (int i = 0; i < _botScores.Count; i++)
                if (_botScores[i].botId == botId) { _botScores[i].infected = true; return; }
        }

        /// <summary>玩家死亡回传 —— 记死亡、选同阵营观战目标，胜负继续推进</summary>
        public void OnPlayerDied(string killerName = null)
        {
            // 【2026-12-04】锁存阵亡瞬间的阵营 —— 之后形态/状态再变也不影响本回合胜负判定
            if (_player != null) _playerSideZombieAtDeath = _player.IsZombieForm;

            _playerDeaths++;
            string killer = string.IsNullOrEmpty(killerName) ? "未知" : killerName;
            PushFeed($"{killer} 击杀 玩家", FeedKind.Death, skull: true);
            if (_phase != Phase.End) PickSpectateTarget();
        }

        // ================================================================
        // 死亡观战
        // ================================================================

        /// <summary>是否处于观战态（玩家已死且本回合未结算）</summary>
        public bool IsSpectating => _player != null && _player.IsDead && !_player.IsRespawning && _phase != Phase.End;

        /// <summary>当前观战目标（死亡瞬间锁定，目标阵亡后自动换人）</summary>
        public Transform SpectateTarget { get; protected set; }

        /// <summary>观战目标显示名（HUD 观战提示用）</summary>
        public string SpectateTargetName
        {
            get
            {
                var t = SpectateTarget;
                if (t == null) return null;
                var m = t.GetComponent<MercAIController>();
                if (m != null) return m.BotId;
                var z = t.GetComponent<ZombieEnemy>();
                if (z != null) return z.DisplayName;
                return null;
            }
        }

        /// <summary>取当前观战目标；目标阵亡/销毁则从同阵营随机重选</summary>
        public Transform PickSpectateTarget()
        {
            var cur = SpectateTarget;
            if (cur != null && SpectateTargetAlive(cur)) return cur;
            SpectateTarget = null;

            bool zombieSide = _player != null && _player.IsZombieForm;
            if (zombieSide)
            {
                var pool = new List<ZombieEnemy>();
                foreach (var z in _zombies)
                    if (z != null && !z.IsDead && !z.IsPlayerProxy) pool.Add(z);
                if (pool.Count > 0) SpectateTarget = pool[Random.Range(0, pool.Count)].transform;
            }
            else
            {
                var pool = new List<MercAIController>();
                foreach (var m in _mercs)
                    if (m != null && !m.IsDead) pool.Add(m);
                if (pool.Count > 0) SpectateTarget = pool[Random.Range(0, pool.Count)].transform;
            }
            return SpectateTarget;
        }

        protected static bool SpectateTargetAlive(Transform t)
        {
            var m = t.GetComponent<MercAIController>();
            if (m != null) return !m.IsDead;
            var z = t.GetComponent<ZombieEnemy>();
            if (z != null) return !z.IsDead;
            return t.gameObject.activeInHierarchy;
        }

        // ================================================================
        // 玩家感染/僵尸替身
        // ================================================================

        /// <summary>玩家被感染转化成僵尸 —— 替身挂进 _zombies，伤害重定向回玩家</summary>
        public virtual void OnPlayerBecameZombie(ZombieEnemy proxy, string killerName = null)
        {
            if (proxy == null) return;
            if (!_zombies.Contains(proxy)) _zombies.Add(proxy);
            string killer = string.IsNullOrEmpty(killerName) ? "僵尸" : killerName;
            PushFeed($"{killer} 感染 玩家", FeedKind.Infect);
            RecalcAliveMercs();
        }

        /// <summary>玩家僵尸复活点 —— 全图感染僵尸出生点随机 + 网面吸附</summary>
        public Vector3 GetZombieRespawnPos(Vector3 fallback)
        {
            if (_motherSpawns != null && _motherSpawns.Length > 0)
                return MapNavMeshBaker.WarpToNavMesh(_motherSpawns[Random.Range(0, _motherSpawns.Length)]);
            return fallback;
        }

        /// <summary>玩家僵尸最终死亡 —— 替身随葬</summary>
        public void RemovePlayerProxy(ZombieEnemy proxy)
        {
            if (proxy == null) return;
            _zombies.Remove(proxy);
            Destroy(proxy.gameObject);
        }

        /// <summary>外部直接刷僵尸（保留接口给未来扩展）</summary>
        public void SpawnZombieAt(Vector3 pos, ZombieForm form)
        {
            var z = CreateZombie(pos, form);
            _zombies.Add(z);
        }

        /// <summary>【全技能池 v2.0 僵尸猎犬】把外部生成的僵尸补登记进存活列表（召唤物入列口）</summary>
        public void RegisterZombie(ZombieEnemy z)
        {
            if (z != null && !_zombies.Contains(z)) _zombies.Add(z);
        }

        // ================================================================
        // 回合结算与重建
        // ================================================================

        /// <summary>
        /// "回合结束"= 一方达成该回合胜利条件：
        /// 记比分 → 未夺冠则触发 OnRoundEnded（场景重建）；比分到 → 比赛真正结束
        /// 【2026-12-04】入参改为"人类阵营是否胜利" —— 玩家胜负由玩家所在阵营推导，
        /// 玩家已阵亡则用阵亡瞬间锁存的阵营（PlayerIsZombieSide）。
        /// </summary>
        protected virtual void FinishMatch(bool humanFactionWon)
        {
            if (_phase == Phase.End) return;
            _phase = Phase.End;
            _phaseTimer = 0f;
            FpsSfx.StopCountdown();   // 提前结束回合时，10 秒倒计时尾音立即收掉

            bool playerZombie = PlayerIsZombieSide;
            bool playerWon = playerZombie ? !humanFactionWon : humanFactionWon;
            _result = playerWon ? MatchResult.Win : MatchResult.Lose;

            if (humanFactionWon) humanRoundWins++; else zombieRoundWins++;

            // 回合结算采样 Hook（生化Z=DDA）
            OnRoundSettledForMode(humanFactionWon);

            EventBus.Publish(new OnPlayerTriggerEvent { triggerId = "fps_match_end" });

            bool seriesOver = humanRoundWins >= RoundsToWin || zombieRoundWins >= RoundsToWin;

            // 【2026-12-04 用户需求】回合结算 UI —— 绿色"游戏胜利"/红色"游戏失败"。
            // 覆盖层由 RoundResultOverlay 消费；回合重建期间保持显示，避免再露出加载过场。
            EventBus.Publish(new OnRoundResultEvent
            {
                playerWon = playerWon,
                humanWon = humanFactionWon,
                round = currentRound,
                seriesOver = seriesOver
            });

            if (seriesOver)
            {
                if (StoryFlags.Instance != null)
                    StoryFlags.Instance.SetFlag(playerWon ? "flag_dawn_win" : "flag_dawn_lose");

                BioZProgression.ClearPlayerCarry();
                ClearScoreboardCarry();

                OnSeriesOver?.Invoke();
                OnSeriesOver = null;
            }
            else
            {
                // 回合间继承 —— 快照玩家成长 + 战绩，重建场景前
                if (_player != null) _player.SyncZombieSkillsBack();
                BioZProgression.CapturePlayerCarry(_player != null ? _player.Progression : null);
                CaptureScoreboardCarry();

                int endedRound = currentRound;
                currentRound++;
                OnRoundEnded?.Invoke(endedRound, playerWon);
                if (_sceneRebuilder != null)
                    StartCoroutine(_sceneRebuilder());
                else
                    Debug.LogWarning("[BioMatch] 回合结束但场景重建回调未注入 —— 回合流程停滞");
            }
        }

        /// <summary>回合结算的模式专属采样（生化Z=DDA；终结者模式也接 DDA）</summary>
        protected virtual void OnRoundSettledForMode(bool humanWon) { }

        /// <summary>
        /// 回合重开 —— 场景重建完成后调用：清内部列表、复位状态、重新走 StartMatch 时序
        /// </summary>
        public virtual void RestartRound()
        {
            _respawnRoundVersion++;
            if (_player != null) _player.ClearRoundSkillState();
            foreach (var zombie in _zombies)
                if (zombie != null) zombie.PainMemorySource = null;
            _mercs.Clear();
            _zombies.Clear();
            // 战绩表整局比赛不清空 —— 只复位本回合存活状态
            for (int i = 0; i < _botScores.Count; i++)
            {
                _botScores[i].alive = false;
                _botScores[i].infected = false;
                _botScores[i].dead = false;
            }
            _pendingRespawns = 0;
            _pendingZombieSpawns.Clear();   // 回合重置 —— 丢弃上回合未落地的排队僵尸
            _aliveMercCount = 0;
            _infectionStarted = false;
            _roundStartHumanCount = -1;   // 士气基准 —— 下一回合 StartBattlePhase 重新采样
            _ghostHunterUsed = false;   // 幽灵猎手配额每回合重置
            _crateTimer = 45f;
            _result = MatchResult.None;
            _playerSideZombieAtDeath = false;   // 新回合玩家重新以人类开局（发布时同步重置）
            _phase = Phase.Warmup;
            _phaseTimer = warmupDuration;

            OnRoundReset();

            BioZCardUI.ForceClose();   // 卡牌未选就回合结束 —— 强制收场防 timeScale 卡死
            BioZSkillHub.ForceClose();
            BioZLoadoutPanel.ForceClose();

            StartMatch();
        }

        /// <summary>回合重置的模式专属复位（生化Z=清箱/英雄标志；士气基准由 StartBattlePhase 重采样）</summary>
        protected virtual void OnRoundReset() { }

        // ================================================================
        // 【2026-12-03 终结者模式】幽灵猎手 —— 人类剩 ≤阈值时可变身（8000血/强制近战）
        // ================================================================

        protected bool _ghostHunterUsed;      // 每回合一次配额（全队共享）
        protected int _ghostHunterThreshold;  // 人类剩几人可变身（ApplyRoomSettings 派生）
        private float _hunterCheckTimer;      // BOT 自动变身检查节流

        /// <summary>幽灵猎手变身阈值 —— 按总人类数 1/4 向上取整，clamp 2..4</summary>
        public int GhostHunterThreshold => _ghostHunterThreshold;

        /// <summary>该人类当前能否变幽灵猎手（玩家按 E / BOT 自动共用校验）</summary>
        public bool CanBecomeGhostHunter(bool isZombieForm, bool isDead)
        {
            if (!GhostHunterEnabled) return false;
            if (_ghostHunterUsed) return false;
            if (_phase != Phase.Battle) return false;
            if (isDead || isZombieForm) return false;
            return AliveHumanCount <= _ghostHunterThreshold;
        }

        /// <summary>
        /// 玩家按 E 变幽灵猎手入口 —— 校验通过消耗一次配额并执行变身。
        /// 返回 false = 条件不满足（模式不支持/配额用尽/人数未到/非人类）。
        /// </summary>
        public bool TryBecomeGhostHunter(FpsPlayerController player)
        {
            if (player == null) return false;
            if (!CanBecomeGhostHunter(player.IsZombieForm, player.IsDead)) return false;
            _ghostHunterUsed = true;
            player.BecomeGhostHunter();
            PushFeed("玩家 变身为 幽灵猎手", FeedKind.Info);
            EventBus.Publish(new ZombieRoarEvent { position = player.transform.position, radius = 30f });
            return true;
        }

        /// <summary>BOT 自动变身检查 —— Battle 阶段每 2s 扫一次（条件满足即变，无需玩家操作）</summary>
        private void UpdateGhostHunterBots()
        {
            if (!GhostHunterEnabled || _ghostHunterUsed || _phase != Phase.Battle) return;
            if (AliveHumanCount > _ghostHunterThreshold) return;

            _hunterCheckTimer -= Time.deltaTime;
            if (_hunterCheckTimer > 0f) return;
            _hunterCheckTimer = 2f;

            foreach (var m in _mercs)
            {
                if (m == null || m.IsDead || m.IsGhostHunter) continue;
                _ghostHunterUsed = true;
                m.BecomeGhostHunter();
                PushFeed($"{m.BotId} 变身为 幽灵猎手", FeedKind.Info);
                return;   // 每回合只变一个（配额共享）
            }
        }

        // ================================================================
        // 查询接口（AI / HUD / ZombieEnemy 调用）
        // ================================================================

        /// <summary>获取最近的存活僵尸（AI 佣兵追踪目标）</summary>
        public ZombieEnemy GetNearestAliveZombie(Vector3 from)
        {
            ZombieEnemy best = null;
            float bestDist = float.MaxValue;
            foreach (var z in _zombies)
            {
                if (z == null || z.IsDead) continue;
                float d = Vector3.Distance(from, z.transform.position);
                if (d < bestDist) { bestDist = d; best = z; }
            }
            return best;
        }

        /// <summary>获取最近的存活佣兵（玩家或 AI —— 僵尸追击目标）。
        /// respectSmoke=true 时跳过藏在烟幕里的佣兵</summary>
        public MercAIController GetNearestAliveMerc(Vector3 from, bool respectSmoke = true)
        {
            MercAIController best = null;
            float bestDist = float.MaxValue;
            foreach (var m in _mercs)
            {
                if (m == null || m.IsDead) continue;
                if (respectSmoke && BioZZone.IsConcealed(m.transform.position)) continue;
                float d = Vector3.Distance(from, m.transform.position);
                if (d < bestDist) { bestDist = d; best = m; }
            }
            return best;
        }

        /// <summary>最近的人类补给箱（BOT 寻箱目标；无箱模式返回 null）</summary>
        public virtual Vector3? FindNearestSupplyCrate(Vector3 from, float maxDist) => null;

        /// <summary>【2026-12-06】HUD 用 —— 收集场上全部补给箱位置（无箱模式返回空列表）</summary>
        public virtual void GetSupplyCratePositions(List<Vector3> results)
        {
            if (results != null) results.Clear();
        }

        // ================================================================
        // 【2026-12-05】补给箱 E 交互（Z 箱/终结者箱各自实现；无箱模式恒 false）
        // ================================================================

        /// <summary>玩家当前位置是否有可拾取的补给箱（HUD 提示"按 E 拾取"用）</summary>
        public virtual bool CanInteractCrate(FpsPlayerController player) => false;

        /// <summary>玩家按 E —— 拾取最近补给箱；成功返回 true（无箱/条件不满足返回 false）</summary>
        public virtual bool TryInteractCrate(FpsPlayerController player) => false;

        // ================================================================
        // 状态查询
        // ================================================================
        public string PhaseName => _phase.ToString();
        public int AliveMercs => _aliveMercCount;
        public int ZombiesAlive => _zombies.Count;
        public float BattleTimeLeft => Mathf.Max(0f, _phase == Phase.Battle ? _phaseTimer : 0f);
        public float PhaseTimeRemaining => _phase == Phase.End ? 0f : _phaseTimer;
        public bool InWarmup => _phase == Phase.Warmup;
        public bool IsEnded => _phase == Phase.End;

        /// <summary>存活人类数（玩家未感染未阵亡计 1 + 存活佣兵 BOT）</summary>
        public int AliveHumanCount
        {
            get
            {
                int n = (_player != null && !_player.IsDead && !_player.IsZombieForm) ? 1 : 0;
                foreach (var m in _mercs)
                    if (m != null && !m.IsDead) n++;
                return n;
            }
        }

        /// <summary>存活僵尸数（排除玩家感染后的替身代理）</summary>
        public int AliveZombieCount
        {
            get
            {
                int n = 0;
                foreach (var z in _zombies)
                    if (z != null && !z.IsDead && !z.IsPlayerProxy) n++;
                return n;
            }
        }

        /// <summary>当前回合等级上限（技能成长的回合放开口径）</summary>
        public int CurrentLevelCap => BioZConfig.LevelCapForRound(currentRound);

        // ================================================================
        // 静态工厂 —— 按房间模式创建对应 MatchController（消除构建器硬编码）
        // ================================================================

        /// <summary>模式名常量 —— FpsRoomConfig.Modes 与此对账</summary>
        public const string ModeBioZ = "生化Z（人类 vs 僵尸）";
        public const string ModeTerminator = "终结者模式";
        /// <summary>【2026-12-16】竞技模式 —— 非废墟工厂地图使用，无僵尸</summary>
        public const string ModeCompetitive = "竞技模式";

        public static BiochemicalMatchBase Create(string modeId, Transform parent)
        {
            BiochemicalMatchBase match;
            if (modeId == ModeTerminator)
            {
                var go = new GameObject("TerminatorMatchController");
                go.transform.SetParent(parent, false);
                match = go.AddComponent<BiochemicalTerminatorMatch>();
            }
            else if (modeId == ModeCompetitive)
            {
                var go = new GameObject("CompetitiveMatchController");
                go.transform.SetParent(parent, false);
                match = go.AddComponent<CompetitiveMatch>();
            }
            else
            {
                // 默认回退生化Z（未知模式名不炸流程）
                var go = new GameObject("BiochemicalMatchController");
                go.transform.SetParent(parent, false);
                match = go.AddComponent<BiochemicalZMatch>();
            }
            Debug.Log($"[BioMatch] 模式工厂创建: {modeId} → {match.GetType().Name}");
            return match;
        }
    }

    /// <summary>
    /// 【2026-12-05】生化补给箱工厂 —— 用地图木箱模型替换原来的纯色立方体：
    ///   · 模型按包围盒归一化到 ~1.05m、底面贴地（修复"箱子漂浮在空中"）
    ///   · 【2026-12-06 用户规则】外观不区分箱型（无彩色扎带）——
    ///     内容物在拾取瞬间才随机开奖（见 GrantRandomReward）
    ///   · 【2026-12-06】非碰撞物体：不加任何 Collider，玩家/BOT 可直接穿过
    /// Z 箱与终结者箱共用，避免两套重复实现。
    /// </summary>
    internal static class ZSupplyCrate
    {
        private const string CratePrefabPath = "DawnMap/Boxes/Wooden_box_v1/Wooden_box_v1_LD1";
        private const float TargetSpan = 1.05f;   // 归一化后的水平跨度（米）

        private static GameObject _prefab;
        private static bool _prefabTried;

        private static GameObject Prefab
        {
            get
            {
                if (!_prefabTried)
                {
                    _prefabTried = true;
                    _prefab = Resources.Load<GameObject>(CratePrefabPath);
                    if (_prefab == null)
                        Debug.LogWarning($"[ZSupplyCrate] 木箱模型缺失: Resources/{CratePrefabPath} —— 回退白盒立方体");
                }
                return _prefab;
            }
        }

        /// <summary>加载期预热模型，避免首箱生成时 Resources.Load 卡顿</summary>
        public static void Prewarm()
        {
            _ = Prefab;
        }

        /// <summary>
        /// 地面吸附 —— 保证箱子落在实地（不再按全局 groundY 悬浮）。
        /// 优先向下射线（保留刷点 XZ）；打空时再退到 NavMesh 最近点。
        /// </summary>
        public static Vector3 SnapToGround(Vector3 p)
        {
            int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
            RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * 3f, Vector3.down, 30f, mask,
                QueryTriggerInteraction.Ignore);

            float best = float.MaxValue;
            Vector3 ground = p;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                // 跳过角色（玩家/佣兵/僵尸）—— 避免箱子落在别人头上
                if (BotPerception.IsCharacterCollider(hits[i].collider)) continue;
                if (hits[i].distance < best) { best = hits[i].distance; ground = hits[i].point; found = true; }
            }
            if (found) return ground;

            return MapNavMeshBaker.IsReady ? MapNavMeshBaker.WarpToNavMesh(p) : p;
        }

        /// <summary>创建补给箱（worldPos = 箱子底面落点）—— 外观统一，无箱型标识</summary>
        public static GameObject Create(Transform parent, Vector3 worldPos)
        {
            var root = new GameObject("Z_Crate");
            root.transform.SetParent(parent, false);
            root.transform.position = worldPos;
            root.transform.rotation = Quaternion.identity;

            // 【2026-12-09 修"僵尸直接穿过补给箱"】补给箱是 NavMesh 烘焙之后才投放的，
            // 旧版又按规则不加任何 Collider → 网面上没有它，NavMeshAgent 会直接穿箱而过
            //（观感"穿模且不跳跃"）。这里补一个 carve 型 NavMeshObstacle：
            //   · 不参与物理碰撞 —— 玩家/BOT 仍可穿过箱子（保持 2026-12-06 规则）
            //   · 只挖 NavMesh —— 僵尸/佣兵寻路会自动绕开，不再穿模
            if (MapNavMeshBaker.IsReady)
            {
                var obstacle = root.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Box;
                obstacle.center = new Vector3(0f, 0.5f, 0f);
                obstacle.size = new Vector3(1.1f, 1.0f, 1.1f);
                obstacle.carving = true;
                obstacle.carveOnlyStationary = true;
            }

            GameObject model = null;
            if (Prefab != null)
            {
                model = UnityEngine.Object.Instantiate(Prefab, root.transform);
                model.name = "Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;
                // 模型自带碰撞体一律移除 —— 补给箱是非碰撞物体（可直接穿过）
                foreach (var c in model.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.Destroy(c);
                FitModelToGround(model);
            }
            else
            {
                model = WhiteboxFactory.CreateBox(root, "Model", PrimitiveType.Cube,
                    new Vector3(0f, 0.45f, 0f), new Vector3(0.9f, 0.9f, 0.9f),
                    new Color(0.42f, 0.28f, 0.15f));
                // 白盒回退同样必须无碰撞 —— CreatePrimitive 自带 BoxCollider，移除
                foreach (var c in model.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.Destroy(c);
            }

            // 【2026-12-06 用户规则】补给箱是非碰撞物体 —— 不加任何 Collider，
            // 玩家/BOT 可直接穿过；拾取走 E 键距离判定，不依赖物理命中。
            return root;
        }

        /// <summary>
        /// 拾取开奖 —— 外观统一，内容物在拾取瞬间按权重随机（2026-12-06 精简奖励池）：
        ///   40% 弹药补给（备弹与弹匣全部补满） / 25% 随机投掷物 ×2 / 30% 随机主武器 / 5% 技能点 +1
        /// allowSkillPoints=false（终结者模式无技能成长）时，5% 技能点折算为弹药补给。
        /// 返回奖励描述（用于击杀信息流播报）。
        /// </summary>
        public static string GrantRandomReward(FpsPlayerController player, bool allowSkillPoints)
        {
            if (player == null) return null;
            int roll = Random.Range(0, 100);

            if (roll < 40) { player.RefillAllAmmo(); return "弹药补给（全部补满）"; }
            if (roll < 65) { player.AddThrowableAmmo((ThrowableKind)Random.Range(0, 4), 2); return "投掷物 ×2"; }
            if (roll < 95) { player.SwapPrimary(FpsWeaponFactory.CreateRandomPrimary(player.PrimaryWeaponName)); return "随机主武器"; }

            if (allowSkillPoints)
            {
                // 【2026-12-13】僵尸形态加点必须进替身成长表，否则人类表已清零、HUD/学习都看不到
                player.ActiveProgression?.AddSkillPoints(1);
                return "技能点 +1";
            }
            player.RefillAllAmmo();   // 无技能成长模式：技能点折算弹药
            return "弹药补给（全部补满）";
        }

        // ================================================================
        // 归一化 / 测量
        // ================================================================

        private static void FitModelToGround(GameObject model)
        {
            Renderer[] rs = model.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return;

            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);

            float span = Mathf.Max(b.size.x, b.size.z);
            if (span > 0.0001f)
                model.transform.localScale *= TargetSpan / span;

            b = MeasureBounds(rs);
            Transform root = model.transform.parent;
            // 中心 XZ 对齐根节点、底面贴 root.y
            model.transform.position += new Vector3(
                root.position.x - b.center.x,
                root.position.y - b.min.y,
                root.position.z - b.center.z);
        }

        private static Bounds MeasureBounds(Renderer[] rs)
        {
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++)
                if (rs[i] != null) b.Encapsulate(rs[i].bounds);
            return b;
        }

    }
}
