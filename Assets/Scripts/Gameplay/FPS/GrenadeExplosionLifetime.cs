using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class GrenadeExplosionLifetime : MonoBehaviour
	{
		public float lifetime = 3f;

		private void Start()
		{
			Object.Destroy(base.gameObject, Mathf.Max(0.01f, lifetime));
		}
	}
}
