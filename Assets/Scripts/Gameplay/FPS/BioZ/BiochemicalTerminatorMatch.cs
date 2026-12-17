/**
 * BiochemicalTerminatorMatch.cs
 * ------------------------------------------------------
 * 【2026-12-03 新模式】终结者模式 —— 生化框架的第二个规则子类
 *
 * 与生化Z 的差异（2026-12-03 用户需求）：
 *   1. 无技能池 —— 没有技能点/变异技能/升级弹卡（BioZProgression.SkillsEnabled=false）
 *   2. 开局感染僵尸中第 1 只=终结者（20000血/轻击1000/重击4000，金红母体高模）；
 *      其余开局感染=母体级僵尸（轻1000/重2000，按G加速，家族随机）；终结者死了不复活不补位
 *   3. 人类 1000 血（HumanBaseHp override）
 *   4. 人类剩 ≤阈值（2~4 按总人数 1/4 派生）→ 按 E 变幽灵猎手
 *      （8000血/强制近战/轻1000重4000）；BOT 佣兵条件满足自动变身
 *   5. 感染链与生化Z一致（被挠死→变普通级），【2026-12-06】同步三级进化：
 *      普通级感染 3 人 → 进化级，进化级再感染 3 人 → 母体级；每击第 3 次为重击
 *   6. Z 箱/士气/DDA 全部保留（与生化Z 同款）
 *
 * 共用机制（静止回血/G键主动技能/轻重击/战绩/观战/重建）在 BiochemicalMatchBase 与
 * ZombieEnemy 实现，本类只做数值与流程差异接线。
 */

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Dawn.Core;        // EventBus / ZombieRoarEvent

namespace Dawn.Gameplay.FPS
{
    public class BiochemicalTerminatorMatch : BiochemicalMatchBase
    {
        // ================================================================
        // 模式能力位
        // ================================================================
        public override bool SupportsSkillProgression => false;   // 无技能池
        public override float HumanBaseHp => BioZConfig.HumanHpTerminator;   // 人类 1000 血
        public override bool GhostHunterEnabled => true;          // 允许幽灵猎手

        /// <summary>DDA 动态难度 —— 与生化Z 同款保留（Base 默认 null，这里接上）</summary>
        public override BioZDDA Dda => _dda;
        private BioZDDA _dda;

        /// <summary>每个等级形态的感染数阈值：普通→进化 / 进化→母体 各 3 人</summary>
        private const int EvolveKills = 3;

        /// <summary>复活僵尸沿用终结者模式的轻重击口径（默认 -1 会退回生化Z 单伤 30，过弱）</summary>
        protected override float RespawnLightDmg => BioZConfig.TermZombieLight;
        protected override float RespawnHeavyDmg => BioZConfig.TermZombieHeavy;

        /// <summary>开局感染数量 = 与生化Z 同口径（母体位数量，由房间配置派生）</summary>
        private int _initialInfection;

        protected override int InitialInfectionCount => Mathf.Max(1, _initialInfection);

        protected override void ApplyModeRoomSettings(int mothers)
        {
            // 开局感染僵尸数沿用生化Z 派生口径（BOT 数 1/8，1~4）
            _initialInfection = Mathf.Clamp(
                (aiCount + 4) / 8, 1, Mathf.Max(1, Mathf.Min(4, aiCount)));
        }

        // ================================================================
        // 生命周期
        // ================================================================

        public override void StartMatch()
        {
            // DDA 动态难度 + 小队协作中枢 —— 与生化Z 同款
            if (_dda == null) _dda = new BioZDDA();
            if (Squad == null)
            {
                Squad = gameObject.AddComponent<SquadCoordinator>();
                Squad.Init(this);
            }
            base.StartMatch();
        }

        // ================================================================
        // Hook：感染爆发 —— 1 终结者 + N 母体位僵尸
        // ================================================================

