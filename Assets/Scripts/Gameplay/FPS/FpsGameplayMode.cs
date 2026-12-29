using Dawn.Core;
using Dawn.UI;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class FpsGameplayMode : GameplayModeBase
	{
		private FpsInput _input;

		public override string ModeId => "FPS";

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void RegisterFpsMode()
		{
			GameplayModeRegistry.Register("FPS", () => new FpsGameplayMode());
		}

		protected override void OnEnterMode()
		{
			_input = new FpsInput();
			FpsInput.BindShared(_input);
			_input.Enable();
			CursorManager.SetGameplayLock(wantLock: true);
			OpenModeHud<FpsHudPanel>();
		}

		protected override void OnExitMode()
		{
			CloseModeHud<FpsHudPanel>();
			FpsSfx.StopCountdown();
			if (_input != null)
			{
				_input.Disable();
				_input.Dispose();
				_input = null;
			}
			FpsInput.BindShared(null);
			BiochemicalMatchBase biochemicalMatchBase = Object.FindObjectOfType<BiochemicalMatchBase>();
			if (biochemicalMatchBase != null)
			{
				Object.Destroy(biochemicalMatchBase.gameObject);
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null)
			{
				Object.Destroy(instance.gameObject);
			}
			BioZCardUI.ForceClose();
			BioZSkillHub.ForceClose();
			BioZLoadoutPanel.ForceClose();
			BioZProgression.ClearPlayerCarry();
			BotNamePool.Reset();
			BioZClimbPoints.Clear();
			ZombieEnemy.ClearBodyPool();
			RoundResultOverlay.ForceHideImmediate();
		}
	}
}
