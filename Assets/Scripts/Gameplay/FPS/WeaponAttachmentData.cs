using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	[CreateAssetMenu(fileName = "NewWeaponAttachment", menuName = "FPS/Extensions/Attachment")]
	public class WeaponAttachmentData : ScriptableObject
	{
		public string attachmentId;

		public string displayName;

		[TextArea]
		public string description;

		[Header("属性倍率（1 = 不改变）")]
		public float damageMultiplier = 1f;

		public float fireRateMultiplier = 1f;

		public float spreadMultiplier = 1f;

		public float recoilMultiplier = 1f;

		public float reloadSpeedMultiplier = 1f;

		public float magazineMultiplier = 1f;

		public float reserveMultiplier = 1f;
	}
}
