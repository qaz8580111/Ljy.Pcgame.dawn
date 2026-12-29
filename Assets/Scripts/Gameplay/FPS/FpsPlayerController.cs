using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Settings;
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

		private float _rescopeAt = -1f;

		private int _rescopeStep;

		private const float RescopeDelay = 0.85f;

		private static readonly float[] ZoomMuls = new float[3] { 1f, 2.5f, 5f };

		private Vector3 _verticalVelocity;

		private BspLadderVolume _activeLadder;

		private Vector3 _externalImpulse;

		private Vector3 _knockPending;

		private bool _pullActive;

		private Vector3 _pullStart;

		private Vector3 _pullTarget;

		private float _pullElapsed;

		private Vector3 _pullSpeed;

		private const float PullDuration = 0.2f;

		private bool _ghostHandPullActive;

		private Vector3 _ghostHandPullSource;

		private float _ghostHandEscapeNextTry;

		private readonly HashSet<string> _bombSkillGranted = new HashSet<string>();

		private static readonly RaycastHit[] _shotBuf = new RaycastHit[32];

		private readonly List<ZombieEnemy> _shotStaggered = new List<ZombieEnemy>(8);

		private static readonly Collider[] _occlusionBuf = new Collider[8];

		private static readonly RaycastHit[] _grenadeHitBuf = new RaycastHit[8];

		private static readonly RaycastHit[] _throwAimBuf = new RaycastHit[32];

		private LineRenderer _throwArcLine;

		private LineRenderer _throwLandingRing;

		private Material _throwArcMaterial;

		private readonly Vector3[] _throwArcPoints = new Vector3[48];

		private readonly Vector3[] _throwRingPoints = new Vector3[24];

		private const float MaxHp = 100f;

		private float _hp = 100f;

		private bool _dead;

		private BioZProgression _prog;

		private bool _isHero;

		private bool _isGhostHunter;

		private int _airJumps;

		private float _fallStartY;

		private bool _fallTracking;

		private float _pendingFallDrop;

		private float _fallDamageResolveAt;

		private float _fallJumpBufferedUntil;

		private float _airDiagTimer;

		private float _stuckDiagTimer;

		private float _autoPickupCheckAt;

		private float _lastCombatTime = -999f;

		private float _disarmUntil;

		private int _meleeComboCount;

		private float _slimeSlowUntil;

		private float _slimeRootUntil;

		private float _weaponSlowUntil;

		private float _hitStopUntil;

		private float _weaponSlowFactor = 1f;

		private bool _glidingNow;

		private float _glideBuffUntil;

		private const float GlideFallSpeed = 1.6f;

		private const float GlideSpeedMul = 1.45f;

		private const float FallDamageSafeHeight = 4f;

		private const float FallDamagePerMeter = 4f;

		private const float FallDamageJumpGrace = 0.15f;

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

		private Transform[] _vmArmsRoots;

		private Vector3[] _vmArmsRootBasePos;

		private Vector3[] _vmRootBasePos;

		private bool[] _vmArmsRootCaptured;

		private float _switchCooldown;

		private bool _adsActive;

		private float _adsBlend;

		private int _burstRemaining;

		private float _camShakeRemaining;

		private float _camShakeDuration;

		private float _camShakeMagnitude;

		private float _recoilYaw;

		private float _recoilPitch;

		private const float RecoilRecoverDelay = 0.15f;

		private float _lastShotTime;

		private Vector3 _vmKickPos;

		private Vector3 _vmKickEuler;

		private Vector3 _vmBasePos;

		private Quaternion _vmBaseRot;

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

		private Transform _meleeKnifeBone;

		private bool _meleeHandsRig;

		private GameObject _throwHeldItem;

		private ThrowableKind _builtThrowableKind;

		private bool _builtThrowableKindKnown;

		private Coroutine _throwHeldRestore;

		private Transform _throwBone;

		private Vector3 _throwThinLocal = Vector3.up;

		private Vector3 _throwPerpLocal = Vector3.right;

		private float _throwLiftWorld;

		private Coroutine _animSpeedReset;

		private static readonly Vector3 HandsRigLocalOffset = new Vector3(-0.02f, 0.16f, -0.02f);

		private FpsHudPanel _hud;

		private WeaponBase _hudWeapon;

		private bool _hudMelee;

		private bool _hudWarmup;

		private WeaponBase _hudLabelWeapon;

		private ZombieEnemy _hudLabelProxy;

		private string _hudWeaponLabel;

		private int _hudMag = -1;

		private int _hudReserve = -1;

		private bool _hudInfinite;

		private string _hudAmmoText = "--";

		public float groundY = float.NaN;

		private float _throwChargeStart = -1f;

		private Vector3 _throwVmBasePos;

		private Quaternion _throwVmBaseRot;

		private bool _throwVmCaptured;

		private const float PlayerZombieHp = 1200f;

		private const float PlayerZombieSpeed = 5.4f;

		private const float ZombieClawRange = 1.4f;

		private const float ZombieClawInterval = 0.9f;

		private ZombieEnemy _zombieProxy;

		private float _switchRewardUntil;

		private float _switchRewardReadyAt;

		private UnityEngine.Object _painMemorySource;

		private string _lastAttackerName;

		private float _zombieMaxHp;

		private GameObject _zombieHandsVm;

		private Transform _zombieArmL;

		private Transform _zombieArmR;

		private Vector3 _zombieRigBasePos;

		private Quaternion _zombieRigBaseRot = Quaternion.identity;

		private Quaternion _zombieArmLBaseRot = Quaternion.identity;

		private Quaternion _zombieArmRBaseRot = Quaternion.identity;

		private Vector3 _zombieArmLBasePos;

		private Vector3 _zombieArmRBasePos;

		private bool _zombieRigBaseValid;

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

		private const float LightMeleeCooldown = 0.55f;

		private const float HeavyMeleeWindup = 0.42f;

		private const float HeavyMeleeRecover = 0.9f;

		private bool _heavyMeleeCharging;

		private float _footstepMeter;

		private const float GrenadeRadius = 0.07f;

		private static readonly Collider[] _grenadeColBuf = new Collider[8];

		private static readonly List<GameObject> _prewarmStaging = new List<GameObject>(8);

		private bool _pocketShopOpen;

		private float _pocketShopReadyAt;

		private float _skillAcquireNextAt;

		private bool _skillAcquireHeldLast;

		private bool _blackHolePull;

		private float _blackHolePullReadyAt;

		private static Material _zombieHandsVmMaterial;

		public bool IsGhostHandPulled => _ghostHandPullActive;

		public bool IsGhostHunter => _isGhostHunter;

		internal UnityEngine.Object ZombiePainMemorySource => _painMemorySource;

		public static FpsPlayerController Instance { get; private set; }

		private float ZoomMul => ZoomMuls[Mathf.Clamp(_zoomStep, 0, ZoomMuls.Length - 1)];

		public BioZProgression Progression => _prog;

		public BioZProgression ActiveProgression
		{
			get
			{
				if (!IsZombieForm || !(_zombieProxy != null) || !(_zombieProxy.Progression != null))
				{
					return _prog;
				}
				return _zombieProxy.Progression;
			}
		}

		public bool IsHero => _isHero;

		private float MaxHpLive
		{
			get
			{
				if (_isGhostHunter)
				{
					return 8000f;
				}
				if (!_isHero)
				{
					if (!IsZombieForm)
					{
						return ((_match != null) ? _match.HumanBaseHp : 100f) * ((_prog != null) ? _prog.GetMaxHpMul() : 1f);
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

		public ZombieEnemy ZombieProxy => _zombieProxy;

		public bool IsRespawning => _respawning;

		public float Hp => _hp;

		public float MaxHpValue => MaxHpLive;

		public bool IsDead => _dead;

		public float BodyRadius
		{
			get
			{
				if (!(_cc != null))
				{
					return 0.35f;
				}
				return _cc.radius;
			}
		}

		public Collider BodyCollider => _cc;

		public Vector3 DesiredHorizontalMove { get; private set; }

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

		public void BeginGhostHandPull(Vector3 source)
		{
			if (!_dead && !IsZombieForm)
			{
				_ghostHandPullActive = true;
				_ghostHandPullSource = source;
				_ghostHandEscapeNextTry = 0f;
				CancelPull();
			}
		}

		public void UpdateGhostHandPullSource(Vector3 source)
		{
			if (_ghostHandPullActive)
			{
				_ghostHandPullSource = source;
			}
		}

		public void EndGhostHandPull()
		{
			_ghostHandPullActive = false;
		}

		internal void ClearRoundSkillState()
		{
			_switchRewardUntil = 0f;
			_switchRewardReadyAt = 0f;
			_painMemorySource = null;
		}

		private void Awake()
		{
			Instance = this;
			_cc = GetComponent<CharacterController>();
			if (_cc != null)
			{
				_cc.enableOverlapRecovery = false;
			}
			_camera = GetComponentInChildren<Camera>();
			if (_camera != null)
			{
				_baseFov = _camera.fieldOfView;
			}
			_yaw = base.transform.eulerAngles.y;
			if (_camera != null)
			{
				Transform parent = _camera.transform.parent;
				_eyeHeightNode = ((parent != null && parent != base.transform && parent.GetComponent<CharacterController>() == null) ? parent : _camera.transform);
				_camBaseEyeLocalY = _eyeHeightNode.localPosition.y;
			}
		}

		private void LateUpdate()
		{
			if (_meleeKnifeBone != null)
			{
				ApplyMeleeKnifeGrip();
			}
			AlignHeldThrowable();
			UpdateViewmodelRecoil();
			PinAttackAnimationArmsRoot();
		}

		private void CacheArmsRoot(int index, GameObject vm)
		{
			if (_vmArmsRoots == null || index < 0 || index >= _vmArmsRoots.Length)
			{
				return;
			}
			_vmArmsRoots[index] = null;
			_vmArmsRootCaptured[index] = false;
			if (!(vm == null))
			{
				Transform transform = vm.transform.Find("BSP_rig");
				if (transform == null)
				{
					transform = FindDeep(vm.transform, "BSP_rig");
				}
				_vmArmsRoots[index] = transform;
			}
		}

		private void PinAttackAnimationArmsRoot()
		{
			if (_viewmodels == null || _viewAnimators == null || _vmArmsRootCaptured == null)
			{
				return;
			}
			int weaponIndex = _weaponIndex;
			if (weaponIndex < 0 || weaponIndex >= _viewmodels.Length)
			{
				return;
			}
			GameObject gameObject = _viewmodels[weaponIndex];
			Animator animator = _viewAnimators[weaponIndex];
			if (gameObject == null || animator == null)
			{
				return;
			}
			AnimatorStateInfo currentAnimatorStateInfo = animator.GetCurrentAnimatorStateInfo(0);
			bool num = currentAnimatorStateInfo.IsName("Idle") || currentAnimatorStateInfo.IsName("Walk") || (currentAnimatorStateInfo.IsName("Draw") && currentAnimatorStateInfo.normalizedTime > 0.6f);
			Transform transform = _vmArmsRoots[weaponIndex];
			if (num)
			{
				_vmRootBasePos[weaponIndex] = gameObject.transform.localPosition;
				if (transform != null)
				{
					_vmArmsRootBasePos[weaponIndex] = transform.localPosition;
					_vmArmsRootCaptured[weaponIndex] = true;
				}
				return;
			}
			WeaponBase weaponBase = ((_weapons != null && weaponIndex < _weapons.Length) ? _weapons[weaponIndex] : null);
			if (weaponBase == null || (!weaponBase.IsMelee && weaponBase.Kind != WeaponKind.Throwable))
			{
				Vector3 vector = _vmRootBasePos[weaponIndex];
				if ((gameObject.transform.localPosition - vector).sqrMagnitude > 1E-10f)
				{
					gameObject.transform.localPosition = vector;
				}
			}
			if (transform != null && _vmArmsRootCaptured[weaponIndex])
			{
				Vector3 vector2 = _vmArmsRootBasePos[weaponIndex];
				if ((transform.localPosition - vector2).sqrMagnitude > 1E-10f)
				{
					transform.localPosition = vector2;
				}
			}
		}

		private void UpdateViewmodelRecoil()
		{
			if (!(_viewmodelAnchor == null))
			{
				if (!_vmBaseCaptured)
				{
					_vmBasePos = _viewmodelAnchor.localPosition;
					_vmBaseRot = _viewmodelAnchor.localRotation;
					_vmBaseCaptured = true;
				}
				float t = 10f * Time.deltaTime;
				_vmKickPos = Vector3.Lerp(_vmKickPos, Vector3.zero, t);
				_vmKickEuler = Vector3.Lerp(_vmKickEuler, Vector3.zero, t);
				_viewmodelAnchor.localPosition = _vmBasePos + _vmKickPos;
				_viewmodelAnchor.localRotation = _vmBaseRot * Quaternion.Euler(_vmKickEuler);
			}
		}

		private void AddViewmodelRecoilKick(float verticalDeg, WeaponKind kind)
		{
			if (!(_viewmodelAnchor == null))
			{
				float num = (0.012f + verticalDeg * 0.0045f) * kind switch
				{
					WeaponKind.Shotgun => 1.5f, 
					WeaponKind.Sniper => 1.25f, 
					WeaponKind.Lmg => 1.1f, 
					_ => 1f, 
				};
				_vmKickPos += new Vector3(0f, 0f, 0f - num);
				_vmKickPos = Vector3.ClampMagnitude(_vmKickPos, 0.1f);
				_vmKickEuler += new Vector3(0f, UnityEngine.Random.Range(-0.7f, 0.7f), 0f);
			}
		}

		private void AlignHeldThrowable()
		{
			if (_throwHeldItem == null || !_throwHeldItem.activeInHierarchy || _throwBone == null)
			{
				return;
			}
			Camera camera = ((_camera != null) ? _camera : Camera.main);
			if (!(camera == null))
			{
				Vector3 up = camera.transform.up;
				Vector3 forward = camera.transform.forward;
				Vector3 to = Vector3.Cross(up, forward);
				if (!(to.sqrMagnitude < 0.5f))
				{
					to.Normalize();
					Transform obj = _throwHeldItem.transform;
					Quaternion quaternion = Quaternion.FromToRotation(_throwThinLocal, up);
					Vector3 lhs = quaternion * _throwPerpLocal;
					lhs -= up * Vector3.Dot(lhs, up);
					Quaternion quaternion3 = (obj.rotation = ((!(lhs.sqrMagnitude > 1E-06f)) ? quaternion : (Quaternion.AngleAxis(Vector3.SignedAngle(lhs.normalized, to, up), up) * quaternion)));
					obj.position = _throwBone.position + up * _throwLiftWorld;
				}
			}
		}

		private void Start()
		{
			if (!(_cc == null))
			{
				StartCoroutine(SpawnSurfaceAudit());
				StartCoroutine(EnsureGroundedAfterSpawn());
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
				for (int l = 0; l < array3.Length; l++)
				{
					RaycastHit raycastHit4 = array3[l];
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
						Vector3 target = MapNavMeshBaker.ValidateSpawnPoint(base.transform.position, groundY);
						Debug.LogWarning($"[出生点碰撞审计] 纠偏目标 y={num2:0.0} 无站立净空（被遮挡）→ 走出生校验链重定位 ({target.x:0.0},{target.y:0.0},{target.z:0.0})");
						SnapToPosition(target);
					}
					else
					{
						SnapToSurface(new RaycastHit
						{
							point = vector,
							normal = Vector3.up
						});
					}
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
			float num5 = float.MaxValue;
			array3 = array4;
			for (int m = 0; m < array3.Length; m++)
			{
				RaycastHit raycastHit5 = array3[m];
				if (raycastHit5.normal.y < 0.55f)
				{
					continue;
				}
				if (!float.IsNaN(groundY))
				{
					float num6 = Mathf.Abs(raycastHit5.point.y - groundY);
					if (!(num6 > 0.6f) && num6 < num5)
					{
						num5 = num6;
						hit = raycastHit5;
						flag3 = true;
					}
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
				Vector3 target2 = MapNavMeshBaker.ValidateSpawnPoint(base.transform.position, groundY);
				Debug.LogWarning($"[出生点碰撞审计] ⚠\ufe0f 正下方没有主地面层支撑 → 走出生校验链重定位 ({target2.x:0.0},{target2.y:0.0},{target2.z:0.0})");
				SnapToPosition(target2);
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

		private void SnapToPosition(Vector3 target)
		{
			Vector3 position = base.transform.position;
			_cc.enabled = false;
			Physics.SyncTransforms();
			base.transform.position = target;
			Physics.SyncTransforms();
			_cc.enabled = true;
			_cc.Move(new Vector3(0f, -0.2f, 0f));
			Debug.Log($"[出生点碰撞审计] 重定位落位完成: ({position.x:0.0},{position.y:0.0},{position.z:0.0}) → " + $"({base.transform.position.x:0.0},{base.transform.position.y:0.0},{base.transform.position.z:0.0}) " + $"isGrounded={_cc.isGrounded}");
		}

		private IEnumerator EnsureGroundedAfterSpawn()
		{
			float start = Time.time;
			float prevY = base.transform.position.y;
			for (int attempt = 0; attempt < 6; attempt++)
			{
				if (!(Time.time - start < 1.2f))
				{
					break;
				}
				yield return new WaitForSeconds(0.15f);
				if (_cc == null || !_cc.enabled || _cc.isGrounded)
				{
					break;
				}
				float y = base.transform.position.y;
				if (y > prevY + 0.02f)
				{
					break;
				}
				prevY = y;
				int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
				RaycastHit[] array = Physics.RaycastAll(base.transform.position + Vector3.up * 1f, Vector3.down, 12f, layerMask, QueryTriggerInteraction.Ignore);
				RaycastHit raycastHit = default(RaycastHit);
				bool flag = false;
				float num = float.MaxValue;
				for (int i = 0; i < array.Length; i++)
				{
					if (!(array[i].normal.y < 0.55f))
					{
						float num2 = (float.IsNaN(groundY) ? 0f : Mathf.Abs(array[i].point.y - groundY));
						if (!(num2 > 0.8f) && num2 < num)
						{
							num = num2;
							raycastHit = array[i];
							flag = true;
						}
					}
				}
				if (flag)
				{
					Debug.LogWarning($"[出生接地确认] 第 {attempt + 1} 次重贴主地面 '{raycastHit.collider.name}' y={raycastHit.point.y:0.0}（当前 feetY={y:0.0}）");
					PlaceGentlyAtGround(new Vector3(base.transform.position.x, raycastHit.point.y + 0.03f, base.transform.position.z));
				}
				else
				{
					Vector3 feetPos = MapNavMeshBaker.ValidateSpawnPoint(base.transform.position + new Vector3(UnityEngine.Random.Range(-3f, 3f), 0f, UnityEngine.Random.Range(-3f, 3f)), groundY);
					Debug.LogWarning($"[出生接地确认] 重贴失败 → 换点 ({feetPos.x:0.0},{feetPos.y:0.0},{feetPos.z:0.0})");
					PlaceGentlyAtGround(feetPos);
				}
				if (_cc.isGrounded)
				{
					break;
				}
			}
		}

		private void PlaceGentlyAtGround(Vector3 feetPos)
		{
			_cc.enabled = false;
			Physics.SyncTransforms();
			base.transform.position = feetPos;
			Physics.SyncTransforms();
			_cc.enabled = true;
		}

		private void OnDestroy()
		{
			SniperScopeOverlay.SetVisible(on: false);
			if (_throwArcMaterial != null)
			{
				UnityEngine.Object.Destroy(_throwArcMaterial);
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
			if (match != null)
			{
				_prog.SkillsEnabled = match.SupportsSkillProgression;
			}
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
			_prog.OnSkillGranted += OnBioSkillGranted;
			_throwables = new List<WeaponBase>
			{
				FpsWeaponFactory.CreateFrag(1),
				FpsWeaponFactory.CreateFlash(0),
				FpsWeaponFactory.CreateSmoke(0),
				FpsWeaponFactory.CreateMolotov(1)
			};
			_throwableIndex = 0;
			Debug.Log($"[FpsPlayer] 投掷库存: 手雷×{_throwables[0].CurrentAmmo} 闪光×{_throwables[1].CurrentAmmo} " + $"烟雾×{_throwables[2].CurrentAmmo} 燃烧瓶×{_throwables[3].CurrentAmmo}");
			_weapons = new WeaponBase[4]
			{
				FpsWeaponFactory.CreateAk47(),
				FpsWeaponFactory.CreateDesert(),
				FpsWeaponFactory.CreateKnife(),
				_throwables[_throwableIndex]
			};
			_weaponIndex = 0;
			_prog.RestorePlayerCarry();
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

		private void HandleGhostHunterMelee(FpsInput input, WeaponBase knife)
		{
			if (knife == null)
			{
				return;
			}
			knife.TickReload(0f);
			_fireCooldown -= Time.deltaTime;
			_switchCooldown -= Time.deltaTime;
			bool flag = !knife.IsReloading && _switchCooldown <= 0f && _fireCooldown <= 0f && Time.time >= _disarmUntil;
			if (!_heavyMeleeCharging && flag)
			{
				if (input.AdsPressed)
				{
					StartHeavyMelee(knife);
				}
				else if (input.FirePressed && knife.CanShoot)
				{
					FireOnce(knife);
					_fireCooldown = 0.55f;
					PlayFireAnimation();
				}
			}
		}

		private void Update()
		{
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
				ResolvePendingFallDamage();
				if (IsZombieForm)
				{
					_zombieProxy?.UpdateStaticRegen(this);
				}
				if (shared.HunterTransformPressed && _match != null && !_match.TryInteractCrate(this) && !_isGhostHunter)
				{
					_match.TryBecomeGhostHunter(this);
				}
				if (shared.ZombieSkillGPressed)
				{
					if (IsZombieForm && _zombieProxy != null)
					{
						_zombieProxy.ActivateSkillG();
					}
					else if (!IsZombieForm)
					{
						TryDropHeldWeapon();
					}
				}
				if (!IsZombieForm)
				{
					TickAutoPickupDroppedWeapon();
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
			if (_dead || IsZombieForm)
			{
				_adsActive = false;
			}
			UpdateAdsBlend(Time.deltaTime);
			PushHud();
		}

		private void TickSniperRescope()
		{
			if (_rescopeAt < 0f)
			{
				return;
			}
			WeaponBase currentWeapon = CurrentWeapon;
			if (_dead || IsZombieForm || currentWeapon == null || currentWeapon.Kind != WeaponKind.Sniper || currentWeapon.IsReloading)
			{
				_rescopeAt = -1f;
			}
			else if (!(Time.time < _rescopeAt))
			{
				_rescopeAt = -1f;
				if (_zoomStep == 0 && _rescopeStep > 0)
				{
					_zoomStep = _rescopeStep;
					ApplyZoom();
				}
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
					componentInParent.TakeDamage(auraDamage, collider.ClosestPoint(base.transform.position), fromMelee: false, 0f, WeaponKind.Throwable, "你", headshot: false, applyStagger: true, fromLocalPlayer: true, isDot: true);
				}
			}
		}

		private void TickRegenGrenade()
		{
			if (IsZombieForm || (_match != null && !_match.DamageAllowed) || _throwables == null)
			{
				return;
			}
			if (_throwables[0].CurrentAmmo >= 3)
			{
				_regenGrenadeProgress = 0f;
				return;
			}
			float num = ((_prog != null) ? _prog.GetRegenGrenadeInterval() : 0f);
			if (!(num <= 0f))
			{
				_regenGrenadeProgress += Time.deltaTime / num;
				if (!(_regenGrenadeProgress < 1f))
				{
					_regenGrenadeProgress = ((_throwables[0].CurrentAmmo + 1 >= 3) ? 0f : (_regenGrenadeProgress - 1f));
					AddThrowableAmmo(ThrowableKind.Frag, 1);
					Debug.Log("[FpsPlayer] \ud83e\udde8 再生手雷：+1 枚手雷");
				}
			}
		}

		private void HandleLook(FpsInput input)
		{
			Vector2 vector = input.LookDelta;
			if (Time.time < _hitStopUntil)
			{
				vector = Vector2.zero;
			}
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
			float num2 = ((CurrentWeapon != null) ? Mathf.Max(CurrentWeapon.FireRate, 0.1f) : 1f);
			if (_prog != null && !IsZombieForm)
			{
				num2 *= _prog.GetFireRateMul();
			}
			float num3 = Mathf.Min(0.15f, 0.35f / num2);
			if (Time.time - _lastShotTime >= num3)
			{
				float num4 = ((CurrentWeapon != null) ? Mathf.Max(0.5f, CurrentWeapon.RecoilRecovery) : 6f);
				_recoilYaw = Mathf.Lerp(_recoilYaw, 0f, num4 * Time.deltaTime);
				_recoilPitch = Mathf.Lerp(_recoilPitch, 0f, num4 * Time.deltaTime);
			}
			float num5 = 0f;
			float y = 0f;
			float z = 0f;
			if (_camShakeRemaining > 0f && _camShakeDuration > 0f)
			{
				_camShakeRemaining = Mathf.Max(0f, _camShakeRemaining - Time.deltaTime);
				float num6 = Mathf.Clamp01(_camShakeRemaining / _camShakeDuration);
				float num7 = _camShakeMagnitude * num6;
				num5 = UnityEngine.Random.Range(0f - num7, num7);
				y = UnityEngine.Random.Range(0f - num7, num7);
				z = UnityEngine.Random.Range(0f - num7, num7) * 0.5f;
			}
			base.transform.rotation = Quaternion.Euler(0f, _yaw + _recoilYaw, 0f);
			_camera.transform.localRotation = Quaternion.Euler(_pitch - _recoilPitch + num5, y, z);
		}

		private void HandleMovement(FpsInput input)
		{
			if (_cc == null)
			{
				return;
			}
			BioZProgression activeProgression = ActiveProgression;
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
			float num = ((!IsZombieForm) ? (input.SprintHeld ? 7f : 4.5f) : ((_zombieProxy != null) ? _zombieProxy.MoveSpeed : 4.9500003f));
			if (IsZombieForm && _zombieProxy != null)
			{
				num *= _zombieProxy.SkillGSpeedMulActive;
			}
			bool flag = Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed;
			if (flag)
			{
				num *= 0.5f;
			}
			if (Time.time < _hitStopUntil)
			{
				num = 0f;
			}
			Vector3 right = base.transform.right;
			right.y = 0f;
			Vector3 vector2 = forward * vector.y + right * vector.x;
			float num2 = 1f;
			if (activeProgression != null)
			{
				num2 *= activeProgression.GetSpeedMul();
			}
			if (Time.time < _slimeSlowUntil)
			{
				num2 *= 0.5f;
			}
			if (Time.time < _weaponSlowUntil)
			{
				num2 *= _weaponSlowFactor;
			}
			else
			{
				_weaponSlowFactor = 1f;
			}
			if (!IsZombieForm && _adsBlend > 0.001f)
			{
				WeaponBase currentWeapon = CurrentWeapon;
				if (currentWeapon != null && currentWeapon.Data != null && currentWeapon.Data.adsMoveSpeedPenalty > 0f)
				{
					num2 *= Mathf.Lerp(1f, Mathf.Clamp01(1f - currentWeapon.Data.adsMoveSpeedPenalty), _adsBlend);
				}
			}
			Vector3 vector3 = vector2 * (num * num2);
			if (Time.time < _slimeRootUntil)
			{
				vector3 = Vector3.zero;
			}
			bool flag2 = _ghostHandPullActive;
			if (flag2)
			{
				if (input.JumpPressed && Time.time >= _ghostHandEscapeNextTry)
				{
					_ghostHandEscapeNextTry = Time.time + 0.15f;
					if (UnityEngine.Random.value < 0.25f)
					{
						_ghostHandPullActive = false;
						flag2 = false;
						Debug.Log("[BioZ] 玩家挣脱鬼手拉拽");
					}
				}
				if (_ghostHandPullActive)
				{
					Vector3 vector4 = _ghostHandPullSource - base.transform.position;
					vector4.y = 0f;
					float magnitude = vector4.magnitude;
					if (magnitude <= 1.8f)
					{
						_ghostHandPullActive = false;
						flag2 = false;
					}
					else
					{
						vector3 = vector4 / magnitude * 2.2f;
					}
				}
			}
			UpdateLadder(vector, forward);
			bool flag3 = _activeLadder != null;
			bool flag4 = !flag3 && _cc.isGrounded && _verticalVelocity.y <= 0.01f;
			if (flag4)
			{
				if (_glidingNow && activeProgression != null && activeProgression.HasGlideLanding)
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
			if (_prog != null)
			{
				_prog.SkillLevelScale();
			}
			bool flag5 = false;
			float num3 = activeProgression?.GetJumpHeightMul() ?? 1f;
			float num4 = ((!IsZombieForm) ? 5f : ((_zombieProxy != null) ? _zombieProxy.JumpForce : BioZConfig.ZombieJumpForce));
			if (input.JumpPressed)
			{
				_fallJumpBufferedUntil = Time.time + 0.15f;
			}
			if (flag3)
			{
				_verticalVelocity = Vector3.zero;
				if (Time.time >= _slimeRootUntil)
				{
					float num5 = ((vector.y > 0f && _activeLadder.AtTop(_cc)) ? (2.5f * vector.y) : 0f);
					vector3 = (Vector3.up * (2.8f * vector.y) - _activeLadder.transform.right * num5 + right * (2f * vector.x)) * num2;
				}
			}
			else if (input.JumpPressed && !flag2 && flag4)
			{
				_verticalVelocity.y = num4 * num3;
				flag5 = true;
			}
			else if (input.JumpPressed && !flag2 && !flag4 && activeProgression != null && activeProgression.CanExtraJump && _airJumps < activeProgression.GetMaxAirJumps() && _verticalVelocity.y < 2f)
			{
				_airJumps++;
				_verticalVelocity.y = num4 * num3 * Mathf.Pow(0.9f, _airJumps) * activeProgression.GetJumpBoost() * Mathf.Lerp(1f, 1.25f, activeProgression.SkillLevelScale() - 1f);
				flag5 = true;
			}
			if (!flag3)
			{
				_verticalVelocity.y += -15f * Time.deltaTime;
			}
			float num6 = ((activeProgression != null) ? activeProgression.GetGlideFallSpeed(1.6f) : 1.6f);
			if (_glidingNow = !flag3 && !flag5 && !flag4 && input.JumpHeld && _verticalVelocity.y <= 0f - num6 && activeProgression != null && activeProgression.HasGlide)
			{
				_verticalVelocity.y = 0f - num6;
				vector3 *= ((activeProgression != null) ? activeProgression.GetGlideHorizontalMul() : 1.45f);
			}
			if (_knockPending.sqrMagnitude > 1E-06f)
			{
				Vector3 vector5 = _knockPending * Mathf.Clamp01(Time.deltaTime / 0.25f);
				if (vector5.sqrMagnitude >= _knockPending.sqrMagnitude)
				{
					vector5 = _knockPending;
				}
				_knockPending -= vector5;
				_externalImpulse += vector5;
			}
			_externalImpulse = Vector3.Lerp(_externalImpulse, Vector3.zero, 6f * Time.deltaTime);
			bool flag6 = flag3 && _activeLadder.crouchDismount && _activeLadder.AtTop(_cc);
			float num7 = ((flag6 || (Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed)) ? 1f : 1.8f);
			if (Mathf.Abs(_cc.height - num7) > 0.01f)
			{
				if (num7 > _cc.height + 0.005f && !HasHeadroomForHeight(num7))
				{
					num7 = _cc.height;
				}
				_cc.height = (flag6 ? num7 : Mathf.Lerp(_cc.height, num7, 15f * Time.deltaTime));
				_cc.center = new Vector3(0f, _cc.height * 0.5f, 0f);
			}
			if (_pullActive)
			{
				_pullElapsed += Time.deltaTime;
				float num8 = Mathf.Clamp01(_pullElapsed / 0.2f);
				float t = num8 * num8 * (3f - 2f * num8);
				Vector3 vector6 = Vector3.Lerp(_pullStart, _pullTarget, t);
				vector6.y = _pullStart.y;
				_pullSpeed = (vector6 - base.transform.position) / Mathf.Max(Time.deltaTime, 0.0001f);
				_pullSpeed.y = 0f;
				vector3 = Vector3.zero;
				if (num8 >= 1f)
				{
					_pullActive = false;
					_pullSpeed = Vector3.zero;
				}
			}
			else
			{
				_pullSpeed = Vector3.zero;
			}
			Vector3 position = base.transform.position;
			MoveSplit(_cc, (vector3 + _verticalVelocity + _externalImpulse + _pullSpeed) * Time.deltaTime);
			_stuckDiagTimer -= Time.deltaTime;
			if (vector3.sqrMagnitude > 1f && !flag3 && _cc.isGrounded && _stuckDiagTimer <= 0f && Vector3.Distance(base.transform.position, position) < 0.005f)
			{
				_stuckDiagTimer = 2f;
				Vector3 vector7 = base.transform.position + Vector3.up * 0.9f;
				Vector3 normalized = vector3.normalized;
				int layerMask = ~LayerMask.GetMask("ViewModel");
				RaycastHit[] array2 = new RaycastHit[6];
				string text = ((Physics.CapsuleCastNonAlloc(vector7 - Vector3.up * 0.4f, vector7 + Vector3.up * 0.4f, _cc.radius, normalized, array2, 2f, layerMask, QueryTriggerInteraction.Ignore) == 0) ? "NONE" : (array2[0].collider.name + "@" + array2[0].distance.ToString("F2") + "m n=" + array2[0].normal.ToString("F1")));
				Debug.Log("[StuckDiag] pos=" + base.transform.position.ToString("F1") + " dir=" + normalized.ToString("F1") + " input=" + vector3.magnitude.ToString("F1") + " h=" + _cc.height.ToString("F1") + " blocker=" + text);
			}
			bool isGrounded = _cc.isGrounded;
			if (isGrounded && !flag4 && !flag3 && _fallTracking)
			{
				float num9 = _fallStartY - base.transform.position.y;
				_fallTracking = false;
				if (num9 > 4f)
				{
					if (_fallJumpBufferedUntil >= Time.time)
					{
						_fallJumpBufferedUntil = 0f;
						_verticalVelocity.y = num4 * num3;
						Debug.Log($"[FallDamage] 落差 {num9:0.0}m → 落地缓冲跳，免伤");
					}
					else
					{
						_pendingFallDrop = num9;
						_fallDamageResolveAt = Time.time + 0.15f;
					}
				}
			}
			if (!isGrounded && flag4 && !flag3)
			{
				_fallStartY = base.transform.position.y;
				_fallTracking = true;
			}
			float num10 = Mathf.Max(new Vector3(vector3.x, 0f, vector3.z).magnitude, new Vector3(_cc.velocity.x, 0f, _cc.velocity.z).magnitude);
			bool flag7 = input.SprintHeld && !flag && !IsZombieForm;
			if (_cc.isGrounded && num10 > 0.6f)
			{
				_footstepMeter += num10 * Time.deltaTime;
				float num11 = (IsZombieForm ? 1.8f : (flag ? 1.5f : (flag7 ? 2.6f : 2f)));
				if (_footstepMeter >= num11)
				{
					_footstepMeter = 0f;
					FpsSfx.PlayFootstep(flag, flag7, IsZombieForm);
				}
			}
			else
			{
				_footstepMeter = Mathf.Max(0f, _footstepMeter - Time.deltaTime * 2f);
			}
			if (_eyeHeightNode != null)
			{
				float t2 = Mathf.Clamp01((_cc.height - 1f) / 0.8f);
				float num12 = _camBaseEyeLocalY * Mathf.Lerp(0.5f, 1f, t2);
				Vector3 localPosition = _eyeHeightNode.localPosition;
				if (Mathf.Abs(localPosition.y - num12) > 0.005f)
				{
					localPosition.y = Mathf.Lerp(localPosition.y, num12, 15f * Time.deltaTime);
					_eyeHeightNode.localPosition = localPosition;
				}
			}
			_airDiagTimer -= Time.deltaTime;
			if (_airDiagTimer <= 0f)
			{
				_airDiagTimer = 1f;
				if (!_cc.isGrounded && !float.IsNaN(groundY) && base.transform.position.y > groundY + 2f)
				{
					int layerMask2 = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
					string arg = "none";
					if (Physics.Raycast(base.transform.position + Vector3.up * 0.2f, Vector3.down, out var hitInfo, 80f, layerMask2, QueryTriggerInteraction.Ignore))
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

		private bool HasHeadroomForHeight(float targetHeight)
		{
			Vector3 position = base.transform.position;
			float num = _cc.radius * 0.9f;
			Vector3 point = position + Vector3.up * (num + 0.05f);
			Vector3 point2 = position + Vector3.up * (targetHeight - num - 0.02f);
			if (point2.y <= point.y)
			{
				return true;
			}
			int num2 = Physics.OverlapCapsuleNonAlloc(point, point2, num, _occlusionBuf, ~LayerMask.GetMask("MinimapHidden", "ViewModel"), QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num2; i++)
			{
				Collider collider = _occlusionBuf[i];
				if (!(collider == null) && !collider.transform.IsChildOf(base.transform) && !(collider.gameObject == base.gameObject))
				{
					return false;
				}
			}
			return true;
		}

		private float HeadroomClampedJump(float desiredHeight, float desiredVelocity)
		{
			if (desiredVelocity <= 0f)
			{
				return 0f;
			}
			Vector3 position = base.transform.position;
			float num = position.y + _cc.height;
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			float num2 = desiredHeight;
			if (Physics.Raycast(new Vector3(position.x, num + 0.02f, position.z), Vector3.up, out var hitInfo, desiredHeight + 0.5f, layerMask, QueryTriggerInteraction.Ignore))
			{
				num2 = Mathf.Max(0f, hitInfo.distance - 0.06f);
			}
			if (num2 >= desiredHeight)
			{
				return desiredVelocity;
			}
			if (num2 <= 0.05f)
			{
				return 0f;
			}
			return Mathf.Sqrt(30f * num2);
		}

		private void UpdateLadder(Vector2 input, Vector3 forward)
		{
			if (_pullActive)
			{
				_activeLadder = null;
			}
			else
			{
				if (_activeLadder != null && _activeLadder.isActiveAndEnabled && _activeLadder.TryClimb(_cc, forward, attached: true, input.y))
				{
					return;
				}
				_activeLadder = null;
				if (Mathf.Abs(input.y) < 0.1f || Time.time < _slimeRootUntil)
				{
					return;
				}
				foreach (BspLadderVolume item in BspLadderVolume.Active)
				{
					if (item.TryClimb(_cc, forward, attached: false, input.y))
					{
						_activeLadder = item;
						break;
					}
				}
			}
		}

		private static void MoveSplit(CharacterController cc, Vector3 delta)
		{
			Physics.SyncTransforms();
			int num = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / 0.03f));
			Vector3 vector = delta / num;
			for (int i = 0; i < num; i++)
			{
				Vector3 position = cc.transform.position;
				if (!BotPerception.BodyStepBlocked(cc, position, position + vector))
				{
					cc.Move(vector);
					continue;
				}
				Vector3 horizontal = new Vector3(vector.x, 0f, vector.z);
				Vector3 vector2 = Vector3.up * vector.y;
				if (horizontal.sqrMagnitude > 0f)
				{
					Vector3 motion = BotPerception.SlideHorizontalStep(cc, position, horizontal);
					if (motion.sqrMagnitude > 0f)
					{
						cc.Move(motion);
					}
				}
				position = cc.transform.position;
				if (vector2.sqrMagnitude > 0f && !BotPerception.BodyStepBlocked(cc, position, position + vector2))
				{
					cc.Move(vector2);
				}
			}
		}

		private void HandleWeaponActions(FpsInput input)
		{
			if (_weapons == null)
			{
				return;
			}
			RefreshReserveAmmoBonus();
			if (IsZombieForm)
			{
				_adsActive = false;
				if (_zombieProxy != null)
				{
					_zombieProxy.transform.position = base.transform.position;
					_zombieProxy.TickProxySkills(Time.deltaTime);
					_zombieProxy.TickPassiveSkills(Time.deltaTime);
					_zombieProxy.TickTouchInfection();
					if (Keyboard.current != null && Keyboard.current.digit4Key.wasPressedThisFrame && !_zombieProxy.TryUseSkull(GetZombieSkullAimPoint()))
					{
						Debug.Log("[FpsPlayer] 兽颅不可用：" + _zombieProxy.LastSkullFail);
					}
				}
				HandleZombieClaw(input);
				return;
			}
			WeaponBase weaponBase = _weapons[_weaponIndex];
			if (weaponBase == null)
			{
				int num = FindAvailableSlot(_weaponIndex);
				if (num >= 0)
				{
					SwitchWeapon(num);
				}
				weaponBase = _weapons[_weaponIndex];
				if (weaponBase == null)
				{
					return;
				}
			}
			weaponBase.TickSkillEnergy(Time.deltaTime);
			if (weaponBase.HasSkill)
			{
				_adsActive = false;
				if (input.AdsPressed && !weaponBase.IsReloading && _switchCooldown <= 0f && Time.time >= _disarmUntil)
				{
					if (weaponBase.CanUseSkill)
					{
						ExecuteWeaponSkill(weaponBase);
					}
					else
					{
						Debug.Log($"[FpsWeapon] {weaponBase.Name} 技能能量不足 {weaponBase.SkillEnergy:0}/{weaponBase.SkillData.energyCost:0}");
					}
				}
			}
			if (!weaponBase.HasSkill && weaponBase.Kind == WeaponKind.Sniper && input.AdsPressed && !weaponBase.IsReloading)
			{
				CycleZoom();
			}
			bool flag = Time.time < _disarmUntil;
			if (_isGhostHunter)
			{
				_adsActive = false;
				if (_weaponIndex != 2)
				{
					SwitchWeapon(2);
				}
				HandleGhostHunterMelee(input, _weapons[2]);
				return;
			}
			bool flag2 = false;
			if (weaponBase.IsReloading && _prog != null && _prog.HasInstantReload)
			{
				weaponBase.FinishReloadInstant();
			}
			else
			{
				flag2 = weaponBase.TickReload(Time.deltaTime * ((_prog != null) ? _prog.GetReloadSpeedMul() : 1f));
			}
			TickReloadAnimationSpeed(weaponBase);
			if (flag2 && weaponBase.UsesShellReload && weaponBase.IsReloading)
			{
				RestartShellReloadAnimation(weaponBase);
			}
			_fireCooldown -= Time.deltaTime;
			_switchCooldown -= Time.deltaTime;
			if (input.ReloadPressed && !weaponBase.IsReloading && _switchCooldown <= 0f && weaponBase.TryStartReload())
			{
				if (_prog != null && _prog.HasInstantReload)
				{
					weaponBase.FinishReloadInstant();
				}
				else
				{
					StartReloadAnimation(weaponBase);
				}
			}
			Keyboard current = Keyboard.current;
			if (current != null)
			{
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
						CycleThrowable(forceShowHeldItem: true);
						if (_weapons == null || _weapons.Length <= 3 || _weapons[3] == null || _weapons[3].CurrentAmmo <= 0)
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
				_adsActive = false;
				HandleThrowCharge(input, weaponBase);
				return;
			}
			bool flag3 = weaponBase.IsReloading && weaponBase.CanFireWhileReloading;
			bool flag4 = (!weaponBase.IsReloading || flag3) && _switchCooldown <= 0f && _fireCooldown <= 0f && !flag;
			if (weaponBase.IsMelee)
			{
				_adsActive = false;
				_burstRemaining = 0;
				if (!_heavyMeleeCharging && flag4)
				{
					if (input.AdsPressed)
					{
						StartHeavyMelee(weaponBase);
					}
					else if (input.FirePressed && weaponBase.CanShoot)
					{
						FireOnce(weaponBase);
						_fireCooldown = 0.55f;
						PlayFireAnimation();
					}
				}
				return;
			}
			_adsActive = weaponBase.Data.enableADS && !weaponBase.HasSkill && weaponBase.Kind != WeaponKind.Sniper && !flag && _switchCooldown <= 0f && input.AdsHeld;
			FireMode fireMode = weaponBase.FireMode;
			if (fireMode == FireMode.Burst && input.FirePressed && _burstRemaining <= 0)
			{
				_burstRemaining = weaponBase.BurstCount;
			}
			bool flag5 = fireMode == FireMode.Burst && _burstRemaining > 0;
			bool flag6;
			if (!flag3)
			{
				flag6 = flag5 || fireMode switch
				{
					FireMode.SemiAuto => input.FirePressed, 
					FireMode.Burst => false, 
					_ => input.FireHeld, 
				};
			}
			else
			{
				flag6 = input.FirePressed;
				_burstRemaining = 0;
			}
			if (!(flag6 && flag4))
			{
				return;
			}
			if (!weaponBase.CanShoot)
			{
				_burstRemaining = 0;
				if (weaponBase.Kind != WeaponKind.Throwable && weaponBase.TryStartReload())
				{
					if (_prog != null && _prog.HasInstantReload)
					{
						weaponBase.FinishReloadInstant();
					}
					else
					{
						StartReloadAnimation(weaponBase);
					}
				}
				return;
			}
			if (weaponBase.IsReloading)
			{
				weaponBase.CancelReload();
			}
			FireOnce(weaponBase);
			if (flag5)
			{
				_burstRemaining = Mathf.Max(0, _burstRemaining - 1);
			}
			float num2 = ((_prog != null && !IsZombieForm && weaponBase.Kind != WeaponKind.Throwable) ? _prog.GetFireRateMul() : 1f);
			_fireCooldown = 1f / (Mathf.Max(weaponBase.FireRate, 0.01f) * num2);
			PlayFireAnimation();
			if (weaponBase.Kind == WeaponKind.Sniper && _zoomStep > 0)
			{
				_rescopeStep = _zoomStep;
				_zoomStep = 0;
				ApplyZoom();
				_rescopeAt = Time.time + 0.85f;
			}
			if (weaponBase.Kind != WeaponKind.Throwable && !_isHero && weaponBase.CurrentAmmo <= 0 && (weaponBase.InfiniteReserve || weaponBase.ReserveAmmo > 0) && !weaponBase.IsReloading && weaponBase.TryStartReload())
			{
				if (_prog != null && _prog.HasInstantReload)
				{
					weaponBase.FinishReloadInstant();
				}
				else
				{
					StartReloadAnimation(weaponBase);
				}
			}
		}

		private void RefreshReserveAmmoBonus()
		{
			if (_prog == null || _weapons == null)
			{
				return;
			}
			float reserveAmmoMul = _prog.GetReserveAmmoMul();
			bool hasInstantReload = _prog.HasInstantReload;
			for (int i = 0; i < _weapons.Length; i++)
			{
				WeaponBase weaponBase = _weapons[i];
				if (weaponBase != null)
				{
					weaponBase.ApplyReserveBonus(reserveAmmoMul);
					weaponBase.ApplyInfiniteMagazine(hasInstantReload);
				}
			}
		}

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
			_shotStaggered.Clear();
			if (weapon.FireSound != null)
			{
				FpsSfx.PlayCustom2D(weapon.FireSound);
			}
			else
			{
				FpsSfx.PlayWeaponFire(weapon, heavyMelee);
			}
			if (weapon.Data != null && weapon.Data.cameraShake != null && weapon.Data.cameraShake.duration > 0f && weapon.Data.cameraShake.magnitude > 0f)
			{
				_camShakeDuration = weapon.Data.cameraShake.duration;
				_camShakeRemaining = _camShakeDuration;
				_camShakeMagnitude = weapon.Data.cameraShake.magnitude;
			}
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
			if (_isGhostHunter && weapon.IsMelee)
			{
				num = (heavyMelee ? 4000f : 1000f);
			}
			bool lethalKill = false;
			float pierce = 0f;
			if (_prog != null)
			{
				if (!weapon.IsMelee && weapon.Kind != WeaponKind.Throwable)
				{
					num *= (1f + _prog.GetGunDamageMul(weapon.Kind)) * _prog.GetGlassCannonGunMultiplier();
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
				{
					num *= 1f + ((_prog != null) ? _prog.GetWeaponSwitchReward() : 0f);
				}
				_switchRewardUntil = 0f;
			}
			float range = (weapon.IsMelee ? weapon.MeleeRange : 200f);
			Transform transform = _camera.transform;
			int num2 = ((weapon.PelletCount <= 1) ? 1 : weapon.PelletCount);
			float effectiveSpreadDeg = GetEffectiveSpreadDeg(weapon, num2 > 1);
			float num3 = ((effectiveSpreadDeg > 0f) ? Mathf.Tan(effectiveSpreadDeg * (MathF.PI / 180f)) : 0f);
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
				if (weapon.IsProjectile)
				{
					WeaponProjectile.Launch(transform.position, dir, weapon, num, lethalKill, pierce, "你", this, heavyMelee);
				}
				else
				{
					num4 += ShootOneRay(weapon, transform.position, dir, range, num, lethalKill, pierce, ref hasSurface, ref bestSurfaceDist, ref surfacePoint, ref surfaceNormal, ref surfaceOnCharacter, heavyMelee);
				}
			}
			if (hasSurface)
			{
				BulletHolePool.Spawn(surfacePoint, surfaceNormal, surfaceOnCharacter);
				SpawnWeaponImpactEffect(weapon, surfacePoint, surfaceNormal);
			}
			if (_prog != null && num4 > 0f)
			{
				_prog.AddDamageXp(num4);
				_prog.AddEnergyDealt(num4);
			}
			if (!weapon.IsMelee)
			{
				float num5 = weapon.RecoilVertical;
				if (weapon.Kind == WeaponKind.Sniper && _zoomStep > 0)
				{
					num5 *= 0.8f;
				}
				float num6 = ((weapon.RecoilHorizontal > 0f) ? UnityEngine.Random.Range(0f - weapon.RecoilHorizontal, weapon.RecoilHorizontal) : 0f);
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
				if (weapon.MuzzleFlashPrefab != null)
				{
					SpawnTimedPrefab(weapon.MuzzleFlashPrefab, muzzleTip, transform.rotation, 0.25f);
				}
				else
				{
					MuzzleFxPool.Spawn(muzzleTip, transform.forward);
				}
				ShellEjectPool.Spawn(muzzleTip - transform.forward * 0.35f + transform.right * 0.06f, transform);
			}
			else if (playVisuals)
			{
				PlayMeleeAnimation(heavyMelee);
				PlayMeleeSwing(heavyMelee);
			}
		}

		private float GetEffectiveSpreadDeg(WeaponBase weapon, bool multiPellet)
		{
			if (weapon == null)
			{
				return 0f;
			}
			if (weapon.Data == null)
			{
				if (!multiPellet)
				{
					return 0f;
				}
				return weapon.SpreadDeg;
			}
			float num = ((multiPellet && weapon.SpreadDeg > 0f) ? weapon.SpreadDeg : 0f);
			float num2 = Mathf.Max(0f, weapon.Data.baseSpread);
			if (weapon.Data.moveSpread > 0f && _cc != null)
			{
				Vector3 velocity = _cc.velocity;
				velocity.y = 0f;
				if (velocity.sqrMagnitude > 0.25f)
				{
					num2 += Mathf.Max(0f, weapon.Data.moveSpread);
				}
			}
			if (num2 > num)
			{
				num = num2;
			}
			float num3 = ((_zoomStep > 0) ? 1f : _adsBlend);
			if (num3 > 0.0001f)
			{
				num *= Mathf.Lerp(1f, Mathf.Clamp01(weapon.Data.adsSpreadMultiplier), num3);
			}
			return num;
		}

		private void SpawnTimedPrefab(GameObject prefab, Vector3 pos, Quaternion rot, float lifetime)
		{
			if (!(prefab == null))
			{
				GameObject obj = UnityEngine.Object.Instantiate(prefab, pos, rot);
				if (lifetime > 0f)
				{
					UnityEngine.Object.Destroy(obj, lifetime);
				}
			}
		}

		internal void SpawnWeaponImpactEffect(WeaponBase weapon, Vector3 point, Vector3 normal)
		{
			if (weapon != null)
			{
				GameObject gameObject = weapon.HitEffectPrefab;
				if (gameObject == null && weapon.Data != null && weapon.Data.bulletEffect != null)
				{
					gameObject = weapon.Data.bulletEffect.impactEffect;
				}
				if (!(gameObject == null))
				{
					float b = ((weapon.Data != null && weapon.Data.bulletEffect != null) ? weapon.Data.bulletEffect.impactEffectLifetime : 2f);
					Quaternion rot = Quaternion.LookRotation((normal.sqrMagnitude > 0.001f) ? normal : Vector3.up);
					SpawnTimedPrefab(gameObject, point, rot, Mathf.Max(0.1f, b));
				}
			}
		}

		internal void OnProjectileHitZombie(ZombieEnemy zombie, float dmg, bool lethalKill)
		{
			if (!(zombie == null))
			{
				if (_prog != null && dmg > 0f)
				{
					_prog.AddDamageXp(dmg);
					_prog.AddEnergyDealt(dmg);
				}
				if (_match != null && zombie.IsDead)
				{
					_match.OnPlayerKill();
				}
				if (!IsZombieForm)
				{
					(_match as BiochemicalZMatch)?.MarkHuntingHit(this, zombie);
				}
				if (lethalKill && _prog != null)
				{
					_prog.TryConsumeActive(MutationEffect.LethalEdge);
				}
			}
		}

		private void ExecuteWeaponSkill(WeaponBase weapon)
		{
			if (weapon == null || !weapon.HasSkill)
			{
				return;
			}
			WeaponSkillData skillData = weapon.SkillData;
			if (!weapon.ConsumeSkillEnergy())
			{
				return;
			}
			_lastCombatTime = Time.time;
			Vector3 vector = ((_camera != null) ? _camera.transform.position : (base.transform.position + Vector3.up * 1.6f));
			Vector3 vector2 = ((_camera != null) ? _camera.transform.forward : base.transform.forward);
			Vector3 vector3 = vector + vector2 * Mathf.Min(Mathf.Max(1f, skillData.skillRange), 15f);
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			if (Physics.Raycast(vector, vector2, out var hitInfo, Mathf.Max(1f, skillData.skillRange), layerMask, QueryTriggerInteraction.Collide) && !hitInfo.collider.transform.IsChildOf(base.transform) && hitInfo.collider.GetComponentInParent<MercAIController>() == null)
			{
				vector3 = hitInfo.point;
			}
			if (skillData.skillSound != null)
			{
				FpsSfx.PlayCustom3D(skillData.skillSound, vector3);
			}
			float num = Mathf.Max(0.2f, skillData.skillDuration);
			if (skillData.skillVfxPrefab != null)
			{
				SpawnTimedPrefab(skillData.skillVfxPrefab, vector3, Quaternion.LookRotation(vector2), num);
			}
			else if (skillData.skillVFX != null)
			{
				ParticleSystem particleSystem = UnityEngine.Object.Instantiate(skillData.skillVFX, vector3, Quaternion.LookRotation(vector2));
				if (particleSystem != null)
				{
					UnityEngine.Object.Destroy(particleSystem.gameObject, num);
				}
			}
			else
			{
				ZombieFx.Explosion(vector3, Mathf.Max(0.6f, skillData.skillRadius * 0.3f));
			}
			float num2 = Mathf.Max(0.5f, skillData.skillRadius);
			IReadOnlyList<ZombieEnemy> readOnlyList = ((_match != null) ? _match.Zombies : null);
			int num3 = 0;
			if (readOnlyList != null)
			{
				for (int num4 = readOnlyList.Count - 1; num4 >= 0; num4--)
				{
					ZombieEnemy zombieEnemy = readOnlyList[num4];
					if (!(zombieEnemy == null) && !zombieEnemy.IsDead && !zombieEnemy.IsSpawnInvulnerable)
					{
						float num5 = Vector3.Distance(vector3, zombieEnemy.transform.position);
						if (!(num5 > num2))
						{
							num3++;
							float t = Mathf.Clamp01(num5 / Mathf.Max(0.01f, num2));
							float num6 = skillData.skillDamage * Mathf.Lerp(1f, Mathf.Clamp01(skillData.skillEdgeDamageMultiplier), t);
							Vector3 hitPoint = zombieEnemy.transform.position + Vector3.up;
							if (num6 > 0f)
							{
								float hpValue = zombieEnemy.HpValue;
								zombieEnemy.TakeDamage(num6, hitPoint, fromMelee: false, 0f, WeaponKind.Throwable, "你", headshot: false, applyStagger: true, fromLocalPlayer: true, isDot: false, (!IsZombieForm) ? this : null);
								if (!IsZombieForm && zombieEnemy.HpValue < hpValue)
								{
									(_match as BiochemicalZMatch)?.MarkHuntingHit(this, zombieEnemy);
								}
								if (_match != null && zombieEnemy.IsDead)
								{
									_match.OnPlayerKill();
								}
								if (_prog != null)
								{
									_prog.AddDamageXp(num6);
									_prog.AddEnergyDealt(num6);
								}
							}
							if (skillData.knockbackType != 0)
							{
								IKnockbackReceiver knockbackReceiver = zombieEnemy;
								if (knockbackReceiver != null)
								{
									Vector3 vector4 = zombieEnemy.transform.position - vector3;
									vector4.y = 0f;
									if (vector4.sqrMagnitude < 0.001f)
									{
										vector4 = vector2;
									}
									float force = skillData.knockbackForce * (zombieEnemy.IsHopping ? Mathf.Max(1f, skillData.airBorneMultiplier) : 1f);
									knockbackReceiver.ApplyKnockback(skillData.knockbackType, vector4.normalized, force, skillData.hitStopDuration);
								}
							}
						}
					}
				}
			}
			Debug.Log($"[FpsWeapon] {weapon.Name} 释放武器技能「{skillData.skillName}」 center={vector3:0.0} radius={num2:0.0} 命中={num3}");
		}

		private void StartHeavyMelee(WeaponBase weapon)
		{
			_heavyMeleeCharging = true;
			StartCoroutine(HeavyMeleeRoutine(weapon));
		}

		private IEnumerator HeavyMeleeRoutine(WeaponBase weapon)
		{
			int weaponIdx = _weaponIndex;
			PlayMeleeAnimation(heavy: true);
			PlayMeleeSwing(heavy: true);
			yield return new WaitForSeconds(0.45f);
			if (_dead || IsZombieForm || _weapons == null || _weaponIndex != weaponIdx || _weapons[weaponIdx] != weapon || weapon.IsReloading || Time.time < _disarmUntil)
			{
				_heavyMeleeCharging = false;
				_fireCooldown = Mathf.Max(_fireCooldown, 0.3f);
			}
			else
			{
				FireOnce(weapon, heavyMelee: true, playVisuals: false);
				_fireCooldown = 0.9f;
				_heavyMeleeCharging = false;
			}
		}

		private float ShootOneRay(WeaponBase weapon, Vector3 origin, Vector3 dir, float range, float dmg, bool lethalKill, float pierce, ref bool hasSurface, ref float bestSurfaceDist, ref Vector3 surfacePoint, ref Vector3 surfaceNormal, ref bool surfaceOnCharacter, bool heavyMelee = false)
		{
			int num = Physics.RaycastNonAlloc(origin, dir, _shotBuf, range);
			float num2 = float.MaxValue;
			RaycastHit raycastHit = default(RaycastHit);
			bool flag = false;
			for (int i = 0; i < num; i++)
			{
				RaycastHit raycastHit2 = _shotBuf[i];
				if (!raycastHit2.collider.isTrigger && !raycastHit2.collider.transform.IsChildOf(base.transform) && !(raycastHit2.collider.GetComponentInParent<MercAIController>() != null) && raycastHit2.collider.GetComponentInParent<IDamageable>() == null && raycastHit2.distance < num2)
				{
					num2 = raycastHit2.distance;
					raycastHit = raycastHit2;
					flag = true;
				}
			}
			float num3 = float.MaxValue;
			IDamageable damageable = null;
			Vector3 vector = origin + dir * range;
			Vector3 vector2 = -dir;
			for (int j = 0; j < num; j++)
			{
				RaycastHit raycastHit3 = _shotBuf[j];
				if (!raycastHit3.collider.isTrigger && !raycastHit3.collider.transform.IsChildOf(base.transform) && !(raycastHit3.collider.GetComponentInParent<MercAIController>() != null))
				{
					IDamageable componentInParent = raycastHit3.collider.GetComponentInParent<IDamageable>();
					if (componentInParent != null && !componentInParent.IsDead && !(raycastHit3.distance >= num2 - 0.01f) && raycastHit3.distance < num3)
					{
						num3 = raycastHit3.distance;
						damageable = componentInParent;
						vector = raycastHit3.point;
						vector2 = raycastHit3.normal;
					}
				}
			}
			bool headshot = false;
			ZombieEnemy.HitZone zone = ZombieEnemy.HitZone.Limb;
			if (!weapon.IsMelee)
			{
				float num4 = Mathf.Min(range, num2 - 0.01f);
				ZombieEnemy zombieEnemy = damageable as ZombieEnemy;
				if ((object)zombieEnemy != null && zombieEnemy.TryRaycastHitZone(origin, dir, num4, out var distance, out zone) && zone == ZombieEnemy.HitZone.Head)
				{
					headshot = true;
					vector = origin + dir * distance;
					vector2 = -dir;
				}
				IReadOnlyList<ZombieEnemy> readOnlyList = _match?.Zombies;
				int num5 = 0;
				while (readOnlyList != null && num5 < readOnlyList.Count)
				{
					ZombieEnemy zombieEnemy2 = readOnlyList[num5];
					if (!(zombieEnemy2 == null) && zombieEnemy2 != damageable && zombieEnemy2.TryRaycastHead(origin, dir, Mathf.Min(num4, num3), out var distance2))
					{
						num3 = distance2;
						damageable = zombieEnemy2;
						vector = origin + dir * distance2;
						vector2 = -dir;
						headshot = true;
						zone = ZombieEnemy.HitZone.Head;
					}
					num5++;
				}
			}
			if (!weapon.IsMelee)
			{
				if (damageable != null && num3 < bestSurfaceDist)
				{
					bestSurfaceDist = num3;
					hasSurface = true;
					surfacePoint = vector;
					surfaceNormal = vector2;
					surfaceOnCharacter = true;
				}
				else if (flag && num2 < bestSurfaceDist)
				{
					bestSurfaceDist = num2;
					hasSurface = true;
					surfacePoint = raycastHit.point;
					surfaceNormal = raycastHit.normal;
					surfaceOnCharacter = false;
				}
			}
			if (damageable == null)
			{
				return 0f;
			}
			if (_match != null && !_match.DamageAllowed)
			{
				return 0f;
			}
			float num6 = dmg * weapon.FalloffMul(num3);
			ZombieEnemy zombieEnemy3 = damageable as ZombieEnemy;
			if (zombieEnemy3 != null && zombieEnemy3.IsSpawnInvulnerable)
			{
				return 0f;
			}
			if (_prog != null && weapon.Kind != WeaponKind.Throwable)
			{
				Component component = damageable as Component;
				if ((object)component != null)
				{
					num6 *= _prog.GetFrontAssaultMultiplier(component.transform, base.transform.position);
				}
			}
			if ((object)zombieEnemy3 != null)
			{
				bool flag2 = !_shotStaggered.Contains(zombieEnemy3);
				if (flag2)
				{
					_shotStaggered.Add(zombieEnemy3);
				}
				float hpValue = zombieEnemy3.HpValue;
				zombieEnemy3.TakeDamage(num6, vector, weapon.IsMelee || lethalKill, pierce, weapon.Kind, "你", headshot, flag2, fromLocalPlayer: true, isDot: false, (!IsZombieForm) ? this : null, zone, weapon.Data, (weapon.IsMelee && heavyMelee) ? 3.6f : 1f);
				if (!IsZombieForm && zombieEnemy3.HpValue < hpValue)
				{
					(_match as BiochemicalZMatch)?.MarkHuntingHit(this, zombieEnemy3);
				}
				if (lethalKill && _prog != null)
				{
					_prog.TryConsumeActive(MutationEffect.LethalEdge);
				}
				if (weapon.IsMelee && _prog != null)
				{
					float num7 = _prog.GetMeleeKnockback();
					if (num7 <= 0f && _prog.HasMeleeHeavy)
					{
						num7 = 6f;
					}
					if (flag2 && num7 > 0f)
					{
						zombieEnemy3.ApplySkillStagger();
					}
					if (flag2 && num7 > 0f)
					{
						Vector3 dir2 = zombieEnemy3.transform.position - base.transform.position;
						zombieEnemy3.AddKnockback(dir2, num7 * (heavyMelee ? 2f : 1f));
					}
				}
			}
			else
			{
				damageable.TakeDamage(num6, vector);
			}
			if (_match != null && damageable.IsDead)
			{
				_match.OnPlayerKill();
			}
			return num6;
		}

		private void SwitchWeapon(int index)
		{
			if (_weapons == null || index < 0 || index >= _weapons.Length || index == _weaponIndex || (index != 3 && _weapons[index] == null))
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
				if (_viewmodels[3] == null || !_builtThrowableKindKnown || _builtThrowableKind != _weapons[3].ThrowKind)
				{
					RebuildThrowableViewmodel();
				}
				if (_throwHeldRestore != null)
				{
					StopCoroutine(_throwHeldRestore);
					_throwHeldRestore = null;
				}
				if (_throwHeldItem != null)
				{
					_throwHeldItem.SetActive(value: true);
				}
			}
			_throwChargeStart = -1f;
			RestoreThrowVm();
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
			FpsSfx.PlayWeaponSwitch();
			if (weaponBase != null && weaponBase.IsReloading)
			{
				weaponBase.IsReloading = false;
				weaponBase.ReloadTimer = 0f;
			}
			_lastWeaponIndex = _weaponIndex;
			_weaponIndex = index;
			if (!IsZombieForm && ((_lastWeaponIndex == 0 && index == 1) || (_lastWeaponIndex == 1 && index == 0)) && _weapons[_lastWeaponIndex] != null && _weapons[index] != null && Time.time >= _switchRewardReadyAt && (_match == null || _match.DamageAllowed) && _prog != null && _prog.GetWeaponSwitchReward() > 0f)
			{
				_switchRewardUntil = Time.time + 3f;
				_switchRewardReadyAt = Time.time + 5f;
			}
			_zoomStep = 0;
			_adsActive = false;
			_adsBlend = 0f;
			_burstRemaining = 0;
			ApplyZoom();
			ApplyWeaponVisual();
		}

		private void CycleZoom()
		{
			_zoomStep = (_zoomStep + 1) % ZoomMuls.Length;
			_rescopeAt = -1f;
			ApplyZoom();
			Debug.Log($"[FpsPlayer] AWP 瞄准镜 ×{ZoomMul}");
		}

		private void ApplyZoom()
		{
			if (_camera == null)
			{
				return;
			}
			float fieldOfView = _baseFov;
			if (_zoomStep > 0)
			{
				fieldOfView = Mathf.Clamp(_baseFov / ZoomMul, 8f, 80f);
			}
			else if (_adsBlend > 0.0001f)
			{
				WeaponBase currentWeapon = CurrentWeapon;
				if (currentWeapon != null && currentWeapon.Data != null)
				{
					float b = Mathf.Clamp(currentWeapon.Data.adsFOV, 8f, 80f);
					fieldOfView = Mathf.Lerp(_baseFov, b, Mathf.Clamp01(_adsBlend));
				}
			}
			_camera.fieldOfView = fieldOfView;
			bool flag = _zoomStep > 0 && !IsZombieForm && !_dead;
			if (_weaponCamera != null)
			{
				_weaponCamera.enabled = !flag;
			}
			SniperScopeOverlay.SetVisible(flag);
		}

		private void UpdateAdsBlend(float dt)
		{
			if (_camera == null)
			{
				return;
			}
			WeaponBase currentWeapon = CurrentWeapon;
			float num = 0.2f;
			if (currentWeapon != null && currentWeapon.Data != null)
			{
				num = Mathf.Max(0.01f, currentWeapon.Data.adsTime);
			}
			_adsBlend = Mathf.MoveTowards(_adsBlend, _adsActive ? 1f : 0f, dt / num);
			if (_zoomStep <= 0)
			{
				float fieldOfView = _baseFov;
				if (_adsBlend > 0.0001f && currentWeapon != null && currentWeapon.Data != null)
				{
					float b = Mathf.Clamp(currentWeapon.Data.adsFOV, 8f, 80f);
					fieldOfView = Mathf.Lerp(_baseFov, b, Mathf.Clamp01(_adsBlend));
				}
				_camera.fieldOfView = fieldOfView;
			}
		}

		private void CycleThrowable(bool forceShowHeldItem = false)
		{
			if (_throwables == null || _throwables.Count == 0)
			{
				return;
			}
			int throwableIndex = _throwableIndex;
			bool flag = false;
			for (int i = 1; i <= _throwables.Count; i++)
			{
				int num = (throwableIndex + i) % _throwables.Count;
				if (_throwables[num].CurrentAmmo > 0)
				{
					EquipThrowable(num);
					flag = true;
					break;
				}
			}
			if (!flag && (_weapons == null || _weapons.Length < 4 || _weapons[3] == null || _weapons[3].CurrentAmmo <= 0))
			{
				for (int j = 0; j < _throwables.Count; j++)
				{
					if (_throwables[j].CurrentAmmo > 0)
					{
						EquipThrowable(j);
						flag = true;
						break;
					}
				}
			}
			if (!flag && _weapons != null && _weapons.Length > 3 && _weapons[3] != null && _weapons[3].CurrentAmmo > 0 && (_viewmodels == null || _viewmodels[3] == null || !_builtThrowableKindKnown || _builtThrowableKind != _weapons[3].ThrowKind))
			{
				RebuildThrowableViewmodel();
			}
			if (forceShowHeldItem)
			{
				if (_throwHeldRestore != null)
				{
					StopCoroutine(_throwHeldRestore);
					_throwHeldRestore = null;
				}
				if (_throwHeldItem != null)
				{
					_throwHeldItem.SetActive(value: true);
				}
				if (_weaponIndex == 3)
				{
					ApplyWeaponVisual();
				}
			}
		}

		private void EquipThrowable(int inventoryIndex)
		{
			if (_throwables == null || inventoryIndex < 0 || inventoryIndex >= _throwables.Count)
			{
				return;
			}
			WeaponBase weaponBase = _throwables[inventoryIndex];
			if (weaponBase != null && weaponBase.CurrentAmmo > 0)
			{
				_throwableIndex = inventoryIndex;
				_weapons[3] = weaponBase;
				if (_weaponIndex == 3)
				{
					FpsSfx.PlayWeaponSwitch();
					RebuildThrowableViewmodel();
				}
				Debug.Log($"[FpsPlayer] 投掷装备切换 → {_weapons[3].Name} ×{_weapons[3].CurrentAmmo}");
			}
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
				for (int j = 0; j < componentsInChildren2.Length; j++)
				{
					UnityEngine.Object.Destroy(componentsInChildren2[j].gameObject);
				}
				Collider[] componentsInChildren3 = gameObject2.GetComponentsInChildren<Collider>(includeInactive: true);
				for (int k = 0; k < componentsInChildren3.Length; k++)
				{
					UnityEngine.Object.Destroy(componentsInChildren3[k]);
				}
				Rigidbody[] componentsInChildren4 = gameObject2.GetComponentsInChildren<Rigidbody>(includeInactive: true);
				for (int l = 0; l < componentsInChildren4.Length; l++)
				{
					UnityEngine.Object.Destroy(componentsInChildren4[l]);
				}
				Animator[] componentsInChildren5 = gameObject2.GetComponentsInChildren<Animator>(includeInactive: true);
				for (int m = 0; m < componentsInChildren5.Length; m++)
				{
					UnityEngine.Object.Destroy(componentsInChildren5[m]);
				}
				Renderer[] componentsInChildren6 = gameObject2.GetComponentsInChildren<Renderer>(includeInactive: true);
				foreach (Renderer renderer in componentsInChildren6)
				{
					if (renderer == null)
					{
						continue;
					}
					SkinnedMeshRenderer skinnedMeshRenderer = renderer as SkinnedMeshRenderer;
					if ((object)skinnedMeshRenderer != null)
					{
						skinnedMeshRenderer.updateWhenOffscreen = true;
					}
					Material[] sharedMaterials = renderer.sharedMaterials;
					bool flag = false;
					string[] array = new string[5] { "Flame", "SmokePuff", "Sparks", "Glow", "Trail" };
					Material[] array2 = sharedMaterials;
					foreach (Material material in array2)
					{
						if (material == null)
						{
							continue;
						}
						string[] array3 = array;
						foreach (string value in array3)
						{
							if (material.name.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0)
							{
								flag = true;
								break;
							}
						}
						if (flag)
						{
							break;
						}
					}
					if (flag)
					{
						UnityEngine.Object.Destroy(renderer.gameObject);
					}
				}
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
			Material material2 = new Material(Shader.Find(text))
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
				component.material = material2;
			}
			Collider[] componentsInChildren7 = gameObject3.GetComponentsInChildren<Collider>();
			for (int num3 = 0; num3 < componentsInChildren7.Length; num3++)
			{
				UnityEngine.Object.Destroy(componentsInChildren7[num3]);
			}
			return gameObject3;
		}

		private static GameObject FlattenPrefabModel(GameObject prefabInstance)
		{
			Transform transform = prefabInstance.transform;
			transform.localPosition = Vector3.zero;
			transform.localRotation = Quaternion.identity;
			transform.localScale = Vector3.one;
			List<(Mesh, Material[])> list = new List<(Mesh, Material[])>();
			Renderer[] componentsInChildren = transform.GetComponentsInChildren<Renderer>(includeInactive: true);
			foreach (Renderer renderer in componentsInChildren)
			{
				if (renderer == null)
				{
					continue;
				}
				Mesh mesh = null;
				if (renderer is MeshRenderer)
				{
					MeshFilter component = renderer.GetComponent<MeshFilter>();
					if (component != null && component.sharedMesh != null)
					{
						mesh = UnityEngine.Object.Instantiate(component.sharedMesh);
						Matrix4x4 matrix4x = transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
						Vector3[] vertices = mesh.vertices;
						for (int j = 0; j < vertices.Length; j++)
						{
							vertices[j] = matrix4x.MultiplyPoint(vertices[j]);
						}
						mesh.vertices = vertices;
						mesh.RecalculateBounds();
					}
				}
				else
				{
					SkinnedMeshRenderer skinnedMeshRenderer = renderer as SkinnedMeshRenderer;
					if ((object)skinnedMeshRenderer != null && skinnedMeshRenderer.sharedMesh != null)
					{
						mesh = new Mesh();
						skinnedMeshRenderer.BakeMesh(mesh, useScale: false);
						Transform transform2 = ((skinnedMeshRenderer.rootBone != null) ? skinnedMeshRenderer.rootBone : skinnedMeshRenderer.transform);
						Matrix4x4 matrix4x2 = transform.worldToLocalMatrix * transform2.localToWorldMatrix;
						Vector3[] vertices2 = mesh.vertices;
						for (int k = 0; k < vertices2.Length; k++)
						{
							vertices2[k] = matrix4x2.MultiplyPoint(vertices2[k]);
						}
						mesh.vertices = vertices2;
						mesh.RecalculateBounds();
					}
				}
				if (mesh != null)
				{
					list.Add((mesh, renderer.sharedMaterials));
				}
			}
			for (int num = transform.childCount - 1; num >= 0; num--)
			{
				UnityEngine.Object.Destroy(transform.GetChild(num).gameObject);
			}
			foreach (var item3 in list)
			{
				Mesh item = item3.Item1;
				Material[] item2 = item3.Item2;
				GameObject obj = new GameObject("FlatMesh");
				obj.transform.SetParent(transform, worldPositionStays: false);
				obj.transform.localPosition = Vector3.zero;
				obj.transform.localRotation = Quaternion.identity;
				obj.transform.localScale = Vector3.one;
				obj.AddComponent<MeshFilter>().sharedMesh = item;
				obj.AddComponent<MeshRenderer>().sharedMaterials = item2;
			}
			Debug.Log($"[FpsPlayer] FlattenPrefabModel: {prefabInstance.name} 保留 {list.Count} 个渲染器，子节点已清除");
			return prefabInstance;
		}

		private bool NormalizeThrowableInHand(GameObject model, Transform bone, float targetWorldSize)
		{
			Bounds spaceBounds = GetSpaceBounds(model, bone);
			float num = Mathf.Max(spaceBounds.size.x, Mathf.Max(spaceBounds.size.y, spaceBounds.size.z));
			Debug.Log($"[FpsPlayer] 持械归一前: {model.name} 骨='{bone.name}' 骨空间size={num:0.000} center={spaceBounds.center:0.000}");
			if (num < 1E-05f)
			{
				Debug.LogError("[FpsPlayer] 归一前尺寸为零！" + model.name + " 没有有效渲染器");
				return false;
			}
			Vector3 lossyScale = bone.lossyScale;
			float num2 = Mathf.Max(Mathf.Max(Mathf.Abs(lossyScale.x), Mathf.Abs(lossyScale.y)), Mathf.Abs(lossyScale.z));
			if (num2 < 0.0001f)
			{
				num2 = 0.0001f;
			}
			float num3 = targetWorldSize / num2;
			for (int i = 0; i < 6; i++)
			{
				spaceBounds = GetSpaceBounds(model, bone);
				num = Mathf.Max(spaceBounds.size.x, Mathf.Max(spaceBounds.size.y, spaceBounds.size.z));
				if (num < 1E-05f)
				{
					return false;
				}
				float num4 = num3 / num;
				if (Mathf.Abs(num4 - 1f) < 0.02f)
				{
					break;
				}
				model.transform.localScale *= num4;
			}
			spaceBounds = GetSpaceBounds(model, bone);
			num = Mathf.Max(spaceBounds.size.x, Mathf.Max(spaceBounds.size.y, spaceBounds.size.z));
			if (num < 1E-05f)
			{
				return false;
			}
			float num5 = num / Mathf.Max(1E-05f, num3);
			if (num5 < 0.33f || num5 > 3f)
			{
				Debug.LogWarning($"[FpsPlayer] 持械归一失败 size={num:0.000} target={num3:0.000} ratio={num5:0.00}");
				return false;
			}
			model.transform.localPosition -= spaceBounds.center;
			Debug.Log($"[FpsPlayer] 持械归一后: {model.name} 骨空间size={num:0.000} " + $"(骨缩放×{num2:0.000} → 世界≈{targetWorldSize:0.00}m)");
			return true;
		}

		private static bool TryGetThinAxis(GameObject model, out Vector3 thinLocalDir, bool forceLongestAxis)
		{
			thinLocalDir = Vector3.up;
			List<Vector3> list = new List<Vector3>(2048);
			MeshFilter[] componentsInChildren = model.GetComponentsInChildren<MeshFilter>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				Mesh sharedMesh = componentsInChildren[i].sharedMesh;
				if (!(sharedMesh == null) && sharedMesh.isReadable)
				{
					try
					{
						list.AddRange(sharedMesh.vertices);
					}
					catch
					{
					}
				}
			}
			SkinnedMeshRenderer[] componentsInChildren2 = model.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
			for (int i = 0; i < componentsInChildren2.Length; i++)
			{
				Mesh sharedMesh2 = componentsInChildren2[i].sharedMesh;
				if (!(sharedMesh2 == null) && sharedMesh2.isReadable)
				{
					try
					{
						list.AddRange(sharedMesh2.vertices);
					}
					catch
					{
					}
				}
			}
			if (list.Count < 32)
			{
				if (!forceLongestAxis)
				{
					return false;
				}
				thinLocalDir = Vector3.up;
				return true;
			}
			Bounds bounds = new Bounds(list[0], Vector3.zero);
			foreach (Vector3 item in list)
			{
				bounds.Encapsulate(item);
			}
			Vector3 size = bounds.size;
			int index = 0;
			if (size.y > size[index])
			{
				index = 1;
			}
			if (size.z > size[index])
			{
				index = 2;
			}
			float num = size[index] * 0.5f;
			if (num < 0.0001f)
			{
				return false;
			}
			Vector3 zero = Vector3.zero;
			zero[index] = 1f;
			Vector3 center = bounds.center;
			float num2 = num * 0.5f;
			float num3 = 0f;
			float num4 = 0f;
			float num5 = 0f;
			float num6 = 0f;
			int num7 = 0;
			int num8 = 0;
			foreach (Vector3 item2 in list)
			{
				Vector3 vector = item2 - center;
				float num9 = Vector3.Dot(vector, zero);
				if (num9 > num2)
				{
					num3 += (vector - zero * num9).magnitude;
					num5 += item2.y;
					num7++;
				}
				else if (num9 < 0f - num2)
				{
					num4 += (vector - zero * num9).magnitude;
					num6 += item2.y;
					num8++;
				}
			}
			if (num7 < 8 || num8 < 8)
			{
				return false;
			}
			float num10 = num3 / (float)num7;
			float num11 = num4 / (float)num8;
			if (Mathf.Max(num10, num11) / Mathf.Max(1E-05f, Mathf.Min(num10, num11)) < 1.08f)
			{
				if (!forceLongestAxis)
				{
					return false;
				}
				thinLocalDir = ((num5 / (float)num7 >= num6 / (float)num8) ? zero : (-zero));
				return true;
			}
			thinLocalDir = ((num11 < num10) ? (-zero) : zero);
			return true;
		}

		private void ApplyThrowableGrip(GameObject model, ThrowableKind kind, float heldWorldSize)
		{
			Transform parent = model.transform.parent;
			if (parent == null)
			{
				return;
			}
			bool forceLongestAxis = kind == ThrowableKind.Frag || kind == ThrowableKind.Molotov;
			if (TryGetThinAxis(model, out var thinLocalDir, forceLongestAxis))
			{
				_throwThinLocal = thinLocalDir;
			}
			Vector3 throwPerpLocal = Vector3.right;
			float num = 2f;
			Vector3[] array = new Vector3[3]
			{
				Vector3.right,
				Vector3.up,
				Vector3.forward
			};
			foreach (Vector3 vector in array)
			{
				float num2 = Mathf.Abs(Vector3.Dot(_throwThinLocal, vector));
				if (num2 < num)
				{
					num = num2;
					throwPerpLocal = vector;
				}
			}
			_throwPerpLocal = throwPerpLocal;
			float num3 = ((kind != ThrowableKind.Molotov) ? 0.3f : 0.01f);
			float num4 = num3;
			_throwBone = parent;
			_throwLiftWorld = heldWorldSize * num4;
			model.transform.localPosition += new Vector3(-0.16f, 0.26f, -0.005f);
			model.transform.localPosition += Vector3.up * _throwLiftWorld / Mathf.Max(0.0001f, parent.lossyScale.y);
			Debug.Log($"[FpsPlayer] 投掷物握持注册: {kind} thin={_throwThinLocal:0.00} perp={_throwPerpLocal:0.00} " + $"lift={_throwLiftWorld * 100f:0.0}cm（每帧世界对齐：细端→相机up）");
		}

		private static void SplitHandsMeshKeepSide(GameObject rig, bool keepRight)
		{
			Renderer[] componentsInChildren = rig.GetComponentsInChildren<Renderer>(includeInactive: true);
			foreach (Renderer renderer in componentsInChildren)
			{
				if (renderer.name != "hands")
				{
					continue;
				}
				SkinnedMeshRenderer skinnedMeshRenderer = renderer as SkinnedMeshRenderer;
				if ((object)skinnedMeshRenderer == null || skinnedMeshRenderer.sharedMesh == null)
				{
					continue;
				}
				Mesh sharedMesh = skinnedMeshRenderer.sharedMesh;
				Transform[] bones = skinnedMeshRenderer.bones;
				int[] array = new int[bones.Length];
				for (int j = 0; j < bones.Length; j++)
				{
					string text = ((bones[j] != null) ? bones[j].name : "");
					bool flag = text.Contains("_L_") && !text.Contains("Right");
					array[j] = ((!flag) ? 1 : (-1));
				}
				BoneWeight[] boneWeights = sharedMesh.boneWeights;
				sbyte[] array2 = new sbyte[boneWeights.Length];
				for (int k = 0; k < boneWeights.Length; k++)
				{
					float num = 0f;
					float num2 = 0f;
					BoneWeight boneWeight = boneWeights[k];
					int[] array3 = new int[4] { boneWeight.boneIndex0, boneWeight.boneIndex1, boneWeight.boneIndex2, boneWeight.boneIndex3 };
					float[] array4 = new float[4] { boneWeight.weight0, boneWeight.weight1, boneWeight.weight2, boneWeight.weight3 };
					for (int l = 0; l < 4; l++)
					{
						if (!(array4[l] <= 0f) && array3[l] < array.Length)
						{
							if (array[array3[l]] < 0)
							{
								num += array4[l];
							}
							else
							{
								num2 += array4[l];
							}
						}
					}
					array2[k] = (sbyte)((!(num > num2)) ? 1 : (-1));
				}
				int subMeshCount = sharedMesh.subMeshCount;
				List<int>[] array5 = new List<int>[subMeshCount];
				int num3 = 0;
				int num4 = 0;
				for (int m = 0; m < subMeshCount; m++)
				{
					int[] triangles = sharedMesh.GetTriangles(m);
					List<int> list = new List<int>(triangles.Length);
					for (int n = 0; n < triangles.Length; n += 3)
					{
						int num5 = array2[triangles[n]] + array2[triangles[n + 1]] + array2[triangles[n + 2]];
						num4++;
						bool flag2 = num5 < 0;
						if (keepRight ? (!flag2) : flag2)
						{
							list.Add(triangles[n]);
							list.Add(triangles[n + 1]);
							list.Add(triangles[n + 2]);
							num3++;
						}
					}
					array5[m] = list;
				}
				Mesh mesh = new Mesh
				{
					name = sharedMesh.name + (keepRight ? "_R" : "_L")
				};
				mesh.vertices = sharedMesh.vertices;
				mesh.normals = sharedMesh.normals;
				mesh.tangents = sharedMesh.tangents;
				mesh.uv = sharedMesh.uv;
				mesh.uv2 = sharedMesh.uv2;
				mesh.boneWeights = boneWeights;
				mesh.bindposes = sharedMesh.bindposes;
				mesh.subMeshCount = subMeshCount;
				for (int num6 = 0; num6 < subMeshCount; num6++)
				{
					mesh.SetTriangles(array5[num6], num6, calculateBounds: false);
				}
				mesh.RecalculateBounds();
				skinnedMeshRenderer.sharedMesh = mesh;
				Debug.Log(string.Format("[FpsPlayer] 单手拆分(hands): 保留{0}三角形 {1}/{2}", keepRight ? "右手" : "左手", num3, num4));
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
			for (int j = 0; j < componentsInChildren2.Length; j++)
			{
				UnityEngine.Object.Destroy(componentsInChildren2[j].gameObject);
			}
			Rigidbody[] componentsInChildren3 = gameObject2.GetComponentsInChildren<Rigidbody>(includeInactive: true);
			for (int k = 0; k < componentsInChildren3.Length; k++)
			{
				UnityEngine.Object.Destroy(componentsInChildren3[k]);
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
				SplitHandsMeshKeepSide(gameObject2, keepRight: true);
				Transform transform = FindDeep(gameObject2.transform, "BSP_rig_R_Finger4");
				if (transform == null)
				{
					transform = FindDeep(gameObject2.transform, "BSP_rig_RightHand");
				}
				if (transform != null)
				{
					float num2 = ((throwKind != ThrowableKind.Molotov) ? 0.17f : 0.2f);
					float num3 = num2;
					try
					{
						GameObject gameObject3 = CreateThrowableModel(throwKind);
						if (gameObject3 == null)
						{
							gameObject3 = CreateFallbackThrowableMesh(throwKind);
						}
						if (gameObject3 != null)
						{
							gameObject3.transform.SetParent(transform, worldPositionStays: false);
							gameObject3.transform.localRotation = Quaternion.identity;
							gameObject3.transform.localPosition = Vector3.zero;
							if (!NormalizeThrowableInHand(gameObject3, transform, num3))
							{
								UnityEngine.Object.Destroy(gameObject3);
								gameObject3 = CreateFallbackThrowableMesh(throwKind);
								if (gameObject3 != null)
								{
									gameObject3.transform.SetParent(transform, worldPositionStays: false);
									gameObject3.transform.localRotation = Quaternion.identity;
									gameObject3.transform.localPosition = Vector3.zero;
									NormalizeThrowableInHand(gameObject3, transform, num3);
								}
							}
							if (gameObject3 != null)
							{
								ApplyThrowableGrip(gameObject3, throwKind, num3);
								_throwHeldItem = gameObject3;
							}
						}
					}
					catch (Exception ex)
					{
						Debug.LogWarning("[FpsPlayer] 持械模型构建异常，改用程序化弹体: " + ex.Message);
						GameObject gameObject4 = CreateFallbackThrowableMesh(throwKind);
						if (gameObject4 != null)
						{
							gameObject4.transform.SetParent(transform, worldPositionStays: false);
							gameObject4.transform.localRotation = Quaternion.identity;
							gameObject4.transform.localPosition = Vector3.zero;
							NormalizeThrowableInHand(gameObject4, transform, num3);
							_throwHeldItem = gameObject4;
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
				Bounds rendererLocalBounds = GetRendererLocalBounds(renderer);
				if (rendererLocalBounds.size.sqrMagnitude < 1E-08f)
				{
					continue;
				}
				Transform rootBone = renderer.transform;
				SkinnedMeshRenderer skinnedMeshRenderer = renderer as SkinnedMeshRenderer;
				if ((object)skinnedMeshRenderer != null && skinnedMeshRenderer.rootBone != null)
				{
					rootBone = skinnedMeshRenderer.rootBone;
				}
				Matrix4x4 matrix4x = space.worldToLocalMatrix * rootBone.localToWorldMatrix;
				Vector3 min = rendererLocalBounds.min;
				Vector3 max = rendererLocalBounds.max;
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

		private static Bounds GetRendererLocalBounds(Renderer renderer)
		{
			SkinnedMeshRenderer skinnedMeshRenderer = renderer as SkinnedMeshRenderer;
			if ((object)skinnedMeshRenderer != null)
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
				UpdateThrowChargePose(Mathf.Clamp01((Time.time - _throwChargeStart) / 1.2f));
			}
		}

		private void CaptureThrowVm()
		{
			if (_viewmodels == null || _viewmodels.Length <= 3 || _viewmodels[3] == null)
			{
				_throwVmCaptured = false;
				return;
			}
			Transform transform = _viewmodels[3].transform;
			_throwVmBasePos = transform.localPosition;
			_throwVmBaseRot = transform.localRotation;
			_throwVmCaptured = true;
		}

		private void UpdateThrowChargePose(float charge)
		{
			if (_throwVmCaptured && _viewmodels != null && _viewmodels.Length > 3 && !(_viewmodels[3] == null))
			{
				float num = Mathf.Clamp01(charge);
				float num2 = ((num >= 0.98f) ? (Mathf.Sin(Time.time * 30f) * 0.004f) : 0f);
				Transform obj = _viewmodels[3].transform;
				obj.localPosition = _throwVmBasePos + new Vector3(-0.03f * num, -0.1f * num + num2, -0.14f * num);
				obj.localRotation = _throwVmBaseRot * Quaternion.Euler(-18f * num, 10f * num, 14f * num);
			}
		}

		private void RestoreThrowVm()
		{
			if (_throwVmCaptured)
			{
				_throwVmCaptured = false;
				if (_viewmodels != null && _viewmodels.Length > 3 && !(_viewmodels[3] == null))
				{
					Transform obj = _viewmodels[3].transform;
					obj.localPosition = _throwVmBasePos;
					obj.localRotation = _throwVmBaseRot;
				}
			}
		}

		private void UpdateThrowTrajectoryPreview()
		{
			if (!CanShowThrowTrajectory())
			{
				SetThrowTrajectoryVisible(visible: false);
				return;
			}
			EnsureThrowTrajectory();
			if (_throwArcLine == null || _camera == null)
			{
				return;
			}
			float charge = ((_throwChargeStart >= 0f) ? Mathf.Clamp01((Time.time - _throwChargeStart) / 1.2f) : 0f);
			Vector3 muzzleTip = GetMuzzleTip(_camera.transform);
			Vector3 throwableAimPoint = GetThrowableAimPoint(charge);
			Vector3 vector = throwableAimPoint - muzzleTip;
			vector.y = 0f;
			float num = Mathf.Clamp(Mathf.Max(vector.magnitude, 0.4f) / 14f, 0.35f, 1.5f);
			Vector3 vector2 = vector / num;
			vector2.y = (throwableAimPoint.y - muzzleTip.y + 9f * num * num) / num;
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			int num2 = 0;
			Vector3 vector3 = muzzleTip;
			Vector3 vector4 = throwableAimPoint;
			Vector3 vector5 = Vector3.up;
			_throwArcPoints[num2++] = vector3;
			float num3 = num * 1.1f / (float)(_throwArcPoints.Length - 1);
			for (int i = 1; i < _throwArcPoints.Length; i++)
			{
				vector2.y -= 18f * num3;
				Vector3 vector6 = vector3 + vector2 * num3;
				Vector3 vector7 = vector6 - vector3;
				float magnitude = vector7.magnitude;
				bool flag = false;
				if (magnitude > 0.0001f && Physics.SphereCast(vector3, 0.07f, vector7 / magnitude, out var hitInfo, magnitude, layerMask, QueryTriggerInteraction.Ignore) && !IsThrowPreviewIgnored(hitInfo.collider))
				{
					vector4 = hitInfo.point;
					vector5 = hitInfo.normal;
					flag = true;
					_throwArcPoints[num2++] = hitInfo.point;
				}
				if (flag)
				{
					vector3 = vector4;
					break;
				}
				vector3 = vector6;
				_throwArcPoints[num2++] = vector3;
			}
			if (num2 == _throwArcPoints.Length)
			{
				vector4 = vector3;
				vector5 = Vector3.up;
			}
			Vector3 vector8 = _throwArcPoints[num2 - 1];
			for (int j = num2; j < _throwArcPoints.Length; j++)
			{
				_throwArcPoints[j] = vector8;
			}
			_throwArcLine.positionCount = _throwArcPoints.Length;
			_throwArcLine.SetPositions(_throwArcPoints);
			Vector3 vector9 = ((vector5.sqrMagnitude > 0.0001f) ? vector5.normalized : Vector3.up);
			Vector3 vector10 = Vector3.Cross(vector9, Vector3.forward);
			if (vector10.sqrMagnitude < 0.001f)
			{
				vector10 = Vector3.Cross(vector9, Vector3.right);
			}
			vector10.Normalize();
			Vector3 vector11 = Vector3.Cross(vector9, vector10);
			Vector3 vector12 = vector4 + vector9 * 0.02f;
			for (int k = 0; k < _throwRingPoints.Length; k++)
			{
				float f = (float)k / (float)_throwRingPoints.Length * MathF.PI * 2f;
				_throwRingPoints[k] = vector12 + (vector10 * Mathf.Cos(f) + vector11 * Mathf.Sin(f)) * 0.23f;
			}
			_throwLandingRing.SetPositions(_throwRingPoints);
			SetThrowTrajectoryVisible(visible: true);
		}

		private bool CanShowThrowTrajectory()
		{
			if (_camera == null || _dead || IsZombieForm)
			{
				return false;
			}
			if (_weapons == null || _weapons.Length <= 3 || _weaponIndex != 3)
			{
				return false;
			}
			WeaponBase currentWeapon = CurrentWeapon;
			if (currentWeapon == null || currentWeapon.Kind != WeaponKind.Throwable || currentWeapon.CurrentAmmo <= 0)
			{
				return false;
			}
			if (_switchCooldown > 0f)
			{
				return false;
			}
			if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused)
			{
				return false;
			}
			if (BioZCardUI.IsOpen || BioZSkillHub.IsOpen || BioZLoadoutPanel.IsOpen)
			{
				return false;
			}
			return true;
		}

		private bool IsThrowPreviewIgnored(Collider c)
		{
			if (c == null)
			{
				return true;
			}
			if (c.transform.IsChildOf(base.transform) || c.gameObject == base.gameObject)
			{
				return true;
			}
			if (c.GetComponentInParent<ZombieEnemy>() != null || c.GetComponentInParent<MercAIController>() != null || c.GetComponentInParent<FpsPlayerController>() != null)
			{
				return true;
			}
			return false;
		}

		private void EnsureThrowTrajectory()
		{
			int num = LayerMask.NameToLayer("MinimapHidden");
			if (_throwArcLine == null)
			{
				GameObject gameObject = new GameObject("ThrowTrajectory");
				gameObject.transform.SetParent(base.transform, worldPositionStays: false);
				if (num >= 0)
				{
					gameObject.layer = num;
				}
				_throwArcLine = gameObject.AddComponent<LineRenderer>();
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
				gameObject.SetActive(value: false);
			}
			if (_throwLandingRing == null)
			{
				GameObject gameObject2 = new GameObject("ThrowLandingRing");
				gameObject2.transform.SetParent(base.transform, worldPositionStays: false);
				if (num >= 0)
				{
					gameObject2.layer = num;
				}
				_throwLandingRing = gameObject2.AddComponent<LineRenderer>();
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
				gameObject2.SetActive(value: false);
			}
		}

		private Material GetThrowTrajectoryMaterial()
		{
			if (_throwArcMaterial != null)
			{
				return _throwArcMaterial;
			}
			Shader shader = Shader.Find("Sprites/Default");
			if (shader == null)
			{
				shader = Shader.Find("Unlit/Color");
			}
			_throwArcMaterial = new Material(shader)
			{
				name = "ThrowTrajectoryMat"
			};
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
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			int num2 = Physics.RaycastNonAlloc(transform.position, transform.forward, _throwAimBuf, num, layerMask, QueryTriggerInteraction.Ignore);
			float num3 = float.MaxValue;
			Vector3 vector = Vector3.zero;
			bool flag = false;
			for (int i = 0; i < num2; i++)
			{
				RaycastHit raycastHit = _throwAimBuf[i];
				Collider collider = raycastHit.collider;
				if (!(collider == null) && !collider.transform.IsChildOf(base.transform) && !(collider.GetComponentInParent<ZombieEnemy>() != null) && !(collider.GetComponentInParent<MercAIController>() != null) && !(collider.GetComponentInParent<FpsPlayerController>() != null) && raycastHit.distance < num3)
				{
					num3 = raycastHit.distance;
					vector = raycastHit.point;
					flag = true;
				}
			}
			if (flag)
			{
				return vector + Vector3.up * 0.1f;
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
			Debug.Log($"[FpsPlayer] \ud83c\udfaf 投掷: kind={weapon.ThrowKind} charge={charge:0.00} from={muzzleTip:0.0} → target={throwableAimPoint:0.0}");
			StartCoroutine(GrenadeFly(weapon.ThrowKind, muzzleTip, throwableAimPoint));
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
				CycleThrowable(forceShowHeldItem: true);
			}
			else
			{
				SwitchWeapon(0);
			}
		}

		private IEnumerator GrenadeFly(ThrowableKind kind, Vector3 start, Vector3 target)
		{
			GameObject go = new GameObject("Grenade_Projectile");
			go.transform.position = start;
			GameObject mesh = null;
			try
			{
				mesh = CreateThrowableModel(kind);
				if (mesh != null)
				{
					mesh.transform.SetParent(go.transform, worldPositionStays: false);
					NormalizeThrowableProjectile(mesh, 0.15f);
					Bounds spaceBounds = GetSpaceBounds(mesh, mesh.transform);
					float num = Mathf.Max(spaceBounds.size.x, Mathf.Max(spaceBounds.size.y, spaceBounds.size.z));
					if (num < 0.03f || num > 3f)
					{
						Debug.LogWarning($"[FpsPlayer] 投掷弹体归一化异常 size={num:0.000} —— 改用程序化弹体");
						UnityEngine.Object.Destroy(mesh);
						mesh = null;
					}
				}
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[FpsPlayer] 投掷弹体构建失败，改用程序化弹体: " + ex.Message);
				if (mesh != null)
				{
					UnityEngine.Object.Destroy(mesh);
				}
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
			Vector3 vector = target - start;
			vector.y = 0f;
			float num2 = vector.magnitude;
			if (num2 < 0.4f)
			{
				num2 = 0.4f;
			}
			float num3 = Mathf.Clamp(num2 / 14f, 0.35f, 1.5f);
			Vector3 vel = vector / num3;
			vel.y = (target.y - start.y + 9f * num3 * num3) / num3;
			Debug.Log($"[FpsPlayer] \ud83e\uddea 投掷弹道: start={start:0.0} target={target:0.0} dist={num2:0.0}m T={num3:0.00}s vel={vel:0.0}");
			float fuse = kind switch
			{
				ThrowableKind.Frag => 2.6f, 
				ThrowableKind.Flash => 1.8f, 
				ThrowableKind.Smoke => 2.2f, 
				ThrowableKind.Molotov => 2.4f, 
				_ => 2.4f, 
			};
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			float Radius = 0.07f;
			Vector3 pos = start;
			Vector3 spinAxis = UnityEngine.Random.onUnitSphere;
			float spin = UnityEngine.Random.Range(260f, 420f);
			bool touchedGround = false;
			while (fuse > 0f)
			{
				float deltaTime = Time.deltaTime;
				fuse -= deltaTime;
				if (TryEjectFromGeometry(ref pos, layerMask))
				{
					spin *= 0.5f;
				}
				vel.y += -18f * deltaTime;
				Vector3 vector2 = vel * deltaTime;
				float magnitude = vector2.magnitude;
				if (magnitude > 0.0001f)
				{
					Vector3 vector3 = vector2 / magnitude;
					int num4 = Physics.SphereCastNonAlloc(pos, Radius, vector3, _grenadeHitBuf, magnitude + Radius, layerMask, QueryTriggerInteraction.Ignore);
					bool flag = false;
					RaycastHit raycastHit = default(RaycastHit);
					float num5 = float.MaxValue;
					for (int i = 0; i < num4; i++)
					{
						Collider collider = _grenadeHitBuf[i].collider;
						if (!(collider == null) && !collider.transform.IsChildOf(base.transform) && !(collider.gameObject == base.gameObject) && !(collider.GetComponentInParent<ZombieEnemy>() != null) && !(collider.GetComponentInParent<MercAIController>() != null) && !(collider.GetComponentInParent<FpsPlayerController>() != null) && _grenadeHitBuf[i].distance < num5)
						{
							num5 = _grenadeHitBuf[i].distance;
							raycastHit = _grenadeHitBuf[i];
							flag = true;
						}
					}
					if (flag)
					{
						Vector3 normal = raycastHit.normal;
						if (kind == ThrowableKind.Molotov)
						{
							pos = raycastHit.point + normal * (Radius + 0.02f);
							break;
						}
						pos = raycastHit.point - vector3 * (Radius + 0.02f);
						if (normal.y > 0.6f)
						{
							float y = vel.y;
							vel.y = ((y < -1.6f) ? ((0f - y) * 0.42f) : 0f);
							Vector3 vector4 = (touchedGround ? (new Vector3(vel.x, 0f, vel.z) * 0.72f) : Vector3.zero);
							touchedGround = true;
							if (vector4.magnitude < 0.4f)
							{
								vector4 = Vector3.zero;
							}
							vel.x = vector4.x;
							vel.z = vector4.z;
							spin = ((vector4.sqrMagnitude > 0.01f) ? Mathf.Max(spin * 0.6f, 70f) : 0f);
							ZombieFx.Stomp(pos, 6);
						}
						else
						{
							vel = Vector3.Reflect(vel, normal) * 0.55f;
							if (Vector3.Dot(vel, normal) < 0.15f)
							{
								vel += normal * 1.5f;
							}
							vel += UnityEngine.Random.insideUnitSphere * 0.5f;
						}
					}
					else
					{
						pos += vector2;
					}
				}
				go.transform.position = pos;
				if (mesh != null && spin > 0.01f)
				{
					mesh.transform.Rotate(spinAxis, spin * deltaTime, Space.Self);
				}
				yield return null;
			}
			go.transform.position = pos;
			Vector3 pos2 = pos;
			TryEjectFromGeometry(ref pos2, layerMask);
			Debug.Log($"[FpsPlayer] \ud83d\udca5 投掷物引信到点爆炸 ({pos2.x:0.0},{pos2.y:0.0},{pos2.z:0.0}) kind={kind}");
			ApplyThrowableEffect(kind, pos2 + Vector3.down * 0.05f);
			UnityEngine.Object.Destroy(go);
		}

		private static GameObject CreateFallbackThrowableMesh(ThrowableKind kind)
		{
			GameObject gameObject = new GameObject("GrenadeMesh_Fallback");
			GameObject gameObject2 = GameObject.CreatePrimitive((kind == ThrowableKind.Molotov) ? PrimitiveType.Cylinder : PrimitiveType.Sphere);
			gameObject2.name = "Body";
			gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			float num = ((kind == ThrowableKind.Molotov) ? 0.07f : 0.14f);
			gameObject2.transform.localScale = ((kind == ThrowableKind.Molotov) ? new Vector3(num, num * 2f, num) : (Vector3.one * num));
			Collider component = gameObject2.GetComponent<Collider>();
			if (component != null)
			{
				UnityEngine.Object.Destroy(component);
			}
			Shader shader = Shader.Find((GraphicsSettings.currentRenderPipeline != null) ? "Universal Render Pipeline/Lit" : "Standard");
			if (shader == null)
			{
				shader = Shader.Find("Standard");
			}
			if (shader != null)
			{
				Color color = kind switch
				{
					ThrowableKind.Frag => new Color(0.25f, 0.32f, 0.22f), 
					ThrowableKind.Flash => new Color(0.85f, 0.88f, 0.9f), 
					ThrowableKind.Smoke => new Color(0.55f, 0.55f, 0.6f), 
					_ => new Color(0.75f, 0.45f, 0.15f), 
				};
				Material material = new Material(shader);
				if (material.HasProperty("_Color"))
				{
					material.color = color;
				}
				if (material.HasProperty("_BaseColor"))
				{
					material.SetColor("_BaseColor", color);
				}
				Renderer component2 = gameObject2.GetComponent<Renderer>();
				if (component2 != null)
				{
					component2.material = material;
				}
			}
			return gameObject;
		}

		private static void SetWorldProjectileLayer(GameObject go)
		{
			if (!(go == null))
			{
				Transform[] componentsInChildren = go.GetComponentsInChildren<Transform>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].gameObject.layer = 0;
				}
			}
		}

		private static Vector3 SnapZoneToGround(Vector3 center)
		{
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			if (Physics.Raycast(center + Vector3.up * 0.5f, Vector3.down, out var hitInfo, 15f, layerMask, QueryTriggerInteraction.Ignore) && hitInfo.normal.y > 0.5f)
			{
				return hitInfo.point + Vector3.up * 0.02f;
			}
			return center;
		}

		private void NormalizeThrowableProjectile(GameObject model, float targetWorldSize)
		{
			for (int i = 0; i < 6; i++)
			{
				Bounds spaceBounds = GetSpaceBounds(model, model.transform);
				float num = Mathf.Max(spaceBounds.size.x, Mathf.Max(spaceBounds.size.y, spaceBounds.size.z));
				if (num < 1E-05f)
				{
					break;
				}
				float num2 = targetWorldSize / num;
				if (Mathf.Abs(num2 - 1f) < 0.02f)
				{
					break;
				}
				model.transform.localScale *= num2;
			}
			Bounds spaceBounds2 = GetSpaceBounds(model, model.transform);
			model.transform.localPosition -= spaceBounds2.center;
			Debug.Log($"[FpsPlayer] 弹体归一: {model.name} 最终size={Mathf.Max(spaceBounds2.size.x, Mathf.Max(spaceBounds2.size.y, spaceBounds2.size.z)):0.000}m");
		}

		private bool TryEjectFromGeometry(ref Vector3 pos, int layerMask)
		{
			int num = Physics.OverlapSphereNonAlloc(pos, 0.0595f, _grenadeColBuf, layerMask, QueryTriggerInteraction.Ignore);
			if (num == 0)
			{
				return false;
			}
			bool flag = false;
			Vector3 vector = pos;
			float num2 = 0f;
			for (int i = 0; i < num; i++)
			{
				Collider collider = _grenadeColBuf[i];
				if (collider == null || collider.transform.IsChildOf(base.transform) || collider.gameObject == base.gameObject || collider.GetComponentInParent<ZombieEnemy>() != null || collider.GetComponentInParent<MercAIController>() != null || collider.GetComponentInParent<FpsPlayerController>() != null)
				{
					continue;
				}
				Vector3 vector2 = collider.ClosestPoint(pos);
				Vector3 vector3 = pos - vector2;
				Vector3 vector4 = ((vector3.sqrMagnitude > 1E-06f) ? vector3.normalized : Vector3.up);
				Vector3 vector5 = vector2 + vector4 * 0.09f;
				float num3 = Vector3.Distance(vector5, pos);
				if (!(num3 > 0.5f))
				{
					flag = true;
					if (num3 > num2)
					{
						num2 = num3;
						vector = vector5;
					}
				}
			}
			if (!flag)
			{
				return false;
			}
			pos = vector;
			return true;
		}

		private void ApplyThrowableEffect(ThrowableKind kind, Vector3 center)
		{
			FpsSfx.PlayThrowableExplosion(center, kind);
			Debug.Log($"[FpsPlayer] \ud83d\udca5 ApplyThrowableEffect: kind={kind} center={center:0.0} pierce={0f:0.0}");
			switch (kind)
			{
			case ThrowableKind.Frag:
			{
				ZombieFx.Explosion(center, 1.2f);
				ZombieFx.Blood(center, Vector3.up, 6);
				Collider[] array2 = Physics.OverlapSphere(center, 4.5f);
				for (int j = 0; j < array2.Length; j++)
				{
					ZombieEnemy componentInParent4 = array2[j].GetComponentInParent<ZombieEnemy>();
					if (!(componentInParent4 == null) && !componentInParent4.IsDead && !componentInParent4.IsPlayerProxy)
					{
						float num2 = Vector3.Distance(center, componentInParent4.transform.position);
						float num3 = Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(num2 / 4.5f));
						float dmg = 800f * num3;
						componentInParent4.TakeDamage(dmg, array2[j].ClosestPoint(center), fromMelee: false, 0f, WeaponKind.Throwable, "你", headshot: false, applyStagger: true, fromLocalPlayer: true);
						if (_match != null && componentInParent4.IsDead)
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
				ZombieFx.Explosion(center, 0.7f);
				Collider[] array = Physics.OverlapSphere(center, 6f);
				int num = 0;
				for (int i = 0; i < array.Length; i++)
				{
					ZombieEnemy componentInParent = array[i].GetComponentInParent<ZombieEnemy>();
					if (componentInParent != null)
					{
						if (!componentInParent.IsDead && !componentInParent.IsPlayerProxy)
						{
							Vector3 vector = componentInParent.transform.position - center;
							vector.y = 0f;
							componentInParent.ApplyRoot(Mathf.Lerp(3f, 1f, Mathf.Clamp01(vector.magnitude / 6f)));
							num++;
						}
						continue;
					}
					MercAIController componentInParent2 = array[i].GetComponentInParent<MercAIController>();
					if (componentInParent2 != null && !componentInParent2.IsDead)
					{
						Vector3 vector2 = componentInParent2.transform.position - center;
						vector2.y = 0f;
						componentInParent2.ApplySlimeRoot(Mathf.Lerp(3f, 1f, Mathf.Clamp01(vector2.magnitude / 6f)));
						num++;
						continue;
					}
					FpsPlayerController componentInParent3 = array[i].GetComponentInParent<FpsPlayerController>();
					if (componentInParent3 != null && componentInParent3 != this && !componentInParent3.IsDead && !componentInParent3.IsZombieForm)
					{
						Vector3 vector3 = componentInParent3.transform.position - center;
						vector3.y = 0f;
						componentInParent3.ApplySlimeRoot(Mathf.Lerp(3f, 1f, Mathf.Clamp01(vector3.magnitude / 6f)));
						num++;
					}
				}
				Debug.Log($"[FpsPlayer] \ud83d\udca1 闪光弹定身 {num} 个敌人");
				break;
			}
			case ThrowableKind.Smoke:
				BioZZone.Spawn(BioZZone.Kind.Vaccine, SnapZoneToGround(center), (_prog != null && _prog.HasPassive(MutationEffect.VaccineBomb)) ? _prog.SkillLevelScale() : 1f, this);
				break;
			case ThrowableKind.Molotov:
			{
				Vector3 pos = SnapZoneToGround(center);
				ZombieFx.Explosion(center, 0.9f);
				BioZZone.Spawn(BioZZone.Kind.Fire, pos);
				break;
			}
			}
		}

		public void SwapPrimary(WeaponBase newGun, bool dropOld = false)
		{
			if (!IsZombieForm && newGun != null && _weapons != null)
			{
				WeaponBase weaponBase = _weapons[0];
				_weapons[0] = newGun;
				if (dropOld && weaponBase != null && !weaponBase.IsMelee)
				{
					DropWeaponToGround(weaponBase, requireExitBeforePickup: false);
				}
				_zoomStep = 0;
				_adsActive = false;
				_adsBlend = 0f;
				_burstRemaining = 0;
				ApplyZoom();
				if (_weaponIndex == 0)
				{
					FpsSfx.PlayWeaponSwitch();
				}
				RebuildSlotViewmodel(0, newGun);
				if (_weaponIndex == 0)
				{
					ApplyWeaponVisual();
				}
				if (_pocketShopOpen && BioZLoadoutPanel.IsOpen && _match != null && !_match.InWarmup && !_match.IsEnded && _prog != null && _prog.HasPocketShop)
				{
					_pocketShopReadyAt = Time.time + 12f * (2f - _prog.SkillLevelScale());
					_pocketShopOpen = false;
				}
				Debug.Log("[FpsPlayer] \ud83d\udd2b 主武器已更换为 " + newGun.Name);
			}
		}

		private void TryDropHeldWeapon()
		{
			if (_isGhostHunter || _weapons == null || _weaponIndex < 0 || _weaponIndex >= _weapons.Length || (_weaponIndex != 0 && _weaponIndex != 1))
			{
				return;
			}
			WeaponBase weaponBase = _weapons[_weaponIndex];
			if (weaponBase != null && !weaponBase.IsMelee && weaponBase.Kind != WeaponKind.Throwable)
			{
				int weaponIndex = _weaponIndex;
				DropWeaponToGround(weaponBase, requireExitBeforePickup: true);
				_weapons[weaponIndex] = null;
				ClearSlotViewmodel(weaponIndex);
				int num = FindAvailableSlot(weaponIndex);
				if (num >= 0)
				{
					SwitchWeapon(num);
				}
				else
				{
					ApplyWeaponVisual();
				}
				Debug.Log("[FpsPlayer] G 丢弃 " + weaponBase.Name);
			}
		}

		private void TickAutoPickupDroppedWeapon()
		{
			if (_dead || _isGhostHunter || _weapons == null || _weapons.Length < 2 || Time.time < _autoPickupCheckAt)
			{
				return;
			}
			_autoPickupCheckAt = Time.time + 0.08f;
			Vector3 position = base.transform.position;
			DroppedWeapon.ReleaseExitLocks(position);
			for (int i = 0; i <= 1; i++)
			{
				if (_weapons[i] == null)
				{
					DroppedWeapon droppedWeapon = DroppedWeapon.NearestForSlot(position, i);
					if (!(droppedWeapon == null) && droppedWeapon.Weapon != null)
					{
						PickupDroppedWeapon(droppedWeapon, i);
						break;
					}
				}
			}
		}

		private void PickupDroppedWeapon(DroppedWeapon drop, int slot)
		{
			if (!(drop == null) && drop.Weapon != null && _weapons != null && slot >= 0 && slot < _weapons.Length && _weapons[slot] == null)
			{
				WeaponBase weapon = drop.Weapon;
				drop.Weapon = null;
				UnityEngine.Object.Destroy(drop.gameObject);
				_weapons[slot] = weapon;
				RebuildSlotViewmodel(slot, weapon);
				if (_weaponIndex == slot)
				{
					ApplyWeaponVisual();
				}
				else
				{
					SwitchWeapon(slot);
				}
				Debug.Log("[FpsPlayer] 自动拾取地面武器：" + weapon.Name);
			}
		}

		private DroppedWeapon DropWeaponToGround(WeaponBase gun, bool requireExitBeforePickup)
		{
			if (gun == null)
			{
				return null;
			}
			Vector3 vector = base.transform.position + base.transform.forward * 0.7f;
			vector.y = base.transform.position.y;
			if (Physics.Raycast(vector + Vector3.up * 0.5f, Vector3.down, out var hitInfo, 6f, -1, QueryTriggerInteraction.Ignore) && hitInfo.normal.y > 0.5f)
			{
				vector = hitInfo.point;
			}
			return DroppedWeapon.Drop(gun, vector, base.transform.forward, requireExitBeforePickup);
		}

		private void ClearSlotViewmodel(int slot)
		{
			if (_viewmodels != null && slot >= 0 && slot < _viewmodels.Length && _viewmodels[slot] != null)
			{
				UnityEngine.Object.Destroy(_viewmodels[slot]);
				_viewmodels[slot] = null;
			}
			if (_viewAnimators != null && slot >= 0 && slot < _viewAnimators.Length)
			{
				_viewAnimators[slot] = null;
			}
			if (_gunRenderers != null && slot >= 0 && slot < _gunRenderers.Length)
			{
				_gunRenderers[slot] = null;
			}
			if (_vmArmsRoots != null && slot >= 0 && slot < _vmArmsRoots.Length)
			{
				_vmArmsRoots[slot] = null;
			}
			if (_vmArmsRootCaptured != null && slot >= 0 && slot < _vmArmsRootCaptured.Length)
			{
				_vmArmsRootCaptured[slot] = false;
			}
			_vmBaselineSet = false;
		}

		private void RebuildSlotViewmodel(int slot, WeaponBase gun)
		{
			if (_weapons != null && gun != null && slot >= 0 && slot < _weapons.Length)
			{
				ClearSlotViewmodel(slot);
				try
				{
					BuildViewmodel(slot, gun);
				}
				catch (Exception ex)
				{
					Debug.LogError("[FpsPlayer] " + gun.Name + " viewmodel 构建异常（游戏继续，该枪用白模/无动画）: " + ex.Message);
				}
			}
		}

		private int FindAvailableSlot(int excludeSlot)
		{
			if (_weapons == null)
			{
				return -1;
			}
			for (int i = 0; i < _weapons.Length; i++)
			{
				if (i != excludeSlot && _weapons[i] != null)
				{
					return i;
				}
			}
			return -1;
		}

		public WeaponBase GetWeaponInSlot(int slot)
		{
			if (_weapons == null || slot < 0 || slot >= _weapons.Length)
			{
				return null;
			}
			return _weapons[slot];
		}

		public static void PrewarmCleanup()
		{
			for (int i = 0; i < _prewarmStaging.Count; i++)
			{
				if (_prewarmStaging[i] != null)
				{
					UnityEngine.Object.Destroy(_prewarmStaging[i]);
				}
			}
			_prewarmStaging.Clear();
		}

		public static IEnumerator PrewarmPrimaryViewmodelsRoutine(Camera cam)
		{
			if (cam == null)
			{
				yield break;
			}
			PrewarmCleanup();
			List<GameObject> created = new List<GameObject>(8);
			WeaponKind[] array = new WeaponKind[4]
			{
				WeaponKind.Smg,
				WeaponKind.Shotgun,
				WeaponKind.Sniper,
				WeaponKind.Lmg
			};
			for (int i = 0; i < array.Length; i++)
			{
				try
				{
					ResolveWeaponAsset(array[i], out var prefabPath, out var controllerPath, out var avatarPath, out var _);
					GameObject prefab = (string.IsNullOrEmpty(prefabPath) ? null : Resources.Load<GameObject>(prefabPath));
					RuntimeAnimatorController controller = null;
					if (!string.IsNullOrEmpty(controllerPath))
					{
						try
						{
							controller = Resources.Load<RuntimeAnimatorController>(controllerPath);
						}
						catch (Exception ex)
						{
							Debug.LogWarning("[FpsPlayer] 预热状态机失败: " + controllerPath + " / " + ex.Message);
						}
					}
					Avatar avatar = null;
					if (!string.IsNullOrEmpty(avatarPath))
					{
						try
						{
							avatar = Resources.Load<Avatar>(avatarPath);
						}
						catch (Exception ex2)
						{
							Debug.LogWarning("[FpsPlayer] 预热 Avatar 失败: " + avatarPath + " / " + ex2.Message);
						}
					}
					GameObject gameObject = SpawnPrewarmInstance(prefab, controller, avatar, cam, new Vector3(0f, -0.18f, 1.5f), Quaternion.identity);
					if (gameObject != null)
					{
						created.Add(gameObject);
					}
				}
				catch (Exception ex3)
				{
					Debug.LogWarning("[FpsPlayer] 主武器预热失败（不影响游戏）: " + ex3.Message);
				}
			}
			ThrowableKind[] array2 = new ThrowableKind[4]
			{
				ThrowableKind.Frag,
				ThrowableKind.Flash,
				ThrowableKind.Smoke,
				ThrowableKind.Molotov
			};
			for (int j = 0; j < array2.Length; j++)
			{
				try
				{
					GameObject gameObject2 = SpawnPrewarmInstance(Resources.Load<GameObject>(ThrowablePrefabPath(array2[j])), null, null, cam, new Vector3(0.35f - (float)j * 0.12f, -0.3f, 1.8f), Quaternion.identity);
					if (gameObject2 != null)
					{
						created.Add(gameObject2);
					}
				}
				catch (Exception ex4)
				{
					Debug.LogWarning("[FpsPlayer] 投掷物预热失败（不影响游戏）: " + ex4.Message);
				}
			}
			yield return null;
			yield return null;
			for (int k = 0; k < created.Count; k++)
			{
				StagePrewarmInstance(created[k]);
			}
			SniperScopeOverlay.Prewarm();
		}

		public IEnumerator PrewarmBuiltViewmodelsRoutine()
		{
			if (_viewmodels == null || _viewmodels.Length == 0)
			{
				yield break;
			}
			List<GameObject> activated = new List<GameObject>(_viewmodels.Length);
			for (int i = 0; i < _viewmodels.Length; i++)
			{
				GameObject gameObject = _viewmodels[i];
				if (!(gameObject == null) && !gameObject.activeSelf)
				{
					gameObject.SetActive(value: true);
					activated.Add(gameObject);
				}
			}
			yield return null;
			yield return null;
			for (int j = 0; j < activated.Count; j++)
			{
				if (activated[j] != null)
				{
					activated[j].SetActive(value: false);
				}
			}
			ApplyWeaponVisual();
		}

		private static GameObject SpawnPrewarmInstance(GameObject prefab, RuntimeAnimatorController controller, Avatar avatar, Camera cam, Vector3 localOffset, Quaternion localRot)
		{
			if (prefab == null)
			{
				return null;
			}
			GameObject gameObject = UnityEngine.Object.Instantiate(prefab);
			gameObject.name = "Prewarm_" + prefab.name;
			_prewarmStaging.Add(gameObject);
			gameObject.transform.SetPositionAndRotation(cam.transform.position + cam.transform.rotation * localOffset, cam.transform.rotation * localRot);
			gameObject.SetActive(value: true);
			Collider[] componentsInChildren = gameObject.GetComponentsInChildren<Collider>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].enabled = false;
			}
			Camera[] componentsInChildren2 = gameObject.GetComponentsInChildren<Camera>(includeInactive: true);
			for (int i = 0; i < componentsInChildren2.Length; i++)
			{
				componentsInChildren2[i].enabled = false;
			}
			Light[] componentsInChildren3 = gameObject.GetComponentsInChildren<Light>(includeInactive: true);
			for (int i = 0; i < componentsInChildren3.Length; i++)
			{
				componentsInChildren3[i].enabled = false;
			}
			AudioListener[] componentsInChildren4 = gameObject.GetComponentsInChildren<AudioListener>(includeInactive: true);
			for (int i = 0; i < componentsInChildren4.Length; i++)
			{
				componentsInChildren4[i].enabled = false;
			}
			AudioSource[] componentsInChildren5 = gameObject.GetComponentsInChildren<AudioSource>(includeInactive: true);
			for (int i = 0; i < componentsInChildren5.Length; i++)
			{
				componentsInChildren5[i].enabled = false;
			}
			Rigidbody[] componentsInChildren6 = gameObject.GetComponentsInChildren<Rigidbody>(includeInactive: true);
			for (int i = 0; i < componentsInChildren6.Length; i++)
			{
				UnityEngine.Object.Destroy(componentsInChildren6[i]);
			}
			if (controller != null)
			{
				Animator animator = gameObject.GetComponent<Animator>();
				if (animator == null)
				{
					animator = gameObject.AddComponent<Animator>();
				}
				animator.runtimeAnimatorController = controller;
				if (avatar != null)
				{
					animator.avatar = avatar;
				}
				animator.applyRootMotion = false;
				animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
				animator.SetLayerWeight(0, 1f);
				animator.enabled = true;
			}
			return gameObject;
		}

		private static void StagePrewarmInstance(GameObject inst)
		{
			if (!(inst == null))
			{
				inst.SetActive(value: false);
				if (!_prewarmStaging.Contains(inst))
				{
					_prewarmStaging.Add(inst);
				}
			}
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

		private void FocusThrowable(ThrowableKind kind)
		{
			if (_throwables == null || _weapons == null || _weapons.Length < 4)
			{
				return;
			}
			int num = -1;
			for (int i = 0; i < _throwables.Count; i++)
			{
				if (_throwables[i] != null && _throwables[i].ThrowKind == kind && _throwables[i].CurrentAmmo > 0)
				{
					num = i;
					break;
				}
			}
			if (num >= 0)
			{
				if (_weaponIndex == 3)
				{
					EquipThrowable(num);
					return;
				}
				_throwableIndex = num;
				_weapons[3] = _throwables[num];
			}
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

		public void AddVaccineReserveBullet()
		{
			if (_weapons == null)
			{
				return;
			}
			for (int i = 0; i < _weapons.Length; i++)
			{
				WeaponBase weaponBase = _weapons[i];
				if (weaponBase != null && !weaponBase.IsMelee && weaponBase.Kind != WeaponKind.Throwable && !weaponBase.InfiniteReserve && weaponBase.ReserveAmmo < weaponBase.ReserveMax)
				{
					weaponBase.ReserveAmmo++;
				}
			}
		}

		private void HandleWarmupLoadout(FpsInput input)
		{
			if (input.WeaponSelectPressed && !IsZombieForm && !_dead)
			{
				bool flag = _match != null && _match.InWarmup;
				bool flag2 = _match != null && !flag && !_match.IsEnded && _prog != null && _prog.HasPocketShop && Time.time >= _pocketShopReadyAt;
				if ((flag || flag2) && Time.frameCount != BioZLoadoutPanel.LastClosedFrame)
				{
					BioZLoadoutPanel.Toggle(this, flag2);
					_pocketShopOpen = flag2 && BioZLoadoutPanel.IsOpen;
				}
			}
		}

		private bool SkillAcquireTriggered(FpsInput input)
		{
			if (input.SkillAcquirePressed)
			{
				_skillAcquireHeldLast = true;
				_skillAcquireNextAt = Time.time + 0.4f;
				return true;
			}
			bool skillAcquireHeld = input.SkillAcquireHeld;
			if (skillAcquireHeld && _skillAcquireHeldLast && Time.time >= _skillAcquireNextAt)
			{
				_skillAcquireNextAt = Time.time + 0.12f;
				return true;
			}
			if (!skillAcquireHeld)
			{
				_skillAcquireHeldLast = false;
			}
			return false;
		}

		private void HandleSkillKeys(FpsInput input)
		{
			if (_prog == null || !_prog.SkillsEnabled)
			{
				return;
			}
			bool flag = input.LevelUpPressed || SkillAcquireTriggered(input);
			if (IsZombieForm)
			{
				BioZProgression bioZProgression = ((_zombieProxy != null && _zombieProxy.Progression != null) ? _zombieProxy.Progression : _prog);
				if (bioZProgression == null)
				{
					return;
				}
				if (flag)
				{
					if (!bioZProgression.TryLevelUp())
					{
						_skillAcquireHeldLast = false;
						Debug.Log("[BioZ] 僵尸形态升级失败：" + bioZProgression.LastSkillLearnFail);
					}
				}
				else if (input.SkillPanelPressed && Time.frameCount != BioZSkillHub.LastClosedFrame)
				{
					BioZSkillHub.Toggle(bioZProgression);
				}
			}
			else if (flag)
			{
				if (!_prog.TryLevelUp())
				{
					_skillAcquireHeldLast = false;
					Debug.Log("[BioZ] 升级失败：" + _prog.LastSkillLearnFail);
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

		public void RefillAllAmmo()
		{
			if (_weapons == null)
			{
				return;
			}
			for (int i = 0; i < _weapons.Length; i++)
			{
				WeaponBase weaponBase = _weapons[i];
				if (weaponBase != null && !weaponBase.IsMelee && weaponBase.Kind != WeaponKind.Throwable)
				{
					weaponBase.ReserveAmmo = weaponBase.ReserveMax;
					if (!weaponBase.InfiniteMagazine)
					{
						weaponBase.CurrentAmmo = weaponBase.MagSize;
					}
					weaponBase.IsReloading = false;
					weaponBase.ReloadTimer = 0f;
				}
			}
		}

		public bool PullTowardsInstant(Vector3 source, float distance, bool blackHole = false)
		{
			if (_dead || _cc == null || IsZombieForm || (_pullActive && (blackHole || !_blackHolePull)) || (blackHole && Time.time < _blackHolePullReadyAt))
			{
				return false;
			}
			Vector3 vector = source - base.transform.position;
			vector.y = 0f;
			float magnitude = vector.magnitude;
			if (magnitude <= distance + 0.05f || magnitude < 0.01f)
			{
				return false;
			}
			Vector3 vector2 = source - vector.normalized * distance;
			vector2.y = base.transform.position.y;
			float num = Mathf.Max(0.1f, _cc.radius * 0.9f);
			float num2 = Mathf.Max(num, _cc.height * 0.55f);
			if (BotPerception.WorldCapsuleBlocked(base.transform.position + Vector3.up * num2, vector2 + Vector3.up * num2, num))
			{
				return false;
			}
			if (BotPerception.WorldCapsuleBlocked(vector2 + Vector3.up * num2, vector2 + Vector3.up * num2, num))
			{
				return false;
			}
			if (BotPerception.IsPointNearEntity(vector2, 0.8f))
			{
				return false;
			}
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			float y = base.transform.position.y;
			for (int i = 1; i <= 6; i++)
			{
				if (!Physics.Raycast(Vector3.Lerp(base.transform.position, vector2, (float)i / 6f) + Vector3.up * 1.2f, Vector3.down, out var hitInfo, 3f, layerMask, QueryTriggerInteraction.Ignore) || hitInfo.normal.y < 0.5f || BotPerception.IsCharacterCollider(hitInfo.collider) || Mathf.Abs(hitInfo.point.y - y) > 0.25f)
				{
					return false;
				}
			}
			_knockPending = Vector3.zero;
			_externalImpulse = Vector3.zero;
			_blackHolePull = blackHole;
			if (blackHole)
			{
				_blackHolePullReadyAt = Time.time + 0.25f;
			}
			else
			{
				_blackHolePullReadyAt = Time.time + 0.2f;
			}
			_pullActive = true;
			_pullStart = base.transform.position;
			_pullTarget = vector2;
			_pullElapsed = 0f;
			_pullSpeed = Vector3.zero;
			return true;
		}

		internal void CancelBlackHolePull()
		{
			if (_blackHolePull)
			{
				CancelPull();
			}
		}

		private void CancelPull()
		{
			_blackHolePull = false;
			_pullActive = false;
			_pullSpeed = Vector3.zero;
		}

		internal void ResetAfterFallRecovery()
		{
			_verticalVelocity = Vector3.zero;
			_externalImpulse = (_knockPending = Vector3.zero);
			_activeLadder = null;
			_glidingNow = (_fallTracking = false);
			_pendingFallDrop = (_fallJumpBufferedUntil = 0f);
			_airJumps = 0;
			CancelPull();
		}

		internal void ApplySkullLaunch(Vector3 impulse, float force)
		{
			ApplyKnockback(impulse);
			float num = ActiveProgression?.GetKnockbackResist() ?? 0f;
			_externalImpulse.y = Mathf.Max(_externalImpulse.y, force * 0.35f * (1f - num));
			ApplyPlayerHitStop(0.12f);
		}

		public void ApplyBulletStagger(WeaponKind kind, Vector3 hitPoint)
		{
			ApplyBulletStagger(null, kind, hitPoint);
		}

		public void ApplyBulletStagger(WeaponData data, WeaponKind kind, Vector3 hitPoint, float knockbackScale = 1f, float hitMul = 1f)
		{
			if (_dead || !IsZombieForm)
			{
				return;
			}
			float num = Mathf.Max(0.2f, hitMul);
			float slowFactor;
			float slowDuration;
			float num2;
			if (data != null)
			{
				slowFactor = data.hitSlowFactor;
				slowDuration = data.hitSlowDuration;
				num2 = ((data.knockbackType == KnockbackType.Push || data.knockbackType == KnockbackType.Launch) ? (data.knockbackForce * Mathf.Max(0f, knockbackScale) * num) : 0f);
			}
			else
			{
				ZombieEnemy.GetWeaponStaggerParams(kind, out num2, out slowFactor, out slowDuration);
				if (kind == WeaponKind.Melee)
				{
					num2 = 0f;
				}
				num2 *= num;
			}
			if (slowDuration > 0f && slowFactor < 1f)
			{
				float num3 = ActiveProgression?.GetKnockbackResist() ?? 0f;
				float b = Mathf.Lerp(1f, slowFactor, 1f - num3);
				if (Time.time >= _weaponSlowUntil)
				{
					_weaponSlowFactor = 1f;
				}
				_weaponSlowFactor = Mathf.Min(_weaponSlowFactor, b);
				_weaponSlowUntil = Mathf.Max(_weaponSlowUntil, Time.time + slowDuration);
			}
			float duration = ((data != null) ? data.hitStopDuration : 0.05f) * num;
			ApplyPlayerHitStop(duration);
			if (num2 > 0f)
			{
				Vector3 vector = base.transform.position - hitPoint;
				vector.y = 0f;
				if (vector.sqrMagnitude > 0.001f)
				{
					ApplyKnockback(vector.normalized * num2 * 1.5f);
				}
			}
		}

		public void ApplyWeaponKnockback(KnockbackType type, Vector3 direction, float force, float hitStop)
		{
			if (_dead || !IsZombieForm)
			{
				return;
			}
			if (hitStop > 0f)
			{
				ApplyPlayerHitStop(hitStop);
			}
			if (type != 0 && (type == KnockbackType.Push || type == KnockbackType.Launch))
			{
				direction.y = 0f;
				if (direction.sqrMagnitude < 0.001f)
				{
					direction = -base.transform.forward;
				}
				if (force > 0.001f)
				{
					ApplyKnockback(direction.normalized * force * 1.5f);
				}
			}
		}

		private void ApplyPlayerHitStop(float duration)
		{
			if (!(duration <= 0f))
			{
				duration = Mathf.Min(duration, 0.18f);
				_hitStopUntil = Mathf.Max(_hitStopUntil, Time.time + duration);
			}
		}

		public void ApplyKnockback(Vector3 impulse)
		{
			if (_prog != null)
			{
				impulse *= 1f - (ActiveProgression?.GetKnockbackResist() ?? 0f);
			}
			impulse.y = 0f;
			float magnitude = impulse.magnitude;
			if (magnitude > 8f)
			{
				impulse *= 8f / magnitude;
			}
			_knockPending += impulse;
		}

		private void GrantCarriedThrowables()
		{
			if (!(_prog == null) && _prog.HasPassive(MutationEffect.VaccineBomb) && _bombSkillGranted.Add("vaccine_bomb"))
			{
				AddThrowableAmmo(ThrowableKind.Smoke, 1);
				Debug.Log("[FpsPlayer] \ud83d\udc89 疫苗炸弹（跨回合恢复）—— 获得疫苗弹 ×1");
			}
		}

		private void OnBioSkillGranted(MutationSkillDef def)
		{
			if (def.effect == MutationEffect.VaccineBomb && _bombSkillGranted.Add(def.id))
			{
				AddThrowableAmmo(ThrowableKind.Smoke, 1);
				FocusThrowable(ThrowableKind.Smoke);
				Debug.Log("[FpsPlayer] \ud83d\udc89 学会「疫苗炸弹」—— 获得烟雾弹 ×1");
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

		public void BecomeGhostHunter()
		{
			if (!_isGhostHunter && !_dead && !IsZombieForm)
			{
				_isGhostHunter = true;
				_hp = 8000f;
				SwitchWeapon(2);
				Debug.Log("[BioMatch] \ud83d\udde1\ufe0f 玩家变身为幽灵猎手 —— HP8000 / 强制近战 / 轻1000重4000");
			}
		}

		private void ResolvePendingFallDamage()
		{
			if (!(_pendingFallDrop <= 0f))
			{
				if (_fallJumpBufferedUntil >= Time.time)
				{
					_pendingFallDrop = 0f;
					_fallJumpBufferedUntil = 0f;
					Debug.Log("[FallDamage] 落地后补按跳跃 → 免伤");
				}
				else if (Time.time >= _fallDamageResolveAt)
				{
					float pendingFallDrop = _pendingFallDrop;
					_pendingFallDrop = 0f;
					ApplyFallDamage(pendingFallDrop);
				}
			}
		}

		private void ApplyFallDamage(float drop)
		{
			float num = (drop - 4f) * 4f;
			if (!(num <= 0f) && !_dead)
			{
				Debug.Log($"[FallDamage] 落差 {drop:0.0}m → 伤害 {num:0} HP");
				TakeDamage(num, base.transform.position + Vector3.up * 0.1f);
			}
		}

		public void TakeDamage(float dmg, Vector3 hitPoint)
		{
			TakeDamage(dmg, hitPoint, null, fromMelee: false);
		}

		public void TakeDamage(float dmg, Vector3 hitPoint, ZombieEnemy zombieAttacker)
		{
			TakeDamage(dmg, hitPoint, zombieAttacker, fromMelee: false);
		}

		public void TakeDamage(float dmg, Vector3 hitPoint, ZombieEnemy zombieAttacker, bool fromMelee, UnityEngine.Object directHumanGunSource = null, bool scratchOnly = false)
		{
			if (IsZombieForm && _zombieProxy != null && !scratchOnly)
			{
				_zombieProxy.TakeDamage(dmg, hitPoint, fromMelee, 0f, WeaponKind.Rifle, null, headshot: false, applyStagger: true, fromLocalPlayer: false, isDot: false, directHumanGunSource);
			}
			else
			{
				ApplyResolvedDamage(dmg, hitPoint, zombieAttacker, fromMelee, directHumanGunSource, scratchOnly);
			}
		}

		internal void ApplyResolvedDamage(float dmg, Vector3 hitPoint, ZombieEnemy zombieAttacker, bool fromMelee, UnityEngine.Object directHumanGunSource, bool scratchOnly = false)
		{
			if (_dead || (IsZombieForm && IsRespawning) || (_match != null && !_match.DamageAllowed))
			{
				return;
			}
			if (IsZombieForm && dmg > 0f)
			{
				_zombieProxy?.InterruptStaticRegen();
			}
			if (scratchOnly)
			{
				float value = dmg * (1f - (_prog?.GetDamageTakenReduce() ?? 0f)) * (_prog?.GetGlassCannonTakenMultiplier() ?? 1f);
				_hp -= Mathf.Clamp(value, 0f, Mathf.Max(0f, _hp - 1f));
				_lastCombatTime = Time.time;
				return;
			}
			float num = dmg;
			if (_prog != null)
			{
				_prog.AddEnergyTaken(num);
				if (!IsZombieForm)
				{
					num *= _prog.GetGlassCannonTakenMultiplier();
				}
			}
			_lastCombatTime = Time.time;
			_hp -= num;
			if (zombieAttacker != null && !IsZombieForm)
			{
				Vector3 vector = base.transform.position - zombieAttacker.transform.position;
				vector.y = 0f;
				if (vector.sqrMagnitude < 0.001f)
				{
					vector = -base.transform.forward;
				}
				ApplyKnockback(vector.normalized * 6.5f);
				ApplyPlayerHitStop(0.12f);
				if (Time.time >= _weaponSlowUntil)
				{
					_weaponSlowFactor = 1f;
				}
				_weaponSlowFactor = Mathf.Min(_weaponSlowFactor, 0.45f);
				_weaponSlowUntil = Mathf.Max(_weaponSlowUntil, Time.time + 0.45f);
			}
			if (zombieAttacker != null)
			{
				_lastAttackerName = ((_match != null) ? _match.ZombieDisplayName(zombieAttacker) : zombieAttacker.DisplayName);
			}
			if (!(_hp <= 0f))
			{
				return;
			}
			_hp = 0f;
			if (!IsZombieForm)
			{
				BecomeZombie(zombieAttacker);
				return;
			}
			_painMemorySource = directHumanGunSource;
			BiochemicalZMatch biochemicalZMatch = _match as BiochemicalZMatch;
			if ((object)biochemicalZMatch != null)
			{
				biochemicalZMatch.InvalidateHuntingTarget();
				biochemicalZMatch.SpawnBlackHole(base.transform.position, ActiveProgression);
			}
			if (!fromMelee)
			{
				StartCoroutine(RespawnAsZombie());
			}
			else
			{
				Die();
			}
		}

		private void BecomeZombie(ZombieEnemy attacker)
		{
			ZombieForm zombieForm = ((attacker != null && (attacker.IsMother || attacker.Form == ZombieForm.Terminator)) ? ZombieForm.Evolved : ZombieForm.Normal);
			ZombieClassId id = BioZConfig.RollZombieClass().id;
			(_match as BiochemicalZMatch)?.ApplyInfectionRally(attacker);
			EnterZombieForm(_prog?.ResolveInfectionForm(zombieForm) ?? zombieForm, id, attacker);
		}

		internal void HealZombieFromInfection(float ratio)
		{
			HealZombie(MaxHpLive * ratio);
		}

		internal void HealZombie(float amount)
		{
			if (IsZombieForm && !_dead && !IsRespawning && !(_hp <= 0f))
			{
				float maxHpLive = MaxHpLive;
				if (_hp < maxHpLive)
				{
					_hp = Mathf.Min(maxHpLive, _hp + amount);
				}
			}
		}

		public void InfectAsInitialMother(ZombieClassId family)
		{
			if (!IsZombieForm && !_dead)
			{
				_lastAttackerName = "感染爆发";
				EnterZombieForm(ZombieForm.Mother, family);
			}
		}

		private void EnterZombieForm(ZombieForm tier, ZombieClassId family, ZombieEnemy attacker = null)
		{
			FpsSfx.PlayPlayerInfected();
			CancelPull();
			EndGhostHandPull();
			ClearRoundSkillState();
			IsZombieForm = true;
			_zoomStep = 0;
			_adsActive = false;
			_adsBlend = 0f;
			_burstRemaining = 0;
			ApplyZoom();
			CreateZombieProxy(tier, family, attacker);
			_hp = MaxHpLive;
		}

		private void CreateZombieProxy(ZombieForm tier, ZombieClassId family, ZombieEnemy attacker = null)
		{
			_zombieProxy = ZombieEnemy.Create(base.transform.parent, base.transform.position, tier, this, _match, family, -1f, -1f, buildVisual: false);
			if (_zombieProxy != null)
			{
				ConfigurePlayerZombieProxy(_zombieProxy, _prog);
				_zombieMaxHp = _zombieProxy.MaxHpValue;
				ApplyZombieViewmodel();
			}
			if (_match != null)
			{
				_match.OnPlayerBecameZombie(_zombieProxy, _lastAttackerName, attacker);
			}
		}

		internal void EvolveZombieProxy(ZombieForm next)
		{
			if (IsZombieForm && !(_zombieProxy == null))
			{
				ZombieEnemy zombieProxy = _zombieProxy;
				ZombieClassId classId = zombieProxy.ClassId;
				BioZProgression progression = zombieProxy.Progression;
				EndGhostHandPull();
				CancelPull();
				_zombieProxy = ZombieEnemy.Create(base.transform.parent, base.transform.position, next, this, _match, classId, -1f, -1f, buildVisual: false);
				if (!(_zombieProxy == null))
				{
					ConfigurePlayerZombieProxy(_zombieProxy, progression);
					_match?.RemovePlayerProxy(zombieProxy);
					_zombieMaxHp = _zombieProxy.MaxHpValue;
					_hp = _zombieMaxHp;
					ApplyZombieViewmodel();
					_match?.NotifyPlayerZombieEvolved(next);
				}
			}
		}

		private void ConfigurePlayerZombieProxy(ZombieEnemy proxy, BioZProgression source)
		{
			proxy.IsPlayerProxy = true;
			proxy.enabled = false;
			BioZProgression progression = proxy.Progression;
			if (progression != null)
			{
				progression.IsPlayerControlled = true;
				progression.HealHook = HealZombie;
				progression.AutoCastActiveSkills = false;
				if (source != null)
				{
					progression.ImportLevelFrom(source);
					progression.ImportSkills(source.ExportSkillDefs());
					progression.AddSkillPoints(source.TakeAllSkillPoints());
				}
			}
			Collider[] componentsInChildren = proxy.GetComponentsInChildren<Collider>();
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].isTrigger = true;
			}
			Renderer[] componentsInChildren2 = proxy.GetComponentsInChildren<Renderer>();
			for (int j = 0; j < componentsInChildren2.Length; j++)
			{
				componentsInChildren2[j].enabled = false;
			}
			NavMeshAgent component = proxy.GetComponent<NavMeshAgent>();
			if (component != null)
			{
				component.enabled = false;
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
			StartCoroutine(DeathPoseRoutine(0.7f));
			if (_cc != null)
			{
				_cc.enabled = false;
			}
			Debug.Log("[BioZ] 玩家僵尸被击倒 —— 3s 后复活（近战处决才会真死亡）");
			yield return new WaitForSeconds(3f);
			_respawning = false;
			RestoreFirstPersonCam();
			if (_match != null && _match.IsEnded)
			{
				Die();
				yield break;
			}
			_match?.OnPlayerZombieDowned();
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

		private static void ApplyZombieHandsVmMaterial(List<Renderer> hands)
		{
			if (hands == null || hands.Count == 0)
			{
				return;
			}
			if (_zombieHandsVmMaterial == null)
			{
				Material sharedMaterial = hands[0].sharedMaterial;
				if (sharedMaterial == null)
				{
					return;
				}
				Material material = new Material(sharedMaterial);
				if (material.HasProperty("_Color"))
				{
					material.SetColor("_Color", new Color(1.25f, 1.12f, 1.05f, 1f));
				}
				if (material.HasProperty("_BumpMap"))
				{
					material.SetTexture("_BumpMap", null);
				}
				material.DisableKeyword("_NORMALMAP");
				material.EnableKeyword("_EMISSION");
				if (material.HasProperty("_EmissionColor"))
				{
					material.SetColor("_EmissionColor", new Color(0.18f, 0.1f, 0.08f, 1f));
				}
				_zombieHandsVmMaterial = material;
			}
			for (int i = 0; i < hands.Count; i++)
			{
				if (hands[i] != null)
				{
					hands[i].sharedMaterial = _zombieHandsVmMaterial;
				}
			}
		}

		private void ShowZombieHands()
		{
			if (_zombieHandsVm != null)
			{
				_zombieHandsVm.SetActive(value: true);
				ResetZombieRigPose();
			}
			else
			{
				if (_viewmodelAnchor == null)
				{
					return;
				}
				GameObject zombieManPrefab = ZombieEnemy.ZombieManPrefab;
				if (zombieManPrefab == null)
				{
					Debug.LogWarning("[FpsPlayer] 僵尸手模型缺失：Resources/Zombies/Zombie_Man —— 保留空手");
					return;
				}
				_zombieHandsVm = UnityEngine.Object.Instantiate(zombieManPrefab, _viewmodelAnchor);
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
				_zombieHandsCfgScale = num4;
				_zombieHandsCfgRot = quaternion;
				_zombieHandsCfgPos = transform.localPosition;
				_zombieHandsCfgValid = true;
				Debug.Log($"[FpsPlayer] 僵尸双手已装配：手部渲染器 {list.Count} 个，" + $"网格尺寸 {bounds.size.x:0.00}×{bounds.size.y:0.00}×{bounds.size.z:0.00}m，" + $"双手骨骼间距 {num2:0.00}m，缩放 ×{num4:0.000}，" + "骨骼锚定=" + ((transform2 != null) ? "hand_r" : "包围盒中心"));
			}
		}

		private void FinishZombieHandsSetup(Transform root)
		{
			SkinnedMeshRenderer[] componentsInChildren = root.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].updateWhenOffscreen = true;
			}
			Collider[] componentsInChildren2 = root.GetComponentsInChildren<Collider>(includeInactive: true);
			for (int j = 0; j < componentsInChildren2.Length; j++)
			{
				UnityEngine.Object.Destroy(componentsInChildren2[j]);
			}
			Animator componentInChildren = root.GetComponentInChildren<Animator>(includeInactive: true);
			if (componentInChildren != null)
			{
				componentInChildren.applyRootMotion = false;
				componentInChildren.enabled = false;
			}
			_zombieArmL = null;
			_zombieArmR = null;
			Transform[] componentsInChildren3 = root.GetComponentsInChildren<Transform>(includeInactive: true);
			for (int k = 0; k < componentsInChildren3.Length; k++)
			{
				string text = componentsInChildren3[k].name;
				if (_zombieArmL == null && text.Equals("upperarm_l", StringComparison.OrdinalIgnoreCase))
				{
					_zombieArmL = componentsInChildren3[k];
				}
				else if (_zombieArmR == null && text.Equals("upperarm_r", StringComparison.OrdinalIgnoreCase))
				{
					_zombieArmR = componentsInChildren3[k];
				}
			}
			PoseZombieArm(_zombieArmL, "_l", -1f);
			PoseZombieArm(_zombieArmR, "_r", 1f);
			_zombieArmLBasePos = ((_zombieArmL != null) ? _zombieArmL.localPosition : Vector3.zero);
			_zombieArmRBasePos = ((_zombieArmR != null) ? _zombieArmR.localPosition : Vector3.zero);
			_zombieRigBasePos = root.localPosition;
			_zombieRigBaseRot = root.localRotation;
			_zombieArmLBaseRot = ((_zombieArmL != null) ? _zombieArmL.localRotation : Quaternion.identity);
			_zombieArmRBaseRot = ((_zombieArmR != null) ? _zombieArmR.localRotation : Quaternion.identity);
			_zombieRigBaseValid = true;
		}

		private void PoseZombieArm(Transform arm, string suffix, float side)
		{
			if (arm == null)
			{
				return;
			}
			Transform transform = arm.Find("lowerarm" + suffix + "/hand" + suffix);
			if (!(transform == null))
			{
				Transform transform2 = _camera.transform;
				Transform transform3 = transform.Find("middle_01" + suffix);
				Transform transform4 = transform.Find("index_01" + suffix);
				Transform transform5 = transform.Find("pinky_01" + suffix);
				if (transform3 != null && transform4 != null && transform5 != null)
				{
					Vector3 vector = transform3.position - transform.position;
					Vector3 rhs = (transform5.position - transform4.position) * side;
					Quaternion rotation = Quaternion.LookRotation(vector, Vector3.Cross(vector, rhs));
					arm.rotation = transform2.rotation * Quaternion.Euler(5f, (0f - side) * 10f, side * 12f) * Quaternion.Inverse(rotation) * arm.rotation;
				}
				Vector3 vector2 = transform2.TransformPoint(new Vector3(side * 0.21f, -0.23f, 0.62f));
				arm.localPosition += arm.parent.InverseTransformVector(vector2 - transform.position);
			}
		}

		private void ResetZombieRigPose()
		{
			if (_zombieRigBaseValid && !(_zombieHandsVm == null))
			{
				Transform obj = _zombieHandsVm.transform;
				obj.localPosition = _zombieRigBasePos;
				obj.localRotation = _zombieRigBaseRot;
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
		}

		public void SyncZombieSkillsBack()
		{
			if (IsZombieForm && !(_zombieProxy == null))
			{
				BioZProgression progression = _zombieProxy.Progression;
				if (!(progression == null) && !(_prog == null))
				{
					_prog.ImportLevelFrom(progression);
					_prog.ImportSkills(progression.ExportSkillDefs());
					_prog.AddSkillPoints(progression.TakeAllSkillPoints());
					Debug.Log($"[BioZ] 僵尸形态结束 —— 技能表已合并回人类成长线（人类现持有 {_prog.Skills.Count} 项，技能点 {_prog.SkillPoints}/40）");
				}
			}
		}

		private void Die()
		{
			_dead = true;
			CancelPull();
			EndGhostHandPull();
			_cc.enabled = false;
			_zoomStep = 0;
			_adsActive = false;
			_adsBlend = 0f;
			ApplyZoom();
			if (IsZombieForm && _zombieProxy != null)
			{
				SyncZombieSkillsBack();
				_match?.RemovePlayerProxy(_zombieProxy);
				_zombieProxy = null;
			}
			if (_match != null)
			{
				_match.OnPlayerDied(_lastAttackerName);
			}
			HideFirstPersonVisuals();
			StartCoroutine(DeathCamRoutine());
		}

		private void StartSpectateCamera()
		{
			if (!(_camera == null))
			{
				_spectating = true;
				_camera.transform.SetParent(null, worldPositionStays: true);
				_camera.fieldOfView = _baseFov;
				HideFirstPersonVisuals();
			}
		}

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

		private IEnumerator DeathCamRoutine()
		{
			yield return DeathPoseRoutine(0.9f);
			yield return new WaitForSecondsRealtime(0.45f);
			StartSpectateCamera();
		}

		private IEnumerator DeathPoseRoutine(float duration)
		{
			if (_camera == null)
			{
				yield break;
			}
			Transform cam = _camera.transform;
			Quaternion r0 = cam.localRotation;
			Quaternion r1 = r0 * Quaternion.Euler(0f, 0f, 76f);
			float eye0 = ((_eyeHeightNode != null) ? _eyeHeightNode.localPosition.y : _camBaseEyeLocalY);
			float t = 0f;
			while (t < duration)
			{
				t += Time.unscaledDeltaTime;
				float t2 = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration));
				cam.localRotation = Quaternion.Slerp(r0, r1, t2);
				if (_eyeHeightNode != null)
				{
					Vector3 localPosition = _eyeHeightNode.localPosition;
					localPosition.y = Mathf.Lerp(eye0, 0.3f, t2);
					_eyeHeightNode.localPosition = localPosition;
				}
				yield return null;
			}
		}

		private void RestoreFirstPersonCam()
		{
			if (_camera != null)
			{
				_camera.transform.localRotation = Quaternion.identity;
			}
			if (_eyeHeightNode != null)
			{
				Vector3 localPosition = _eyeHeightNode.localPosition;
				localPosition.y = _camBaseEyeLocalY;
				_eyeHeightNode.localPosition = localPosition;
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

		private Vector3 GetZombieSkullAimPoint()
		{
			if (_camera == null)
			{
				return base.transform.position + base.transform.forward * 5f + Vector3.up * 0.5f;
			}
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			if (Physics.Raycast(_camera.transform.position, _camera.transform.forward, out var hitInfo, 20f, layerMask, QueryTriggerInteraction.Ignore) && !hitInfo.collider.transform.IsChildOf(base.transform))
			{
				return hitInfo.point + Vector3.up * 0.2f;
			}
			return _camera.transform.position + _camera.transform.forward * 8f;
		}

		private void HandleZombieClaw(FpsInput input)
		{
			bool adsPressed = input.AdsPressed;
			if ((adsPressed || input.FirePressed || input.FireHeld) && !(Time.time < _clawReadyUntil))
			{
				MercAIController mercAIController = ((_match != null) ? _match.GetNearestAliveMerc(base.transform.position, respectSmoke: false) : null);
				float num = ((_match is BiochemicalZMatch) ? 1.4499999f : 1.4f);
				float num2 = ActiveProgression?.ScratchReach(num) ?? num;
				bool flag = mercAIController != null && !mercAIController.IsDead && Vector3.Distance(base.transform.position, mercAIController.transform.position) <= num2 && !BotPerception.WorldLineBlocked(base.transform.position + Vector3.up, mercAIController.transform.position + Vector3.up);
				_clawReadyUntil = Time.time + (flag ? 0.9f : 0.5f);
				PlayMeleeSwing(adsPressed);
				FpsSfx.PlayClawWhoosh();
				if (flag)
				{
					ZombieFx.Blood(mercAIController.transform.position + Vector3.up * 1.2f, (base.transform.position - mercAIController.transform.position).normalized, 10);
					mercAIController.TakeDamage(9999f, mercAIController.transform.position, _zombieProxy);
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

		internal static void ResolveWeaponAsset(WeaponKind kind, out string prefabPath, out string controllerPath, out string avatarPath, out string gunMeshName)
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
			GameObject gameObject2 = null;
			WeaponData data = weapon.Data;
			if (data != null)
			{
				if (!string.IsNullOrEmpty(data.viewPrefabResourcePath))
				{
					prefabPath = data.viewPrefabResourcePath;
				}
				if (!string.IsNullOrEmpty(data.animatorControllerPath))
				{
					controllerPath = data.animatorControllerPath;
				}
				if (!string.IsNullOrEmpty(data.avatarPath))
				{
					avatarPath = data.avatarPath;
				}
				if (!string.IsNullOrEmpty(data.gunMeshName))
				{
					gunMeshName = data.gunMeshName;
				}
				if (data.viewPrefab != null)
				{
					gameObject2 = data.viewPrefab;
				}
			}
			if (gameObject2 == null && prefabPath != null)
			{
				gameObject2 = Resources.Load<GameObject>(prefabPath);
			}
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
				for (int j = 0; j < componentsInChildren2.Length; j++)
				{
					componentsInChildren2[j].gameObject.layer = num;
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
				float value;
				if (gunRenderer == null)
				{
					value = 0.25f;
				}
				else
				{
					Vector3 size = gunRenderer.localBounds.size;
					float num2 = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
					value = ((num2 >= 0.2f && num2 <= 4f) ? (num / num2) : 0.25f);
					Debug.Log($"[FpsPlayer] viewmodel 比例: {kind} 枪体长度={num2:0.000}m 目标={num:0.00}m " + $"→ scale={Mathf.Clamp(value, 0.05f, 1f):0.000} ({vm.name})");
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
			for (int j = 0; j < componentsInChildren2.Length; j++)
			{
				UnityEngine.Object.Destroy(componentsInChildren2[j].gameObject);
			}
			Rigidbody[] componentsInChildren3 = vm.GetComponentsInChildren<Rigidbody>(includeInactive: true);
			for (int k = 0; k < componentsInChildren3.Length; k++)
			{
				UnityEngine.Object.Destroy(componentsInChildren3[k]);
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
			if (IsZombieForm)
			{
				if (_zombieRigBaseValid && !(_zombieHandsVm == null))
				{
					if (_meleeSwingCo != null)
					{
						StopCoroutine(_meleeSwingCo);
						_meleeSwingCo = null;
					}
					ResetZombieRigPose();
					_meleeSwingCo = StartCoroutine(ZombieClawRoutine(heavy));
				}
				return;
			}
			Transform transform = null;
			if (_viewmodels != null && _weaponIndex < _viewmodels.Length && _viewmodels[_weaponIndex] != null)
			{
				transform = _viewmodels[_weaponIndex].transform;
			}
			if (!(transform == null))
			{
				if (_meleeSwingCo != null)
				{
					StopCoroutine(_meleeSwingCo);
				}
				_meleeSwingCo = StartCoroutine(MeleeSwingRoutine(transform, heavy));
			}
		}

		private IEnumerator ZombieClawRoutine(bool heavy)
		{
			bool left = heavy || _nextZombieLightIsLeft;
			bool right = heavy || !_nextZombieLightIsLeft;
			if (!heavy)
			{
				_nextZombieLightIsLeft = !_nextZombieLightIsLeft;
			}
			float wind = (heavy ? 0.11f : 0.05f);
			float reach = (heavy ? 0.25f : 0.16f);
			float duration = (heavy ? 0.48f : 0.42f);
			for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
			{
				float stroke = ((elapsed < wind) ? Mathf.SmoothStep(0f, -0.25f, elapsed / wind) : ((elapsed < reach) ? Mathf.SmoothStep(-0.25f, 1f, (elapsed - wind) / (reach - wind)) : Mathf.SmoothStep(1f, 0f, (elapsed - reach) / (duration - reach))));
				if (left)
				{
					ApplyZombieClawPose(_zombieArmL, _zombieArmLBasePos, _zombieArmLBaseRot, -1f, stroke, heavy);
				}
				if (right)
				{
					ApplyZombieClawPose(_zombieArmR, _zombieArmRBasePos, _zombieArmRBaseRot, 1f, stroke, heavy);
				}
				yield return null;
			}
			ResetZombieRigPose();
			_meleeSwingCo = null;
		}

		private void ApplyZombieClawPose(Transform arm, Vector3 basePos, Quaternion baseRot, float side, float stroke, bool heavy)
		{
			if (!(arm == null))
			{
				Transform transform = _camera.transform;
				Transform parent = arm.parent;
				Vector3 vector = new Vector3((0f - side) * 0.1f, 0.08f, heavy ? 0.36f : 0.26f) * stroke;
				arm.localPosition = basePos + parent.InverseTransformVector(transform.TransformVector(vector));
				Quaternion quaternion = Quaternion.Inverse(parent.rotation) * transform.rotation;
				Quaternion quaternion2 = Quaternion.Euler(30f * stroke, (0f - side) * 14f * stroke, side * 22f * stroke);
				arm.localRotation = quaternion * quaternion2 * Quaternion.Inverse(quaternion) * baseRot;
			}
		}

		private IEnumerator MeleeSwingRoutine(Transform t, bool heavy)
		{
			Vector3 basePos = t.localPosition;
			Quaternion baseRot = t.localRotation;
			_meleeSwingSide = -_meleeSwingSide;
			float num = _meleeSwingSide;
			float num2 = (_meleeHandsRig ? 0.55f : 1f);
			if (heavy)
			{
				Vector3 vector = new Vector3(num * -0.13f, 0.05f, -0.22f);
				Vector3 windPos = basePos + vector * num2;
				Quaternion windRot = baseRot * Quaternion.Euler(40f, num * -50f, num * 30f);
				float windDur = 0.42f;
				float tt5 = 0f;
				while (tt5 < windDur)
				{
					tt5 += Time.deltaTime;
					float num3 = Mathf.Clamp01(tt5 / windDur);
					num3 = 1f - (1f - num3) * (1f - num3);
					float num4 = ((tt5 > windDur - 0.15f) ? (Mathf.Sin(tt5 * 62f) * 0.007f * num2) : 0f);
					t.localPosition = Vector3.Lerp(basePos, windPos, num3) + Vector3.right * num4;
					t.localRotation = Quaternion.Slerp(baseRot, windRot, num3);
					yield return null;
				}
				t.localPosition = windPos;
				t.localRotation = windRot;
				yield return null;
				Vector3 vector2 = new Vector3(num * 0.16f, -0.04f, 0.34f);
				Vector3 outPos2 = basePos + vector2 * num2;
				Quaternion outRot2 = baseRot * Quaternion.Euler(-30f, num * 55f, num * -48f);
				float strikeDur2 = 0.12f;
				tt5 = 0f;
				while (tt5 < strikeDur2)
				{
					tt5 += Time.deltaTime;
					float num5 = Mathf.Clamp01(tt5 / strikeDur2);
					num5 *= num5;
					t.localPosition = Vector3.Lerp(windPos, outPos2, num5);
					t.localRotation = Quaternion.Slerp(windRot, outRot2, num5);
					yield return null;
				}
				float heavyBack2 = 0.32f;
				tt5 = 0f;
				while (tt5 < heavyBack2)
				{
					tt5 += Time.deltaTime;
					float num6 = Mathf.Clamp01(tt5 / heavyBack2);
					num6 = 1f - (1f - num6) * (1f - num6);
					t.localPosition = Vector3.Lerp(outPos2, basePos, num6);
					t.localRotation = Quaternion.Slerp(outRot2, baseRot, num6);
					yield return null;
				}
			}
			else
			{
				Vector3 vector3 = new Vector3(num * 0.1f, -0.02f, 0.22f);
				Vector3 outPos2 = basePos + vector3 * num2;
				Quaternion outRot2 = baseRot * Quaternion.Euler(-18f, num * 35f, num * -30f);
				float heavyBack2 = 0.09f;
				float strikeDur2 = 0.2f;
				float tt5 = 0f;
				while (tt5 < heavyBack2)
				{
					tt5 += Time.deltaTime;
					float num7 = Mathf.Clamp01(tt5 / heavyBack2);
					num7 *= num7;
					t.localPosition = Vector3.Lerp(basePos, outPos2, num7);
					t.localRotation = Quaternion.Slerp(baseRot, outRot2, num7);
					yield return null;
				}
				tt5 = 0f;
				while (tt5 < strikeDur2)
				{
					tt5 += Time.deltaTime;
					float num8 = Mathf.Clamp01(tt5 / strikeDur2);
					num8 = 1f - (1f - num8) * (1f - num8);
					t.localPosition = Vector3.Lerp(outPos2, basePos, num8);
					t.localRotation = Quaternion.Slerp(outRot2, baseRot, num8);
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
				Renderer renderer = ((transform != null) ? transform.GetComponent<Renderer>() : null);
				if (renderer == null && transform != null)
				{
					renderer = transform.GetComponentInChildren<Renderer>(includeInactive: true);
				}
				if (renderer != null)
				{
					return renderer;
				}
			}
			Renderer renderer2 = null;
			float num = float.MinValue;
			Vector3 vector = ((Camera.main != null) ? Camera.main.transform.forward : Vector3.forward);
			Renderer[] componentsInChildren = vm.GetComponentsInChildren<Renderer>(includeInactive: true);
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
			if (weapon != null && weapon.ReloadSound != null)
			{
				FpsSfx.PlayCustom2D(weapon.ReloadSound, 0.7f);
			}
			else
			{
				FpsSfx.PlayReload(weapon);
			}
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
			float num = ((_prog != null) ? Mathf.Max(1f, _prog.GetReloadSpeedMul()) : 1f);
			_reloadTargetDuration = (weapon.UsesShellReload ? Mathf.Max(0.35f, 0.05f) : Mathf.Max(weapon.ReloadTime, 0.1f)) / num;
			int num2 = Animator.StringToHash("Reload");
			if (currentViewAnimator.HasState(0, num2))
			{
				currentViewAnimator.speed = 1f;
				currentViewAnimator.CrossFade(num2, 0.08f);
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
			if (gameObject == null)
			{
				yield break;
			}
			Transform t = gameObject.transform;
			Vector3 basePos = t.localPosition;
			Quaternion baseRot = t.localRotation;
			float dur2 = ((weapon != null && weapon.UsesShellReload) ? 0.35f : Mathf.Max(0.2f, weapon?.ReloadTime ?? 2f));
			float num = ((_prog != null) ? Mathf.Max(1f, _prog.GetReloadSpeedMul()) : 1f);
			dur2 /= num;
			float e = 0f;
			while (weapon == null || weapon.IsReloading)
			{
				e += Time.deltaTime;
				float num2 = Mathf.Sin(Mathf.Clamp01(e / dur2) * MathF.PI);
				t.localPosition = basePos + new Vector3(-0.02f, -0.16f, -0.05f) * num2;
				t.localRotation = baseRot * Quaternion.Euler(-22f * num2, 8f * num2, 12f * num2);
				if (e >= dur2)
				{
					if (weapon == null || !weapon.UsesShellReload)
					{
						break;
					}
					e = 0f;
				}
				yield return null;
			}
			if (t != null)
			{
				t.localPosition = basePos;
				t.localRotation = baseRot;
			}
		}

		private void RestartShellReloadAnimation(WeaponBase weapon)
		{
			if (!(_reloadAnim == null))
			{
				int num = Animator.StringToHash("Reload");
				if (_reloadAnim.HasState(0, num))
				{
					_reloadSpeedSynced = false;
					float num2 = ((_prog != null) ? Mathf.Max(1f, _prog.GetReloadSpeedMul()) : 1f);
					_reloadTargetDuration = Mathf.Max(0.35f, 0.05f) / num2;
					_reloadAnim.speed = 1f;
					_reloadAnim.CrossFade(num, 0.05f);
				}
			}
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
			float hp = Mathf.Max(0f, _hp);
			WeaponBase currentWeapon = CurrentWeapon;
			bool flag = currentWeapon?.IsMelee ?? true;
			bool flag2 = currentWeapon != null && currentWeapon.Kind == WeaponKind.Throwable;
			bool flag3 = currentWeapon?.InfiniteReserve ?? false;
			if (currentWeapon != _hudWeapon || flag != _hudMelee || flag3 != _hudInfinite || (!flag && (currentWeapon.CurrentAmmo != _hudMag || currentWeapon.ReserveAmmo != _hudReserve)))
			{
				_hudWeapon = currentWeapon;
				_hudMelee = flag;
				_hudInfinite = flag3;
				if (!flag)
				{
					_hudMag = currentWeapon.CurrentAmmo;
					_hudReserve = currentWeapon.ReserveAmmo;
				}
				_hudAmmoText = (flag ? "--" : (flag2 ? $"×{currentWeapon.CurrentAmmo}" : (flag3 ? $"{currentWeapon.CurrentAmmo}/无限" : $"{currentWeapon.CurrentAmmo}/{currentWeapon.ReserveAmmo}")));
			}
			string hudAmmoText = _hudAmmoText;
			ZombieEnemy zombieEnemy = (IsZombieForm ? _zombieProxy : null);
			if (currentWeapon != _hudLabelWeapon || zombieEnemy != _hudLabelProxy)
			{
				_hudLabelWeapon = currentWeapon;
				_hudLabelProxy = zombieEnemy;
				_hudWeaponLabel = ((zombieEnemy != null) ? zombieEnemy.ClassName : ((currentWeapon != null) ? currentWeapon.Name : "--"));
			}
			_hud.SetState(hp, hudAmmoText, _hudWeaponLabel ?? ((currentWeapon != null) ? currentWeapon.Name : "--"), Time.time < _damageBoostUntil);
			_hud.SetCrateHint(!_dead && _match != null && _match.CanInteractCrate(this));
			bool flag4 = currentWeapon != null && currentWeapon.Kind == WeaponKind.Sniper && _zoomStep == 0 && !IsZombieForm && !_dead;
			bool flag5 = (_zoomStep > 0 && !IsZombieForm && !_dead) || flag4;
			_hud.SetCrosshairVisible(!flag5);
		}
	}
}
