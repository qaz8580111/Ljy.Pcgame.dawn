using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public sealed class BspLadderVolume : MonoBehaviour
	{
		internal static readonly List<BspLadderVolume> Active = new List<BspLadderVolume>();

		public Vector3 size;

		[Min(0f)]
		public float bottomExtension;

		public bool crouchDismount;

		private void OnEnable()
		{
			Active.Add(this);
		}

		private void OnDisable()
		{
			Active.Remove(this);
		}

		private Vector3 LocalFoot(CharacterController controller)
		{
			return base.transform.InverseTransformPoint(controller.transform.TransformPoint(controller.center - Vector3.up * (controller.height * 0.5f)));
		}

		internal bool AtTop(CharacterController controller)
		{
			return LocalFoot(controller).y >= size.y * 0.5f;
		}

		internal bool TryClimb(CharacterController controller, Vector3 forward, bool attached, float verticalInput)
		{
			Vector3 vector = LocalFoot(controller);
			float num = controller.radius + controller.skinWidth + 0.15f;
			float num2 = size.y * 0.5f;
			float num3 = 0f - num2 - bottomExtension;
			float num4 = ((attached && vector.y >= num2 && verticalInput > 0f) ? ((0f - size.x) * 0.5f - 0.25f) : (size.x * 0.5f));
			float num5 = ((attached && verticalInput > 0f) ? (num2 + 0.95f) : (num2 + 0.08f));
			if (Vector3.Dot(forward, base.transform.right) < -0.5f && vector.x >= num4 && vector.x <= size.x * 0.5f + num && Mathf.Abs(vector.z) <= size.z * 0.5f && vector.y >= num3 - 0.08f && vector.y < num5 && (!(verticalInput < 0f) || !(vector.y <= num3 + 0.06f)))
			{
				if (!attached && !(verticalInput <= 0f))
				{
					return vector.y < num2;
				}
				return true;
			}
			return false;
		}
	}
}
