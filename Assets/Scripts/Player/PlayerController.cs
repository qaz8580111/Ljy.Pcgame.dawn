using System;
using Dawn.Core;
using Dawn.Settings;
using Dawn.Story;
using Dawn.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Dawn.Player
{
	[RequireComponent(typeof(CharacterController))]
	public class PlayerController : MonoBehaviour
	{
		[Header("移动参数")]
		[Tooltip("正常行走速度（m/s）")]
		public float walkSpeed = 4f;

		[Tooltip("冲刺速度（m/s）—— 按住 Shift")]
		public float runSpeed = 7f;

		[Tooltip("跳跃力度")]
		public float jumpForce = 5f;

		[Tooltip("重力加速度")]
		public float gravity = -15f;

		[Header("第三人称相机参数")]
		[Tooltip("相机距离角色的距离")]
		public float thirdPersonDistance = 6f;

		[Tooltip("相机高度")]
		public float thirdPersonHeight = 2f;

		[Tooltip("相机跟随平滑系数")]
		public float cameraSmoothTime = 0.15f;

		[Tooltip("相机旋转速度")]
		public float rotationSpeed = 10f;

		[Tooltip("俯仰角限制 —— 防止相机穿到脚下或头顶")]
		public float minPitch = -20f;

		public float maxPitch = 70f;

		[Header("第一人称参数")]
		[Tooltip("相机相对角色位置的偏移（头部）")]
		public Vector3 firstPersonOffset = new Vector3(0f, 1.6f, 0f);

		[Tooltip("鼠标灵敏度基础值 —— 实际灵敏度 = 基础值 × 设置面板的灵敏度系数")]
		public float mouseSensitivity = 0.025f;

		[Header("输入配置")]
		[Tooltip("输入动作资产 —— 留空则用默认路径 Input/PlayerInputActions")]
		public InputActionAsset inputActions;

		[Header("视觉配置")]
		[Tooltip("第一人称时隐藏角色模型 —— 避免看到自己的头")]
		public bool hideBodyInFirstPerson = true;

		private CharacterController _cc;

		private Transform _cameraPivot;

		private Transform _headAnchor;

		private Camera _mainCamera;

		private Renderer[] _bodyRenderers;

		private ViewMode _viewMode;

		private bool _isInputLocked;

		private Vector3 _velocity;

		private float _yaw;

		private float _pitch;

		private PlayerInput _playerInput;

		private InputAction _moveAction;

		private InputAction _lookAction;

		private InputAction _jumpAction;

		private InputAction _runAction;

		private InputAction _interactAction;

		private InputAction _switchViewAction;

		private Vector3 _cameraVelocityRef;

		private Action _unsubViewChange;

		private Action _unsubGameState;

		private Action _unsubDialogueStart;

		private Action _unsubDialogueEnd;

		private Action _unsubNarration;

		public static PlayerController Instance { get; private set; }

		public ViewMode CurrentViewMode => _viewMode;

		private float EffectiveSensitivity
		{
			get
			{
				if (SettingsManager.Current == null)
				{
					return mouseSensitivity;
				}
				return mouseSensitivity * SettingsManager.Current.controls.mouseSensitivity;
			}
		}

		public void SnapYaw(float yaw)
		{
			_yaw = yaw;
		}

		private void Awake()
		{
			Instance = this;
			_cc = GetComponent<CharacterController>();
			_mainCamera = Camera.main;
			_playerInput = GetComponent<PlayerInput>();
			_cameraPivot = new GameObject("CameraPivot").transform;
			_cameraPivot.SetParent(base.transform);
			_cameraPivot.localPosition = Vector3.zero;
			_headAnchor = new GameObject("HeadAnchor").transform;
			_headAnchor.SetParent(base.transform);
			_headAnchor.localPosition = firstPersonOffset;
			_bodyRenderers = GetComponentsInChildren<Renderer>();
			InitInput();
			_viewMode = GameConfig.Instance.defaultViewMode;
			ApplyViewMode();
			Debug.Log(string.Format("[PlayerController] 就绪: 视角={0} 控制相机={1} 出生位={2}", _viewMode, (_mainCamera != null) ? _mainCamera.name : "null", base.transform.position));
		}

		private void OnEnable()
		{
			_unsubViewChange = EventBus.Subscribe<OnViewModeChangedEvent>(OnViewModeChange);
			_unsubGameState = EventBus.Subscribe<OnGamePauseEvent>(OnGamePause);
			_unsubDialogueStart = EventBus.Subscribe<OnDialogueStartEvent>(delegate
			{
				_isInputLocked = true;
			});
			_unsubDialogueEnd = EventBus.Subscribe(delegate(OnNodeEndEvent e)
			{
				if (e.nodeType == NodeType.Dialogue || e.nodeType == NodeType.Cutscene)
				{
					_isInputLocked = false;
				}
			});
			_unsubNarration = EventBus.Subscribe(delegate(OnNodeStartEvent e)
			{
				if (e.nodeType == NodeType.Cutscene)
				{
					_isInputLocked = true;
				}
			});
		}

		private void OnDisable()
		{
			_unsubViewChange?.Invoke();
			_unsubGameState?.Invoke();
			_unsubDialogueStart?.Invoke();
			_unsubDialogueEnd?.Invoke();
			_unsubNarration?.Invoke();
		}

		private void Update()
		{
			if (DocumentPanel.IsOpen)
			{
				return;
			}
			if (_interactAction != null && _interactAction.triggered)
			{
				EventBus.Publish(new OnPlayerInteractEvent());
			}
			if (!_isInputLocked)
			{
				HandleMovement();
				HandleCamera();
				if (GameConfig.Instance.allowViewSwitch && _switchViewAction.triggered)
				{
					ToggleViewMode();
				}
			}
		}

		private void InitInput()
		{
			InputActionAsset inputActionAsset = ((inputActions != null) ? inputActions : ((_playerInput != null) ? _playerInput.actions : null));
			if (inputActionAsset == null)
			{
				inputActionAsset = Resources.Load<InputActionAsset>("Input/PlayerInputActions");
				if (inputActionAsset != null && _playerInput != null)
				{
					_playerInput.actions = inputActionAsset;
					Debug.Log("[PlayerController] 从 Resources 自动加载 InputActions");
				}
			}
			if (inputActionAsset == null)
			{
				inputActionAsset = BuildDefaultInputAsset();
				Debug.Log("[PlayerController] 使用代码内置的默认输入方案（WASD移动/鼠标视角/Space跳/Shift跑/E交互/V切视角）");
			}
			if (inputActionAsset == null)
			{
				Debug.LogError("[PlayerController] InputActionAsset 构建失败");
				base.enabled = false;
				return;
			}
			_moveAction = inputActionAsset.FindAction("Move");
			_lookAction = inputActionAsset.FindAction("Look");
			_jumpAction = inputActionAsset.FindAction("Jump");
			_runAction = inputActionAsset.FindAction("Run");
			_interactAction = inputActionAsset.FindAction("Interact");
			_switchViewAction = inputActionAsset.FindAction("SwitchView");
			if (_moveAction == null)
			{
				Debug.LogWarning("[PlayerController] 输入 Action 没找到，检查 PlayerInputActions 资产里的命名是否为 Move/Look/Jump/Run/Interact/SwitchView");
				return;
			}
			_moveAction.Enable();
			_lookAction?.Enable();
			_jumpAction?.Enable();
			_runAction?.Enable();
			_interactAction?.Enable();
			_switchViewAction?.Enable();
		}

		private InputActionAsset BuildDefaultInputAsset()
		{
			try
			{
				InputActionMap map = new InputActionMap("Player");
				InputAction action = map.AddAction("Move");
				action.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
					.With("Left", "<Keyboard>/a")
					.With("Right", "<Keyboard>/d");
				action.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
					.With("Left", "<Keyboard>/leftArrow")
					.With("Right", "<Keyboard>/rightArrow");
				map.AddAction("Look").AddBinding("<Mouse>/delta");
				map.AddAction("Jump", InputActionType.Button).AddBinding("<Keyboard>/space");
				map.AddAction("Run", InputActionType.Button).AddBinding("<Keyboard>/leftShift");
				map.AddAction("Interact", InputActionType.Button).AddBinding("<Keyboard>/e");
				map.AddAction("SwitchView", InputActionType.Button).AddBinding("<Keyboard>/v");
				InputActionAsset inputActionAsset = ScriptableObject.CreateInstance<InputActionAsset>();
				inputActionAsset.AddActionMap(map);
				return inputActionAsset;
			}
			catch (Exception ex)
			{
				Debug.LogError("[PlayerController] 构建默认输入资产失败：" + ex.Message);
				return null;
			}
		}

		private void HandleMovement()
		{
			Vector2 vector = _moveAction?.ReadValue<Vector2>() ?? Vector2.zero;
			if (vector.sqrMagnitude > 1f)
			{
				vector.Normalize();
			}
			Vector3 forward = _mainCamera.transform.forward;
			forward.y = 0f;
			forward.Normalize();
			Vector3 right = _mainCamera.transform.right;
			right.y = 0f;
			right.Normalize();
			Vector3 vector2 = forward * vector.y + right * vector.x;
			float num = ((_runAction != null && _runAction.inProgress) ? runSpeed : walkSpeed);
			Vector3 vector3 = vector2 * num;
			if (_cc.isGrounded && _velocity.y < 0f)
			{
				_velocity.y = -2f;
			}
			if (_jumpAction != null && _jumpAction.triggered && _cc.isGrounded)
			{
				_velocity.y = jumpForce;
			}
			_velocity.y += gravity * Time.deltaTime;
			MoveSplit(_cc, (vector3 + new Vector3(0f, _velocity.y, 0f)) * Time.deltaTime);
			if (_viewMode == ViewMode.ThirdPerson && vector2.sqrMagnitude > 0.01f)
			{
				Quaternion b = Quaternion.LookRotation(vector2);
				base.transform.rotation = Quaternion.Slerp(base.transform.rotation, b, rotationSpeed * Time.deltaTime);
			}
			else if (_viewMode == ViewMode.FirstPerson)
			{
				Vector3 forward2 = new Vector3(_mainCamera.transform.forward.x, 0f, _mainCamera.transform.forward.z);
				if (forward2.sqrMagnitude > 0.01f)
				{
					base.transform.rotation = Quaternion.LookRotation(forward2);
				}
			}
		}

		private static void MoveSplit(CharacterController cc, Vector3 delta)
		{
			float magnitude = delta.magnitude;
			if (magnitude <= 0.03f)
			{
				cc.Move(delta);
				return;
			}
			int num = Mathf.CeilToInt(magnitude / 0.03f);
			Vector3 motion = delta / num;
			for (int i = 0; i < num; i++)
			{
				cc.Move(motion);
			}
		}

		private void HandleCamera()
		{
			Vector2 vector = _lookAction?.ReadValue<Vector2>() ?? Vector2.zero;
			if (_viewMode == ViewMode.ThirdPerson)
			{
				_yaw += vector.x * EffectiveSensitivity;
				_pitch -= vector.y * EffectiveSensitivity;
				_pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
				_cameraPivot.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
				Vector3 vector2 = _cameraPivot.position + _cameraPivot.forward * thirdPersonDistance;
				vector2 = new Vector3(vector2.x, vector2.y + thirdPersonHeight, vector2.z);
				_mainCamera.transform.position = Vector3.SmoothDamp(_mainCamera.transform.position, vector2, ref _cameraVelocityRef, cameraSmoothTime);
				_mainCamera.transform.LookAt(_cameraPivot.position + Vector3.up * thirdPersonHeight);
			}
			else
			{
				_yaw += vector.x * EffectiveSensitivity;
				_pitch -= vector.y * EffectiveSensitivity;
				_pitch = Mathf.Clamp(_pitch, -89f, 89f);
				_mainCamera.transform.position = _headAnchor.position;
				_mainCamera.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
			}
		}

		public void ToggleViewMode()
		{
			_viewMode = ((_viewMode == ViewMode.FirstPerson) ? ViewMode.ThirdPerson : ViewMode.FirstPerson);
			ApplyViewMode();
			EventBus.Publish(new OnViewModeChangedEvent
			{
				firstPerson = (_viewMode == ViewMode.FirstPerson)
			});
		}

		private void ApplyViewMode()
		{
			if (hideBodyInFirstPerson)
			{
				Renderer[] bodyRenderers = _bodyRenderers;
				for (int i = 0; i < bodyRenderers.Length; i++)
				{
					bodyRenderers[i].enabled = _viewMode != ViewMode.FirstPerson;
				}
			}
			CursorManager.SetGameplayLock(wantLock: true);
		}

		private void OnViewModeChange(OnViewModeChangedEvent e)
		{
			_viewMode = ((!e.firstPerson) ? ViewMode.ThirdPerson : ViewMode.FirstPerson);
			ApplyViewMode();
		}

		private void OnGamePause(OnGamePauseEvent e)
		{
			if (!e.isPaused)
			{
				ApplyViewMode();
			}
		}
	}
}
