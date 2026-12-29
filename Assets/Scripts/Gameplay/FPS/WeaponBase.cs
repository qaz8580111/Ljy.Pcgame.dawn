using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class WeaponBase
	{
		private float _attachDamageMul = 1f;

		private float _attachFireRateMul = 1f;

		private float _attachSpreadMul = 1f;

		private float _attachRecoilMul = 1f;

		private float _attachReloadSpeedMul = 1f;

		private float _attachMagMul = 1f;

		private float _attachReserveMul = 1f;

		private int _baseMagSize;

		private int _runtimeMagSizeOverride = -1;

		public bool InfiniteReserve;

		public bool InfiniteMagazine;

		public int ReserveAmmo;

		public int ReserveMax;

		public int CurrentAmmo;

		public bool IsReloading;

		public float ReloadTimer;

		private float _skillEnergy;

		private float _skillCooldownRemaining;

		public const float ShellReloadSeconds = 0.35f;

		public WeaponData Data { get; private set; }

		public string WeaponId => Data.weaponId;

		public string Name
		{
			get
			{
				if (string.IsNullOrEmpty(Data.displayName))
				{
					if (string.IsNullOrEmpty(Data.weaponId))
					{
						return Data.name;
					}
					return Data.weaponId;
				}
				return Data.displayName;
			}
		}

		public WeaponKind Kind => Data.weaponKind;

		public float Damage => Mathf.Max(0f, Data.baseDamage * _attachDamageMul);

		public float FireRate => Mathf.Max(0.01f, Data.fireRate * _attachFireRateMul);

		public int MagSize
		{
			get
			{
				if (_runtimeMagSizeOverride < 0)
				{
					return _baseMagSize;
				}
				return _runtimeMagSizeOverride;
			}
			set
			{
				_runtimeMagSizeOverride = Mathf.Max(0, value);
			}
		}

		public float ReloadTime => Mathf.Max(0f, Data.reloadTime / Mathf.Max(0.01f, _attachReloadSpeedMul));

		public bool IsMelee => Data.isMelee;

		public float MeleeRange => Data.meleeRange;

		public int PelletCount => Mathf.Max(1, Data.pelletCount);

		public float SpreadDeg => Data.spreadDeg * _attachSpreadMul;

		public float FalloffStart => Data.damageFalloffStart;

		public float FalloffEnd => Data.damageFalloffEnd;

		public float FalloffMinMul => Data.minDamageMultiplier;

		public float Knockback => Data.knockbackForce;

		public float RecoilVertical => Data.recoilVertical * _attachRecoilMul;

		public float RecoilHorizontal => Data.recoilHorizontal * _attachRecoilMul;

		public float RecoilRecovery => Data.recoilRecovery;

		public ThrowableKind ThrowKind => Data.throwKind;

		public FireMode FireMode => Data.fireMode;

		public int BurstCount => Mathf.Max(1, Data.burstCount);

		public bool IsProjectile
		{
			get
			{
				if (!IsMelee)
				{
					if (Data.ballisticType != BallisticType.Projectile)
					{
						if (Data.bulletEffect != null)
						{
							return !Data.bulletEffect.isHitscan;
						}
						return false;
					}
					return true;
				}
				return false;
			}
		}

		public float ProjectileSpeed
		{
			get
			{
				if (Data.bulletEffect != null && Data.bulletEffect.bulletSpeed > 0f)
				{
					return Data.bulletEffect.bulletSpeed;
				}
				return Mathf.Max(1f, Data.bulletSpeed);
			}
		}

		public float ProjectileGravityScale
		{
			get
			{
				if (!(Data.bulletEffect != null))
				{
					return Data.gravityScale;
				}
				return Data.bulletEffect.gravityScale;
			}
		}

		public AudioClip FireSound => Data.fireSound;

		public AudioClip ReloadSound => Data.reloadSound;

		public GameObject MuzzleFlashPrefab => Data.muzzleFlashPrefab;

		public GameObject HitEffectPrefab => Data.hitEffectPrefab;

		public int BaseReserveMax { get; private set; }

		public float SkillEnergy => _skillEnergy;

		public bool HasSkill
		{
			get
			{
				if (Data.skillData != null)
				{
					return Data.skillData.hasSkill;
				}
				return false;
			}
		}

		public WeaponSkillData SkillData => Data.skillData;

		public bool CanShoot
		{
			get
			{
				if (IsMelee || ((!InfiniteMagazine) ? (CurrentAmmo > 0) : (InfiniteReserve || ReserveAmmo > 0)))
				{
					if (IsReloading)
					{
						return CanFireWhileReloading;
					}
					return true;
				}
				return false;
			}
		}

		public bool UsesShellReload => Kind == WeaponKind.Shotgun;

		public bool CanFireWhileReloading
		{
			get
			{
				if (UsesShellReload)
				{
					return CurrentAmmo > 0;
				}
				return false;
			}
		}

		public bool CanUseSkill
		{
			get
			{
				if (HasSkill && _skillEnergy >= Mathf.Max(1f, SkillData.energyCost) - 0.001f)
				{
					return _skillCooldownRemaining <= 0f;
				}
				return false;
			}
		}

		public float SkillEnergyNormalized
		{
			get
			{
				if (!HasSkill)
				{
					return 0f;
				}
				return Mathf.Clamp01(_skillEnergy / Mathf.Max(1f, SkillData.energyCost));
			}
		}

		public WeaponBase(WeaponData data, int initialAmmo = -1)
		{
			Data = ((data != null) ? data : WeaponDefaults.Create("AK47"));
			ResolveAttachments();
			int num = Mathf.Max(0, Data.magazineSize);
			_baseMagSize = ((Data.isMelee || Data.weaponKind == WeaponKind.Throwable) ? num : Mathf.Max(1, Mathf.RoundToInt((float)num * _attachMagMul)));
			BaseReserveMax = Mathf.Max(0, Mathf.RoundToInt((float)Mathf.Max(0, Data.maxReserveAmmo) * _attachReserveMul));
			ReserveMax = BaseReserveMax;
			ReserveAmmo = ReserveMax;
			CurrentAmmo = ((initialAmmo >= 0) ? Mathf.Max(0, initialAmmo) : ((!Data.isMelee) ? _baseMagSize : 0));
			ReloadTimer = 0f;
			IsReloading = false;
			SkillReset();
		}

		public WeaponBase(string name, float damage, float fireRate, int magSize, int reserveAmmo, float reloadTime, bool isMelee = false, float meleeRange = 0f, WeaponKind kind = WeaponKind.Rifle, int pelletCount = 1, float spreadDeg = 0f, float falloffStart = 0f, float falloffEnd = 0f, float falloffMinMul = 1f, ThrowableKind throwKind = ThrowableKind.Frag, float knockback = 0f, float recoilVertical = 0f, float recoilHorizontal = 0f, float recoilRecovery = 6f)
		{
			WeaponData weaponData = ScriptableObject.CreateInstance<WeaponData>();
			weaponData.name = name;
			weaponData.weaponId = "runtime_" + name;
			weaponData.displayName = name;
			weaponData.weaponKind = kind;
			weaponData.throwKind = throwKind;
			weaponData.baseDamage = damage;
			weaponData.fireRate = fireRate;
			weaponData.magazineSize = magSize;
			weaponData.maxReserveAmmo = reserveAmmo;
			weaponData.reloadTime = reloadTime;
			weaponData.fireMode = FireMode.Auto;
			weaponData.burstCount = 3;
			weaponData.isMelee = isMelee;
			weaponData.meleeRange = meleeRange;
			weaponData.pelletCount = pelletCount;
			weaponData.spreadDeg = spreadDeg;
			weaponData.damageFalloffStart = falloffStart;
			weaponData.damageFalloffEnd = falloffEnd;
			weaponData.minDamageMultiplier = falloffMinMul;
			weaponData.headshotMultiplier = 2f;
			weaponData.limbMultiplier = 0.6f;
			weaponData.recoilVertical = recoilVertical;
			weaponData.recoilHorizontal = recoilHorizontal;
			weaponData.recoilRecovery = recoilRecovery;
			weaponData.knockbackType = ((knockback > 0f) ? KnockbackType.Push : KnockbackType.None);
			weaponData.knockbackForce = knockback * 0.45f;
			weaponData.airBorneMultiplier = 2f;
			weaponData.hitStopDuration = 0f;
			weaponData.hitSlowFactor = 1f;
			weaponData.hitSlowDuration = 0f;
			weaponData.enableADS = false;
			Data = weaponData;
			ResolveAttachments();
			_baseMagSize = Mathf.Max(0, magSize);
			BaseReserveMax = Mathf.Max(0, reserveAmmo);
			ReserveMax = BaseReserveMax;
			ReserveAmmo = ReserveMax;
			CurrentAmmo = ((!isMelee) ? Mathf.Max(0, magSize) : 0);
			ReloadTimer = 0f;
			IsReloading = false;
			SkillReset();
		}

		private void ResolveAttachments()
		{
			_attachDamageMul = (_attachFireRateMul = (_attachSpreadMul = (_attachRecoilMul = 1f)));
			_attachReloadSpeedMul = (_attachMagMul = (_attachReserveMul = 1f));
			if (Data == null || Data.attachments == null)
			{
				return;
			}
			for (int i = 0; i < Data.attachments.Length; i++)
			{
				WeaponAttachmentData weaponAttachmentData = Data.attachments[i];
				if (!(weaponAttachmentData == null))
				{
					_attachDamageMul *= Mathf.Max(0f, weaponAttachmentData.damageMultiplier);
					_attachFireRateMul *= Mathf.Max(0.01f, weaponAttachmentData.fireRateMultiplier);
					_attachSpreadMul *= Mathf.Max(0f, weaponAttachmentData.spreadMultiplier);
					_attachRecoilMul *= Mathf.Max(0f, weaponAttachmentData.recoilMultiplier);
					_attachReloadSpeedMul *= Mathf.Max(0.01f, weaponAttachmentData.reloadSpeedMultiplier);
					_attachMagMul *= Mathf.Max(0.01f, weaponAttachmentData.magazineMultiplier);
					_attachReserveMul *= Mathf.Max(0f, weaponAttachmentData.reserveMultiplier);
				}
			}
		}

		public float FalloffMul(float dist)
		{
			float damageFalloffStart = Data.damageFalloffStart;
			if (damageFalloffStart <= 0f || dist <= damageFalloffStart)
			{
				return 1f;
			}
			float num = Mathf.Max(Data.damageFalloffEnd, damageFalloffStart + 0.01f);
			if (dist >= num)
			{
				return Data.minDamageMultiplier;
			}
			float t = (dist - damageFalloffStart) / (num - damageFalloffStart);
			return Mathf.Lerp(1f, Data.minDamageMultiplier, t);
		}

		public void ConsumeShot()
		{
			if (IsMelee)
			{
				return;
			}
			if (InfiniteMagazine)
			{
				CurrentAmmo = 1;
				if (!InfiniteReserve && ReserveAmmo > 0)
				{
					ReserveAmmo--;
				}
			}
			else if (CurrentAmmo > 0)
			{
				CurrentAmmo--;
			}
		}

		public void ApplyInfiniteMagazine(bool on)
		{
			if (!IsMelee && Kind != WeaponKind.Throwable)
			{
				InfiniteMagazine = on;
				if (on)
				{
					CurrentAmmo = 1;
					IsReloading = false;
					ReloadTimer = 0f;
				}
			}
		}

		public void ApplyReserveBonus(float bonus)
		{
			if (!IsMelee && Kind != WeaponKind.Throwable)
			{
				bonus = Mathf.Clamp01(bonus);
				InfiniteReserve = bonus >= 0.9999f;
				int num = Mathf.CeilToInt((float)BaseReserveMax * (1f + bonus));
				if (num > ReserveMax)
				{
					ReserveAmmo += num - ReserveMax;
				}
				ReserveMax = num;
				if (ReserveAmmo > ReserveMax)
				{
					ReserveAmmo = ReserveMax;
				}
				if (ReserveAmmo < 0)
				{
					ReserveAmmo = 0;
				}
			}
		}

		public bool TryStartReload()
		{
			if (IsMelee || InfiniteMagazine || IsReloading || CurrentAmmo >= MagSize)
			{
				return false;
			}
			if (!InfiniteReserve && ReserveAmmo <= 0)
			{
				return false;
			}
			IsReloading = true;
			ReloadTimer = (UsesShellReload ? 0.35f : ReloadTime);
			return true;
		}

		public void FinishReloadInstant()
		{
			if (IsMelee)
			{
				return;
			}
			int num = MagSize - CurrentAmmo;
			if (num > 0)
			{
				int num2 = (InfiniteReserve ? num : Mathf.Min(num, ReserveAmmo));
				CurrentAmmo += num2;
				if (!InfiniteReserve)
				{
					ReserveAmmo -= num2;
				}
			}
			IsReloading = false;
			ReloadTimer = 0f;
		}

		public void CancelReload()
		{
			IsReloading = false;
			ReloadTimer = 0f;
		}

		public bool TickReload(float dt)
		{
			if (!IsReloading)
			{
				return false;
			}
			if (UsesShellReload)
			{
				ReloadTimer -= dt;
				if (ReloadTimer > 0f)
				{
					return false;
				}
				if (CurrentAmmo >= MagSize || (!InfiniteReserve && ReserveAmmo <= 0))
				{
					IsReloading = false;
					return false;
				}
				CurrentAmmo++;
				if (!InfiniteReserve)
				{
					ReserveAmmo--;
				}
				if (CurrentAmmo >= MagSize || (!InfiniteReserve && ReserveAmmo <= 0))
				{
					IsReloading = false;
					return true;
				}
				ReloadTimer += 0.35f;
				return true;
			}
			ReloadTimer -= dt;
			if (ReloadTimer > 0f)
			{
				return false;
			}
			IsReloading = false;
			int num = MagSize - CurrentAmmo;
			int num2 = (InfiniteReserve ? num : Mathf.Min(num, ReserveAmmo));
			CurrentAmmo += num2;
			if (!InfiniteReserve)
			{
				ReserveAmmo -= num2;
			}
			return true;
		}

		private void SkillReset()
		{
			WeaponSkillData weaponSkillData = ((Data != null) ? Data.skillData : null);
			if (weaponSkillData != null && weaponSkillData.hasSkill)
			{
				_skillEnergy = Mathf.Clamp(weaponSkillData.initialEnergy, 0f, Mathf.Max(1f, weaponSkillData.energyCost));
			}
			else
			{
				_skillEnergy = 0f;
			}
			_skillCooldownRemaining = 0f;
		}

		public void TickSkillEnergy(float dt)
		{
			if (HasSkill && !(dt <= 0f))
			{
				if (_skillCooldownRemaining > 0f)
				{
					_skillCooldownRemaining = Mathf.Max(0f, _skillCooldownRemaining - dt);
				}
				float a = Mathf.Max(1f, SkillData.energyCost);
				_skillEnergy = Mathf.Min(a, _skillEnergy + Mathf.Max(0f, SkillData.chargeRate) * dt);
			}
		}

		public bool ConsumeSkillEnergy()
		{
			if (!CanUseSkill)
			{
				return false;
			}
			_skillEnergy = 0f;
			_skillCooldownRemaining = Mathf.Max(0f, SkillData.skillCooldown);
			return true;
		}
	}
}
