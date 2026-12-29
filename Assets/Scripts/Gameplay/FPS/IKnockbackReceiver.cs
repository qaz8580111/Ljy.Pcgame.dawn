using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public interface IKnockbackReceiver
	{
		void ApplyKnockback(KnockbackType type, Vector3 direction, float force, float hitStop);
	}
}
