namespace Dawn.Core
{
	public interface IGameplayMode
	{
		string ModeId { get; }

		void OnEnter(string storyId);

		void OnExit();
	}
}
