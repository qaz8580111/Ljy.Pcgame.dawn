/**
 * BiochemicalMatchController.cs（类名 BiochemicalZMatch）
 * ------------------------------------------------------
 * 【2026-12-03 解耦重构】生化Z 规则子类 —— 感染链/母体/进化/Z箱/士气/DDA。
 * 通用对战框架（阶段机/比分/战绩/Feed/BOT注册/观战/重建/胜负）已上移
 * BiochemicalMatchBase —— 本类只覆写模式 Hook。
 *
 * 生化Z 玩法循环（与重构前一致）：
 *   1. Warmup 倒计时（人类 BOT 就位）
 *   2. Warmup 结束 → 从 AI 佣兵随机抽 motherCount 个变异母体
 *   3. Battle：【2026-12-06 三级形态】母体感染 → 进化级；普通/进化感染 → 普通级；
 *      普通级感染 3 人 → 进化级，进化级再感染 3 人 → 母体级；
 *      Z 补给箱（人类箱 15s 未拾取转僵尸箱）；士气每 10s +5%
 *   4. 胜负：人类全灭=僵尸胜；僵尸全灭/时间到=人类胜（Base.CheckWinCondition）
 */

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Dawn.Core;
using Dawn.Scene;       // WhiteboxFactory —— Z 补给箱白模
using Dawn.Story;

namespace Dawn.Gameplay.FPS
{
    public class BiochemicalZMatch : BiochemicalMatchBase
    {
        // ================================================================
        // 生化Z 专属参数
        // ================================================================
        [Header("生化Z配置")]
        public int motherCount = 2;                 // Warmup 结束时随机感染成母体的佣兵数
        public int zombieEvolveKills = 3;           // 每个等级形态的感染数阈值：普通→进化 / 进化→母体 各 3 人

        [Header("Z箱")]
        public float crateInterval = 45f;   // 【2026-12-06】每 45s 投放一次（每次 2 个）
        public float cratePickupRadius = 1.5f;
        /// <summary>玩家 E 交互半径（略大于自动拾取半径 —— 站在箱前就能按 E）</summary>
        private const float CrateInteractRadius = 2.2f;
        public float crateBoostDuration = 10f;

        // ================================================================
        // 士气 / 英雄决战 / DDA（生化Z 规则）
        // ================================================================
        /// <summary>DDA 动态难度（override 基类虚属性 —— ZombieEnemy/MercAI 统一从 Base 读）</summary>
        public override BioZDDA Dda => _dda;
        private BioZDDA _dda;

        // 英雄决战阶段标志 —— 直接用 Base 的 virtual IsHeroPhase 属性（get; protected set;）
        private bool _heroAnnounced;

        /// <summary>开局感染数量 = 母体数（Base Hook）</summary>
        protected override int InitialInfectionCount => motherCount;

        protected override void ApplyModeRoomSettings(int mothers)
        {
            if (mothers >= 0) motherCount = Mathf.Clamp(mothers, 0, Mathf.Max(0, aiCount));
        }

        // ================================================================
        // 生命周期 —— DDA/小队中枢
        // ================================================================

        public override void StartMatch()
        {
            // 动态难度控制器（整场系列赛持续存在）
            if (_dda == null) _dda = new BioZDDA();

            // 小队协作中枢 —— 集火指令/角色分配/残局集结
            if (Squad == null)
            {
                Squad = gameObject.AddComponent<SquadCoordinator>();
                Squad.Init(this);
            }

            base.StartMatch();
        }

        // ================================================================
        // Hook：感染爆发（= 原 RandomizeMotherRoutine）
        // ================================================================

        protected override IEnumerator CreateInitialZombiesRoutine()
        {
            // 【2026-12-06 用户需求】玩家与佣兵同权抽取母体 —— 玩家也可能被感染成母体
            var victims = PickInitialInfectionVictims(motherCount);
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
                // 销毁佣兵（事件置空防止死亡回调重复处理）
                victim.OnMercKilled = null;
                if (Squad != null) Squad.Unassign(victim);
                MarkInfected(victimId);   // 战绩行标"感染"
                FpsSfx.PlayInfection(pos);   // 感染爆发音效
                Destroy(victim.gameObject);
                _mercs.Remove(victim);

                // 跨帧生成：高模母体实例化耗时几十毫秒，多个同帧叠加 = 明显卡顿
                yield return null;

                // 原地变成母体 —— 【2026-12-06】母体是四兵种的究极形态，出生随机锁定一个家族
                var motherClass = BioZConfig.RollZombieClass();
                var mother = CreateZombie(pos, ZombieForm.Mother, motherClass.id);
                _zombies.Add(mother);
                _zombieOriginBot[mother] = victimId;   // 母体同样追溯来源（真杀→阵亡）
                PushFeed($"{victimId} 变异为{motherClass.name}母体", FeedKind.Infect);

                // 每只母体各自嘶吼 —— 爆发点就是母体出生位
                EventBus.Publish(new ZombieRoarEvent { position = pos, radius = 45f });
                yield return null;
            }

