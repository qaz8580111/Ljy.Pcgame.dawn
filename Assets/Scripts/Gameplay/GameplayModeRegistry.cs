using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Core
{
	public static class GameplayModeRegistry
	{
		public const string DefaultModeId = "Adventure";

		private static readonly Dictionary<string, Func<IGameplayMode>> _factories = new Dictionary<string, Func<IGameplayMode>>(StringComparer.OrdinalIgnoreCase);

		public static void Register(string modeId, Func<IGameplayMode> factory)
		{
			if (string.IsNullOrEmpty(modeId) || factory == null)
			{
				Debug.LogError("[GameplayModeRegistry] 注册失败：modeId 或 factory 为空");
				return;
			}
			if (_factories.ContainsKey(modeId))
			{
				Debug.LogWarning("[GameplayModeRegistry] 玩法 '" + modeId + "' 重复注册 —— 用新工厂覆盖");
			}
			_factories[modeId] = factory;
			Debug.Log("[GameplayModeRegistry] 玩法模式已注册: " + modeId);
		}

		public static string Normalize(string modeId)
		{
			if (!string.IsNullOrWhiteSpace(modeId))
			{
				return modeId.Trim();
			}
			return "Adventure";
		}

		public static bool Has(string modeId)
		{
			return _factories.ContainsKey(Normalize(modeId));
		}

		public static IGameplayMode Create(string modeId)
		{
			string text = Normalize(modeId);
			if (!_factories.TryGetValue(text, out var value))
			{
				Debug.LogError("[GameplayModeRegistry] 玩法模式 '" + text + "' 未注册 —— 检查对应玩法模块是否存在且已自注册");
				return null;
			}
			IGameplayMode gameplayMode = value();
			if (gameplayMode == null)
			{
				Debug.LogError("[GameplayModeRegistry] 玩法模式 '" + text + "' 的工厂返回 null");
				return null;
			}
			Debug.Log("[GameplayModeRegistry] 创建玩法模式实例: " + text);
			return gameplayMode;
		}

		public static List<string> GetRegisteredModeIds()
		{
			return new List<string>(_factories.Keys);
		}
	}
}
