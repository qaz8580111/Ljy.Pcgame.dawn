using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public static class WeaponDefaults
	{
		private sealed class Builder
		{
			private readonly WeaponData _data;

			public Builder(string id, string displayName, WeaponKind kind)
			{
				_data = ScriptableObject.CreateInstance<WeaponData>();
				_data.name = id;
				_data.weaponId = id;
				_data.displayName = displayName;
				_data.weaponKind = kind;
				_data.bulletEffect = CreateHitscanEffect();
				_data.cameraShake = new CameraShakeData
				{
					duration = 0.2f,
					magnitude = 0f
				};
			}

			public Builder WithCombat(float damage, float fireRate, int mag, int reserve, float reload, FireMode mode)
			{
				_data.baseDamage = damage;
				_data.fireRate = fireRate;
				_data.magazineSize = mag;
				_data.maxReserveAmmo = reserve;
				_data.reloadTime = reload;
				_data.fireMode = mode;
				_data.burstCount = 3;
				_data.pelletCount = 1;
				_data.spreadDeg = 0f;
				_data.damageFalloffStart = 0f;
				_data.damageFalloffEnd = 0f;
				_data.minDamageMultiplier = 1f;
				_data.baseSpread = 0f;
				_data.moveSpread = 0f;
				_data.headshotMultiplier = 2f;
				_data.limbMultiplier = 0.6f;
				_data.penetrationLevel = 1;
				return this;
			}

			public Builder WithPellets(int count, float spreadDeg)
			{
				_data.pelletCount = Mathf.Max(1, count);
				_data.spreadDeg = spreadDeg;
				return this;
			}

			public Builder WithFalloff(float start, float end, float minMul)
			{
				_data.damageFalloffStart = start;
				_data.damageFalloffEnd = end;
				_data.minDamageMultiplier = minMul;
				return this;
			}

			public Builder WithRecoil(float vertical, float horizontal, float recovery)
			{
				_data.recoilVertical = vertical;
				_data.recoilHorizontal = horizontal;
				_data.recoilRecovery = recovery;
				return this;
			}

			public Builder WithKnockback(KnockbackType type, float force, float airborneMul, float hitStop, float slowFactor, float slowDuration)
			{
				_data.knockbackType = type;
				_data.knockbackForce = force;
				_data.airBorneMultiplier = airborneMul;
				_data.hitStopDuration = hitStop;
				_data.hitSlowFactor = slowFactor;
				_data.hitSlowDuration = slowDuration;
				return this;
			}

			public Builder WithADS(float fov, float time, float spreadMul, float movePenalty)
			{
				_data.enableADS = true;
				_data.adsFOV = fov;
				_data.adsTime = time;
				_data.adsSpreadMultiplier = spreadMul;
				_data.adsMoveSpeedPenalty = movePenalty;
				return this;
			}

			public WeaponData Build()
			{
				return _data;
			}
		}

		public static readonly string[] AllWeaponIds = new string[11]
		{
			"AK47", "DESERT", "MP5", "M3", "AWP", "M60", "Knife", "Throwable_Frag", "Throwable_Flash", "Throwable_Smoke",
			"Throwable_Molotov"
		};

		public static WeaponData Create(string id)
		{
			switch (id)
			{
			case "AK47":
				return CreateAk47();
			case "DESERT":
				return CreateDesert();
			case "MP5":
				return CreateMp5();
			case "M3":
				return CreateM3();
			case "AWP":
				return CreateAwp();
			case "M60":
				return CreateM60();
			case "Knife":
				return CreateKnife();
			case "Throwable_Frag":
				return CreateThrowable("Throwable_Frag", "手雷", ThrowableKind.Frag);
			case "Throwable_Flash":
				return CreateThrowable("Throwable_Flash", "闪光弹", ThrowableKind.Flash);
			case "Throwable_Smoke":
				return CreateThrowable("Throwable_Smoke", "疫苗弹", ThrowableKind.Smoke);
			case "Throwable_Molotov":
				return CreateThrowable("Throwable_Molotov", "燃烧瓶", ThrowableKind.Molotov);
			default:
				Debug.LogWarning("[WeaponDefaults] 未找到武器默认配置: " + id + "，回退为 AK47");
				return CreateAk47();
			}
		}

		public static BulletEffectData CreateHitscanEffect()
		{
			BulletEffectData bulletEffectData = ScriptableObject.CreateInstance<BulletEffectData>();
			bulletEffectData.name = "BulletEffect_Hitscan";
			bulletEffectData.isHitscan = true;
			bulletEffectData.bulletSpeed = 100f;
			bulletEffectData.gravityScale = 0f;
			bulletEffectData.projectileRadius = 0.05f;
			bulletEffectData.projectileLifetime = 5f;
			bulletEffectData.impactEffectLifetime = 2f;
			return bulletEffectData;
		}

		public static BulletEffectData CreateProjectileEffect()
		{
			BulletEffectData bulletEffectData = ScriptableObject.CreateInstance<BulletEffectData>();
			bulletEffectData.name = "BulletEffect_Projectile";
			bulletEffectData.isHitscan = false;
			bulletEffectData.bulletSpeed = 70f;
			bulletEffectData.gravityScale = 0.35f;
			bulletEffectData.projectileRadius = 0.06f;
			bulletEffectData.projectileLifetime = 6f;
			bulletEffectData.impactEffectLifetime = 2f;
			return bulletEffectData;
		}

		public static WeaponSkillData CreateSampleAoESkill()
		{
			WeaponSkillData weaponSkillData = ScriptableObject.CreateInstance<WeaponSkillData>();
			weaponSkillData.name = "WeaponSkill_AoEBlast";
			weaponSkillData.hasSkill = true;
			weaponSkillData.skillName = "震荡爆发";
			weaponSkillData.skillDescription = "能量充满后按右键，在前方落点造成范围伤害与击飞。";
			weaponSkillData.energyCost = 100f;
			weaponSkillData.chargeRate = 15f;
			weaponSkillData.initialEnergy = 0f;
			weaponSkillData.skillCooldown = 1.5f;
			weaponSkillData.skillDamage = 600f;
			weaponSkillData.skillRadius = 4.5f;
			weaponSkillData.skillRange = 25f;
			weaponSkillData.skillDuration = 0.5f;
			weaponSkillData.skillEdgeDamageMultiplier = 0.6f;
			weaponSkillData.knockbackType = KnockbackType.Launch;
			weaponSkillData.knockbackForce = 1.5f;
			weaponSkillData.airBorneMultiplier = 2f;
			weaponSkillData.hitStopDuration = 0.08f;
			return weaponSkillData;
		}

		private static WeaponData CreateAk47()
		{
			return NewBase("AK47", "AK47", WeaponKind.Rifle).WithCombat(28f, 10f, 35, 140, 2.2f, FireMode.Auto).WithRecoil(1.7f, 0.45f, 4f).WithKnockback(KnockbackType.Push, 0.5f, 2f, 0f, 0.8f, 0.35f)
				.WithADS(45f, 0.18f, 0.5f, 0.2f)
				.Build();
		}

		private static WeaponData CreateDesert()
		{
			return NewBase("DESERT", "DESERT", WeaponKind.Pistol).WithCombat(80f, 2.5f, 7, 42, 1.8f, FireMode.SemiAuto).WithRecoil(3.2f, 0.35f, 5f).WithKnockback(KnockbackType.Push, 0.32f, 2f, 0.04f, 0.7f, 0.45f)
				.WithADS(38f, 0.15f, 0.35f, 0.2f)
				.Build();
		}

		private static WeaponData CreateMp5()
		{
			return NewBase("MP5", "MP5", WeaponKind.Smg).WithCombat(17f, 13f, 30, 150, 1.9f, FireMode.Auto).WithRecoil(1f, 0.35f, 5.5f).WithKnockback(KnockbackType.Push, 0.27f, 2f, 0f, 0.85f, 0.3f)
				.WithADS(45f, 0.16f, 0.5f, 0.15f)
				.Build();
		}

		private static WeaponData CreateM3()
		{
			return NewBase("M3", "M3", WeaponKind.Shotgun).WithCombat(24f, 1.1f, 7, 28, 2.4f, FireMode.SemiAuto).WithPellets(8, 3.5f).WithFalloff(10f, 25f, 0.3f)
				.WithRecoil(4f, 1f, 3f)
				.WithKnockback(KnockbackType.Launch, 1.2f, 2.6f, 0.08f, 0.55f, 0.6f)
				.WithADS(50f, 0.2f, 0.75f, 0.2f)
				.Build();
		}

		private static WeaponData CreateAwp()
		{
			return NewBase("AWP", "AWP", WeaponKind.Sniper).WithCombat(250f, 0.9f, 10, 30, 3.4f, FireMode.SemiAuto).WithRecoil(5.5f, 0.15f, 2f).WithKnockback(KnockbackType.Launch, 0.75f, 3.2f, 0.05f, 0.6f, 0.7f)
				.WithADS(24f, 0.2f, 0.1f, 0.3f)
				.Build();
		}

		private static WeaponData CreateM60()
		{
			return NewBase("M60", "M60", WeaponKind.Lmg).WithCombat(20f, 8f, 100, 200, 5.5f, FireMode.Auto).WithRecoil(1.9f, 0.7f, 2.8f).WithKnockback(KnockbackType.Push, 0.39f, 2f, 0f, 0.75f, 0.4f)
				.WithADS(42f, 0.25f, 0.5f, 0.3f)
				.Build();
		}

		private static WeaponData CreateKnife()
		{
			WeaponData weaponData = NewBase("Knife", "Knife", WeaponKind.Melee).WithCombat(40f, 1.2f, 0, 0, 0f, FireMode.SemiAuto).WithRecoil(0f, 0f, 6f).WithKnockback(KnockbackType.Push, 0.25f, 2f, 0f, 0.7f, 0.3f)
				.Build();
			weaponData.isMelee = true;
			weaponData.meleeRange = 2f;
			weaponData.enableADS = false;
			weaponData.bulletEffect = null;
			weaponData.skillData = null;
			weaponData.name = "Knife";
			return weaponData;
		}

		private static WeaponData CreateThrowable(string id, string displayName, ThrowableKind kind)
		{
			WeaponData weaponData = NewBase(id, displayName, WeaponKind.Throwable).WithCombat(0f, 1f, 0, 0, 0f, FireMode.SemiAuto).WithRecoil(0f, 0f, 6f).WithKnockback(KnockbackType.None, 0f, 1f, 0f, 1f, 0f)
				.Build();
			weaponData.throwKind = kind;
			weaponData.enableADS = false;
			weaponData.bulletEffect = null;
			weaponData.skillData = null;
			weaponData.name = id;
			return weaponData;
		}

		private static Builder NewBase(string id, string displayName, WeaponKind kind)
		{
			return new Builder(id, displayName, kind);
		}
	}
}
