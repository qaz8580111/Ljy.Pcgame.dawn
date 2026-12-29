using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class MutationSkillInstance
	{
		public MutationSkillDef Def;

		public int Stacks = 1;

		public float CooldownRemaining;

		public float ActiveUntil;

		public bool IsPassive => Def.kind == SkillKind.Passive;

		public bool IsTriggered => Def.kind == SkillKind.Triggered;

		public bool IsActiveNow
		{
			get
			{
				if (Def.kind == SkillKind.Active)
				{
					return Time.time < ActiveUntil;
				}
				return false;
			}
		}

		public bool IsReady
		{
			get
			{
				if (Def.kind == SkillKind.Active)
				{
					return CooldownRemaining <= 0f;
				}
				return false;
			}
		}

		public float BonusValue => Def.value * (float)Stacks;

		public MutationSkillInstance(MutationSkillDef def)
		{
			Def = def;
		}

		public bool TryActivate()
		{
			if (Def.kind != SkillKind.Active || CooldownRemaining > 0f)
			{
				return false;
			}
			ActiveUntil = Time.time + Def.duration;
			CooldownRemaining = Def.cooldown;
			return true;
		}

		public void Tick(float dt)
		{
			if (CooldownRemaining > 0f)
			{
				CooldownRemaining -= dt;
			}
		}
	}
}
