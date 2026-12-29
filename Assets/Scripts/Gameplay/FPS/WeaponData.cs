using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	[CreateAssetMenu(fileName = "NewWeaponData", menuName = "FPS/Weapon Data")]
	public class WeaponData : ScriptableObject
	{
		[Header("基础信息")]
		public string weaponId;

		public string displayName;

		public WeaponKind weaponKind;

		public ThrowableKind throwKind;

		public GameObject worldPrefab;

		public GameObject viewPrefab;

		public Sprite weaponIcon;

		[TextArea]
		public string description;

		[Header("模型资源覆盖（可选，留空使用武器类型默认路径）")]
		public string viewPrefabResourcePath;

		public string animatorControllerPath;

		public string avatarPath;

		public string gunMeshName;

		public float dropModelLength;

		[Header("战斗属性")]
		public float baseDamage = 25f;

		public float fireRate = 10f;

		public int magazineSize = 30;

		public int maxReserveAmmo = 90;

		public float reloadTime = 2f;

		public FireMode fireMode;

		public int burstCount = 3;

		[Header("近战 / 弹丸")]
		public bool isMelee;

		public float meleeRange = 2f;

		public int pelletCount = 1;

		public float spreadDeg;

		[Header("弹道与精准度")]
		public BallisticType ballisticType;

		public float bulletSpeed = 100f;

		public float gravityScale;

		public float baseSpread;

		public float moveSpread;

		public float recoilVertical = 1.5f;

		public float recoilHorizontal = 0.5f;

		public float recoilRecovery = 6f;

		[Header("伤害衰减与穿透")]
		public float damageFalloffStart = 15f;

		public float damageFalloffEnd = 30f;

		public float minDamageMultiplier = 0.6f;

		public float headshotMultiplier = 2f;

		public float limbMultiplier = 0.6f;

		public int penetrationLevel = 1;

		[Header("开镜（ADS）属性")]
		public bool enableADS = true;

		public float adsFOV = 30f;

		public float adsTime = 0.2f;

		public float adsSpreadMultiplier = 0.2f;

		public float adsMoveSpeedPenalty = 0.5f;

		[Header("生化模式 - 击退系统")]
		public KnockbackType knockbackType = KnockbackType.Push;

		public float knockbackForce = 0.5f;

		public float airBorneMultiplier = 2f;

		public float hitStopDuration;

		public float hitSlowFactor = 1f;

		public float hitSlowDuration;

		[Header("表现与反馈")]
		public AudioClip fireSound;

		public AudioClip reloadSound;

		public GameObject muzzleFlashPrefab;

		public GameObject hitEffectPrefab;

		public CameraShakeData cameraShake;

		[Header("模块化扩展配置")]
		public BulletEffectData bulletEffect;

		public WeaponSkillData skillData;

		public WeaponAttachmentData[] attachments;

		public float FireInterval => 1f / Mathf.Max(fireRate, 0.01f);

		public float EffectiveHeadshotMultiplier
		{
			get
			{
				if (!(headshotMultiplier > 0f))
				{
					return 2f;
				}
				return headshotMultiplier;
			}
		}

		public float EffectiveLimbMultiplier
		{
			get
			{
				if (!(limbMultiplier > 0f))
				{
					return 0.6f;
				}
				return limbMultiplier;
			}
		}
	}
}
