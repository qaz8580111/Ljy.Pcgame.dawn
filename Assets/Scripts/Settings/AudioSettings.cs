using System;

namespace Dawn.Settings
{
	[Serializable]
	public class AudioSettings
	{
		public float masterVolume = 1f;

		public float musicVolume = 0.7f;

		public float sfxVolume = 1f;

		public float voiceVolume = 1f;

		public float ambientVolume = 0.8f;

		public bool masterMuted;

		public bool bgmLoop = true;
	}
}
