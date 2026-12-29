using Dawn.Core;

namespace Dawn.Scene
{
	public interface ISceneTheme
	{
		SceneTheme ThemeId { get; }

		string[] RequiredSceneTags { get; }

		void OnSceneEntered();

		void OnSceneExited();
	}
}
