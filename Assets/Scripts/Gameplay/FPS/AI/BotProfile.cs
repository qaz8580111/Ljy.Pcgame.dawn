/**
 * BotProfile.cs
 * ------------------------------------------------------
 * BOT 难度档案（高智商 BOT 改造 P4）—— 三档预设，代码生成不落 asset 文件。
 *
 * 挂点：BiochemicalMatchController.botProfileId（已有字段）→ SpawnMercs 里
 * BotProfile.Get 解析后注入 MercAIController.Setup(match, profile)。
 *
 * 参数语义：
 *   reactionTime  发现目标到开火的延迟（模拟人类反应，也是"变笨"的主要旋钮）
 *   aimErrorDeg   散布角 —— 按概率折算为 miss（命中直接结算的街机 AI 惯例下，
 *                 miss = 曳光弹照画、伤害不结算，观感是"打偏了"）
 *   aggression    交战激进度：影响低血后退阈值与丢失视野后的追击时长倍率
 */

namespace Dawn.Gameplay.FPS
{
    public class BotProfile
    {
        public string id;
        public float reactionTime;    // 秒
        public float aimErrorDeg;     // 度
        public float aggression;      // 0.5(保守) ~ 1.5(凶猛)

        /// <summary>按 botProfileId 取档 —— 未知 id 回落 Veteran（当前线上手感基准）</summary>
        public static BotProfile Get(string profileId)
        {
            switch (profileId)
            {
                case "dawn_rookie":
                    return new BotProfile { id = "dawn_rookie", reactionTime = 0.6f, aimErrorDeg = 8f, aggression = 0.7f };
                case "dawn_elite":
                    return new BotProfile { id = "dawn_elite", reactionTime = 0.15f, aimErrorDeg = 1.5f, aggression = 1.3f };
                default:
                    return new BotProfile { id = "dawn_veteran", reactionTime = 0.3f, aimErrorDeg = 4f, aggression = 1f };
            }
        }
    }
}
