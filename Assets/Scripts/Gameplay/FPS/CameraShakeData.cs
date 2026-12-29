using System;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	[Serializable]
	public class CameraShakeData
	{
		[Tooltip("震动持续时间（秒）")]
		public float duration = 0.2f;

		[Tooltip("震动幅度（度）")]
		public float magnitude = 0.1f;
	}
}
