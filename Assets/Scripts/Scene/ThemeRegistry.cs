using System.Collections.Generic;
using Dawn.Core;

namespace Dawn.Scene
{
	public static class ThemeRegistry
	{
		private static readonly Dictionary<SceneTheme, ISceneTheme> _themes = new Dictionary<SceneTheme, ISceneTheme>();

		public static void Register(ISceneTheme theme)
		{
			if (!_themes.ContainsKey(theme.ThemeId))
			{
				_themes[theme.ThemeId] = theme;
			}
		}

		public static bool TryGet(SceneTheme id, out ISceneTheme theme)
		{
			return _themes.TryGetValue(id, out theme);
		}

		public static void Clear()
		{
			_themes.Clear();
		}
	}
}
