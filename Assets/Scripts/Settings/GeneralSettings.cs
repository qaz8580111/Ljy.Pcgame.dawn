using System;
using UnityEngine;

namespace Dawn.Settings
{
	[Serializable]
	public class GeneralSettings
	{
		[Header("生化战回合")]
		public int dawnRoundCount = 9;

		[Header("界面")]
		public float uiScale = 1f;

		public float fontScale = 1f;

		public SubtitleSize subtitleSize = SubtitleSize.Medium;

		[Header("语言")]
		public string languageCode = "zh-CN";

		[Header("辅助功能")]
		public ColorBlindMode colorBlindMode;

		public bool subtitlesEnabled = true;

		public bool subtitleBackground = true;

		public float screenShakeIntensity = 0.8f;

		public float dizzinessIntensity = 0.5f;

		public bool autoSkipReadDialogue;

		[Header("其他")]
		public bool autoContinue = true;

		public bool playMenuMusic = true;

		public bool showFPS;
	}
}
