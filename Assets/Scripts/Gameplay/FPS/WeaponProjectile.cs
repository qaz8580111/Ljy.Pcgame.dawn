using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class WeaponProjectile : MonoBehaviour
	{
		private WeaponBase _weapon;

		private FpsPlayerController _owner;

		private Vector3 _velocity;

		private float _gravity;

		private float _radius = 0.05f;

		private float _damage;

		private bool _lethalKill;

		private float _pierce;

		private string _attackerName;

		private bool _heavyMelee;

		private float _life;

		private float _traveled;

		private Vector3 _lastDir = Vector3.forward;

		private readonly RaycastHit[] _hitBuf = new RaycastHit[16];

		public static void Launch(Vector3 origin, Vector3 dir, WeaponBase weapon, float damage, bool lethalKill, float pierce, string attackerName, FpsPlayerController owner, bool heavyMelee)
		{
			if (weapon != null)
			{
				if (dir.sqrMagnitude < 0.0001f)
				{
					dir = Vector3.forward;
				}
				dir.Normalize();
				GameObject obj = new GameObject("WeaponProjectile_" + weapon.Name);
				obj.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(dir));
				WeaponProjectile weaponProjectile = obj.AddComponent<WeaponProjectile>();
				weaponProjectile._weapon = weapon;
				weaponProjectile._owner = owner;
				weaponProjectile._damage = damage;
				weaponProjectile._lethalKill = lethalKill;
				weaponProjectile._pierce = pierce;
				weaponProjectile._attackerName = attackerName;
				weaponProjectile._heavyMelee = heavyMelee;
				weaponProjectile._lastDir = dir;
				BulletEffectData bulletEffectData = ((weapon.Data != null) ? weapon.Data.bulletEffect : null);
				float projectileSpeed = weapon.ProjectileSpeed;
				float projectileGravityScale = weapon.ProjectileGravityScale;
				weaponProjectile._gravity = Physics.gravity.y * projectileGravityScale;
				weaponProjectile._radius = ((bulletEffectData != null && bulletEffectData.projectileRadius > 0f) ? bulletEffectData.projectileRadius : 0.05f);
				weaponProjectile._life = ((bulletEffectData != null && bulletEffectData.projectileLifetime > 0f) ? bulletEffectData.projectileLifetime : 5f);
				weaponProjectile._velocity = dir * projectileSpeed;
				weaponProjectile.BuildVisual(bulletEffectData, dir);
			}
		}

		private void BuildVisual(BulletEffectData fx, Vector3 dir)
		{
			if (fx != null && fx.projectilePrefab != null)
			{
				GameObject obj = Object.Instantiate(fx.projectilePrefab, base.transform);
				obj.transform.localPosition = Vector3.zero;
				obj.transform.localRotation = Quaternion.identity;
				Collider[] componentsInChildren = obj.GetComponentsInChildren<Collider>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].enabled = false;
				}
			}
			else
			{
				GameObject obj2 = GameObject.CreatePrimitive(PrimitiveType.Sphere);
				obj2.name = "ProjectileModel";
				obj2.transform.SetParent(base.transform, worldPositionStays: false);
				obj2.transform.localScale = Vector3.one * Mathf.Max(0.03f, _radius * 2.4f);
				Collider component = obj2.GetComponent<Collider>();
				if (component != null)
				{
					Object.Destroy(component);
				}
				Renderer component2 = obj2.GetComponent<Renderer>();
				if (component2 != null)
				{
					Shader shader = Shader.Find("Standard");
					if (shader != null)
					{
						Material material = new Material(shader);
						material.color = new Color(1f, 0.72f, 0.25f, 1f);
						if (material.HasProperty("_EmissionColor"))
						{
							material.EnableKeyword("_EMISSION");
							material.SetColor("_EmissionColor", new Color(1f, 0.55f, 0.15f) * 1.6f);
						}
						component2.material = material;
					}
				}
			}
			if (fx != null && fx.trailEffect != null)
			{
				GameObject obj3 = Object.Instantiate(fx.trailEffect, base.transform);
				obj3.transform.localPosition = Vector3.zero;
				obj3.transform.localRotation = Quaternion.identity;
			}
			Transform[] componentsInChildren2 = GetComponentsInChildren<Transform>(includeInactive: true);
			for (int i = 0; i < componentsInChildren2.Length; i++)
			{
				componentsInChildren2[i].gameObject.layer = 0;
			}
		}

		private void Update()
		{
			float deltaTime = Time.deltaTime;
			if (deltaTime <= 0f)
			{
				return;
			}
			_life -= deltaTime;
			if (_life <= 0f)
			{
				Object.Destroy(base.gameObject);
				return;
			}
			_velocity += Vector3.up * (_gravity * deltaTime);
			Vector3 vector = _velocity * deltaTime;
			float magnitude = vector.magnitude;
			if (magnitude < 1E-05f)
			{
				return;
			}
			Vector3 direction = (_lastDir = vector / magnitude);
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			int num = Physics.SphereCastNonAlloc(base.transform.position, _radius, direction, _hitBuf, magnitude, layerMask, QueryTriggerInteraction.Ignore);
			RaycastHit raycastHit = default(RaycastHit);
			float num2 = float.MaxValue;
			bool flag = false;
			for (int i = 0; i < num; i++)
			{
				RaycastHit raycastHit2 = _hitBuf[i];
				Collider collider = raycastHit2.collider;
				if (!(collider == null) && !collider.isTrigger && (!(_owner != null) || !collider.transform.IsChildOf(_owner.transform)) && !(collider.GetComponentInParent<MercAIController>() != null) && !(collider.GetComponentInParent<FpsPlayerController>() != null) && raycastHit2.distance < num2)
				{
					num2 = raycastHit2.distance;
					raycastHit = raycastHit2;
					flag = true;
				}
			}
			if (!flag)
			{
				base.transform.position += vector;
				_traveled += magnitude;
				return;
			}
			Vector3 point = raycastHit.point;
			base.transform.position = point;
			ZombieEnemy componentInParent = raycastHit.collider.GetComponentInParent<ZombieEnemy>();
			if (componentInParent != null)
			{
				HandleZombieHit(componentInParent, point, raycastHit.normal);
			}
			else
			{
				IDamageable componentInParent2 = raycastHit.collider.GetComponentInParent<IDamageable>();
				if (componentInParent2 != null && !componentInParent2.IsDead)
				{
					componentInParent2.TakeDamage(_damage * FalloffMul(_traveled), point);
				}
				if (_owner != null)
				{
					_owner.SpawnWeaponImpactEffect(_weapon, point, raycastHit.normal);
				}
			}
			Object.Destroy(base.gameObject);
		}

		private float FalloffMul(float dist)
		{
			if (_weapon == null)
			{
				return 1f;
			}
			return _weapon.FalloffMul(dist);
		}

		private void HandleZombieHit(ZombieEnemy zombie, Vector3 hitPoint, Vector3 hitNormal)
		{
			if (zombie.IsSpawnInvulnerable)
			{
				Object.Destroy(base.gameObject);
				return;
			}
			bool headshot = false;
			ZombieEnemy.HitZone hitZone = ZombieEnemy.HitZone.Torso;
			if (zombie.TryRaycastHitZone(base.transform.position, _lastDir, _radius * 2f + 0.6f, out var distance, out var zone))
			{
				hitZone = zone;
				if (zone == ZombieEnemy.HitZone.Head)
				{
					headshot = true;
					hitPoint = base.transform.position + _lastDir * distance;
				}
			}
			else
			{
				hitZone = ZombieEnemy.HitZone.Limb;
			}
			float dmg = _damage * FalloffMul(_traveled);
			Object directHumanGunSource = ((_owner != null && !_owner.IsZombieForm) ? _owner : null);
			zombie.TakeDamage(dmg, hitPoint, _lethalKill, _pierce, (_weapon != null) ? _weapon.Kind : WeaponKind.Rifle, _attackerName, headshot, applyStagger: true, fromLocalPlayer: true, isDot: false, directHumanGunSource, hitZone, (_weapon != null) ? _weapon.Data : null);
			if (_owner != null)
			{
				_owner.OnProjectileHitZombie(zombie, dmg, _lethalKill);
			}
			if (_owner != null)
			{
				_owner.SpawnWeaponImpactEffect(_weapon, hitPoint, hitNormal);
			}
		}
	}
}