            RecalcAliveMercs();   // 感染后重算存活人类（玩家已感染则不计入）
            _infectionStarted = _zombies.Count > 0;
        }

        // ================================================================
        // Hook：BOT 死亡 → 感染链 + 进化链（原 OnMercKilled 转化段）
        // ================================================================

        internal void ApplyInfectionRally(ZombieEnemy source)
        {
            if (_phase != Phase.Battle || source == null || source.IsDead || source.IsHound) return;
            bool playerSource = source.IsPlayerProxy && _player != null && _player.ZombieProxy == source;
            if (!playerSource && !_zombies.Contains(source)) return;
            float ratio = source.Progression != null ? source.Progression.GetInfectionRallyHealRatio() : 0f;
            if (ratio <= 0f) return;

            // 判定使用参与者本体的世界坐标，玩家替身不再重复结算。
            Vector3 origin = playerSource ? _player.transform.position : source.transform.position;
            float radiusSquared = BioZConfig.InfectionRallyRadius * BioZConfig.InfectionRallyRadius;
            foreach (var ally in _zombies)
            {
                if (ally == null || ally == source || ally.IsDead || ally.IsHound || ally.IsPlayerProxy) continue;
                if ((ally.transform.position - origin).sqrMagnitude <= radiusSquared)
                    ally.HealFromAlly(ally.MaxHpValue * ratio);
            }
            if (!playerSource && _player != null && (_player.transform.position - origin).sqrMagnitude <= radiusSquared)
                _player.HealZombieFromInfection(ratio);
        }

        protected override void ConvertMercToZombie(MercAIController merc, string botId, Vector3 pos,
            ZombieEnemy killer, string killerName)
        {
            ApplyInfectionRally(merc.LethalDamageSource);
            // 原地变僵尸 —— 【2026-12-06 三级形态】新僵尸等级由击杀者决定：
            //   母体感染 → 进化级；普通/进化感染 → 普通级。家族按权重 Roll。
            // 【2026-12-05 卡顿优化】只入生成队列：多只佣兵同帧被感染时不再同帧实例化。
            // 身份追溯 / 嘶吼由队列落地时统一处理（见 BiochemicalMatchBase.ProcessPendingZombieSpawns）。
            EnqueueZombieSpawn(pos, InfectionTier(killer), BioZConfig.RollZombieClass().id,
                originBot: botId, roarRadius: 35f);

            // 感染经验：击杀者 +500 XP（v1.0 §4.1 僵尸口径）
            if (killer != null && killer.Progression != null) killer.Progression.AddInfectionXp();

            // 进化链判定 —— 普通级 3 人 → 进化级；进化级再 3 人 → 母体级。
            // （母体/终结者封顶；玩家射线击杀 killer=null 不计；
            //   玩家僵尸替身不计 —— 进化会销毁替身，玩家的爪击归属链接就断了）
            TryEvolveKiller(killer, zombieEvolveKills);
        }

        // ================================================================
        // Hook：Battle 附加逻辑 —— 士气 + Z 箱（原 HandleBattle 1.5/2 段）
        // ================================================================

        private Component _huntingTarget;
        private float _huntingUntil, _huntingReadyAt;
        private bool _huntingSourceZombie;

        internal void MarkHuntingHit(FpsPlayerController player, Component target)
        {
            if (_phase != Phase.Battle || player == null || player != _player || player.IsDead
                || player.ActiveProgression?.HasHuntingInstinct != true || Time.time < _huntingReadyAt) return;
            if (player.IsZombieForm ? !(target is MercAIController merc) || merc.IsDead
                : !(target is ZombieEnemy zombie) || zombie.IsDead || zombie.IsPlayerProxy) return;
            _huntingTarget = target;
            _huntingSourceZombie = player.IsZombieForm;
            _huntingUntil = Time.time + 3f;
            _huntingReadyAt = Time.time + 6f;
        }

