/**
 * MutationSkills.cs
 * ------------------------------------------------------
 * 变异技能运行时实例 —— 数据定义见 BioZConfig，宿主聚合读取见 BioZProgression
 *
 * 三类技能的运行时语义（PRD v1.0 §4.2）：
 *   Passive   —— 拾取即永久生效（生命补液/高速填装/肾上腺素/再生/伊卡洛斯），
 *                效果累加进宿主的 modifier 表，无冷却概念
 *   Active    —— 有冷却/持续（暴走/嗜血狂暴/跳袭/隐身/嘲讽），
 *                玩家按键触发，Bot 按概率自动触发（v1.1：AI 用"权重随机+概率释放"）
 *   Triggered —— 条件满足自动结算（重击=近战命中时、铁壁=致命伤时），无主动释放
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public class MutationSkillInstance
    {
        public MutationSkillDef Def;
        public int Stacks = 1;              // 被动层数（效果×层数）；主动拾取重复 = 刷新不叠层
        public float CooldownRemaining;     // Active：剩余冷却
        public float ActiveUntil;           // Active：效果截止时刻（Time.time 基准）

        public MutationSkillInstance(MutationSkillDef def) { Def = def; }

        public bool IsPassive => Def.kind == SkillKind.Passive;
        public bool IsTriggered => Def.kind == SkillKind.Triggered;
        public bool IsActiveNow => Def.kind == SkillKind.Active && Time.time < ActiveUntil;
        public bool IsReady => Def.kind == SkillKind.Active && CooldownRemaining <= 0f;

        /// <summary>尝试激活（主动技能）—— 冷却中返回 false</summary>
        public bool TryActivate()
        {
            if (Def.kind != SkillKind.Active || CooldownRemaining > 0f) return false;
            ActiveUntil = Time.time + Def.duration;
            CooldownRemaining = Def.cooldown;
            return true;
        }

        /// <summary>冷却推进 —— 宿主 progression 每帧调用（unscaled，卡牌暂停时不转）</summary>
        public void Tick(float dt)
        {
            if (CooldownRemaining > 0f) CooldownRemaining -= dt;
        }

        /// <summary>被动/触发类当前贡献值（层数 × 单值）</summary>
        public float BonusValue => Def.value * Stacks;
    }
}
