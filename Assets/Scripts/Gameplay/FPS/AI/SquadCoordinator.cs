/**
 * SquadCoordinator.cs
 * ------------------------------------------------------
 * 佣兵小队协作中枢（高智商 BOT 改造 P3）—— 挂在 BiochemicalMatchController 同 GO。
 *
 * 三个协作通道（BOT 决策层 10Hz tick 时查询，本类内部 0.5s 节流重算）：
 *   1. 集火指令 FocusTarget —— 选出"对佣兵阵营威胁最大"的僵尸（离玩家最近优先，
 *      同距离比击杀数），佣兵效用分里它获得加成 → ≥60% 火力自然汇聚到一处
 *   2. 角色分配 Roles —— 开局按 守卫30%（贴玩家）/突击50%（标准交战）/
 *      游猎20%（循枪声排查）注入佣兵
 *   3. 集结指令 Regroup —— 存活佣兵 ≤4 时目的地统一改为玩家位置，
 *      防止残兵被母体逐个击破（CF 生化老玩家说的"抱团守点"）
 */

using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public class SquadCoordinator : MonoBehaviour
    {
        public enum Role { Assault, Guardian, Scout }

        private BiochemicalMatchBase _match;
        private readonly Dictionary<MercAIController, Role> _roles = new Dictionary<MercAIController, Role>();

        public ZombieEnemy FocusTarget { get; private set; }
        public bool RegroupActive { get; private set; }
        public Vector3 RegroupPoint { get; private set; }

        private float _tickTimer;
        private const float RetickInterval = 0.5f;

        public void Init(BiochemicalMatchBase match)
        {
            _match = match;
        }

        /// <summary>佣兵注册时分配角色 —— 按注册序号取模，比例 5:3:2（突击:守卫:游猎）</summary>
        public void AssignRole(MercAIController merc, int serial)
        {
            int m = serial % 10;
            Role r = m < 5 ? Role.Assault : (m < 8 ? Role.Guardian : Role.Scout);
            _roles[merc] = r;
        }

        public Role GetRole(MercAIController merc)
            => _roles.TryGetValue(merc, out var r) ? r : Role.Assault;

        public void Unassign(MercAIController merc) => _roles.Remove(merc);

        private void Update()
        {
            _tickTimer -= Time.deltaTime;
            if (_tickTimer > 0f) return;
            _tickTimer = RetickInterval;

            if (_match == null) return;
            var zombies = _match.Zombies;
            var player = FpsPlayerController.Instance;

            // 1. 集火目标 —— 离玩家最近的存活僵尸（同距离比击杀数：谁杀得多谁最危险）
            ZombieEnemy best = null;
            float bestDist = float.MaxValue;
            float bestThreat = -1f;
            for (int i = 0; i < zombies.Count; i++)
            {
                var z = zombies[i];
                if (z == null || z.IsDead) continue;
                float d = player != null
                    ? Vector3.Distance(z.transform.position, player.transform.position)
                    : Vector3.Distance(z.transform.position, transform.position);
                float threat = z.MercKills * 100f + z.PlayerDamageDealt;   // 造成的总威胁
                if (d < bestDist - 2f || (Mathf.Abs(d - bestDist) <= 2f && threat > bestThreat))
                {
                    bestDist = d; bestThreat = threat; best = z;
                }
            }
            FocusTarget = best;

            // 2. 集结 —— 存活佣兵（玩家 + AI）≤4 且玩家活着才有效
            int alive = _match.AliveMercs;
            RegroupActive = alive <= 4 && player != null && !player.IsDead;
            if (RegroupActive) RegroupPoint = player.transform.position;
        }
    }
}
