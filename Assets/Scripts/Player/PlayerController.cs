/**
 * PlayerController.cs
 * ------------------------------------------------------
 * 玩家控制器 —— 支持第一/第三人称切换
 *
 * 设计思路：
 *   - CharacterController 做移动 + 碰撞，不用 Rigidbody（避免物理抖动）
 *   - 第三人称：相机在角色背后跟随，角色朝向跟随相机旋转 → WASD 永远是"相对相机方向"
 *   - 第一人称：相机在角色头部，只转相机不转角色（角色保持向前）
 *   - 状态锁定：对话/旁白期间禁用移动输入
 *
 * 依赖：
 *   - Unity Input System（PlayerInput 组件或 InputAction）
 *   - Cinemachine（第三人称相机跟随）
 *   - CharacterController（Unity 内置）
 *
 * Inspector 参数集中在最上方 —— 方便调手感
 */

using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using Dawn.Core;
using Dawn.Settings;
using Dawn.Story;
using Dawn.UI;

namespace Dawn.Player
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        // ================================================================
        // 单例 —— InputProvider 等模块需要引用
        // ================================================================
        public static PlayerController Instance { get; private set; }

        /// <summary>当前视角 —— 第一/第三人称</summary>
        public ViewMode CurrentViewMode => _viewMode;

        /// <summary>
        /// 强制同步相机水平角 —— 三幕连续空间的区域传送器（ZoneTeleporter）与
        /// SceneManager 的 spawn 落位在瞬移玩家后调用，让视角立即对准叙事朝向。
        /// _yaw 是私有状态且鼠标 Look 每帧累加它 —— 不暴露此方法的话，
        /// 传送后玩家仍保持传送前的朝向（第一/第三人称共用）
        /// </summary>
        public void SnapYaw(float yaw)
        {
            _yaw = yaw;
        }

        // ================================================================
        // Inspector 参数 —— 集中配置手感
        // ================================================================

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
        public Vector3 firstPersonOffset = new Vector3(0, 1.6f, 0);
        [Tooltip("鼠标灵敏度基础值 —— 实际灵敏度 = 基础值 × 设置面板的灵敏度系数")]
        public float mouseSensitivity = 0.025f;

        /// <summary>
        /// 实际生效的灵敏度 —— 读取 SettingsManager 的灵敏度设置（滑条 1~20，默认 10），
        /// 乘以基础值 0.025 折算成"度/像素"。默认实际 0.25°/px 与旧版（0.1×2.5）手感一致，
        /// 重标定只为把 10 放到滑条正中间（2026-11 灵敏度区间改造）。设置面板调灵敏度立即生效。
        /// SettingsManager 缺失时回退为基础值本身（×1）
        /// </summary>
        private float EffectiveSensitivity =>
            SettingsManager.Current != null
                ? mouseSensitivity * SettingsManager.Current.controls.mouseSensitivity
                : mouseSensitivity;

        [Header("输入配置")]
        [Tooltip("输入动作资产 —— 留空则用默认路径 Input/PlayerInputActions")]
        public InputActionAsset inputActions;

        [Header("视觉配置")]
        [Tooltip("第一人称时隐藏角色模型 —— 避免看到自己的头")]
        public bool hideBodyInFirstPerson = true;

        // ================================================================
        // 组件引用 —— Awake 里缓存，避免每帧 GetComponent
        // ================================================================
        private CharacterController _cc;
        private Transform _cameraPivot;       // 第三人称：相机跟随的枢轴点
        private Transform _headAnchor;        // 第一人称：相机挂载点（角色头部）
        private Camera _mainCamera;
        private Renderer[] _bodyRenderers;    // 角色身上所有 MeshRenderer —— 第一人称时隐藏

        // ================================================================
        // 运行时状态
        // ================================================================
        private ViewMode _viewMode;           // 当前视角
        private bool _isInputLocked;          // 是否被剧情锁定（对话/过场）
        private Vector3 _velocity;            // 垂直速度（重力/跳跃用）
        private float _yaw;                   // 相机水平角
        private float _pitch;                 // 相机俯仰角

        // 输入 —— 用 PlayerInput 组件或手动 InputAction
        private PlayerInput _playerInput;
        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _jumpAction;
        private InputAction _runAction;
        private InputAction _interactAction;
        private InputAction _switchViewAction;

        // 平滑跟随用
        private Vector3 _cameraVelocityRef;

        // 事件订阅清理
        private Action _unsubViewChange;
        private Action _unsubGameState;
        private Action _unsubDialogueStart;
        private Action _unsubDialogueEnd;
        private Action _unsubNarration;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            // 单例赋值
            Instance = this;

            // 1. 缓存组件引用
            _cc = GetComponent<CharacterController>();
            _mainCamera = Camera.main;
            _playerInput = GetComponent<PlayerInput>();

            // 2. 创建相机枢轴 —— 第三人称用
            _cameraPivot = new GameObject("CameraPivot").transform;
            _cameraPivot.SetParent(transform);
            _cameraPivot.localPosition = Vector3.zero;

            // 3. 创建头部锚点 —— 第一人称用
            _headAnchor = new GameObject("HeadAnchor").transform;
            _headAnchor.SetParent(transform);
            _headAnchor.localPosition = firstPersonOffset;

            // 4. 缓存角色所有 Renderer —— 第一人称隐藏用
            _bodyRenderers = GetComponentsInChildren<Renderer>();

            // 5. 初始化输入
            InitInput();

            // 6. 应用配置里的默认视角
            _viewMode = GameConfig.Instance.defaultViewMode;
            ApplyViewMode();

            // 诊断日志 —— 相机控制权是排查"画面是默认场景"问题的关键信息
            Debug.Log($"[PlayerController] 就绪: 视角={_viewMode} 控制相机={(_mainCamera != null ? _mainCamera.name : "null")} 出生位={transform.position}");
        }

        private void OnEnable()
        {
            // 订阅事件 —— 视角切换 / 输入锁定
            _unsubViewChange = EventBus.Subscribe<OnViewModeChangedEvent>(OnViewModeChange);

            // 集中光标管理 —— 任何弹窗（暂停/设置/分支选择）打开时解锁鼠标，
            // 关闭后按当前视角恢复（第一人称重新锁定）。
            // 之前只有暂停菜单自己管光标：第一人称下弹出分支选择面板时
            // 光标仍是锁定+隐藏状态 → 玩家看不到鼠标、点不了选项。
            _unsubGameState = EventBus.Subscribe<OnGamePauseEvent>(OnGamePause);

            // 对话开始时锁定输入，结束时解锁
            _unsubDialogueStart = EventBus.Subscribe<OnDialogueStartEvent>(e => _isInputLocked = true);
            _unsubDialogueEnd = EventBus.Subscribe<OnNodeEndEvent>(e =>
            {
                // Dialogue 和 Cutscene 两种节点开始时都会锁输入，结束时都必须解锁
                if (e.nodeType == NodeType.Dialogue || e.nodeType == NodeType.Cutscene)
                    _isInputLocked = false;
            });

            // 过场期间也锁定
            _unsubNarration = EventBus.Subscribe<OnNodeStartEvent>(e =>
            {
                if (e.nodeType == NodeType.Cutscene) _isInputLocked = true;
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
            // 文档弹窗自行处理输入，避免阅读时误触发场景交互。
            if (DocumentPanel.IsOpen) return;

            // 交互键 —— 必须在输入锁定时也生效！
            // 对话推进（"按 E 继续"）、WaitInput 节点、触发器交互全靠 OnPlayerInteractEvent。
            // 之前把它放在锁定检查之后：对话开始 → 锁输入 → E 永远发不出去
            // → StoryManager 的 WaitUntil(DialogueAdvanceSignal) 永久挂起 → 剧情死锁在第一句对话。
            if (_interactAction != null && _interactAction.triggered)
            {
                EventBus.Publish(new OnPlayerInteractEvent());
            }

            if (_isInputLocked) return;  // 剧情锁定中 —— 只锁移动/视角，不锁交互键

            HandleMovement();
            HandleCamera();

            // 视角切换 —— 按 V
            if (GameConfig.Instance.allowViewSwitch && _switchViewAction.triggered)
            {
                ToggleViewMode();
            }
        }

        // ================================================================
        // 输入初始化
        // ================================================================

        private void InitInput()
        {
            // 三层策略：
            //   1. Inspector 手动拖了 inputActions → 用它
            //   2. PlayerInput 组件绑了 Input Actions → 用它
            //   3. 以上都没 → 从 Resources/Input/PlayerInputActions 自动加载
            InputActionAsset asset = inputActions != null ? inputActions :
                (_playerInput != null ? _playerInput.actions : null);

            if (asset == null)
            {
                // 回退：Resources.Load —— 把 PlayerInputActions.asset 放到 Assets/Resources/Input/ 下即可
                asset = Resources.Load<InputActionAsset>("Input/PlayerInputActions");
                if (asset != null && _playerInput != null)
                {
                    _playerInput.actions = asset;
                    Debug.Log("[PlayerController] 从 Resources 自动加载 InputActions");
                }
            }

            // 兜底 4：以上全没有 → 用纯代码构建一份默认输入资产（不依赖任何资源文件）
            if (asset == null)
            {
                asset = BuildDefaultInputAsset();
                Debug.Log("[PlayerController] 使用代码内置的默认输入方案（WASD移动/鼠标视角/Space跳/Shift跑/E交互/V切视角）");
            }

            if (asset == null)
            {
                Debug.LogError("[PlayerController] InputActionAsset 构建失败");
                enabled = false;
                return;
            }

            // 获取各 Action —— 名字要和 Input Action Asset 里的一致
            _moveAction = asset.FindAction("Move");
            _lookAction = asset.FindAction("Look");
            _jumpAction = asset.FindAction("Jump");
            _runAction = asset.FindAction("Run");
            _interactAction = asset.FindAction("Interact");
            _switchViewAction = asset.FindAction("SwitchView");

            if (_moveAction == null)
            {
                Debug.LogWarning("[PlayerController] 输入 Action 没找到，检查 PlayerInputActions 资产里的命名是否为 Move/Look/Jump/Run/Interact/SwitchView");
                return;
            }

            // 关键：必须显式 Enable，否则动作永远不会产生输入数据
            _moveAction.Enable();
            _lookAction?.Enable();
            _jumpAction?.Enable();
            _runAction?.Enable();
            _interactAction?.Enable();
            _switchViewAction?.Enable();
        }

        /// <summary>
        /// 纯代码构建默认 InputActionAsset —— 项目里没有 .asset 资源文件时的兜底方案。
        /// 绑定方案：WASD/方向键移动，鼠标增量视角，Space跳跃，LeftShift冲刺，E交互，V切换视角
        /// </summary>
        private InputActionAsset BuildDefaultInputAsset()
        {
            try
            {
                // 1. 创建名为 "Player" 的 ActionMap，所有动作都挂在它下面
                var map = new InputActionMap("Player");

                // 2. Move —— 2DVector 复合绑定，把 WASD 四个键合成一个 Vector2
                var move = map.AddAction("Move", InputActionType.Value);
                move.AddCompositeBinding("2DVector")
                    .With("Up", "<Keyboard>/w")
                    .With("Down", "<Keyboard>/s")
                    .With("Left", "<Keyboard>/a")
                    .With("Right", "<Keyboard>/d");
                // 方向键作为备用绑定，手柄用户也可后续扩展
                move.AddCompositeBinding("2DVector")
                    .With("Up", "<Keyboard>/upArrow")
                    .With("Down", "<Keyboard>/downArrow")
                    .With("Left", "<Keyboard>/leftArrow")
                    .With("Right", "<Keyboard>/rightArrow");

                // 3. Look —— 鼠标增量（Mouse/delta），第一/第三人称转视角都用它
                var look = map.AddAction("Look", InputActionType.Value);
                look.AddBinding("<Mouse>/delta");

                // 4. 其余按钮动作
                map.AddAction("Jump", InputActionType.Button).AddBinding("<Keyboard>/space");
                map.AddAction("Run", InputActionType.Button).AddBinding("<Keyboard>/leftShift");
                map.AddAction("Interact", InputActionType.Button).AddBinding("<Keyboard>/e");
                map.AddAction("SwitchView", InputActionType.Button).AddBinding("<Keyboard>/v");

                // 5. 把 ActionMap 装进资产，返回
                var asset = ScriptableObject.CreateInstance<InputActionAsset>();
                asset.AddActionMap(map);
                return asset;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[PlayerController] 构建默认输入资产失败：{ex.Message}");
                return null;
            }
        }

        // ================================================================
        // 移动逻辑
        // ================================================================

        private void HandleMovement()
        {
            // 1. 读取移动输入（WASD → Vector2）
            Vector2 moveInput = _moveAction?.ReadValue<Vector2>() ?? Vector2.zero;
            if (moveInput.sqrMagnitude > 1f) moveInput.Normalize();

            // 2. 把移动输入从"屏幕坐标"转到"相机空间"
            //    —— 保证玩家永远朝着相机看向的方向移动
            Vector3 cameraForward = _mainCamera.transform.forward;
            cameraForward.y = 0;  // 投影到水平面，不让上下方向影响
            cameraForward.Normalize();
            Vector3 cameraRight = _mainCamera.transform.right;
            cameraRight.y = 0;
            cameraRight.Normalize();

            Vector3 moveDir = cameraForward * moveInput.y + cameraRight * moveInput.x;

            // 3. 速度 —— 冲刺状态乘 runSpeed
            float speed = _runAction != null && _runAction.inProgress ? runSpeed : walkSpeed;
            Vector3 horizontalMove = moveDir * speed;

            // 4. 重力 —— CharacterController 自己不管重力，手动加
            if (_cc.isGrounded && _velocity.y < 0)
                _velocity.y = -2f;  // 贴地时设一个小负值，避免漂浮

            if (_jumpAction != null && _jumpAction.triggered && _cc.isGrounded)
                _velocity.y = jumpForce;

            _velocity.y += gravity * Time.deltaTime;

            // 5. 执行移动 —— 分子步防穿墙（与 FpsPlayerController.MoveSplit 同款，2026-11）
            MoveSplit(_cc, (horizontalMove + new Vector3(0, _velocity.y, 0)) * Time.deltaTime);

            // 6. 角色朝向 —— 第三人称：角色向移动方向转；第一人称：角色始终朝相机前方向
            if (_viewMode == ViewMode.ThirdPerson && moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
            }
            else if (_viewMode == ViewMode.FirstPerson)
            {
                // 第一人称：角色朝相机水平前方向
                Vector3 camForwardFlat = new Vector3(_mainCamera.transform.forward.x, 0, _mainCamera.transform.forward.z);
                if (camForwardFlat.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.LookRotation(camForwardFlat);
            }
        }

        /// <summary>
        /// 【2026-11 修穿墙】CharacterController.Move 分子步 —— 单帧位移超过 skinWidth（0.08m）
        /// 时离散碰撞可能整帧跨过薄墙。拆成 ≤0.03m 子步逐次判定（与 FpsPlayerController 同款）。
        /// </summary>
        private static void MoveSplit(CharacterController cc, Vector3 delta)
        {
            const float maxSub = 0.03f;
            float dist = delta.magnitude;
            if (dist <= maxSub) { cc.Move(delta); return; }
            int steps = Mathf.CeilToInt(dist / maxSub);
            Vector3 sub = delta / steps;
            for (int i = 0; i < steps; i++) cc.Move(sub);
        }

        // ================================================================
        // 相机控制
        // ================================================================

        private void HandleCamera()
        {
            // 鼠标输入
            Vector2 lookInput = _lookAction?.ReadValue<Vector2>() ?? Vector2.zero;

            if (_viewMode == ViewMode.ThirdPerson)
            {
                // 第三人称：鼠标旋转相机枢轴点，相机跟着枢轴走（灵敏度从设置面板读取）
                _yaw += lookInput.x * EffectiveSensitivity;
                _pitch -= lookInput.y * EffectiveSensitivity;
                _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);

                _cameraPivot.rotation = Quaternion.Euler(_pitch, _yaw, 0);

                // 相机位置 —— 枢轴点往后推一段距离
                Vector3 desiredPos = _cameraPivot.position + _cameraPivot.forward * thirdPersonDistance;
                desiredPos = new Vector3(desiredPos.x, desiredPos.y + thirdPersonHeight, desiredPos.z);

                // 平滑跟随
                _mainCamera.transform.position = Vector3.SmoothDamp(
                    _mainCamera.transform.position, desiredPos, ref _cameraVelocityRef, cameraSmoothTime);

                _mainCamera.transform.LookAt(_cameraPivot.position + Vector3.up * thirdPersonHeight);
            }
            else
            {
                // 第一人称：鼠标只转相机，不转枢轴（灵敏度从设置面板读取）
                _yaw += lookInput.x * EffectiveSensitivity;
                _pitch -= lookInput.y * EffectiveSensitivity;
                _pitch = Mathf.Clamp(_pitch, -89f, 89f);

                // 相机直接放到头部锚点
                _mainCamera.transform.position = _headAnchor.position;
                _mainCamera.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0);
            }
        }

        // ================================================================
        // 视角切换
        // ================================================================

        public void ToggleViewMode()
        {
            _viewMode = _viewMode == ViewMode.FirstPerson ? ViewMode.ThirdPerson : ViewMode.FirstPerson;
            ApplyViewMode();

            EventBus.Publish(new OnViewModeChangedEvent
            {
                firstPerson = _viewMode == ViewMode.FirstPerson
            });
        }

        private void ApplyViewMode()
        {
            if (hideBodyInFirstPerson)
            {
                // 第一人称：隐藏角色模型（避免穿模看到自己的头）
                foreach (var r in _bodyRenderers)
                    r.enabled = (_viewMode != ViewMode.FirstPerson);
            }

            // 【2026-12-06】光标统一交给 CursorManager 仲裁 —— 游玩期间（第一/第三人称）
            // 一律锁定隐藏；只有暂停/选择/文档等可点击 UI 会 PushUnlock 临时放行。
            // 第三人称的鼠标转视角读的是 Mouse/delta，锁定状态下照常工作。
            CursorManager.SetGameplayLock(true);
        }

        private void OnViewModeChange(OnViewModeChangedEvent e)
        {
            _viewMode = e.firstPerson ? ViewMode.FirstPerson : ViewMode.ThirdPerson;
            ApplyViewMode();
        }

        /// <summary>
        /// 弹窗开/关 → 解锁/恢复光标（集中管理，所有弹窗统一走这里）
        /// </summary>
        private void OnGamePause(OnGamePauseEvent e)
        {
            // 暂停时的光标解锁由打开的面板（UIPanel）向 CursorManager 注册；
            // 场景加载也会发 isPaused=true，直接在这里解锁会把鼠标放到加载界面上。
            if (!e.isPaused) ApplyViewMode();   // 恢复游玩态 = 重新请求锁定隐藏
        }
    }
}
