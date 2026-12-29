using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public abstract class SkillBase
	{
		public string Name;

		public float Cooldown;

		public float Duration;

		protected float _cooldownTimer;

		public bool IsReady => _cooldownTimer <= 0f;

		public float Progress01
		{
			get
			{
				if (!(Cooldown <= 0f))
				{
					return Mathf.Clamp01(_cooldownTimer / Cooldown);
				}
				return 0f;
			}
		}

		public SkillBase(string name, float cooldown, float duration)
		{
			Name = name;
			Cooldown = cooldown;
			Duration = duration;
		}

		public bool TryActivate()
		{
			if (!IsReady)
			{
				return false;
			}
			if (!OnActivate())
			{
				return false;
			}
			_cooldownTimer = Cooldown;
			return true;
		}

		public void Tick(float dt)
		{
			if (_cooldownTimer > 0f)
			{
				_cooldownTimer -= dt;
			}
		}

		protected abstract bool OnActivate();
	}
}
