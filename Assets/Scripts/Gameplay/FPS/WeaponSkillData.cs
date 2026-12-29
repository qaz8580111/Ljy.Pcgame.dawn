using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	[CreateAssetMenu(fileName = "NewWeaponSkill", menuName = "FPS/Extensions/Weapon Skill")]
	public class WeaponSkillData : ScriptableObject
	{
		[Header("技能开关与能量")]
		public bool hasSkill;

		public string skillName = "武器技能";

		[TextArea]
		public string skillDescription;

		public float energyCost = 100f;

		public float chargeRate = 10f;

		public float initialEnergy;

		public float skillCooldown = 1f;

		[Header("技能行为（通用范围爆发）")]
		public float skillDamage;

		public float skillRadius = 4f;

		public float skillRange = 25f;

		public float skillDuration = 0.5f;

		public float skillEdgeDamageMultiplier = 0.6f;

		[Header("技能击退")]
		public KnockbackType knockbackType = KnockbackType.Launch;

		public float knockbackForce = 1.5f;

		public float airBorneMultiplier = 2f;

		public float hitStopDuration = 0.08f;

		[Header("表现与反馈")]
		public AudioClip skillSound;

		public ParticleSystem skillVFX;

		public GameObject skillVfxPrefab;
	}
}
