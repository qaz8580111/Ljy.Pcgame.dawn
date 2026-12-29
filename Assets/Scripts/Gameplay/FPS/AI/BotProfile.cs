namespace Dawn.Gameplay.FPS
{
	public class BotProfile
	{
		public string id;

		public float reactionTime;

		public float aimErrorDeg;

		public float aggression;

		public static BotProfile Get(string profileId)
		{
			if (!(profileId == "dawn_rookie"))
			{
				if (profileId == "dawn_elite")
				{
					return new BotProfile
					{
						id = "dawn_elite",
						reactionTime = 0.15f,
						aimErrorDeg = 1.5f,
						aggression = 1.3f
					};
				}
				return new BotProfile
				{
					id = "dawn_veteran",
					reactionTime = 0.3f,
					aimErrorDeg = 4f,
					aggression = 1f
				};
			}
			return new BotProfile
			{
				id = "dawn_rookie",
				reactionTime = 0.6f,
				aimErrorDeg = 8f,
				aggression = 0.7f
			};
		}
	}
}