        protected override IEnumerator CreateInitialZombiesRoutine()
        {
            // 【2026-12-06 用户需求】玩家与佣兵同权抽取开局感染 —— 玩家被抽中则变母体
            var victims = PickInitialInfectionVictims(InitialInfectionCount);
            bool terminatorAssigned = false;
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
                FpsSfx.PlayInfection(pos);   // 感染爆发音效
                Destroy(victim.gameObject);
                _mercs.Remove(victim);

                // 跨帧生成：高模实例化耗时几十毫秒
                yield return null;

                // 第一个被抽中的佣兵 = 终结者（20000血/轻1000/重4000，金红高模）；
                // 其余 = 母体级（轻1000/重2000，可按G加速）；【2026-12-06】母体随机锁定四兵种家族
                bool isTerm = !terminatorAssigned;
                terminatorAssigned = true;
                ZombieForm form = isTerm ? ZombieForm.Terminator : ZombieForm.Mother;
                var family = isTerm ? ZombieClassId.Normal : BioZConfig.RollZombieClass().id;
                var zombie = CreateZombie(pos, form, family,
                    lightDmg: isTerm ? BioZConfig.TerminatorLight : BioZConfig.TermZombieLight,
                    heavyDmg: isTerm ? BioZConfig.TerminatorHeavy : BioZConfig.TermZombieHeavy);
                _zombies.Add(zombie);
                _zombieOriginBot[zombie] = victimId;
                PushFeed(isTerm
                    ? $"⚠️ {victimId} 变异为 终结者！"
                    : $"{victimId} 变异为{zombie.DisplayName}", FeedKind.Infect);

                EventBus.Publish(new ZombieRoarEvent { position = pos, radius = 45f });
                yield return null;
            }

            RecalcAliveMercs();
            _infectionStarted = _zombies.Count > 0;
        }

        // ================================================================
        // Hook：BOT 死亡 → 感染链（轻1000/重2000，三级进化）
        // ================================================================

        protected override void ConvertMercToZombie(MercAIController merc, string botId, Vector3 pos,
            ZombieEnemy killer, string killerName)
        {
            // 原地变僵尸 —— 【2026-12-06 三级形态】新僵尸等级由击杀者决定：
            //   母体/终结者感染 → 进化级；普通/进化感染 → 普通级。家族按权重 Roll。
            // 【2026-12-05 卡顿优化】入生成队列，感染潮跨帧落地（身份/嘶吼由基类队列处理）
            EnqueueZombieSpawn(pos, InfectionTier(killer), BioZConfig.RollZombieClass().id,
                lightDmg: BioZConfig.TermZombieLight, heavyDmg: BioZConfig.TermZombieHeavy,
                originBot: botId, roarRadius: 35f);

            // 进化链：普通级 3 人 → 进化级；进化级再 3 人 → 母体级（轻重击口径随迁）
            TryEvolveKiller(killer, EvolveKills,
                BioZConfig.TermZombieLight, BioZConfig.TermZombieHeavy);
        }

        // ================================================================
        // Hook：Battle 附加 —— 士气（与生化Z 同款；Z 箱由 SpawnCrateHook 接线）
        // ================================================================

        protected override void HandleBattleExtras()
        {
            // Z 补给箱 —— 走生化Z 同款刷箱/拾取逻辑（crateSpawns 已注入）
            _crateTimer -= Time.deltaTime;
            if (_crateTimer <= 0f)
            {
                _crateTimer = 45f;   // 【2026-12-06】每 45s 投放一次（每次 2 个）
                // 投放音效（直升机）只在第一个箱子播一次，避免两架直升机叠在一起
                SpawnSharedCrate();
                SpawnSharedCrate(playArrivalSound: false);
            }
            PickupSharedCrate();
        }

        // ================================================================
        // Z 箱 —— 与生化Z 同款（保留模式决策：2026-12-03 用户确认都保留）。
        // Z 箱结构体/刷箱/拾取在 BioZ 里是私有的，这里做终结者模式的等价实现
        // ================================================================

        private class TCrateInfo
        {
            public GameObject go;   // 外观统一，内容物在拾取瞬间随机
        }
        private readonly List<TCrateInfo> _tCrates = new List<TCrateInfo>();

        /// <param name="playArrivalSound">同一波次的多个箱子只让第一个发声（直升机音效）</param>
        private void SpawnSharedCrate(bool playArrivalSound = true)
        {
            if (_crateSpawns == null || _crateSpawns.Length == 0) return;

            // XZ 抖动 + 地面吸附（修复箱子漂浮）；箱子常驻不消失 → 做占位避让防叠箱
            Vector3 pos = Vector3.zero;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector3 basePos = _crateSpawns[Random.Range(0, _crateSpawns.Length)];
                pos = basePos + new Vector3(Random.Range(-1.2f, 1.2f), 0f, Random.Range(-1.2f, 1.2f));
                pos = ZSupplyCrate.SnapToGround(pos);
                if (!CrateSpotOccupied(pos, 1.4f)) break;
            }

