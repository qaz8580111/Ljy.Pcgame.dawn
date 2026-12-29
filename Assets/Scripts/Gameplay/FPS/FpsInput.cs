using UnityEngine;
using UnityEngine.InputSystem;

namespace Dawn.Gameplay.FPS
{
	public class FpsInput
	{
		private InputActionAsset _asset;

		private InputAction _move;

		private InputAction _look;

		private InputAction _fire;

		private InputAction _ads;

		private InputAction _jump;

		private InputAction _sprint;

		private InputAction _reload;

		private InputAction _pause;

		private InputAction _weaponSelect;

		private bool _weaponSelectPressedCached;

		private bool _weaponSelectHeldPrev;

		private InputAction _levelUp;

		private InputAction _skillAcquire;

		private InputAction _skillEvolve;

		private InputAction _skillPanel;

		private bool _levelUpPressedCached;

		private bool _levelUpHeldPrev;

		private bool _skillAcquirePressedCached;

		private bool _skillAcquireHeldPrev;

		private bool _skillEvolvePressedCached;

		private bool _skillEvolveHeldPrev;

		private bool _skillPanelPressedCached;

		private bool _skillPanelHeldPrev;

		private InputAction _hunterTransform;

		private InputAction _zombieSkillG;

		private bool _hunterTransformPressedCached;

		private bool _hunterTransformHeldPrev;

		private bool _zombieSkillGPressedCached;

		private bool _zombieSkillGHeldPrev;

		private bool _fireHeldPrev;

		private bool _firePressedCached;

		private bool _adsHeldPrev;

		private bool _adsPressedCached;

		private bool _jumpHeldPrev;

		private bool _jumpPressedCached;

		private bool _reloadHeldPrev;

		private bool _reloadPressedCached;

		public static FpsInput Shared { get; private set; }

		public Vector2 MoveVector
		{
			get
			{
				if (_move == null)
				{
					return Vector2.zero;
				}
				return _move.ReadValue<Vector2>();
			}
		}

		public Vector2 LookDelta
		{
			get
			{
				if (_look == null)
				{
					return Vector2.zero;
				}
				return _look.ReadValue<Vector2>();
			}
		}

		public bool FireHeld
		{
			get
			{
				if (_fire != null)
				{
					return _fire.IsPressed();
				}
				return false;
			}
		}

		public bool FirePressed => _firePressedCached;

		public bool AdsHeld
		{
			get
			{
				if (_ads != null)
				{
					return _ads.IsPressed();
				}
				return false;
			}
		}

		public bool AdsPressed => _adsPressedCached;

		public bool JumpPressed => _jumpPressedCached;

		public bool JumpHeld
		{
			get
			{
				if (_jump != null)
				{
					return _jump.IsPressed();
				}
				return false;
			}
		}

		public bool SprintHeld
		{
			get
			{
				if (_sprint != null)
				{
					return _sprint.IsPressed();
				}
				return false;
			}
		}

		public bool ReloadPressed => _reloadPressedCached;

		private bool ReloadPressed2
		{
			get
			{
				if (_reload != null)
				{
					return _reload.IsPressed();
				}
				return false;
			}
		}

		public bool WeaponSelectPressed => _weaponSelectPressedCached;

		private bool WeaponSelectHeld
		{
			get
			{
				if (_weaponSelect != null)
				{
					return _weaponSelect.IsPressed();
				}
				return false;
			}
		}

		public bool LevelUpPressed => _levelUpPressedCached;

		private bool LevelUpHeld
		{
			get
			{
				if (_levelUp != null)
				{
					return _levelUp.IsPressed();
				}
				return false;
			}
		}

		public bool SkillAcquirePressed => _skillAcquirePressedCached;

		public bool SkillAcquireHeld
		{
			get
			{
				if (_skillAcquire != null)
				{
					return _skillAcquire.IsPressed();
				}
				return false;
			}
		}

		public bool SkillEvolvePressed => _skillEvolvePressedCached;

		private bool SkillEvolveHeld
		{
			get
			{
				if (_skillEvolve != null)
				{
					return _skillEvolve.IsPressed();
				}
				return false;
			}
		}

		public bool SkillPanelPressed => _skillPanelPressedCached;

		private bool SkillPanelHeld
		{
			get
			{
				if (_skillPanel != null)
				{
					return _skillPanel.IsPressed();
				}
				return false;
			}
		}

		public bool HunterTransformPressed => _hunterTransformPressedCached;

		private bool HunterTransformHeld
		{
			get
			{
				if (_hunterTransform != null)
				{
					return _hunterTransform.IsPressed();
				}
				return false;
			}
		}