        internal bool TryGetHuntingMark(Camera camera, out Vector3 anchor)
        {
            anchor = default;
            if (_phase != Phase.Battle || _player == null || _player.IsDead || camera == null
                || _player.IsZombieForm != _huntingSourceZombie || Time.time >= _huntingUntil || _huntingTarget == null)
                return false;
            if (_huntingTarget is ZombieEnemy z && z.IsDead || _huntingTarget is MercAIController m && m.IsDead)
                return false;
            Vector3 feet = _huntingTarget.transform.position;
            anchor = feet + Vector3.up * 1.15f;
            return !BioZZone.CrossesSmoke(camera.transform.position, anchor)
                && !BotPerception.WorldLineBlocked(camera.transform.position, anchor);
        }

        internal void InvalidateHuntingTarget() => _huntingTarget = null;

        private void ClearHuntingMark()
        {
            InvalidateHuntingTarget();
            _huntingUntil = _huntingReadyAt = 0f;
        }

        private const float BlackHoleRadius = 4f;
        private const float BlackHoleWarning = 1f;
        private const float BlackHoleDuration = 1f;
        private sealed class BlackHoleField
        {
            public Vector3 Center;
            public float StartsAt, NextPull;
            public LineRenderer Ring;
        }
        private readonly List<BlackHoleField> _blackHoles = new List<BlackHoleField>();
        private Material _blackHoleMaterial;

