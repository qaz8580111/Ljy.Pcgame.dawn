using System;
using UnityEngine;

namespace Dawn.Settings
{
	[Serializable]
	public class VideoSettings
	{
		public int resolutionWidth;

		public int resolutionHeight;

		public FullScreenMode fullScreenMode = FullScreenMode.FullScreenWindow;

		public int targetFrameRate = 60;

		public bool vSync = true;

		public float renderScale = 1f;

		public QualityTier qualityTier = QualityTier.High;

		public bool hdr = true;

		public bool antiAliasing = true;

		public bool motionBlur;

		public bool chromaticAberration;
	}
}
