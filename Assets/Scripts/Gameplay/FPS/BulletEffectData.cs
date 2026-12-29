using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	[CreateAssetMenu(fileName = "NewBulletEffect", menuName = "FPS/Extensions/Bullet Effect")]
	public class BulletEffectData : ScriptableObject
	{
		[Header("弹道形态")]
		[Tooltip("true=射线瞬间命中；false=生成实体子弹（Projectile）")]
		public bool isHitscan = true;

		[Tooltip("实体子弹可见模型（可空，空则运行时生成可见弹体）")]
		public GameObject projectilePrefab;

		[Tooltip("实体子弹拖尾特效（可选）")]
		public GameObject trailEffect;

		[Tooltip("命中特效（可选，命中世界/角色时生成）")]
		public GameObject impactEffect;

		[Header("实体子弹参数")]
		public float bulletSpeed = 100f;

		public float gravityScale;

		public float projectileRadius = 0.05f;

		public float projectileLifetime = 5f;

		[Header("表现时长")]
		public float impactEffectLifetime = 2f;
	}
}
