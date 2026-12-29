using System;
using Dawn.Player;
using Dawn.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Dawn.Core
{
	public abstract class GameplayModeBase : IGameplayMode
	{
		public abstract string ModeId { get; }

		protected string CurrentStoryId { get; private set; }

		public void OnEnter(string storyId)
		{
			CurrentStoryId = storyId;
			ResetGlobalState();
			OnEnterMode();
			Debug.Log("[" + ModeId + "Mode] 进入（故事: " + storyId + "）");
		}

		public void OnExit()
		{
			OnExitMode();
			CleanupGlobalState();
			CurrentStoryId = null;
			Debug.Log("[" + ModeId + "Mode] 已退出");
		}

		protected virtual void OnEnterMode()
		{
		}

		protected virtual void OnExitMode()
		{
		}

		protected virtual void ResetGlobalState()
		{
			Time.timeScale = 1f;
			CursorManager.ReleaseAllUnlockRequests();
		}

		protected virtual void CleanupGlobalState()
		{
			Time.timeScale = 1f;
			CursorManager.SetGameplayLock(wantLock: false);
			CursorManager.ReleaseAllUnlockRequests();
			if (PlayerController.Instance != null)
			{
				UnityEngine.Object.Destroy(PlayerController.Instance.gameObject);
				Debug.Log("[" + ModeId + "Mode] 已销毁残留玩家对象");
			}
		}

		protected static void EnableActionMaps(InputActionAsset asset, params string[] mapNames)
		{
			if (asset == null)
			{
				Debug.LogWarning("[GameplayModeBase] 输入资产为空，ActionMap 切换跳过");
				return;
			}
			foreach (InputActionMap actionMap in asset.actionMaps)
			{
				bool flag = Array.IndexOf(mapNames, actionMap.name) >= 0;
				if (flag && !actionMap.enabled)
				{
					actionMap.Enable();
				}
				else if (!flag && actionMap.enabled)
				{
					actionMap.Disable();
				}
			}
		}

		protected static void DisableActionMaps(InputActionAsset asset, params string[] mapNames)
		{
			if (asset == null)
			{
				return;
			}
			foreach (string nameOrId in mapNames)
			{
				InputActionMap inputActionMap = asset.FindActionMap(nameOrId);
				if (inputActionMap != null && inputActionMap.enabled)
				{
					inputActionMap.Disable();
				}
			}
		}

		protected void OpenModeHud<T>() where T : UIPanel
		{
			if (UIManager.Instance == null)
			{
				Debug.LogWarning("[" + ModeId + "Mode] UIManager 不存在，HUD '" + typeof(T).Name + "' 无法打开");
			}
			else
			{
				UIManager.Instance.OpenPanel<T>();
			}
		}

		protected void CloseModeHud<T>() where T : UIPanel
		{
			if (!(UIManager.Instance == null))
			{
				T panel = UIManager.Instance.GetPanel<T>();
				if ((UnityEngine.Object)panel != (UnityEngine.Object)null && panel.IsOpen)
				{
					panel.Hide();
				}
			}
		}
	}
}
