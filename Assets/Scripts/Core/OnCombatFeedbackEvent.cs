namespace Dawn.Core
{
	public class OnCombatFeedbackEvent
	{
		public enum Kind
		{
			Kill,
			Infect,
			Infected,
			Death
		}

		public Kind kind;

		public string text;
	}
}
