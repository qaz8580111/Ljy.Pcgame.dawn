/**
 * CompetitiveMatch.cs
 * ------------------------------------------------------
 * 【2026-12-16】竞技模式 —— 复用生化对战框架的纯人类对局
 *
 * 与生化Z/终结者的差异：
 *   1. 没有僵尸：不生成开局感染源，佣兵死亡按普通击杀计，不转化僵尸
 *   2. 无技能成长、无幽灵猎手、无士气/DDA、无 Z 箱
 *   3. 仍复用基类的回合流程、BOT 生成、战绩、观战和胜负结算
 */

using System.Collections;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public class CompetitiveMatch : BiochemicalMatchBase
    {
        // ================================================================
        // 模式能力位 —— 纯竞技，全部关闭生化专属系统
        // ================================================================
        public override bool SupportsSkillProgression => false;
        public override float HumanBaseHp => 100f;
        public override bool GhostHunterEnabled => false;
        public override BioZDDA Dda => null;

        /// <summary>竞技模式不爆发感染</summary>
        protected override int InitialInfectionCount => 0;

        protected override IEnumerator CreateInitialZombiesRoutine()
        {
            yield break;
        }

        /// <summary>佣兵死亡只计阵亡/击杀播报，不走感染链</summary>
        protected override void OnMercKilled(MercAIController merc, ZombieEnemy killer)
        {
            if (merc == null || !_mercs.Contains(merc)) return;
            if (_phase == Phase.End) return;

            string botId = merc.BotId;
            string killerName = killer != null ? ZombieDisplayName(killer) : "战场";
            _mercs.Remove(merc);
            if (Squad != null) Squad.Unassign(merc);
            Destroy(merc.gameObject);
            RecalcAliveMercs();

            PushFeed($"{killerName} 击杀 {botId}", FeedKind.Kill);
            for (int i = 0; i < _botScores.Count; i++)
            {
                if (_botScores[i].botId == botId)
                {
                    _botScores[i].deaths++;
                    _botScores[i].alive = false;
                    break;
                }
            }
        }

        protected override void ApplyModeRoomSettings(int mothers) { }

        /// <summary>竞技模式不投放 Z 箱/士气事件</summary>
        protected override void HandleBattleExtras() { }
    }
}
