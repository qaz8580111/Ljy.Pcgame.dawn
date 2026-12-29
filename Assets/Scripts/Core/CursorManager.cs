using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Core
{
	public static class CursorManager
	{
		private static readonly HashSet<object> _unlockHolders = new HashSet<object>();

		private static bool _gameplayLockRequested;

		private static CursorManagerRunner _runner;

		private static bool _hasApplied;

		private static CursorLockMode _lastLockState;

		private static bool _lastVisible;

		public static bool GameplayLockRequested => _gameplayLockRequested;

		public static int UnlockHolderCount => _unlockHolders.Count;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void Bootstrap()
		{
			if (!(_runner != null))
			{
				_hasApplied = false;
				_gameplayLockRequested = false;
				_unlockHolders.Clear();
				GameObject gameObject = new GameObject("[CursorManager]");
				_runner = gameObject.AddComponent<CursorManagerRunner>();
				Object.DontDestroyOnLoad(gameObject);
			}
		}

		public static void SetGameplayLock(bool wantLock)
		{
			_gameplayLockRequested = wantLock;
			ApplyNow();
		}

		public static void PushUnlock(object owner)
		{
			if (owner != null)
			{
				_unlockHolders.Add(owner);
				ApplyNow();
			}
		}

		public static void PopUnlock(object owner)
		{
			if (owner != null)
			{
				_unlockHolders.Remove(owner);
				ApplyNow();
			}
		}

		public static void ReleaseAllUnlockRequests()
		{
			_unlockHolders.Clear();
			ApplyNow();
		}

		public static void ResetToMenu()
		{
			_gameplayLockRequested = false;
			_unlockHolders.Clear();
			ApplyNow();
		}

		internal static void Tick()
		{
			PruneDeadHolders();
			ApplyNow();
		}

		public static void ApplyNow()
		{
			if (CanControlCursor())
			{
				bool num = _gameplayLockRequested && _unlockHolders.Count == 0;
				CursorLockMode cursorLockMode = (num ? CursorLockMode.Locked : CursorLockMode.None);
				bool flag = !num;
				if (!_hasApplied || _lastLockState != cursorLockMode || _lastVisible != flag || Cursor.lockState != cursorLockMode || Cursor.visible != flag)
				{
					Cursor.lockState = cursorLockMode;
					Cursor.visible = flag;
					_lastLockState = cursorLockMode;
					_lastVisible = flag;
					_hasApplied = true;
				}
			}
		}

		private static void PruneDeadHolders()
		{
			if (_unlockHolders.Count != 0)
			{
				_unlockHolders.RemoveWhere(IsDeadOwner);
			}
		}

		private static bool IsDeadOwner(object owner)
		{
			if (owner == null)
			{
				return true;
			}
			Object @object = owner as Object;
			if ((object)@object != null)
			{
				return @object == null;
			}
			return false;
		}

		private static bool CanControlCursor()
		{
			return Application.isFocused;
		}
	}
}