            // 【2026-12-06 用户规则】外观统一、不区分箱型；内容物拾取瞬间随机
            // NavMesh 挖洞已由场景构建期预生成
            var crate = ZSupplyCrate.Create(transform, pos);

            _tCrates.Add(new TCrateInfo { go = crate });

            // 补给箱出现音效（3D 世界音）
            if (playArrivalSound) FpsSfx.PlayCrateSpawn(crate.transform.position);
        }

        /// <summary>
        /// 【2026-12-06 用户规则】只有人类能拾取：AI 佣兵自动拿，玩家按 E；
        /// 僵尸不可拾取；箱子不会自动消失，未被拾取会留到本回合结束整场回收。
        /// </summary>
        private void PickupSharedCrate()
        {
            const float pickupRadius = 1.5f;
            const float boost = 10f;
            for (int i = _tCrates.Count - 1; i >= 0; i--)
            {
                var info = _tCrates[i];
                if (info.go == null) { _tCrates.RemoveAt(i); continue; }
                Vector3 cratePos = info.go.transform.position;

                for (int m = 0; m < _mercs.Count; m++)
                {
                    var merc = _mercs[m];
                    if (merc == null || merc.IsDead) continue;
                    if (Vector3.Distance(cratePos, merc.transform.position) > pickupRadius) continue;
                    merc.ApplyCrateBoost(boost);
                    _tCrates.RemoveAt(i);
                    Destroy(info.go);
                    break;
                }
            }
        }

        /// <summary>刷点是否已被现有补给箱占用（水平距离）</summary>
        private bool CrateSpotOccupied(Vector3 p, float minDist)
        {
            float sqr = minDist * minDist;
            for (int i = 0; i < _tCrates.Count; i++)
            {
                var c = _tCrates[i];
                if (c.go == null) continue;
                Vector3 q = c.go.transform.position;
                float dx = q.x - p.x, dz = q.z - p.z;
                if (dx * dx + dz * dz < sqr) return true;
            }
            return false;
        }

        // ================================================================
        // 【2026-12-05】玩家 E 交互（终结者箱同款）
        // ================================================================

        public override bool CanInteractCrate(FpsPlayerController player)
            => FindInteractableCrate(player) != null;

        public override bool TryInteractCrate(FpsPlayerController player)
        {
            TCrateInfo info = FindInteractableCrate(player);
            if (info == null) return false;

            // 拾取瞬间随机开奖（终结者模式无技能成长 → 技能点折算能量）
            string reward = ZSupplyCrate.GrantRandomReward(player, SupportsSkillProgression);
            if (!string.IsNullOrEmpty(reward))
                PushFeed($"拾取补给箱：{reward}", FeedKind.Info);

            _tCrates.Remove(info);
            if (info.go != null) Destroy(info.go);
            return true;
        }

        private TCrateInfo FindInteractableCrate(FpsPlayerController player)
        {
            const float interactRadius = 2.2f;
            if (player == null || player.IsDead || player.IsZombieForm || _tCrates.Count == 0) return null;
            Vector3 p = player.transform.position;

            TCrateInfo best = null;
            float bestDist = interactRadius;
            for (int i = 0; i < _tCrates.Count; i++)
            {
                TCrateInfo c = _tCrates[i];
                if (c.go == null) continue;
                Vector3 cp = c.go.transform.position;
                if (Mathf.Abs(cp.y - p.y) > 1.8f) continue;
                float dx = cp.x - p.x, dz = cp.z - p.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < bestDist) { bestDist = d; best = c; }
            }
            return best;
        }

        /// <summary>BOT 寻箱目标 —— 士气/Z箱保留模式可寻箱（Base Hook）</summary>
        public override Vector3? FindNearestSupplyCrate(Vector3 from, float maxDist)
        {
            Vector3 best = Vector3.zero;
            float bestD = maxDist;
            bool found = false;
            foreach (var c in _tCrates)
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
            foreach (var c in _tCrates)
                if (c.go != null) results.Add(c.go.transform.position);
        }

        // ================================================================
        // Hook：回合结算（DDA 采样）+ 回合重置
        // ================================================================

        protected override void OnRoundSettledForMode(bool humanWon)
        {
            if (_dda == null) return;
            float hp01 = _player != null && _player.MaxHpValue > 0f
                ? Mathf.Clamp01(_player.Hp / _player.MaxHpValue) : 0f;
            _dda.OnRoundSettled(humanWon, _playerKills, _playerDeaths, hp01);
        }

        protected override void OnRoundReset()
        {
            _tCrates.Clear();
        }
    }
}