		public bool ZombieSkillGPressed => _zombieSkillGPressedCached;

		private bool ZombieSkillGHeld
		{
			get
			{
				if (_zombieSkillG != null)
				{
					return _zombieSkillG.IsPressed();
				}
				return false;
			}
		}

		public bool PausePressed
		{
			get
			{
				if (_pause != null)
				{
					return _pause.WasPressedThisFrame();
				}
				return false;
			}
		}

		public static void BindShared(FpsInput input)
		{
			Shared = input;
		}

		public FpsInput()
		{
			_asset = ScriptableObject.CreateInstance<InputActionAsset>();
			InputActionMap map = new InputActionMap("Fps");
			_asset.AddActionMap(map);
			_move = map.AddAction("Move");
			_move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
				.With("Left", "<Keyboard>/a")
				.With("Right", "<Keyboard>/d");
			_look = map.AddAction("Look");
			_look.AddBinding("<Mouse>/delta");
			_fire = map.AddAction("Fire", InputActionType.Button);
			_fire.AddBinding("<Mouse>/leftButton");
			_ads = map.AddAction("ADS", InputActionType.Button);
			_ads.AddBinding("<Mouse>/rightButton");
			_jump = map.AddAction("Jump", InputActionType.Button);
			_jump.AddBinding("<Keyboard>/space");
			_sprint = map.AddAction("Sprint", InputActionType.Button);
			_sprint.AddBinding("<Keyboard>/leftShift");
			_reload = map.AddAction("Reload", InputActionType.Button);
			_reload.AddBinding("<Keyboard>/r");
			_pause = map.AddAction("Pause", InputActionType.Button);
			_pause.AddBinding("<Keyboard>/escape");
			_weaponSelect = map.AddAction("WeaponSelect", InputActionType.Button);
			_weaponSelect.AddBinding("<Keyboard>/b");
			_levelUp = map.AddAction("LevelUp", InputActionType.Button);
			_levelUp.AddBinding("<Keyboard>/u");
			_skillAcquire = map.AddAction("SkillAcquire", InputActionType.Button);
			_skillAcquire.AddBinding("<Keyboard>/5");
			_skillEvolve = map.AddAction("SkillEvolve", InputActionType.Button);
			_skillEvolve.AddBinding("<Keyboard>/p");
			_skillPanel = map.AddAction("SkillPanel", InputActionType.Button);
			_skillPanel.AddBinding("<Keyboard>/o");
			_hunterTransform = map.AddAction("HunterTransform", InputActionType.Button);
			_hunterTransform.AddBinding("<Keyboard>/e");
			_zombieSkillG = map.AddAction("ZombieSkillG", InputActionType.Button);
			_zombieSkillG.AddBinding("<Keyboard>/g");
		}

		public void Enable()
		{
			if (_asset != null && !_asset.enabled)
			{
				_asset.Enable();
			}
		}

		public void Disable()
		{
			if (_asset != null && _asset.enabled)
			{
				_asset.Disable();
			}
		}

		public void Dispose()
		{
			if (_asset != null)
			{
				_asset.Disable();
				Object.Destroy(_asset);
				_asset = null;
			}
		}

		public void Update()
		{
			_firePressedCached = RefreshEdge(FireHeld, ref _fireHeldPrev);
			_adsPressedCached = RefreshEdge(AdsHeld, ref _adsHeldPrev);
			_jumpPressedCached = RefreshEdge(JumpHeld, ref _jumpHeldPrev);
			_reloadPressedCached = RefreshEdge(ReloadPressed2, ref _reloadHeldPrev);
			_weaponSelectPressedCached = RefreshEdge(WeaponSelectHeld, ref _weaponSelectHeldPrev);
			_levelUpPressedCached = RefreshEdge(LevelUpHeld, ref _levelUpHeldPrev);
			_skillAcquirePressedCached = RefreshEdge(SkillAcquireHeld, ref _skillAcquireHeldPrev);
			_skillEvolvePressedCached = RefreshEdge(SkillEvolveHeld, ref _skillEvolveHeldPrev);
			_skillPanelPressedCached = RefreshEdge(SkillPanelHeld, ref _skillPanelHeldPrev);
			_hunterTransformPressedCached = RefreshEdge(HunterTransformHeld, ref _hunterTransformHeldPrev);
			_zombieSkillGPressedCached = RefreshEdge(ZombieSkillGHeld, ref _zombieSkillGHeldPrev);
		}

		private static bool RefreshEdge(bool heldNow, ref bool heldPrev)
		{
			bool result = heldNow && !heldPrev;
			heldPrev = heldNow;
			return result;
		}
	}
}
