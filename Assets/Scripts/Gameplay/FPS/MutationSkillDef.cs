namespace Dawn.Gameplay.FPS
{
	public readonly struct MutationSkillDef
	{
		public readonly string id;

		public readonly string name;

		public readonly string desc;

		public readonly SkillFaction faction;

		public readonly SkillKind kind;

		public readonly MutationEffect effect;

		public readonly float value;

		public readonly float duration;

		public readonly float cooldown;

		public readonly int maxStacks;

		public readonly bool zombieOnly;

		public MutationSkillDef(string id, string name, string desc, SkillFaction faction, SkillKind kind, MutationEffect effect, float value, float duration = 0f, float cooldown = 0f, int maxStacks = 1, bool zombieOnly = false)
		{
			this.id = id;
			this.name = name;
			this.desc = desc;
			this.faction = faction;
			this.kind = kind;
			this.effect = effect;
			this.value = value;
			this.duration = duration;
			this.cooldown = cooldown;
			this.maxStacks = maxStacks;
			this.zombieOnly = zombieOnly;
		}

		public bool AppliesTo(SkillFaction hostFaction)
		{
			if (faction != SkillFaction.Shared && faction != hostFaction)
			{
				return effect == MutationEffect.SpeedMul;
			}
			return true;
		}
	}
}
