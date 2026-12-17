/**
 * BioZDDA.cs
 * ------------------------------------------------------
 * 动态难度调整（Dynamic Difficulty Adjustment）—— PRD v1.1 §5.2
 *
 * 监控指标 → 调整策略：
 *   玩家连胜 / 高 K/D / 回合末血量健康  → 僵尸更强（HP/速度/反应）+ 佣兵更弱 + AI 成长更快
 *   玩家连败 / 低 K/D / 回合末残血      → 反向
 *
 * 生效方式：BiochemicalMatchController 持有单例 ——
 *   僵尸出生时读 ZombieHpMul/ZombieSpeedMul（Init 一次性）；
 *   佣兵每发读 MercDamageMul；AI 经验读 AiXpRateMul（progression 注入）。
 *   数值全部软区间 [0.8, 1.3]，保证"玩家察觉不到被针对，只觉越打越顺/越紧"。
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public class BioZDDA
    {
        // ---- 输出乘数（默认 1 = 不干预） ----
        public float ZombieHpMul { get; private set; } = 1f;
        public float ZombieSpeedMul { get; private set; } = 1f;
        public float ZombieReactionMul { get; private set; } = 1f;   // <1 = AI 僵尸反应更快（更难）
        public float MercDamageMul { get; private set; } = 1f;
        public float AiXpRateMul { get; private set; } = 1f;

        // ---- 观测状态 ----
        int _streak;              // >0 人类连胜 / <0 僵尸连胜
        float _kdSmooth;          // 玩家 K/D 指数平滑（开局无数据 = 1 中性）
        int _samples;

        /// <summary>
        /// 回合结算采样（MatchController.FinishMatch 调用）——
        /// humanWon=玩家方是否赢下该回合；playerKills/Deaths=玩家本回合战绩；playerHp01=回合末血量比
        /// </summary>
        public void OnRoundSettled(bool humanWon, int playerKills, int playerDeaths, float playerHp01)
        {
            // 连败/连胜计数（同方延续 +1，异方翻转）
            _streak = humanWon ? (_streak >= 0 ? _streak + 1 : 1) : (_streak <= 0 ? _streak - 1 : -1);
            _streak = Mathf.Clamp(_streak, -5, 5);

            // K/D 平滑（死亡 +1 防除零；样本少时向 1 收缩）
            float kd = (float)playerKills / Mathf.Max(1, playerDeaths + 1);
            _samples++;
            _kdSmooth = _samples == 1 ? kd : Mathf.Lerp(_kdSmooth, kd, 0.4f);

            // 难度压力值：-1（大幅放水）~ +1（大幅加压）
            float pressure = 0f;
            pressure += _streak * 0.35f;                                   // 连胜/连败主信号
            pressure += Mathf.Clamp((_kdSmooth - 1f) * 0.3f, -0.3f, 0.3f); // K/D 次信号
            pressure += (playerHp01 - 0.5f) * 0.6f;                        // 回合末血量：满血赢=赢得轻松=加压
            pressure = Mathf.Clamp(pressure, -1f, 1f);

            float step = BioZConfig.DdaStepPerSignal;
            ZombieHpMul       = Mathf.Clamp(ZombieHpMul + pressure * step * 2f, BioZConfig.DdaMin, BioZConfig.DdaMax);
            ZombieSpeedMul    = Mathf.Clamp(ZombieSpeedMul + pressure * step, BioZConfig.DdaMin, BioZConfig.DdaMax);
            ZombieReactionMul = Mathf.Clamp(ZombieReactionMul - pressure * step, 0.75f, 1.25f); // 反向：加压=反应更快
            MercDamageMul     = Mathf.Clamp(MercDamageMul - pressure * step, BioZConfig.DdaMin, BioZConfig.DdaMax);
            AiXpRateMul       = Mathf.Clamp(AiXpRateMul + pressure * step, 0.7f, 1.4f);

            Debug.Log($"[BioZDDA] 压力={pressure:+0.00;-0.00} streak={_streak} kd={_kdSmooth:0.00} → " +
                      $"僵尸HP×{ZombieHpMul:0.00} 速×{ZombieSpeedMul:0.00} 佣兵伤害×{MercDamageMul:0.00}");
        }

        /// <summary>新系列赛重置（比分清零时调用）</summary>
        public void ResetSeries()
        {
            _streak = 0; _kdSmooth = 0f; _samples = 0;
            ZombieHpMul = ZombieSpeedMul = ZombieReactionMul = MercDamageMul = AiXpRateMul = 1f;
        }
    }
}
