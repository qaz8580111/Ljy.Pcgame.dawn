namespace Dawn.Gameplay.FPS
{
	public class RageSkill : SkillBase
	{
		private readonly ZombieEnemy _mother;

		public RageSkill(ZombieEnemy mother)
			: base("狂暴", 10f, 5f)
		{
			_mother = mother;
		}

		protected override bool OnActivate()
		{
			if (_mother == null)
			{
				return false;
			}
			_mother.ApplyRage(Duration, 1.5f);
			return true;
		}
	}
}
