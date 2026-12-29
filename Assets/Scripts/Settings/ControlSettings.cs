using System;
using Dawn.Core;
using UnityEngine;

namespace Dawn.Settings
{
	[Serializable]
	public class ControlSettings
	{
		[Header("键鼠")]
		public float mouseSensitivity = 10f;

		public bool invertMouseY;

		public bool invertMouseX;

		public float aimSensitivityScale = 0.5f;

		[Header("手柄")]
		public float gamepadSensitivity = 1f;

		public float gamepadDeadZone = 0.25f;

		public bool invertGamepadY;

		public bool hapticsEnabled = true;

		public float hapticsIntensity = 0.7f;

		[Header("操作模式")]
		public ViewMode defaultViewMode = ViewMode.ThirdPerson;

		public bool allowViewSwitch = true;

		public RunMode runMode;

		public bool touchControls;
	}
}