        internal void SpawnBlackHole(Vector3 deathPoint, BioZProgression progression)
        {
            if (_phase != Phase.Battle || progression == null || !progression.HasBlackHole) return;
            if (_blackHoleMaterial == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) return; // 没有预警渲染就不施加拉力
                _blackHoleMaterial = new Material(shader);
            }
            var go = new GameObject("BioZ Black Hole Warning");
            go.transform.SetParent(transform);
            go.transform.position = deathPoint + Vector3.up * 0.1f;
            var ring = go.AddComponent<LineRenderer>();
            ring.sharedMaterial = _blackHoleMaterial;
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.positionCount = 48;
            ring.widthMultiplier = 0.12f;
            ring.startColor = ring.endColor = new Color(1f, 0.65f, 0.1f);
            for (int i = 0; i < ring.positionCount; i++)
            {
                float angle = i * (2f * Mathf.PI / ring.positionCount);
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * BlackHoleRadius);
            }
            float startsAt = Time.time + BlackHoleWarning;
            _blackHoles.Add(new BlackHoleField { Center = deathPoint, Ring = ring, StartsAt = startsAt, NextPull = startsAt });
        }

        // 鬼手 NPC 在 Update 发起；黑洞在 LateUpdate 才尝试，不能抢占当帧鬼手。
        private void LateUpdate()
        {
            if (_phase != Phase.Battle) return;
            float now = Time.time;
            for (int i = _blackHoles.Count - 1; i >= 0; i--)
            {
                var hole = _blackHoles[i];
                if (now >= hole.StartsAt + BlackHoleDuration)
                {
                    Destroy(hole.Ring.gameObject);
                    _blackHoles.RemoveAt(i);
                    continue;
                }
                if (now < hole.NextPull) continue;
                hole.NextPull = now + 0.25f;
                hole.Ring.startColor = hole.Ring.endColor = new Color(0.85f, 0.25f, 1f);
                if (_player != null && !_player.IsDead && !_player.IsZombieForm
                    && InBlackHoleReach(_player.transform.position, hole.Center, out float distance))
                    _player.PullTowardsInstant(hole.Center, Mathf.Max(0.9f, distance - 0.45f), blackHole: true);
                foreach (var merc in _mercs)
                    if (merc != null && !merc.IsDead && InBlackHoleReach(merc.transform.position, hole.Center, out float mercDistance))
                        merc.PullTowards(hole.Center, Mathf.Min(0.45f, mercDistance - 0.9f), blackHole: true);
            }
        }

        private static bool InBlackHoleReach(Vector3 pos, Vector3 center, out float distance)
        {
            Vector3 delta = pos - center;
            float vertical = Mathf.Abs(delta.y);
            delta.y = 0f;
            distance = delta.magnitude;
            return vertical <= 0.75f && distance > 0.95f && distance <= BlackHoleRadius
                && !BotPerception.WorldLineBlocked(pos + Vector3.up, center + Vector3.up);
        }

        private void ClearBlackHoles()
        {
            foreach (var hole in _blackHoles)
                if (hole.Ring != null) Destroy(hole.Ring.gameObject);
            _blackHoles.Clear();
            if (_player != null) _player.CancelBlackHolePull();
        }

        private void OnDisable()
        {
            ClearBlackHoles();
            ClearHuntingMark();
        }
        private void OnDestroy()
        {
            if (_blackHoleMaterial != null) Destroy(_blackHoleMaterial);
        }

        protected override void HandleBattleExtras()
        {
            // Z 补给箱（佣兵拾取=伤害×2 10s；母体拾取=移速×1.5 10s）
            _crateTimer -= Time.deltaTime;
            if (_crateTimer <= 0f)
            {
                _crateTimer = crateInterval;
                // 【2026-12-06】每次投放两个补给箱（占位避让保证不叠在一起）
                // 投放音效（直升机）只在第一个箱子播一次，避免两架直升机叠在一起
                SpawnCrate();
                SpawnCrate(playArrivalSound: false);
            }
            CheckCratePickup();
        }

        // ================================================================
        // Z 补给箱（生化Z 核心）
        // ================================================================

        /// <param name="playArrivalSound">同一波次的多个箱子只让第一个发声（直升机音效）</param>
        private void SpawnCrate(bool playArrivalSound = true)
        {
            if (_crateSpawns == null || _crateSpawns.Length == 0) return;

            // 【2026-12-05 修"箱子漂浮在空中"】只在 XZ 抖动，Y 一律吸附到地面；
            // 【2026-12-06】箱子常驻不消失 → 多次刷箱会共存，这里做占位避让，避免两只箱叠在同一处。
            Vector3 pos = Vector3.zero;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector3 basePos = _crateSpawns[Random.Range(0, _crateSpawns.Length)];
                pos = basePos + new Vector3(Random.Range(-1.2f, 1.2f), 0f, Random.Range(-1.2f, 1.2f));
                pos = ZSupplyCrate.SnapToGround(pos);
                if (!CrateSpotOccupied(pos, 1.4f)) break;
            }

            // 【2026-12-06 用户规则】外观统一、不区分箱型；内容物在拾取瞬间随机开奖。
            // NavMesh 挖洞已由场景构建期的 Z_CrateBlocker 预生成 —— 运行时不再触发 NavMesh 重建。
            var crate = ZSupplyCrate.Create(transform, pos);

            _zCrates.Add(new ZCrateInfo { go = crate });

            // 补给箱出现音效（3D 世界音，提示附近玩家）
            if (playArrivalSound) FpsSfx.PlayCrateSpawn(crate.transform.position);
        }

        /// <summary>
        /// 拾取检测 —— 【2026-12-06 用户规则】
        ///   · 只有人类能拿：AI 佣兵自动拾取，玩家按 E（TryInteractCrate）
        ///   · 僵尸不能拾取（无僵尸箱转化、无母体抢箱）
        ///   · 箱子不会自动消失，未被拾取的会一直留在场上，直到本回合结束整场回收
        /// </summary>
        private void CheckCratePickup()
        {
            for (int i = _zCrates.Count - 1; i >= 0; i--)
            {
                var info = _zCrates[i];
                if (info.go == null) { _zCrates.RemoveAt(i); continue; }
                Vector3 cratePos = info.go.transform.position;

                // 佣兵拾取（FindAmmo 行为闭环）—— 人类阵营专属
                for (int m = 0; m < _mercs.Count; m++)
                {
                    var merc = _mercs[m];
                    if (merc == null || merc.IsDead) continue;
                    if (Vector3.Distance(cratePos, merc.transform.position) > cratePickupRadius) continue;
                    merc.ApplyCrateBoost(crateBoostDuration);
                    _zCrates.RemoveAt(i);
                    Destroy(info.go);
                    break;
                }
            }
        }

        /// <summary>刷点是否已被现有补给箱占用（水平距离）</summary>
        private bool CrateSpotOccupied(Vector3 p, float minDist)
        {
            float sqr = minDist * minDist;
            for (int i = 0; i < _zCrates.Count; i++)
            {
                var c = _zCrates[i];
                if (c.go == null) continue;
                Vector3 q = c.go.transform.position;
                float dx = q.x - p.x, dz = q.z - p.z;
                if (dx * dx + dz * dz < sqr) return true;
            }
            return false;
        }

        // ================================================================
        // 【2026-12-05】玩家 E 交互 —— 取代旧的 1.5m 自动拾取
        // ================================================================

        public override bool CanInteractCrate(FpsPlayerController player)
            => FindInteractableCrate(player) != null;

        public override bool TryInteractCrate(FpsPlayerController player)
        {
            ZCrateInfo info = FindInteractableCrate(player);
            if (info == null) return false;

            // 【2026-12-06】内容物拾取瞬间随机开奖（外观不提示箱型）
            string reward = ZSupplyCrate.GrantRandomReward(player, SupportsSkillProgression);
            if (!string.IsNullOrEmpty(reward))
                PushFeed($"拾取补给箱：{reward}", FeedKind.Info);

            _zCrates.Remove(info);
            if (info.go != null) Destroy(info.go);
            return true;
        }

        /// <summary>就近可交互箱 —— 只有人类形态可开；水平 2.2m、垂直容差 1.8m</summary>
        private ZCrateInfo FindInteractableCrate(FpsPlayerController player)
        {
            if (player == null || player.IsDead || player.IsZombieForm || _zCrates.Count == 0) return null;
            Vector3 p = player.transform.position;

            ZCrateInfo best = null;
            float bestDist = CrateInteractRadius;
            for (int i = 0; i < _zCrates.Count; i++)
            {
                ZCrateInfo c = _zCrates[i];
                if (c.go == null) continue;
                Vector3 cp = c.go.transform.position;
                if (Mathf.Abs(cp.y - p.y) > 1.8f) continue;
                float dx = cp.x - p.x;
                float dz = cp.z - p.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < bestDist) { bestDist = d; best = c; }
            }
            return best;
        }

        /// <summary>最近的补给箱（BOT FindAmmo 目标）—— Base Hook 实现</summary>
        public override Vector3? FindNearestSupplyCrate(Vector3 from, float maxDist)
        {
            Vector3 best = Vector3.zero;
            float bestD = maxDist;
            bool found = false;
            foreach (var c in _zCrates)
            {
                if (c.go == null) continue;
                float d = Vector3.Distance(from, c.go.transform.position);
                if (d < bestD) { bestD = d; best = c.go.transform.position; found = true; }
            }
            return found ? best : (Vector3?)null;
        }

        /// <summary>【2026-12-06】HUD 用 —— 场上全部补给箱位置</summary>
        public override void GetSupplyCratePositions(List<Vector3> results)
        {
            if (results == null) return;
            results.Clear();
            foreach (var c in _zCrates)
                if (c.go != null) results.Add(c.go.transform.position);
        }

        // ================================================================
        // Hook：回合结算采样 —— DDA（从 FinishMatch 的 Dda 段收编）
        // ================================================================

        protected override void OnRoundSettledForMode(bool humanWon)
        {
            ClearBlackHoles();
            ClearHuntingMark();
            if (Dda == null) return;
            float hp01 = _player != null && _player.MaxHpValue > 0f
                ? Mathf.Clamp01(_player.Hp / _player.MaxHpValue) : 0f;
            Dda.OnRoundSettled(humanWon, _playerKills, _playerDeaths, hp01);
        }

        // ================================================================
        // Hook：回合重置 —— 清箱/士气/英雄标志（原 RestartRound 模式段）
        // ================================================================

        protected override void OnRoundReset()
        {
            ClearBlackHoles();
            ClearHuntingMark();
            _zCrates.Clear();
            IsHeroPhase = false;
            _heroAnnounced = false;
        }

        /// <summary>EnterHeroPhase 保留但不再触发（2026-11 英雄决战关闭）—— 机制留档</summary>
        private void EnterHeroPhase()
        {
            IsHeroPhase = true;

            bool playerHuman = _player != null && !_player.IsDead && !_player.IsZombieForm;
            if (playerHuman)
            {
                _player.BecomeHero();
            }
            else
            {
                var candidates = new List<MercAIController>();
                foreach (var m in _mercs)
                    if (m != null && !m.IsDead) candidates.Add(m);
                if (candidates.Count > 0)
                    candidates[Random.Range(0, candidates.Count)].BecomeHero();
            }

            foreach (var z in _zombies)
                if (z != null && !z.IsDead) z.ApplyHeroBerserk();

            if (!_heroAnnounced)
            {
                _heroAnnounced = true;
                Debug.Log("[BioZ] ⚡ 英雄决战阶段开启 —— 僵尸陷入狂暴！");
            }
        }

        // ================================================================
        // Z 箱内部结构（原 CrateInfo 改名防与通用框架混淆）
        // ================================================================
        private class ZCrateInfo
        {
            public GameObject go;   // 外观统一，内容物在拾取瞬间随机
        }
        private readonly List<ZCrateInfo> _zCrates = new List<ZCrateInfo>();
    }
}
