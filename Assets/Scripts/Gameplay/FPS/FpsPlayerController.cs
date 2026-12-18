using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Settings;
using Dawn.Story;
using Dawn.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Dawn.Gameplay.FPS
{
	public class FpsPlayerController : MonoBehaviour, IDamageable
	{
		private const float WalkSpeed = 4.5f;

		private const float SprintSpeed = 7f;

		private const float JumpForce = 5f;

		private const float Gravity = -15f;

		private const float BaseMouseSensitivity = 0.0025f;

		private const float MaxPitch = 85f;

		private CharacterController _cc;

		private Camera _camera;

		private Camera _weaponCamera;

		/// <summary>【2026-12-02 漂浮修复】眼高控制节点（HeadAnchor 或相机自身）+ 基准眼高</summary>
		private Transform _eyeHeightNode;

		private float _camBaseEyeLocalY = 1.65f;

		private Transform _viewmodelAnchor;

		private BiochemicalMatchBase _match;

		private float _yaw;

		private float _pitch;

		private bool _lookWasLocked = true;

		private bool _lookJustRelocked;

		private float _baseFov = 60f;

		private int _zoomStep;

		// 【2026-12-04 用户需求】狙击开镜射击 → 镜暂时消失 → 延时自动回镜
		// （AWP 栓动节奏，不允许一直开着镜连打）。_rescopeAt < 0 = 无待回镜任务
		private float _rescopeAt = -1f;
		private int _rescopeStep;
		private const float RescopeDelay = 0.85f;

		private static readonly float[] ZoomMuls = new float[3] { 1f, 2.5f, 5f };

		private Vector3 _verticalVelocity;
		private BspLadderVolume _activeLadder;

		private Vector3 _externalImpulse;

		/// <summary>【2026-12-02】待释放的击退冲量 —— 每帧缓慢转入 _externalImpulse，避免画面一帧硬跳</summary>
		private Vector3 _knockPending;

		// 【2026-12-05 修"鬼手瞬移穿墙"】拉拽改为 0.2s 平滑位移：
		// 不再直接写 transform.position（会无视墙体），改由 HandleMovement 用 CC.Move 分步推进
		private bool _pullActive;
		private Vector3 _pullStart;
		private Vector3 _pullTarget;
		private float _pullElapsed;
		private Vector3 _pullSpeed;
		private const float PullDuration = 0.2f;

		/// <summary>【2026-12-02】炸弹类技能是否已发过投掷物（防形态切换 ImportSkills 重复发弹）</summary>
		private readonly HashSet<string> _bombSkillGranted = new HashSet<string>();

		private static readonly RaycastHit[] _shotBuf = new RaycastHit[32];
		/// <summary>【2026-12-06】本次射击已结算过硬直/击退的僵尸 —— 霰弹枪每枪每僵尸只结算一次</summary>
		private readonly System.Collections.Generic.List<ZombieEnemy> _shotStaggered =
			new System.Collections.Generic.List<ZombieEnemy>(8);

		/// <summary>贴墙探测缓冲（OverlapCapsuleNonAlloc 复用，避免每帧 GC）</summary>
		private static readonly Collider[] _occlusionBuf = new Collider[8];

		/// <summary>投掷物飞行检测缓冲（SphereCastNonAlloc 复用）</summary>
		private static readonly RaycastHit[] _grenadeHitBuf = new RaycastHit[8];

		/// <summary>【2026-12-06】投掷瞄点射线缓冲 —— 替代 RaycastAll，
		/// 抛物线预览每帧要算落点，避免每帧产生 RaycastHit[] 分配</summary>
		private static readonly RaycastHit[] _throwAimBuf = new RaycastHit[32];

		// ---- 【2026-12-06 用户需求】投掷抛物线预览（拿在手上时就显示，蓄力时实时变化）----
		private LineRenderer _throwArcLine;          // 抛物线轨迹
		private LineRenderer _throwLandingRing;      // 落点圈
		private Material _throwArcMaterial;          // 运行时生成的共享材质（OnDestroy 释放）
		private readonly Vector3[] _throwArcPoints = new Vector3[48];
		private readonly Vector3[] _throwRingPoints = new Vector3[24];

		private const float MaxHp = 100f;

		private float _hp = 100f;

		private bool _dead;

		private BioZProgression _prog;

		private bool _isHero;

		/// <summary>【2026-12-03 终结者模式】幽灵猎手 —— 8000血/强制近战/轻1000重4000；一次定终身</summary>
		private bool _isGhostHunter;
		public bool IsGhostHunter => _isGhostHunter;

		private int _airJumps;

		private float _airDiagTimer;

		private float _lastCombatTime = -999f;

		private float _disarmUntil;

		private int _meleeComboCount;

		private float _slimeSlowUntil;

		private float _slimeRootUntil;

		private bool _glidingNow;

		private float _glideBuffUntil;

		// 【2026-12-09 用户需求】滑翔（原伊卡洛斯滑翔部分独立技能）：
		// 垂直缓降速度 + 水平加速倍率；下落时按住跳跃键持续生效。
		private const float GlideFallSpeed = 1.6f;
		private const float GlideSpeedMul = 1.45f;

		// 【2026-12-09 用户需求】再生手雷：技能持有期间每 15 秒补 1 枚手雷，可叠加；
		// 回合结束玩家重建时库存与计时一起重置。
		private float _regenGrenadeProgress;

		private float _auraTimer;

		private float _inputInvertUntil;

		private float _damageBoostUntil;

		private WeaponBase[] _weapons;

		private List<WeaponBase> _throwables;

		private int _throwableIndex;

		private int _weaponIndex;

		private int _lastWeaponIndex = -1;

		private float _fireCooldown;

		private GameObject[] _viewmodels;

		private Animator[] _viewAnimators;

		private Renderer[] _gunRenderers;

		// ---- 【2026-12-05 攻击动画防抖】手臂根节点 BSP_rig 的基准位置 ----
		// 导入的攻击动画会把 BSP_rig 的 localPosition 大幅上下位移（近战 Y 最低 -0.826），
		// 表现为每次攻击画面/手臂上下猛跳。运行时在攻击状态把根节点位置锁回基准作为兜底。
		private Transform[] _vmArmsRoots;
		private Vector3[] _vmArmsRootBasePos;
		private Vector3[] _vmRootBasePos;      // viewmodel 根节点基准（动画根位移兜底）
		private bool[] _vmArmsRootCaptured;

		private float _switchCooldown;

		private float _recoilYaw;

		private float _recoilPitch;

		/// <summary>【2026-12-06 后坐力】开火后保持不回正的最长时间 —— 单发（AWP/M3）用它留住枪口上跳；
		/// 自动武器实际取 min(该值, 35% 射击间隔)，否则连射期间永不回落会无限上飘</summary>
		private const float RecoilRecoverDelay = 0.15f;

		private float _lastShotTime;

		// ---- 【2026-12-04 枪模后坐】手持模型视觉跳动（不参与弹道）----
		private Vector3 _vmKickPos;          // 当前相对基准的位移偏移
		private Vector3 _vmKickEuler;        // 当前相对基准的旋转偏移
		private Vector3 _vmBasePos;          // 锚点基准局部位置（首次 LateUpdate 记录）
		private Quaternion _vmBaseRot;       // 锚点基准局部旋转
		private bool _vmBaseCaptured;

		private Animator _reloadAnim;

		private bool _reloadSpeedSynced;

		private float _reloadTargetDuration;

		private const string HandsRigDonorPath = "Dawn/Weapons/AssaultRifle/Assault_Rifle/Assault Rifle";

		private const string HandsRigHandsMaterialPath = "Dawn/Weapons/AssaultRifle/Assault_Rifle/Materials/hands";

		private const string MeleeHandsControllerPath = "Dawn/Weapons/ArmsRig/Melee-GEN";

		private const string ThrowHandsControllerPath = "Dawn/Weapons/ArmsRig/Throw-GEN";

		private static readonly Vector3 MeleeKnifeGripPos = new Vector3(0.02f, 0.03f, 0.01f);

		private static readonly Vector3 MeleeKnifeGripEuler = new Vector3(0f, 0f, 90f);

		private const float MeleeKnifeGripScale = 1.08f;

		// 【2026-12-02】投掷握持参数已内联到 ApplyThrowableGrip（挂点改为 BSP_rig_R_Finger4，
		// 基准=匕首骨骼同款指间握点），不再需要 per-type 字典

		private Transform _meleeKnifeBone;

		private bool _meleeHandsRig;

		private GameObject _throwHeldItem;

		// 【2026-12-05 修"按4有时空手"】当前 4 号槽 viewmodel 实际构建的投掷类型 ——
		// 切到 4 时只在类型变化/缺失时重建，避免每次切换都销毁重建导致偶发空手
		private ThrowableKind _builtThrowableKind;
		private bool _builtThrowableKindKnown;

		private Coroutine _throwHeldRestore;

		// ---- 【2026-12-03 投掷物每帧世界空间对齐】----
		// 骨骼被 Throw-GEN 动画机每帧驱动，任何构建时算好的骨骼空间朝向都会被动画改掉
		// （手雷/燃烧瓶"横躺"的根因）。改为每帧 LateUpdate 把模型世界旋转直接对齐相机。
		private Transform _throwBone;            // 指尖骨骼（位置锚）
		private Vector3 _throwThinLocal = Vector3.up;    // 细端方向（模型局部空间）
		private Vector3 _throwPerpLocal = Vector3.right; // 与细端最垂直的模型轴（稳定滚转）
		private float _throwLiftWorld;           // 世界空间抬升（米）= 尺寸 × 握持比

		private Coroutine _animSpeedReset;

		private static readonly Vector3 HandsRigLocalOffset = new Vector3(-0.02f, 0.16f, -0.02f);

		private FpsHudPanel _hud;

		private WeaponBase _hudWeapon;

		private bool _hudMelee;

		private bool _hudWarmup;

		private WeaponBase _hudLabelWeapon;

		private string _hudWeaponLabel;

		private int _hudMag = -1;

		private int _hudReserve = -1;

		private bool _hudInfinite;

		private string _hudAmmoText = "--";

		private bool _hudCrosshairHidden;

		public float groundY = float.NaN;

		private float _throwChargeStart = -1f;

		// 【2026-12-01 完善】投掷蓄力的渐进动作 —— 记录蓄力开始前的武器姿态，
		// 蓄力过程中按蓄力比例把手臂往后下方收（越蓄越明显），松手恢复，让"快速投掷"与"满蓄力投掷"
		// 在动作上有明确区别（之前只有按下/松开两帧状态，蓄力过程没有视觉反馈）
		private Vector3 _throwVmBasePos;
		private Quaternion _throwVmBaseRot;
		private bool _throwVmCaptured;

		private const float PlayerZombieHp = 1200f;

		private const float PlayerZombieSpeed = 5.4f;

		private const float ZombieClawRange = 1.4f;   // 玩家僵尸无技能时也只能一个身位爪击

		private const float ZombieClawInterval = 0.9f;

		private ZombieEnemy _zombieProxy;
		private float _switchRewardUntil;
		private float _switchRewardReadyAt;
		private UnityEngine.Object _painMemorySource;

		internal void ClearRoundSkillState()
		{
			_switchRewardUntil = 0f;
			_switchRewardReadyAt = 0f;
			_painMemorySource = null;
		}

		private string _lastAttackerName;

		private float _zombieMaxHp;

		private GameObject _zombieHandsVm;

		// 第一人称蒙皮共用一套骨架，但每只手独立保存和恢复自己的待机姿态。
		private Transform _zombieArmL;
		private Transform _zombieArmR;
		private Vector3 _zombieRigBasePos;
		private Quaternion _zombieRigBaseRot = Quaternion.identity;
		private Quaternion _zombieArmLBaseRot = Quaternion.identity;
		private Quaternion _zombieArmRBaseRot = Quaternion.identity;
		private Vector3 _zombieArmLBasePos;
		private Vector3 _zombieArmRBasePos;
		private bool _zombieRigBaseValid;

		// 【2026-12-05 卡顿优化】僵尸双手装配参数静态缓存 ——
		// 双手模型每次感染都从同一个 prefab 实例化，其缩放/旋转/锚点计算结果恒定；
		// 首次装配算完后缓存，后续（含每回合重建后的玩家）直接套用，跳过
		// GetComponentsInChildren<Transform> + 蒙皮包围盒计算。
		private static bool _zombieHandsCfgValid;
		private static float _zombieHandsCfgScale = 1f;
		private static Quaternion _zombieHandsCfgRot = Quaternion.identity;
		private static Vector3 _zombieHandsCfgPos;

		private float _clawReadyUntil;
		private bool _nextZombieLightIsLeft = true;

		private bool _respawning;

		private bool _spectating;

		private Bounds _vmBaselineBounds;

		private bool _vmBaselineSet;

		private int _meleeSwingSide = 1;

		private Coroutine _meleeSwingCo;

		// ---- 【2026-12-03 轻重击分化】----
		/// <summary>轻击间隔 —— 即刻出手 + 短冷却，连点轻快</summary>
		private const float LightMeleeCooldown = 0.55f;
		/// <summary>重击蓄力时长（收刀蓄势 → 蓄满定帧 → 挥出）—— 伤害在挥出瞬间结算</summary>
		private const float HeavyMeleeWindup = 0.42f;
		/// <summary>重击挥出后的后摇冷却 —— 蓄力 + 后摇总节奏明显长于轻击</summary>
		private const float HeavyMeleeRecover = 0.9f;
		/// <summary>重击蓄力中 —— 期间轻击/重击输入全部锁死</summary>
		private bool _heavyMeleeCharging;

		// 脚步声累计步幅（按实际水平位移累计，走/跑/蹲步距不同）
		private float _footstepMeter;

		public static FpsPlayerController Instance { get; private set; }

		private float ZoomMul => ZoomMuls[Mathf.Clamp(_zoomStep, 0, ZoomMuls.Length - 1)];

		public BioZProgression Progression => _prog;

		/// <summary>
		/// 【2026-12-06】当前形态实际生效的成长表 —— 人类形态=本体，僵尸形态=替身。
		/// HUD 右下角"生效技能"列表按它过滤当前阵营技能。
		/// </summary>
		public BioZProgression ActiveProgression =>
			(IsZombieForm && _zombieProxy != null && _zombieProxy.Progression != null)
				? _zombieProxy.Progression
				: _prog;

		public bool IsHero => _isHero;

		private float MaxHpLive
		{
			get
			{
				// 【2026-12-03 终结者模式】幽灵猎手 = 8000 血（优先级高于英雄/僵尸判定）
				if (_isGhostHunter) return BioZConfig.GhostHunterHp;
				if (!_isHero)
				{
					if (!IsZombieForm)
					{
						// 【2026-12-03 人类血量模式化】MaxHp 常量 → _match.HumanBaseHp
						// （生化Z=100 零变化 / 终结者=1000）
						float baseHp = (_match != null) ? _match.HumanBaseHp : 100f;
						return baseHp * ((_prog != null) ? _prog.GetMaxHpMul() : 1f);
					}
					if (!(_zombieProxy != null))
					{
						return _zombieMaxHp;
					}
					return _zombieProxy.MaxHpValue;
				}
				return 5000f;
			}
		}

		public string PrimaryWeaponName
		{
			get
			{
				if (_weapons == null || _weapons.Length == 0 || _weapons[0] == null)
				{
					return null;
				}
				return _weapons[0].Name;
			}
		}

		public bool IsZombieForm { get; private set; }

		/// <summary>【2026-12-09】当前僵尸替身（HUD 读取 G 技能名称/冷却用；人类形态为 null）</summary>
		public ZombieEnemy ZombieProxy => _zombieProxy;

		public bool IsRespawning => _respawning;

		public float Hp => _hp;

		public float MaxHpValue => MaxHpLive;

		public bool IsDead => _dead;

		/// <summary>玩家胶囊半径 —— BotPerception.ClampToPlayer 贴体让位用
		/// （实体不得把胶囊压进玩家 CC 触发 depenetration 推人）</summary>
		public float BodyRadius => _cc != null ? _cc.radius : 0.35f;
		/// <summary>【2026-12-16】玩家实体胶囊 —— 供僵尸建立 IgnoreCollision，取消接触推挤</summary>
		public Collider BodyCollider => _cc;

		public WeaponBase CurrentWeapon
		{
			get
			{
				if (_weapons == null)
				{
					return null;
				}
				return _weapons[_weaponIndex];
			}
		}

		private Animator CurrentViewAnimator
		{
			get
			{
				if (_viewAnimators == null)
				{
					return null;
				}
				Animator animator = _viewAnimators[_weaponIndex];
				if (!(animator != null) || !(animator.runtimeAnimatorController != null))
				{
					return null;
				}
				return animator;
			}
		}

		private void Awake()
		{
			Instance = this;
			_cc = GetComponent<CharacterController>();
			_camera = GetComponentInChildren<Camera>();
			if (_camera != null)
			{
				_baseFov = _camera.fieldOfView;
			}
			_yaw = base.transform.eulerAngles.y;
			// 【2026-12-02 漂浮修复】眼高控制节点选择：
			// FPS 层级是 Player→HeadAnchor(localY=1.65)→相机(localPos=0)。之前蹲下代码每帧写
			// 相机 localPosition.y=1.6 → 世界眼高变成 1.65+1.6=3.25m，表现为"悬浮在空中"
			// （物理胶囊在地上，僵尸照抓不误）。正确做法：控制"相机父节点"的高度，
			// 基准值从实际层级记录（非硬编码），两种层级结构都安全：
			//  · 相机挂在 HeadAnchor 下 → 动 HeadAnchor（相机 localPos 保持 0 不叠加）
			//  · 相机直挂玩家根（父节点带 CC）→ 动相机自身 localPos（base=当前实际值）
			if (_camera != null)
			{
				Transform p = _camera.transform.parent;
				_eyeHeightNode = (p != null && p != transform && p.GetComponent<CharacterController>() == null)
					? p
					: _camera.transform;
				_camBaseEyeLocalY = _eyeHeightNode.localPosition.y;
			}
		}

		private void LateUpdate()
		{
			if (_meleeKnifeBone != null)
			{
				ApplyMeleeKnifeGrip();
			}
			// 【2026-12-03】投掷物每帧对齐 —— 与匕首同款手法：骨骼被动画机驱动，
			// 只有一次性的构建时定向撑不住，必须在动画求解后（LateUpdate）重对齐
			AlignHeldThrowable();
			// 【2026-12-04】枪模后坐跳动 —— 在动画求解后叠加，避免被动画覆盖
			UpdateViewmodelRecoil();
			// 【2026-12-05】攻击动画防抖兜底 —— 锁住 BSP_rig 的上下位移
			PinAttackAnimationArmsRoot();
		}

		/// <summary>记录 viewmodel 里手臂根节点 BSP_rig 的引用（基准位置在 Idle/Walk 态惰性采样）</summary>
		private void CacheArmsRoot(int index, GameObject vm)
		{
			if (_vmArmsRoots == null || index < 0 || index >= _vmArmsRoots.Length) return;
			_vmArmsRoots[index] = null;
			_vmArmsRootCaptured[index] = false;
			if (vm == null) return;

			Transform root = vm.transform.Find("BSP_rig");
			if (root == null) root = FindDeep(vm.transform, "BSP_rig");
			_vmArmsRoots[index] = root;
		}

		/// <summary>
		/// 攻击动画防抖 —— 导入的 Fire/挥砍动画会对 viewmodel 根节点 / BSP_rig 做大幅位移曲线，
		/// 每发/每刀都会把整把武器（连手臂）向下拽再弹回，表现为"模型快速上下猛跳 + 拖影"。
		///
		/// 【2026-12-05 根因复查】
		///   · 动画资源里 BSP_rig 的位移曲线已删，但运行时仍可能来自：
		///     ① 控制器引用的 FBX 内嵌 clip（不是被修改的 .anim 副本）；
		///     ② 动画根节点（viewmodel 根）自身的 position 曲线；
		///     ③ 上一版兜底只在 Idle/Walk 状态采样基准 —— 状态名不匹配时永远不会锁。
		///   因此这里改为：任何"非动作状态"（Idle/Walk/Draw/其它待机）都持续采样基准，
		///   动作状态（Fire/Reload 等）同时锁住 **viewmodel 根 + BSP_rig** 两个位移源。
		///   枪械锁根节点；近战/投掷的根节点由挥击/蓄力协程主动驱动，只锁 BSP_rig，
		///   避免把刀/手的挥击动作也锁死。
		/// </summary>
		private void PinAttackAnimationArmsRoot()
		{
			if (_viewmodels == null || _viewAnimators == null || _vmArmsRootCaptured == null) return;
			int i = _weaponIndex;
			if (i < 0 || i >= _viewmodels.Length) return;

			GameObject vm = _viewmodels[i];
			Animator anim = _viewAnimators[i];
			if (vm == null || anim == null) return;

			AnimatorStateInfo st = anim.GetCurrentAnimatorStateInfo(0);
			// Idle/Walk 稳态、或 Draw 接近尾声（已基本回到持械姿势）才采样基准 ——
			// 避免拔枪中途采样到过渡姿势，导致攻击瞬间反而被锁到错误位置
			bool idleLike = st.IsName("Idle") || st.IsName("Walk")
			                || (st.IsName("Draw") && st.normalizedTime > 0.6f);

			Transform arms = _vmArmsRoots[i];
			if (idleLike)
			{
				// 待机/行走/拔枪 = 正常姿势：记录 viewmodel 根与手臂根的 localPosition 作为锁定基准
				_vmRootBasePos[i] = vm.transform.localPosition;
				if (arms != null)
				{
					_vmArmsRootBasePos[i] = arms.localPosition;
					_vmArmsRootCaptured[i] = true;
				}
				return;
			}

			// ---- 动作状态（Fire / Reload / 其它）：锁住位移，只放行动画旋转 ----
			WeaponBase w = (_weapons != null && i < _weapons.Length) ? _weapons[i] : null;
			bool proceduralRoot = w != null && (w.IsMelee || w.Kind == WeaponKind.Throwable);

			if (!proceduralRoot)
			{
				Vector3 rootBase = _vmRootBasePos[i];
				if ((vm.transform.localPosition - rootBase).sqrMagnitude > 1e-10f)
					vm.transform.localPosition = rootBase;
			}

			if (arms != null && _vmArmsRootCaptured[i])
			{
				Vector3 armsBase = _vmArmsRootBasePos[i];
				if ((arms.localPosition - armsBase).sqrMagnitude > 1e-10f)
					arms.localPosition = armsBase;
			}
		}

		/// <summary>枪模后坐 —— 每帧把锚点朝"后上方"弹一下再缓慢归位（纯视觉，不影响弹道）</summary>
		private void UpdateViewmodelRecoil()
		{
			if (_viewmodelAnchor == null) return;
			if (!_vmBaseCaptured)
			{
				_vmBasePos = _viewmodelAnchor.localPosition;
				_vmBaseRot = _viewmodelAnchor.localRotation;
				_vmBaseCaptured = true;
			}

			float k = 10f * Time.deltaTime;
			_vmKickPos = Vector3.Lerp(_vmKickPos, Vector3.zero, k);
			_vmKickEuler = Vector3.Lerp(_vmKickEuler, Vector3.zero, k);

			_viewmodelAnchor.localPosition = _vmBasePos + _vmKickPos;
			_viewmodelAnchor.localRotation = _vmBaseRot * Quaternion.Euler(_vmKickEuler);
		}

		/// <summary>开火时叠加一次枪模后坐冲量（垂直上抬越大，模型后坐越明显）</summary>
		private void AddViewmodelRecoilKick(float verticalDeg, WeaponKind kind)
		{
			if (_viewmodelAnchor == null) return;
			float mul = kind switch
			{
				WeaponKind.Shotgun => 1.5f,
				WeaponKind.Sniper => 1.25f,
				WeaponKind.Lmg => 1.1f,
				_ => 1f,
			};
			// 【2026-12-05 根因复查】枪模后坐只保留"向后"位移 + 轻微水平旋转 ——
			// 不再做任何纵向位移/上翘，避免被误认为模型上下跳
			float back = (0.012f + verticalDeg * 0.0045f) * mul;
			_vmKickPos += new Vector3(0f, 0f, -back);
			_vmKickPos = Vector3.ClampMagnitude(_vmKickPos, 0.10f);
			_vmKickEuler += new Vector3(0f, UnityEngine.Random.Range(-0.7f, 0.7f), 0f);
		}

		/// <summary>
		/// 【2026-12-03 用户需求】手雷引信/燃烧瓶瓶口"朝上" —— 世界空间每帧对齐。
		/// 数学保证：模型世界旋转直接设置，细端（引信/瓶口）恒等于相机 up
		///（滚转用"最垂直模型轴 → 相机右"锁定，防止瓶身自旋），与骨骼姿态完全解耦；
		/// 位置 = 指尖骨骼 + 相机 up × 世界抬升，动画摆手时自然跟手。
		/// </summary>
		private void AlignHeldThrowable()
		{
			if (_throwHeldItem == null || !_throwHeldItem.activeInHierarchy) return;
			if (_throwBone == null) return;
			Camera cam = (_camera != null) ? _camera : Camera.main;
			if (cam == null) return;

			Vector3 up = cam.transform.up;
			Vector3 fwd = cam.transform.forward;
			Vector3 right = Vector3.Cross(up, fwd);
			if (right.sqrMagnitude < 0.5f) return;   // up/fwd 共线退化 —— 跳过本帧
			right.Normalize();

			Transform t = _throwHeldItem.transform;
			// 1) 细端 → 相机 up（注意目标必须是 camUp，不是世界 (0,1,0) ——
			//    相机俯仰时两者不重合，对齐到世界 up 会在画面里歪斜）
			Quaternion q1 = Quaternion.FromToRotation(_throwThinLocal, up);
			// 2) 滚转锁定：绕 up 转到相机 right（绕 up 旋转不改变已对齐的 up，安全）
			Vector3 perpNow = q1 * _throwPerpLocal;
			perpNow -= up * Vector3.Dot(perpNow, up);
			Quaternion worldRot;
			if (perpNow.sqrMagnitude > 1E-06f)
			{
				float ang = Vector3.SignedAngle(perpNow.normalized, right, up);
				worldRot = Quaternion.AngleAxis(ang, up) * q1;
			}
			else
			{
				worldRot = q1;
			}
			t.rotation = worldRot;
			// 3) 位置：指尖骨骼 + 相机 up × 抬升（模型枢轴=几何中心，归一化时已居中）
			t.position = _throwBone.position + up * _throwLiftWorld;
		}

		private void Start()
		{
			if (!(_cc == null))
			{
				StartCoroutine(SpawnSurfaceAudit());
			}
		}

		private IEnumerator SpawnSurfaceAudit()
		{
			yield return null;
			if (_cc == null || !_cc.enabled)
			{
				yield break;
			}
			float y = base.transform.position.y;
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			Vector3 origin = base.transform.position + Vector3.up * 3f;
			RaycastHit[] array = Physics.RaycastAll(origin, Vector3.down, 40f, layerMask, QueryTriggerInteraction.Ignore);
			int num = array.Length;
			Debug.Log($"[出生点碰撞审计] feetY={y:0.0} 正下方命中 {num} 个碰撞体：");
			for (int i = 0; i < num; i++)
			{
				RaycastHit raycastHit = array[i];
				Renderer[] componentsInChildren = raycastHit.collider.GetComponentsInChildren<Renderer>();
				bool flag = false;
				Renderer[] array2 = componentsInChildren;
				for (int j = 0; j < array2.Length; j++)
				{
					if (array2[j].enabled)
					{
						flag = true;
						break;
					}
				}
				Bounds bounds = raycastHit.collider.bounds;
				Debug.Log($"  [{i}] '{raycastHit.collider.name}' 层={LayerMask.LayerToName(raycastHit.collider.gameObject.layer)} " + $"y={raycastHit.point.y:0.0} normal.y={raycastHit.normal.y:0.00} " + $"bounds=({bounds.size.x:0.0}×{bounds.size.y:0.0}×{bounds.size.z:0.0}) top={bounds.max.y:0.0} " + (flag ? "可见" : "⚠\ufe0f无可见Renderer(隐形!)") + " " + (raycastHit.collider.isTrigger ? "⚠\ufe0fTrigger" : ""));
			}
			RaycastHit raycastHit2 = default(RaycastHit);
			bool flag2 = false;
			for (int k = 0; k < num; k++)
			{
				RaycastHit raycastHit3 = array[k];
				if (!(raycastHit3.normal.y < 0.55f) && !(raycastHit3.point.y > y + 0.3f) && !(raycastHit3.point.y < y - 0.8f) && (!flag2 || raycastHit3.point.y > raycastHit2.point.y))
				{
					raycastHit2 = raycastHit3;
					flag2 = true;
				}
			}
			RaycastHit[] array3;
			if (flag2 && !float.IsNaN(groundY) && Mathf.Abs(raycastHit2.point.y - groundY) > 0.6f)
			{
				Debug.LogWarning($"[出生点碰撞审计] ⚠\ufe0f 托底面 '{raycastHit2.collider.name}' y={raycastHit2.point.y:0.0} " + $"偏离主地面 groundY={groundY:0.0}（箱顶/上层台面/夹层）→ 纠偏到主地面层");
				float num2 = float.NaN;
				float num3 = float.MaxValue;
				array3 = array;
				for (int j = 0; j < array3.Length; j++)
				{
					RaycastHit raycastHit4 = array3[j];
					if (!(raycastHit4.normal.y < 0.55f) && !(raycastHit4.point.y > raycastHit2.point.y))
					{
						float num4 = Mathf.Abs(raycastHit4.point.y - groundY);
						if (!(num4 > 3f) && num4 < num3)
						{
							num3 = num4;
							num2 = raycastHit4.point.y;
						}
					}
				}
				if (!float.IsNaN(num2))
				{
					Vector3 vector = new Vector3(base.transform.position.x, num2, base.transform.position.z);
					if (Physics.CheckCapsule(vector + Vector3.up * 0.47f, vector + Vector3.up * 1.38f, 0.4f, layerMask, QueryTriggerInteraction.Ignore))
					{
						// 【2026-12-09 修"出生后出不来"】纠偏目标没有净空时，旧版直接"放弃纠偏"
						// 会把玩家留在箱顶/上层台面。这里改走出生校验链，落到合法的开阔主地面点。
						Vector3 safe = MapNavMeshBaker.ValidateSpawnPoint(base.transform.position, groundY);
						Debug.LogWarning($"[出生点碰撞审计] 纠偏目标 y={num2:0.0} 无站立净空（被遮挡）→ 走出生校验链重定位 ({safe.x:0.0},{safe.y:0.0},{safe.z:0.0})");
						SnapToPosition(safe);
						yield break;
					}
					SnapToSurface(new RaycastHit
					{
						point = vector,
						normal = Vector3.up
					});
				}
				else
				{
					Debug.LogWarning($"[出生点碰撞审计] 下方找不到接近 groundY={groundY:0.0} 的地面 —— " + "保持原位（由 FallGuard 兜底）");
				}
				yield break;
			}
			if (flag2)
			{
				Debug.Log("[出生点碰撞审计] ✅ 托底面正常：'" + raycastHit2.collider.name + "' " + $"y={raycastHit2.point.y:0.0} feetY={y:0.0} groundY={groundY:0.0} —— 不干预");
				yield break;
			}
			RaycastHit[] array4 = Physics.RaycastAll(origin, Vector3.down, 40f, layerMask, QueryTriggerInteraction.Ignore);
			RaycastHit hit = default(RaycastHit);
			bool flag3 = false;
			float bestDelta = float.MaxValue;
			array3 = array4;
			for (int j = 0; j < array3.Length; j++)
			{
				RaycastHit raycastHit5 = array3[j];
				if (raycastHit5.normal.y < 0.55f) continue;
				if (!float.IsNaN(groundY))
				{
					// 【2026-12-09 修"出生在夹层出不来"】只落到主地面层（±0.6m）：
					// 旧版取"最低命中"会把玩家丢到 y=0.1 的路面夹层（日志实锤：1.7 → 0.2）
					float delta = Mathf.Abs(raycastHit5.point.y - groundY);
					if (delta > 0.6f) continue;
					if (delta < bestDelta) { bestDelta = delta; hit = raycastHit5; flag3 = true; }
				}
				else if (!flag3 || raycastHit5.point.y < hit.point.y)
				{
					hit = raycastHit5;
					flag3 = true;
				}
			}
			if (flag3)
			{
				Debug.LogWarning("[出生点碰撞审计] ⚠\ufe0f 脚下 0.8m 内无托底面（真悬空）→ 落到主地面层 " + $"'{hit.collider.name}' y={hit.point.y:0.0}（原 feetY={y:0.0}）");
				SnapToSurface(hit);
			}
			else
			{
				// 【2026-12-09】找不到主地面层支撑 → 走出生校验链重定位，绝不下落到未知夹层
				Vector3 safe = MapNavMeshBaker.ValidateSpawnPoint(base.transform.position, groundY);
				Debug.LogWarning($"[出生点碰撞审计] ⚠\ufe0f 正下方没有主地面层支撑 → 走出生校验链重定位 ({safe.x:0.0},{safe.y:0.0},{safe.z:0.0})");
				SnapToPosition(safe);
			}
		}

		private void SnapToSurface(RaycastHit hit)
		{
			Vector3 position = base.transform.position;
			_cc.enabled = false;
			Physics.SyncTransforms();
			base.transform.position = new Vector3(position.x, hit.point.y, position.z);
			Physics.SyncTransforms();
			_cc.enabled = true;
			_cc.Move(new Vector3(0f, -0.2f, 0f));
			Debug.Log($"[出生点碰撞审计] 落位完成: y {position.y:0.0} → {base.transform.position.y:0.0} " + $"isGrounded={_cc.isGrounded}");
		}

		/// <summary>
		/// 【2026-12-09】整点落位（XZ + Y 一起改）—— 出生审计兜底重定位到主地面合法点时用。
		/// SnapToSurface 只改 Y（保留当前 XZ），无法把玩家从箱顶/夹层挪出来。
		/// </summary>
		private void SnapToPosition(Vector3 target)
		{
			Vector3 position = base.transform.position;
			_cc.enabled = false;
			Physics.SyncTransforms();
			base.transform.position = target;
			Physics.SyncTransforms();
			_cc.enabled = true;
			_cc.Move(new Vector3(0f, -0.2f, 0f));
			Debug.Log($"[出生点碰撞审计] 重定位落位完成: ({position.x:0.0},{position.y:0.0},{position.z:0.0}) → " +
			          $"({base.transform.position.x:0.0},{base.transform.position.y:0.0},{base.transform.position.z:0.0}) " +
			          $"isGrounded={_cc.isGrounded}");
		}

		private void OnDestroy()
		{
			SniperScopeOverlay.SetVisible(on: false);
			// 【2026-12-06】抛物线预览的运行时材质不是资源，必须手动释放
			if (_throwArcMaterial != null)
			{
				Destroy(_throwArcMaterial);
				_throwArcMaterial = null;
			}
			if (Instance == this)
			{
				Instance = null;
			}
		}

		public void Initialize(BiochemicalMatchBase match)
		{
			_match = match;
			_prog = base.gameObject.AddComponent<BioZProgression>();
			// 【2026-12-03 终结者模式】无技能成长模式下关闭技能获取（组件保留，聚合器中性）
			if (match != null) _prog.SkillsEnabled = match.SupportsSkillProgression;
			_prog.Faction = SkillFaction.Human;
			_prog.IsPlayerControlled = true;
			_prog.HostTransform = base.transform;
			_prog.LevelCap = ((match != null) ? match.CurrentLevelCap : 30);
			_prog.HealHook = delegate(float v)
			{
				_hp = Mathf.Min(MaxHpLive, _hp + v);
			};
			_prog.GetMaxHpHook = () => MaxHpLive;
			_prog.OnMaxHpGrew = delegate
			{
				_hp += 20f;
			};
			_prog.InCombatHook = () => Time.time - _lastCombatTime < 3f;
			// 【2026-12-06】人类恢复强化：脱战 3s 才回血；变僵尸后人类技能休眠，彻底停回血
			_prog.RegenAllowedHook = () => !IsZombieForm && Time.time - _lastCombatTime >= 3f;
			_prog.OnSkillGranted += OnBioSkillGranted;
			_throwables = new List<WeaponBase>
			{
				// 【2026-12-02 默认投掷物】手雷×1、燃烧瓶×1；闪光弹/烟雾弹默认 0 ——
				// 疫苗炸弹学会时补发一枚烟雾槽的疫苗弹。
				FpsWeaponFactory.CreateFrag(1),
				FpsWeaponFactory.CreateFlash(0),
				FpsWeaponFactory.CreateSmoke(0),
				FpsWeaponFactory.CreateMolotov(1)
			};
			_throwableIndex = 0;
			// 【2026-12-02 诊断】投掷库存初始化日志 —— 排查"手雷只有 1 个"类问题时先看这行
			Debug.Log($"[FpsPlayer] 投掷库存: 手雷×{_throwables[0].CurrentAmmo} 闪光×{_throwables[1].CurrentAmmo} "
				+ $"烟雾×{_throwables[2].CurrentAmmo} 燃烧瓶×{_throwables[3].CurrentAmmo}");
			_weapons = new WeaponBase[4]
			{
				FpsWeaponFactory.CreateAk47(),
				FpsWeaponFactory.CreateDesert(),
				FpsWeaponFactory.CreateKnife(),
				_throwables[_throwableIndex]
			};
			_weaponIndex = 0;
			_prog.RestorePlayerCarry();
			// RestorePlayerCarry 不重放 OnSkillGranted，因此在这里补发继承技能的疫苗弹。
			_regenGrenadeProgress = 0f;
			GrantCarriedThrowables();
			_hp = MaxHpLive;
			_viewmodelAnchor = ((_camera != null) ? _camera.transform.Find("ViewmodelAnchor") : null);
			if (_viewmodelAnchor == null && _camera != null)
			{
				GameObject gameObject = new GameObject("ViewmodelAnchor");
				gameObject.transform.SetParent(_camera.transform, worldPositionStays: false);
				gameObject.transform.localPosition = new Vector3(0.25f, -0.22f, 0.45f);
				_viewmodelAnchor = gameObject.transform;
			}
			SetupWeaponCamera();
			_viewmodels = new GameObject[_weapons.Length];
			_viewAnimators = new Animator[_weapons.Length];
			_gunRenderers = new Renderer[_weapons.Length];
			_vmArmsRoots = new Transform[_weapons.Length];
			_vmArmsRootBasePos = new Vector3[_weapons.Length];
			_vmRootBasePos = new Vector3[_weapons.Length];
			_vmArmsRootCaptured = new bool[_weapons.Length];
			for (int i = 0; i < _weapons.Length; i++)
			{
				try
				{
					BuildViewmodel(i, _weapons[i]);
				}
				catch (Exception ex)
				{
					Debug.LogError("[FpsPlayer] " + _weapons[i].Name + " viewmodel 构建异常（游戏继续，该枪用白模/无动画）: " + ex.Message);
				}
			}
			ApplyWeaponVisual();
			Debug.Log("[FpsPlayer] Initialize 完成 —— viewmodel 装配结束");
		}

		private static string PickControllerPath(params string[] candidates)
		{
			for (int i = 0; i < candidates.Length - 1; i++)
			{
				try
				{
					if (Resources.Load<RuntimeAnimatorController>(candidates[i]) != null)
					{
						return candidates[i];
					}
				}
				catch (Exception ex)
				{
					Debug.LogError("[FpsPlayer] controller 探测异常（跳过该候选）" + candidates[i] + ": " + ex.Message);
				}
			}
			return candidates[^1];
		}

		public void BindMatch(BiochemicalMatchBase match)
		{
			_match = match;
		}

		/// <summary>【2026-12-03 幽灵猎手】强制近战攻击 —— 复用轻重击分化流程（左轻右重），只是武器永远为刀</summary>
		private void HandleGhostHunterMelee(FpsInput input, WeaponBase knife)
		{
			if (knife == null) return;
			knife.TickReload(0f);
			_fireCooldown -= Time.deltaTime;
			_switchCooldown -= Time.deltaTime;
			bool canAct = !knife.IsReloading && _switchCooldown <= 0f && _fireCooldown <= 0f && Time.time >= _disarmUntil;
			if (_heavyMeleeCharging || !canAct) return;
			if (input.AdsPressed)
			{
				StartHeavyMelee(knife);
				return;
			}
			if (!input.FirePressed || !knife.CanShoot) return;
			FireOnce(knife, heavyMelee: false);
			_fireCooldown = LightMeleeCooldown;
			PlayFireAnimation();
		}

		private void Update()
		{
			// 【2026-12-06】投掷抛物线预览 —— 放在所有早退分支之前，暂停/UI 打开时也能及时隐藏
			UpdateThrowTrajectoryPreview();
			FpsInput shared = FpsInput.Shared;
			if (shared == null)
			{
				return;
			}
			shared.Update();
			bool flag = Cursor.lockState == CursorLockMode.Locked;
			_lookJustRelocked = flag && !_lookWasLocked;
			_lookWasLocked = flag;
			if (BioZCardUI.IsOpen || BioZSkillHub.IsOpen || BioZLoadoutPanel.IsOpen)
			{
				SniperScopeOverlay.SetVisible(on: false);
				return;
			}
			if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused)
			{
				SniperScopeOverlay.SetVisible(on: false);
				return;
			}
			if (!_dead)
			{
				HandleLook(shared);
				HandleMovement(shared);
				// 【2026-12-03 终结者模式】E=变幽灵猎手（Match 校验） / G=僵尸主动技能（护盾/加速）
				// 【2026-12-05】E 优先拾取补给箱（箱旁按 E）；不在箱旁才走幽灵猎手变身
				if (shared.HunterTransformPressed && _match != null)
				{
					if (!_match.TryInteractCrate(this) && !_isGhostHunter)
						_match.TryBecomeGhostHunter(this);
				}
				if (shared.ZombieSkillGPressed && IsZombieForm && _zombieProxy != null)
				{
					_zombieProxy.ActivateSkillG();
				}
				HandleWeaponActions(shared);
				HandleSkillKeys(shared);
				UpdateTitanAura();
				TickRegenGrenade();
				HandleWarmupLoadout(shared);
			}
			else if (_spectating)
			{
				UpdateSpectateCamera();
			}
			TickSniperRescope();
			SniperScopeOverlay.SetVisible(_zoomStep > 0 && !IsZombieForm && !_dead);
			PushHud();
		}

		/// <summary>
		/// 【2026-12-04】开镜射击后的延时自动回镜 —— 冷却（RescopeDelay）结束、
		/// 仍持狙击枪、未换弹未死亡时，恢复到射击前的倍率。
		/// 期间玩家手动按开镜键会走 CycleZoom（从 0 档开始），并取消待回镜任务。
		/// </summary>
		private void TickSniperRescope()
		{
			if (_rescopeAt < 0f)
			{
				return;
			}
			WeaponBase w = CurrentWeapon;
			if (_dead || IsZombieForm || w == null || w.Kind != WeaponKind.Sniper || w.IsReloading)
			{
				_rescopeAt = -1f;
				return;
			}
			if (Time.time < _rescopeAt)
			{
				return;
			}
			_rescopeAt = -1f;
			if (_zoomStep == 0 && _rescopeStep > 0)
			{
				_zoomStep = _rescopeStep;
				ApplyZoom();
			}
		}

		private void UpdateTitanAura()
		{
			if (_prog == null)
			{
				return;
			}
			float auraDamage = _prog.GetAuraDamage();
			if (auraDamage <= 0f || IsZombieForm)
			{
				return;
			}
			_auraTimer -= Time.deltaTime;
			if (_auraTimer > 0f)
			{
				return;
			}
			_auraTimer = 0.5f;
			Collider[] array = Physics.OverlapSphere(base.transform.position, 3f);
			foreach (Collider collider in array)
			{
				ZombieEnemy componentInParent = collider.GetComponentInParent<ZombieEnemy>();
				if (componentInParent != null && !componentInParent.IsDead && !componentInParent.IsPlayerProxy)
				{
					componentInParent.TakeDamage(auraDamage, collider.ClosestPoint(base.transform.position), fromMelee: false, 0f, WeaponKind.Throwable, "你", fromLocalPlayer: true, isDot: true);
				}
			}
		}

		/// <summary>再生手雷按当前间隔累计进度，等级变化时保留已完成的比例。</summary>
		private void TickRegenGrenade()
		{
			if (IsZombieForm || (_match != null && !_match.DamageAllowed))
			{
				return;
			}
			float interval = _prog != null ? _prog.GetRegenGrenadeInterval() : 0f;
			if (interval <= 0f)
			{
				return;
			}
			_regenGrenadeProgress += Time.deltaTime / interval;
			if (_regenGrenadeProgress < 1f)
			{
				return;
			}
			_regenGrenadeProgress -= 1f;
			AddThrowableAmmo(ThrowableKind.Frag, 1);
			Debug.Log("[FpsPlayer] 🧨 再生手雷：+1 枚手雷");
		}

		private void HandleLook(FpsInput input)
		{
			Vector2 vector = input.LookDelta;
			bool flag = Cursor.lockState == CursorLockMode.Locked;
			if (vector.sqrMagnitude > 0f && flag)
			{
				vector = ((!_lookJustRelocked) ? Vector2.ClampMagnitude(vector, 4000f) : Vector2.zero);
				if (Time.time < _inputInvertUntil)
				{
					vector.x = 0f - vector.x;
				}
				float num = 0.0025f / ZoomMul;
				if (SettingsManager.Instance != null)
				{
					num *= SettingsManager.Current.controls.mouseSensitivity;
				}
				_yaw += vector.x * num;
				_pitch = Mathf.Clamp(_pitch - vector.y * num, -85f, 85f);
			}
			// 【2026-12-04】按当前武器自己的回落速度收敛 —— 连射时后坐才会累积出"枪口爬升"
			// 【2026-12-06 用户需求】开火后短暂不回正：连射累积上抬、单发也能看清先上跳再回落。
			// 保持时间取射击间隔的 35%（上限 0.15s）—— 自动武器仍保留回落窗口，
			// 否则 0.1s 间隔的 AK 连射期间永远不回落，长按会无限上飘到天上。
			float fireRate = CurrentWeapon != null ? Mathf.Max(CurrentWeapon.FireRate, 0.1f) : 1f;
			float recoilHold = Mathf.Min(RecoilRecoverDelay, 0.35f / fireRate);
			if (Time.time - _lastShotTime >= recoilHold)
			{
				float recoilRecovery = CurrentWeapon != null ? Mathf.Max(0.5f, CurrentWeapon.RecoilRecovery) : 6f;
				_recoilYaw = Mathf.Lerp(_recoilYaw, 0f, recoilRecovery * Time.deltaTime);
				_recoilPitch = Mathf.Lerp(_recoilPitch, 0f, recoilRecovery * Time.deltaTime);
			}
			base.transform.rotation = Quaternion.Euler(0f, _yaw + _recoilYaw, 0f);
			_camera.transform.localRotation = Quaternion.Euler(_pitch - _recoilPitch, 0f, 0f);
		}

		private void HandleMovement(FpsInput input)
		{
			if (_cc == null)
			{
				return;
			}
			Vector2 vector = input.MoveVector;
			if (vector.sqrMagnitude > 1f)
			{
				vector.Normalize();
			}
			if (Time.time < _inputInvertUntil)
			{
				vector = -vector;
			}
			Vector3 forward = base.transform.forward;
			forward.y = 0f;
			float num = (IsZombieForm ? 5.4f : 0f);
			bool crouched = !IsZombieForm && Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed;
			float num2;
			if (num > 0f)
			{
				num2 = num;
			}
			else
			{
				num2 = (input.SprintHeld ? 7f : 4.5f);
				if (crouched)
				{
					num2 *= 0.5f;
				}
			}
			Vector3 right = base.transform.right;
			right.y = 0f;
			Vector3 vector2 = forward * vector.y + right * vector.x;
			float num3 = 1f;
			if (_prog != null)
			{
				num3 *= _prog.GetSpeedMul();
			}
			if (Time.time < _slimeSlowUntil)
			{
				num3 *= 0.5f;
			}
			Vector3 vector3 = vector2 * (num2 * num3);
			if (Time.time < _slimeRootUntil)
			{
				vector3 = Vector3.zero;
			}
			UpdateLadder(vector, forward);
			bool climbing = _activeLadder != null;
			bool flag = !climbing && _cc.isGrounded && _verticalVelocity.y <= 0.01f;
			if (flag)
			{
				if (_glidingNow && _prog != null && _prog.HasGlideLanding)
				{
					_glideBuffUntil = Time.time + 3f;
					Collider[] array = Physics.OverlapSphere(base.transform.position, 3f);
					for (int i = 0; i < array.Length; i++)
					{
						ZombieEnemy componentInParent = array[i].GetComponentInParent<ZombieEnemy>();
						if (componentInParent != null && !componentInParent.IsDead)
						{
							Vector3 dir = componentInParent.transform.position - base.transform.position;
							componentInParent.AddKnockback(dir, 10f);
						}
					}
				}
				_glidingNow = false;
				if (_verticalVelocity.y < 0f)
				{
					_verticalVelocity.y = -2f;
				}
				_airJumps = 0;
			}
			float skillGrowth = _prog != null ? _prog.SkillLevelScale() - 1f : 0f;
			bool flag2 = false;
			float num4 = ((_prog != null) ? _prog.GetJumpHeightMul() : 1f);
			if (climbing)
			{
				_verticalVelocity = Vector3.zero;
				if (Time.time >= _slimeRootUntil)
				{
					// At the top keep moving toward the landing while still using the CC collision path.
					float stepOntoLanding = vector.y > 0f && _activeLadder.AtTop(_cc) ? 2.5f * vector.y : 0f;
					vector3 = (Vector3.up * (2.8f * vector.y) - _activeLadder.transform.right * stepOntoLanding
						+ right * (2f * vector.x)) * num3;
				}
			}
			else if (input.JumpPressed && flag)
			{
				_verticalVelocity.y = 5f * num4;
				flag2 = true;
			}
			else if (input.JumpPressed && !flag && _prog != null && _prog.CanExtraJump && _airJumps < _prog.GetMaxAirJumps() && _verticalVelocity.y < 2f)
			{
				_airJumps++;
				_verticalVelocity.y = 5f * num4 * Mathf.Pow(0.9f, _airJumps) * _prog.GetJumpBoost()
					* Mathf.Lerp(1f, 1.25f, skillGrowth);
				flag2 = true;
			}
			// 先施加重力，再限制滑翔降速，使实际下降速度不随帧时长偏离上限。
			if (!climbing) _verticalVelocity.y += -15f * Time.deltaTime;
			float glideFallSpeed = Mathf.Lerp(GlideFallSpeed, 0.8f, skillGrowth);
			bool glideNow = !climbing && !flag2 && !flag && input.JumpHeld && _verticalVelocity.y <= -glideFallSpeed
			                && _prog != null && _prog.HasGlide;
			_glidingNow = glideNow;
			if (glideNow)
			{
				_verticalVelocity.y = -glideFallSpeed;
				vector3 *= GlideSpeedMul;
			}
			// 【2026-12-02 平滑击退】把待释放冲量按 0.25s 铺开转入当前位移，再统一衰减 ——
			// 屠夫鬼手/母体践踏的拉拽读作连续位移，不再是一帧硬跳（画面跳动的主因）
			if (_knockPending.sqrMagnitude > 1E-06f)
			{
				Vector3 knockStep = _knockPending * Mathf.Clamp01(Time.deltaTime / 0.25f);
				if (knockStep.sqrMagnitude >= _knockPending.sqrMagnitude)
				{
					knockStep = _knockPending;
				}
				_knockPending -= knockStep;
				_externalImpulse += knockStep;
			}
			_externalImpulse = Vector3.Lerp(_externalImpulse, Vector3.zero, 6f * Time.deltaTime);
			// 【2026-12-02 漂浮回归修复（P3）】蹲下高度变化必须在 MoveSplit 之前完成 ——
			// 之前在 Move 之后 Lerp 改 _cc.height/center：胶囊贴墙时"长高"会把底部挤进墙体，
			// CharacterController 的 depenetration 解算把人沿墙面往上顶（[AIR] 日志 vy=+2.35
			// 站在 Concrete_wall 顶部 y=4.0，其他人正常=AI 无 CC），表现为"漂浮在空中"，
			// 且被隐形托在墙顶走不动 = 观感上的"空气墙"（P1 取证结论：碰撞构建合规无违规）
			bool crouchNow = !IsZombieForm && Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed;
			float targetH = crouchNow ? 1.0f : 1.8f;
			if (Mathf.Abs(_cc.height - targetH) > 0.01f)
			{
				// 【2026-12-02 防"骑墙上顶"的正解】起身（高度变大）前先检查头顶净空：
				// 被挡住就维持当前高度（保持蹲姿）。这样胶囊永远不会"长高"挤进墙体，
				// 也就不会触发 CharacterController 的 depenetration 向上顶人 —— 这替代了
				// 之前那套"贴墙就清零上升速度"的粗暴做法（那会让垂直墙边无法跳跃）。
				if (targetH > _cc.height + 0.005f && !HasHeadroomForHeight(targetH))
				{
					targetH = _cc.height;
				}
				_cc.height = Mathf.Lerp(_cc.height, targetH, 15f * Time.deltaTime);
				_cc.center = new Vector3(0f, _cc.height * 0.5f, 0f);
			}
			// 【2026-12-04 修"开局被BOT推着走"】CC.Move 前确定性实体让位 —— BOT 本帧压进
			// 玩家胶囊的重叠在此刻立即弹开实体，depenetration 永远不会顶开玩家。
			// （BOT 侧 Update 尾部钳制会被提前 return 分支跳过，且脚本执行顺序不可控：
			// 玩家 CC.Move 若排在 BOT Update 之后，本帧新重叠必被顶开 —— 只有玩家侧
			// 同帧同脚本调用才能保证时序确定）
			if (!IsZombieForm)
			{
				EjectEntitiesFromBody();
			}

			// 【2026-12-05】鬼手平滑拉拽 —— 0.2s 内分帧推进；期间忽略输入位移，
			// 与 CC.Move 同帧执行，遇到墙体由 CharacterController 碰撞拦停（不再瞬移穿墙）
			// 拉拽严格限制在水平面：Y 固定为拉拽起点高度，绝不产生上下位移
			if (_pullActive)
			{
				_pullElapsed += Time.deltaTime;
				float k = Mathf.Clamp01(_pullElapsed / PullDuration);
				float smooth = k * k * (3f - 2f * k);
				Vector3 desired = Vector3.Lerp(_pullStart, _pullTarget, smooth);
				desired.y = _pullStart.y;
				_pullSpeed = (desired - base.transform.position) / Mathf.Max(Time.deltaTime, 0.0001f);
				_pullSpeed.y = 0f;
				vector3 = Vector3.zero;
				if (k >= 1f)
				{
					_pullActive = false;
					_pullSpeed = Vector3.zero;
				}
			}
			else
			{
				_pullSpeed = Vector3.zero;
			}

			MoveSplit(_cc, (vector3 + _verticalVelocity + _externalImpulse + _pullSpeed) * Time.deltaTime);
			// 脚步声 —— 按实际水平速度累计步幅：蹲/走/冲刺/僵尸形态的步距与音量不同
			// 速度取"输入目标速度"与"CC 实际速度"的较大值：CC.velocity 在分子步移动时
			// 只反映最后一小步、会被低估，单看它容易漏掉脚步
			float stepSpeed = Mathf.Max(
				new Vector3(vector3.x, 0f, vector3.z).magnitude,
				new Vector3(_cc.velocity.x, 0f, _cc.velocity.z).magnitude);
			bool sprinting = input.SprintHeld && !crouched && !IsZombieForm;
			if (_cc.isGrounded && stepSpeed > 0.6f)
			{
				_footstepMeter += stepSpeed * Time.deltaTime;
				float stride = IsZombieForm ? 1.8f : (crouched ? 1.5f : (sprinting ? 2.6f : 2.0f));
				if (_footstepMeter >= stride)
				{
					_footstepMeter = 0f;
					FpsSfx.PlayFootstep(crouched, sprinting, IsZombieForm);
				}
			}
			else
			{
				_footstepMeter = Mathf.Max(0f, _footstepMeter - Time.deltaTime * 2f);
			}
			if (_eyeHeightNode != null)
			{
				// 眼高跟随【实际胶囊高度】而不是按键状态 —— 头顶被挡、起身失败时视角不会突然抬高
				float standRatio = Mathf.Clamp01((_cc.height - 1f) / 0.8f);
				float eyeTarget = _camBaseEyeLocalY * Mathf.Lerp(0.5f, 1f, standRatio);
				Vector3 ep = _eyeHeightNode.localPosition;
				if (Mathf.Abs(ep.y - eyeTarget) > 0.005f)
				{
					ep.y = Mathf.Lerp(ep.y, eyeTarget, 15f * Time.deltaTime);
					_eyeHeightNode.localPosition = ep;
				}
			}
			_airDiagTimer -= Time.deltaTime;
			if (_airDiagTimer <= 0f)
			{
				_airDiagTimer = 1f;
				if (!_cc.isGrounded && !float.IsNaN(groundY) && base.transform.position.y > groundY + 2f)
				{
					int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
					string arg = "none";
					if (Physics.Raycast(base.transform.position + Vector3.up * 0.2f, Vector3.down, out var hitInfo, 80f, layerMask, QueryTriggerInteraction.Ignore))
					{
						arg = $"{hitInfo.collider.name}@{hitInfo.point.y:0.0}(ly={hitInfo.collider.gameObject.layer})";
					}
					Debug.Log($"[AIR] y={base.transform.position.y:0.0} groundY={groundY:0.0} " + $"vy={_verticalVelocity.y:0.00} grounded={_cc.isGrounded} below={arg}");
				}
			}
			Animator currentViewAnimator = CurrentViewAnimator;
			if (currentViewAnimator != null)
			{
				currentViewAnimator.SetFloat("Walk", Mathf.Clamp01(vector3.magnitude / 7f));
			}
		}

		/// <summary>
		/// 起身头顶净空检查 —— 胶囊从脚底到目标高度的空间是否被墙体/物体占用。
		/// 排除玩家自身及子物体碰撞体（CharacterController 本身也会被 Overlap 命中）。
		/// 半径取 0.9×CC 半径，避免贴着垂直墙时因"擦边"误判为无净空（垂直墙应允许起跳/起身）。
		/// </summary>
		private bool HasHeadroomForHeight(float targetHeight)
		{
			Vector3 feet = base.transform.position;
			float r = _cc.radius * 0.9f;
			Vector3 bottom = feet + Vector3.up * (r + 0.05f);
			Vector3 top = feet + Vector3.up * (targetHeight - r - 0.02f);
			if (top.y <= bottom.y)
			{
				return true;
			}
			int n = Physics.OverlapCapsuleNonAlloc(bottom, top, r, _occlusionBuf,
				~LayerMask.GetMask("MinimapHidden", "ViewModel"), QueryTriggerInteraction.Ignore);
			for (int i = 0; i < n; i++)
			{
				Collider c = _occlusionBuf[i];
				if (c == null)
				{
					continue;
				}
				if (c.transform.IsChildOf(base.transform) || c.gameObject == base.gameObject)
				{
					continue;
				}
				return false;
			}
			return true;
		}

		private void UpdateLadder(Vector2 input, Vector3 forward)
		{
			if (_pullActive)
			{
				_activeLadder = null;
				return;
			}
			if (_activeLadder != null && _activeLadder.isActiveAndEnabled && _activeLadder.TryClimb(_cc, forward, true, input.y)) return;
			_activeLadder = null;
			if (Mathf.Abs(input.y) < 0.1f || Time.time < _slimeRootUntil) return;
			foreach (var ladder in BspLadderVolume.Active)
			{
				if (!ladder.TryClimb(_cc, forward, false, input.y)) continue;
				_activeLadder = ladder;
				break;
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

		private void HandleWeaponActions(FpsInput input)
		{
			if (_weapons == null)
			{
				return;
			}
			// 【2026-12-06 备弹补充】按当前等级动态刷新备弹上限（满 100% → 无限备弹）
			RefreshReserveAmmoBonus();
			if (IsZombieForm)
			{
				if (_zombieProxy != null)
				{
					_zombieProxy.transform.position = base.transform.position;
					// 【2026-12-06】僵尸被动技能计时（猎犬召唤）；替身的 ZombieEnemy.Update 被禁用，需要手动推进
					_zombieProxy.TickPassiveSkills(Time.deltaTime);
					// 【2026-12-16】机制型接触感染同样需要替身手动推进
					_zombieProxy.TickTouchInfection();
					// 僵尸按 4 使用兽颅（唯一保留的僵尸主动技能）
					if (Keyboard.current != null && Keyboard.current.digit4Key.wasPressedThisFrame)
					{
						bool ok = _zombieProxy.TryUseSkull(GetZombieSkullAimPoint());
						if (!ok) Debug.Log("[FpsPlayer] 兽颅不可用：" + _zombieProxy.LastSkullFail);
					}
				}
				HandleZombieClaw(input);
				return;
			}
			WeaponBase weaponBase = _weapons[_weaponIndex];
			if (weaponBase.Kind == WeaponKind.Sniper && input.AdsPressed && !weaponBase.IsReloading)
			{
				CycleZoom();
			}
			bool flag = Time.time < _disarmUntil;
			// 【2026-12-03 幽灵猎手】强制近战 —— 换弹/数字键/Q切枪全部短路，武器锁死在 Knife 槽
			if (_isGhostHunter)
			{
				if (_weaponIndex != 2) SwitchWeapon(2);
				HandleGhostHunterMelee(input, _weapons[2]);
				return;
			}
			bool shellInserted = false;
			// 【2026-12-06 高速填装满值】换弹瞬间完成 —— 不再等待换弹计时
			if (weaponBase.IsReloading && _prog != null && _prog.HasInstantReload)
			{
				weaponBase.FinishReloadInstant();
			}
			else
			{
				shellInserted = weaponBase.TickReload(Time.deltaTime * ((_prog != null) ? _prog.GetReloadSpeedMul() : 1f));
			}
			TickReloadAnimationSpeed(weaponBase);
			if (shellInserted && weaponBase.UsesShellReload && weaponBase.IsReloading)
			{
				// 霰弹枪逐发装填 —— 每装一发重播一次泵动动作
				RestartShellReloadAnimation(weaponBase);
			}
			_fireCooldown -= Time.deltaTime;
			_switchCooldown -= Time.deltaTime;
			if (input.ReloadPressed && !weaponBase.IsReloading && _switchCooldown <= 0f && weaponBase.TryStartReload())
			{
				if (_prog != null && _prog.HasInstantReload) weaponBase.FinishReloadInstant();
				else StartReloadAnimation(weaponBase);
			}
			Keyboard current = Keyboard.current;
			if (current != null)
			{
				// 【2026-12-05 修"按4有时没反应"】数字键不再被 _switchCooldown 拦截：
				// 之前切枪/投掷后有 0.35s 冷却，期间按 4 直接被忽略 → 表现为"有时能切，有时空的"。
				// SwitchWeapon 内部本身有幂等校验（同槽直接返回），这里放开只影响响应速度。
				if (current.digit1Key.wasPressedThisFrame && _weaponIndex != 0)
				{
					SwitchWeapon(0);
				}
				else if (current.digit2Key.wasPressedThisFrame && _weaponIndex != 1)
				{
					SwitchWeapon(1);
				}
				else if (current.digit3Key.wasPressedThisFrame && _weaponIndex != 2)
				{
					SwitchWeapon(2);
				}
				else if (current.digit4Key.wasPressedThisFrame)
				{
					if (_weaponIndex != 3)
					{
						SwitchWeapon(3);
					}
					else
					{
						// 【2026-12-05】按 4 循环时强制显示手中投掷物 ——
						// 避免投掷后 0.85s 隐藏窗口内按 4 看起来"空手"
						CycleThrowable(forceShowHeldItem: true);
						// 【2026-12-06 修"按4切到空武器"】当前投掷物已耗尽且没有其它有弹药的投掷物时，
						// 直接退回主武器，不留在空的4号槽。
						if (_weapons == null || _weapons.Length <= 3
						    || _weapons[3] == null || _weapons[3].CurrentAmmo <= 0)
						{
							SwitchWeapon(0);
						}
					}
				}
				else if (current.qKey.wasPressedThisFrame && _lastWeaponIndex >= 0 && _lastWeaponIndex != _weaponIndex)
				{
					SwitchWeapon(_lastWeaponIndex);
				}
			}
			if (weaponBase.Kind == WeaponKind.Throwable)
			{
				HandleThrowCharge(input, weaponBase);
				return;
			}
			// 【2026-12-06 霰弹枪逐发装填】装填中弹匣非空 → 允许开火打断后续装填
			bool reloadCanFire = weaponBase.IsReloading && weaponBase.CanFireWhileReloading;
			bool flag2 = (!weaponBase.IsReloading || reloadCanFire) && _switchCooldown <= 0f && _fireCooldown <= 0f && !flag;
			if (weaponBase.IsMelee)
			{
				// 【2026-12-03 轻重击分化】左键轻击 = 即刻出手短间隔；右键重击 = 蓄力 → 挥砍 → 长后摇，
				// 伤害在挥出瞬间结算 —— 蓄力期间两种攻击输入都锁死，节奏差异肉眼可辨
				if (_heavyMeleeCharging || !flag2) return;
				if (input.AdsPressed)
				{
					StartHeavyMelee(weaponBase);
					return;
				}
				if (!input.FirePressed || !weaponBase.CanShoot) return;
				FireOnce(weaponBase, heavyMelee: false);
				_fireCooldown = LightMeleeCooldown;
				PlayFireAnimation();
				return;
			}
			// 装填中只认"新的点击"（按住不自动连打），普通射击仍走按住连发
			bool wantsFire = weaponBase.Kind == WeaponKind.Throwable
				? input.FirePressed
				: (reloadCanFire ? input.FirePressed : input.FireHeld);
			if (!(wantsFire && flag2))
			{
				return;
			}
			if (!weaponBase.CanShoot)
			{
				if (weaponBase.Kind != WeaponKind.Throwable && weaponBase.TryStartReload())
				{
					if (_prog != null && _prog.HasInstantReload) weaponBase.FinishReloadInstant();
					else StartReloadAnimation(weaponBase);
				}
				return;
			}
			if (weaponBase.IsReloading)
			{
				weaponBase.CancelReload();   // 逐发装填中开火 → 取消后续装填
			}
			FireOnce(weaponBase);
			_fireCooldown = 1f / Mathf.Max(weaponBase.FireRate, 0.01f);
			PlayFireAnimation();
			// 【2026-12-04 用户需求】开镜状态开枪 → 立即退出倍镜（镜消失），
			// RescopeDelay 后自动回到原倍率 —— 不允许一直开着镜连续射击
			if (weaponBase.Kind == WeaponKind.Sniper && _zoomStep > 0)
			{
				_rescopeStep = _zoomStep;
				_zoomStep = 0;
				ApplyZoom();
				_rescopeAt = Time.time + RescopeDelay;
			}
			if (weaponBase.Kind != WeaponKind.Throwable && !_isHero && weaponBase.CurrentAmmo <= 0
			    && (weaponBase.InfiniteReserve || weaponBase.ReserveAmmo > 0)
			    && !weaponBase.IsReloading && weaponBase.TryStartReload())
			{
				if (_prog != null && _prog.HasInstantReload) weaponBase.FinishReloadInstant();
				else StartReloadAnimation(weaponBase);
			}
		}

		/// <summary>
		/// 【2026-12-06 备弹补充】把当前等级的备弹加成同步到所有枪械（含武器箱换枪后的新枪）。
		/// 满 100% 时 ApplyReserveBonus 会置 InfiniteReserve，HUD 显示「无限」。
		/// </summary>
		private void RefreshReserveAmmoBonus()
		{
			if (_prog == null || _weapons == null) return;
			float bonus = _prog.GetReserveAmmoMul();
			bool infiniteMag = _prog.HasInstantReload;
			for (int i = 0; i < _weapons.Length; i++)
			{
				WeaponBase w = _weapons[i];
				if (w == null) continue;
				w.ApplyReserveBonus(bonus);
				w.ApplyInfiniteMagazine(infiniteMag);
			}
		}

		/// <summary>playVisuals=false：不播挥砍动画/摆臂（重击蓄力协程全程接管视觉，伤害结算时传 false 防止重播打断）</summary>
		private void FireOnce(WeaponBase weapon, bool heavyMelee = false, bool playVisuals = true)
		{
			if (_camera == null)
			{
				return;
			}
			if (weapon.Kind == WeaponKind.Throwable)
			{
				ThrowGrenade(weapon);
				return;
			}
			if (!_isHero)
			{
				weapon.ConsumeShot();
			}
			_shotStaggered.Clear();   // 新的一枪：重置"每僵尸一次硬直"记录
			// 开火音效（近战=挥刀声；枪械按武器类型取不同素材/音高）
			FpsSfx.PlayWeaponFire(weapon, heavyMelee);
			float num = weapon.Damage;
			if (weapon.IsMelee && heavyMelee)
			{
				num *= 2f;
			}
			if (Time.time < _damageBoostUntil)
			{
				num *= 2f;
			}
			if (_match != null)
			{
				num *= _match.MoraleBonusMul;
			}
			if (_isHero)
			{
				num *= 3f;
				if (weapon.IsMelee)
				{
					num = 1500f;
				}
			}
			// 【2026-12-03 终结者模式】幽灵猎手近战 —— 轻击 1000 / 重击 4000（右键重击）
			if (_isGhostHunter && weapon.IsMelee)
			{
				num = heavyMelee ? BioZConfig.HunterMeleeHeavy : BioZConfig.HunterMeleeLight;
			}
			bool lethalKill = false;
			float pierce = 0f;
			if (_prog != null)
			{
				if (!weapon.IsMelee && weapon.Kind != WeaponKind.Throwable)
				{
					num *= (1f + _prog.GetGunDamageMul()) * _prog.GetGlassCannonGunMultiplier();
					if (weapon.Kind == WeaponKind.Pistol)
					{
						num *= 1f + _prog.GetPistolDamageMul();
					}
					else if (weapon.Kind == WeaponKind.Smg)
					{
						num *= 1f + _prog.GetSmgMasterMul();
					}
					else if (weapon.Kind == WeaponKind.Shotgun)
					{
						num *= 1f + _prog.GetShotgunMasterMul();
					}
					else if (weapon.Kind == WeaponKind.Sniper)
					{
						num *= 1f + _prog.GetSniperMasterMul();
					}
				}
				else
				{
					num *= 1f + _prog.GetMeleeDamageMul();
					if (_prog.HasMeleeHeavy)
					{
						num *= _prog.GetMeleeHeavyMul();
					}
				}
				if (Time.time < _glideBuffUntil)
				{
					num *= 1.3f;
				}
				pierce = _prog.GetArmorPierce();
				if (weapon.IsMelee)
				{
					float meleeComboEvery = _prog.GetMeleeComboEvery();
					if (meleeComboEvery >= 2f)
					{
						_meleeComboCount++;
						if (_meleeComboCount >= (int)meleeComboEvery)
						{
							_meleeComboCount = 0;
							num *= 3f;
						}
					}
				}
				if (_prog.HasActive(MutationEffect.LethalEdge))
				{
					lethalKill = true;
					num = 99999f;
				}
			}
			_lastCombatTime = Time.time;
			if (!weapon.IsMelee && !IsZombieForm && _switchRewardUntil > 0f)
			{
				if (Time.time < _switchRewardUntil && (_match == null || _match.DamageAllowed))
					num *= 1f + (_prog != null ? _prog.GetWeaponSwitchReward() : 0f);
				_switchRewardUntil = 0f;
			}
			float range = (weapon.IsMelee ? weapon.MeleeRange : 200f);
			Transform transform = _camera.transform;
			int num2 = ((weapon.PelletCount <= 1) ? 1 : weapon.PelletCount);
			float num3 = ((num2 > 1 && weapon.SpreadDeg > 0f) ? Mathf.Tan(weapon.SpreadDeg * (MathF.PI / 180f)) : 0f);
			float num4 = 0f;
			bool hasSurface = false;
			float bestSurfaceDist = float.MaxValue;
			Vector3 surfacePoint = default(Vector3);
			Vector3 surfaceNormal = Vector3.up;
			bool surfaceOnCharacter = false;
			for (int i = 0; i < num2; i++)
			{
				Vector3 dir = transform.forward;
				if (num3 > 0f)
				{
					dir = (transform.forward + transform.right * UnityEngine.Random.Range(0f - num3, num3) + transform.up * UnityEngine.Random.Range(0f - num3, num3)).normalized;
				}
				num4 += ShootOneRay(weapon, transform.position, dir, range, num, lethalKill, pierce, ref hasSurface, ref bestSurfaceDist, ref surfacePoint, ref surfaceNormal, ref surfaceOnCharacter, heavyMelee);
			}
			if (hasSurface)
			{
				BulletHolePool.Spawn(surfacePoint, surfaceNormal, surfaceOnCharacter);
			}
			if (_prog != null && num4 > 0f)
			{
				_prog.AddDamageXp(num4);
				_prog.AddEnergyDealt(num4);
			}
			if (!weapon.IsMelee)
			{
				// 【2026-12-04 用户需求】按武器数据结算后坐力 —— 每把枪的垂直上抬/水平抖动/
				// 回落速度都在 FpsWeaponFactory 里独立配置（RecoilVertical/Horizontal/Recovery），
				// 不再用一个全局 switch；连射时后坐会真实累积（回落速度慢的机枪更明显）。
				float num5 = weapon.RecoilVertical;
				// 开镜狙击：视野内后坐观感略缓（保留栓动狙击的强反馈，但避免镜内画面猛跳）
				if (weapon.Kind == WeaponKind.Sniper && _zoomStep > 0) num5 *= 0.8f;
				float num6 = weapon.RecoilHorizontal > 0f
					? UnityEngine.Random.Range(-weapon.RecoilHorizontal, weapon.RecoilHorizontal)
					: 0f;
				if (_prog != null)
				{
					float recoilReduce = _prog.GetRecoilReduce();
					num5 *= 1f - recoilReduce;
					num6 *= 1f - recoilReduce;
				}
				_recoilPitch += num5;
				_recoilYaw += num6;
				_lastShotTime = Time.time;
				AddViewmodelRecoilKick(num5, weapon.Kind);
				GunshotEvent gunshotEvent = new GunshotEvent();
				gunshotEvent.position = ((transform != null) ? transform.position : base.transform.position);
				GunshotEvent gunshotEvent2 = gunshotEvent;
				gunshotEvent2.radius = weapon.Kind switch
				{
					WeaponKind.Sniper => 38f, 
					WeaponKind.Lmg => 32f, 
					WeaponKind.Rifle => 30f, 
					WeaponKind.Smg => 28f, 
					WeaponKind.Shotgun => 24f, 
					_ => 20f, 
				};
				EventBus.Publish(gunshotEvent);
				Vector3 muzzleTip = GetMuzzleTip(transform);
				MuzzleFxPool.Spawn(muzzleTip, transform.forward);
				ShellEjectPool.Spawn(muzzleTip - transform.forward * 0.35f + transform.right * 0.06f, transform);
			}
			else
			{
				if (playVisuals)
				{
					PlayMeleeAnimation(heavyMelee);
					PlayMeleeSwing(heavyMelee);
					// 【2026-12-05】近战不再踢相机 —— 刀/拳不应该产生枪械式上下后坐，
					// 否则挥击瞬间会被误认为"模型上下猛跳"。视觉反馈只保留手臂挥砍。
				}
			}
		}

		// ================================================================
		// 【2026-12-03 轻重击分化】重击蓄力流程：
		//   右键按下 → 收刀蓄势 0.42s（蓄满定帧微颤）→ 猛然挥出（伤害/击退在此瞬间结算）
		//   → 0.9s 后摇。轻击即刻出手 0.55s 间隔 —— 两种攻击节奏与观感彻底区分
		// ================================================================
		private void StartHeavyMelee(WeaponBase weapon)
		{
			_heavyMeleeCharging = true;
			StartCoroutine(HeavyMeleeRoutine(weapon));
		}

		private System.Collections.IEnumerator HeavyMeleeRoutine(WeaponBase weapon)
		{
			int weaponIdx = _weaponIndex;
			// 蓄力表现：动画慢放（0.72 速覆盖蓄力+挥出全程）+ 视模型收刀蓄势（挥砍协程含蓄力段）
			PlayMeleeAnimation(heavy: true);
			PlayMeleeSwing(heavy: true);
			yield return new WaitForSeconds(HeavyMeleeWindup + 0.03f);

			// 蓄力期间换枪/死亡/变僵尸/缴械/换弹 —— 攻击作废不结算（视觉协程照常播完自动归位）
			if (_dead || IsZombieForm || _weapons == null || _weaponIndex != weaponIdx
				|| _weapons[weaponIdx] != weapon || weapon.IsReloading || Time.time < _disarmUntil)
			{
				_heavyMeleeCharging = false;
				_fireCooldown = Mathf.Max(_fireCooldown, 0.3f);
				yield break;
			}

			// 挥出瞬间结算伤害/击退 —— 视觉由蓄力协程全程接管，不重复播
			FireOnce(weapon, heavyMelee: true, playVisuals: false);
			// 【2026-12-05】重击也不再踢相机（原因同上：避免挥击时视角上下猛跳）
			_fireCooldown = HeavyMeleeRecover;
			_heavyMeleeCharging = false;
		}

		private float ShootOneRay(WeaponBase weapon, Vector3 origin, Vector3 dir, float range, float dmg, bool lethalKill, float pierce, ref bool hasSurface, ref float bestSurfaceDist, ref Vector3 surfacePoint, ref Vector3 surfaceNormal, ref bool surfaceOnCharacter, bool heavyMelee = false)
		{
			int num = Physics.RaycastNonAlloc(origin, dir, _shotBuf, range);

			// 【2026-12-09 修"隔墙打到后面僵尸 / 飙血但血条不变 / 瞄头不暴击"】
			// 旧版遍历全部命中、只挑"最近的 IDamageable"，完全不看中间是否隔着墙/栏杆/箱体：
			// 从高处往下打时射线会穿过护栏或平台边缘，结算给后面那只僵尸 ——
			// 血溅在后面目标身上，玩家看到的前排敌人血条不动，瞄它的头也永远不暴击。
			// 现在改为两段判定：① 先求最近世界遮挡距离；② 只接受遮挡之前的 IDamageable。
			float blockDist = float.MaxValue;
			RaycastHit blockHit = default(RaycastHit);
			bool hasBlock = false;
			for (int i = 0; i < num; i++)
			{
				RaycastHit h = _shotBuf[i];
				if (h.collider.isTrigger) continue;                                                 // 触发体不算遮挡
				if (h.collider.transform.IsChildOf(base.transform)) continue;                       // 自身/枪模
				if (h.collider.GetComponentInParent<MercAIController>() != null) continue;          // 友军（保持原有穿透口径）
				if (h.collider.GetComponentInParent<IDamageable>() != null) continue;               // 角色不算世界遮挡
				if (h.distance < blockDist)
				{
					blockDist = h.distance;
					blockHit = h;
					hasBlock = true;
				}
			}

			float num2 = float.MaxValue;
			IDamageable damageable = null;
			Vector3 hitPoint = origin + dir * range;
			Vector3 hitNormal = -dir;
			for (int i = 0; i < num; i++)
			{
				RaycastHit h = _shotBuf[i];
				if (h.collider.isTrigger) continue;
				if (h.collider.transform.IsChildOf(base.transform)) continue;
				if (h.collider.GetComponentInParent<MercAIController>() != null) continue;
				IDamageable componentInParent = h.collider.GetComponentInParent<IDamageable>();
				if (componentInParent == null || componentInParent.IsDead) continue;
				if (h.distance >= blockDist - 0.01f) continue;   // 被墙/栏杆/箱体挡住 —— 不能隔山打牛
				if (h.distance < num2)
				{
					num2 = h.distance;
					damageable = componentInParent;
					hitPoint = h.point;
					hitNormal = h.normal;
				}
			}

			// 当前目标的根胶囊可能比头更靠前，允许射线继续到这只僵尸的头部，但不能穿越世界遮挡。
			bool headshot = false;
			if (!weapon.IsMelee)
			{
				float headLimit = Mathf.Min(range, blockDist - 0.01f);
				if (damageable is ZombieEnemy bodyTarget && bodyTarget.TryRaycastHead(origin, dir, headLimit, out float ownHeadDist))
				{
					headshot = true;
					hitPoint = origin + dir * ownHeadDist;
					hitNormal = -dir;
				}

				// 头部伸出根胶囊时，单独参与最近目标筛选；不抢占更靠前的其他角色。
				var zombies = _match?.Zombies;
				for (int i = 0; zombies != null && i < zombies.Count; i++)
				{
					var candidate = zombies[i];
					if (candidate == null || candidate == damageable
						|| !candidate.TryRaycastHead(origin, dir, Mathf.Min(headLimit, num2), out float headDist)) continue;
					num2 = headDist;
					damageable = candidate;
					hitPoint = origin + dir * headDist;
					hitNormal = -dir;
					headshot = true;
				}
			}

			// 弹孔/血雾落点：目标比遮挡近 → 打在角色上；否则落在最近的墙面上
			if (!weapon.IsMelee)
			{
				if (damageable != null && num2 < bestSurfaceDist)
				{
					bestSurfaceDist = num2;
					hasSurface = true;
					surfacePoint = hitPoint;
					surfaceNormal = hitNormal;
					surfaceOnCharacter = true;
				}
				else if (hasBlock && blockDist < bestSurfaceDist)
				{
					bestSurfaceDist = blockDist;
					hasSurface = true;
					surfacePoint = blockHit.point;
					surfaceNormal = blockHit.normal;
					surfaceOnCharacter = false;
				}
			}
			if (damageable == null)
			{
				return 0f;
			}
			// 【2026-12-09 用户需求】回合结束（时间到/胜负已定）后子弹不再造成任何伤害/击退，
			// 也不结算击杀与经验，直到下一回合开始。
			if (_match != null && !_match.DamageAllowed)
			{
				return 0f;
			}
			float num3 = dmg * weapon.FalloffMul(num2);
			ZombieEnemy zombieEnemy = damageable as ZombieEnemy;
			// 【2026-12-09 用户需求】重生出生保护 1 秒 —— 子弹不结算伤害/击退/经验/击杀，
			// 避免"无敌僵尸被打得乱飘、还涨经验"。
			if (zombieEnemy != null && zombieEnemy.IsSpawnInvulnerable)
			{
				return 0f;
			}
			if (_prog != null && weapon.Kind != WeaponKind.Throwable && damageable is Component target)
			{
				num3 *= _prog.GetFrontAssaultMultiplier(target.transform, transform.position);
			}
			if ((object)zombieEnemy != null)
			{
				// 霰弹枪多弹丸仍只触发一次硬直；爆头结果沿用已通过遮挡检查的射线判定。
				bool firstStagger = !_shotStaggered.Contains(zombieEnemy);
				if (firstStagger) _shotStaggered.Add(zombieEnemy);
				float hpBeforeHit = zombieEnemy.HpValue;
				zombieEnemy.TakeDamage(num3, hitPoint, weapon.IsMelee || lethalKill, pierce, weapon.Kind,
					"你", headshot: headshot, applyStagger: firstStagger, fromLocalPlayer: true,
					directHumanGunSource: !weapon.IsMelee && !IsZombieForm ? this : null);
				if (!IsZombieForm && zombieEnemy.HpValue < hpBeforeHit && _match is BiochemicalZMatch bioZ)
					bioZ.MarkHuntingHit(this, zombieEnemy);
				if (lethalKill && _prog != null)
				{
					_prog.TryConsumeActive(MutationEffect.LethalEdge);
				}
				// 【2026-12-02 武器击退数据化】基础值来自 WeaponBase.Knockback（霰弹>狙击>步枪>机枪>冲锋>手枪）；
				// 近战重击 ×3.6（重击 >> 轻击）；技能"重击/全力重击"的击退在此**叠加**，方便后续扩展
				// 【2026-12-02 用户需求】所有武器击退进一步削弱（全局系数见 ZombieEnemy.WeaponKnockbackScale）
				float kb = weapon.Knockback * ZombieEnemy.WeaponKnockbackScale;
				if (weapon.IsMelee && heavyMelee)
				{
					kb *= 3.6f;
				}
				if (weapon.IsMelee && _prog != null)
				{
					float skillKb = _prog.GetMeleeKnockback();
					if (skillKb <= 0f && _prog.HasMeleeHeavy)
					{
						skillKb = 6f;
					}
					kb += skillKb * (heavyMelee ? 2f : 1f);
					// 【2026-12-06】「重击」技能命中：对没有「坚持不懈」的僵尸打出短暂硬直
					if (firstStagger && skillKb > 0f) zombieEnemy.ApplySkillStagger(0.4f);
				}
				if (kb > 0f && firstStagger)
				{
					Vector3 kbDir = zombieEnemy.transform.position - base.transform.position;
					zombieEnemy.AddKnockback(kbDir, kb);
				}
			}
			else
			{
				damageable.TakeDamage(num3, hitPoint);
			}
			if (_match != null && damageable.IsDead)
			{
				_match.OnPlayerKill();
			}
			return num3;
		}

		private void SwitchWeapon(int index)
		{
			if (_weapons == null || index < 0 || index >= _weapons.Length || index == _weaponIndex)
			{
				return;
			}
			if (index == 3 && _throwables != null && _throwables.Count > 0)
			{
				bool flag = false;
				for (int i = 0; i < _throwables.Count; i++)
				{
					if (_throwables[i] != null && _throwables[i].CurrentAmmo > 0)
					{
						flag = true;
						break;
					}
				}
				if (!flag)
				{
					Debug.Log("[FpsPlayer] 投掷物已耗尽 —— 无法切换到 4 号槽");
					return;
				}
				if (_weapons[3] == null || _weapons[3].CurrentAmmo <= 0)
				{
					CycleThrowable();
				}
				if (_weapons[3] == null || _weapons[3].CurrentAmmo <= 0)
				{
					return;
				}
				// 【2026-12-05】只在类型变化/缺失时重建，避免每次切 4 都销毁重建导致偶发空手
				if (_viewmodels[3] == null || !_builtThrowableKindKnown
				    || _builtThrowableKind != _weapons[3].ThrowKind)
				{
					RebuildThrowableViewmodel();
				}
				// 投掷后 HideHeldThrowable 会把手里的模型隐藏 0.85s；切回 4 号槽时
				// 立即取消恢复等待并显示，避免"切到投掷槽但手里是空的"。
				if (_throwHeldRestore != null)
				{
					StopCoroutine(_throwHeldRestore);
					_throwHeldRestore = null;
				}
				if (_throwHeldItem != null)
				{
					_throwHeldItem.SetActive(true);
				}
			}
			_throwChargeStart = -1f;
			RestoreThrowVm();   // 【2026-12-01】切枪/重建时把蓄力姿态恢复，避免手臂卡在"收手"姿势
			if (_viewAnimators != null)
			{
				if (_viewAnimators.Length > 2 && _viewAnimators[2] != null)
				{
					_viewAnimators[2].speed = 1f;
				}
				if (_viewAnimators.Length > 3 && _viewAnimators[3] != null)
				{
					_viewAnimators[3].speed = 1f;
				}
			}
			WeaponBase weaponBase = _weapons[_weaponIndex];
			_ = _weapons[index];
			_switchCooldown = 0.35f;
			_fireCooldown = 0.2f;
			// 切枪音效 —— 校验全部通过、确实发生切换时才播放
			FpsSfx.PlayWeaponSwitch();
			if (weaponBase != null && weaponBase.IsReloading)
			{
				weaponBase.IsReloading = false;
				weaponBase.ReloadTimer = 0f;
			}
			_lastWeaponIndex = _weaponIndex;
			_weaponIndex = index;
			if (!IsZombieForm && (_lastWeaponIndex == 0 && index == 1 || _lastWeaponIndex == 1 && index == 0)
				&& _weapons[_lastWeaponIndex] != null && _weapons[index] != null
				&& Time.time >= _switchRewardReadyAt && (_match == null || _match.DamageAllowed)
				&& _prog != null && _prog.GetWeaponSwitchReward() > 0f)
			{
				_switchRewardUntil = Time.time + BioZConfig.WeaponSwitchRewardWindow;
				_switchRewardReadyAt = Time.time + BioZConfig.WeaponSwitchRewardCooldown;
			}
			_zoomStep = 0;
			ApplyZoom();
			ApplyWeaponVisual();
		}

		private void CycleZoom()
		{
			_zoomStep = (_zoomStep + 1) % ZoomMuls.Length;
			_rescopeAt = -1f;   // 手动操作开镜 → 取消待回镜任务（避免延时后二次切档）
			ApplyZoom();
			Debug.Log($"[FpsPlayer] AWP 瞄准镜 ×{ZoomMul}");
		}

		private void ApplyZoom()
		{
			if (!(_camera == null))
			{
				_camera.fieldOfView = Mathf.Clamp(_baseFov / ZoomMul, 8f, 80f);
				bool flag = _zoomStep > 0 && !IsZombieForm && !_dead;
				if (_weaponCamera != null)
				{
					_weaponCamera.enabled = !flag;
				}
				SniperScopeOverlay.SetVisible(flag);
			}
		}

		private void CycleThrowable(bool forceShowHeldItem = false)
		{
			if (_throwables == null || _throwables.Count == 0)
			{
				return;
			}
			int throwableIndex = _throwableIndex;
			bool switched = false;
			for (int i = 1; i <= _throwables.Count; i++)
			{
				int num = (throwableIndex + i) % _throwables.Count;
				if (_throwables[num].CurrentAmmo > 0)
				{
					EquipThrowable(num);
					switched = true;
					break;
				}
			}
			// 【2026-12-05】如果 4 号槽当前引用为空/没弹药（异常状态），补一轮包含当前索引的扫描 ——
			// 旧循环从"下一个"开始，会跳过唯一有弹药的那一种 → 按 4 切到空槽。
			if (!switched && (_weapons == null || _weapons.Length < 4
			                  || _weapons[3] == null || _weapons[3].CurrentAmmo <= 0))
			{
				for (int i = 0; i < _throwables.Count; i++)
				{
					if (_throwables[i].CurrentAmmo > 0)
					{
						EquipThrowable(i);
						switched = true;
						break;
					}
				}
			}
			// 【2026-12-05】没有其他可切换的投掷物（只有当前这一种有弹药）时，
			// 不再什么都不做 —— 若当前 4 号 viewmodel 缺失/类型对不上，补建一次，
			// 修复"按 4 切到投掷槽但手里是空的"。
			if (!switched && _weapons != null && _weapons.Length > 3
			    && _weapons[3] != null && _weapons[3].CurrentAmmo > 0
			    && (_viewmodels == null || _viewmodels[3] == null || !_builtThrowableKindKnown
			        || _builtThrowableKind != _weapons[3].ThrowKind))
			{
				RebuildThrowableViewmodel();
			}
			// 【2026-12-05】玩家主动按 4 循环时：取消"投掷后隐藏手里模型"的等待，立即显示
			if (forceShowHeldItem)
			{
				if (_throwHeldRestore != null)
				{
					StopCoroutine(_throwHeldRestore);
					_throwHeldRestore = null;
				}
				if (_throwHeldItem != null)
				{
					_throwHeldItem.SetActive(true);
				}
				if (_weaponIndex == 3) ApplyWeaponVisual();
			}
		}

		private void EquipThrowable(int inventoryIndex)
		{
			// 【2026-12-06】防御：绝不让 0 弹药的投掷物进入 4 号槽
			if (_throwables == null || inventoryIndex < 0 || inventoryIndex >= _throwables.Count)
			{
				return;
			}
			WeaponBase next = _throwables[inventoryIndex];
			if (next == null || next.CurrentAmmo <= 0)
			{
				return;
			}
			_throwableIndex = inventoryIndex;
			_weapons[3] = next;
			if (_weaponIndex == 3)
			{
				// 已持投掷物时按 4 循环切换投掷类型 —— 同样给切枪反馈
				FpsSfx.PlayWeaponSwitch();
				RebuildThrowableViewmodel();
			}
			Debug.Log($"[FpsPlayer] 投掷装备切换 → {_weapons[3].Name} ×{_weapons[3].CurrentAmmo}");
		}

		private void RebuildThrowableViewmodel()
		{
			if (_viewmodels != null && _viewmodels.Length >= 4)
			{
				if (_viewmodels[3] != null)
				{
					UnityEngine.Object.Destroy(_viewmodels[3]);
				}
				_throwHeldItem = null;
				_throwBone = null;
				if (_throwHeldRestore != null)
				{
					StopCoroutine(_throwHeldRestore);
					_throwHeldRestore = null;
				}
				_viewmodels[3] = BuildThrowableViewmodel(_weapons[3].ThrowKind);
				_viewAnimators[3] = ((_viewmodels[3] != null) ? _viewmodels[3].GetComponent<Animator>() : null);
				_gunRenderers[3] = null;
				CacheArmsRoot(3, _viewmodels[3]);
				_builtThrowableKind = _weapons[3].ThrowKind;
				_builtThrowableKindKnown = true;
				ApplyWeaponVisual();
			}
		}

		private GameObject BuildThrowableViewmodel(ThrowableKind kind)
		{
			GameObject gameObject = BuildHandsRigViewmodel(WeaponKind.Throwable, kind);
			if (gameObject != null)
			{
				return gameObject;
			}
			GameObject gameObject2 = new GameObject("ViewModel_Throwable_" + kind);
			gameObject2.transform.SetParent(_viewmodelAnchor, worldPositionStays: false);
			gameObject2.transform.localPosition = new Vector3(0.18f, -0.16f, 0.4f);
			GameObject gameObject3 = CreateThrowableModel(kind);
			if (gameObject3 != null)
			{
				gameObject3.transform.SetParent(gameObject2.transform, worldPositionStays: false);
				gameObject3.transform.localPosition = Vector3.zero;
				NormalizeThrowableInHand(gameObject3, gameObject2.transform, 0.16f);
			}
			SetViewModelLayer(gameObject2);
			return gameObject2;
		}

		/// <summary>
		/// 实例化投掷武器模型并按 targetSize 归一化。
		/// modelCenter：模型几何中心在【模型根自身局部空间】的位置，供挂载后 localPosition=-center 做枢轴居中
		/// （纯本空间数学，挂到任何骨骼上都不会跨空间出错）。
		/// </summary>
		/// <summary>
		/// 实例化投掷武器模型：剥掉相机/灯光/碰撞/刚体与特效面片（Flame/SmokePuff/Sparks），
		/// 再把烘焙后的静态网格统一重建为 MeshRenderer（保留材质与正确包围盒）。
		/// 【不做尺寸归一化】——骨骼自带缩放（FBX 常 100 倍）无法在此预判，挂载后由
		/// NormalizeThrowableInHand 在 viewmodel 锚空间实测归一。
		/// </summary>
		private GameObject CreateThrowableModel(ThrowableKind kind)
		{
			GameObject gameObject = Resources.Load<GameObject>(ThrowablePrefabPath(kind));
			if (gameObject != null)
			{
				GameObject gameObject2 = UnityEngine.Object.Instantiate(gameObject);
				Camera[] componentsInChildren = gameObject2.GetComponentsInChildren<Camera>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					UnityEngine.Object.Destroy(componentsInChildren[i].gameObject);
				}
				Light[] componentsInChildren2 = gameObject2.GetComponentsInChildren<Light>(includeInactive: true);
				for (int i = 0; i < componentsInChildren2.Length; i++)
				{
					UnityEngine.Object.Destroy(componentsInChildren2[i].gameObject);
				}
				Collider[] componentsInChildren3 = gameObject2.GetComponentsInChildren<Collider>(includeInactive: true);
				for (int i = 0; i < componentsInChildren3.Length; i++)
				{
					UnityEngine.Object.Destroy(componentsInChildren3[i]);
				}
				Rigidbody[] componentsInChildren4 = gameObject2.GetComponentsInChildren<Rigidbody>(includeInactive: true);
				for (int i = 0; i < componentsInChildren4.Length; i++)
				{
					UnityEngine.Object.Destroy(componentsInChildren4[i]);
				}
				// 销毁无效 Animator（Flash 根节点有 enabled=1 controller=0 的 Animator，会干扰渲染）
				Animator[] anims = gameObject2.GetComponentsInChildren<Animator>(includeInactive: true);
				for (int i = 0; i < anims.Length; i++)
				{
					UnityEngine.Object.Destroy(anims[i]);
				}
				// 剥离爆炸/燃烧特效面片（Grenade-Mobile 预制体的 Flame/SmokePuff/Sparks）——
				// 留着会以巨大面片形式出现在 viewmodel 里（实机黄色大板事故）
				Renderer[] allRenderers = gameObject2.GetComponentsInChildren<Renderer>(includeInactive: true);
				foreach (Renderer r in allRenderers)
				{
					if (r == null)
					{
						continue;
					}
					if (r is SkinnedMeshRenderer skinned)
					{
						// 资产 AABB 错误（1~2mm）→ 默认会被视锥剔除；强制每帧按几何重算包围盒
						skinned.updateWhenOffscreen = true;
					}
					Material[] mats = r.sharedMaterials;
					bool isFx = false;
					string[] fxNames = { "Flame", "SmokePuff", "Sparks", "Glow", "Trail" };
					foreach (Material m in mats)
					{
						if (m == null)
						{
							continue;
						}
						foreach (string fx in fxNames)
						{
							if (m.name.IndexOf(fx, StringComparison.OrdinalIgnoreCase) >= 0)
							{
								isFx = true;
								break;
							}
						}
						if (isFx)
						{
							break;
						}
					}
					if (isFx)
					{
						UnityEngine.Object.Destroy(r.gameObject);
					}
				}
				// 拍平变换链：消除 Flash 子节点 scale=0.022 / Molotov Body Y=-6.6cm 这类
				// prefab 结构差异，让归一化永远只操作根节点 scale（一劳永逸）
				FlattenPrefabModel(gameObject2);
				return gameObject2;
			}
			string text = ((GraphicsSettings.currentRenderPipeline != null) ? "Universal Render Pipeline/Lit" : "Standard");
			Color color = kind switch
			{
				ThrowableKind.Frag => new Color(0.25f, 0.32f, 0.22f),
				ThrowableKind.Flash => new Color(0.85f, 0.88f, 0.9f),
				ThrowableKind.Smoke => new Color(0.55f, 0.55f, 0.6f),
				_ => new Color(0.75f, 0.45f, 0.15f),
			};
			Material material = new Material(Shader.Find(text))
			{
				color = color
			};
			GameObject gameObject3 = new GameObject("ThrowableModel_" + kind);
			GameObject obj = GameObject.CreatePrimitive((kind != 0) ? PrimitiveType.Cylinder : PrimitiveType.Sphere);
			obj.name = "Body";
			obj.transform.SetParent(gameObject3.transform, worldPositionStays: false);
			obj.transform.localScale = ((kind == ThrowableKind.Frag) ? new Vector3(0.1f, 0.1f, 0.1f) : new Vector3(0.06f, 0.12f, 0.06f));
			obj.transform.localPosition = Vector3.zero;
			MeshRenderer component = obj.GetComponent<MeshRenderer>();
			if (component != null)
			{
				component.material = material;
			}
			Collider[] componentsInChildren5 = gameObject3.GetComponentsInChildren<Collider>();
			for (int i = 0; i < componentsInChildren5.Length; i++)
			{
				UnityEngine.Object.Destroy(componentsInChildren5[i]);
			}
			return gameObject3;
		}

		/// <summary>
		/// 加载 prefab 并"拍平变换链"：把所有顶点烘焙到根节点局部空间，
		/// 再把所有渲染器统一重建为 MeshRenderer（localPosition=0, localScale=1），
		/// 删掉除根节点外的所有子节点。这样加载后的模型永远是"根节点 + 静态网格渲染器"的标准结构，
		/// 归一化只需要操作根节点 scale，一劳永逸消除 Flash/Molotov 这类有子节点偏移的 prefab 差异。
		/// 【2026-12-15】烘焙结果不能再挂 SkinnedMeshRenderer：BakeMesh(useScale:false) 的包围盒
		/// 会让 GetSpaceBounds 随根节点缩放呈平方关系，归一化在 1× ↔ 0.057× 间震荡而失败，
		/// 燃烧瓶因此退化成 2cm 程序化圆柱（看起来没模型）。静态网格统一用 MeshRenderer。
		/// </summary>
		private static GameObject FlattenPrefabModel(GameObject prefabInstance)
		{
			Transform root = prefabInstance.transform;
			root.localPosition = Vector3.zero;
			root.localRotation = Quaternion.identity;
			root.localScale = Vector3.one;
			// 收集所有需要保留的烘焙网格与材质
			List<(Mesh mesh, Material[] mats)> keeps = new List<(Mesh, Material[])>();
			foreach (Renderer r in root.GetComponentsInChildren<Renderer>(includeInactive: true))
			{
				if (r == null) { continue; }
				Mesh mesh = null;
				if (r is MeshRenderer)
				{
					MeshFilter mf = r.GetComponent<MeshFilter>();
					if (mf != null && mf.sharedMesh != null)
					{
						mesh = (Mesh)UnityEngine.Object.Instantiate(mf.sharedMesh);
						Matrix4x4 rootToNode = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
						Vector3[] verts = mesh.vertices;
						for (int i = 0; i < verts.Length; i++)
						{
							verts[i] = rootToNode.MultiplyPoint(verts[i]);
						}
						mesh.vertices = verts;
						mesh.RecalculateBounds();
					}
				}
				else if (r is SkinnedMeshRenderer smr)
				{
					if (smr.sharedMesh != null)
					{
						mesh = new Mesh();
						smr.BakeMesh(mesh, useScale: false);
						// BakeMesh 输出在 rootBone 局部空间，变换到根节点空间
						Transform rb = smr.rootBone != null ? smr.rootBone : smr.transform;
						Matrix4x4 rootToBone = root.worldToLocalMatrix * rb.localToWorldMatrix;
						Vector3[] verts = mesh.vertices;
						for (int i = 0; i < verts.Length; i++)
						{
							verts[i] = rootToBone.MultiplyPoint(verts[i]);
						}
						mesh.vertices = verts;
						mesh.RecalculateBounds();
					}
				}
				if (mesh != null)
				{
					keeps.Add((mesh, r.sharedMaterials));
				}
			}
			// 删掉所有子节点
			for (int i = root.childCount - 1; i >= 0; i--)
			{
				UnityEngine.Object.Destroy(root.GetChild(i).gameObject);
			}
			// 把烘焙网格统一重建为静态 MeshRenderer（位置/缩放归零）
			foreach (var (mesh, mats) in keeps)
			{
				GameObject go = new GameObject("FlatMesh");
				go.transform.SetParent(root, false);
				go.transform.localPosition = Vector3.zero;
				go.transform.localRotation = Quaternion.identity;
				go.transform.localScale = Vector3.one;
				MeshFilter mf = go.AddComponent<MeshFilter>();
				mf.sharedMesh = mesh;
				MeshRenderer mr = go.AddComponent<MeshRenderer>();
				mr.sharedMaterials = mats;
			}
			Debug.Log($"[FpsPlayer] FlattenPrefabModel: {prefabInstance.name} 保留 {keeps.Count} 个渲染器，子节点已清除");
			return prefabInstance;
		}

		/// <summary>
		/// 归一化（拍平后版本）。FlattenPrefabModel 已经把所有顶点烘焙到根节点空间、
		/// 所有子节点 localPosition=0, localScale=1 —— 根节点 scale 放大会等比影响所有顶点，
		/// 不再有 Flash 子节点 scale=0.022 这种"被同步放大"的问题。
		/// </summary>
		/// <summary>
		/// 持械尺寸归一 —— targetWorldSize 为【世界米】口径（如手雷 0.17m / 燃烧瓶 0.20m）。
		/// 【2026-12-03 修"投掷物过小"】旧版传 0.14 是骨骼局部单位，而双手骨架根缩放 ≈0.25，
		/// 实际渲染只有 ~3.5cm —— 观感像一颗豆。现在按骨骼 lossyScale 把目标尺寸换算成
		/// 骨骼单位再归一，任何骨架缩放下结果都是稳定的真实世界大小。
		/// </summary>
		private bool NormalizeThrowableInHand(GameObject model, Transform bone, float targetWorldSize)
		{
			Bounds b = GetSpaceBounds(model, bone);
			float size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
			Debug.Log($"[FpsPlayer] 持械归一前: {model.name} 骨='{bone.name}' 骨空间size={size:0.000} center={b.center:0.000}");
			if (size < 1E-05f)
			{
				Debug.LogError($"[FpsPlayer] 归一前尺寸为零！{model.name} 没有有效渲染器");
				return false;
			}
			// 骨骼局部单位 → 世界米：取骨骼有损缩放最大分量（骨架近似等比）
			Vector3 ls = bone.lossyScale;
			float boneScale = Mathf.Max(Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y)), Mathf.Abs(ls.z));
			if (boneScale < 1E-04f) boneScale = 1E-04f;
			float targetInBone = targetWorldSize / boneScale;

			// 【2026-12-05 修"按4有时空手"】旧版单次测量：SMR 资产 AABB 垃圾值（1~2mm / 22m）
			// 会把模型缩放成看不见的尺寸。改为迭代收敛（与飞行弹体同款），任意一次测量
			// 异常都会被下一轮实测纠正。
			for (int iter = 0; iter < 6; iter++)
			{
				b = GetSpaceBounds(model, bone);
				size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
				if (size < 1E-05f) return false;
				float k = targetInBone / size;
				if (Mathf.Abs(k - 1f) < 0.02f) break;
				model.transform.localScale *= k;
			}

			b = GetSpaceBounds(model, bone);
			size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
			if (size < 1E-05f) return false;
			// 收敛校验：与目标差 >3 倍视为失败，交给调用方换程序化模型
			float ratio = size / Mathf.Max(1E-05f, targetInBone);
			if (ratio < 0.33f || ratio > 3f)
			{
				Debug.LogWarning($"[FpsPlayer] 持械归一失败 size={size:0.000} target={targetInBone:0.000} ratio={ratio:0.00}");
				return false;
			}
			model.transform.localPosition -= b.center;
			Debug.Log($"[FpsPlayer] 持械归一后: {model.name} 骨空间size={size:0.000} " +
			          $"(骨缩放×{boneScale:0.000} → 世界≈{targetWorldSize:0.00}m)");
			return true;
		}

		/// <summary>
		/// 【2026-12-03 用户需求】手雷"小头朝上"/燃烧瓶"瓶口朝上" —— 几何自动判细端。
		/// 沿最长包围轴取两端各 25% 顶点比较径向平均粗细：更细的一端 = 引信/瓶口，
		/// 返回该方向（模型根局部空间，顶点已由 FlattenPrefabModel 烘焙到该空间）。
		/// forceLongestAxis=true（手雷/燃烧瓶）：即使两端粗细接近也返回最长轴，
		/// 细端取"模型空间里更靠上"的一端兜底（建模惯例引信/瓶口朝上）。
		/// </summary>
		private static bool TryGetThinAxis(GameObject model, out Vector3 thinLocalDir, bool forceLongestAxis)
		{
			thinLocalDir = Vector3.up;
			var pts = new List<Vector3>(2048);
			foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(includeInactive: true))
			{
				// 【2026-12-03 修"mesh not readable"】Flatten 的 Destroy 延迟到帧末，同帧枚举
				// 会扫到旧的原生资产网格（导入默认 Read/Write=false，读顶点抛异常）——
				// 用 isReadable 预判跳过；烘焙副本是运行时新建的可读网格，顶点数据不丢
				Mesh m = mf.sharedMesh;
				if (m == null || !m.isReadable) continue;
				try { pts.AddRange(m.vertices); } catch { /* 双保险 */ }
			}
			foreach (SkinnedMeshRenderer smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true))
			{
				Mesh m = smr.sharedMesh;
				if (m == null || !m.isReadable) continue;
				try { pts.AddRange(m.vertices); } catch { /* 双保险 */ }
			}
			if (pts.Count < 32)
			{
				// 无可读顶点 —— 手雷/燃烧瓶按建模惯例兜底：细端（引信/瓶口）= 模型 +Y；
				// 罐类保持原姿态（圆柱体无所谓朝向）
				if (!forceLongestAxis) return false;
				thinLocalDir = Vector3.up;
				return true;
			}

			var b = new Bounds(pts[0], Vector3.zero);
			foreach (Vector3 p in pts) b.Encapsulate(p);
			Vector3 ext = b.size;
			int axis = 0;
			if (ext.y > ext[axis]) axis = 1;
			if (ext.z > ext[axis]) axis = 2;
			float half = ext[axis] * 0.5f;
			if (half < 1E-04f) return false;

			Vector3 dir = Vector3.zero;
			dir[axis] = 1f;
			Vector3 center = b.center;
			float band = half * 0.5f;   // 距中心 ±25% 全长 → 两端各占 25%

			float sumPos = 0f, sumNeg = 0f, sumPosY = 0f, sumNegY = 0f;
			int nPos = 0, nNeg = 0;
			foreach (Vector3 p in pts)
			{
				Vector3 d = p - center;
				float s = Vector3.Dot(d, dir);
				if (s > band)
				{
					sumPos += (d - dir * s).magnitude; sumPosY += p.y; nPos++;
				}
				else if (s < -band)
				{
					sumNeg += (d - dir * s).magnitude; sumNegY += p.y; nNeg++;
				}
			}
			if (nPos < 8 || nNeg < 8) return false;

			float rPos = sumPos / nPos, rNeg = sumNeg / nNeg;
			float ratio = Mathf.Max(rPos, rNeg) / Mathf.Max(1E-05f, Mathf.Min(rPos, rNeg));
			if (ratio < 1.08f)
			{
				if (!forceLongestAxis) return false;   // 两端差不多粗（罐类）—— 保持原姿态
				// 手雷/燃烧瓶兜底：模型空间里更靠上的一端 = 引信/瓶口（建模惯例）
				thinLocalDir = (sumPosY / nPos >= sumNegY / nNeg) ? dir : -dir;
				return true;
			}

			thinLocalDir = (rNeg < rPos) ? -dir : dir;   // 更细的一端 = 引信/瓶口
			return true;
		}

		/// <summary>
		/// 归一化后对投掷物做握持定位（构建时粗定位 + 注册每帧对齐参数）。
		/// 【2026-12-02】挂点改为 BSP_rig_R_Finger4（右手手指骨骼，与匕首父骨骼同款）。
		/// 【2026-12-03 用户需求】引信/瓶口朝上 —— 骨骼被动画机每帧驱动，构建时的
		/// 骨骼空间定向必然失效；这里只做粗定位 + 算出"细端/垂直轴（模型空间）与世界抬升"，
		/// 真正的对齐由 AlignHeldThrowable 每帧 LateUpdate 世界空间完成（见 LateUpdate 注释）。
		/// </summary>
		private void ApplyThrowableGrip(GameObject model, ThrowableKind kind, float heldWorldSize)
		{
			Transform bone = model.transform.parent;
			if (bone == null) return;

			// 1) 几何自动判细端 —— 手雷/燃烧瓶强制取最长轴（引信/瓶口=细端），
			//    两端粗细接近时按"模型空间更靠上的一端"兜底（建模惯例引信朝上）
			bool forceAxis = (kind == ThrowableKind.Frag || kind == ThrowableKind.Molotov);
			if (TryGetThinAxis(model, out Vector3 thin, forceAxis))
			{
				_throwThinLocal = thin;
			}

			// 2) 取与细端最垂直的模型轴 —— 滚转锁定用（防瓶身绕轴自旋）
			Vector3 best = Vector3.right;
			float bestDot = 2f;
			Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
			foreach (Vector3 a in axes)
			{
				float d = Mathf.Abs(Vector3.Dot(_throwThinLocal, a));
				if (d < bestDot) { bestDot = d; best = a; }
			}
			_throwPerpLocal = best;

			// 3) 握持比 —— 拳头包住模型下段，引信/瓶口露出拳上方
			// 【2026-12-03 用户需求】闪光/烟雾与手雷参数完全一致；
			// 燃烧瓶整体下移 —— 拳头真正"握住"瓶身下段（只露瓶颈），不再是悬空顶在指尖
			float gripRatio = kind switch
			{
				ThrowableKind.Molotov => 0.01f,   // 瓶底几乎与指握点齐平 —— 右手攥住瓶身
				_                     => 0.30f,   // 手雷/闪光/烟雾：统一档（实机已验证）
			};
			_throwBone = bone;
			_throwLiftWorld = heldWorldSize * gripRatio;

			// 4) 构建时粗定位（首帧 LateUpdate 会立即覆盖为精确对齐）
			model.transform.localPosition += new Vector3(-0.16f, 0.26f, -0.005f);
			model.transform.localPosition += Vector3.up * _throwLiftWorld / Mathf.Max(1E-04f, bone.lossyScale.y);

			Debug.Log($"[FpsPlayer] 投掷物握持注册: {kind} thin={_throwThinLocal:0.00} perp={_throwPerpLocal:0.00} " +
			          $"lift={_throwLiftWorld * 100f:0.0}cm（每帧世界对齐：细端→相机up）");
		}

		/// <summary>
		/// 【2026-12-02 单手持械】把 hands 蒙皮网格按骨骼权重拆分，只保留单侧手三角形。
		/// 每个顶点按 boneWeights 归属（_L_* → 左，R_*/Right* → 右，中性骨骼归右），
		/// 每个三角形按顶点多数票分桶；右桶替换原网格（左手隐身，单手投掷观感）。
		/// 顶点/权重/绑定位姿数组原样保留（蒙皮不受影响），只改三角形索引表。
		/// </summary>
		private static void SplitHandsMeshKeepSide(GameObject rig, bool keepRight)
		{
			foreach (Renderer r in rig.GetComponentsInChildren<Renderer>(includeInactive: true))
			{
				if (r.name != "hands" || !(r is SkinnedMeshRenderer smr) || smr.sharedMesh == null)
				{
					continue;
				}
				Mesh src = smr.sharedMesh;
				Transform[] bones = smr.bones;
				int[] side = new int[bones.Length];
				for (int i = 0; i < bones.Length; i++)
				{
					string nm = bones[i] != null ? bones[i].name : "";
					bool isLeft = nm.Contains("_L_") && !nm.Contains("Right");
					side[i] = isLeft ? -1 : 1;
				}
				// 顶点侧向：按 boneWeights 左右权重和比较（中性骨骼已归右）
				BoneWeight[] bws = src.boneWeights;
				sbyte[] vSide = new sbyte[bws.Length];
				for (int i = 0; i < bws.Length; i++)
				{
					float l = 0f, rr = 0f;
					BoneWeight b = bws[i];
					int[] idx = { b.boneIndex0, b.boneIndex1, b.boneIndex2, b.boneIndex3 };
					float[] w = { b.weight0, b.weight1, b.weight2, b.weight3 };
					for (int k = 0; k < 4; k++)
					{
						if (w[k] <= 0f || idx[k] >= side.Length) continue;
						if (side[idx[k]] < 0) l += w[k]; else rr += w[k];
					}
					vSide[i] = l > rr ? (sbyte)-1 : (sbyte)1;
				}
				// 三角形按顶点多数票分桶（>=2 顶点属左 → 左桶；其余保留）
				int subMeshCount = src.subMeshCount;
				List<int>[] kept = new List<int>[subMeshCount];
				int keptTris = 0, totalTris = 0;
				for (int s = 0; s < subMeshCount; s++)
				{
					int[] tris = src.GetTriangles(s);
					List<int> list = new List<int>(tris.Length);
					for (int t = 0; t < tris.Length; t += 3)
					{
						int vote = vSide[tris[t]] + vSide[tris[t + 1]] + vSide[tris[t + 2]];
						totalTris++;
						bool isLeftTri = vote < 0;
						if (keepRight ? !isLeftTri : isLeftTri)
						{
							list.Add(tris[t]); list.Add(tris[t + 1]); list.Add(tris[t + 2]);
							keptTris++;
						}
					}
					kept[s] = list;
				}
				// 顶点/权重/绑定位姿原样复制（蒙皮不受影响），只改三角形索引表
				Mesh mesh = new Mesh { name = src.name + (keepRight ? "_R" : "_L") };
				mesh.vertices = src.vertices;
				mesh.normals = src.normals;
				mesh.tangents = src.tangents;
				mesh.uv = src.uv;
				mesh.uv2 = src.uv2;
				mesh.boneWeights = bws;
				mesh.bindposes = src.bindposes;
				mesh.subMeshCount = subMeshCount;
				for (int s = 0; s < subMeshCount; s++)
				{
					mesh.SetTriangles(kept[s], s, calculateBounds: false);
				}
				mesh.RecalculateBounds();
				smr.sharedMesh = mesh;
				Debug.Log($"[FpsPlayer] 单手拆分(hands): 保留{(keepRight ? "右手" : "左手")}三角形 {keptTris}/{totalTris}");
			}
		}

		private GameObject BuildHandsRigViewmodel(WeaponKind kind, ThrowableKind throwKind)
		{
			GameObject gameObject = Resources.Load<GameObject>("Dawn/Weapons/AssaultRifle/Assault_Rifle/Assault Rifle");
			if (gameObject == null)
			{
				Debug.LogError("[FpsPlayer] 双手骨架素材加载失败: Resources/Dawn/Weapons/AssaultRifle/Assault_Rifle/Assault Rifle");
				return null;
			}
			bool flag = kind == WeaponKind.Melee;
			GameObject gameObject2 = UnityEngine.Object.Instantiate(gameObject, _viewmodelAnchor);
			gameObject2.name = (flag ? "ViewModel_MeleeHands" : ("ViewModel_ThrowHands_" + throwKind));
			gameObject2.SetActive(value: false);
			Camera[] componentsInChildren = gameObject2.GetComponentsInChildren<Camera>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				UnityEngine.Object.Destroy(componentsInChildren[i].gameObject);
			}
			Light[] componentsInChildren2 = gameObject2.GetComponentsInChildren<Light>(includeInactive: true);
			for (int i = 0; i < componentsInChildren2.Length; i++)
			{
				UnityEngine.Object.Destroy(componentsInChildren2[i].gameObject);
			}
			Rigidbody[] componentsInChildren3 = gameObject2.GetComponentsInChildren<Rigidbody>(includeInactive: true);
			for (int i = 0; i < componentsInChildren3.Length; i++)
			{
				UnityEngine.Object.Destroy(componentsInChildren3[i]);
			}
			Renderer renderer = LocateGunRenderer(gameObject2, "Weapon Body");
			float b = ((renderer != null) ? renderer.bounds.size.z : 3.39f);
			float num = Mathf.Clamp(0.85f / Mathf.Max(0.01f, b), 0.05f, 1f);
			gameObject2.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
			gameObject2.transform.localScale = Vector3.one * num;
			gameObject2.transform.localPosition = HandsRigLocalOffset;
			Material material = Resources.Load<Material>("Dawn/Weapons/AssaultRifle/Assault_Rifle/Materials/hands");
			Material material2 = (flag ? CreateKnifeBladeMaterial() : null);
			Renderer[] componentsInChildren4 = gameObject2.GetComponentsInChildren<Renderer>(includeInactive: true);
			foreach (Renderer renderer2 in componentsInChildren4)
			{
				if (renderer2.enabled = renderer2.name == "hands" || (flag && renderer2.name == "Knife"))
				{
					if (renderer2.name == "hands" && material != null)
					{
						renderer2.sharedMaterial = material;
					}
					else if (renderer2.name == "Knife" && material2 != null)
					{
						renderer2.sharedMaterial = material2;
					}
				}
			}
			_meleeHandsRig = flag;
			if (flag)
			{
				_meleeKnifeBone = FindDeep(gameObject2.transform, "BSP_rig_Knife");
				ApplyMeleeKnifeGrip();
			}
			else
			{
				// 【2026-12-02 持械挂点修正】BSP_rig_Grenade_Body 的父骨骼是 Head（骨架作者把雷挂在
				// 头顶备用位）→ 雷悬浮在双手右上（实机截图确认）。改挂 BSP_rig_R_Finger4 ——
				// 与匕首 BSP_rig_Knife 的父骨骼同款（握点权威，匕首位置一直正确）。
				// 【单手持械】拆分 hands 网格按骨骼权重保留右手，左手剔除（单手投掷观感）
				SplitHandsMeshKeepSide(gameObject2, keepRight: true);
				Transform bone = FindDeep(gameObject2.transform, "BSP_rig_R_Finger4");
				if (bone == null)
				{
					bone = FindDeep(gameObject2.transform, "BSP_rig_RightHand");
				}
				if (bone != null)
				{
					float heldWorldSize = throwKind switch
					{
						// 【2026-12-15】0.08m 时瓶身只有 ~2cm 宽，第一人称里近乎不可见；
						// 提到 0.20m 后与手雷/烟雾弹的视觉体积相当，能明确看到燃烧瓶模型。
						ThrowableKind.Molotov => 0.20f,
						_                     => 0.17f,   // Frag / Flash / Smoke 统一档
					};
					try
					{
						GameObject held = CreateThrowableModel(throwKind);
						if (held == null)
						{
							held = CreateFallbackThrowableMesh(throwKind);
						}
						if (held != null)
						{
							held.transform.SetParent(bone, worldPositionStays: false);
							held.transform.localRotation = Quaternion.identity;
							held.transform.localPosition = Vector3.zero;
							bool ok = NormalizeThrowableInHand(held, bone, heldWorldSize);
							if (!ok)
							{
								// 【2026-12-05】资产包围盒异常导致模型被缩成看不见 —— 换程序化弹体，
								// 保证切到 4 号槽时手里一定有东西。
								UnityEngine.Object.Destroy(held);
								held = CreateFallbackThrowableMesh(throwKind);
								if (held != null)
								{
									held.transform.SetParent(bone, worldPositionStays: false);
									held.transform.localRotation = Quaternion.identity;
									held.transform.localPosition = Vector3.zero;
									NormalizeThrowableInHand(held, bone, heldWorldSize);
								}
							}
							if (held != null)
							{
								ApplyThrowableGrip(held, throwKind, heldWorldSize);
								_throwHeldItem = held;
							}
						}
					}
					catch (System.Exception ex)
					{
						// 资产网格/骨骼异常时归一化可能抛异常，旧版会让整把 viewmodel 构建失败 → 空手。
						Debug.LogWarning($"[FpsPlayer] 持械模型构建异常，改用程序化弹体: {ex.Message}");
						GameObject fb = CreateFallbackThrowableMesh(throwKind);
						if (fb != null)
						{
							fb.transform.SetParent(bone, worldPositionStays: false);
							fb.transform.localRotation = Quaternion.identity;
							fb.transform.localPosition = Vector3.zero;
							NormalizeThrowableInHand(fb, bone, heldWorldSize);
							_throwHeldItem = fb;
						}
					}
				}
			}
			SetViewModelLayer(gameObject2);
			Animator animator = gameObject2.GetComponent<Animator>();
			if (animator == null)
			{
				animator = gameObject2.AddComponent<Animator>();
			}
			RuntimeAnimatorController runtimeAnimatorController = Resources.Load<RuntimeAnimatorController>(flag ? "Dawn/Weapons/ArmsRig/Melee-GEN" : "Dawn/Weapons/ArmsRig/Throw-GEN");
			if (runtimeAnimatorController != null)
			{
				animator.runtimeAnimatorController = runtimeAnimatorController;
				animator.SetLayerWeight(0, 1f);
			}
			else
			{
				Debug.LogError("[FpsPlayer] 双手状态机加载失败: Resources/" + (flag ? "Dawn/Weapons/ArmsRig/Melee-GEN" : "Dawn/Weapons/ArmsRig/Throw-GEN") + "（运行菜单 FPS/生成近战与投掷双手状态机）");
			}
			animator.applyRootMotion = false;
			animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
			animator.enabled = true;
			Debug.Log(string.Format("[FpsPlayer] {0}双手骨架已装配（与主/副武器同源 hands，缩放 ×{1:0.000}）", flag ? "近战" : "投掷", num));
			return gameObject2;
		}

		private void ApplyMeleeKnifeGrip()
		{
			if (!(_meleeKnifeBone == null))
			{
				_meleeKnifeBone.localPosition = MeleeKnifeGripPos;
				_meleeKnifeBone.localRotation = Quaternion.Euler(MeleeKnifeGripEuler);
				_meleeKnifeBone.localScale = Vector3.one * 1.08f;
			}
		}

		private static Material CreateKnifeBladeMaterial()
		{
			Shader shader = Shader.Find((GraphicsSettings.currentRenderPipeline != null) ? "Universal Render Pipeline/Lit" : "Standard");
			if (shader == null)
			{
				shader = Shader.Find("Standard");
			}
			Material material = new Material(shader)
			{
				name = "KnifeBlade(Runtime)"
			};
			if (material.HasProperty("_Color"))
			{
				material.color = new Color(0.68f, 0.7f, 0.74f, 1f);
			}
			if (material.HasProperty("_BaseColor"))
			{
				material.SetColor("_BaseColor", new Color(0.68f, 0.7f, 0.74f, 1f));
			}
			if (material.HasProperty("_Glossiness"))
			{
				material.SetFloat("_Glossiness", 0.8f);
			}
			if (material.HasProperty("_Smoothness"))
			{
				material.SetFloat("_Smoothness", 0.8f);
			}
			if (material.HasProperty("_Metallic"))
			{
				material.SetFloat("_Metallic", 0.85f);
			}
			return material;
		}

		private static void SetViewModelLayer(GameObject go)
		{
			int num = LayerMask.NameToLayer("ViewModel");
			if (num < 0)
			{
				num = LayerMask.NameToLayer("MinimapHidden");
			}
			if (num >= 0)
			{
				Transform[] componentsInChildren = go.GetComponentsInChildren<Transform>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].gameObject.layer = num;
				}
			}
		}

		private static Bounds GetSpaceBounds(GameObject go, Transform space)
		{
			Renderer[] componentsInChildren = go.GetComponentsInChildren<Renderer>(includeInactive: true);
			bool flag = true;
			Bounds result = default(Bounds);
			Renderer[] array = componentsInChildren;
			foreach (Renderer renderer in array)
			{
				if (renderer == null)
				{
					continue;
				}
				// 【2026-12-01 修复绿屏】SkinnedMeshRenderer 资产里的 localBounds 与真实蒙皮顶点尺寸
				// 可能差两个数量级（烟雾弹/燃烧弹的 AABB 只有 ~1mm，真实模型 ~30cm），
				// 导致归一化误放大 ~300 倍 → 手雷糊满整个屏幕。SMR 改用 BakeMesh 取真实局部包围盒。
				// 【2026-12-01 修复手雷不可见】包围盒必须在【渲染器局部空间】测量再经 localToWorldMatrix
				// 变换到目标空间（之前的"世界包围盒"实为 BakeMesh 的局部坐标，被当世界坐标后，
				// 居中偏移算出几十米 → 手雷被移出视野）。统一：局部测量 → 变换 → 封装。
				Bounds localBounds = GetRendererLocalBounds(renderer);
				if (localBounds.size.sqrMagnitude < 1E-08f)
				{
					continue;
				}
				// 【2026-12-01】变换矩阵按渲染器类型选择源空间：
				// 普通 MeshRenderer 的 localBounds 在其自身节点局部空间；
				// SkinnedMeshRenderer 经 BakeMesh 烘出的顶点在【根骨骼(rootBone)局部空间】（骨骼蒙皮的
				// 结果空间，不是渲染器节点空间）——必须用根骨骼的 localToWorldMatrix 变换，
				// 否则烟雾弹/燃烧瓶的尺寸与中心都算错（Armature 与 Body 是兄弟节点，空间不同）。
				Transform srcSpace = renderer.transform;
				if (renderer is SkinnedMeshRenderer skinnedMeshRenderer && skinnedMeshRenderer.rootBone != null)
				{
					srcSpace = skinnedMeshRenderer.rootBone;
				}
				Matrix4x4 matrix4x = space.worldToLocalMatrix * srcSpace.localToWorldMatrix;
				Vector3 min = localBounds.min;
				Vector3 max = localBounds.max;
				for (int j = 0; j < 8; j++)
				{
					Vector3 point = new Vector3(((j & 1) == 0) ? min.x : max.x, ((j & 2) == 0) ? min.y : max.y, ((j & 4) == 0) ? min.z : max.z);
					Vector3 vector = matrix4x.MultiplyPoint(point);
					if (flag)
					{
						result = new Bounds(vector, Vector3.zero);
						flag = false;
					}
					else
					{
						result.Encapsulate(vector);
					}
				}
			}
			return result;
		}

		/// <summary>
		/// 取渲染器的【局部空间】包围盒。普通 MeshRenderer 用 localBounds；
		/// SkinnedMeshRenderer 的资产 AABB 可能与真实蒙皮顶点差两个数量级（导入时烘错），
		/// 必须用 BakeMesh(useScale:false) 烘出真实局部几何，再由调用方经 localToWorldMatrix 变换。
		/// </summary>
		private static Bounds GetRendererLocalBounds(Renderer renderer)
		{
			if (renderer is SkinnedMeshRenderer skinnedMeshRenderer)
			{
				Mesh mesh = new Mesh();
				try
				{
					skinnedMeshRenderer.BakeMesh(mesh, useScale: false);
					return mesh.bounds;
				}
				finally
				{
					UnityEngine.Object.Destroy(mesh);
				}
			}
			return renderer.localBounds;
		}

		private static string ThrowablePrefabPath(ThrowableKind kind)
		{
			return kind switch
			{
				ThrowableKind.Frag => "Dawn/Weapons/Throwables/Grenade_Mobile/Grenade-Mobile", 
				ThrowableKind.Flash => "Dawn/Weapons/Throwables/M84_FlashbangGrenade/M84_FlashbangGrenade", 
				ThrowableKind.Smoke => "Dawn/Weapons/Throwables/SK_grenade_smoke/SK_grenade_smoke", 
				_ => "Dawn/Weapons/Throwables/SK_grenade_molotov/SK_grenade_molotov", 
			};
		}

		private void HandleThrowCharge(FpsInput input, WeaponBase weapon)
		{
			if (_switchCooldown > 0f)
			{
				return;
			}
			if (_throwChargeStart < 0f)
			{
				if (input.FirePressed && weapon.CurrentAmmo > 0)
				{
					_throwChargeStart = Time.time;
					CaptureThrowVm();
					PlayThrowWindup();
				}
			}
			else if (!input.FireHeld)
			{
				float charge = Mathf.Clamp01((Time.time - _throwChargeStart) / 1.2f);
				_throwChargeStart = -1f;
				RestoreThrowVm();
				if (weapon.CurrentAmmo > 0)
				{
					PlayThrowRelease(charge);
					ThrowGrenade(weapon, charge);
				}
			}
			else
			{
				// 蓄力进行中 —— 每帧按蓄力比例摆出"收手蓄力"姿态
				UpdateThrowChargePose(Mathf.Clamp01((Time.time - _throwChargeStart) / 1.2f));
			}
		}

		/// <summary>记录投掷武器（槽位 4）当前姿态 —— 蓄力动作的基准</summary>
		private void CaptureThrowVm()
		{
			if (_viewmodels == null || _viewmodels.Length <= 3 || _viewmodels[3] == null)
			{
				_throwVmCaptured = false;
				return;
			}
			Transform t = _viewmodels[3].transform;
			_throwVmBasePos = t.localPosition;
			_throwVmBaseRot = t.localRotation;
			_throwVmCaptured = true;
		}

		/// <summary>蓄力姿态 —— 按 0~1 比例向后下方收 + 外旋；满蓄力加轻微抖动（"绷住"的发力感）</summary>
		private void UpdateThrowChargePose(float charge)
		{
			if (!_throwVmCaptured || _viewmodels == null || _viewmodels.Length <= 3 || _viewmodels[3] == null)
			{
				return;
			}
			float c = Mathf.Clamp01(charge);
			float wobble = c >= 0.98f ? Mathf.Sin(Time.time * 30f) * 0.004f : 0f;
			Transform t = _viewmodels[3].transform;
			t.localPosition = _throwVmBasePos + new Vector3(-0.03f * c, -0.10f * c + wobble, -0.14f * c);
			t.localRotation = _throwVmBaseRot * Quaternion.Euler(-18f * c, 10f * c, 14f * c);
		}

		/// <summary>恢复投掷武器默认姿态（松手/切枪/取消蓄力时调用）</summary>
		private void RestoreThrowVm()
		{
			if (!_throwVmCaptured)
			{
				return;
			}
			_throwVmCaptured = false;
			if (_viewmodels == null || _viewmodels.Length <= 3 || _viewmodels[3] == null)
			{
				return;
			}
			Transform t = _viewmodels[3].transform;
			t.localPosition = _throwVmBasePos;
			t.localRotation = _throwVmBaseRot;
		}

		// ================================================================
		// 【2026-12-06 用户需求】投掷抛物线预览
		//   · 手持投掷物（4 号槽）时显示预测弹道 + 落点圈
		//   · 弹道解算与实际 GrenadeFly 完全一致（同起点/同落点/同重力/同飞行时间公式）
		//   · 蓄力时按当前 charge 实时变化；切枪/死亡/暂停/面板打开/无弹药时隐藏
		//   · 用 LineRenderer 程序化生成（零素材依赖，Built-in 管线 Sprites/Default）
		// ================================================================

		private void UpdateThrowTrajectoryPreview()
		{
			if (!CanShowThrowTrajectory())
			{
				SetThrowTrajectoryVisible(false);
				return;
			}

			EnsureThrowTrajectory();
			if (_throwArcLine == null || _camera == null)
			{
				return;
			}

			// 蓄力进行中取实时蓄力值，未蓄力按 0（轻点投掷的真实力度）
			float charge = _throwChargeStart >= 0f
				? Mathf.Clamp01((Time.time - _throwChargeStart) / 1.2f)
				: 0f;

			Vector3 start = GetMuzzleTip(_camera.transform);
			Vector3 target = GetThrowableAimPoint(charge);

			// —— 与 GrenadeFly 相同的弹道反解 ——
			const float ThrowGravity = 18f;
			Vector3 flatDelta = target - start;
			flatDelta.y = 0f;
			float flatDist = Mathf.Max(flatDelta.magnitude, 0.4f);
			float flightTime = Mathf.Clamp(flatDist / 14f, 0.35f, 1.5f);
			Vector3 vel = flatDelta / flightTime;
			vel.y = (target.y - start.y + 0.5f * ThrowGravity * flightTime * flightTime) / flightTime;

			int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			int count = 0;
			Vector3 pos = start;
			Vector3 landPos = target;
			Vector3 landNormal = Vector3.up;
			_throwArcPoints[count++] = pos;

			// 采样时长略大于飞行时间，确保弧线末端能自然落地
			float stepTime = flightTime * 1.1f / (_throwArcPoints.Length - 1);
			for (int i = 1; i < _throwArcPoints.Length; i++)
			{
				// 与 GrenadeFly 相同的积分顺序：先加重力再位移，保证预览弧线与实弹一致
				vel.y -= ThrowGravity * stepTime;
				Vector3 next = pos + vel * stepTime;

				Vector3 step = next - pos;
				float len = step.magnitude;
				bool blocked = false;
				if (len > 0.0001f)
				{
					if (Physics.SphereCast(pos, GrenadeRadius, step / len, out RaycastHit hit, len, mask,
							QueryTriggerInteraction.Ignore)
						&& !IsThrowPreviewIgnored(hit.collider))
					{
						landPos = hit.point;
						landNormal = hit.normal;
						blocked = true;
						_throwArcPoints[count++] = hit.point;
					}
				}

				if (blocked)
				{
					pos = landPos;
					break;
				}

				pos = next;
				_throwArcPoints[count++] = pos;
			}

			// 无遮挡：最后采样点即落点
			if (count == _throwArcPoints.Length)
			{
				landPos = pos;
				landNormal = Vector3.up;
			}
			// 剩余槽位填最后一点，避免 LineRenderer 残留上一帧轨迹
			Vector3 last = _throwArcPoints[count - 1];
			for (int i = count; i < _throwArcPoints.Length; i++)
			{
				_throwArcPoints[i] = last;
			}
			_throwArcLine.positionCount = _throwArcPoints.Length;
			_throwArcLine.SetPositions(_throwArcPoints);

			// —— 落点圈：贴着命中面画一个圆（地面=水平，墙面=贴墙）——
			Vector3 n = landNormal.sqrMagnitude > 0.0001f ? landNormal.normalized : Vector3.up;
			Vector3 t1 = Vector3.Cross(n, Vector3.forward);
			if (t1.sqrMagnitude < 0.001f)
			{
				t1 = Vector3.Cross(n, Vector3.right);
			}
			t1.Normalize();
			Vector3 t2 = Vector3.Cross(n, t1);
			Vector3 center = landPos + n * 0.02f;
			const float RingRadius = 0.23f;
			for (int i = 0; i < _throwRingPoints.Length; i++)
			{
				float angle = i / (float)_throwRingPoints.Length * Mathf.PI * 2f;
				_throwRingPoints[i] = center
					+ (t1 * Mathf.Cos(angle) + t2 * Mathf.Sin(angle)) * RingRadius;
			}
			_throwLandingRing.SetPositions(_throwRingPoints);

			SetThrowTrajectoryVisible(true);
		}

		private bool CanShowThrowTrajectory()
		{
			if (_camera == null || _dead || IsZombieForm) return false;
			if (_weapons == null || _weapons.Length <= 3 || _weaponIndex != 3) return false;
			WeaponBase w = CurrentWeapon;
			if (w == null || w.Kind != WeaponKind.Throwable || w.CurrentAmmo <= 0) return false;
			if (_switchCooldown > 0f) return false;
			if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused) return false;
			if (BioZCardUI.IsOpen || BioZSkillHub.IsOpen || BioZLoadoutPanel.IsOpen) return false;
			return true;
		}

		/// <summary>与 GrenadeFly 同口径的过滤：玩家自身 + 僵尸/佣兵/玩家实体不挡预览弹道</summary>
		private bool IsThrowPreviewIgnored(Collider c)
		{
			if (c == null) return true;
			if (c.transform.IsChildOf(base.transform) || c.gameObject == base.gameObject) return true;
			if (c.GetComponentInParent<ZombieEnemy>() != null
				|| c.GetComponentInParent<MercAIController>() != null
				|| c.GetComponentInParent<FpsPlayerController>() != null) return true;
			return false;
		}

		private void EnsureThrowTrajectory()
		{
			// 挂 MinimapHidden：主相机照常渲染，但不污染右上角小地图俯视画面
			int minimapHidden = LayerMask.NameToLayer("MinimapHidden");

			if (_throwArcLine == null)
			{
				var arcGo = new GameObject("ThrowTrajectory");
				arcGo.transform.SetParent(transform, false);
				if (minimapHidden >= 0) arcGo.layer = minimapHidden;
				_throwArcLine = arcGo.AddComponent<LineRenderer>();
				_throwArcLine.useWorldSpace = true;
				_throwArcLine.alignment = LineAlignment.View;
				_throwArcLine.textureMode = LineTextureMode.Stretch;
				_throwArcLine.numCapVertices = 2;
				_throwArcLine.numCornerVertices = 2;
				_throwArcLine.widthMultiplier = 0.03f;
				_throwArcLine.shadowCastingMode = ShadowCastingMode.Off;
				_throwArcLine.receiveShadows = false;
				_throwArcLine.positionCount = _throwArcPoints.Length;
				_throwArcLine.material = GetThrowTrajectoryMaterial();
				_throwArcLine.startColor = new Color(1f, 0.92f, 0.35f, 0.75f);
				_throwArcLine.endColor = new Color(1f, 0.62f, 0.12f, 0.35f);
				arcGo.SetActive(false);
			}

			if (_throwLandingRing == null)
			{
				var ringGo = new GameObject("ThrowLandingRing");
				ringGo.transform.SetParent(transform, false);
				if (minimapHidden >= 0) ringGo.layer = minimapHidden;
				_throwLandingRing = ringGo.AddComponent<LineRenderer>();
				_throwLandingRing.useWorldSpace = true;
				_throwLandingRing.loop = true;
				_throwLandingRing.widthMultiplier = 0.035f;
				_throwLandingRing.numCapVertices = 0;
				_throwLandingRing.shadowCastingMode = ShadowCastingMode.Off;
				_throwLandingRing.receiveShadows = false;
				_throwLandingRing.positionCount = _throwRingPoints.Length;
				_throwLandingRing.material = GetThrowTrajectoryMaterial();
				_throwLandingRing.startColor = new Color(1f, 0.85f, 0.25f, 0.9f);
				_throwLandingRing.endColor = new Color(1f, 0.85f, 0.25f, 0.5f);
				ringGo.SetActive(false);
			}
		}

		private Material GetThrowTrajectoryMaterial()
		{
			if (_throwArcMaterial != null) return _throwArcMaterial;
			Shader shader = Shader.Find("Sprites/Default");
			if (shader == null) shader = Shader.Find("Unlit/Color");
			_throwArcMaterial = new Material(shader) { name = "ThrowTrajectoryMat" };
			return _throwArcMaterial;
		}

		private void SetThrowTrajectoryVisible(bool visible)
		{
			if (_throwArcLine != null && _throwArcLine.gameObject.activeSelf != visible)
			{
				_throwArcLine.gameObject.SetActive(visible);
			}
			if (_throwLandingRing != null && _throwLandingRing.gameObject.activeSelf != visible)
			{
				_throwLandingRing.gameObject.SetActive(visible);
			}
		}

		private void PlayThrowWindup()
		{
			Animator viewAnimator = GetViewAnimator(3);
			if (!(viewAnimator == null))
			{
				int num = Animator.StringToHash("Fire");
				if (viewAnimator.HasState(0, num))
				{
					viewAnimator.speed = 0f;
					viewAnimator.Play(num, 0, 0.12f);
				}
			}
		}

		private void PlayThrowRelease(float charge)
		{
			Animator viewAnimator = GetViewAnimator(3);
			if (viewAnimator == null)
			{
				return;
			}
			int num = Animator.StringToHash("Fire");
			if (viewAnimator.HasState(0, num))
			{
				viewAnimator.speed = Mathf.Lerp(1.35f, 0.9f, Mathf.Clamp01(charge));
				viewAnimator.Play(num, 0, 0.12f);
				if (_animSpeedReset != null)
				{
					StopCoroutine(_animSpeedReset);
				}
				_animSpeedReset = StartCoroutine(RestoreAnimSpeed(viewAnimator, 1.4f));
			}
		}

		private void HideHeldThrowable()
		{
			if (_throwHeldItem != null)
			{
				_throwHeldItem.SetActive(value: false);
			}
			if (_throwHeldRestore != null)
			{
				StopCoroutine(_throwHeldRestore);
			}
			_throwHeldRestore = StartCoroutine(RestoreHeldThrowable(0.85f));
		}

		private IEnumerator RestoreHeldThrowable(float delay)
		{
			yield return new WaitForSeconds(delay);
			_throwHeldRestore = null;
			if (_throwHeldItem != null && _weaponIndex == 3)
			{
				_throwHeldItem.SetActive(value: true);
			}
		}

		private Animator GetViewAnimator(int index)
		{
			if (_viewAnimators == null || index < 0 || index >= _viewAnimators.Length)
			{
				return null;
			}
			Animator animator = _viewAnimators[index];
			if (!(animator != null) || !(animator.runtimeAnimatorController != null))
			{
				return null;
			}
			return animator;
		}

		private IEnumerator RestoreAnimSpeed(Animator anim, float delay)
		{
			yield return new WaitForSeconds(delay);
			if (anim != null)
			{
				anim.speed = 1f;
			}
			_animSpeedReset = null;
		}

		private Vector3 GetThrowableAimPoint(float charge = 1f)
		{
			float num = 22f * Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(charge));
			Transform transform = _camera.transform;
			// 【2026-12-05 修"投掷落点跑到脚下/墙后"】瞄点射线必须排除：
			//   · ViewModel 层（枪/手模型挡在镜头前会打到 0m）
			//   · MinimapHidden 层（隐形防坠墙/接底板）
			//   · 玩家自己 / 僵尸 / 佣兵的胶囊（实体不挡投掷弹道）
			// 否则落点会被算到角色脚边或穿透面，燃烧瓶自然就"在角色附近生成"。
			int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			// 【2026-12-06】改 NonAlloc —— 抛物线预览每帧都要算落点，RaycastAll 会每帧分配数组
			int hitCount = Physics.RaycastNonAlloc(transform.position, transform.forward, _throwAimBuf, num, mask,
				QueryTriggerInteraction.Ignore);
			float bestDist = float.MaxValue;
			Vector3 bestPoint = Vector3.zero;
			bool found = false;
			for (int i = 0; i < hitCount; i++)
			{
				RaycastHit hit = _throwAimBuf[i];
				Collider c = hit.collider;
				if (c == null) continue;
				if (c.transform.IsChildOf(base.transform)) continue;   // 玩家自身
				if (c.GetComponentInParent<ZombieEnemy>() != null
					|| c.GetComponentInParent<MercAIController>() != null
					|| c.GetComponentInParent<FpsPlayerController>() != null) continue;   // 实体不参与瞄点
				if (hit.distance < bestDist)
				{
					bestDist = hit.distance;
					bestPoint = hit.point;
					found = true;
				}
			}
			if (found)
			{
				return bestPoint + Vector3.up * 0.1f;
			}
			return transform.position + transform.forward * (num * 0.9f) + Vector3.up * 0.5f;
		}

		private void ThrowGrenade(WeaponBase weapon, float charge = 1f)
		{
			weapon.ConsumeShot();
			FpsSfx.PlayThrowWhoosh();
			HideHeldThrowable();
			_lastCombatTime = Time.time;
			Vector3 throwableAimPoint = GetThrowableAimPoint(charge);
			Vector3 muzzleTip = GetMuzzleTip(_camera.transform);
			Debug.Log($"[FpsPlayer] 🎯 投掷: kind={weapon.ThrowKind} charge={charge:0.00} from={muzzleTip:0.0} → target={throwableAimPoint:0.0}");
			StartCoroutine(GrenadeFly(weapon.ThrowKind, muzzleTip, throwableAimPoint));
			// 【2026-12-05】投掷不再踢相机 —— 避免投出瞬间视角上下猛跳（投掷反馈由手臂动画承担）
			Debug.Log($"[FpsPlayer] 投出 {weapon.Name}（剩余 {weapon.CurrentAmmo}）");
			if (weapon.CurrentAmmo > 0)
			{
				return;
			}
			bool flag = false;
			foreach (WeaponBase throwable in _throwables)
			{
				if (throwable.CurrentAmmo > 0)
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				// 【2026-12-06】投完自动换到下一种投掷物时立即显示模型，避免"空手"窗口
				CycleThrowable(forceShowHeldItem: true);
			}
			else
			{
				SwitchWeapon(0);
			}
		}

		/// <summary>
		/// 【2026-12-04 投掷物物理改制】真实抛物线 + 碰撞回弹 + 定时引信爆炸：
		///   ① 飞行 = 重力抛物线，投掷物用真模型（与手持同源）带随机轴翻滚；
		///   ② 碰撞不再"命中即爆" —— 按入射角反射（Vector3.Reflect）回弹：
		///      墙面保留大部分动能弹开（观感"撞墙弹回来"），地面垂直弹性衰减
		///      （往地上扔会弹 2~3 下越弹越低），速度耗尽后贴地滚动直至静止；
		///   ③ 引信定时：到点才炸（此时通常已落地静止），彻底消除"空中自爆"；
		///   ④ 爆炸特效走 ZombieFx.Explosion（火光+烟+尘环），不再用血雾冒充。
		/// 飞行检测用 SphereCast 扫掠，跳过玩家自身与实体胶囊（实体不挡弹道口径）。
		/// </summary>
		private IEnumerator GrenadeFly(ThrowableKind kind, Vector3 start, Vector3 target)
		{
			GameObject go = new GameObject("Grenade_Projectile");
			go.transform.position = start;
			// 真模型（与手持 viewmodel 同源）—— 旧版白球是"没有抛物线观感"主因之一
			GameObject mesh = null;
			try
			{
				mesh = CreateThrowableModel(kind);
				if (mesh != null)
				{
					mesh.transform.SetParent(go.transform, worldPositionStays: false);
					NormalizeThrowableProjectile(mesh, 0.15f);
					// 【2026-12-05 修"手雷扔出去看不到"】归一化异常时尺寸可能只剩 1mm 或放大到几十米，
					// 直接换成一个保证可见的程序化弹体；同时把弹体从 ViewModel 层挪到 Default 层，
					// 确保主相机能渲染（主相机 cullingMask 排除了 ViewModel 层）。
					Bounds bb = GetSpaceBounds(mesh, mesh.transform);
					float meshSize = Mathf.Max(bb.size.x, Mathf.Max(bb.size.y, bb.size.z));
					if (meshSize < 0.03f || meshSize > 3f)
					{
						Debug.LogWarning($"[FpsPlayer] 投掷弹体归一化异常 size={meshSize:0.000} —— 改用程序化弹体");
						UnityEngine.Object.Destroy(mesh);
						mesh = null;
					}
				}
			}
			catch (System.Exception ex)
			{
				// 资产 SMR 骨骼/网格异常时 BakeMesh/归一化可能抛异常，旧版会直接中断协程 →
				// 手雷"扔出去什么都没有"。这里降级为程序化弹体，保证一定有可见投掷物。
				Debug.LogWarning($"[FpsPlayer] 投掷弹体构建失败，改用程序化弹体: {ex.Message}");
				if (mesh != null) UnityEngine.Object.Destroy(mesh);
				mesh = null;
			}
			if (mesh == null)
			{
				mesh = CreateFallbackThrowableMesh(kind);
			}
			if (mesh != null)
			{
				if (mesh.transform.parent != go.transform)
				{
					mesh.transform.SetParent(go.transform, worldPositionStays: false);
				}
				SetWorldProjectileLayer(mesh);
			}

			// 【2026-12-05】用真正的弹道解算代替"方向抬 15°"：
			// 已知起点/落点，选一个飞行时间 T（随距离 0.35~1.5s），反推初速度：
			//   vx,vz = 水平位移 / T；vy = (Δy + 0.5*g*T²)/T
			// 这样在无遮挡情况下弹体一定在 T 秒后落到瞄准点，而不是靠猜角度导致过远/过近。
			const float Gravity = 18f;          // 投掷物重力略强于玩家(-15)，弹道更利落
			Vector3 flatDelta = target - start;
			flatDelta.y = 0f;
			float flatDist = flatDelta.magnitude;
			if (flatDist < 0.4f) flatDist = 0.4f;
			float flightTime = Mathf.Clamp(flatDist / 14f, 0.35f, 1.5f);
			Vector3 vel = flatDelta / flightTime;
			vel.y = (target.y - start.y + 0.5f * Gravity * flightTime * flightTime) / flightTime;
			Debug.Log($"[FpsPlayer] 🧪 投掷弹道: start={start:0.0} target={target:0.0} dist={flatDist:0.0}m T={flightTime:0.00}s vel={vel:0.0}");
			// 引信时间（秒）—— 到点才爆；CS/CF 手雷 ≈2.5~3s 口径
			float fuse = kind switch
			{
				ThrowableKind.Frag => 2.6f,
				ThrowableKind.Flash => 1.8f,
				ThrowableKind.Smoke => 2.2f,
				ThrowableKind.Molotov => 2.4f,
				_ => 2.4f,
			};
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			float Radius = GrenadeRadius;       // 弹体扫掠半径（自救方法共用同一常量）
			const float GroundBounce = 0.42f;   // 地面垂直弹性（撞地保留 42% 上升速度）
			const float WallBounce = 0.55f;     // 墙面反射保留动能比例
			const float GroundFriction = 0.72f; // 每次触地的水平摩擦
			Vector3 pos = start;
			Vector3 spinAxis = UnityEngine.Random.onUnitSphere;
			float spin = UnityEngine.Random.Range(260f, 420f);
			bool touchedGround = false;         // 首次触地后取消水平滚动 —— 保证爆点停在瞄准点附近
			while (fuse > 0f)
			{
				float dt = Time.deltaTime;
				fuse -= dt;
				// 【2026-12-04 修"没入墙内消失"】兜底自救：弹体若已陷入世界几何
				// （浮点贴面漏检/掠射角嵌墙），沿最近表面法线推出到表面外继续飞行
				if (TryEjectFromGeometry(ref pos, layerMask))
				{
					spin *= 0.5f;
				}
				vel.y += -Gravity * dt;
				Vector3 step = vel * dt;
				float dist = step.magnitude;
				if (dist > 0.0001f)
				{
					Vector3 stepDir = step / dist;
					int n = Physics.SphereCastNonAlloc(pos, Radius, stepDir, _grenadeHitBuf, dist + Radius,
						layerMask, QueryTriggerInteraction.Ignore);
					bool hitSomething = false;
					RaycastHit bestHit = default(RaycastHit);
					float bestDist = float.MaxValue;
					for (int i = 0; i < n; i++)
					{
						Collider c = _grenadeHitBuf[i].collider;
						if (c == null)
						{
							continue;
						}
						// 跳过玩家自身（起飞点贴近胶囊）
						if (c.transform.IsChildOf(base.transform) || c.gameObject == base.gameObject)
						{
							continue;
						}
						// 实体不挡弹道口径（与 BotPerception.HasLineOfSight 一致）：
						// 僵尸/佣兵/玩家胶囊不算碰撞，弹体穿过，伤害由爆炸范围判定
						if (c.GetComponentInParent<ZombieEnemy>() != null
							|| c.GetComponentInParent<MercAIController>() != null
							|| c.GetComponentInParent<FpsPlayerController>() != null)
						{
							continue;
						}
						if (_grenadeHitBuf[i].distance < bestDist)
						{
							bestDist = _grenadeHitBuf[i].distance;
							bestHit = _grenadeHitBuf[i];
							hitSomething = true;
						}
					}
					if (hitSomething)
					{
						Vector3 nrm = bestHit.normal;
						// 【2026-12-05】燃烧瓶：碰到任何实体表面立即碎裂点燃 ——
						// 不再弹飞/滚回脚下，保证火焰区出现在瞄准点（或瞄准墙的墙根）。
						if (kind == ThrowableKind.Molotov)
						{
							pos = bestHit.point + nrm * (Radius + 0.02f);
							break;
						}
						// 贴到接触面 —— 多退 2cm 缓冲：SphereCast 起点球体与墙面浮点级重叠时
						// PhysX 初始穿透不产生命中，下一帧会直接陷入墙体（"没入墙消失"根因①）
						pos = bestHit.point - stepDir * (Radius + 0.02f);
						if (nrm.y > 0.6f)
						{
							// 地面/屋顶斜面：垂直分量反弹衰减
							float vyIn = vel.y;
							vel.y = (vyIn < -1.6f) ? (-vyIn * GroundBounce) : 0f;
							// 【2026-12-05】首次触地后直接取消水平速度 —— 旧版 0.72 摩擦会让
							// 手雷继续滚动，爆点偏离瞄准点。现在落地即停在落点附近。
							Vector3 horiz = touchedGround
								? new Vector3(vel.x, 0f, vel.z) * GroundFriction
								: Vector3.zero;
							touchedGround = true;
							if (horiz.magnitude < 0.4f)
							{
								horiz = Vector3.zero;
							}
							vel.x = horiz.x;
							vel.z = horiz.z;
							spin = horiz.sqrMagnitude > 0.01f ? Mathf.Max(spin * 0.6f, 70f) : 0f;
							ZombieFx.Stomp(pos, 6);   // 触地小扬尘反馈
						}
						else
						{
							// 墙/障碍：按法线反射回弹，保留大部分动能 + 轻微扰动更自然
							vel = Vector3.Reflect(vel, nrm) * WallBounce;
							// 掠射角/边缘命中的 hit.normal 可能异常 → 反射后仍朝墙内。
							// 强制补一个出墙法线分量，否则每帧"命中→反射→再命中"逐步嵌墙（根因②）
							if (Vector3.Dot(vel, nrm) < 0.15f)
							{
								vel += nrm * 1.5f;
							}
							vel += UnityEngine.Random.insideUnitSphere * 0.5f;
						}
					}
					else
					{
						pos += step;
					}
				}
				go.transform.position = pos;
				if (mesh != null && spin > 0.01f)
				{
					mesh.transform.Rotate(spinAxis, spin * dt, Space.Self);
				}
				yield return null;
			}
			go.transform.position = pos;
			// 爆点外推：万一弹体仍在墙体里（自救也漏掉的极端角落），把爆心推到表面外 ——
			// 保证爆炸特效可见、伤害范围覆盖到墙外僵尸，杜绝"炸在墙里凭空消失"
			Vector3 blast = pos;
			TryEjectFromGeometry(ref blast, layerMask);
			Debug.Log($"[FpsPlayer] 💥 投掷物引信到点爆炸 ({blast.x:0.0},{blast.y:0.0},{blast.z:0.0}) kind={kind}");
			ApplyThrowableEffect(kind, blast + Vector3.down * 0.05f);
			UnityEngine.Object.Destroy(go);
		}

		/// <summary>
		/// 【2026-12-05】保证可见的程序化投掷弹体 —— 归一化异常/资产缺失时兜底，
		/// 避免"手雷扔出去看不见"（尺寸被缩到 1mm 或被放大到几十米）。
		/// </summary>
		private static GameObject CreateFallbackThrowableMesh(ThrowableKind kind)
		{
			var root = new GameObject("GrenadeMesh_Fallback");
			PrimitiveType primType = kind == ThrowableKind.Molotov ? PrimitiveType.Cylinder : PrimitiveType.Sphere;
			GameObject body = GameObject.CreatePrimitive(primType);
			body.name = "Body";
			body.transform.SetParent(root.transform, false);
			float s = kind == ThrowableKind.Molotov ? 0.07f : 0.14f;
			body.transform.localScale = kind == ThrowableKind.Molotov
				? new Vector3(s, s * 2f, s)
				: Vector3.one * s;
			Collider col = body.GetComponent<Collider>();
			if (col != null) UnityEngine.Object.Destroy(col);

			Shader shader = Shader.Find(GraphicsSettings.currentRenderPipeline != null
				? "Universal Render Pipeline/Lit" : "Standard");
			if (shader == null) shader = Shader.Find("Standard");
			if (shader != null)
			{
				Color c = kind switch
				{
					ThrowableKind.Frag => new Color(0.25f, 0.32f, 0.22f),
					ThrowableKind.Flash => new Color(0.85f, 0.88f, 0.9f),
					ThrowableKind.Smoke => new Color(0.55f, 0.55f, 0.6f),
					_ => new Color(0.75f, 0.45f, 0.15f),
				};
				var mat = new Material(shader);
				if (mat.HasProperty("_Color")) mat.color = c;
				if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
				Renderer rend = body.GetComponent<Renderer>();
				if (rend != null) rend.material = mat;
			}
			return root;
		}

		/// <summary>把飞行弹体的渲染层改到 Default —— 主相机排除了 ViewModel 层，
		/// 若弹体保留 viewmodel 层，扔出去后会只被武器相机看到/甚至完全不可见。</summary>
		private static void SetWorldProjectileLayer(GameObject go)
		{
			if (go == null) return;
			foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
			{
				t.gameObject.layer = 0;
			}
		}

		/// <summary>
		/// 【2026-12-04】区域型投掷物（燃烧瓶/烟雾/疫苗）爆点向下吸附地面 ——
		/// 引信到期时弹体可能仍在弹跳/空中，BioZZone 在空中原位生成会悬空失效
		/// （烧不到僵尸、盒子不可见）。从爆点上方 0.5m 向下扫 15m，命中朝上面即
		/// 返回贴地点；悬空于深渊（15m 内无地面）时保持原位兜底。
		/// </summary>
		private static Vector3 SnapZoneToGround(Vector3 center)
		{
			int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			if (Physics.Raycast(center + Vector3.up * 0.5f, Vector3.down, out var hit, 15f, mask,
					QueryTriggerInteraction.Ignore)
				&& hit.normal.y > 0.5f)
			{
				return hit.point + Vector3.up * 0.02f;
			}
			return center;
		}

		/// <summary>
		/// 【2026-12-04 修"飞行弹体 1mm 隐形"】投掷物飞行模型归一 —— 迭代收敛版。
		/// 单次测量会被 SMR 资产 AABB 垃圾值污染（燃烧瓶实拍 22m，真实几何 0.3m）：
		/// 按第一次测量缩放后真实几何只剩 ~1mm（日志"归一后 size=0.001"）。
		/// 解法：测量→缩放→再测→再缩放，直到实测尺寸收敛到目标 ±2%（≤4 轮），
		/// 任意次测量垃圾都会被下一轮实测纠正。中心对齐沿用纯局部空间数学。
		/// </summary>
		private void NormalizeThrowableProjectile(GameObject model, float targetWorldSize)
		{
			for (int iter = 0; iter < 6; iter++)
			{
				Bounds b = GetSpaceBounds(model, model.transform);
				float size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
				if (size < 1E-05f)
				{
					break;
				}
				float k = targetWorldSize / size;
				if (Mathf.Abs(k - 1f) < 0.02f)
				{
					break;   // 已收敛
				}
				model.transform.localScale *= k;
			}
			Bounds final = GetSpaceBounds(model, model.transform);
			model.transform.localPosition -= final.center;
			Debug.Log($"[FpsPlayer] 弹体归一: {model.name} 最终size={Mathf.Max(final.size.x, Mathf.Max(final.size.y, final.size.z)):0.000}m");
		}

		// ---- 投掷物弹道共享状态 ----
		private const float GrenadeRadius = 0.07f;          // 弹体扫掠半径（GrenadeFly / 自救共用）
		private readonly static Collider[] _grenadeColBuf = new Collider[8];

		/// <summary>
		/// 【2026-12-04 修"玩家仍被BOT推开"·根因实锤】AutoSyncTransforms=0（DynamicsManager）
		/// 时 transform 改动不进 PhysX —— BOT 压进玩家胶囊后，无论 BOT 侧还是玩家侧
		/// 的 Warp 弹开都只改 transform，CC.Move 的 depenetration 读 PhysX pose 看到的
		/// 仍是旧重叠 → 每帧顶开玩家。修复：MoveSplit 前强制 SyncTransforms 把帧内
		/// 所有实体弹开结果刷进物理，depenetration 看到的就是弹开后的世界。
		/// 配合实体列表遍历（不依赖物理查询的层/缓冲/pose 时效），确定性闭环。
		/// </summary>
		private void EjectEntitiesFromBody()
		{
			if (_cc == null)
			{
				return;
			}
			var match = _match;
			bool ejected = false;
			if (match != null)
			{
				var zombies = match.Zombies;
				for (int i = 0; i < zombies.Count; i++)
				{
					var z = zombies[i];
					if (z == null || z.IsDead || z.IsPlayerProxy)
					{
						continue;
					}
					// 【2026-12-16】传入玩家真实 CC：僵尸与玩家建立 IgnoreCollision（互不推动），
					// 再由僵尸侧贴体让位保证视觉不重叠；CC.Move 不再被僵尸胶囊 depenetration 顶开。
					ejected |= z.EjectFromPlayer(_cc);
				}
				var mercs = match.Mercs;
				for (int i = 0; i < mercs.Count; i++)
				{
					var m = mercs[i];
					if (m == null || m.IsDead)
					{
						continue;
					}
					ejected |= m.EjectFromPlayer();
				}
			}
			if (ejected)
			{
				// Warp 只改 transform —— 必须显式同步进 PhysX，CC.Move 的 depenetration
				// 才能看到弹开后的 collider 位置（AutoSyncTransforms=0 时不会自动同步）
				Physics.SyncTransforms();
			}
		}

		/// <summary>
		/// 【2026-12-04 修"投掷物没入墙壁消失"】弹体嵌入世界几何自救 ——
		/// SphereCast 起点球体与墙面浮点级重叠时 PhysX 初始穿透不产生命中，弹体会逐步
		/// 陷入墙体（观感：没入墙内消失、引信在墙内爆完特效被遮挡伤害落空）。
		/// 检测：球心 0.85R 内存在真实几何 collider（0.85 容差避免贴面滚地误判）→
		/// 修复：按最近 collider 的 ClosestPoint 法线把球心推出到表面外 0.02m。
		/// 实体胶囊（玩家/僵尸/佣兵）不算几何，不触发自救（与"实体不挡弹道"口径一致）。
		/// </summary>
		private bool TryEjectFromGeometry(ref Vector3 pos, int layerMask)
		{
			int m = Physics.OverlapSphereNonAlloc(pos, GrenadeRadius * 0.85f, _grenadeColBuf, layerMask,
				QueryTriggerInteraction.Ignore);
			if (m == 0)
			{
				return false;
			}
			bool embedded = false;
			Vector3 bestCand = pos;
			float bestShift = 0f;
			for (int i = 0; i < m; i++)
			{
				Collider c = _grenadeColBuf[i];
				if (c == null)
				{
					continue;
				}
				if (c.transform.IsChildOf(base.transform) || c.gameObject == base.gameObject)
				{
					continue;
				}
				if (c.GetComponentInParent<ZombieEnemy>() != null
					|| c.GetComponentInParent<MercAIController>() != null
					|| c.GetComponentInParent<FpsPlayerController>() != null)
				{
					continue;
				}
				// 【2026-12-04 修"爆炸在原点"】Collider.ClosestPoint 对非凸 MeshCollider
				// （本项目地面/建筑大量使用 BuildUpwardOnlyCollider）不支持，返回 Vector3.zero
				// → away = pos 本身（几十米）→ 候选点被算到世界原点附近 → 弹体被"弹射"到
				// 原点爆炸（伤害/火焰区全落空，日志实证 "(0.0,0.0,0.0)"）。
				// 防御：合法的自救位移只可能是亚米级 —— 候选位移 >0.5m 一律视为无效拒绝
				Vector3 cp = c.ClosestPoint(pos);
				Vector3 away = pos - cp;
				Vector3 outDir = away.sqrMagnitude > 1e-06f ? away.normalized : Vector3.up;
				Vector3 cand = cp + outDir * (GrenadeRadius + 0.02f);
				float shift = Vector3.Distance(cand, pos);
				if (shift > 0.5f)
				{
					continue;
				}
				embedded = true;
				if (shift > bestShift)
				{
					// 多几何同时嵌入（墙角）→ 取位移最大的候选，另一面下帧再推（~33ms 内出角）
					bestShift = shift;
					bestCand = cand;
				}
			}
			if (!embedded)
			{
				return false;
			}
			pos = bestCand;
			return true;
		}

		private void ApplyThrowableEffect(ThrowableKind kind, Vector3 center)
		{
			FpsSfx.PlayThrowableExplosion(center, kind);
			float pierce = ((_prog != null) ? _prog.GetArmorPierce() : 0f);
			Debug.Log($"[FpsPlayer] 💥 ApplyThrowableEffect: kind={kind} center={center:0.0} pierce={pierce:0.0}");
			switch (kind)
			{
			case ThrowableKind.Frag:
			{
				ZombieFx.Explosion(center, 1.2f);   // 【2026-12-04】火光+烟+尘环爆炸特效（替代血雾）
				ZombieFx.Blood(center, Vector3.up, 6, 1f);
				Collider[] array2 = Physics.OverlapSphere(center, 4.5f);
				for (int j = 0; j < array2.Length; j++)
				{
					ZombieEnemy componentInParent2 = array2[j].GetComponentInParent<ZombieEnemy>();
					if (!(componentInParent2 == null) && !componentInParent2.IsDead && !componentInParent2.IsPlayerProxy)
					{
						float num2 = Vector3.Distance(center, componentInParent2.transform.position);
						// 【2026-12-09 用户需求】手雷伤害大幅提高：中心/边缘系数全部数据化到 BioZConfig
						float num3 = Mathf.Lerp(1f, BioZConfig.FragEdgeDamageMul,
							Mathf.Clamp01(num2 / BioZConfig.FragRadius));
						float dmg = BioZConfig.FragDamage * num3;
						// fromLocalPlayer: true —— 自己扔的手雷伤害弹白字；不传则 BOT 伤害不会弹到自己屏幕
						componentInParent2.TakeDamage(dmg, array2[j].ClosestPoint(center), fromMelee: false, pierce,
							WeaponKind.Throwable, "你", fromLocalPlayer: true);
						if (_match != null && componentInParent2.IsDead)
						{
							_match.OnPlayerKill();
						}
						if (_prog != null)
						{
							_prog.AddDamageXp(dmg);
							_prog.AddEnergyDealt(dmg);
						}
					}
				}
				break;
			}
			case ThrowableKind.Flash:
			{
				ZombieFx.Explosion(center, 0.7f);   // 【2026-12-04】闪光弹爆点小型火光（替代血雾）
				// 【2026-12-06 用户需求】闪光弹统一口径：无伤害，范围内敌人全部失去移动能力。
				Collider[] array = Physics.OverlapSphere(center, 6f);
				int num = 0;
				for (int i = 0; i < array.Length; i++)
				{
					// 【2026-12-04 效果递减】定身时长中心→边缘：3s → 1s
					ZombieEnemy zombie = array[i].GetComponentInParent<ZombieEnemy>();
					if (zombie != null)
					{
						if (zombie.IsDead || zombie.IsPlayerProxy) continue;
						Vector3 dz = zombie.transform.position - center; dz.y = 0f;
						zombie.ApplyRoot(Mathf.Lerp(3f, 1f, Mathf.Clamp01(dz.magnitude / 6f)));
						num++;
						continue;
					}
					MercAIController merc = array[i].GetComponentInParent<MercAIController>();
					if (merc != null && !merc.IsDead)
					{
						Vector3 dm = merc.transform.position - center; dm.y = 0f;
						merc.ApplySlimeRoot(Mathf.Lerp(3f, 1f, Mathf.Clamp01(dm.magnitude / 6f)));
						num++;
						continue;
					}
					FpsPlayerController pc = array[i].GetComponentInParent<FpsPlayerController>();
					if (pc != null && pc != this && !pc.IsDead && !pc.IsZombieForm)
					{
						Vector3 dp = pc.transform.position - center; dp.y = 0f;
						pc.ApplySlimeRoot(Mathf.Lerp(3f, 1f, Mathf.Clamp01(dp.magnitude / 6f)));
						num++;
					}
				}
				Debug.Log($"[FpsPlayer] 💡 闪光弹定身 {num} 个敌人");
				break;
			}
			case ThrowableKind.Smoke:
			{
				// 【2026-12-06 用户需求】烟雾弹固定：持续伤害（低于燃烧瓶）+ 回满投掷者当前弹夹。
				// 【2026-12-04】区域型投掷物爆点吸附地面（同燃烧瓶 —— 空中引信到期不再悬空生烟）
				BioZZone.Spawn(BioZZone.Kind.Vaccine, SnapZoneToGround(center),
					vaccineScale: _prog != null && _prog.HasPassive(MutationEffect.VaccineBomb) ? _prog.SkillLevelScale() : 1f);
				// 回满"投掷者当前弹夹"：优先上次使用的枪（切到投掷槽前的 1/2 号槽），否则主武器
				int gunIdx = (_lastWeaponIndex == 1) ? 1 : 0;
				WeaponBase cur = (_weapons != null && _weapons.Length > gunIdx) ? _weapons[gunIdx] : null;
				if (cur != null && !cur.IsMelee && cur.Kind != WeaponKind.Throwable)
				{
					cur.CurrentAmmo = cur.MagSize;
					cur.IsReloading = false;
					cur.ReloadTimer = 0f;
					Debug.Log($"[FpsPlayer] 💉 烟雾弹：{cur.Name} 弹夹已回满（{cur.MagSize}）");
				}
				break;
			}
			case ThrowableKind.Molotov:
			{
				// 【2026-12-04 修"火焰区消失"】区域型投掷物爆点吸附地面 —— 引信到期时弹体
				// 可能仍在弹跳/空中（撞墙反弹），火焰区原位生成会悬空：烧不到僵尸且盒子
				// 在空中几乎不可见 = 观感"只剩爆炸没有火"。向下吸附地面后必然落地生火
				Vector3 firePos = SnapZoneToGround(center);
				ZombieFx.Explosion(center, 0.9f);   // 碎裂火光留在实际爆点
				BioZZone.Spawn(BioZZone.Kind.Fire, firePos);
				break;
			}
			}
		}

		public void SwapPrimary(WeaponBase newGun)
		{
			if (IsZombieForm || newGun == null || _weapons == null)
			{
				return;
			}
			_weapons[0] = newGun;
			_zoomStep = 0;
			ApplyZoom();
			// 武器箱换枪 —— 正持主武器时给切枪反馈
			if (_weaponIndex == 0) FpsSfx.PlayWeaponSwitch();
			if (_viewmodels != null && _viewmodels.Length != 0)
			{
				if (_viewmodels[0] != null)
				{
					UnityEngine.Object.Destroy(_viewmodels[0]);
				}
				_vmBaselineSet = false;
				BuildViewmodel(0, newGun);
			}
			if (_weaponIndex == 0)
			{
				ApplyWeaponVisual();
			}
			// 补给箱也走 SwapPrimary，但只在口袋商店面板打开时才视为购买。
			if (_pocketShopOpen && BioZLoadoutPanel.IsOpen && _match != null && !_match.InWarmup && !_match.IsEnded
				&& _prog != null && _prog.HasPocketShop)
			{
				_pocketShopReadyAt = Time.time + 12f * (2f - _prog.SkillLevelScale());
				_pocketShopOpen = false;
			}
			Debug.Log("[FpsPlayer] \ud83d\udd2b 主武器已更换为 " + newGun.Name);
		}

		// ================================================================
		// 【2026-12-06 卡顿优化】战斗资源首次渲染预热
		//
		// 根因：主武器池里的 MP5/M3/AWP/M60 只在"买枪 / 拾取武器箱"那一刻才
		//   Resources.Load(prefab + AnimatorController + Avatar) → Instantiate →
		//   首次渲染（材质 Shader 变体编译 + 贴图上传）→ Animator 首次绑定，
		//   而这些全部同步执行在按键那一帧 —— 所以第一次买枪明显卡、同一把枪
		//   第二次买又流畅。下面把这几项提前到加载遮罩期间（玩家看不到）。
		//
		// 实例渲染完不立即销毁：先暂存到 Resources.UnloadUnusedAssets 之后
		//（SceneManager 调用 PrewarmCleanup），否则刚预热的资源会被当成
		// "未使用"当场卸载，买枪时又要重新读盘。
		// ================================================================

		private static readonly List<GameObject> _prewarmStaging = new List<GameObject>(8);

		/// <summary>销毁预热暂存实例 —— SceneManager 在 UnloadUnusedAssets 之后调用</summary>
		public static void PrewarmCleanup()
		{
			for (int i = 0; i < _prewarmStaging.Count; i++)
				if (_prewarmStaging[i] != null) UnityEngine.Object.Destroy(_prewarmStaging[i]);
			_prewarmStaging.Clear();
		}

		/// <summary>
		/// 未装配过的主武器（SMG/霰弹/狙击/机枪）+ 4 种投掷物世界模型预热。
		/// 各实例化一份摆到镜头前渲染 2 帧，然后隐藏暂存，等 UnloadUnusedAssets 之后再销毁。
		/// </summary>
		public static IEnumerator PrewarmPrimaryViewmodelsRoutine(Camera cam)
		{
			if (cam == null) yield break;

			// 【2026-12-09 兜底】上一轮若被回合重建打断，预热实例可能残留在出生点附近，
			// 看起来像"巨大的 M60 摆在面前"。进入预热前先清理一次。
			PrewarmCleanup();

			var created = new List<GameObject>(8);

			WeaponKind[] kinds = { WeaponKind.Smg, WeaponKind.Shotgun, WeaponKind.Sniper, WeaponKind.Lmg };
			for (int i = 0; i < kinds.Length; i++)
			{
				try
				{
					ResolveWeaponAsset(kinds[i], out var prefabPath, out var controllerPath,
						out var avatarPath, out _);
					GameObject prefab = string.IsNullOrEmpty(prefabPath)
						? null : Resources.Load<GameObject>(prefabPath);
					RuntimeAnimatorController controller = null;
					if (!string.IsNullOrEmpty(controllerPath))
					{
						try { controller = Resources.Load<RuntimeAnimatorController>(controllerPath); }
						catch (Exception ex) { Debug.LogWarning("[FpsPlayer] 预热状态机失败: " + controllerPath + " / " + ex.Message); }
					}
					Avatar avatar = null;
					if (!string.IsNullOrEmpty(avatarPath))
					{
						try { avatar = Resources.Load<Avatar>(avatarPath); }
						catch (Exception ex) { Debug.LogWarning("[FpsPlayer] 预热 Avatar 失败: " + avatarPath + " / " + ex.Message); }
					}

					GameObject inst = SpawnPrewarmInstance(prefab, controller, avatar, cam,
						new Vector3(0f, -0.18f, 1.5f), Quaternion.identity);
					if (inst != null) created.Add(inst);
				}
				catch (Exception ex)
				{
					Debug.LogWarning("[FpsPlayer] 主武器预热失败（不影响游戏）: " + ex.Message);
				}
			}

			// 投掷物世界模型 —— 第一次投掷才 Resources.Load，同样提前加载 + 首渲染
			ThrowableKind[] throws =
			{
				ThrowableKind.Frag, ThrowableKind.Flash, ThrowableKind.Smoke, ThrowableKind.Molotov
			};
			for (int i = 0; i < throws.Length; i++)
			{
				try
				{
					GameObject prefab = Resources.Load<GameObject>(ThrowablePrefabPath(throws[i]));
					GameObject inst = SpawnPrewarmInstance(prefab, null, null, cam,
						new Vector3(0.35f - i * 0.12f, -0.3f, 1.8f), Quaternion.identity);
					if (inst != null) created.Add(inst);
				}
				catch (Exception ex)
				{
					Debug.LogWarning("[FpsPlayer] 投掷物预热失败（不影响游戏）: " + ex.Message);
				}
			}

			yield return null;   // 渲染 2 帧 —— Shader 变体编译 / 贴图上传在这里发生
			yield return null;

			for (int i = 0; i < created.Count; i++) StagePrewarmInstance(created[i]);

			// 狙击镜遮罩 —— 第一次开镜才生成 512 高程序化贴图
			SniperScopeOverlay.Prewarm();
		}

		/// <summary>
		/// 已装配但从未显示过的 viewmodel（手枪/刀/投掷）各激活一帧 ——
		/// 它们的材质 Shader 变体与 Animator 绑定同样压在第一次切枪那一帧。
		/// </summary>
		public IEnumerator PrewarmBuiltViewmodelsRoutine()
		{
			if (_viewmodels == null || _viewmodels.Length == 0) yield break;

			var activated = new List<GameObject>(_viewmodels.Length);
			for (int i = 0; i < _viewmodels.Length; i++)
			{
				GameObject vm = _viewmodels[i];
				if (vm == null || vm.activeSelf) continue;
				vm.SetActive(true);
				activated.Add(vm);
			}

			yield return null;
			yield return null;

			for (int i = 0; i < activated.Count; i++)
				if (activated[i] != null) activated[i].SetActive(false);
			ApplyWeaponVisual();   // 恢复当前手持武器的显示状态
		}

		private static GameObject SpawnPrewarmInstance(GameObject prefab, RuntimeAnimatorController controller,
			Avatar avatar, Camera cam, Vector3 localOffset, Quaternion localRot)
		{
			if (prefab == null) return null;

			GameObject go = UnityEngine.Object.Instantiate(prefab);
			go.name = "Prewarm_" + prefab.name;
			// 【2026-12-09】创建即登记 —— 预热协程若被回合重建打断，下一轮 PrewarmCleanup 也能销毁
			_prewarmStaging.Add(go);
			go.transform.SetPositionAndRotation(
				cam.transform.position + cam.transform.rotation * localOffset,
				cam.transform.rotation * localRot);
			go.SetActive(true);

			// 临时实例不参与任何玩法：关碰撞/相机/灯/监听，移除刚体
			foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
			foreach (var cam2 in go.GetComponentsInChildren<Camera>(true)) cam2.enabled = false;
			foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
			foreach (var al in go.GetComponentsInChildren<AudioListener>(true)) al.enabled = false;
			foreach (var src in go.GetComponentsInChildren<AudioSource>(true)) src.enabled = false;
			foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.Destroy(rb);

			if (controller != null)
			{
				Animator anim = go.GetComponent<Animator>();
				if (anim == null) anim = go.AddComponent<Animator>();
				anim.runtimeAnimatorController = controller;
				if (avatar != null) anim.avatar = avatar;
				anim.applyRootMotion = false;
				anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
				anim.SetLayerWeight(0, 1f);
				anim.enabled = true;
			}
			return go;
		}

		private static void StagePrewarmInstance(GameObject inst)
		{
			if (inst == null) return;
			inst.SetActive(false);
			if (!_prewarmStaging.Contains(inst)) _prewarmStaging.Add(inst);   // 创建时已登记 → 防重复
		}

		public void AddZoneDamageResult(float dmg, bool killed)
		{
			if (_prog != null)
			{
				_prog.AddDamageXp(dmg);
				_prog.AddEnergyDealt(dmg);
			}
			if (killed && _match != null)
			{
				_match.OnPlayerKill();
			}
		}

		/// <summary>【2026-12-07】学会炸弹技能后，把 4 号槽预选到对应投掷物，按 4 直接拿出来</summary>
		private void FocusThrowable(ThrowableKind kind)
		{
			if (_throwables == null || _weapons == null || _weapons.Length < 4) return;
			int idx = -1;
			for (int i = 0; i < _throwables.Count; i++)
			{
				if (_throwables[i] != null && _throwables[i].ThrowKind == kind && _throwables[i].CurrentAmmo > 0)
				{
					idx = i;
					break;
				}
			}
			if (idx < 0) return;
			if (_weaponIndex == 3) EquipThrowable(idx);   // 正拿着投掷物 → 立即切到新弹种
			else { _throwableIndex = idx; _weapons[3] = _throwables[idx]; }
		}

		public void AddThrowableAmmo(ThrowableKind kind, int count)
		{
			if (_throwables == null)
			{
				return;
			}
			foreach (WeaponBase throwable in _throwables)
			{
				if (throwable.ThrowKind == kind)
				{
					throwable.CurrentAmmo += count;
					throwable.MagSize = Mathf.Max(throwable.MagSize, throwable.CurrentAmmo);
					Debug.Log($"[FpsPlayer] \ud83d\udce6 投掷补货：{throwable.Name} → ×{throwable.CurrentAmmo}");
					if (_weaponIndex == 3 && _weapons[3] == throwable)
					{
						ApplyWeaponVisual();
					}
					break;
				}
			}
		}

		/// <summary>【2026-12-09】疫苗雾持续回弹：把当前手持枪械弹夹补满（投掷/近战不处理）。</summary>
		public void RefillCurrentMagazine()
		{
			WeaponBase cur = CurrentWeapon;
			if (cur == null || cur.IsMelee || cur.Kind == WeaponKind.Throwable)
			{
				return;
			}
			cur.CurrentAmmo = cur.MagSize;
			cur.IsReloading = false;
			cur.ReloadTimer = 0f;
		}

		private bool _pocketShopOpen;
		private float _pocketShopReadyAt;

		private void HandleWarmupLoadout(FpsInput input)
		{
			if (input.WeaponSelectPressed && !IsZombieForm && !_dead)
			{
				bool inWarmup = _match != null && _match.InWarmup;
				bool shopMode = _match != null && !inWarmup && !_match.IsEnded
					&& _prog != null && _prog.HasPocketShop && Time.time >= _pocketShopReadyAt;
				if ((inWarmup || shopMode) && Time.frameCount != BioZLoadoutPanel.LastClosedFrame)
				{
					BioZLoadoutPanel.Toggle(this, shopMode);
					_pocketShopOpen = shopMode && BioZLoadoutPanel.IsOpen;
				}
			}
		}

		// 【2026-12-06 用户需求】5 键长按连续学技能 —— 按下立即学，按住 0.4s 后每 0.12s 学一次
		private float _skillAcquireNextAt;
		private bool _skillAcquireHeldLast;

		private bool SkillAcquireTriggered(FpsInput input)
		{
			if (input.SkillAcquirePressed)
			{
				_skillAcquireHeldLast = true;
				_skillAcquireNextAt = Time.time + 0.4f;
				return true;
			}
			bool held = input.SkillAcquireHeld;
			if (held && _skillAcquireHeldLast && Time.time >= _skillAcquireNextAt)
			{
				_skillAcquireNextAt = Time.time + 0.12f;
				return true;
			}
			if (!held) _skillAcquireHeldLast = false;
			return false;
		}

		private void HandleSkillKeys(FpsInput input)
		{
			if (_prog == null)
			{
				return;
			}
			// 【2026-12-03 终结者模式】无技能池 —— O 面板/5 学技能全部关闭
			// （BioZSkillHub 面板本身仍可被其他模式静态调用，这里只挡玩家输入入口）
			if (!_prog.SkillsEnabled)
			{
				return;
			}
			if (IsZombieForm)
			{
				BioZProgression bioZProgression = ((_zombieProxy != null && _zombieProxy.Progression != null) ? _zombieProxy.Progression : _prog);
				if (bioZProgression == null)
				{
					return;
				}
				if (SkillAcquireTriggered(input))
				{
					if (!bioZProgression.TryAcquireRandomNewSkill())
					{
						_skillAcquireHeldLast = false;   // 学不动了 —— 松开前不再重试
						Debug.Log($"[BioZ] 僵尸形态学习失败：{bioZProgression.LastSkillLearnFail}");
					}
				}
				else if (input.SkillPanelPressed && Time.frameCount != BioZSkillHub.LastClosedFrame)
				{
					BioZSkillHub.Toggle(bioZProgression);
				}
			}
			else if (SkillAcquireTriggered(input))
			{
				if (!_prog.TryAcquireRandomNewSkill())
				{
					_skillAcquireHeldLast = false;   // 学不动了 —— 松开前不再重试
					Debug.Log($"[BioZ] 学习失败：{_prog.LastSkillLearnFail}");
				}
			}
			else if (input.SkillPanelPressed && Time.frameCount != BioZSkillHub.LastClosedFrame)
			{
				BioZSkillHub.Toggle(_prog);
			}
		}

		public void ApplyDamageBoost(float duration)
		{
			_damageBoostUntil = Time.time + duration;
		}

		/// <summary>
		/// 【2026-12-06 用户需求】补给箱弹药奖励：所有枪械弹药全部补满。
		/// 备弹补到上限，弹匣也补满并取消换弹；近战/投掷物不参与。
		/// </summary>
		public void RefillAllAmmo()
		{
			if (_weapons == null) return;
			for (int i = 0; i < _weapons.Length; i++)
			{
				WeaponBase w = _weapons[i];
				if (w == null || w.IsMelee || w.Kind == WeaponKind.Throwable) continue;
				w.ReserveAmmo = w.ReserveMax;
				if (!w.InfiniteMagazine) w.CurrentAmmo = w.MagSize;
				w.IsReloading = false;
				w.ReloadTimer = 0f;
			}
		}

		/// <summary>
		/// 【2026-12-05 修"隔墙吸人/瞬移"】鬼手拉拽入口（保留旧名，内部行为已改）：
		///   ① 整段路径做世界几何胶囊校验（含 MinimapHidden 边界墙，过滤角色实体）
		///   ② 落点净空 + 必须有地面，防止拉进墙里/虚空
		///   ③ 不再直接 transform.position，改为 0.2s 平滑 CC.Move（见 HandleMovement）
		/// 任一项失败 → 保持原位，绝不穿墙。
		/// </summary>
		private bool _blackHolePull;
		private float _blackHolePullReadyAt;

		public bool PullTowardsInstant(Vector3 source, float distance, bool blackHole = false)
		{
			if (_dead || _cc == null || IsZombieForm || (_pullActive && (blackHole || !_blackHolePull))
				|| (blackHole && Time.time < _blackHolePullReadyAt)) return false;
			Vector3 dir = source - base.transform.position;
			dir.y = 0f;
			float mag = dir.magnitude;
			if (mag <= distance + 0.05f || mag < 0.01f) return false;   // 已在身前，不用拉

			Vector3 target = source - dir.normalized * distance;
			target.y = base.transform.position.y;                // 只做水平拉拽，不改变脚底高度

			float r = Mathf.Max(0.1f, _cc.radius * 0.9f);
			float chestY = Mathf.Max(r, _cc.height * 0.55f);

			// ① 起点 → 终点整段路径：中间有墙/集装箱/边界墙就放弃
			if (BotPerception.WorldCapsuleBlocked(
					base.transform.position + Vector3.up * chestY,
					target + Vector3.up * chestY, r))
				return false;

			// ② 落点不能卡在墙体/实体里（WorldCapsuleBlocked 过滤角色，实体另查）
			if (BotPerception.WorldCapsuleBlocked(target + Vector3.up * chestY,
					target + Vector3.up * chestY, r))
				return false;
			if (BotPerception.IsPointNearEntity(target, 0.8f))
				return false;

			// ③ 整段拉拽路径的地面必须基本同层（地面高度只用于校验，绝不写入 target.y）
			//    —— 上一版把落点地面高度写进 Y，拉到箱子/台阶顶面会先被抬高、拉完再掉下来，
			//    观感就是"间断性上下快速移动"（屠夫鬼手 8s 一次，与症状周期吻合）
			//    现在沿途采样：无地面 / 斜坡 / 命中角色 / 高差 >0.25m 全部放弃
			int groundMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			float startY = base.transform.position.y;
			for (int i = 1; i <= 6; i++)
			{
				Vector3 sample = Vector3.Lerp(base.transform.position, target, i / 6f);
				if (!Physics.Raycast(sample + Vector3.up * 1.2f, Vector3.down, out var ground, 3f,
						groundMask, QueryTriggerInteraction.Ignore)
					|| ground.normal.y < 0.5f
					|| BotPerception.IsCharacterCollider(ground.collider)
					|| Mathf.Abs(ground.point.y - startY) > 0.25f)
					return false;
			}

			// 清掉残留击退/外力，进入平滑拉拽
			_knockPending = Vector3.zero;
			_externalImpulse = Vector3.zero;
			_blackHolePull = blackHole;
			if (blackHole) _blackHolePullReadyAt = Time.time + 0.25f;
			else _blackHolePullReadyAt = Time.time + PullDuration;
			_pullActive = true;
			_pullStart = base.transform.position;
			_pullTarget = target;   // target.y 始终 = 拉拽开始时的脚底高度
			_pullElapsed = 0f;
			_pullSpeed = Vector3.zero;
			return true;
		}

		/// <summary>取消尚未完成的鬼手平滑拉拽</summary>
		internal void CancelBlackHolePull()
		{
			if (_blackHolePull) CancelPull();
		}

		private void CancelPull()
		{
			_blackHolePull = false;
			_pullActive = false;
			_pullSpeed = Vector3.zero;
		}

		public void ApplyKnockback(Vector3 impulse)
		{
			if (_prog != null)
			{
				impulse *= 1f - _prog.GetKnockbackResist();
			}
			// 【2026-12-02 修"攻击时画面跳动"】残余击退冲量（鬼手/践踏已改为直接生效，不再走这里）：
			// ① 去掉垂直分量 —— 避免视角上下猛跳；
			// ② 单次冲量上限 6m/s；
			// ③ **不直接叠加到当前帧位移**，放入 _knockPending 由每帧缓慢释放（约 0.25s 铺开）——
			//    一帧 0.1~0.2m 的硬跳变正是"画面跳动"的观感来源，现在是平滑被拽过去。
			impulse.y = 0f;
			float mag = impulse.magnitude;
			if (mag > 6f)
			{
				impulse *= 6f / mag;
			}
			_knockPending += impulse;
		}

		/// <summary>
		/// 【2026-12-09】新回合恢复疫苗炸弹技能后补发一枚疫苗弹。
		/// 写入 _bombSkillGranted，避免同一局内后续 ImportSkills 事件重复发弹。
		/// </summary>
		private void GrantCarriedThrowables()
		{
			if (_prog == null)
			{
				return;
			}
			if (_prog.HasPassive(MutationEffect.VaccineBomb) && _bombSkillGranted.Add("vaccine_bomb"))
			{
				AddThrowableAmmo(ThrowableKind.Smoke, 1);
				Debug.Log("[FpsPlayer] 💉 疫苗炸弹（跨回合恢复）—— 获得疫苗弹 ×1");
			}
		}

		private void OnBioSkillGranted(MutationSkillDef def)
		{
			// 防止形态切换时 ImportSkills 重复发放疫苗弹。
			if (def.effect == MutationEffect.VaccineBomb)
			{
				if (_bombSkillGranted.Add(def.id))
				{
					AddThrowableAmmo(ThrowableKind.Smoke, 1);
					FocusThrowable(ThrowableKind.Smoke);
					Debug.Log("[FpsPlayer] 💉 学会「疫苗炸弹」—— 获得烟雾弹 ×1");
				}
				return;
			}
			// 备弹补充不再做一次性扩仓 —— 由 RefreshReserveAmmoBonus 按等级动态重算，
			// 这样 Lv1→Lv10 的成长（满 100% 无限备弹）才能正确生效。
		}

		public void ApplyBackstabCounter(float disarmSeconds, float damage)
		{
			if (!_dead && !IsZombieForm)
			{
				_disarmUntil = Time.time + disarmSeconds;
				TakeDamage(damage, base.transform.position);
			}
		}

		public void ApplyInputInvert(float seconds)
		{
			if (!_dead && !IsZombieForm)
			{
				_inputInvertUntil = Mathf.Max(_inputInvertUntil, Time.time + seconds);
			}
		}

		public void ApplySlimeSlow()
		{
			if (!_dead && !IsZombieForm)
			{
				_slimeSlowUntil = Time.time + 0.8f;
			}
		}

		public void ApplySlimeRoot(float seconds)
		{
			if (!_dead && !IsZombieForm)
			{
				_slimeRootUntil = Time.time + seconds;
			}
		}

		public void BecomeHero()
		{
			if (!_isHero && !_dead && !IsZombieForm)
			{
				_isHero = true;
				_hp = 5000f;
				Debug.Log("[BioZ] ⚡ 玩家成为英雄 —— HP5000 / 伤害×3 / 无限弹药");
			}
		}

		/// <summary>
		/// 【2026-12-03 终结者模式】变幽灵猎手 —— 8000血/强制近战（轻1000/重4000）/不能切枪。
		/// 由 Match.TryBecomeGhostHunter 校验并消耗配额后调用；一次定终身（死了不能再变）。
		/// </summary>
		public void BecomeGhostHunter()
		{
			if (_isGhostHunter || _dead || IsZombieForm) return;
			_isGhostHunter = true;
			_hp = BioZConfig.GhostHunterHp;
			SwitchWeapon(2);   // 强制切到 Knife 槽（槽位 2 = 近战）
			Debug.Log("[BioMatch] 🗡️ 玩家变身为幽灵猎手 —— HP8000 / 强制近战 / 轻1000重4000");
		}

		public void TakeDamage(float dmg, Vector3 hitPoint)
		{
			TakeDamage(dmg, hitPoint, null, fromMelee: false);
		}

		public void TakeDamage(float dmg, Vector3 hitPoint, ZombieEnemy zombieAttacker)
		{
			TakeDamage(dmg, hitPoint, zombieAttacker, fromMelee: false);
		}

		public void TakeDamage(float dmg, Vector3 hitPoint, ZombieEnemy zombieAttacker, bool fromMelee,
			UnityEngine.Object directHumanGunSource = null, bool scratchOnly = false)
		{
			if (_dead)
			{
				return;
			}
			// 【2026-12-09 用户需求】回合时间到/胜负已定后伤害无效（含僵尸感染人类），
			// 直到下一回合 RestartRound 重新开始才恢复结算。
			if (_match != null && !_match.DamageAllowed)
			{
				return;
			}
			if (scratchOnly)
			{
				float scratchDamage = dmg * (1f - (_prog?.GetDamageTakenReduce() ?? 0f)) * (_prog?.GetGlassCannonTakenMultiplier() ?? 1f);
				_hp -= Mathf.Clamp(scratchDamage, 0f, Mathf.Max(0f, _hp - 1f));
				_lastCombatTime = Time.time;
				return;
			}
			float num = dmg;
			if (_prog != null)
			{
				_prog.AddEnergyTaken(num);
				num *= 1f - _prog.GetDamageTakenReduce();
				if (!IsZombieForm) num *= _prog.GetGlassCannonTakenMultiplier();
			}
			if (IsZombieForm && directHumanGunSource != null && directHumanGunSource == _painMemorySource)
				num *= Progression != null ? Progression.GetPainMemoryMultiplier() : 1f;
			_lastCombatTime = Time.time;
			_hp -= num;
			// 【2026-12-07 用户需求】玩家被僵尸近战/猎犬命中要有击退反馈（不再是“被打和没打一样”）
			if (zombieAttacker != null && !IsZombieForm && _hp > 0f)
			{
				Vector3 knockDir = base.transform.position - zombieAttacker.transform.position;
				knockDir.y = 0f;
				if (knockDir.sqrMagnitude < 0.001f) knockDir = -base.transform.forward;
				ApplyKnockback(knockDir.normalized * 5f);   // 内部再乘 1 - 坚持不懈
			}
			if (zombieAttacker != null)
			{
				_lastAttackerName = ((_match != null) ? _match.ZombieDisplayName(zombieAttacker) : zombieAttacker.DisplayName);
			}
			if (_hp <= 0f)
			{
				_hp = 0f;
				if (!IsZombieForm)
				{
					BecomeZombie(zombieAttacker);
				}
				else
				{
					_painMemorySource = directHumanGunSource;
					if (_match is BiochemicalZMatch bioZ)
					{
						bioZ.InvalidateHuntingTarget();
						bioZ.SpawnBlackHole(transform.position, ActiveProgression);
					}
					if (!fromMelee) StartCoroutine(RespawnAsZombie());
					else Die();
				}
			}
		}

		private void BecomeZombie(ZombieEnemy attacker)
		{
			// 【2026-12-06 三级形态】被母体/终结者感染 → 进化级；被普通/进化感染 → 普通级；
			// 家族随攻击者，玩家僵尸形态因此拥有对应的血量与 G 技能
			ZombieForm tier = attacker != null
				&& (attacker.IsMother || attacker.Form == ZombieForm.Terminator)
					? ZombieForm.Evolved : ZombieForm.Normal;
			ZombieClassId family = attacker != null ? attacker.ClassId : ZombieClassId.Normal;
			if (_match is BiochemicalZMatch bioZ) bioZ.ApplyInfectionRally(attacker);
			EnterZombieForm(tier, family);
		}

		// 玩家替身不持有实际生命值，事件治疗必须落到玩家本体。
		internal void HealZombieFromInfection(float ratio)
		{
			if (!IsZombieForm || _dead || IsRespawning || _hp <= 0f) return;
			float maxHp = MaxHpLive;
			_hp = Mathf.Min(maxHp, _hp + maxHp * ratio);
		}

		/// <summary>
		/// 【2026-12-06 用户需求】开局感染爆发抽中玩家 —— 直接以母体形态感染（不经过伤害结算）。
		/// Match 在 Warmup 结束的感染爆发里调用。
		/// </summary>
		public void InfectAsInitialMother(ZombieClassId family)
		{
			if (IsZombieForm || _dead) return;
			_lastAttackerName = "感染爆发";
			EnterZombieForm(ZombieForm.Mother, family);
		}

		/// <summary>玩家进入僵尸形态 —— 音效/形态切换/替身创建（伤害感染与开局感染共用）</summary>
		private void EnterZombieForm(ZombieForm tier, ZombieClassId family)
		{
			// 玩家本人被感染 —— 第一人称贴耳音效（放在替身创建前，替身创建失败也不丢音效）
			FpsSfx.PlayPlayerInfected();
			CancelPull();   // 形态切换取消未完成的鬼手拉拽
			ClearRoundSkillState();
			IsZombieForm = true;
			_zoomStep = 0;
			ApplyZoom();
			CreateZombieProxy(tier, family);
			_hp = MaxHpLive;
		}

		private void CreateZombieProxy(ZombieForm tier, ZombieClassId family)
		{
			// 【2026-12-05 卡顿优化】替身不可见（渲染器全关）—— 只建逻辑/碰撞/成长数据，
			// 跳过模型 Instantiate、头顶血条、NavMeshAgent 与骨架动画，
			// 感染瞬间不再付出整套僵尸生成成本。
			_zombieProxy = ZombieEnemy.Create(base.transform.parent, base.transform.position,
				tier, this, _match, family, buildVisual: false);
			if (_zombieProxy != null)
			{
				_zombieProxy.IsPlayerProxy = true;
				_zombieProxy.enabled = false;
				_zombieMaxHp = _zombieProxy.MaxHpValue;
				BioZProgression progression = _zombieProxy.Progression;
				if (progression != null)
				{
					progression.IsPlayerControlled = true;
					progression.AutoCastActiveSkills = false;   // 主动技能（兽颅）由玩家按 4 手动释放
					if (_prog != null)
					{
						// 【2026-12-13】先同步等级，否则代理 Level=1 却导入多个技能，可学点会被钳成 0
						progression.ImportLevelFrom(_prog);
						// 【2026-12-02 技能随迁】人类已学技能全部带给僵尸代理 ——
						// 僵尸/通用技能随即生效；人类技能在僵尸形态无消费点自然休眠
						progression.ImportSkills(_prog.ExportSkillDefs());
						// 【2026-12-02 修点数翻倍】必须"转移"（取走并清零）而非复制 ——
						// 旧实现只给对方加、自己不清，人类↔僵尸来回一次点数就翻倍
						progression.AddSkillPoints(_prog.TakeAllSkillPoints());
					}
				}
				Collider[] componentsInChildren = _zombieProxy.GetComponentsInChildren<Collider>();
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].isTrigger = true;
				}
				Renderer[] componentsInChildren2 = _zombieProxy.GetComponentsInChildren<Renderer>();
				for (int i = 0; i < componentsInChildren2.Length; i++)
				{
					componentsInChildren2[i].enabled = false;
				}
				NavMeshAgent component = _zombieProxy.GetComponent<NavMeshAgent>();
				if (component != null)
				{
					component.enabled = false;
				}
				ApplyZombieViewmodel();
			}
			if (_match != null)
			{
				_match.OnPlayerBecameZombie(_zombieProxy, _lastAttackerName);
			}
		}

		private IEnumerator RespawnAsZombie()
		{
			if (_respawning)
			{
				yield break;
			}
			_respawning = true;
			_dead = true;
			StartCoroutine(DeathPoseRoutine(0.7f));   // 【2026-12-13】被击倒也有死亡视角，而不是直接定格
			if (_cc != null)
			{
				_cc.enabled = false;
			}
			Debug.Log("[BioZ] 玩家僵尸被击倒 —— 3s 后复活（近战处决才会真死亡）");
			yield return new WaitForSeconds(3f);
			_respawning = false;
			RestoreFirstPersonCam();   // 复活前恢复镜头姿态
			if (_match != null && _match.IsEnded)
			{
				Die();
				yield break;
			}
			Vector3 position = ((_match != null) ? _match.GetZombieRespawnPos(base.transform.position) : base.transform.position);
			if (_cc != null)
			{
				_cc.enabled = false;
				base.transform.position = position;
				Physics.SyncTransforms();
				_cc.enabled = true;
			}
			if (_zombieProxy != null)
			{
				_zombieProxy.transform.position = position;
			}
			_hp = MaxHpLive;
			_dead = false;
			Debug.Log($"[BioZ] 玩家僵尸已复活 @ ({position.x:0.0},{position.y:0.0},{position.z:0.0})");
		}

		private void ApplyZombieViewmodel()
		{
			if (_viewmodels != null)
			{
				for (int i = 0; i < _viewmodels.Length; i++)
				{
					GameObject gameObject = _viewmodels[i];
					if (!(gameObject == null))
					{
						Renderer[] componentsInChildren = gameObject.GetComponentsInChildren<Renderer>(includeInactive: true);
						for (int j = 0; j < componentsInChildren.Length; j++)
						{
							componentsInChildren[j].enabled = false;
						}
						gameObject.SetActive(value: false);
					}
				}
			}
			ShowZombieHands();
		}

		// 【2026-12-16】僵尸第一人称双手专用提亮材质 —— 只改玩家视角的手，不改世界里的僵尸模型
		private static Material _zombieHandsVmMaterial;
		private static void ApplyZombieHandsVmMaterial(List<Renderer> hands)
		{
			if (hands == null || hands.Count == 0) return;
			if (_zombieHandsVmMaterial == null)
			{
				Material src = hands[0].sharedMaterial;
				if (src == null) return;
				var mat = new Material(src);
				if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(1.25f, 1.12f, 1.05f, 1f));
				// 原导入法线在 Standard 下会把掌心压成死黑，第一人称手模不需要法线细节
				if (mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", null);
				mat.DisableKeyword("_NORMALMAP");
				mat.EnableKeyword("_EMISSION");
				if (mat.HasProperty("_EmissionColor"))
					mat.SetColor("_EmissionColor", new Color(0.18f, 0.10f, 0.08f, 1f));
				_zombieHandsVmMaterial = mat;
			}
			for (int i = 0; i < hands.Count; i++)
				if (hands[i] != null) hands[i].sharedMaterial = _zombieHandsVmMaterial;
		}

		private void ShowZombieHands()
		{
			if (_zombieHandsVm != null)
			{
				_zombieHandsVm.SetActive(value: true);
				ResetZombieRigPose();   // 上次爪击若被中断，先把双手还原到装配姿态
			}
			else
			{
				if (_viewmodelAnchor == null)
				{
					return;
				}
				// 【2026-12-05 优化】复用 ZombieEnemy 的静态模型缓存，不再每次 Resources.Load
				GameObject gameObject = ZombieEnemy.ZombieManPrefab;
				if (gameObject == null)
				{
					Debug.LogWarning("[FpsPlayer] 僵尸手模型缺失：Resources/Zombies/Zombie_Man —— 保留空手");
					return;
				}
				_zombieHandsVm = UnityEngine.Object.Instantiate(gameObject, _viewmodelAnchor);
				_zombieHandsVm.name = "ZombieHands";
				int num = LayerMask.NameToLayer("ViewModel");
				List<Renderer> list = new List<Renderer>(4);
				Renderer[] componentsInChildren = _zombieHandsVm.GetComponentsInChildren<Renderer>(includeInactive: true);
				foreach (Renderer renderer in componentsInChildren)
				{
					if (renderer.enabled = renderer.gameObject.name.ToLowerInvariant().Contains("hand"))
					{
						list.Add(renderer);
						if (num >= 0)
						{
							renderer.gameObject.layer = num;
						}
					}
				}
				if (list.Count == 0)
				{
					Debug.LogWarning("[FpsPlayer] ⚠ 僵尸模型里没找到含 'hand' 的手部渲染器 —— 双手无法显示");
					return;
				}
				ApplyZombieHandsVmMaterial(list);
				Transform transform = _zombieHandsVm.transform;
				transform.localScale = Vector3.one;
				transform.localRotation = Quaternion.identity;
				transform.localPosition = Vector3.zero;

				// 【2026-12-05 优化】装配参数已缓存 → 直接套用，跳过骨骼查找与包围盒计算
				if (_zombieHandsCfgValid)
				{
					transform.localScale = Vector3.one * _zombieHandsCfgScale;
					transform.localRotation = _zombieHandsCfgRot;
					transform.localPosition = _zombieHandsCfgPos;
					FinishZombieHandsSetup(transform);
					return;
				}

				Transform transform2 = null;
				Transform transform3 = null;
				Transform[] componentsInChildren2 = _zombieHandsVm.GetComponentsInChildren<Transform>(includeInactive: true);
				foreach (Transform transform4 in componentsInChildren2)
				{
					if (transform4.name.Equals("hand_r", StringComparison.OrdinalIgnoreCase))
					{
						transform2 = transform4;
					}
					else if (transform4.name.Equals("hand_l", StringComparison.OrdinalIgnoreCase))
					{
						transform3 = transform4;
					}
					if (transform2 != null && transform3 != null)
					{
						break;
					}
				}
				Bounds bounds = default(Bounds);
				bool flag2 = false;
				foreach (Renderer item in list)
				{
					SkinnedMeshRenderer skinnedMeshRenderer = item as SkinnedMeshRenderer;
					Bounds bounds2;
					if (skinnedMeshRenderer != null && skinnedMeshRenderer.sharedMesh != null)
					{
						bounds2 = skinnedMeshRenderer.sharedMesh.bounds;
					}
					else
					{
						MeshFilter component = item.GetComponent<MeshFilter>();
						if (component == null || component.sharedMesh == null)
						{
							continue;
						}
						bounds2 = component.sharedMesh.bounds;
					}
					Vector3 center = transform.InverseTransformPoint(item.transform.TransformPoint(bounds2.center));
					Vector3 size = Vector3.Scale(bounds2.size, item.transform.lossyScale);
					Bounds bounds3 = new Bounds(center, size);
					if (!flag2)
					{
						bounds = bounds3;
						flag2 = true;
					}
					else
					{
						bounds.Encapsulate(bounds3);
					}
				}
				float num2 = ((transform2 != null && transform3 != null) ? Vector3.Distance(transform2.position, transform3.position) : 0f);
				float num3 = ((num2 > 0.05f) ? num2 : (flag2 ? Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)) : 1f));
				float num4 = ((num3 > 0.001f) ? Mathf.Clamp(0.75f / num3, 0.05f, 50f) : 1f);
				Quaternion quaternion = Quaternion.Euler(0f, -90f, 0f);
				transform.localScale = Vector3.one * num4;
				transform.localRotation = quaternion;
				Vector3 vector = new Vector3(0.16f, -0.18f, 0.45f);
				if (transform2 != null)
				{
					Vector3 vector2 = transform.InverseTransformPoint(transform2.position);
					transform.localPosition = vector - quaternion * (vector2 * num4);
				}
				else
				{
					Vector3 vector3 = new Vector3(0.06f, -0.22f, 0.48f);
					Vector3 vector4 = quaternion * (flag2 ? (bounds.center * num4) : Vector3.zero);
					transform.localPosition = vector3 - vector4;
				}
				FinishZombieHandsSetup(transform);

				// 缓存本次装配结果（同一 prefab 每次实例化层级一致，后续直接复用）
				_zombieHandsCfgScale = num4;
				_zombieHandsCfgRot = quaternion;
				_zombieHandsCfgPos = transform.localPosition;
				_zombieHandsCfgValid = true;

				Debug.Log($"[FpsPlayer] 僵尸双手已装配：手部渲染器 {list.Count} 个，" + $"网格尺寸 {bounds.size.x:0.00}×{bounds.size.y:0.00}×{bounds.size.z:0.00}m，" + $"双手骨骼间距 {num2:0.00}m，缩放 ×{num4:0.000}，" + "骨骼锚定=" + ((transform2 != null) ? "hand_r" : "包围盒中心"));
			}
		}

		/// <summary>僵尸双手公共收尾 —— 蒙皮常更新、去碰撞、关注解器（首次与缓存路径共用）</summary>
		private void FinishZombieHandsSetup(Transform root)
		{
			SkinnedMeshRenderer[] smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
			for (int i = 0; i < smrs.Length; i++)
			{
				smrs[i].updateWhenOffscreen = true;
			}
			Collider[] cols = root.GetComponentsInChildren<Collider>(includeInactive: true);
			for (int i = 0; i < cols.Length; i++)
			{
				UnityEngine.Object.Destroy(cols[i]);
			}
			Animator anim = root.GetComponentInChildren<Animator>(includeInactive: true);
			if (anim != null)
			{
				anim.applyRootMotion = false;
				anim.enabled = false;
			}
			// 【2026-12-13】缓存双手骨骼 + 装配基准姿态（爪击协程从这组基准出发并负责还原）
			_zombieArmL = null;
			_zombieArmR = null;
			Transform[] all = root.GetComponentsInChildren<Transform>(true);
			for (int i = 0; i < all.Length; i++)
			{
				string n = all[i].name;
				if (_zombieArmL == null && n.Equals("upperarm_l", System.StringComparison.OrdinalIgnoreCase))
					_zombieArmL = all[i];
				else if (_zombieArmR == null && n.Equals("upperarm_r", System.StringComparison.OrdinalIgnoreCase))
					_zombieArmR = all[i];
			}
			// 以视模型相机为参照独立摆放双手，不受武器挂点偏右或原模型展臂姿势影响。
			PoseZombieArm(_zombieArmL, "_l", -1f);
			PoseZombieArm(_zombieArmR, "_r", 1f);
			_zombieArmLBasePos = _zombieArmL != null ? _zombieArmL.localPosition : Vector3.zero;
			_zombieArmRBasePos = _zombieArmR != null ? _zombieArmR.localPosition : Vector3.zero;
			_zombieRigBasePos = root.localPosition;
			_zombieRigBaseRot = root.localRotation;
			_zombieArmLBaseRot = (_zombieArmL != null) ? _zombieArmL.localRotation : Quaternion.identity;
			_zombieArmRBaseRot = (_zombieArmR != null) ? _zombieArmR.localRotation : Quaternion.identity;
			_zombieRigBaseValid = true;
		}

		private void PoseZombieArm(Transform arm, string suffix, float side)
		{
			if (arm == null) return;
			Transform hand = arm.Find("lowerarm" + suffix + "/hand" + suffix);
			if (hand == null) return;
			Transform view = _camera.transform;
			Transform middle = hand.Find("middle_01" + suffix);
			Transform index = hand.Find("index_01" + suffix);
			Transform pinky = hand.Find("pinky_01" + suffix);
			// 从指根推导掌面的正向，避免左右手骨局部轴不同而出现反掌。
			if (middle != null && index != null && pinky != null)
			{
				Vector3 forward = middle.position - hand.position;
				Vector3 right = (pinky.position - index.position) * side;
				Quaternion palm = Quaternion.LookRotation(forward, Vector3.Cross(forward, right));
				arm.rotation = view.rotation * Quaternion.Euler(5f, -side * 10f, side * 12f) * Quaternion.Inverse(palm) * arm.rotation;
			}
			// 把腕点到目标的世界位移换算为上臂父节点的局部偏移，不改腕骨本身。
			Vector3 wrist = view.TransformPoint(new Vector3(side * 0.21f, -0.23f, 0.62f));
			arm.localPosition += arm.parent.InverseTransformVector(wrist - hand.position);
		}

		/// <summary>把视模型根节点与左右上臂还原到待机姿态（进入僵尸形态或爪击被打断时使用）。</summary>
		private void ResetZombieRigPose()
		{
			if (!_zombieRigBaseValid || _zombieHandsVm == null)
			{
				return;
			}
			Transform rig = _zombieHandsVm.transform;
			rig.localPosition = _zombieRigBasePos;
			rig.localRotation = _zombieRigBaseRot;
			if (_zombieArmL != null)
			{
				_zombieArmL.localPosition = _zombieArmLBasePos;
				_zombieArmL.localRotation = _zombieArmLBaseRot;
			}
			if (_zombieArmR != null)
			{
				_zombieArmR.localPosition = _zombieArmRBasePos;
				_zombieArmR.localRotation = _zombieArmRBaseRot;
			}
		}

		/// <summary>
		/// 【2026-12-02 技能随迁】僵尸形态结束（近战真死 / 回合结束）时，把僵尸形态期间
		/// 持有的全部技能 + 未花技能点合并回人类成长线 _prog ——
		/// 新回合以人类形态复活时人类/通用技能生效，僵尸技能无消费点自然休眠。
		/// 非僵尸形态调用是空操作。
		/// </summary>
		public void SyncZombieSkillsBack()
		{
			if (!IsZombieForm || _zombieProxy == null)
			{
				return;
			}
			BioZProgression zp = _zombieProxy.Progression;
			if (zp == null || _prog == null)
			{
				return;
			}
			_prog.ImportLevelFrom(zp);   // 僵尸期间升的级也带回人类线（只升不降）
			_prog.ImportSkills(zp.ExportSkillDefs());
			// 【2026-12-02 修点数翻倍】转移僵尸侧剩余点数（取走清零），避免重复叠加
			_prog.AddSkillPoints(zp.TakeAllSkillPoints());
			Debug.Log($"[BioZ] 僵尸形态结束 —— 技能表已合并回人类成长线（人类现持有 {_prog.Skills.Count} 项，技能点 {_prog.SkillPoints}/40）");
		}

		private void Die()
		{
			_dead = true;
			CancelPull();   // 死亡取消未完成的鬼手拉拽
			_cc.enabled = false;
			_zoomStep = 0;
			ApplyZoom();
			if (IsZombieForm && _zombieProxy != null)
			{
				SyncZombieSkillsBack();   // 真死前把僵尸期间的技能带回人类成长线
				_match?.RemovePlayerProxy(_zombieProxy);
				_zombieProxy = null;
			}
			if (_match != null)
			{
				_match.OnPlayerDied(_lastAttackerName);
			}
			// 【2026-12-13 用户需求】先播死亡视角（坠地+侧倾），再切观战
			HideFirstPersonVisuals();
			StartCoroutine(DeathCamRoutine());
		}

		private void StartSpectateCamera()
		{
			if (_camera == null)
			{
				return;
			}
			_spectating = true;
			_camera.transform.SetParent(null, worldPositionStays: true);
			_camera.fieldOfView = _baseFov;
			HideFirstPersonVisuals();
		}

		/// <summary>隐藏第一人称所有视觉（武器相机/枪模/僵尸手）—— 死亡与观战共用</summary>
		private void HideFirstPersonVisuals()
		{
			if (_weaponCamera != null)
			{
				_weaponCamera.enabled = false;
			}
			if (_viewmodels != null)
			{
				for (int i = 0; i < _viewmodels.Length; i++)
				{
					if (_viewmodels[i] != null)
					{
						_viewmodels[i].SetActive(value: false);
					}
				}
			}
			if (_zombieHandsVm != null)
			{
				_zombieHandsVm.SetActive(value: false);
			}
		}

		/// <summary>
		/// 【2026-12-13 用户需求】死亡表现：先播"镜头坠地 + 侧倾"的死亡视角，
		/// 短暂停留后再切到观战，而不是死亡瞬间直接冻结。
		/// </summary>
		private System.Collections.IEnumerator DeathCamRoutine()
		{
			yield return DeathPoseRoutine(0.9f);
			yield return new WaitForSecondsRealtime(0.45f);
			StartSpectateCamera();
		}

		/// <summary>镜头坠地 + 侧倾 —— 死亡姿势（人类真死与僵尸被击倒共用）</summary>
		private System.Collections.IEnumerator DeathPoseRoutine(float duration)
		{
			if (_camera == null)
			{
				yield break;
			}
			Transform cam = _camera.transform;
			Quaternion r0 = cam.localRotation;
			Quaternion r1 = r0 * Quaternion.Euler(0f, 0f, 76f);
			float eye0 = _eyeHeightNode != null ? _eyeHeightNode.localPosition.y : _camBaseEyeLocalY;
			const float eye1 = 0.3f;
			float t = 0f;
			while (t < duration)
			{
				t += Time.unscaledDeltaTime;
				float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration));
				cam.localRotation = Quaternion.Slerp(r0, r1, k);
				if (_eyeHeightNode != null)
				{
					Vector3 p = _eyeHeightNode.localPosition;
					p.y = Mathf.Lerp(eye0, eye1, k);
					_eyeHeightNode.localPosition = p;
				}
				yield return null;
			}
		}

		/// <summary>恢复第一人称镜头（僵尸被击倒复活后调用）</summary>
		private void RestoreFirstPersonCam()
		{
			if (_camera != null)
			{
				_camera.transform.localRotation = Quaternion.identity;
			}
			if (_eyeHeightNode != null)
			{
				Vector3 p = _eyeHeightNode.localPosition;
				p.y = _camBaseEyeLocalY;
				_eyeHeightNode.localPosition = p;
			}
		}

		private void UpdateSpectateCamera()
		{
			if (_camera == null || _match == null)
			{
				return;
			}
			Transform transform = _match.PickSpectateTarget();
			if (!(transform == null))
			{
				Vector3 vector = transform.position + Vector3.up * 1.45f;
				Vector3 forward = transform.forward;
				forward.y = 0f;
				if (forward.sqrMagnitude < 0.01f)
				{
					forward = Vector3.forward;
				}
				Vector3 vector2 = vector - forward * 3.4f + Vector3.up * 0.9f;
				Vector3 vector3 = vector2 - vector;
				float magnitude = vector3.magnitude;
				if (magnitude > 0.1f && Physics.Raycast(vector, vector3.normalized, out var hitInfo, magnitude, -5, QueryTriggerInteraction.Ignore))
				{
					vector2 = vector + vector3.normalized * Mathf.Max(0.7f, hitInfo.distance - 0.25f);
				}
				float t = 1f - Mathf.Exp(-8f * Time.deltaTime);
				_camera.transform.position = Vector3.Lerp(_camera.transform.position, vector2, t);
				Quaternion b = Quaternion.LookRotation(vector + forward * 2f - _camera.transform.position);
				_camera.transform.rotation = Quaternion.Slerp(_camera.transform.rotation, b, t);
			}
		}

		/// <summary>玩家僵尸兽颅的落点 —— 相机前方射线（最多 20m），打空则取 8m 前</summary>
		private Vector3 GetZombieSkullAimPoint()
		{
			if (_camera == null) return transform.position + transform.forward * 5f + Vector3.up * 0.5f;
			int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			if (Physics.Raycast(_camera.transform.position, _camera.transform.forward,
					out RaycastHit hit, 20f, mask, QueryTriggerInteraction.Ignore)
				&& !hit.collider.transform.IsChildOf(transform))
			{
				return hit.point + Vector3.up * 0.2f;
			}
			return _camera.transform.position + _camera.transform.forward * 8f;
		}

		private void HandleZombieClaw(FpsInput input)
		{
			bool heavy = input.AdsPressed;
			if ((heavy || input.FirePressed || input.FireHeld) && !(Time.time < _clawReadyUntil))
			{
				MercAIController mercAIController = ((_match != null) ? _match.GetNearestAliveMerc(base.transform.position, respectSmoke: false) : null);
				// 【2026-12-16 新规则】玩家僵尸爪击命中即感染，不再区分贴身/擦伤；猎犬不在此路径
				float baseReach = _match is BiochemicalZMatch ? ZombieClawRange + 0.05f : ZombieClawRange;
				float reach = ActiveProgression?.ScratchReach(baseReach) ?? baseReach;
				bool flag = mercAIController != null && !mercAIController.IsDead
					&& Vector3.Distance(transform.position, mercAIController.transform.position) <= reach
					&& !BotPerception.WorldLineBlocked(transform.position + Vector3.up, mercAIController.transform.position + Vector3.up);
				_clawReadyUntil = Time.time + (flag ? 0.9f : 0.5f);
				PlayMeleeSwing(heavy);
				FpsSfx.PlayClawWhoosh();   // 【2026-12-06】空挥也有破空反馈
				if (flag)
				{
					ZombieFx.Blood(mercAIController.transform.position + Vector3.up * 1.2f, (base.transform.position - mercAIController.transform.position).normalized, 10);
					float hpBeforeHit = mercAIController.Hp;
					mercAIController.TakeDamage(9999f, mercAIController.transform.position, _zombieProxy);
					if (mercAIController.Hp < hpBeforeHit && _match is BiochemicalZMatch bioZ)
						bioZ.MarkHuntingHit(this, mercAIController);
				}
			}
		}

		private void SetupWeaponCamera()
		{
			if (_camera == null)
			{
				return;
			}
			int num = LayerMask.NameToLayer("ViewModel");
			if (num < 0)
			{
				Debug.LogWarning("[FpsPlayer] ViewModel 层未配置 —— 保持单相机渲染（枪贴墙仍可能穿插）");
				return;
			}
			Transform transform = _camera.transform.Find("WeaponCamera");
			GameObject gameObject = ((transform != null) ? transform.gameObject : new GameObject("WeaponCamera"));
			if (transform == null)
			{
				gameObject.transform.SetParent(_camera.transform, worldPositionStays: false);
			}
			gameObject.transform.localPosition = Vector3.zero;
			gameObject.transform.localRotation = Quaternion.identity;
			gameObject.transform.localScale = Vector3.one;
			Camera camera = gameObject.GetComponent<Camera>();
			if (camera == null)
			{
				camera = gameObject.AddComponent<Camera>();
			}
			camera.CopyFrom(_camera);
			camera.cullingMask = 1 << num;
			camera.clearFlags = CameraClearFlags.Depth;
			camera.depth = _camera.depth + 10f;
			camera.nearClipPlane = 0.02f;
			camera.fieldOfView = 55f;
			camera.targetTexture = null;
			camera.enabled = true;
			_weaponCamera = camera;
			_camera.cullingMask &= ~(1 << num);
		}

		private static void ResolveWeaponAsset(WeaponKind kind, out string prefabPath, out string controllerPath, out string avatarPath, out string gunMeshName)
		{
			prefabPath = (controllerPath = (avatarPath = (gunMeshName = null)));
			switch (kind)
			{
			case WeaponKind.Rifle:
				prefabPath = "Dawn/Weapons/AssaultRifle/Assault_Rifle/Assault Rifle";
				controllerPath = "Dawn/Weapons/AssaultRifle/Animations/AssaultRifle-GEN";
				gunMeshName = "Weapon Body";
				break;
			case WeaponKind.Pistol:
				prefabPath = "Dawn/Weapons/Pistol/Semi-Automatic_Pistol/Semi-Automatic Pistol";
				controllerPath = "Dawn/Weapons/Pistol/Animations/Pistol-GEN";
				gunMeshName = "Pistol Body";
				break;
			case WeaponKind.Smg:
				prefabPath = "Dawn/Weapons/SubmachineGun/Submachine_Gun_Mobile/Submachine Gun Mobile";
				controllerPath = "Dawn/Weapons/SubmachineGun/Animations/SubmachineGun-GEN";
				gunMeshName = "Weapon Body";
				break;
			case WeaponKind.Shotgun:
				prefabPath = "Dawn/Weapons/CombatShotgun/Combat_Shotgun/Combat Shotgun";
				controllerPath = "Dawn/Weapons/CombatShotgun/Animations/CombatShotgun-GEN";
				gunMeshName = "Shotgun Body";
				break;
			case WeaponKind.Sniper:
				prefabPath = "Dawn/Weapons/SniperRifle/Sniper_Rifle_Mobile/Sniper Rifle Mobile";
				controllerPath = "Dawn/Weapons/SniperRifle/Animations/SniperRifle-GEN";
				gunMeshName = "Rifle Body";
				break;
			case WeaponKind.Lmg:
				prefabPath = "Dawn/Weapons/MachineGun/General-Purpose_Machine_Gun/General-Purpose Machine Gun";
				controllerPath = "Dawn/Weapons/MachineGun/Animations/MachineGun-GEN";
				gunMeshName = "Weapon Body";
				break;
			case WeaponKind.Melee:
				prefabPath = "Dawn/Weapons/Knife/Knife";
				controllerPath = PickControllerPath("Dawn/Weapons/Knife/Animations/Knife-GEN", "Dawn/Weapons/Knife/Animations/Knife");
				avatarPath = "Dawn/Weapons/Knife/Knife";
				break;
			}
		}

		private void BuildViewmodel(int index, WeaponBase weapon)
		{
			if (weapon.Kind == WeaponKind.Melee)
			{
				GameObject gameObject = BuildHandsRigViewmodel(WeaponKind.Melee, ThrowableKind.Frag);
				if (gameObject != null)
				{
					_viewmodels[index] = gameObject;
					_viewAnimators[index] = gameObject.GetComponent<Animator>();
					_gunRenderers[index] = null;
					CacheArmsRoot(index, gameObject);
					return;
				}
				Debug.LogWarning("[FpsPlayer] 近战双手骨架构建失败 —— 回退 CF 匕首素材");
			}
			if (weapon.Kind == WeaponKind.Throwable)
			{
				_viewmodels[index] = BuildThrowableViewmodel(weapon.ThrowKind);
				_viewAnimators[index] = ((_viewmodels[index] != null) ? _viewmodels[index].GetComponent<Animator>() : null);
				_gunRenderers[index] = null;
				CacheArmsRoot(index, _viewmodels[index]);
				_builtThrowableKind = weapon.ThrowKind;
				_builtThrowableKindKnown = true;
				return;
			}
			ResolveWeaponAsset(weapon.Kind, out var prefabPath, out var controllerPath, out var avatarPath, out var gunMeshName);
			GameObject gameObject2 = ((prefabPath != null) ? Resources.Load<GameObject>(prefabPath) : null);
			GameObject gameObject3;
			if (gameObject2 != null)
			{
				gameObject3 = UnityEngine.Object.Instantiate(gameObject2, _viewmodelAnchor);
				gameObject3.transform.localPosition = Vector3.zero;
				gameObject3.SetActive(value: false);
				if (weapon.Kind == WeaponKind.Melee)
				{
					Vector3 localScale = gameObject3.transform.localScale;
					gameObject3.transform.localScale = new Vector3(0f - Mathf.Abs(localScale.x), localScale.y, localScale.z);
				}
				StripViewmodelExtras(gameObject3);
			}
			else if (prefabPath != null)
			{
				Debug.LogError("[FpsPlayer] 武器 viewmodel 加载失败: Resources/" + prefabPath + " —— 用白模兜底（检查素材拷贝路径）");
				gameObject3 = BuildWeaponSilhouette(weapon.Kind);
			}
			else
			{
				gameObject3 = BuildWeaponSilhouette(weapon.Kind);
			}
			_viewmodels[index] = gameObject3;
			Collider[] componentsInChildren = gameObject3.GetComponentsInChildren<Collider>();
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].enabled = false;
			}
			int num = LayerMask.NameToLayer("ViewModel");
			if (num < 0)
			{
				num = LayerMask.NameToLayer("MinimapHidden");
			}
			if (num >= 0)
			{
				Transform[] componentsInChildren2 = gameObject3.GetComponentsInChildren<Transform>(includeInactive: true);
				for (int i = 0; i < componentsInChildren2.Length; i++)
				{
					componentsInChildren2[i].gameObject.layer = num;
				}
			}
			Renderer renderer = LocateGunRenderer(gameObject3, gunMeshName);
			_gunRenderers[index] = renderer;
			if (weapon.Kind == WeaponKind.Melee && index != 0)
			{
				InheritArmMaterials(gameObject3, renderer);
			}
			FitViewmodel(index, gameObject3, weapon.Kind, renderer);
			if (!(gameObject2 != null) || string.IsNullOrEmpty(controllerPath))
			{
				return;
			}
			try
			{
				Animator animator = gameObject3.GetComponent<Animator>();
				if (animator == null)
				{
					animator = gameObject3.AddComponent<Animator>();
				}
				RuntimeAnimatorController runtimeAnimatorController = null;
				try
				{
					runtimeAnimatorController = Resources.Load<RuntimeAnimatorController>(controllerPath);
				}
				catch (Exception ex)
				{
					Debug.LogError("[FpsPlayer] controller 资产解析失败（" + controllerPath + " 为损坏的旧版 YAML）：游戏继续但手臂无动画。用 Editor 菜单 FPS/生成枪械动画状态机 重建。\n" + ex.Message);
				}
				if (runtimeAnimatorController != null)
				{
					animator.runtimeAnimatorController = runtimeAnimatorController;
					animator.SetLayerWeight(0, 1f);
				}
				else
				{
					Debug.LogError("[FpsPlayer] viewmodel 状态机加载失败: Resources/" + controllerPath + " —— 动画不可用。若首次使用，请运行 Editor 菜单 FPS/生成枪械动画状态机");
				}
				if (animator.avatar == null && !string.IsNullOrEmpty(avatarPath))
				{
					Avatar avatar = Resources.Load<Avatar>(avatarPath);
					if (avatar != null)
					{
						animator.avatar = avatar;
					}
					else
					{
						Debug.LogWarning("[FpsPlayer] viewmodel Avatar 加载失败: Resources/" + avatarPath + " —— Animator 将尝试自动匹配 Generic rig");
					}
				}
				animator.applyRootMotion = false;
				animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
				animator.enabled = true;
				_viewAnimators[index] = animator;
			}
			catch (Exception ex2)
			{
				Debug.LogError($"[FpsPlayer] viewmodel[{index}] 动画装饰异常（模型本体正常，仅无动画）: {ex2.Message}");
			}
			CacheArmsRoot(index, gameObject3);
		}

		private void InheritArmMaterials(GameObject meleeVm, Renderer gunRenderer)
		{
			GameObject gameObject = ((_viewmodels != null && _viewmodels.Length != 0) ? _viewmodels[0] : null);
			if (gameObject == null || gameObject == meleeVm)
			{
				return;
			}
			Dictionary<string, Material> dictionary = new Dictionary<string, Material>(8);
			Material material = null;
			Renderer[] componentsInChildren = gameObject.GetComponentsInChildren<Renderer>(includeInactive: true);
			foreach (Renderer renderer in componentsInChildren)
			{
				Material sharedMaterial = renderer.sharedMaterial;
				if (!(sharedMaterial == null) && (renderer.name.StartsWith("FVIEW") || renderer.name.StartsWith("FvARM") || sharedMaterial.name.StartsWith("FVIEW")))
				{
					if (!dictionary.ContainsKey(renderer.name))
					{
						dictionary[renderer.name] = sharedMaterial;
					}
					if (material == null && sharedMaterial.name.StartsWith("FVIEW_ARM"))
					{
						material = sharedMaterial;
					}
				}
			}
			if (dictionary.Count == 0 && material == null)
			{
				return;
			}
			componentsInChildren = meleeVm.GetComponentsInChildren<Renderer>(includeInactive: true);
			foreach (Renderer renderer2 in componentsInChildren)
			{
				if ((!(gunRenderer != null) || (!(renderer2 == gunRenderer) && !renderer2.transform.IsChildOf(gunRenderer.transform))) && (dictionary.TryGetValue(renderer2.name, out var value) || (value = material) != null))
				{
					renderer2.sharedMaterial = value;
				}
			}
		}

		private GameObject BuildWeaponSilhouette(WeaponKind kind)
		{
			GameObject gameObject = new GameObject("ViewModel_Whitebox_" + kind);
			gameObject.transform.SetParent(_viewmodelAnchor, worldPositionStays: false);
			gameObject.transform.localPosition = Vector3.zero;
			bool flag = GraphicsSettings.currentRenderPipeline != null;
			Color color = kind switch
			{
				WeaponKind.Smg => new Color(0.24f, 0.25f, 0.28f), 
				WeaponKind.Shotgun => new Color(0.3f, 0.22f, 0.14f), 
				WeaponKind.Sniper => new Color(0.2f, 0.26f, 0.2f), 
				WeaponKind.Lmg => new Color(0.2f, 0.2f, 0.23f), 
				_ => new Color(0.25f, 0.25f, 0.28f), 
			};
			Material mat = new Material(Shader.Find(flag ? "Universal Render Pipeline/Lit" : "Standard"))
			{
				color = color
			};
			switch (kind)
			{
			case WeaponKind.Smg:
				AddBox(gameObject, mat, "Body", new Vector3(0f, 0f, 0.24f), new Vector3(0.05f, 0.1f, 0.26f));
				AddBox(gameObject, mat, "Mag", new Vector3(0f, -0.13f, 0.2f), new Vector3(0.04f, 0.13f, 0.06f));
				AddBox(gameObject, mat, "Stock", new Vector3(0f, -0.01f, 0.02f), new Vector3(0.04f, 0.07f, 0.16f));
				AddBox(gameObject, mat, "Barrel", new Vector3(0f, 0.02f, 0.42f), new Vector3(0.03f, 0.03f, 0.12f));
				break;
			case WeaponKind.Shotgun:
				AddBox(gameObject, mat, "Body", new Vector3(0f, 0f, 0.2f), new Vector3(0.055f, 0.1f, 0.34f));
				AddBox(gameObject, mat, "Barrel", new Vector3(0f, 0.035f, 0.46f), new Vector3(0.045f, 0.045f, 0.3f));
				AddBox(gameObject, mat, "Pump", new Vector3(0f, -0.02f, 0.36f), new Vector3(0.055f, 0.055f, 0.12f));
				AddBox(gameObject, mat, "Stock", new Vector3(0f, -0.03f, -0.04f), new Vector3(0.05f, 0.1f, 0.18f));
				break;
			case WeaponKind.Sniper:
				AddBox(gameObject, mat, "Body", new Vector3(0f, 0f, 0.2f), new Vector3(0.05f, 0.09f, 0.4f));
				AddBox(gameObject, mat, "Barrel", new Vector3(0f, 0f, 0.56f), new Vector3(0.035f, 0.035f, 0.36f));
				AddBox(gameObject, mat, "Scope", new Vector3(0f, 0.1f, 0.22f), new Vector3(0.04f, 0.04f, 0.18f));
				AddBox(gameObject, mat, "Mag", new Vector3(0f, -0.1f, 0.12f), new Vector3(0.04f, 0.1f, 0.07f));
				AddBox(gameObject, mat, "Stock", new Vector3(0f, -0.02f, -0.06f), new Vector3(0.05f, 0.1f, 0.16f));
				break;
			case WeaponKind.Lmg:
				AddBox(gameObject, mat, "Body", new Vector3(0f, 0f, 0.2f), new Vector3(0.07f, 0.12f, 0.42f));
				AddBox(gameObject, mat, "Barrel", new Vector3(0f, 0.02f, 0.56f), new Vector3(0.045f, 0.045f, 0.32f));
				AddBox(gameObject, mat, "AmmoBox", new Vector3(0.07f, -0.1f, 0.16f), new Vector3(0.12f, 0.14f, 0.14f));
				AddBox(gameObject, mat, "Stock", new Vector3(0f, -0.03f, -0.08f), new Vector3(0.06f, 0.11f, 0.2f));
				AddBox(gameObject, mat, "Bipod", new Vector3(0f, -0.08f, 0.5f), new Vector3(0.1f, 0.05f, 0.06f));
				break;
			default:
				AddBox(gameObject, mat, "Body", new Vector3(0f, 0f, 0.25f), new Vector3(0.05f, 0.09f, 0.5f));
				break;
			}
			return gameObject;
		}

		private static void AddBox(GameObject parent, Material mat, string name, Vector3 localPos, Vector3 scale)
		{
			GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
			obj.name = name;
			obj.transform.SetParent(parent.transform, worldPositionStays: false);
			obj.transform.localPosition = localPos;
			obj.transform.localScale = scale;
			MeshRenderer component = obj.GetComponent<MeshRenderer>();
			if (component != null)
			{
				component.material = mat;
			}
		}

		private void FitViewmodel(int index, GameObject vm, WeaponKind kind, Renderer gunRenderer)
		{
			if (kind == WeaponKind.Melee)
			{
				FitMeleeViewmodel(vm);
			}
			else if (vm.transform.Find("BSP_rig") != null)
			{
				float num = kind switch
				{
					WeaponKind.Pistol => 0.26f, 
					WeaponKind.Smg => 0.68f, 
					WeaponKind.Shotgun => 0.85f, 
					WeaponKind.Sniper => 1.05f, 
					WeaponKind.Lmg => 1f, 
					_ => 0.85f, 
				};
				// 【2026-12-09 修"M60 第一回合偏大、第二回合正常"】
				// 旧版用 gunRenderer.bounds.size.z（世界 Z 轴）算比例：viewmodel 当时是 inactive、
				// Animator 尚未赋值，M60 的枪体长轴不一定落在世界 Z，首轮拿到未初始化包围盒 →
				// 1/z 算成接近 1 倍（巨大）。改为与激活状态无关的局部包围盒"最长轴"测量，
				// 并加异常兜底（<0.2m 或 >4m 视为 AABB 未初始化，退回统一 0.25 档）。
				float value;
				if (gunRenderer == null)
				{
					value = 0.25f;
				}
				else
				{
					Vector3 sz = gunRenderer.localBounds.size;
					float len = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
					value = (len >= 0.2f && len <= 4f) ? num / len : 0.25f;
					Debug.Log($"[FpsPlayer] viewmodel 比例: {kind} 枪体长度={len:0.000}m 目标={num:0.00}m " +
					          $"→ scale={Mathf.Clamp(value, 0.05f, 1f):0.000} ({vm.name})");
				}
				value = Mathf.Clamp(value, 0.05f, 1f);
				vm.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
				vm.transform.localScale = Vector3.one * value;
				vm.transform.localPosition = Vector3.zero;
			}
			else
			{
				NormalizeViewmodel(index, vm);
			}
		}

		private void FitMeleeViewmodel(GameObject vm)
		{
			Bounds anchorSpaceBoundsAll = GetAnchorSpaceBoundsAll(vm, _viewmodelAnchor);
			if (anchorSpaceBoundsAll.size.magnitude < 0.0001f)
			{
				Debug.LogWarning("[FpsPlayer] 近战 viewmodel 包围盒不可用（装配期未激活渲染器？）—— 保持原始摆位");
				return;
			}
			float num = Mathf.Max(anchorSpaceBoundsAll.size.x, Mathf.Max(anchorSpaceBoundsAll.size.y, anchorSpaceBoundsAll.size.z));
			if (num > 2.2f || num < 0.35f)
			{
				float num2 = 1f / Mathf.Max(0.01f, num);
				vm.transform.localScale *= num2;
				anchorSpaceBoundsAll = GetAnchorSpaceBoundsAll(vm, _viewmodelAnchor);
				num = Mathf.Max(anchorSpaceBoundsAll.size.x, Mathf.Max(anchorSpaceBoundsAll.size.y, anchorSpaceBoundsAll.size.z));
			}
			Vector3 vector = new Vector3(0.06f, -0.26f, 0.36f);
			vm.transform.localPosition += vector - anchorSpaceBoundsAll.center;
			Debug.Log($"[FpsPlayer] 近战 viewmodel 摆位: 原中心=({anchorSpaceBoundsAll.center.x:0.00},{anchorSpaceBoundsAll.center.y:0.00},{anchorSpaceBoundsAll.center.z:0.00}) " + $"尺寸=({anchorSpaceBoundsAll.size.x:0.00},{anchorSpaceBoundsAll.size.y:0.00},{anchorSpaceBoundsAll.size.z:0.00}) → 目标中心={vector}");
		}

		private static Bounds GetAnchorSpaceBoundsAll(GameObject vm, Transform anchor)
		{
			Renderer[] componentsInChildren = vm.GetComponentsInChildren<Renderer>(includeInactive: true);
			bool flag = true;
			Bounds result = default(Bounds);
			Renderer[] array = componentsInChildren;
			foreach (Renderer renderer in array)
			{
				if (renderer == null)
				{
					continue;
				}
				Bounds localBounds = renderer.localBounds;
				if (localBounds.size.sqrMagnitude < 1E-08f)
				{
					continue;
				}
				Matrix4x4 matrix4x = anchor.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
				Vector3 min = localBounds.min;
				Vector3 max = localBounds.max;
				for (int j = 0; j < 8; j++)
				{
					Vector3 point = new Vector3(((j & 1) == 0) ? min.x : max.x, ((j & 2) == 0) ? min.y : max.y, ((j & 4) == 0) ? min.z : max.z);
					Vector3 vector = matrix4x.MultiplyPoint(point);
					if (flag)
					{
						result = new Bounds(vector, Vector3.zero);
						flag = false;
					}
					else
					{
						result.Encapsulate(vector);
					}
				}
			}
			return result;
		}

		private void NormalizeViewmodel(int index, GameObject vm)
		{
			EnsureViewmodelBaseline();
			if (!_vmBaselineSet)
			{
				return;
			}
			float magnitude = GetAnchorSpaceBounds(vm, _viewmodelAnchor).size.magnitude;
			if (!(magnitude < 0.0001f))
			{
				float num = _vmBaselineBounds.size.magnitude / magnitude;
				if (num > 0.01f)
				{
					vm.transform.localScale *= num;
				}
				Bounds anchorSpaceBounds = GetAnchorSpaceBounds(vm, _viewmodelAnchor);
				vm.transform.localPosition += _vmBaselineBounds.center - anchorSpaceBounds.center;
			}
		}

		private void EnsureViewmodelBaseline()
		{
			if (!_vmBaselineSet)
			{
				GameObject gameObject = Resources.Load<GameObject>("Dawn/Weapons/AK47/Prefab/AK47");
				if (gameObject != null)
				{
					GameObject gameObject2 = UnityEngine.Object.Instantiate(gameObject, _viewmodelAnchor);
					gameObject2.transform.localPosition = Vector3.zero;
					_vmBaselineBounds = GetAnchorSpaceBounds(gameObject2, _viewmodelAnchor);
					UnityEngine.Object.Destroy(gameObject2);
					_vmBaselineSet = true;
				}
				else
				{
					_vmBaselineBounds = new Bounds(new Vector3(0f, -0.3f, -0.21f), new Vector3(0.86f, 0.64f, 0.94f));
					_vmBaselineSet = true;
				}
			}
		}

		private static Bounds GetAnchorSpaceBounds(GameObject vm, Transform anchor)
		{
			Renderer[] componentsInChildren = vm.GetComponentsInChildren<Renderer>();
			bool flag = true;
			Bounds result = default(Bounds);
			Renderer[] array = componentsInChildren;
			foreach (Renderer renderer in array)
			{
				Bounds localBounds = renderer.localBounds;
				Matrix4x4 matrix4x = anchor.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
				Vector3 min = localBounds.min;
				Vector3 max = localBounds.max;
				for (int j = 0; j < 8; j++)
				{
					Vector3 point = new Vector3(((j & 1) == 0) ? min.x : max.x, ((j & 2) == 0) ? min.y : max.y, ((j & 4) == 0) ? min.z : max.z);
					Vector3 vector = matrix4x.MultiplyPoint(point);
					if (flag)
					{
						result = new Bounds(vector, Vector3.zero);
						flag = false;
					}
					else
					{
						result.Encapsulate(vector);
					}
				}
			}
			return result;
		}

		private static void StripViewmodelExtras(GameObject vm)
		{
			Camera[] componentsInChildren = vm.GetComponentsInChildren<Camera>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				UnityEngine.Object.Destroy(componentsInChildren[i].gameObject);
			}
			Light[] componentsInChildren2 = vm.GetComponentsInChildren<Light>(includeInactive: true);
			for (int i = 0; i < componentsInChildren2.Length; i++)
			{
				UnityEngine.Object.Destroy(componentsInChildren2[i].gameObject);
			}
			Rigidbody[] componentsInChildren3 = vm.GetComponentsInChildren<Rigidbody>(includeInactive: true);
			for (int i = 0; i < componentsInChildren3.Length; i++)
			{
				UnityEngine.Object.Destroy(componentsInChildren3[i]);
			}
			string[] array = new string[4] { "Knife", "Grenade Body", "Safety Pin", "BSP_rig_Grenade_Body" };
			Transform[] componentsInChildren4 = vm.GetComponentsInChildren<Transform>(includeInactive: true);
			foreach (Transform transform in componentsInChildren4)
			{
				if (Array.IndexOf(array, transform.name) >= 0)
				{
					transform.gameObject.SetActive(value: false);
				}
			}
		}

		private void PlayMeleeAnimation(bool heavy)
		{
			Animator viewAnimator = GetViewAnimator(2);
			if (viewAnimator == null)
			{
				return;
			}
			int num = Animator.StringToHash("Fire");
			if (viewAnimator.HasState(0, num))
			{
				viewAnimator.speed = (heavy ? 0.72f : 1.15f);
				viewAnimator.Play(num, 0, 0f);
				if (_animSpeedReset != null)
				{
					StopCoroutine(_animSpeedReset);
				}
				_animSpeedReset = StartCoroutine(RestoreAnimSpeed(viewAnimator, heavy ? 0.95f : 0.62f));
			}
		}

		private void PlayMeleeSwing(bool heavy = false)
		{
			// 【2026-12-06 僵尸攻击动画】僵尸形态下玩具武器 viewmodel 已全部隐藏，
			// 挥击必须作用在可见的僵尸双手上，否则玩家只能看到静止的双手。
			// 【2026-12-13】僵尸改用独立爪击协程（前探弧线 + 双手抓挠），不再复用刀剑挥击。
			if (IsZombieForm)
			{
				if (!_zombieRigBaseValid || _zombieHandsVm == null) return;
				if (_meleeSwingCo != null)
				{
					StopCoroutine(_meleeSwingCo);
					_meleeSwingCo = null;
				}
				ResetZombieRigPose();
				_meleeSwingCo = StartCoroutine(ZombieClawRoutine(heavy));
				return;
			}

			Transform target = null;
			if (_viewmodels != null && _weaponIndex < _viewmodels.Length && _viewmodels[_weaponIndex] != null)
			{
				target = _viewmodels[_weaponIndex].transform;
			}
			if (target == null)
			{
				return;
			}

			if (_meleeSwingCo != null)
			{
				StopCoroutine(_meleeSwingCo);
			}
			_meleeSwingCo = StartCoroutine(MeleeSwingRoutine(target, heavy));
		}

		/// <summary>轻击仅驱动轮到的手；重击用同一时间轴同步伸出双手。</summary>
		private IEnumerator ZombieClawRoutine(bool heavy)
		{
			bool left = heavy || _nextZombieLightIsLeft;
			bool right = heavy || !_nextZombieLightIsLeft;
			// 重击不消耗轻击的左右轮换顺序。
			if (!heavy) _nextZombieLightIsLeft = !_nextZombieLightIsLeft;

			float wind = heavy ? 0.11f : 0.05f;
			float reach = heavy ? 0.25f : 0.16f;
			float duration = heavy ? 0.48f : 0.42f;
			for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
			{
				// 蓄势后撤、快速向前抓挠、再收回；总时长小于空挥冷却。
				float stroke = elapsed < wind
					? Mathf.SmoothStep(0f, -0.25f, elapsed / wind)
					: elapsed < reach
						? Mathf.SmoothStep(-0.25f, 1f, (elapsed - wind) / (reach - wind))
						: Mathf.SmoothStep(1f, 0f, (elapsed - reach) / (duration - reach));
				if (left) ApplyZombieClawPose(_zombieArmL, _zombieArmLBasePos, _zombieArmLBaseRot, -1f, stroke, heavy);
				if (right) ApplyZombieClawPose(_zombieArmR, _zombieArmRBasePos, _zombieArmRBaseRot, 1f, stroke, heavy);
				yield return null;
			}

			ResetZombieRigPose();
			_meleeSwingCo = null;
		}

		private void ApplyZombieClawPose(Transform arm, Vector3 basePos, Quaternion baseRot, float side, float stroke, bool heavy)
		{
			if (arm == null) return;
			Transform view = _camera.transform;
			Transform parent = arm.parent;
			// 将镜头空间的挥击位移转换到上臂父节点空间，前臂和手掌随上臂一起移动。
			Vector3 offset = new Vector3(-side * 0.10f, 0.08f, heavy ? 0.36f : 0.26f) * stroke;
			arm.localPosition = basePos + parent.InverseTransformVector(view.TransformVector(offset));
			Quaternion viewInParent = Quaternion.Inverse(parent.rotation) * view.rotation;
			Quaternion rake = Quaternion.Euler(30f * stroke, -side * 14f * stroke, side * 22f * stroke);
			arm.localRotation = viewInParent * rake * Quaternion.Inverse(viewInParent) * baseRot;
		}

		private IEnumerator MeleeSwingRoutine(Transform t, bool heavy)
		{
			Vector3 basePos = t.localPosition;
			Quaternion baseRot = t.localRotation;
			_meleeSwingSide = -_meleeSwingSide;
			float num = _meleeSwingSide;
			// 【2026-12-13】僵尸形态已改走 ZombieClawRoutine —— 这里只服务刀/近战手 viewmodel
			float num2 = _meleeHandsRig ? 0.55f : 1f;

			if (heavy)
			{
				// ---- 蓄力段：刀收到耳侧后方蓄势（ease-out），末端 0.15s 微颤表现"蓄满"----
				// 【2026-12-05】纵向幅度 0.11→0.05 —— 保留蓄势感，避免整把刀/手上下猛窜
				Vector3 windVec = new Vector3(num * -0.13f, 0.05f, -0.22f);
				Vector3 windPos = basePos + windVec * num2;
				Quaternion windRot = baseRot * Quaternion.Euler(40f, num * -50f, num * 30f);
				float windDur = HeavyMeleeWindup;
				float tt = 0f;
				while (tt < windDur)
				{
					tt += Time.deltaTime;
					float k = Mathf.Clamp01(tt / windDur);
					k = 1f - (1f - k) * (1f - k);
					float tremble = (tt > windDur - 0.15f) ? Mathf.Sin(tt * 62f) * 0.007f * num2 : 0f;
					t.localPosition = Vector3.Lerp(basePos, windPos, k) + Vector3.right * tremble;
					t.localRotation = Quaternion.Slerp(baseRot, windRot, k);
					yield return null;
				}
				t.localPosition = windPos;
				t.localRotation = windRot;
				yield return null;   // 蓄满定帧 —— "引而待发"

				// ---- 挥砍段：从蓄力位猛然砍出（伤害结算与此对齐）----
				// 【2026-12-05】纵向 -0.1→-0.04，保持前砍力度但减少上下跳
				Vector3 heavyOutVec = new Vector3(num * 0.16f, -0.04f, 0.34f);
				Vector3 outPos = basePos + heavyOutVec * num2;
				Quaternion outRot = baseRot * Quaternion.Euler(-30f, num * 55f, num * -48f);
				float strikeDur = 0.12f;
				tt = 0f;
				while (tt < strikeDur)
				{
					tt += Time.deltaTime;
					float k = Mathf.Clamp01(tt / strikeDur);
					k *= k;
					t.localPosition = Vector3.Lerp(windPos, outPos, k);
					t.localRotation = Quaternion.Slerp(windRot, outRot, k);
					yield return null;
				}

				// ---- 收刀段：长回位（重击后摇的一部分）----
				float heavyBack = 0.32f;
				tt = 0f;
				while (tt < heavyBack)
				{
					tt += Time.deltaTime;
					float k = Mathf.Clamp01(tt / heavyBack);
					k = 1f - (1f - k) * (1f - k);
					t.localPosition = Vector3.Lerp(outPos, basePos, k);
					t.localRotation = Quaternion.Slerp(outRot, baseRot, k);
					yield return null;
				}
			}
			else
			{
				// ---- 轻击：即刻快挥、快速回位（与重击的蓄力节奏形成对照）----
				// 【2026-12-05】纵向 -0.06→-0.02，轻击不再上下大幅摆动
				Vector3 outVec = new Vector3(num * 0.1f, -0.02f, 0.22f);
				Vector3 outPos = basePos + outVec * num2;
				Quaternion outRot = baseRot * Quaternion.Euler(-18f, num * 35f, num * -30f);
				float outDur = 0.09f;
				float backDur = 0.2f;
				float tt = 0f;
				while (tt < outDur)
				{
					tt += Time.deltaTime;
					float num3 = Mathf.Clamp01(tt / outDur);
					num3 *= num3;
					t.localPosition = Vector3.Lerp(basePos, outPos, num3);
					t.localRotation = Quaternion.Slerp(baseRot, outRot, num3);
					yield return null;
				}
				tt = 0f;
				while (tt < backDur)
				{
					tt += Time.deltaTime;
					float num4 = Mathf.Clamp01(tt / backDur);
					num4 = 1f - (1f - num4) * (1f - num4);
					t.localPosition = Vector3.Lerp(outPos, basePos, num4);
					t.localRotation = Quaternion.Slerp(outRot, baseRot, num4);
					yield return null;
				}
			}
			t.localPosition = basePos;
			t.localRotation = baseRot;
			_meleeSwingCo = null;
		}

		private static Renderer LocateGunRenderer(GameObject vm, string gunMeshName)
		{
			if (!string.IsNullOrEmpty(gunMeshName))
			{
				Transform transform = FindDeep(vm.transform, gunMeshName);
				// 【2026-12-09】viewmodel 装配期是 inactive 的 —— GetComponentInChildren 默认跳过
				// inactive 对象，会误判"找不到枪体"退回 0.25 固定比例。这里先取同节点组件，
				// 再退回 includeInactive 的深度搜索。
				Renderer renderer = ((transform != null) ? transform.GetComponent<Renderer>() : null);
				if (renderer == null && transform != null)
					renderer = transform.GetComponentInChildren<Renderer>(true);
				if (renderer != null)
				{
					return renderer;
				}
			}
			Renderer renderer2 = null;
			float num = float.MinValue;
			Vector3 vector = ((Camera.main != null) ? Camera.main.transform.forward : Vector3.forward);
			Renderer[] componentsInChildren = vm.GetComponentsInChildren<Renderer>(true);
			foreach (Renderer renderer3 in componentsInChildren)
			{
				Bounds bounds = renderer3.bounds;
				float num2 = bounds.center.x * vector.x + bounds.center.y * vector.y + bounds.center.z * vector.z;
				if (num2 > num)
				{
					num = num2;
					renderer2 = renderer3;
				}
			}
			Debug.Log("[FpsPlayer] viewmodel 无名为 " + gunMeshName + " 的枪体节点，枪口用最靠前渲染器兜底: " + ((renderer2 != null) ? renderer2.name : "无"));
			return renderer2;
		}

		private Vector3 GetMuzzleTip(Transform camTrans)
		{
			Renderer renderer = ((_gunRenderers != null && _weaponIndex < _gunRenderers.Length) ? _gunRenderers[_weaponIndex] : null);
			if (renderer != null)
			{
				Vector3 forward = camTrans.forward;
				Bounds bounds = renderer.bounds;
				float num = bounds.extents.x * Mathf.Abs(forward.x) + bounds.extents.y * Mathf.Abs(forward.y) + bounds.extents.z * Mathf.Abs(forward.z);
				return bounds.center + forward * num;
			}
			return camTrans.position + camTrans.forward * 0.6f + camTrans.right * 0.18f - camTrans.up * 0.08f;
		}

		private static Transform FindDeep(Transform parent, string name)
		{
			for (int i = 0; i < parent.childCount; i++)
			{
				Transform child = parent.GetChild(i);
				if (child.name == name)
				{
					return child;
				}
				Transform transform = FindDeep(child, name);
				if (transform != null)
				{
					return transform;
				}
			}
			return null;
		}

		private void ApplyWeaponVisual()
		{
			if (_viewmodels == null)
			{
				return;
			}
			for (int i = 0; i < _viewmodels.Length; i++)
			{
				if (_viewmodels[i] == null)
				{
					continue;
				}
				bool flag = i == _weaponIndex;
				_viewmodels[i].SetActive(flag);
				if (flag && _viewAnimators != null && _viewAnimators[i] != null)
				{
					Animator animator = _viewAnimators[i];
					animator.SetLayerWeight(0, 1f);
					if (animator.runtimeAnimatorController != null)
					{
						animator.CrossFade("Draw", 0.08f);
					}
				}
			}
		}

		private void StartReloadAnimation(WeaponBase weapon)
		{
			FpsSfx.PlayReload(weapon);
			if (weapon != null && weapon.Kind == WeaponKind.Sniper && _zoomStep > 0)
			{
				_zoomStep = 0;
				ApplyZoom();
				Debug.Log("[FpsPlayer] 狙击换弹 —— 自动关闭倍镜");
			}
			Animator currentViewAnimator = CurrentViewAnimator;
			if (currentViewAnimator == null || !currentViewAnimator.isActiveAndEnabled)
			{
				StartCoroutine(ProceduralReloadAnim(weapon));
				return;
			}
			_reloadAnim = currentViewAnimator;
			_reloadSpeedSynced = false;
			// 【2026-12-06】换弹动画时长跟随「高速填装」等级加速 —— 否则技能越快、动画被截得越短
			float reloadMul = _prog != null ? Mathf.Max(1f, _prog.GetReloadSpeedMul()) : 1f;
			_reloadTargetDuration = (weapon.UsesShellReload
				? Mathf.Max(WeaponBase.ShellReloadSeconds, 0.05f)
				: Mathf.Max(weapon.ReloadTime, 0.1f)) / reloadMul;
			int num = Animator.StringToHash("Reload");
			if (currentViewAnimator.HasState(0, num))
			{
				currentViewAnimator.speed = 1f;
				currentViewAnimator.CrossFade(num, 0.08f);
			}
			else
			{
				Debug.LogWarning("[FpsPlayer] " + weapon.Name + " 状态机里没有 Reload 状态 —— 改用程序化换弹动作");
				_reloadAnim = null;
				StartCoroutine(ProceduralReloadAnim(weapon));
			}
		}

		private IEnumerator ProceduralReloadAnim(WeaponBase weapon)
		{
			int weaponIndex = _weaponIndex;
			if (weaponIndex < 0 || _viewmodels == null || weaponIndex >= _viewmodels.Length)
			{
				yield break;
			}
			GameObject gameObject = _viewmodels[weaponIndex];
			if (!(gameObject == null))
			{
				Transform t = gameObject.transform;
				Vector3 basePos = t.localPosition;
				Quaternion baseRot = t.localRotation;
				float dur = weapon != null && weapon.UsesShellReload
					? WeaponBase.ShellReloadSeconds
					: Mathf.Max(0.2f, weapon?.ReloadTime ?? 2f);
				// 【2026-12-06】程序化换弹动作也跟随「高速填装」加速
				float reloadMul = _prog != null ? Mathf.Max(1f, _prog.GetReloadSpeedMul()) : 1f;
				dur /= reloadMul;
				float e = 0f;
				// 霰弹枪逐发装填：按单发节奏循环泵动，直到装满 / 被开火打断
				while (weapon == null || weapon.IsReloading)
				{
					e += Time.deltaTime;
					float num = Mathf.Sin(Mathf.Clamp01(e / dur) * MathF.PI);
					t.localPosition = basePos + new Vector3(-0.02f, -0.16f, -0.05f) * num;
					t.localRotation = baseRot * Quaternion.Euler(-22f * num, 8f * num, 12f * num);
					if (e >= dur)
					{
						if (weapon == null || !weapon.UsesShellReload) break;   // 整弹匣换弹一次结束
						e = 0f;                                                 // 霰弹枪：继续下一发
					}
					yield return null;
				}
				if (t != null)
				{
					t.localPosition = basePos;
					t.localRotation = baseRot;
				}
			}
		}

		/// <summary>霰弹枪逐发装填 —— 每装一发重播一次泵动动作（无动画器时由程序化协程自行循环）</summary>
		private void RestartShellReloadAnimation(WeaponBase weapon)
		{
			if (_reloadAnim == null) return;
			int reloadHash = Animator.StringToHash("Reload");
			if (!_reloadAnim.HasState(0, reloadHash)) return;
			_reloadSpeedSynced = false;
			// 【2026-12-06】每发泵动动画同样跟随「高速填装」加速
			float reloadMul = _prog != null ? Mathf.Max(1f, _prog.GetReloadSpeedMul()) : 1f;
			_reloadTargetDuration = Mathf.Max(WeaponBase.ShellReloadSeconds, 0.05f) / reloadMul;
			_reloadAnim.speed = 1f;
			_reloadAnim.CrossFade(reloadHash, 0.05f);
		}

		private void TickReloadAnimationSpeed(WeaponBase current)
		{
			if (_reloadAnim == null)
			{
				return;
			}
			if (!current.IsReloading)
			{
				Animator reloadAnim = _reloadAnim;
				_reloadAnim = null;
				if (!(reloadAnim != null))
				{
					return;
				}
				reloadAnim.speed = 1f;
				if (reloadAnim.isActiveAndEnabled)
				{
					int num = Animator.StringToHash("Idle");
					if (reloadAnim.HasState(0, num))
					{
						reloadAnim.CrossFade(num, 0.12f);
					}
				}
			}
			else if (!_reloadSpeedSynced)
			{
				AnimatorStateInfo currentAnimatorStateInfo = _reloadAnim.GetCurrentAnimatorStateInfo(0);
				if (currentAnimatorStateInfo.IsName("Reload") && currentAnimatorStateInfo.length > 0.01f)
				{
					_reloadAnim.speed = currentAnimatorStateInfo.length / _reloadTargetDuration;
					_reloadSpeedSynced = true;
				}
			}
		}

		private void PlayFireAnimation()
		{
			Animator currentViewAnimator = CurrentViewAnimator;
			if (!(currentViewAnimator == null) && !currentViewAnimator.GetCurrentAnimatorStateInfo(0).IsName("Fire"))
			{
				currentViewAnimator.Play("Fire");
			}
		}

		private void PushHud()
		{
			if (_hud == null && UIManager.Instance != null)
			{
				_hud = UIManager.Instance.GetPanel<FpsHudPanel>();
			}
			if (_hud == null)
			{
				return;
			}
			// 【2026-12-04 用户需求】HUD 显示真实血量（人类 100 / 感染后兵种血量），不再换算百分比
			float hpRaw = Mathf.Max(0f, _hp);
			WeaponBase currentWeapon = CurrentWeapon;
			bool flag = currentWeapon?.IsMelee ?? true;
			bool flag2 = currentWeapon != null && currentWeapon.Kind == WeaponKind.Throwable;
			bool infiniteReserve = currentWeapon != null && currentWeapon.InfiniteReserve;
			if (currentWeapon != _hudWeapon || flag != _hudMelee || infiniteReserve != _hudInfinite
			    || (!flag && (currentWeapon.CurrentAmmo != _hudMag || currentWeapon.ReserveAmmo != _hudReserve)))
			{
				_hudWeapon = currentWeapon;
				_hudMelee = flag;
				_hudInfinite = infiniteReserve;
				if (!flag)
				{
					_hudMag = currentWeapon.CurrentAmmo;
					_hudReserve = currentWeapon.ReserveAmmo;
				}
				_hudAmmoText = (flag ? "--" : (flag2 ? $"×{currentWeapon.CurrentAmmo}"
					: (infiniteReserve ? $"{currentWeapon.CurrentAmmo}/无限" : $"{currentWeapon.CurrentAmmo}/{currentWeapon.ReserveAmmo}")));
			}
			string hudAmmoText = _hudAmmoText;
			// 【2026-12-06 用户需求】右下角只显示当前武器名，不再附带"（B 换枪）"等提示
			if (currentWeapon != _hudLabelWeapon)
			{
				_hudLabelWeapon = currentWeapon;
				_hudWeaponLabel = currentWeapon != null ? currentWeapon.Name : "--";
			}
			_hud.SetState(hpRaw, hudAmmoText, _hudWeaponLabel ?? ((currentWeapon != null) ? currentWeapon.Name : "--"), Time.time < _damageBoostUntil, currentWeapon != null && currentWeapon.IsReloading && !_dead);
			// 【2026-12-05】补给箱 E 交互提示（站在箱旁显示"按 [E] 拾取补给箱"）
			_hud.SetCrateHint(!_dead && _match != null && _match.CanInteractCrate(this));
			// 【2026-12-04 用户需求】准星隐藏两种情形：
			//   ① 狙击镜显示中（镜内自带十字，叠加会重影）
			//   ② 狙击枪未开镜 —— AWP 不开镜不给准星（CS 口径：不开镜射击无瞄准参考）
			bool sniperUnscoped = currentWeapon != null && currentWeapon.Kind == WeaponKind.Sniper
				&& _zoomStep == 0 && !IsZombieForm && !_dead;
			bool hideCrosshair = (_zoomStep > 0 && !IsZombieForm && !_dead) || sniperUnscoped;
			if (hideCrosshair != _hudCrosshairHidden)
			{
				_hudCrosshairHidden = hideCrosshair;
				_hud.SetCrosshairVisible(!hideCrosshair && !_dead);
			}
		}

		// 【2026-12-06】原 UpdateCursorLock 已删除 —— 光标统一由 CursorManager 仲裁：
		// 暂停/文档/技能/选择等可点击 UI 打开时自行 PushUnlock，其余时间保持锁定。
	}
}
