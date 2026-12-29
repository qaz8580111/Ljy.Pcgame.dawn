using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Scene;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Dawn.Gameplay.FPS
{
	public class ZombieEnemy : MonoBehaviour, IDamageable, IKnockbackReceiver
	{
		private enum State
		{
			Idle,
			Chase,
			Attack,
			Die
		}

		public enum HitZone
		{
			Head,
			Torso,
			Limb
		}

		private State _state;

		private float _stateTimer;

		private bool _hpEnraged;

		private float _rageUntil;

		private float _rageFactor = 1f;

		private bool _isMother;

		private ZombieForm _form;

		private float _spawnInvulnUntil;

		private float _totalDamageTaken;

		private float _maxHp;

		private float _hp;

		private float _speed;

		private float _attackDamage;

		private float _jumpMul = 1f;

		private float _defenseMul = 1f;

		private float _lightDamage = -1f;

		private float _heavyDamage = -1f;

		private int _heavyEveryN;

		private int _attackCounter;

		private float _idleTimer;

		private bool _isMovingNow;

		private Vector3 _regenLastPos;

		private bool _regenPosInit;

		private const int MaxHounds = 1;

		private const float HoundSpawnInterval = 30f;

		private const float HoundVisualScale = 0.62f;

		private bool _isHound;

		private bool _houndSkillInit;

		private float _houndSpawnTimer;

		private readonly List<ZombieEnemy> _hounds = new List<ZombieEnemy>(1);

		private Vector3 _pendingSkullAim;

		private bool _hasPendingSkullAim;

		private float _skillGReadyAt;

		private float _shieldUntil;

		private float _speedBoostUntil;

		private float _skillGCheckTimer;

		private const float AttackInterval = 1.2f;

		private const float AttackRange = 1f;

		private const float AttackHitTolerance = 0.05f;

		private const float StandoffRange = 1.6f;

		private const float MaxMeleeVerticalGap = 1.2f;

		private const float LadderReachBonus = 0.9f;

		private const float MeleeExecuteRatio = 0.1f;

		private const float EnrageHpRatio = 0.3f;

		private const float EnrageMultiplier = 1.5f;

		private const float DestroyDelay = 3.2f;

		private Color _baseColor;

		private float _flashUntil;

		private float _lean;

		private float _lungeUntil;

		private Quaternion _baseRot;

		private Transform _player;

		private BiochemicalMatchBase _match;

		private NavMeshAgent _agent;

		private RageSkill _rageSkill;

		private StompSkill _stompSkill;

		private const string ZombieManRes = "Zombies/Zombie_Man";

		private const string NecroMotherRes = "Zombies/NecroZomb_Mother";

		private const string HoundRes = "Zombies/Zombie_Hound";

		private static GameObject _cachedManPrefab;

		private static GameObject _cachedMotherPrefab;

		private static GameObject _cachedHoundPrefab;

		private static readonly Dictionary<ZombieClassId, GameObject> _cachedClassPrefabs = new Dictionary<ZombieClassId, GameObject>();

		private const string WalkMotionClipName = "Walk fwd 02";

		private static AnimationClip _walkMotionClip;

		private static readonly Dictionary<GameObject, RuntimeAnimatorController> _walkOverrideControllers = new Dictionary<GameObject, RuntimeAnimatorController>();

		private const float TierEvolvedScale = 1.1f;

		private const float TierMotherScale = 1.22f;

		private static readonly Color EvolvedMutationGlow = new Color(0.25f, 0.06f, 0.32f);

		private static readonly Color MotherMutationGlow = new Color(0.52f, 0.22f, 0.04f);

		private static readonly Color HandEmissionLift = new Color(0.18f, 0.09f, 0.07f);

		private static readonly Color MutationWoundColor = new Color(0.3f, 0.035f, 0.045f);

		private static Material _evolvedMutationMat;

		private static Material _motherMutationMat;

		private static Material _mutationWoundMat;

		private static Material _mutationBoneMat;

		private static readonly Color EvolvedFxColor = new Color(0.72f, 0.3f, 1f);

		private static readonly Color MotherFxColor = new Color(1f, 0.7f, 0.12f);

		private static readonly Color RageFxColor = new Color(1f, 0.18f, 0.06f);

		private static readonly Color TerminatorFxColor = new Color(0.55f, 0.7f, 1f);

		private static readonly Color ShadowBarbieFxColor = new Color(0.58f, 0.32f, 0.95f);

		private static readonly Color WitchFxColor = new Color(0.45f, 0.9f, 0.35f);

		private const float SkillLabelRange = 20f;

		private const float AiMaxSkillSpeedMul = 1.8f;

		private float _skillFxTimer;

		private static bool _renderWarmed;

		private const int MaxPooledBodiesPerPrefab = 12;

		private static readonly Dictionary<GameObject, Stack<GameObject>> _bodyPools = new Dictionary<GameObject, Stack<GameObject>>();

		private static Transform _bodyPoolRoot;

		private GameObject _body;

		private bool _hasModel;

		private Animator _animator;

		private Transform _headBone;

		private float _bodyScale = 1f;

		private Vector3 _headHitOffset;

		private Vector3 _headHitHalf;

		private Transform _torsoBone;

		private Vector3 _torsoHitOffset;

		private Vector3 _torsoHitHalf;

		private bool _torsoHitCalibrated;

		private Renderer[] _renderers;

		private float[] _handTintMul;

		private Renderer _fallbackRenderer;

		private MaterialPropertyBlock _mpb;

		private string _currentAnimState;

		private string _idleState;

		private string _walkState;

		private string _attackState;

		private string _hitState;

		private string _dieState;

		private bool _fakeDeathFall;

		private Transform _motionRoot;

		private Vector3 _motionRootBindPos;

		private Transform _hipsBone;

		private Vector3 _hipsBindLocalPos;

		private const float HipsDriftDeadband = 0.35f;

		private readonly List<Transform> _mutationRoots = new List<Transform>();

		private static readonly Dictionary<GameObject, Vector3> _motionRootBindByPrefab = new Dictionary<GameObject, Vector3>();

		private const float MotionRootDeadband = 0.05f;

		private const float DestinationSnapRadius = 4f;

		private float _noPathTimer;

		private Transform _upperArmL;

		private Transform _upperArmR;

		private Quaternion _upperArmLSmoothed;

		private Quaternion _upperArmRSmoothed;

		private bool _upperArmSmoothReady;

		private const float WalkArmSwingKeep = 0.35f;

		private const float WalkArmSmoothRate = 6f;

		private float _attackAnimUntil;

		private float _attackClipLength = 0.5f;

		private float _attackAnimSpeed = 1f;

		private float _walkClipLength;

		private bool _walkOverrideApplied;

		private float _hitAnimUntil;

		private float _hitStopUntil;

		private float _staggerUntil;

		private float _hitStopNextAt;

		private float _hitStack;

		private float _hitStackAt;

		private readonly List<KeyValuePair<object, float>> _recentHitters = new List<KeyValuePair<object, float>>(4);

		private const float HitStackWindow = 1.6f;

		private const float HitStackDecayPerSec = 1.2f;

		private const float HitStackMax = 2.4f;

		private float _weaponSlowUntil;

		private float _weaponSlowFactor = 1f;

		private int _baseAvoidancePriority = 50;

		private string _lastAttackerName;

		private float _windupUntil;

		private float _lastDamagedTime = -999f;

		private Color _lastEmission = new Color(-1f, -1f, -1f);

		private Color _lastTint = new Color(-1f, -1f, -1f);

		private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

		private static readonly int MainColorId = Shader.PropertyToID("_Color");

		private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

		private float _flankOffset;

		private Vector3 _rallyPos;

		private float _rallyTime = -999f;

		private float _destTimer;

		private NavMeshPath _destReachPath;

		private NavMeshPath _routeCheckPath;

		private float _reachEndCheckAt;

		private Vector3 _reachEndCheckTarget;

		private bool _reachEndCheckResult;

		private Vector3 _navRedirectedDest;

		private Vector3 _navRedirectedRaw;

		private bool _navDestRedirected;

		private Action<ZombieRoarEvent> _onRoar;

		private Action _unsubRoar;

		private ZombieClassId _classId;

		private ZombieClassDef _classDef;

		private BioZProgression _prog;

		private float _heroBerserkUntil = -999f;

		private float _knockUntil;

		private Vector3 _knockDir;

		private float _knockSpeed;

		private float _stackExemptUntil = -999f;

		private float _fleshShieldUntil;

		private float _fleshShieldHp;

		private GameObject _fleshShieldVisual;

		private Transform[] _fleshShieldPlates;

		private Vector3[] _fleshShieldPlateScales;

		private static Material _fleshShieldPlateMat;

		private bool _ghostHandActive;

		private float _ghostHandEndAt;

		private FpsPlayerController _ghostHandPlayer;

		private MercAIController _ghostHandMerc;

		private float _ghostHandMissUntil;

		private Vector3 _ghostHandMissEnd;

		private LineRenderer _ghostHandLine;

		private Transform _ghostHandTip;

		private static Material _ghostHandMat;

		private float _ghostHandAutoCheckAt;

		private float _stealthPulseUntil = -999f;

		private Vector3 _climbTarget;

		private float _navRetryTimer;

		private float _physicalLedgeUntil;

		private NavMeshPath _verticalPath;

		private NavMeshPath _stagePath;

		private float _verticalProbeTimer;

		private bool _targetUnreachable;

		private Vector3 _verticalApproach;

		private float _jumpStageRetryAt;

		private bool _verticalApproachIsJumpStage;

		private float _verticalHopTimer;

		private float _siegeOrbitAngle;

		private float _verticalProgressTimer;

		private Vector3 _verticalLastPos;

		private float _justClimbedUntil;

		private float _stackBaseUntil;

		private float _stackTryTimer;

		private bool _pendingLeap;

		private Vector3 _pendingLeapFrom;

		private Vector3 _pendingLeapLanding;

		private float _pendingLeapRise;

		private float _wallWaitUntil;

		private int _wallFailCount;

		private static Vector3 _sharedSiegePoint;

		private static Vector3 _sharedSiegeTarget;

		private static float _sharedSiegeUntil;

		private const float CorridorProbeInterval = 0.5f;

		private const float CorridorHalfWidth = 2.4f;

		private const float CorridorArriveDist = 2.2f;

		private const float CorridorTokenSeconds = 2.2f;

		private const float CorridorDropMin = 0.55f;

		private static readonly RaycastHit[] _corridorHits = new RaycastHit[16];

		private static Vector3 _corridorCacheTarget;

		private static Vector3 _corridorCacheEntry;

		private static float _corridorCacheUntil;

		private static ZombieEnemy _corridorTokenHolder;

		private static float _corridorTokenUntil;

		private Vector3 _corridorEntry;

		private bool _corridorMode;

		private float _corridorProbeTimer;

		private float _vLogUntil;

		private float _baseMaxHp;

		private float _rootUntil;

		private Transform _hpBarRoot;

		private Vector3 _hpBarBaseLocalPos;

		private Transform _hpBarFill;

		private Renderer _hpBarFillRenderer;

		private float _hpBarLastRatio = -1f;

		private bool _hpBarLastShielded;

		private const float HpBarWidth = 0.85f;

		private const float HpBarInnerWidth = 0.81f;

		private static Shader _hpBarShader;

		private static Material _hpBarBgMaterial;

		private static Material _hpBarFillMaterial;

		private static Mesh _hpBarQuadMesh;

		private static Camera _cachedCamera;

		private MaterialPropertyBlock _hpBarMpb;

		private Quaternion _headAxesInBone;

		private Quaternion _headCalibRot = Quaternion.identity;

		private float _diagTimer;

		private Vector3 _diagLastPos;

		private int _diagCount;

		private int _dbgWarpCount;

		private float _touchInfectTimer;

		private Vector3 _lungeOrigin;

		private Vector3 _lungeDirection;

		private float _lungeDistance;

		private Vector3 _chaseDest;

		private float _stuckTimer;

		private Vector3 _stuckPos;

		private bool _usedAirJump;

		private float _hopTime;

		private float _hopDur = 0.6f;

		private Vector3 _hopFrom;

		private Vector3 _hopTo;

		private float _hopArc = 0.9f;

		private bool _hopAgentUpdatePos = true;

		private bool _hopAgentSuspended;

		private float _hopVisualSuppressUntil;

		private Vector3 _bodyRestLocalPos;

		private CapsuleCollider _rootCol;

		private Vector3 _baseColliderCenter;

		private Vector3 _visualWallOffset;

		private float _depenTimer;

		private static readonly Collider[] _depenBuf = new Collider[16];

		private GameObject _wallProbeGo;

		private CapsuleCollider _wallProbeCol;

		private static readonly HashSet<Collider> _wallProbes = new HashSet<Collider>();

		private float _ledgeProbeTimer;

		private Vector3 _guardPos;

		private bool _guardInit;

		private float _physicsBlockedTime;

		private float _bodyContactUntil;

		private float _nextHopTry;

		private Vector3 _visualWallTarget;

		private static readonly Color FleshShieldFxColor = new Color(0.55f, 0.12f, 0.09f);

		private static readonly Color GhostHandFxColor = new Color(0.75f, 0.25f, 0.95f);

		private const float GhostHandChestHeight = 1.2f;

		public const float WeaponKnockbackScale = 0.45f;

		private float _houndNextRoute;

		private NavMeshPath _houndProbePath;

		private NavMeshPath _houndChosenPath;

		private float _locomotionSpeed;

		private bool _locomotionMoving;

		private bool _hasLocomotionSample;

		private Vector3 _lastLocomotionPosition;

		private float _footstepMeter;

		private float? _ordinaryStoppingDistance;

		private const float NoIdleWatchdogSeconds = 3f;

		private const float NoIdleMinMove = 0.5f;

		private Vector3 _idleGuardPos;

		private float _idleGuardSince;

		private bool _idleGuardPrimed;

		private BspLadderVolume _chaseLadder;

		private BspLadderVolume _failedLadder;

		private readonly Vector3[] _ladderRoute = new Vector3[5];

		private Vector3 _ladderEntry;

		private Vector3 _ladderGoal;

		private float _ladderProbeAt;

		private float _ladderApproachUntil;

		private float _ladderRetryAt;

		private int _ladderStep;

		private bool _ladderReturning;

		private Vector3 _ladderStallPos;

		private float _ladderStallAt;

		private const float LadderStallSeconds = 0.6f;

		private float _pathPendingAt;

		private Vector3 _moveStallPos;

		private float _moveStallSince;

		private Vector3 _rimEntry;

		private float _rimProbeAt;

		private bool _onRim;

		private Vector3 _rimGoal;

		private bool _corridorDirect;

		private static readonly float[] HeightShortcutOffsets = new float[5] { 1.15f, 2f, 3f, 4f, 5f };

		private float _nextHeightShortcut;

		private float _nextDropTry;

		private float _nextDropChaseTry;

		private readonly Vector3[] _ringCandidates = new Vector3[8];

		private readonly float[] _ringDistances = new float[8];

		private float _nextClawAt;

		private Transform _observedHuman;

		private Vector3 _observedPosition;

		private Vector3 _observedVelocity;

		private float _observedAt;

		private static readonly ProfilerMarker InterceptProbeMarker = new ProfilerMarker("Dawn.BOT.ZombieIntercept");

		private float _nextInterceptProbe;

		private Vector3 _interceptPoint;

		private bool _hasIntercept;

		private NavMeshPath _interceptPath;

		private Vector3 _lastKnownHuman;

		private float _lastKnownHumanUntil;

		private Vector3 _sightingPoint;

		private float _sightingAt = float.NegativeInfinity;

		private float _searchNext;

		private float _searchTimeout;

		private bool _responding;

		private NavMeshPath _humanSearchPath;

		private NavMeshPath _patrolFallbackPath;

		private Vector3 _responsePoint;

		private Vector3 _patrolLastPos;

		private float _patrolProgressAt;

		private static int _sightingSignalVersion;

		private static Vector3 _sightingSignalPoint;

		private static float _sightingSignalTime = float.NegativeInfinity;

		private static BiochemicalMatchBase _sightingSignalMatch;

		private int _sightingSignalSeen;

		private bool _targetDirectlySeen;

		private Vector3 _degradedSearchDest;

		private float _degradedSearchUntil;

		private Vector3 _degradedDetourDest;

		private float _degradedDetourUntil;

		private int _mercKills;

		private bool _killedByMelee;

		private float _motherBoostExpireTime;

		private float _baseSpeed;

		public bool IsMother => _isMother;

		public ZombieForm Form => _form;

		public bool CanRespawn
		{
			get
			{
				if (!_isHound)
				{
					return _form != ZombieForm.Terminator;
				}
				return false;
			}
		}

		public bool IsSpawnInvulnerable => Time.time < _spawnInvulnUntil;

		public bool IsHopping
		{
			get
			{
				if (!(_hopTime > 0f))
				{
					return _pendingLeap;
				}
				return true;
			}
		}

		public string ClassName
		{
			get
			{
				if (string.IsNullOrEmpty(_classDef.name))
				{
					return "感染者";
				}
				return _classDef.name;
			}
		}

		public string DisplayName => _form switch
		{
			ZombieForm.Terminator => "终结者", 
			ZombieForm.Mother => ClassName + "母体", 
			ZombieForm.Evolved => ClassName + "进化体", 
			_ => ClassName, 
		};

		public bool IsDead => _state == State.Die;

		internal bool IsHound => _isHound;

		public int MercKills => _mercKills;

		public float PlayerDamageDealt => _totalDamageTaken;

		public string LastSkullFail { get; private set; } = "";


		private GameObject SpawnPrefab
		{
			get
			{
				if (_isHound && _cachedHoundPrefab != null)
				{
					return _cachedHoundPrefab;
				}
				if (_form != ZombieForm.Terminator)
				{
					return ClassPrefabFor(_classId);
				}
				return _cachedMotherPrefab;
			}
		}

		public static GameObject ZombieManPrefab
		{
			get
			{
				Prewarm();
				return _cachedManPrefab;
			}
		}

		private static Transform BodyPoolRoot
		{
			get
			{
				if (_bodyPoolRoot == null)
				{
					GameObject obj = new GameObject("[ZombieBodyPool]");
					UnityEngine.Object.DontDestroyOnLoad(obj);
					_bodyPoolRoot = obj.transform;
				}
				return _bodyPoolRoot;
			}
		}

		public ZombieClassId ClassId => _classId;

		public BioZProgression Progression => _prog;

		public float MoveSpeed => _speed;

		public float JumpHeight => 11f / 12f * _jumpMul;

		public float JumpForce => BioZConfig.ZombieJumpForce * Mathf.Sqrt(_jumpMul);

		public float MaxHpValue => _maxHp;

		public float HpValue => _hp;

		public float StealthFactor => ((Time.time < _stealthPulseUntil) ? 0.45f : 0f) + ((_prog != null) ? _prog.GetStealthFactor() : 0f);

		public Vector3 HpBarAnchor
		{
			get
			{
				if (!(_hpBarRoot != null))
				{
					return base.transform.position + Vector3.up * 2.35f;
				}
				return _hpBarRoot.position;
			}
		}

		private static Shader HpBarShader
		{
			get
			{
				if (_hpBarShader == null)
				{
					_hpBarShader = Shader.Find("Unlit/Color");
					if (_hpBarShader == null)
					{
						_hpBarShader = Shader.Find("Sprites/Default");
					}
					if (_hpBarShader == null)
					{
						_hpBarShader = Shader.Find("Standard");
					}
				}
				return _hpBarShader;
			}
		}

		private static Material HpBarBgMaterial
		{
			get
			{
				if (_hpBarBgMaterial == null)
				{
					_hpBarBgMaterial = new Material(HpBarShader)
					{
						color = new Color(0.05f, 0.05f, 0.06f)
					};
				}
				return _hpBarBgMaterial;
			}
		}

		private static Material HpBarFillMaterial
		{
			get
			{
				if (_hpBarFillMaterial == null)
				{
					_hpBarFillMaterial = new Material(HpBarShader)
					{
						color = new Color(0.9f, 0.2f, 0.16f)
					};
				}
				return _hpBarFillMaterial;
			}
		}

		private static Mesh HpBarQuadMesh
		{
			get
			{
				if (_hpBarQuadMesh != null)
				{
					return _hpBarQuadMesh;
				}
				Mesh mesh = new Mesh
				{
					name = "HpBarQuad"
				};
				mesh.vertices = new Vector3[4]
				{
					new Vector3(-0.5f, -0.5f, 0f),
					new Vector3(0.5f, -0.5f, 0f),
					new Vector3(-0.5f, 0.5f, 0f),
					new Vector3(0.5f, 0.5f, 0f)
				};
				mesh.uv = new Vector2[4]
				{
					new Vector2(0f, 0f),
					new Vector2(1f, 0f),
					new Vector2(0f, 1f),
					new Vector2(1f, 1f)
				};
				mesh.triangles = new int[6] { 0, 2, 1, 2, 3, 1 };
				mesh.RecalculateNormals();
				_hpBarQuadMesh = mesh;
				return _hpBarQuadMesh;
			}
		}

		private static Camera CachedCamera
		{
			get
			{
				if (_cachedCamera == null)
				{
					_cachedCamera = Camera.main;
				}
				return _cachedCamera;
			}
		}

		private static Material EvolvedMutationMaterial
		{
			get
			{
				if (_evolvedMutationMat == null)
				{
					_evolvedMutationMat = CreateAccessoryMaterial(EvolvedMutationGlow);
				}
				return _evolvedMutationMat;
			}
		}

		private static Material MotherMutationMaterial
		{
			get
			{
				if (_motherMutationMat == null)
				{
					_motherMutationMat = CreateAccessoryMaterial(MotherMutationGlow);
				}
				return _motherMutationMat;
			}
		}

		private static Material MutationWoundMaterial
		{
			get
			{
				if (_mutationWoundMat == null)
				{
					_mutationWoundMat = CreateAccessoryMaterial(MutationWoundColor);
				}
				return _mutationWoundMat;
			}
		}

		private static Material MutationBoneMaterial
		{
			get
			{
				if (_mutationBoneMat == null)
				{
					Shader shader = Shader.Find("Standard");
					if (shader == null)
					{
						shader = Shader.Find("Unlit/Color");
					}
					_mutationBoneMat = new Material(shader);
					if (_mutationBoneMat.HasProperty(MainColorId))
					{
						_mutationBoneMat.SetColor(MainColorId, new Color(0.34f, 0.3f, 0.26f));
					}
				}
				return _mutationBoneMat;
			}
		}

		private bool UsesClassController
		{
			get
			{
				if (_form != ZombieForm.Terminator && _classId != 0)
				{
					return _cachedClassPrefabs.ContainsKey(_classId);
				}
				return false;
			}
		}

		private bool FleshShieldActive
		{
			get
			{
				if (Time.time < _fleshShieldUntil)
				{
					return _fleshShieldHp > 0f;
				}
				return false;
			}
		}

		private Vector3 GhostHandChest => base.transform.position + Vector3.up * (1.2f * Mathf.Max(1f, _bodyScale));

		public bool CanUseSkillG
		{
			get
			{
				if (_form != 0)
				{
					return !_isHound;
				}
				return false;
			}
		}

		public bool SkillGReady
		{
			get
			{
				if (CanUseSkillG)
				{
					return Time.time >= _skillGReadyAt;
				}
				return false;
			}
		}

		public bool HasSkillG
		{
			get
			{
				if (CanUseSkillG)
				{
					return _state != State.Die;
				}
				return false;
			}
		}

		public string SkillGName
		{
			get
			{
				if (_form == ZombieForm.Terminator)
				{
					return "钢铁壁垒";
				}
				return _classId switch
				{
					ZombieClassId.ShadowBarbie => "暗影潜行", 
					ZombieClassId.Butcher => "肉体护盾", 
					ZombieClassId.Witch => "咒疗", 
					_ => "狂暴疾行", 
				};
			}
		}

		public string SkillGIcon
		{
			get
			{
				if (_form == ZombieForm.Terminator)
				{
					return "壁";
				}
				return _classId switch
				{
					ZombieClassId.ShadowBarbie => "隐", 
					ZombieClassId.Butcher => "盾", 
					ZombieClassId.Witch => "疗", 
					_ => "»", 
				};
			}
		}

		public float SkillGCooldownRemaining => Mathf.Max(0f, _skillGReadyAt - Time.time);

		public float SkillGCooldownTotal
		{
			get
			{
				if (_form == ZombieForm.Terminator)
				{
					return 15f;
				}
				return _classId switch
				{
					ZombieClassId.ShadowBarbie => 15f, 
					ZombieClassId.Butcher => 20f, 
					ZombieClassId.Witch => 8f, 
					_ => 15f, 
				};
			}
		}

		public bool SkillGActive
		{
			get
			{
				if (!(Time.time < _shieldUntil) && !(Time.time < _speedBoostUntil) && (_classId != ZombieClassId.ShadowBarbie || !(Time.time < _stealthPulseUntil)))
				{
					return FleshShieldActive;
				}
				return true;
			}
		}

		public float SkillGBuffRemaining
		{
			get
			{
				float num = Mathf.Max(_shieldUntil, _speedBoostUntil);
				if (_classId == ZombieClassId.ShadowBarbie)
				{
					num = Mathf.Max(num, _stealthPulseUntil);
				}
				if (FleshShieldActive)
				{
					num = Mathf.Max(num, _fleshShieldUntil);
				}
				return Mathf.Max(0f, num - Time.time);
			}
		}

		public float SkillGSpeedMulActive
		{
			get
			{
				if (!(Time.time < _speedBoostUntil))
				{
					return 1f;
				}
				return 1.5f;
			}
		}

		private float CurrentSpeed
		{
			get
			{
				float num = _speed;
				if (_hpEnraged)
				{
					num *= 1.5f;
				}
				if (_rageUntil > Time.time)
				{
					num *= _rageFactor;
				}
				if (Time.time < _speedBoostUntil)
				{
					num *= 1.5f;
				}
				return num;
			}
		}

		private bool ShieldActive => Time.time < _shieldUntil;

		private bool IsClimbingVertically
		{
			get
			{
				if (_hopTime > 0f || _pendingLeap)
				{
					return true;
				}
				if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || !_agent.isOnOffMeshLink)
				{
					return false;
				}
				OffMeshLinkData currentOffMeshLinkData = _agent.currentOffMeshLinkData;
				if (currentOffMeshLinkData.valid)
				{
					return Mathf.Abs(currentOffMeshLinkData.endPos.y - currentOffMeshLinkData.startPos.y) > 2f;
				}
				return false;
			}
		}

		public float SeparationRadius
		{
			get
			{
				if (!_isMother)
				{
					return 0.44f;
				}
				return 0.62f;
			}
		}

		private bool OnChaseLadder => _ladderStep > 0;

		private float ChaseBodyRadius
		{
			get
			{
				if (!(_rootCol != null))
				{
					return 0.44f;
				}
				return _rootCol.radius;
			}
		}

		private float ChaseBodyHeight
		{
			get
			{
				if (!(_rootCol != null))
				{
					return 1.8f;
				}
				return _rootCol.height;
			}
		}

		private float ScratchReach
		{
			get
			{
				if (!_isHound)
				{
					return _prog?.ScratchReach(1.05f) ?? 1.05f;
				}
				return 1.05f;
			}
		}

		public bool IsPlayerProxy { get; set; }

		internal UnityEngine.Object PainMemorySource { get; set; }

		public void BeginSpawnInvulnerability(float seconds)
		{
			if (!(seconds <= 0f))
			{
				_spawnInvulnUntil = Mathf.Max(_spawnInvulnUntil, Time.time + seconds);
			}
		}

		private static GameObject ClassPrefabFor(ZombieClassId id)
		{
			if (id != 0 && _cachedClassPrefabs.TryGetValue(id, out var value) && value != null)
			{
				return value;
			}
			return _cachedManPrefab;
		}

		private static float BodyScaleFor(ZombieForm form, ZombieClassDef cls)
		{
			return form switch
			{
				ZombieForm.Terminator => 1.15f, 
				ZombieForm.Mother => cls.scale * 1.22f, 
				ZombieForm.Evolved => cls.scale * 1.1f, 
				_ => cls.scale, 
			};
		}

		public static void Prewarm()
		{
			if (_cachedManPrefab == null)
			{
				_cachedManPrefab = Resources.Load<GameObject>("Zombies/Zombie_Man");
			}
			if (_cachedMotherPrefab == null)
			{
				_cachedMotherPrefab = Resources.Load<GameObject>("Zombies/NecroZomb_Mother");
			}
			if (_cachedHoundPrefab == null)
			{
				_cachedHoundPrefab = Resources.Load<GameObject>("Zombies/Zombie_Hound");
			}
			ZombieClassDef[] zombieClasses = BioZConfig.ZombieClasses;
			for (int i = 0; i < zombieClasses.Length; i++)
			{
				ZombieClassDef zombieClassDef = zombieClasses[i];
				if (!string.IsNullOrEmpty(zombieClassDef.modelPath) && (!_cachedClassPrefabs.TryGetValue(zombieClassDef.id, out var value) || !(value != null)))
				{
					GameObject gameObject = Resources.Load<GameObject>(zombieClassDef.modelPath);
					if (gameObject != null)
					{
						_cachedClassPrefabs[zombieClassDef.id] = gameObject;
					}
				}
			}
			EnsureWalkClip();
			_ = HpBarBgMaterial;
			_ = HpBarFillMaterial;
			_ = HpBarQuadMesh;
			_ = CachedCamera;
		}

		private static void EnsureWalkClip()
		{
			if (_walkMotionClip != null || _cachedManPrefab == null)
			{
				return;
			}
			Animator componentInChildren = _cachedManPrefab.GetComponentInChildren<Animator>(includeInactive: true);
			if (componentInChildren == null || componentInChildren.runtimeAnimatorController == null)
			{
				return;
			}
			AnimationClip[] animationClips = componentInChildren.runtimeAnimatorController.animationClips;
			foreach (AnimationClip animationClip in animationClips)
			{
				if (animationClip != null && animationClip.name == "Walk fwd 02")
				{
					_walkMotionClip = animationClip;
					break;
				}
			}
		}

		private static bool EnsureWalkOverride(GameObject prefab, Animator anim)
		{
			if (prefab == null || anim == null || _walkMotionClip == null)
			{
				return false;
			}
			RuntimeAnimatorController runtimeAnimatorController = anim.runtimeAnimatorController;
			if (runtimeAnimatorController == null)
			{
				return false;
			}
			if (_walkOverrideControllers.TryGetValue(prefab, out var value) && value != null)
			{
				anim.runtimeAnimatorController = value;
				return true;
			}
			if (runtimeAnimatorController is AnimatorOverrideController)
			{
				return false;
			}
			string value2 = null;
			AnimationClip[] animationClips = runtimeAnimatorController.animationClips;
			foreach (AnimationClip animationClip in animationClips)
			{
				if (!(animationClip == null))
				{
					string text = animationClip.name.ToLowerInvariant();
					if (text.Contains("walk") && !text.Contains("crouch") && !text.Contains("bkwd") && !text.Contains("left") && !text.Contains("right"))
					{
						value2 = animationClip.name;
						break;
					}
				}
			}
			if (string.IsNullOrEmpty(value2))
			{
				return false;
			}
			AnimatorOverrideController animatorOverrideController = new AnimatorOverrideController(runtimeAnimatorController);
			animatorOverrideController[value2] = _walkMotionClip;
			_walkOverrideControllers[prefab] = animatorOverrideController;
			anim.runtimeAnimatorController = animatorOverrideController;
			return true;
		}

		public static void PrewarmBodyPool(int normalCount, int motherCount)
		{
			Prewarm();
			PrewarmBodies(_cachedManPrefab, normalCount);
			PrewarmBodies(_cachedMotherPrefab, motherCount);
			PrewarmBodies(_cachedHoundPrefab, 1);
			foreach (KeyValuePair<ZombieClassId, GameObject> cachedClassPrefab in _cachedClassPrefabs)
			{
				PrewarmBodies(cachedClassPrefab.Value, 2);
			}
		}

		private static void PrewarmBodies(GameObject prefab, int count)
		{
			if (prefab == null || count <= 0)
			{
				return;
			}
			if (!_bodyPools.TryGetValue(prefab, out var value))
			{
				value = new Stack<GameObject>(12);
				_bodyPools[prefab] = value;
			}
			int num = Mathf.Min(count, 12);
			while (value.Count < num)
			{
				GameObject gameObject = UnityEngine.Object.Instantiate(prefab);
				gameObject.name = "Body";
				Collider[] componentsInChildren = gameObject.GetComponentsInChildren<Collider>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					UnityEngine.Object.Destroy(componentsInChildren[i]);
				}
				int num2 = LayerMask.NameToLayer("MinimapHidden");
				if (num2 >= 0)
				{
					Transform[] componentsInChildren2 = gameObject.GetComponentsInChildren<Transform>(includeInactive: true);
					for (int i = 0; i < componentsInChildren2.Length; i++)
					{
						componentsInChildren2[i].gameObject.layer = num2;
					}
				}
				gameObject.SetActive(value: false);
				gameObject.transform.SetParent(BodyPoolRoot, worldPositionStays: false);
				value.Push(gameObject);
			}
		}

		public static IEnumerator PrewarmRenderRoutine(Vector3 position, Quaternion rotation)
		{
			if (_renderWarmed)
			{
				yield break;
			}
			_renderWarmed = true;
			Prewarm();
			yield return WarmOneBody(_cachedManPrefab, position, rotation);
			yield return WarmOneBody(_cachedMotherPrefab, position + rotation * Vector3.right * 1.4f, rotation);
			float offsetX = 2.8f;
			foreach (KeyValuePair<ZombieClassId, GameObject> cachedClassPrefab in _cachedClassPrefabs)
			{
				yield return WarmOneBody(cachedClassPrefab.Value, position + rotation * Vector3.right * offsetX, rotation);
				offsetX += 1.4f;
			}
		}

		private static IEnumerator WarmOneBody(GameObject prefab, Vector3 position, Quaternion rotation)
		{
			if (prefab == null)
			{
				yield break;
			}
			bool fresh;
			GameObject body = AcquireBody(prefab, out fresh);
			if (body == null)
			{
				yield break;
			}
			if (fresh)
			{
				Collider[] componentsInChildren = body.GetComponentsInChildren<Collider>(includeInactive: true);
				foreach (Collider obj in componentsInChildren)
				{
					obj.enabled = false;
					UnityEngine.Object.Destroy(obj);
				}
				int num = LayerMask.NameToLayer("MinimapHidden");
				if (num >= 0)
				{
					Transform[] componentsInChildren2 = body.GetComponentsInChildren<Transform>(includeInactive: true);
					for (int i = 0; i < componentsInChildren2.Length; i++)
					{
						componentsInChildren2[i].gameObject.layer = num;
					}
				}
			}
			body.transform.SetParent(null, worldPositionStays: true);
			body.transform.SetPositionAndRotation(position, rotation);
			body.SetActive(value: true);
			Animator componentInChildren = body.GetComponentInChildren<Animator>(includeInactive: true);
			if (componentInChildren != null)
			{
				componentInChildren.enabled = true;
				componentInChildren.Rebind();
				componentInChildren.Update(0f);
			}
			GameObject hpBar = new GameObject("PrewarmHpBar");
			hpBar.transform.SetParent(body.transform, worldPositionStays: false);
			hpBar.transform.localPosition = new Vector3(0f, 2.05f, 0f);
			hpBar.transform.localScale = new Vector3(0.85f, 0.1f, 1f);
			hpBar.AddComponent<MeshFilter>().sharedMesh = HpBarQuadMesh;
			MeshRenderer meshRenderer = hpBar.AddComponent<MeshRenderer>();
			meshRenderer.sharedMaterial = HpBarBgMaterial;
			meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
			meshRenderer.receiveShadows = false;
			yield return null;
			yield return null;
			UnityEngine.Object.Destroy(hpBar);
			ReturnBody(body, prefab);
		}

		private static GameObject AcquireBody(GameObject prefab, out bool fresh)
		{
			if (_bodyPools.TryGetValue(prefab, out var value))
			{
				while (value.Count > 0)
				{
					GameObject gameObject = value.Pop();
					if (gameObject == null)
					{
						continue;
					}
					gameObject.SetActive(value: true);
					Renderer[] componentsInChildren = gameObject.GetComponentsInChildren<Renderer>(includeInactive: true);
					for (int i = 0; i < componentsInChildren.Length; i++)
					{
						if (componentsInChildren[i] != null)
						{
							componentsInChildren[i].SetPropertyBlock(null);
						}
					}
					Animator componentInChildren = gameObject.GetComponentInChildren<Animator>(includeInactive: true);
					if (componentInChildren != null)
					{
						componentInChildren.enabled = true;
						componentInChildren.Rebind();
						componentInChildren.Update(0f);
					}
					fresh = false;
					return gameObject;
				}
			}
			fresh = true;
			return UnityEngine.Object.Instantiate(prefab);
		}

		private static void ReturnBody(GameObject body, GameObject prefab)
		{
			if (body == null)
			{
				return;
			}
			body.SetActive(value: false);
			if (prefab == null)
			{
				UnityEngine.Object.Destroy(body);
				return;
			}
			body.transform.SetParent(BodyPoolRoot, worldPositionStays: false);
			if (!_bodyPools.TryGetValue(prefab, out var value))
			{
				value = new Stack<GameObject>(12);
				_bodyPools[prefab] = value;
			}
			if (value.Count >= 12)
			{
				UnityEngine.Object.Destroy(body);
			}
			else
			{
				value.Push(body);
			}
		}

		public static void ClearBodyPool()
		{
			_renderWarmed = false;
			foreach (KeyValuePair<GameObject, Stack<GameObject>> bodyPool in _bodyPools)
			{
				while (bodyPool.Value.Count > 0)
				{
					GameObject gameObject = bodyPool.Value.Pop();
					if (gameObject != null)
					{
						UnityEngine.Object.Destroy(gameObject);
					}
				}
			}
			_bodyPools.Clear();
			if (_bodyPoolRoot != null)
			{
				UnityEngine.Object.Destroy(_bodyPoolRoot.gameObject);
				_bodyPoolRoot = null;
			}
			foreach (Collider wallProbe in _wallProbes)
			{
				if (wallProbe != null)
				{
					UnityEngine.Object.Destroy(wallProbe.gameObject);
				}
			}
			_wallProbes.Clear();
		}

		private void ReturnBodyToPool()
		{
			if (!(_body == null))
			{
				GameObject body = _body;
				_body = null;
				_animator = null;
				_headBone = null;
				_hipsBone = null;
				_motionRoot = null;
				RemoveMutationKit();
				_bodyScale = 1f;
				_renderers = null;
				_handTintMul = null;
				GameObject spawnPrefab = SpawnPrefab;
				ReturnBody(body, spawnPrefab);
			}
		}

		private void VLog(string msg)
		{
			if (!(Time.time < _vLogUntil))
			{
				_vLogUntil = Time.time + 2f;
				Debug.Log("[ZVertical] " + base.name + " " + msg);
			}
		}

		public void ApplyRoot(float seconds)
		{
			if (_state != State.Die && !IsPlayerProxy)
			{
				ApplyWeaponSlow(0.12f, seconds);
			}
		}

		public static ZombieEnemy Create(Transform parent, Vector3 position, ZombieForm form, FpsPlayerController player, BiochemicalMatchBase match, ZombieClassId classId = ZombieClassId.Normal, float lightDmg = -1f, float heavyDmg = -1f, bool buildVisual = true, bool asHound = false)
		{
			GameObject gameObject = new GameObject(form switch
			{
				ZombieForm.Mother => "Zombie_Mother", 
				ZombieForm.Terminator => "Zombie_Terminator", 
				ZombieForm.Evolved => "Zombie_Evolved", 
				_ => "Zombie", 
			});
			gameObject.transform.SetParent(parent, worldPositionStays: false);
			gameObject.transform.position = position;
			int num = LayerMask.NameToLayer("MinimapHidden");
			if (num >= 0)
			{
				gameObject.layer = num;
			}
			ZombieClassDef cls = ((form == ZombieForm.Terminator) ? default(ZombieClassDef) : BioZConfig.GetClass(classId));
			float num2 = BodyScaleFor(form, cls);
			float num3 = ((form == ZombieForm.Terminator) ? 1f : num2);
			CapsuleCollider capsuleCollider = gameObject.AddComponent<CapsuleCollider>();
			float num4 = form switch
			{
				ZombieForm.Terminator => 2.2f, 
				ZombieForm.Mother => 2.02f, 
				ZombieForm.Evolved => 1.95f, 
				_ => 1.85f, 
			};
			capsuleCollider.radius = form switch
			{
				ZombieForm.Terminator => 0.62f, 
				ZombieForm.Mother => 0.52f, 
				ZombieForm.Evolved => 0.46f, 
				_ => 0.44f, 
			} * num3;
			capsuleCollider.height = num4 * num3;
			capsuleCollider.center = new Vector3(0f, capsuleCollider.height * 0.5f, 0f);
			NavMeshAgent navMeshAgent = null;
			if (buildVisual)
			{
				navMeshAgent = gameObject.AddComponent<NavMeshAgent>();
				navMeshAgent.acceleration = 7f;
				navMeshAgent.stoppingDistance = 1.6f;
				navMeshAgent.baseOffset = 0f;
				navMeshAgent.updateUpAxis = true;
				navMeshAgent.updateRotation = false;
				navMeshAgent.autoTraverseOffMeshLink = !asHound;
				if (asHound)
				{
					navMeshAgent.areaMask = 1 << NavMesh.GetAreaFromName("Walkable");
				}
				navMeshAgent.enabled = MapNavMeshBaker.IsReady;
				if (navMeshAgent.enabled)
				{
					if (BotPerception.SampleNavPoint(position, out var snapped))
					{
						navMeshAgent.Warp(snapped);
					}
					else if (!navMeshAgent.isOnNavMesh)
					{
						navMeshAgent.enabled = false;
					}
				}
			}
			ZombieEnemy zombieEnemy = gameObject.AddComponent<ZombieEnemy>();
			zombieEnemy._isHound = asHound;
			zombieEnemy.Init(form, player, match, navMeshAgent, classId, lightDmg, heavyDmg, buildVisual);
			return zombieEnemy;
		}

		private void Init(ZombieForm form, FpsPlayerController player, BiochemicalMatchBase match, NavMeshAgent agent, ZombieClassId classId, float lightDmg = -1f, float heavyDmg = -1f, bool buildVisual = true)
		{
			_form = form;
			_isMother = form == ZombieForm.Mother;
			_match = match;
			_agent = agent;
			_rootCol = GetComponent<CapsuleCollider>();
			if (_rootCol != null)
			{
				_baseColliderCenter = _rootCol.center;
			}
			_flankOffset = UnityEngine.Random.Range(-6f, 6f);
			_siegeOrbitAngle = UnityEngine.Random.Range(0f, 360f);
			if (_agent != null)
			{
				_baseAvoidancePriority = UnityEngine.Random.Range(30, 70);
				_agent.avoidancePriority = _baseAvoidancePriority;
			}
			_maxHp = form switch
			{
				ZombieForm.Terminator => 20000f, 
				ZombieForm.Mother => 6000f, 
				ZombieForm.Evolved => 4000f, 
				_ => 2400f, 
			};
			_hp = _maxHp;
			_speed = form switch
			{
				ZombieForm.Terminator => 4.9500003f, 
				ZombieForm.Mother => 4f, 
				ZombieForm.Evolved => 3.5f, 
				_ => 3f, 
			};
			_attackDamage = form switch
			{
				ZombieForm.Terminator => 1000f, 
				ZombieForm.Mother => 30f, 
				ZombieForm.Evolved => 22f, 
				_ => 15f, 
			};
			if (lightDmg >= 0f)
			{
				_lightDamage = lightDmg;
				_heavyDamage = Mathf.Max(lightDmg, heavyDmg);
				_heavyEveryN = Mathf.Max(1, 3);
			}
			if (form != ZombieForm.Terminator)
			{
				_classId = classId;
				_classDef = BioZConfig.GetClass(classId);
				_jumpMul = _classDef.jumpMul;
				_defenseMul = _classDef.defenseMul;
				_maxHp *= _classDef.hpMul;
				_hp = _maxHp;
				_speed *= _classDef.speedMul;
				_attackDamage *= _classDef.damageMul;
				if (match != null && match.Dda != null)
				{
					_maxHp *= match.Dda.ZombieHpMul;
					_hp = _maxHp;
					_speed *= match.Dda.ZombieSpeedMul;
				}
			}
			_prog = base.gameObject.AddComponent<BioZProgression>();
			if (match != null)
			{
				_prog.SkillsEnabled = match.SupportsSkillProgression;
			}
			_prog.Faction = SkillFaction.Zombie;
			_prog.IsPlayerControlled = false;
			_prog.HostTransform = base.transform;
			_prog.LevelCap = ((match != null) ? match.CurrentLevelCap : 30);
			if (match != null && match.Dda != null)
			{
				_prog.AiXpRateMul = match.Dda.AiXpRateMul;
			}
			_baseMaxHp = _maxHp;
			_prog.HealHook = delegate(float v)
			{
				_hp = Mathf.Min(_maxHp, _hp + v);
			};
			_prog.GetMaxHpHook = () => _maxHp;
			_prog.OnMaxHpGrew = RecomputeMaxHpFromSkills;
			_prog.InCombatHook = () => Time.time - _lastDamagedTime < 5f;
			_prog.RegenAllowedHook = () => !_isMovingNow && _idleTimer >= 5f && Time.time - _lastDamagedTime >= 5f;
			_prog.OnActiveActivated += OnZombieActiveFired;
			if (buildVisual)
			{
				BuildBody();
			}
			else
			{
				_hasModel = false;
				_body = null;
				_animator = null;
				_renderers = null;
			}
			_player = ((player != null) ? player.transform : null);
			if (_isMother)
			{
				_rageSkill = new RageSkill(this);
				_stompSkill = new StompSkill(this);
			}
			if (_player != null)
			{
				Vector3 forward = _player.position - base.transform.position;
				forward.y = 0f;
				if (forward.sqrMagnitude > 0.01f)
				{
					base.transform.rotation = Quaternion.LookRotation(forward);
				}
			}
			_baseRot = base.transform.rotation;
		}

		private void BuildBody()
		{
			Prewarm();
			GameObject spawnPrefab = SpawnPrefab;
			if (spawnPrefab == null)
			{
				BuildFallbackCapsule();
				return;
			}
			_body = AcquireBody(spawnPrefab, out var fresh);
			_body.name = "Body";
			_body.transform.SetParent(base.transform, worldPositionStays: false);
			_body.transform.localPosition = Vector3.zero;
			_bodyRestLocalPos = Vector3.zero;
			_body.transform.localRotation = Quaternion.identity;
			_body.transform.localScale = Vector3.one;
			if (fresh)
			{
				Collider[] componentsInChildren = _body.GetComponentsInChildren<Collider>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					UnityEngine.Object.Destroy(componentsInChildren[i]);
				}
				int num = LayerMask.NameToLayer("MinimapHidden");
				if (num >= 0)
				{
					Transform[] componentsInChildren2 = _body.GetComponentsInChildren<Transform>(includeInactive: true);
					for (int i = 0; i < componentsInChildren2.Length; i++)
					{
						componentsInChildren2[i].gameObject.layer = num;
					}
				}
			}
			_renderers = _body.GetComponentsInChildren<Renderer>(includeInactive: true);
			_handTintMul = new float[_renderers.Length];
			for (int j = 0; j < _renderers.Length; j++)
			{
				_handTintMul[j] = 1f;
				if (_renderers[j].gameObject.name == "z_hands")
				{
					_handTintMul[j] = 1.35f;
					if (_renderers[j].sharedMaterial != null)
					{
						_renderers[j].sharedMaterial.EnableKeyword("_EMISSION");
					}
				}
			}
			_animator = _body.GetComponentInChildren<Animator>(includeInactive: true);
			if (_animator != null)
			{
				_animator.applyRootMotion = false;
				_animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
			}
			_walkOverrideApplied = EnsureWalkOverride(spawnPrefab, _animator);
			_motionRoot = null;
			if (_animator != null && _animator.transform != _body.transform)
			{
				Transform transform = _animator.transform;
				if (fresh || !_motionRootBindByPrefab.TryGetValue(spawnPrefab, out _motionRootBindPos))
				{
					_motionRootBindPos = transform.localPosition;
					_motionRootBindByPrefab[spawnPrefab] = _motionRootBindPos;
				}
				_motionRoot = transform;
			}
			_headBone = null;
			if (_animator != null && _animator.avatar != null && _animator.avatar.isHuman)
			{
				_headBone = _animator.GetBoneTransform(HumanBodyBones.Head);
			}
			if (_headBone == null)
			{
				_headBone = FindHeadBone(_body.transform);
			}
			if (_headBone != null)
			{
				_headAxesInBone = Quaternion.Inverse(_headBone.rotation) * _body.transform.rotation;
			}
			_hipsBone = null;
			if (_animator != null && _animator.avatar != null && _animator.avatar.isHuman)
			{
				_hipsBone = _animator.GetBoneTransform(HumanBodyBones.Hips);
			}
			if (_hipsBone != null)
			{
				_hipsBindLocalPos = _hipsBone.localPosition;
			}
			CacheArmBones();
			float num2 = BodyScaleFor(_form, _classDef);
			if (num2 != 1f)
			{
				_body.transform.localScale = Vector3.one * num2;
			}
			_bodyScale = num2;
			_baseColor = ((_form == ZombieForm.Terminator) ? new Color(0.95f, 0.55f, 0.08f) : Color.white);
			ApplyClassTint();
			BuildMutationKit(num2);
			SetupAnimStates();
			CacheAttackClipLength();
			if (_animator != null && !string.IsNullOrEmpty(_idleState))
			{
				_animator.Play(_idleState, 0, 0f);
				_animator.Update(0f);
			}
			CalibrateHitVolumes();
			_hasModel = true;
			BuildHpBar();
		}

		private void BuildHpBar()
		{
			if (!(_hpBarRoot != null))
			{
				GameObject gameObject = new GameObject("HpBar");
				gameObject.transform.SetParent(base.transform, worldPositionStays: false);
				_hpBarBaseLocalPos = new Vector3(0f, Mathf.Max(1.3f, 2.05f * _bodyScale), 0f);
				gameObject.transform.localPosition = _hpBarBaseLocalPos;
				CreateBarQuad("Bg", gameObject.transform, HpBarBgMaterial, Vector3.zero, new Vector3(0.85f, 0.1f, 1f), out var _);
				_hpBarFill = CreateBarQuad("Fill", gameObject.transform, HpBarFillMaterial, new Vector3(0f, 0f, -0.01f), new Vector3(0.81f, 0.07f, 1f), out _hpBarFillRenderer);
				_hpBarRoot = gameObject.transform;
				_hpBarLastRatio = -1f;
				UpdateHpBar();
			}
		}

		private Transform CreateBarQuad(string name, Transform parent, Material sharedMaterial, Vector3 localPos, Vector3 localScale, out Renderer renderer)
		{
			GameObject obj = new GameObject(name);
			obj.transform.SetParent(parent, worldPositionStays: false);
			obj.transform.localPosition = localPos;
			obj.transform.localScale = localScale;
			obj.AddComponent<MeshFilter>().sharedMesh = HpBarQuadMesh;
			MeshRenderer meshRenderer = obj.AddComponent<MeshRenderer>();
			meshRenderer.sharedMaterial = sharedMaterial;
			meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
			meshRenderer.receiveShadows = false;
			renderer = meshRenderer;
			return obj.transform;
		}

		private void UpdateHpBar()
		{
			if (_hpBarFill == null)
			{
				return;
			}
			float num = Mathf.Clamp01(_hp / Mathf.Max(1f, _maxHp));
			bool fleshShieldActive = FleshShieldActive;
			if (Mathf.Abs(num - _hpBarLastRatio) < 0.002f && fleshShieldActive == _hpBarLastShielded)
			{
				return;
			}
			_hpBarLastRatio = num;
			_hpBarLastShielded = fleshShieldActive;
			Vector3 localScale = _hpBarFill.localScale;
			localScale.x = 0.81f * num;
			_hpBarFill.localScale = localScale;
			Vector3 localPosition = _hpBarFill.localPosition;
			localPosition.x = (0f - 0.81f * (1f - num)) * 0.5f;
			_hpBarFill.localPosition = localPosition;
			if (_hpBarFillRenderer != null)
			{
				if (_hpBarMpb == null)
				{
					_hpBarMpb = new MaterialPropertyBlock();
				}
				_hpBarFillRenderer.GetPropertyBlock(_hpBarMpb);
				Color color = Color.Lerp(new Color(0.92f, 0.16f, 0.12f), new Color(0.35f, 0.9f, 0.3f), Mathf.Clamp01(num * 1.4f));
				if (fleshShieldActive)
				{
					color = Color.Lerp(color, new Color(0.95f, 0.45f, 0.24f), 0.6f);
				}
				_hpBarMpb.SetColor(MainColorId, color);
				_hpBarMpb.SetColor(BaseColorId, color);
				_hpBarFillRenderer.SetPropertyBlock(_hpBarMpb);
			}
		}

		private void FaceHpBarToCamera()
		{
			if (!(_hpBarRoot == null))
			{
				Camera cachedCamera = CachedCamera;
				if (!(cachedCamera == null))
				{
					_hpBarRoot.rotation = Quaternion.LookRotation(_hpBarRoot.position - cachedCamera.transform.position, Vector3.up);
				}
			}
		}

		private void ApplyClassTint()
		{
			if (_renderers == null)
			{
				return;
			}
			if (_mpb == null)
			{
				_mpb = new MaterialPropertyBlock();
			}
			for (int i = 0; i < _renderers.Length; i++)
			{
				Renderer renderer = _renderers[i];
				if (!(renderer == null))
				{
					renderer.GetPropertyBlock(_mpb);
					float num = ((_handTintMul != null && i < _handTintMul.Length) ? _handTintMul[i] : 1f);
					Color value = _baseColor * num;
					_mpb.SetColor(MainColorId, value);
					_mpb.SetColor(BaseColorId, value);
					_mpb.SetColor(EmissionColorId, (num > 1f) ? HandEmissionLift : Color.black);
					renderer.SetPropertyBlock(_mpb);
				}
			}
		}

		private void RemoveMutationKit()
		{
			if (_mutationRoots.Count == 0)
			{
				return;
			}
			for (int i = 0; i < _mutationRoots.Count; i++)
			{
				Transform transform = _mutationRoots[i];
				if (!(transform == null))
				{
					transform.gameObject.SetActive(value: false);
					UnityEngine.Object.Destroy(transform.gameObject);
				}
			}
			_mutationRoots.Clear();
		}

		private void BuildMutationKit(float bodyScale)
		{
			RemoveMutationKit();
			if (_form != ZombieForm.Evolved && _form != ZombieForm.Mother)
			{
				return;
			}
			bool flag = _form == ZombieForm.Mother;
			Material material = (flag ? MotherMutationMaterial : EvolvedMutationMaterial);
			Material mutationWoundMaterial = MutationWoundMaterial;
			Material mutationBoneMaterial = MutationBoneMaterial;
			if (material == null || mutationWoundMaterial == null || mutationBoneMaterial == null || _body == null)
			{
				return;
			}
			float num = 1.85f;
			if (_renderers != null && _renderers.Length != 0)
			{
				bool flag2 = false;
				Bounds bounds = default(Bounds);
				for (int i = 0; i < _renderers.Length; i++)
				{
					Renderer renderer = _renderers[i];
					if (!(renderer == null))
					{
						if (!flag2)
						{
							bounds = renderer.bounds;
							flag2 = true;
						}
						else
						{
							bounds.Encapsulate(renderer.bounds);
						}
					}
				}
				if (flag2 && bounds.size.y > 0.5f)
				{
					num = Mathf.Clamp((bounds.max.y - _body.transform.position.y) / Mathf.Max(0.01f, bodyScale), 1f, 3.2f);
				}
			}
			Transform headBone = _headBone;
			Transform transform = FindMutationAnchor();
			if (headBone == null && transform == null)
			{
				return;
			}
			if (headBone != null)
			{
				Transform parent = CreateMutationRoot("MutationEyes", headBone);
				float y = num * 0.925f;
				float num2 = (flag ? 0.046f : 0.038f);
				CreateMutationPiece(parent, "EyeGlowL", headBone, PrimitiveType.Sphere, new Vector3(-0.064f, y, 0.125f), Quaternion.identity, new Vector3(num2, num2 * 0.45f, num2 * 0.18f), material);
				CreateMutationPiece(parent, "EyeGlowR", headBone, PrimitiveType.Sphere, new Vector3(0.064f, y, 0.125f), Quaternion.identity, new Vector3(num2, num2 * 0.45f, num2 * 0.18f), material);
				if (flag)
				{
					CreateMutationPiece(parent, "CrownMid", headBone, PrimitiveType.Capsule, new Vector3(0f, num * 0.985f, 0.01f), Quaternion.identity, new Vector3(0.026f, 0.072f, 0.026f), mutationBoneMaterial);
					CreateMutationPiece(parent, "CrownL", headBone, PrimitiveType.Capsule, new Vector3(-0.07f, num * 0.97f, 0f), Quaternion.Euler(0f, 0f, 16f), new Vector3(0.023f, 0.058f, 0.023f), mutationBoneMaterial);
					CreateMutationPiece(parent, "CrownR", headBone, PrimitiveType.Capsule, new Vector3(0.07f, num * 0.97f, 0f), Quaternion.Euler(0f, 0f, -16f), new Vector3(0.023f, 0.058f, 0.023f), mutationBoneMaterial);
				}
			}
			if (transform != null)
			{
				Transform parent2 = CreateMutationRoot("MutationSpikes", transform);
				float num3 = num * 0.66f;
				CreateMutationPiece(parent2, "WoundL", transform, PrimitiveType.Sphere, new Vector3(-0.035f, num3, 0.142f), Quaternion.Euler(0f, 0f, 22f), new Vector3(0.05f, 0.012f, 0.008f), mutationWoundMaterial);
				CreateMutationPiece(parent2, "WoundR", transform, PrimitiveType.Sphere, new Vector3(0.035f, num3 - 0.02f, 0.142f), Quaternion.Euler(0f, 0f, -22f), new Vector3(0.05f, 0.012f, 0.008f), mutationWoundMaterial);
				if (flag)
				{
					CreateMutationPiece(parent2, "WoundMid", transform, PrimitiveType.Sphere, new Vector3(0f, num3 - 0.055f, 0.142f), Quaternion.identity, new Vector3(0.045f, 0.011f, 0.008f), mutationWoundMaterial);
				}
				float num4 = num * 0.74f;
				float y2 = (flag ? 0.12f : 0.085f);
				float num5 = (flag ? 0.033f : 0.028f);
				CreateMutationPiece(parent2, "SpineL", transform, PrimitiveType.Capsule, new Vector3(-0.19f, num4, -0.06f), Quaternion.Euler(-18f, 0f, 18f), new Vector3(num5, y2, num5), mutationBoneMaterial);
				CreateMutationPiece(parent2, "SpineR", transform, PrimitiveType.Capsule, new Vector3(0.19f, num4, -0.06f), Quaternion.Euler(-18f, 0f, -18f), new Vector3(num5, y2, num5), mutationBoneMaterial);
				if (flag)
				{
					CreateMutationPiece(parent2, "SpineBackL", transform, PrimitiveType.Capsule, new Vector3(-0.1f, num4 + 0.08f, -0.09f), Quaternion.Euler(-26f, 0f, 12f), new Vector3(0.03f, 0.11f, 0.03f), mutationBoneMaterial);
					CreateMutationPiece(parent2, "SpineBackR", transform, PrimitiveType.Capsule, new Vector3(0.1f, num4 + 0.08f, -0.09f), Quaternion.Euler(-26f, 0f, -12f), new Vector3(0.03f, 0.11f, 0.03f), mutationBoneMaterial);
				}
			}
		}

		private Transform FindMutationAnchor()
		{
			if (_animator != null && _animator.avatar != null && _animator.avatar.isHuman)
			{
				Transform boneTransform = _animator.GetBoneTransform(HumanBodyBones.Chest);
				if (boneTransform != null)
				{
					return boneTransform;
				}
				Transform boneTransform2 = _animator.GetBoneTransform(HumanBodyBones.Spine);
				if (boneTransform2 != null)
				{
					return boneTransform2;
				}
			}
			if (_body != null)
			{
				Transform[] componentsInChildren = _body.GetComponentsInChildren<Transform>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					if (componentsInChildren[i].name.IndexOf("chest", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						return componentsInChildren[i];
					}
				}
				for (int j = 0; j < componentsInChildren.Length; j++)
				{
					if (componentsInChildren[j].name.IndexOf("spine", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						return componentsInChildren[j];
					}
				}
			}
			if (!(_body != null))
			{
				return null;
			}
			return _body.transform;
		}

		private Transform CreateMutationRoot(string name, Transform bone)
		{
			GameObject gameObject = new GameObject(name);
			gameObject.layer = base.gameObject.layer;
			gameObject.transform.SetParent(bone, worldPositionStays: false);
			_mutationRoots.Add(gameObject.transform);
			return gameObject.transform;
		}

		private Transform CreateMutationPiece(Transform parent, string name, Transform bone, PrimitiveType primitive, Vector3 bodyLocalPos, Quaternion bodyLocalRot, Vector3 bodyLocalScale, Material mat)
		{
			GameObject obj = GameObject.CreatePrimitive(primitive);
			obj.name = name;
			Collider component = obj.GetComponent<Collider>();
			if (component != null)
			{
				UnityEngine.Object.Destroy(component);
			}
			obj.layer = parent.gameObject.layer;
			obj.transform.SetParent(parent, worldPositionStays: false);
			obj.transform.localPosition = bone.InverseTransformPoint(_body.transform.TransformPoint(bodyLocalPos));
			obj.transform.localRotation = Quaternion.Inverse(bone.rotation) * _body.transform.rotation * bodyLocalRot;
			obj.transform.localScale = bodyLocalScale;
			Renderer component2 = obj.GetComponent<Renderer>();
			component2.sharedMaterial = mat;
			component2.shadowCastingMode = ShadowCastingMode.Off;
			component2.receiveShadows = false;
			return obj.transform;
		}

		private static Material CreateAccessoryMaterial(Color c)
		{
			Shader shader = Shader.Find("Unlit/Color");
			if (shader == null)
			{
				shader = Shader.Find("Standard");
			}
			Material material = new Material(shader);
			if (material.HasProperty(MainColorId))
			{
				material.SetColor(MainColorId, c);
			}
			return material;
		}

		private static Transform FindHeadBone(Transform root)
		{
			Transform[] componentsInChildren = root.GetComponentsInChildren<Transform>(includeInactive: true);
			foreach (Transform transform in componentsInChildren)
			{
				if (!(transform == null))
				{
					string text = transform.name;
					int num = text.LastIndexOf(':');
					if (num >= 0)
					{
						text = text.Substring(num + 1);
					}
					if (text.Equals("head", StringComparison.OrdinalIgnoreCase) || text.Equals("mixamorigHead", StringComparison.OrdinalIgnoreCase) || text.EndsWith(" head", StringComparison.OrdinalIgnoreCase) || text.EndsWith("_head", StringComparison.OrdinalIgnoreCase))
					{
						return transform;
					}
				}
			}
			Transform result = null;
			int num2 = -1;
			for (int j = 0; j < componentsInChildren.Length; j++)
			{
				string text2 = componentsInChildren[j].name;
				int num3 = text2.LastIndexOf('.');
				if (num3 >= 0 && num3 < text2.Length - 1 && text2.Substring(0, num3).IndexOf("spine", StringComparison.OrdinalIgnoreCase) >= 0 && int.TryParse(text2.Substring(num3 + 1), out var result2) && result2 > num2)
				{
					num2 = result2;
					result = componentsInChildren[j];
				}
			}
			return result;
		}

		private void CalibrateHitVolumes()
		{
			_torsoHitCalibrated = false;
			_headHitOffset = new Vector3(0f, 0.06f, 0f) * _bodyScale;
			_headHitHalf = new Vector3(0.11f, 0.14f, 0.12f) * _bodyScale;
			_torsoBone = null;
			_torsoHitOffset = new Vector3(0f, 1.05f, 0f) * _bodyScale;
			_torsoHitHalf = new Vector3(0.3f, 0.36f, 0.22f) * _bodyScale;
			if (_body == null)
			{
				return;
			}
			Quaternion rotation = _body.transform.rotation;
			Quaternion rotation2 = ((_headBone != null) ? (_headBone.rotation * _headAxesInBone) : rotation);
			SkinnedMeshRenderer[] componentsInChildren = _body.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
			if (_headBone != null)
			{
				List<Vector3> list = new List<Vector3>(512);
				CollectBakedWeighted(componentsInChildren, _headBone, null, 0.5f, list);
				if (list.Count >= 8)
				{
					Vector3 position = _headBone.position;
					Quaternion quaternion = Quaternion.Inverse(rotation2);
					Vector3 vector;
					Vector3 vector2 = (vector = quaternion * (list[0] - position));
					for (int i = 1; i < list.Count; i++)
					{
						Vector3 rhs = quaternion * (list[i] - position);
						vector = Vector3.Min(vector, rhs);
						vector2 = Vector3.Max(vector2, rhs);
					}
					Vector3 headHitOffset = (vector + vector2) * 0.5f;
					Vector3 vector3 = (vector2 - vector) * 0.5f;
					_headHitOffset = headHitOffset;
					_headHitHalf = new Vector3(Mathf.Max(0.075f, vector3.x * 1.1f), Mathf.Max(0.09f, vector3.y * 1.1f), Mathf.Max(0.08f, vector3.z * 1.1f));
				}
			}
			if (_animator != null && _animator.avatar != null && _animator.avatar.isHuman)
			{
				_torsoBone = _animator.GetBoneTransform(HumanBodyBones.Chest);
				if (_torsoBone == null)
				{
					_torsoBone = _animator.GetBoneTransform(HumanBodyBones.Spine);
				}
			}
			if (_torsoBone == null)
			{
				Transform[] componentsInChildren2 = _body.GetComponentsInChildren<Transform>(includeInactive: true);
				for (int j = 0; j < componentsInChildren2.Length; j++)
				{
					string text = componentsInChildren2[j].name;
					if (text.IndexOf("Chest", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Spine", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						_torsoBone = componentsInChildren2[j];
						break;
					}
				}
			}
			HashSet<Transform> hashSet = new HashSet<Transform>();
			Transform[] componentsInChildren3 = _body.GetComponentsInChildren<Transform>(includeInactive: true);
			for (int k = 0; k < componentsInChildren3.Length; k++)
			{
				string text2 = componentsInChildren3[k].name.ToLowerInvariant();
				if (text2.Contains("chest") || text2.Contains("spine") || text2.Contains("hips") || text2.Contains("pelvis"))
				{
					hashSet.Add(componentsInChildren3[k]);
				}
			}
			if (hashSet.Count > 0)
			{
				List<Vector3> list2 = new List<Vector3>(2048);
				CollectBakedWeighted(componentsInChildren, null, hashSet, 0.6f, list2);
				if (list2.Count >= 24)
				{
					Quaternion quaternion2 = Quaternion.Inverse(rotation);
					Vector3 position2 = base.transform.position;
					Vector3 vector4;
					Vector3 vector5 = (vector4 = quaternion2 * (list2[0] - position2));
					for (int l = 1; l < list2.Count; l++)
					{
						Vector3 rhs2 = quaternion2 * (list2[l] - position2);
						vector4 = Vector3.Min(vector4, rhs2);
						vector5 = Vector3.Max(vector5, rhs2);
					}
					Vector3 torsoHitOffset = (vector4 + vector5) * 0.5f;
					Vector3 vector6 = (vector5 - vector4) * 0.5f;
					_torsoHitOffset = torsoHitOffset;
					_torsoHitHalf = new Vector3(Mathf.Max(0.18f, vector6.x * 1.1f), Mathf.Max(0.18f, vector6.y * 1.1f), Mathf.Max(0.12f, vector6.z * 1.1f));
					_torsoHitCalibrated = true;
				}
			}
			_headCalibRot = ((_headBone != null) ? _headBone.rotation : rotation);
		}

		private static void CollectBakedWeighted(SkinnedMeshRenderer[] smrs, Transform singleBone, HashSet<Transform> boneSet, float minWeight, List<Vector3> outWorld)
		{
			foreach (SkinnedMeshRenderer skinnedMeshRenderer in smrs)
			{
				Mesh sharedMesh = skinnedMeshRenderer.sharedMesh;
				if (sharedMesh == null || skinnedMeshRenderer.bones == null)
				{
					continue;
				}
				int num = skinnedMeshRenderer.bones.Length;
				bool[] array = null;
				int num2 = -1;
				if (boneSet != null)
				{
					array = new bool[num];
					bool flag = false;
					for (int j = 0; j < num; j++)
					{
						Transform transform = skinnedMeshRenderer.bones[j];
						if (transform != null && boneSet.Contains(transform))
						{
							array[j] = true;
							flag = true;
						}
					}
					if (!flag)
					{
						continue;
					}
				}
				else
				{
					for (int k = 0; k < num; k++)
					{
						if (skinnedMeshRenderer.bones[k] == singleBone)
						{
							num2 = k;
							break;
						}
					}
					if (num2 < 0)
					{
						continue;
					}
				}
				BoneWeight[] boneWeights = sharedMesh.boneWeights;
				if (boneWeights.Length == 0)
				{
					continue;
				}
				Mesh mesh = new Mesh();
				skinnedMeshRenderer.BakeMesh(mesh, useScale: true);
				Vector3[] vertices = mesh.vertices;
				Matrix4x4 localToWorldMatrix = skinnedMeshRenderer.transform.localToWorldMatrix;
				int num3 = Mathf.Min(vertices.Length, boneWeights.Length);
				for (int l = 0; l < num3; l++)
				{
					BoneWeight boneWeight = boneWeights[l];
					float num4;
					if (array != null)
					{
						num4 = 0f;
						int boneIndex = boneWeight.boneIndex0;
						if (boneIndex >= 0 && boneIndex < num && array[boneIndex])
						{
							num4 += boneWeight.weight0;
						}
						boneIndex = boneWeight.boneIndex1;
						if (boneIndex >= 0 && boneIndex < num && array[boneIndex])
						{
							num4 += boneWeight.weight1;
						}
						boneIndex = boneWeight.boneIndex2;
						if (boneIndex >= 0 && boneIndex < num && array[boneIndex])
						{
							num4 += boneWeight.weight2;
						}
						boneIndex = boneWeight.boneIndex3;
						if (boneIndex >= 0 && boneIndex < num && array[boneIndex])
						{
							num4 += boneWeight.weight3;
						}
					}
					else
					{
						num4 = ((boneWeight.boneIndex0 == num2) ? boneWeight.weight0 : 0f) + ((boneWeight.boneIndex1 == num2) ? boneWeight.weight1 : 0f) + ((boneWeight.boneIndex2 == num2) ? boneWeight.weight2 : 0f) + ((boneWeight.boneIndex3 == num2) ? boneWeight.weight3 : 0f);
					}
					if (num4 >= minWeight)
					{
						outWorld.Add(localToWorldMatrix.MultiplyPoint3x4(vertices[l]));
					}
				}
				UnityEngine.Object.Destroy(mesh);
			}
		}

		private static bool IntersectOBB(Vector3 origin, Vector3 direction, Vector3 center, Quaternion axes, Vector3 half, float limit, out float distance)
		{
			distance = 0f;
			Quaternion quaternion = Quaternion.Inverse(axes);
			Vector3 vector = quaternion * (origin - center);
			Vector3 vector2 = quaternion * direction;
			float tmin = 0f;
			float tmax = limit;
			if (!Slab(vector.x, vector2.x, half.x, ref tmin, ref tmax))
			{
				return false;
			}
			if (!Slab(vector.y, vector2.y, half.y, ref tmin, ref tmax))
			{
				return false;
			}
			if (!Slab(vector.z, vector2.z, half.z, ref tmin, ref tmax))
			{
				return false;
			}
			if (tmax < 0f || tmin > limit)
			{
				return false;
			}
			distance = tmin;
			return true;
		}

		private static bool Slab(float p, float d, float h, ref float tmin, ref float tmax)
		{
			if (Mathf.Abs(d) < 1E-06f)
			{
				return Mathf.Abs(p) <= h;
			}
			float num = 1f / d;
			float num2 = (0f - h - p) * num;
			float num3 = (h - p) * num;
			if (num2 > num3)
			{
				float num4 = num2;
				num2 = num3;
				num3 = num4;
			}
			tmin = Mathf.Max(tmin, num2);
			tmax = Mathf.Min(tmax, num3);
			return tmin <= tmax;
		}

		internal bool TryRaycastHitZone(Vector3 origin, Vector3 direction, float limit, out float distance, out HitZone zone)
		{
			distance = 0f;
			zone = HitZone.Limb;
			if (IsDead || IsPlayerProxy || !base.isActiveAndEnabled)
			{
				return false;
			}
			if (_headBone != null && Quaternion.Angle(_headBone.rotation, _headCalibRot) > 18f)
			{
				CalibrateHitVolumes();
			}
			Quaternion quaternion = ((_body != null) ? _body.transform.rotation : base.transform.rotation);
			Quaternion quaternion2 = ((_headBone != null) ? (_headBone.rotation * _headAxesInBone) : quaternion);
			Vector3 vector = Vector3.zero;
			if (_headBone != null)
			{
				vector = _headBone.position + quaternion2 * _headHitOffset;
				if (IntersectOBB(origin, direction, vector, quaternion2, _headHitHalf, limit, out var distance2))
				{
					distance = distance2;
					zone = HitZone.Head;
					return true;
				}
			}
			Vector3 center = (_torsoHitCalibrated ? (base.transform.position + quaternion * _torsoHitOffset) : ((!(_torsoBone != null)) ? (((_headBone != null) ? vector : (base.transform.position + quaternion * (new Vector3(0f, 1.05f, 0f) * _bodyScale))) - quaternion * (new Vector3(0f, 0.4f, 0f) * _bodyScale)) : _torsoBone.position));
			if (IntersectOBB(origin, direction, center, quaternion, _torsoHitHalf, limit, out var distance3))
			{
				distance = distance3;
				zone = HitZone.Torso;
				return true;
			}
			return false;
		}

		internal bool TryRaycastHead(Vector3 origin, Vector3 direction, float limit, out float distance)
		{
			HitZone zone;
			bool flag = TryRaycastHitZone(origin, direction, limit, out distance, out zone);
			if (flag && zone != 0)
			{
				distance = 0f;
				return false;
			}
			return flag;
		}

		private void BuildFallbackCapsule()
		{
			GameObject gameObject = GameObject.CreatePrimitive(PrimitiveType.Capsule);
			gameObject.name = "Body";
			_bodyScale = 1f;
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			gameObject.transform.localPosition = new Vector3(0f, _isMother ? 1.1f : 0.95f, 0f);
			gameObject.transform.localScale = (_isMother ? new Vector3(1f, 2.2f, 1f) : new Vector3(0.8f, 1.9f, 0.8f));
			Collider component = gameObject.GetComponent<Collider>();
			if (component != null)
			{
				UnityEngine.Object.Destroy(component);
			}
			Color color = (_isMother ? new Color(0.6f, 0.08f, 0.06f) : new Color(0.15f, 0.35f, 0.12f));
			Material material = new Material(Shader.Find((GraphicsSettings.currentRenderPipeline != null) ? "Universal Render Pipeline/Lit" : "Standard"))
			{
				color = color
			};
			_fallbackRenderer = gameObject.GetComponent<Renderer>();
			_fallbackRenderer.material = material;
			_baseColor = color;
			_renderers = new Renderer[1] { _fallbackRenderer };
			_handTintMul = new float[_renderers.Length];
			_body = gameObject;
			_hasModel = false;
			BuildHpBar();
		}

		private void SetupAnimStates()
		{
			if (_isHound)
			{
				_idleState = "Idle_1";
				_walkState = "Run";
				_attackState = "Attack_1";
				_hitState = null;
				_dieState = "death_1";
				_fakeDeathFall = false;
			}
			else if (_form == ZombieForm.Terminator)
			{
				_idleState = "NecroZomb_Idle1_";
				_walkState = "NecroZomb_Run1";
				_attackState = "NecroZomb_Hit1";
				_hitState = "NecroZomb_GetHit1";
				_dieState = "NecroZomb_Dead1";
				_fakeDeathFall = false;
			}
			else if (UsesClassController)
			{
				_idleState = "Idle";
				_walkState = "Walk";
				_attackState = "Attack";
				_hitState = null;
				_dieState = "Death";
				_fakeDeathFall = false;
			}
			else
			{
				_idleState = "Idle 01";
				_walkState = "Walk fwd 01";
				_attackState = "Strike 01";
				_hitState = null;
				_dieState = "Damage";
				_fakeDeathFall = true;
			}
		}

		private void CacheAttackClipLength()
		{
			_attackClipLength = 0f;
			if (_animator == null || _animator.runtimeAnimatorController == null)
			{
				return;
			}
			AnimationClip[] animationClips = _animator.runtimeAnimatorController.animationClips;
			for (int i = 0; i < animationClips.Length; i++)
			{
				if (animationClips[i] != null && animationClips[i].name == _attackState)
				{
					_attackClipLength = animationClips[i].length;
					break;
				}
			}
			if (_attackClipLength <= 0.01f)
			{
				_attackClipLength = 0f;
			}
			_walkClipLength = 0f;
			if (_walkOverrideApplied && _walkMotionClip != null)
			{
				_walkClipLength = _walkMotionClip.length;
			}
			else if (_animator != null && _animator.runtimeAnimatorController != null)
			{
				animationClips = _animator.runtimeAnimatorController.animationClips;
				for (int j = 0; j < animationClips.Length; j++)
				{
					if (animationClips[j] != null && animationClips[j].name == _walkState)
					{
						_walkClipLength = animationClips[j].length;
						break;
					}
				}
			}
			if (_classId != 0)
			{
				Debug.Log($"[ZWalk] {base.name}({DisplayName}) 覆盖={_walkOverrideApplied} " + "踏步片段=" + ((_walkMotionClip != null) ? _walkMotionClip.name : "null") + " " + $"步长={_walkClipLength:F2}s 状态名={_walkState} " + "控制器=" + ((_animator != null && _animator.runtimeAnimatorController != null) ? _animator.runtimeAnimatorController.name : "null"));
			}
		}

		private void PlayAttackAnimation(float interval)
		{
			if (!(_animator == null) && !(_animator.runtimeAnimatorController == null) && !string.IsNullOrEmpty(_attackState))
			{
				interval = Mathf.Max(0.2f, interval);
				float num = ((_attackClipLength > 0.05f) ? _attackClipLength : interval);
				_attackAnimSpeed = Mathf.Clamp(num / interval, 0.8f, 4f);
				_animator.speed = _attackAnimSpeed;
				_animator.Play(_attackState, 0, 0f);
				_currentAnimState = _attackState;
				_attackAnimUntil = Time.time + interval;
			}
		}

		private void OnEnable()
		{
			_onRoar = delegate(ZombieRoarEvent e)
			{
				if (Vector3.Distance(base.transform.position, e.position) <= e.radius)
				{
					_rallyPos = e.position;
					_rallyTime = Time.time;
				}
			};
			_unsubRoar = EventBus.Subscribe(_onRoar);
		}

		private void OnDisable()
		{
			_unsubRoar?.Invoke();
			_unsubRoar = null;
		}

		private void OnDestroy()
		{
			if (_wallProbeCol != null)
			{
				_wallProbes.Remove(_wallProbeCol);
			}
			if (_wallProbeGo != null)
			{
				UnityEngine.Object.Destroy(_wallProbeGo);
			}
			_wallProbeGo = null;
			_wallProbeCol = null;
			if (_ghostHandActive)
			{
				EndGhostHandChannel();
			}
		}

		private void Update()
		{
			if (_state == State.Die || (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused))
			{
				return;
			}
			if (IsSpawnInvulnerable)
			{
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = true;
				}
				_state = State.Idle;
				_stateTimer = 0.2f;
				ApplyHitFeedback();
				UpdateAnimator();
				UpdateFootsteps();
				_lean = Mathf.MoveTowards(_lean, 0f, 120f * Time.deltaTime);
				base.transform.rotation = _baseRot;
				return;
			}
			if (_isHound)
			{
				UpdateHound();
				ApplyHitFeedback();
				UpdateAnimator();
				UpdateFootsteps();
				base.transform.rotation = _baseRot;
				return;
			}
			UpdateHop();
			if ((_pendingLeap && _hopTime <= 0f) || float.IsNaN(_hopTime))
			{
				_hopTime = 0f;
				_pendingLeap = false;
			}
			if (_agent != null && _hopTime <= 0f && !_pendingLeap && _hopAgentSuspended)
			{
				_agent.updatePosition = _hopAgentUpdatePos;
				_hopAgentSuspended = false;
			}
			if (_chaseLadder == null && !OnChaseLadder)
			{
				CheckStuck();
			}
			UpdateClassInnate(Time.deltaTime);
			if (!OnChaseLadder)
			{
				UpdateKnockback();
			}
			UpdateStaticRegen();
			TickPassiveSkills(Time.deltaTime);
			TickGhostHand();
			UpdateSkillVisuals();
			if (_staggerUntil > 0f && Time.time >= _staggerUntil)
			{
				_staggerUntil = 0f;
				if (_agent != null && _agent.enabled)
				{
					_agent.avoidancePriority = _baseAvoidancePriority;
				}
			}
			TickTacticalSkills();
			if (_hopTime <= 0f && !_pendingLeap)
			{
				switch (_state)
				{
				case State.Idle:
					_stateTimer -= Time.deltaTime;
					if (_stateTimer <= 0f || (_match != null && _match.AliveHumanCount > 0))
					{
						_state = State.Chase;
					}
					_lean = Mathf.MoveTowards(_lean, 0f, 60f * Time.deltaTime);
					break;
				case State.Chase:
					HandleChase();
					break;
				case State.Attack:
					HandleAttack();
					break;
				}
			}
			TickNoIdleGuard();
			ApplyHitFeedback();
			UpdateAnimator();
			UpdateFootsteps();
			if (_hasModel && _body != null && Quaternion.Angle(_body.transform.localRotation, Quaternion.identity) > 5f)
			{
				_body.transform.localRotation = Quaternion.identity;
			}
			float target = (IsClimbingVertically ? 18f : ((Time.time < _stackBaseUntil) ? 12f : ((_state != State.Attack) ? ((_state != State.Chase) ? 0f : (_hasModel ? 4f : 12f)) : (_hasModel ? 8f : 28f))));
			_lean = Mathf.MoveTowards(_lean, target, 120f * Time.deltaTime);
			base.transform.rotation = _baseRot * Quaternion.Euler(_lean, 0f, 0f);
			if (_state == State.Attack && _hopTime <= 0f && Time.time >= _staggerUntil && Time.time < _lungeUntil)
			{
				AdvanceAttackLunge();
			}
			TickTouchInfection();
			LogMoveDiagnostics();
		}

		private void LogMoveDiagnostics()
		{
			if (_isHound || _diagCount >= 8)
			{
				return;
			}
			_diagTimer -= Time.deltaTime;
			if (!(_diagTimer > 0f))
			{
				_diagTimer = 2f;
				if (_diagCount == 0)
				{
					_diagLastPos = base.transform.position;
				}
				_diagCount++;
				Vector3 position = base.transform.position;
				Vector3 vector = position - _diagLastPos;
				vector.y = 0f;
				_diagLastPos = position;
				Vector3 vector2 = ((_body != null) ? (_body.transform.position - position) : Vector3.zero);
				Vector3 vector3 = ((_motionRoot != null) ? (_motionRoot.localPosition - _motionRootBindPos) : Vector3.zero);
				Vector3 vector4 = ((_hipsBone != null) ? (_hipsBone.localPosition - _hipsBindLocalPos) : Vector3.zero);
				bool num = _agent != null && _agent.enabled && _agent.isOnNavMesh;
				float num2 = (num ? _agent.velocity.magnitude : (-1f));
				float num3 = (num ? _agent.speed : (-1f));
				bool flag = num && _agent.isStopped;
				float num4 = (num ? _agent.remainingDistance : (-1f));
				float num5 = Mathf.Max(0f, _staggerUntil - Time.time);
				Vector3 chaseTargetPos = GetChaseTargetPos();
				float num6 = ((chaseTargetPos == Vector3.zero) ? (-1f) : HorizontalDistanceTo(chaseTargetPos));
				float num7 = ((chaseTargetPos == Vector3.zero) ? 0f : (chaseTargetPos.y - position.y));
				string text = "无agent";
				if (num)
				{
					text = $"hasPath={_agent.hasPath} pending={_agent.pathPending} status={_agent.pathStatus} " + $"dest=({_agent.destination.x:F1},{_agent.destination.y:F1},{_agent.destination.z:F1}) " + $"cdest=({_chaseDest.x:F1},{_chaseDest.z:F1}) updPos={_agent.updatePosition}";
				}
				Debug.Log($"[ZMove]{_diagCount} {base.name} cls={_classId} form={_form} 2s位移={vector.magnitude:F2} " + $"agentVel={num2:F2} speed={num3:F2} stopped={flag} 剩余={num4:F1} " + $"目标距={num6:F2} vGap={num7:F2} 状态={_state} 硬直={num5:F2} 垂直={_targetUnreachable} " + $"警戒={_physicsBlockedTime:F2} warpN={_dbgWarpCount} " + $"pos=({position.x:F1},{position.y:F1},{position.z:F1}) tgt=({chaseTargetPos.x:F1},{chaseTargetPos.y:F1},{chaseTargetPos.z:F1}) {text} " + $"bodyOff=({vector2.x:F2},{vector2.z:F2}) motionRoot=({vector3.x:F2},{vector3.z:F2}) hips=({vector4.x:F2},{vector4.z:F2})");
				_dbgWarpCount = 0;
			}
		}

		private void AdvanceAttackLunge()
		{
			float num = Mathf.Max(0f, Vector3.Dot(base.transform.position - _lungeOrigin, _lungeDirection));
			float num2 = Mathf.Min(3.5f * Time.deltaTime, _lungeDistance - num);
			if (num2 > 0f)
			{
				LungeMove(_lungeDirection * num2);
			}
		}

		private void LungeMove(Vector3 delta)
		{
			Vector3 position = base.transform.position;
			Vector3 supported = position + delta;
			bool flag = _agent != null && _agent.enabled && _agent.isOnNavMesh;
			bool flag2 = Time.time < _physicalLedgeUntil;
			if ((flag || BotPerception.TryFindWalkSupport(supported, out supported)) && BotPerception.StandingMoveClear(position, supported, flag2 ? 0.12f : ChaseBodyRadius, flag2 ? 1.2f : ChaseBodyHeight))
			{
				if (flag)
				{
					_agent.Move(supported - position);
				}
				else
				{
					base.transform.position = supported;
				}
			}
		}

		internal static bool IsWallProbe(Collider collider)
		{
			if (collider != null)
			{
				return _wallProbes.Contains(collider);
			}
			return false;
		}

		private void CheckStuck()
		{
			if (_agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.isOnOffMeshLink)
			{
				_stuckTimer = 0f;
				_stuckPos = base.transform.position;
				_physicsBlockedTime = 0f;
				return;
			}
			if (Time.time < _bodyContactUntil)
			{
				_stuckTimer = 0f;
				_stuckPos = base.transform.position;
				return;
			}
			bool flag = _state == State.Chase && !_targetUnreachable && _agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.remainingDistance > 1.5f;
			if (!(_hopTime <= 0f) || (!flag && !(_physicsBlockedTime > 0.05f)))
			{
				_stuckTimer = 0f;
				_stuckPos = base.transform.position;
				return;
			}
			_ledgeProbeTimer -= Time.deltaTime;
			if (_ledgeProbeTimer <= 0f)
			{
				_ledgeProbeTimer = 0.3f;
				if (TryHopLowObstacle())
				{
					_stuckTimer = 0f;
					_stuckPos = base.transform.position;
					return;
				}
			}
			if (_stuckTimer <= 0f)
			{
				_stuckPos = base.transform.position;
			}
			_stuckTimer += Time.deltaTime;
			if (_stuckTimer >= 0.45f && _stuckTimer < 1.2f && TryHopLowObstacle())
			{
				_stuckTimer = 0f;
				_stuckPos = base.transform.position;
			}
			else
			{
				if (!(_stuckTimer >= 1.2f))
				{
					return;
				}
				if (Vector3.Distance(base.transform.position, _stuckPos) < 0.35f)
				{
					Vector3? vector = BioZClimbPoints.Nearest(base.transform.position, 6f);
					Vector3 vault2;
					if (vector.HasValue)
					{
						if (Vector3.Distance(base.transform.position, vector.Value) > 2f && _agent != null && _agent.enabled && _agent.isOnNavMesh)
						{
							_climbTarget = vector.Value;
							_agent.SetDestination(_climbTarget);
							_chaseDest = _climbTarget;
						}
						else
						{
							_climbTarget = Vector3.zero;
							TryStackAtClimbPoint();
							if (BotPerception.FindVaultPoint(base.transform.position, _chaseDest, out var vault) && HopArcClear(base.transform.position, vault, HopArcFor(1.2f)))
							{
								WarpHop(vault, 1.2f);
							}
						}
					}
					else if (BotPerception.FindVaultPoint(base.transform.position, _chaseDest, out vault2) && HopArcClear(base.transform.position, vault2, HopArcFor(1.2f)))
					{
						WarpHop(vault2, 1.2f);
					}
				}
				_stuckTimer = 0f;
				_stuckPos = base.transform.position;
			}
		}

		private void EnforcePhysicsMoveGuard()
		{
			if (_hopTime > 0f || _pendingLeap)
			{
				_guardPos = base.transform.position;
			}
			else
			{
				if (IsPlayerProxy)
				{
					return;
				}
				if (_state == State.Die)
				{
					_guardPos = base.transform.position;
					return;
				}
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.isOnOffMeshLink)
				{
					_guardPos = base.transform.position;
					return;
				}
				Vector3 position = base.transform.position;
				if (!_guardInit)
				{
					_guardInit = true;
					_guardPos = position;
					return;
				}
				if (!OnChaseLadder && Time.time >= _knockUntil && Time.time >= _stackExemptUntil && BotPerception.BodyStepBlocked(_rootCol, _guardPos, position))
				{
					_bodyContactUntil = Time.time + 0.35f;
					_stuckTimer = 0f;
					_stuckPos = _guardPos;
					Vector3 vector = position - _guardPos;
					Vector3 vector2 = BotPerception.SlideHorizontalStep(_rootCol, _guardPos, new Vector3(vector.x, 0f, vector.z));
					if (vector2.sqrMagnitude > 1E-06f)
					{
						Vector3 vector3 = _guardPos + vector2;
						bool flag = Time.time < _physicalLedgeUntil;
						if (_corridorDirect ? BotPerception.StandingMoveClear(_guardPos, vector3, flag ? 0.12f : ChaseBodyRadius, flag ? 1.2f : ChaseBodyHeight) : BotPerception.WorldCapsuleBlocked(_guardPos + Vector3.up, vector3 + Vector3.up, flag ? 0.12f : 0.38f))
						{
							if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
							{
								_agent.nextPosition = vector3;
							}
							base.transform.position = vector3;
							_guardPos = base.transform.position;
							return;
						}
					}
					if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
					{
						_agent.nextPosition = _guardPos;
					}
					base.transform.position = _guardPos;
					return;
				}
				if (_agent == null || !_agent.enabled)
				{
					_guardPos = position;
					return;
				}
				Vector3 vector4 = position - _guardPos;
				vector4.y = 0f;
				float magnitude = vector4.magnitude;
				if (magnitude < 0.02f)
				{
					_physicsBlockedTime = Mathf.Max(0f, _physicsBlockedTime - Time.deltaTime * 2f);
					_guardPos = position;
					return;
				}
				if (magnitude > 0.6f)
				{
					_guardPos = position;
					return;
				}
				bool flag2 = Time.time < _physicalLedgeUntil;
				Collider blocker = null;
				if (_corridorDirect ? (!BotPerception.StandingMoveClear(_guardPos, position, flag2 ? 0.12f : ChaseBodyRadius, flag2 ? 1.2f : ChaseBodyHeight)) : BotPerception.WorldCapsuleBlocked(_guardPos + Vector3.up, position + Vector3.up, flag2 ? 0.12f : 0.38f, out blocker))
				{
					if (TryHopLowObstacle())
					{
						_physicsBlockedTime = 0f;
						_stuckTimer = 0f;
						_stuckPos = base.transform.position;
						_guardPos = base.transform.position;
						return;
					}
					_physicsBlockedTime = Mathf.Min(_physicsBlockedTime + Time.deltaTime, 2f);
					if (_agent.isOnNavMesh)
					{
						_agent.Move(_guardPos - position);
					}
					else
					{
						base.transform.position = _guardPos;
					}
					_guardPos = base.transform.position;
				}
				else
				{
					_physicsBlockedTime = Mathf.Max(0f, _physicsBlockedTime - Time.deltaTime * 2f);
					_guardPos = base.transform.position;
				}
			}
		}

		private bool TryHopLowObstacle(Vector3? intendedDestination = null)
		{
			if (Time.time < _nextHopTry)
			{
				return false;
			}
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			{
				return false;
			}
			Vector3 dir = (intendedDestination ?? _chaseDest) - base.transform.position;
			dir.y = 0f;
			if (dir.sqrMagnitude < 0.04f)
			{
				return false;
			}
			if (!BotPerception.TryFindLedgeCrossing(base.transform.position, dir, JumpHeight, out var landing, out var _))
			{
				return false;
			}
			_nextHopTry = Time.time + 1f;
			float rise2 = Mathf.Max(0.5f, landing.y - base.transform.position.y);
			if (!HopArcClear(base.transform.position, landing, HopArcFor(rise2)))
			{
				return false;
			}
			WarpHop(landing, rise2);
			return true;
		}

		private void TryStackAtClimbPoint()
		{
			if (_match == null)
			{
				return;
			}
			IReadOnlyList<ZombieEnemy> zombies = _match.Zombies;
			for (int i = 0; i < zombies.Count; i++)
			{
				ZombieEnemy zombieEnemy = zombies[i];
				if (!(zombieEnemy == null) && !(zombieEnemy == this) && !zombieEnemy.IsDead && Vector3.Distance(base.transform.position, zombieEnemy.transform.position) <= 1.2f)
				{
					_stackExemptUntil = Time.time + 2f;
					zombieEnemy._stackExemptUntil = Time.time + 2f;
					zombieEnemy.StartHop();
					break;
				}
			}
		}

		public void BraceAsStackBase()
		{
			if (!IsDead && !IsPlayerProxy && !(Time.time < _stackBaseUntil))
			{
				_stackBaseUntil = Time.time + 2.2f;
				_stackExemptUntil = Time.time + 2.2f;
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = true;
				}
			}
		}

		private static float HopArcFor(float rise)
		{
			return Mathf.Clamp(0.65f + Mathf.Max(0f, rise) * 0.3f, 0.65f, 1.6f);
		}

		private void StartHop(Vector3 fromWorld, Vector3 toWorld, float rise)
		{
			if (!_isHound && !(_body == null))
			{
				if (_hopTime <= 0f)
				{
					_usedAirJump = false;
				}
				_hopFrom = fromWorld;
				_hopTo = toWorld;
				_hopArc = HopArcFor(rise);
				float num = Vector3.Distance(new Vector3(fromWorld.x, 0f, fromWorld.z), new Vector3(toWorld.x, 0f, toWorld.z));
				_hopDur = Mathf.Clamp(0.55f + Mathf.Max(0f, rise) * 0.14f + num * 0.08f, 0.55f, 1.6f);
				if (_hopTime <= 0f && !_hopAgentSuspended && _agent != null && _agent.enabled)
				{
					_hopAgentUpdatePos = _agent.updatePosition;
					_agent.updatePosition = false;
					_agent.isStopped = true;
					_hopAgentSuspended = true;
				}
				_hopTime = _hopDur;
			}
		}

		private void StartHop()
		{
			if (!(_body == null))
			{
				StartHop(base.transform.position, base.transform.position, 0.4f);
			}
		}

		private void WarpHop(Vector3 landing, float rise)
		{
			WarpHopFrom(base.transform.position, landing, rise);
		}

		private void WarpHopFrom(Vector3 fromWorld, Vector3 landing, float rise)
		{
			if (_isHound)
			{
				return;
			}
			_dbgWarpCount++;
			if (_body == null)
			{
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.Warp(landing);
				}
			}
			else
			{
				StartHop(fromWorld, landing, rise);
			}
		}

		private void UpdateHop()
		{
			if (_hopTime <= 0f)
			{
				return;
			}
			if (!_pendingLeap && (_prog?.HasGlide ?? false))
			{
				_hopTime = BotPerception.AdvanceGlideHop(_hopFrom, _hopTo, _hopArc, _hopDur, _hopTime, Time.deltaTime, _prog.GetGlideFallSpeed(1.6f));
			}
			else
			{
				_hopTime -= Time.deltaTime;
			}
			float num = Mathf.Clamp01(1f - _hopTime / Mathf.Max(0.01f, _hopDur));
			base.transform.position = BotPerception.JumpPoint(_hopFrom, _hopTo, _hopArc, num);
			if (_hopTime > 0f)
			{
				if (!_usedAirJump && !_pendingLeap && !_isHound && _prog != null && _prog.HasDoubleJump && num >= 0.5f && num < 0.8f && _hopTo.y > _hopFrom.y + 0.3f)
				{
					float rise = 0.8f * Mathf.Lerp(1f, 1.25f, _prog.SkillLevelScale() - 1f);
					if (HopArcClear(base.transform.position, _hopTo, HopArcFor(rise)))
					{
						_usedAirJump = true;
						StartHop(base.transform.position, _hopTo, rise);
					}
				}
			}
			else if (_pendingLeap)
			{
				_pendingLeap = false;
				WarpHopFrom(_hopTo, _pendingLeapLanding, _pendingLeapRise);
			}
			else
			{
				FinishHop();
			}
		}

		private void FinishHop()
		{
			Vector3 landing = _hopTo;
			Vector3 supported2;
			if (BotPerception.TryFindWalkSupport(landing, out var supported) && BotPerception.StandingMoveClear(base.transform.position, supported, (Time.time < _physicalLedgeUntil) ? 0.12f : ChaseBodyRadius, (Time.time < _physicalLedgeUntil) ? 1.2f : ChaseBodyHeight))
			{
				landing = supported;
			}
			else if (BotPerception.TryFindWalkSupport(base.transform.position, out supported2))
			{
				landing = supported2;
			}
			else if (!TryFindHopFallbackLanding(base.transform.position, out landing))
			{
				landing = base.transform.position;
			}
			base.transform.position = landing;
			if (_agent != null && _hopAgentSuspended)
			{
				_agent.updatePosition = _hopAgentUpdatePos;
				_hopAgentSuspended = false;
			}
			NavMeshHit hit2;
			if (_agent != null && _agent.enabled)
			{
				if (_agent.isOnNavMesh && NavMesh.SamplePosition(landing, out var hit, 0.4f, _agent.areaMask) && Mathf.Abs(hit.position.y - landing.y) <= 0.3f)
				{
					_agent.Warp(landing);
					_agent.isStopped = false;
					_physicalLedgeUntil = 0f;
				}
				else
				{
					_agent.enabled = false;
					_navRetryTimer = 6f;
					_guardInit = false;
					_physicalLedgeUntil = Time.time + 8f;
				}
			}
			else if (_agent != null && NavMesh.SamplePosition(landing, out hit2, 0.4f, _agent.areaMask) && Mathf.Abs(hit2.position.y - landing.y) <= 0.3f)
			{
				_agent.enabled = true;
				if (_agent.Warp(landing))
				{
					_agent.isStopped = false;
					_physicalLedgeUntil = 0f;
					_navRetryTimer = 0f;
				}
				else
				{
					_agent.enabled = false;
				}
			}
			_hopAgentSuspended = false;
			_hopVisualSuppressUntil = Time.time + 0.6f;
		}

		private static bool TryFindHopFallbackLanding(Vector3 around, out Vector3 landing)
		{
			landing = around;
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			for (int i = 1; i <= 4; i++)
			{
				float num = (float)i * 0.4f;
				for (int j = 0; j < 8; j++)
				{
					float f = (float)j * 45f * (MathF.PI / 180f);
					if (Physics.Raycast(around + new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f)) * num + Vector3.up * 0.6f, Vector3.down, out var hitInfo, 3.6f, layerMask, QueryTriggerInteraction.Ignore) && hitInfo.normal.y >= 0.65f && hitInfo.point.y <= around.y + 0.6f && BotPerception.TryFindWalkSupport(hitInfo.point + Vector3.up * 0.02f, out var supported))
					{
						landing = supported;
						return true;
					}
				}
			}
			if (MapNavMeshBaker.IsReady && NavMesh.SamplePosition(around, out var hit, 2f, -1) && Mathf.Abs(hit.position.y - around.y) <= 1.2f)
			{
				landing = hit.position;
				return true;
			}
			return false;
		}

		private bool HopArcClear(Vector3 from, Vector3 to, float arc, float radiusOverride = -1f)
		{
			float radius = ((radiusOverride > 0f) ? radiusOverride : ((_rootCol != null) ? _rootCol.bounds.extents.x : 0.36f));
			float height = ((_rootCol != null) ? _rootCol.bounds.size.y : 1.8f);
			return BotPerception.JumpPathClear(from, to, arc, radius, height);
		}

		private void UpdateBracePose()
		{
			if (!(_body == null) && !(_hopTime > 0f))
			{
				Vector3 bodyRestLocalPos = _bodyRestLocalPos;
				Vector3 vector = Vector3.zero;
				if (_visualWallOffset.sqrMagnitude > 1E-06f)
				{
					vector = base.transform.InverseTransformDirection(_visualWallOffset);
					vector.y = 0f;
					bodyRestLocalPos += vector;
				}
				if ((_body.transform.localPosition - bodyRestLocalPos).sqrMagnitude > 1E-08f)
				{
					_body.transform.localPosition = bodyRestLocalPos;
				}
				if (_hpBarRoot != null)
				{
					_hpBarRoot.localPosition = _hpBarBaseLocalPos + vector;
				}
			}
		}

		private void UpdateVisualDepenetration()
		{
			if (!(_body == null) && !(_rootCol == null) && _rootCol.enabled && !(_hopTime > 0f) && _state != State.Die)
			{
				_depenTimer -= Time.deltaTime;
				if (_depenTimer <= 0f)
				{
					_depenTimer = 0.1f;
					_visualWallTarget = FindVisualWallOffset();
				}
				_visualWallOffset = Vector3.MoveTowards(_visualWallOffset, _visualWallTarget, 2f * Time.deltaTime);
				Vector3 vector = base.transform.InverseTransformDirection(_visualWallOffset);
				vector.y = 0f;
				_rootCol.center = _baseColliderCenter + vector;
			}
		}

		private Vector3 FindVisualWallOffset()
		{
			Vector3 vector = base.transform.position + _baseColliderCenter;
			Vector3 vector2 = Vector3.up * Mathf.Max(0f, _rootCol.height * 0.5f - _rootCol.radius);
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			float radius = _rootCol.radius + 0.35f;
			int num = Physics.OverlapCapsuleNonAlloc(vector - vector2, vector + vector2, radius, _depenBuf, layerMask, QueryTriggerInteraction.Ignore);
			if (_wallProbeGo == null)
			{
				_wallProbeGo = new GameObject("[ZombieWallProbe]");
				int num2 = LayerMask.NameToLayer("MinimapHidden");
				if (num2 >= 0)
				{
					_wallProbeGo.layer = num2;
				}
				_wallProbeCol = _wallProbeGo.AddComponent<CapsuleCollider>();
				_wallProbeCol.isTrigger = true;
				_wallProbes.Add(_wallProbeCol);
			}
			_wallProbeGo.transform.SetPositionAndRotation(base.transform.position, base.transform.rotation);
			_wallProbeCol.direction = _rootCol.direction;
			_wallProbeCol.center = _baseColliderCenter;
			_wallProbeCol.height = _rootCol.height;
			_wallProbeCol.radius = radius;
			Vector3 zero = Vector3.zero;
			for (int i = 0; i < num; i++)
			{
				Collider collider = _depenBuf[i];
				if (!(collider == null) && !(collider == _rootCol) && !(collider == _wallProbeCol) && !BotPerception.IsCharacterCollider(collider) && Physics.ComputePenetration(_wallProbeCol, base.transform.position, base.transform.rotation, collider, collider.transform.position, collider.transform.rotation, out var direction, out var distance))
				{
					direction.y = 0f;
					if (direction.sqrMagnitude > 0.0001f)
					{
						zero += direction.normalized * distance;
					}
				}
			}
			return Vector3.ClampMagnitude(zero, 0.65f);
		}

		private void UpdateClassInnate(float dt)
		{
			UpdateFleshShieldState();
		}

		private bool TryActivateFleshShield()
		{
			if (_state == State.Die || IsHopping)
			{
				return false;
			}
			if (FleshShieldActive)
			{
				return false;
			}
			_fleshShieldUntil = Time.time + 5f;
			_fleshShieldHp = 2000f;
			if (!IsPlayerProxy)
			{
				CreateFleshShieldVisual();
			}
			UpdateFleshShieldState();
			ShowSkillLabel("肉体护盾", FleshShieldFxColor);
			ZombieFx.SkillBurst(base.transform.position, new Color(0.45f, 0.1f, 0.08f, 0.55f), 10, 0.7f);
			Debug.Log($"[BioZ] \ud83d\udee1\ufe0f {DisplayName} 发动【肉体护盾】（吸收 {2000f:0}，{5f:0}s）");
			return true;
		}

		private void BreakFleshShield()
		{
			bool num = _fleshShieldUntil > 0f || _fleshShieldVisual != null;
			_fleshShieldUntil = 0f;
			_fleshShieldHp = 0f;
			DestroyFleshShieldVisual();
			if (num && !IsPlayerProxy)
			{
				ZombieFx.SkillBurst(base.transform.position, new Color(0.45f, 0.1f, 0.08f, 0.5f), 8, 0.6f);
			}
		}

		private void UpdateFleshShieldState()
		{
			if (_fleshShieldUntil <= 0f && _fleshShieldVisual == null)
			{
				return;
			}
			if (Time.time >= _fleshShieldUntil || _fleshShieldHp <= 0f)
			{
				BreakFleshShield();
				return;
			}
			float num = Mathf.Clamp01(_fleshShieldHp / 2000f);
			if (_fleshShieldPlates == null || _fleshShieldPlateScales == null)
			{
				return;
			}
			int num2 = Mathf.CeilToInt(num * (float)_fleshShieldPlates.Length);
			for (int i = 0; i < _fleshShieldPlates.Length; i++)
			{
				Transform transform = _fleshShieldPlates[i];
				if (!(transform == null))
				{
					bool flag = i < num2;
					if (transform.gameObject.activeSelf != flag)
					{
						transform.gameObject.SetActive(flag);
					}
					if (flag)
					{
						transform.localScale = _fleshShieldPlateScales[i];
					}
				}
			}
		}

		private void CreateFleshShieldVisual()
		{
			if (_fleshShieldVisual != null || _body == null)
			{
				return;
			}
			Transform transform = FindMutationAnchor();
			if (transform == null)
			{
				return;
			}
			Material material = FleshShieldPlateMaterial();
			if (material == null)
			{
				return;
			}
			float num = 1.85f;
			if (_renderers != null && _renderers.Length != 0)
			{
				bool flag = false;
				Bounds bounds = default(Bounds);
				for (int i = 0; i < _renderers.Length; i++)
				{
					Renderer renderer = _renderers[i];
					if (!(renderer == null))
					{
						if (!flag)
						{
							bounds = renderer.bounds;
							flag = true;
						}
						else
						{
							bounds.Encapsulate(renderer.bounds);
						}
					}
				}
				if (flag && bounds.size.y > 0.5f)
				{
					num = Mathf.Clamp((bounds.max.y - _body.transform.position.y) / Mathf.Max(0.01f, _bodyScale), 1f, 3.2f);
				}
			}
			float num2 = num / 1.85f;
			GameObject gameObject = new GameObject("FleshShieldPlates");
			gameObject.layer = base.gameObject.layer;
			gameObject.transform.SetParent(transform, worldPositionStays: false);
			Vector3[] array = new Vector3[8]
			{
				new Vector3(-0.095f, 1.26f, 0.145f),
				new Vector3(0.095f, 1.26f, 0.145f),
				new Vector3(0f, 1.12f, 0.15f),
				new Vector3(0f, 0.94f, 0.142f),
				new Vector3(-0.195f, 1.42f, 0.02f),
				new Vector3(0.195f, 1.42f, 0.02f),
				new Vector3(-0.095f, 1.26f, -0.145f),
				new Vector3(0.095f, 1.26f, -0.145f)
			};
			Vector3[] array2 = new Vector3[8]
			{
				new Vector3(0f, 0f, 16f),
				new Vector3(0f, 0f, -16f),
				Vector3.zero,
				Vector3.zero,
				new Vector3(0f, 0f, 20f),
				new Vector3(0f, 0f, -20f),
				new Vector3(0f, 0f, 16f),
				new Vector3(0f, 0f, -16f)
			};
			Vector3[] array3 = new Vector3[8]
			{
				new Vector3(0.1f, 0.13f, 0.016f),
				new Vector3(0.1f, 0.13f, 0.016f),
				new Vector3(0.11f, 0.1f, 0.016f),
				new Vector3(0.12f, 0.09f, 0.016f),
				new Vector3(0.075f, 0.075f, 0.055f),
				new Vector3(0.075f, 0.075f, 0.055f),
				new Vector3(0.1f, 0.13f, 0.016f),
				new Vector3(0.1f, 0.13f, 0.016f)
			};
			_fleshShieldPlates = new Transform[array.Length];
			_fleshShieldPlateScales = new Vector3[array.Length];
			for (int j = 0; j < array.Length; j++)
			{
				Vector3 vector = array3[j] * num2;
				_fleshShieldPlateScales[j] = vector;
				_fleshShieldPlates[j] = CreateMutationPiece(gameObject.transform, "FleshPlate" + j, transform, PrimitiveType.Sphere, array[j] * num2, Quaternion.Euler(array2[j]), vector, material);
			}
			_fleshShieldVisual = gameObject;
		}

		private void DestroyFleshShieldVisual()
		{
			if (_fleshShieldVisual != null)
			{
				UnityEngine.Object.Destroy(_fleshShieldVisual);
			}
			_fleshShieldVisual = null;
			_fleshShieldPlates = null;
			_fleshShieldPlateScales = null;
		}

		private static Material FleshShieldPlateMaterial()
		{
			if (_fleshShieldPlateMat != null)
			{
				return _fleshShieldPlateMat;
			}
			Shader shader = Shader.Find("Standard");
			if (shader == null)
			{
				shader = Shader.Find("Unlit/Color");
			}
			if (shader == null)
			{
				return null;
			}
			Material material = new Material(shader);
			Color value = new Color(0.24f, 0.055f, 0.045f);
			if (material.HasProperty(MainColorId))
			{
				material.SetColor(MainColorId, value);
			}
			if (material.HasProperty(BaseColorId))
			{
				material.SetColor(BaseColorId, value);
			}
			if (material.HasProperty("_Metallic"))
			{
				material.SetFloat("_Metallic", 0f);
			}
			if (material.HasProperty("_Glossiness"))
			{
				material.SetFloat("_Glossiness", 0.22f);
			}
			if (material.HasProperty("_Smoothness"))
			{
				material.SetFloat("_Smoothness", 0.22f);
			}
			_fleshShieldPlateMat = material;
			return material;
		}

		private bool IsValidGhostHandTarget(Vector3 feet)
		{
			if (Vector3.Distance(base.transform.position, feet) > 9f)
			{
				return false;
			}
			if (Mathf.Abs(feet.y - base.transform.position.y) > 2.2f)
			{
				return false;
			}
			if (BioZZone.IsConcealed(feet))
			{
				return false;
			}
			return !BotPerception.WorldCapsuleBlocked(GhostHandChest, feet + Vector3.up * 1f, 0.22f);
		}

		private bool FindGhostHandTarget(out FpsPlayerController player, out MercAIController merc, out Vector3 end)
		{
			player = null;
			merc = null;
			end = Vector3.zero;
			float num = 9f;
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && !instance.IsZombieForm && !instance.IsRespawning && IsValidGhostHandTarget(instance.transform.position))
			{
				float num2 = HorizontalDistanceTo(instance.transform.position);
				if (num2 <= num)
				{
					num = num2;
					player = instance;
					end = instance.transform.position;
				}
			}
			if (_match != null)
			{
				foreach (MercAIController merc2 in _match.Mercs)
				{
					if (!(merc2 == null) && !merc2.IsDead && IsValidGhostHandTarget(merc2.transform.position))
					{
						float num3 = HorizontalDistanceTo(merc2.transform.position);
						if (!(num3 >= num))
						{
							num = num3;
							player = null;
							merc = merc2;
							end = merc2.transform.position;
						}
					}
				}
			}
			if (!(player != null))
			{
				return merc != null;
			}
			return true;
		}

		private bool CanCastGhostHand()
		{
			FpsPlayerController player;
			MercAIController merc;
			Vector3 end;
			if (!_ghostHandActive && _state != State.Die && !IsHopping)
			{
				return FindGhostHandTarget(out player, out merc, out end);
			}
			return false;
		}

		private bool TryStartGhostHandChannel()
		{
			if (_ghostHandActive || _state == State.Die)
			{
				return false;
			}
			if (!FindGhostHandTarget(out var player, out var merc, out var end))
			{
				Vector3 vector = GhostHandChest + base.transform.forward * 9f;
				vector.y = base.transform.position.y + 1f;
				_ghostHandMissEnd = vector;
				_ghostHandMissUntil = Time.time + 0.22f;
				ShowGhostHandLine(vector, isFeet: false);
				return false;
			}
			_ghostHandActive = true;
			_ghostHandEndAt = Time.time + 5f;
			if (player != null)
			{
				_ghostHandPlayer = player;
				_ghostHandMerc = null;
				player.BeginGhostHandPull(base.transform.position);
				end = player.transform.position;
			}
			else
			{
				_ghostHandPlayer = null;
				_ghostHandMerc = merc;
				merc.BeginGhostHandPull(base.transform.position);
				end = merc.transform.position;
			}
			_ghostHandMissUntil = 0f;
			ShowGhostHandLine(end, isFeet: true);
			ShowSkillLabel("鬼手", GhostHandFxColor);
			ZombieFx.SkillBurst(base.transform.position, GhostHandFxColor, 16);
			Debug.Log("[BioZ] \ud83d\udd90 " + DisplayName + " 发动【鬼手】→ " + ((player != null) ? "玩家" : merc.BotId));
			return true;
		}

		public void TickGhostHand()
		{
			if (!_ghostHandActive)
			{
				if (_ghostHandMissUntil > 0f && Time.time >= _ghostHandMissUntil)
				{
					_ghostHandMissUntil = 0f;
					HideGhostHandVisual();
				}
				return;
			}
			if (_state == State.Die || Time.time >= _ghostHandEndAt)
			{
				EndGhostHandChannel();
				return;
			}
			Vector3 position;
			if (_ghostHandPlayer != null)
			{
				FpsPlayerController ghostHandPlayer = _ghostHandPlayer;
				if (ghostHandPlayer == null || ghostHandPlayer.IsDead || ghostHandPlayer.IsZombieForm || ghostHandPlayer.IsRespawning || !ghostHandPlayer.IsGhostHandPulled)
				{
					EndGhostHandChannel();
					return;
				}
				ghostHandPlayer.UpdateGhostHandPullSource(base.transform.position);
				position = ghostHandPlayer.transform.position;
			}
			else
			{
				if (!(_ghostHandMerc != null))
				{
					EndGhostHandChannel();
					return;
				}
				MercAIController ghostHandMerc = _ghostHandMerc;
				if (ghostHandMerc == null || ghostHandMerc.IsDead || !ghostHandMerc.IsGhostHandPulled)
				{
					EndGhostHandChannel();
					return;
				}
				ghostHandMerc.UpdateGhostHandPullSource(base.transform.position);
				position = ghostHandMerc.transform.position;
			}
			if (HorizontalDistanceTo(position) <= 1.8f)
			{
				EndGhostHandChannel();
			}
			else
			{
				ShowGhostHandLine(position, isFeet: true);
			}
		}

		private void EndGhostHandChannel()
		{
			bool ghostHandActive = _ghostHandActive;
			_ghostHandActive = false;
			if (_ghostHandPlayer != null)
			{
				_ghostHandPlayer.EndGhostHandPull();
			}
			if (_ghostHandMerc != null)
			{
				_ghostHandMerc.EndGhostHandPull();
			}
			_ghostHandPlayer = null;
			_ghostHandMerc = null;
			_ghostHandMissUntil = 0f;
			HideGhostHandVisual();
			if (ghostHandActive)
			{
				ZombieFx.SkillBurst(base.transform.position, GhostHandFxColor, 8, 0.7f);
			}
		}

		private void EnsureGhostHandVisual()
		{
			if (!(_ghostHandLine != null))
			{
				GameObject gameObject = new GameObject("GhostHandRope");
				gameObject.transform.SetParent(base.transform, worldPositionStays: false);
				_ghostHandLine = gameObject.AddComponent<LineRenderer>();
				_ghostHandLine.useWorldSpace = true;
				_ghostHandLine.positionCount = 4;
				_ghostHandLine.widthMultiplier = 0.12f;
				_ghostHandLine.numCapVertices = 3;
				_ghostHandLine.alignment = LineAlignment.View;
				_ghostHandLine.textureMode = LineTextureMode.Stretch;
				_ghostHandLine.shadowCastingMode = ShadowCastingMode.Off;
				_ghostHandLine.receiveShadows = false;
				_ghostHandLine.sharedMaterial = GhostHandMaterial();
				_ghostHandLine.startColor = GhostHandFxColor;
				_ghostHandLine.endColor = GhostHandFxColor;
				GameObject gameObject2 = GameObject.CreatePrimitive(PrimitiveType.Sphere);
				gameObject2.name = "GhostHandTip";
				Collider component = gameObject2.GetComponent<Collider>();
				if (component != null)
				{
					UnityEngine.Object.Destroy(component);
				}
				gameObject2.transform.SetParent(base.transform, worldPositionStays: false);
				gameObject2.transform.localScale = Vector3.one * 0.34f;
				Renderer component2 = gameObject2.GetComponent<Renderer>();
				if (component2 != null)
				{
					component2.sharedMaterial = GhostHandMaterial();
					component2.shadowCastingMode = ShadowCastingMode.Off;
					component2.receiveShadows = false;
				}
				_ghostHandTip = gameObject2.transform;
			}
		}

		private static Material GhostHandMaterial()
		{
			if (_ghostHandMat != null)
			{
				return _ghostHandMat;
			}
			Shader shader = null;
			if (GraphicsSettings.currentRenderPipeline != null)
			{
				shader = Shader.Find("Universal Render Pipeline/Unlit");
			}
			if (shader == null)
			{
				shader = Shader.Find("Legacy Shaders/Particles/Additive");
			}
			if (shader == null)
			{
				shader = Shader.Find("Sprites/Default");
			}
			if (shader == null)
			{
				shader = Shader.Find("Unlit/Color");
			}
			_ghostHandMat = ((shader != null) ? new Material(shader) : null);
			if (_ghostHandMat != null)
			{
				if (_ghostHandMat.HasProperty("_TintColor"))
				{
					_ghostHandMat.SetColor("_TintColor", Color.white);
				}
				if (_ghostHandMat.HasProperty("_Color"))
				{
					_ghostHandMat.SetColor("_Color", Color.white);
				}
			}
			return _ghostHandMat;
		}

		private void ShowGhostHandLine(Vector3 feetOrEnd, bool isFeet)
		{
			EnsureGhostHandVisual();
			if (!(_ghostHandLine == null))
			{
				_ghostHandLine.enabled = true;
				Vector3 ghostHandChest = GhostHandChest;
				Vector3 vector = (isFeet ? (feetOrEnd + Vector3.up * 1f) : feetOrEnd);
				Vector3 vector2 = vector - ghostHandChest;
				vector2.y = 0f;
				Vector3 vector3 = ((vector2.sqrMagnitude > 0.001f) ? Vector3.Cross(Vector3.up, vector2.normalized) : Vector3.right);
				float num = Mathf.Sin(Time.time * 12f) * 0.08f;
				Vector3 position = Vector3.Lerp(ghostHandChest, vector, 0.35f) + Vector3.down * 0.18f + vector3 * num;
				Vector3 position2 = Vector3.Lerp(ghostHandChest, vector, 0.7f) + Vector3.down * 0.12f - vector3 * num;
				_ghostHandLine.SetPosition(0, ghostHandChest);
				_ghostHandLine.SetPosition(1, position);
				_ghostHandLine.SetPosition(2, position2);
				_ghostHandLine.SetPosition(3, vector);
				if (_ghostHandTip != null)
				{
					_ghostHandTip.gameObject.SetActive(value: true);
					_ghostHandTip.position = vector;
				}
			}
		}

		private void HideGhostHandVisual()
		{
			if (_ghostHandLine != null)
			{
				_ghostHandLine.enabled = false;
			}
			if (_ghostHandTip != null)
			{
				_ghostHandTip.gameObject.SetActive(value: false);
			}
		}

		public void TickProxySkills(float dt)
		{
			if (_state != State.Die)
			{
				UpdateClassInnate(dt);
				TickGhostHand();
				if (!_ghostHandActive && _prog != null && _prog.IsActiveReady(MutationEffect.GhostHandPull) && Time.time >= _ghostHandAutoCheckAt && CanCastGhostHand())
				{
					_ghostHandAutoCheckAt = Time.time + 0.3f;
					_prog.ActivateByEffect(MutationEffect.GhostHandPull);
				}
			}
		}

		private bool TryCurseHeal()
		{
			if (_match == null)
			{
				return false;
			}
			bool flag = false;
			foreach (ZombieEnemy zombie in _match.Zombies)
			{
				if (NeedsCurseHeal(zombie) && !(Vector3.Distance(base.transform.position, AllyWorldPos(zombie)) > 6f))
				{
					zombie.HealFromAlly(zombie.MaxHpValue * 0.03f);
					flag = true;
				}
			}
			if (flag)
			{
				FpsPlayerController instance = FpsPlayerController.Instance;
				ZombieFx.Blood(((IsPlayerProxy && instance != null) ? instance.transform.position : base.transform.position) + Vector3.up, Vector3.up, 10, 0.9f);
			}
			return flag;
		}

		private static bool NeedsCurseHeal(ZombieEnemy ally)
		{
			if (ally == null || ally._state == State.Die || ally._isHound)
			{
				return false;
			}
			float maxHpValue = ally.MaxHpValue;
			if (maxHpValue <= 0f)
			{
				return false;
			}
			float num = ((ally.IsPlayerProxy && FpsPlayerController.Instance != null) ? FpsPlayerController.Instance.Hp : ally._hp);
			return maxHpValue - num >= maxHpValue * 0.03f * 0.67f;
		}

		private static Vector3 AllyWorldPos(ZombieEnemy ally)
		{
			if (ally.IsPlayerProxy && FpsPlayerController.Instance != null)
			{
				return FpsPlayerController.Instance.transform.position;
			}
			return ally.transform.position;
		}

		private bool HasCurseHealTarget()
		{
			if (_match == null)
			{
				return false;
			}
			foreach (ZombieEnemy zombie in _match.Zombies)
			{
				if (NeedsCurseHeal(zombie) && Vector3.Distance(base.transform.position, AllyWorldPos(zombie)) <= 6f)
				{
					return true;
				}
			}
			return false;
		}

		public void HealFromAlly(float v)
		{
			if (_state != State.Die)
			{
				if (IsPlayerProxy)
				{
					FpsPlayerController.Instance?.HealZombie(v);
				}
				else
				{
					_hp = Mathf.Min(_maxHp, _hp + v);
				}
			}
		}

		public void ApplyHeroBerserk()
		{
			_heroBerserkUntil = Time.time + 9999f;
		}

		public void AddKnockback(Vector3 dir, float force)
		{
			if (!IsSpawnInvulnerable)
			{
				if (_prog != null)
				{
					force *= 1f - _prog.GetKnockbackResist();
				}
				dir.y = 0f;
				if (!(force <= 0.01f) && !(dir.sqrMagnitude < 0.01f))
				{
					CancelClawWindup();
					_knockDir = dir.normalized;
					_knockSpeed = force;
					_knockUntil = Time.time + 0.25f;
				}
			}
		}

		internal void InterruptStaticRegen()
		{
			_lastDamagedTime = Time.time;
			_idleTimer = 0f;
		}

		internal void UpdateStaticRegen(FpsPlayerController player = null)
		{
			Vector3 vector = ((player != null) ? player.transform.position : base.transform.position);
			bool flag = _regenPosInit && (vector - _regenLastPos).sqrMagnitude > 1E-08f;
			_regenLastPos = vector;
			_regenPosInit = true;
			bool flag2 = _agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.velocity.magnitude > 0.1f;
			_isMovingNow = flag2 || flag || IsHopping;
			if (_isMovingNow)
			{
				_idleTimer = 0f;
				return;
			}
			_idleTimer += Time.deltaTime;
			if (!(_idleTimer < 5f) && !(Time.time - _lastDamagedTime < 5f))
			{
				float num = 0.1f * Time.deltaTime;
				if (player != null)
				{
					player.HealZombieFromInfection(num);
				}
				else if (_hp < _maxHp && _state != State.Die)
				{
					_hp = Mathf.Min(_maxHp, _hp + _maxHp * num);
				}
			}
		}

		private void TickTacticalSkills()
		{
			_rageSkill?.Tick(Time.deltaTime);
			_stompSkill?.Tick(Time.deltaTime);
			_skillGCheckTimer -= Time.deltaTime;
			if (_skillGCheckTimer > 0f || IsPlayerProxy || _isHound || IsHopping || OnChaseLadder || Time.time < _staggerUntil || (_match != null && (_match.InWarmup || _match.IsEnded)))
			{
				return;
			}
			_skillGCheckTimer = UnityEngine.Random.Range(0.35f, 0.55f);
			Vector3 best = default(Vector3);
			float bestDist = float.PositiveInfinity;
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && !instance.IsZombieForm && !instance.IsRespawning)
			{
				ConsiderHuman(instance.transform.position, ref best, ref bestDist);
			}
			if (_match != null)
			{
				foreach (MercAIController merc in _match.Mercs)
				{
					if (merc != null && !merc.IsDead)
					{
						ConsiderHuman(merc.transform.position, ref best, ref bestDist);
					}
				}
			}
			bool flag = !float.IsPositiveInfinity(bestDist);
			float num = (flag ? Mathf.Abs(best.y - base.transform.position.y) : float.PositiveInfinity);
			bool flag2 = Time.time - _lastDamagedTime < 1.5f;
			if (SkillGReady)
			{
				if (_form == ZombieForm.Terminator)
				{
					if (flag2 || (bestDist <= 9f && num <= 2f))
					{
						ActivateSkillG();
						return;
					}
				}
				else if (_classId == ZombieClassId.Witch)
				{
					if (HasCurseHealTarget())
					{
						ActivateSkillG();
						return;
					}
				}
				else if (_classId == ZombieClassId.Butcher && (flag2 || (flag && num <= 2f && bestDist <= 9f)))
				{
					ActivateSkillG();
					return;
				}
			}
			if (!flag || (_stompSkill != null && _stompSkill.IsReady && bestDist <= 4.5f && num <= 1.2f && _stompSkill.TryActivate()) || (_prog != null && _prog.IsActiveReady(MutationEffect.SlimeZone) && bestDist <= 10f && bestDist >= 5.5f && SkullHasTacticalOpening(best) && TryUseSkull(best)))
			{
				return;
			}
			if (_prog != null && _prog.IsActiveReady(MutationEffect.GhostHandPull) && Time.time >= _ghostHandAutoCheckAt && CanCastGhostHand())
			{
				_ghostHandAutoCheckAt = Time.time + 0.3f;
				if (_prog.ActivateByEffect(MutationEffect.GhostHandPull))
				{
					return;
				}
			}
			if (num > 1.2f || (_rageSkill != null && _rageSkill.IsReady && Time.time >= _speedBoostUntil && bestDist >= 1.6f && bestDist <= 9f && _rageSkill.TryActivate()) || !SkillGReady || !(Time.time >= _rageUntil))
			{
				return;
			}
			if (_classId == ZombieClassId.ShadowBarbie)
			{
				if (bestDist >= 3f && bestDist <= 16f)
				{
					ActivateSkillG();
				}
			}
			else if (_classId == ZombieClassId.Normal && bestDist >= 4f && bestDist <= 17f)
			{
				ActivateSkillG();
			}
		}

		private bool SkullHasTacticalOpening(Vector3 target)
		{
			if (Vector3.Distance(base.transform.position, target) < 6f)
			{
				return false;
			}
			if (_match != null)
			{
				foreach (ZombieEnemy zombie in _match.Zombies)
				{
					if (zombie != null && zombie != this && !zombie.IsDead && Vector3.Distance(zombie.transform.position, target) <= 6f)
					{
						return false;
					}
				}
			}
			if (target.y - base.transform.position.y > 1.2f)
			{
				return true;
			}
			if (_match == null)
			{
				return false;
			}
			int num = 0;
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && !instance.IsZombieForm && !instance.IsRespawning && InBlast(instance.transform.position))
			{
				num++;
			}
			foreach (MercAIController merc in _match.Mercs)
			{
				if (merc != null && !merc.IsDead && InBlast(merc.transform.position) && ++num >= 2)
				{
					return true;
				}
			}
			return false;
			bool InBlast(Vector3 pos)
			{
				if (Vector3.Distance(pos, target) <= 6f && !BioZZone.IsConcealed(pos))
				{
					return BotPerception.CanSee(base.transform, pos + Vector3.up);
				}
				return false;
			}
		}

		public void ActivateSkillG()
		{
			if (!CanUseSkillG || _state == State.Die || Time.time < _skillGReadyAt)
			{
				return;
			}
			if (_form == ZombieForm.Terminator)
			{
				_shieldUntil = Time.time + 5f;
				_skillGReadyAt = Time.time + SkillGCooldownTotal;
				Debug.Log("[BioMatch] \ud83d\udee1\ufe0f 终结者发动【钢铁壁垒】—— 5s 内受到伤害减半");
				ZombieFx.SkillBurst(base.transform.position, TerminatorFxColor, 26, 1.1f);
				ShowSkillLabel(SkillGName, TerminatorFxColor);
				return;
			}
			switch (_classId)
			{
			case ZombieClassId.ShadowBarbie:
				_stealthPulseUntil = Time.time + 5f;
				_skillGReadyAt = Time.time + SkillGCooldownTotal;
				Debug.Log($"[BioMatch] \ud83c\udf11 {DisplayName}发动【暗影潜行】—— {5f:0}s 内隐身");
				ZombieFx.SkillBurst(base.transform.position, ShadowBarbieFxColor, 22);
				ShowSkillLabel(SkillGName, ShadowBarbieFxColor);
				break;
			case ZombieClassId.Butcher:
				if (TryActivateFleshShield())
				{
					_skillGReadyAt = Time.time + SkillGCooldownTotal;
				}
				break;
			case ZombieClassId.Witch:
				if (!TryCurseHeal())
				{
					Debug.Log($"[BioMatch] {DisplayName}【咒疗】{6f:0}m 内没有需要治疗的友军（不消耗冷却）");
					break;
				}
				_skillGReadyAt = Time.time + SkillGCooldownTotal;
				Debug.Log($"[BioMatch] ✚ {DisplayName}发动【咒疗】—— {6f:0}m 内友军回复 {3f:0}% 最大生命");
				ZombieFx.SkillBurst(base.transform.position, WitchFxColor, 18, 0.9f);
				ShowSkillLabel(SkillGName, WitchFxColor);
				break;
			default:
				_speedBoostUntil = Time.time + 5f;
				_skillGReadyAt = Time.time + SkillGCooldownTotal;
				Debug.Log("[BioMatch] \ud83d\udca8 " + DisplayName + "发动【狂暴疾行】—— 5s 内移速 ×1.5");
				ZombieFx.SkillBurst(base.transform.position, TierFxColor(_form), 26, 1.1f);
				ShowSkillLabel(SkillGName, TierFxColor(_form));
				break;
			}
		}

		private static Color TierFxColor(ZombieForm form)
		{
			return form switch
			{
				ZombieForm.Mother => MotherFxColor, 
				ZombieForm.Evolved => EvolvedFxColor, 
				ZombieForm.Terminator => TerminatorFxColor, 
				_ => Color.white, 
			};
		}

		private void ShowSkillLabel(string text, Color color)
		{
			if (string.IsNullOrEmpty(text) || IsPlayerProxy)
			{
				return;
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (!(instance == null))
			{
				Vector3 vector = base.transform.position + Vector3.up * (2.05f * Mathf.Max(1f, _bodyScale));
				if (!((instance.transform.position - vector).sqrMagnitude > 400f))
				{
					FpsDamagePopup.SpawnLabel(vector, text, color);
				}
			}
		}

		private void UpdateSkillVisuals()
		{
			if (IsHopping || Time.time < _hopVisualSuppressUntil)
			{
				return;
			}
			bool num = Time.time < _speedBoostUntil;
			bool flag = Time.time < _rageUntil;
			if (!num && !flag)
			{
				return;
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (!(instance == null) && !((instance.transform.position - base.transform.position).sqrMagnitude > 900f))
			{
				_skillFxTimer -= Time.deltaTime;
				if (!(_skillFxTimer > 0f))
				{
					_skillFxTimer = 0.2f;
					ZombieFx.SkillBurst(base.transform.position, flag ? RageFxColor : TierFxColor(_form), 3, 0.7f);
				}
			}
		}

		public float ApplyShieldReduce(float dmg)
		{
			if (!(Time.time < _shieldUntil))
			{
				return dmg;
			}
			return dmg * 0.5f;
		}

		public static void GetWeaponStaggerParams(WeaponKind kind, out float kb, out float slowFactor, out float slowDuration)
		{
			float num;
			switch (kind)
			{
			case WeaponKind.Shotgun:
				kb = 5f;
				slowFactor = 0.5f;
				slowDuration = 0.6f;
				num = 0.4f;
				break;
			case WeaponKind.Sniper:
				kb = 2f;
				slowFactor = 0.6f;
				slowDuration = 0.7f;
				num = 0f;
				break;
			case WeaponKind.Pistol:
				kb = 2f;
				slowFactor = 0.7f;
				slowDuration = 0.45f;
				num = 0f;
				break;
			case WeaponKind.Rifle:
				kb = 0.9f;
				slowFactor = 0.8f;
				slowDuration = 0.35f;
				num = 0f;
				break;
			case WeaponKind.Smg:
				kb = 0.5f;
				slowFactor = 0.85f;
				slowDuration = 0.3f;
				num = 0f;
				break;
			case WeaponKind.Lmg:
				kb = 0.7f;
				slowFactor = 0.75f;
				slowDuration = 0.4f;
				num = 0f;
				break;
			case WeaponKind.Melee:
				kb = 0f;
				slowFactor = 0.7f;
				slowDuration = 0.3f;
				num = 0f;
				break;
			default:
				kb = 0f;
				slowFactor = 1f;
				slowDuration = 0f;
				num = 0f;
				break;
			}
			kb *= 0.45f;
			if (kind == WeaponKind.Shotgun && num > 0f)
			{
				slowFactor = Mathf.Min(slowFactor, 0.55f);
				slowDuration = Mathf.Max(slowDuration, num + 0.2f);
			}
		}

		public void ApplyKnockback(KnockbackType type, Vector3 direction, float force, float hitStop)
		{
			if (IsSpawnInvulnerable || _state == State.Die || type == KnockbackType.None)
			{
				return;
			}
			if (IsPlayerProxy)
			{
				FpsPlayerController instance = FpsPlayerController.Instance;
				if (instance != null && !instance.IsDead && !instance.IsRespawning)
				{
					instance.ApplyWeaponKnockback(type, direction, force, hitStop);
				}
				return;
			}
			if (hitStop > 0f)
			{
				ApplyHitStop(hitStop);
			}
			if (type == KnockbackType.Push || type == KnockbackType.Launch)
			{
				direction.y = 0f;
				if (direction.sqrMagnitude < 0.001f)
				{
					direction = base.transform.forward;
				}
				if (force > 0.001f)
				{
					AddKnockback(direction.normalized, force);
				}
			}
		}

		private void ApplyHitStop(float duration)
		{
			if (duration <= 0f)
			{
				return;
			}
			float time = Time.time;
			duration = Mathf.Min(duration, 0.26f);
			if (time < _hitStopNextAt)
			{
				if (!(_hitStopUntil - time <= 0f))
				{
					float b = Mathf.Min(time + 0.3f, _hitStopUntil + Mathf.Min(0.08f, duration * 0.4f));
					_hitStopUntil = Mathf.Max(_hitStopUntil, b);
					_staggerUntil = Mathf.Max(_staggerUntil, b);
					_hitAnimUntil = Mathf.Max(_hitAnimUntil, b);
				}
			}
			else
			{
				_hitStopNextAt = time + 0.2f;
				_hitStopUntil = Mathf.Max(_hitStopUntil, time + duration);
				CancelClawWindup();
				_staggerUntil = Mathf.Max(_staggerUntil, time + duration);
				_hitAnimUntil = Mathf.Max(_hitAnimUntil, time + duration);
			}
		}

		private float RegisterWeaponHit(object attacker, WeaponData data, WeaponKind kind, float knockbackScale)
		{
			float time = Time.time;
			if (_hitStackAt > 0f)
			{
				float num = Mathf.Max(0f, time - _hitStackAt);
				_hitStack = Mathf.Max(0f, _hitStack - num * 1.2f);
			}
			_hitStackAt = time;
			for (int num2 = _recentHitters.Count - 1; num2 >= 0; num2--)
			{
				if (time - _recentHitters[num2].Value > 1.6f)
				{
					_recentHitters.RemoveAt(num2);
				}
			}
			if (attacker != null)
			{
				bool flag = false;
				for (int i = 0; i < _recentHitters.Count; i++)
				{
					if (object.Equals(_recentHitters[i].Key, attacker))
					{
						_recentHitters[i] = new KeyValuePair<object, float>(attacker, time);
						flag = true;
						break;
					}
				}
				if (!flag)
				{
					_recentHitters.Add(new KeyValuePair<object, float>(attacker, time));
				}
			}
			float num3;
			if (data != null)
			{
				num3 = ((data.knockbackType != 0) ? Mathf.Max(0f, data.knockbackForce) : 0f);
			}
			else
			{
				GetWeaponStaggerParams(kind, out var kb, out var _, out var _);
				num3 = Mathf.Max(0f, kb);
			}
			float hitStack = _hitStack;
			float num4 = Mathf.Clamp(0.4f + num3 * 0.2f, 0.4f, 1.6f) * Mathf.Max(0.25f, knockbackScale);
			_hitStack = Mathf.Min(2.4f, _hitStack + num4);
			int num5 = Mathf.Max(1, _recentHitters.Count);
			float num6 = 1f + Mathf.Clamp01(hitStack / 2.4f) * 0.8f;
			float num7 = 1f + (float)Mathf.Min(num5 - 1, 4) * 0.12f;
			return Mathf.Clamp(num6 * num7, 1f, 2.2f);
		}

		private void ApplyWeaponStagger(WeaponKind kind, Vector3 hitPoint, bool isDot = false)
		{
			ApplyWeaponStagger(null, kind, hitPoint, isDot);
		}

		private void ApplyWeaponStagger(WeaponData data, WeaponKind kind, Vector3 hitPoint, bool isDot = false, float knockbackScale = 1f, object attacker = null)
		{
			float num = (isDot ? 1f : RegisterWeaponHit(attacker, data, kind, knockbackScale));
			if (!isDot && IsHopping)
			{
				BreakJumpByGun(data, kind, hitPoint, num);
				return;
			}
			if (IsPlayerProxy)
			{
				FpsPlayerController instance = FpsPlayerController.Instance;
				if (instance != null && !instance.IsDead && !instance.IsRespawning)
				{
					instance.ApplyBulletStagger(data, kind, hitPoint, knockbackScale, num);
				}
				return;
			}
			if (data != null)
			{
				ApplyWeaponSlow(data.hitSlowFactor, data.hitSlowDuration);
				if (isDot || data.knockbackType == KnockbackType.None)
				{
					return;
				}
				if (data.hitStopDuration > 0f)
				{
					ApplyHitStop(data.hitStopDuration * num);
				}
				if (data.knockbackType != KnockbackType.Push && data.knockbackType != KnockbackType.Launch)
				{
					return;
				}
				float num2 = data.knockbackForce * Mathf.Max(0f, knockbackScale) * num;
				if (num2 > 0.001f)
				{
					Vector3 dir = base.transform.position - hitPoint;
					dir.y = 0f;
					if (dir.sqrMagnitude > 0.001f)
					{
						dir.Normalize();
						AddKnockback(dir, num2);
					}
				}
				return;
			}
			GetWeaponStaggerParams(kind, out var kb, out var slowFactor, out var slowDuration);
			ApplyWeaponSlow(slowFactor, slowDuration);
			if (kind != WeaponKind.Melee && kb > 0f)
			{
				Vector3 vector = base.transform.position - hitPoint;
				vector.y = 0f;
				if (vector.sqrMagnitude > 0.001f)
				{
					AddKnockback(vector.normalized, kb * Mathf.Max(0f, knockbackScale) * num);
				}
			}
		}

		private void BreakJumpByGun(WeaponData data, WeaponKind kind, Vector3 hitPoint, float hitMul = 1f)
		{
			Vector3 position = base.transform.position;
			Vector3 vector = position - hitPoint;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.001f)
			{
				vector = -base.transform.forward;
			}
			vector.y = 0f;
			vector.Normalize();
			_hopTime = 0f;
			_pendingLeap = false;
			_pendingLeapFrom = Vector3.zero;
			_pendingLeapLanding = Vector3.zero;
			if (_agent != null && _agent.enabled)
			{
				if (_hopAgentSuspended)
				{
					_agent.updatePosition = _hopAgentUpdatePos;
				}
				_hopAgentSuspended = false;
				if (_agent.isOnNavMesh)
				{
					_agent.isStopped = false;
				}
			}
			Vector3 ground = position;
			if (!FindGroundNear(position, 2.4f, 6f, out ground))
			{
				ground = _hopFrom;
			}
			base.transform.position = ground;
			_verticalHopTimer = Mathf.Max(_verticalHopTimer, Time.time + 0.8f);
			_stackTryTimer = Mathf.Max(_stackTryTimer, Time.time + 0.8f);
			float num = Mathf.Max(0.2f, hitMul);
			float force;
			float b;
			if (data != null)
			{
				if (data.hitSlowDuration > 0f)
				{
					ApplyWeaponSlow(data.hitSlowFactor, data.hitSlowDuration);
				}
				if (data.knockbackType == KnockbackType.None || data.knockbackForce <= 0f)
				{
					return;
				}
				b = data.knockbackForce * 0.25f * Mathf.Max(1f, data.airBorneMultiplier) * num;
				b = Mathf.Min(4.5f, b);
				force = b;
				if (data.hitStopDuration > 0f)
				{
					ApplyHitStop(data.hitStopDuration * num);
				}
			}
			else
			{
				b = Mathf.Min(4.5f, kind switch
				{
					WeaponKind.Sniper => 2.4f, 
					WeaponKind.Shotgun => 3.2f, 
					_ => 1.2f, 
				} * 0.5f * num);
				force = b;
			}
			b = Mathf.Max(0.8f, b);
			Vector3 p = ground + vector * b;
			if (_body != null && FindGroundNear(p, 1.2f, 4f, out var ground2) && Vector3.Distance(ground, ground2) >= 0.6f && HopArcClear(ground, ground2, 0.6f))
			{
				StartHop(ground, ground2, 0f);
			}
			else
			{
				AddKnockback(vector, force);
			}
		}

		private void ApplyWeaponSlow(float factor, float duration)
		{
			if (!(duration <= 0f) && !(factor >= 1f))
			{
				if (Time.time >= _weaponSlowUntil)
				{
					_weaponSlowFactor = 1f;
				}
				_weaponSlowFactor = Mathf.Min(_weaponSlowFactor, factor);
				_weaponSlowUntil = Mathf.Max(_weaponSlowUntil, Time.time + duration);
			}
		}

		private void ApplyStagger(float duration)
		{
			if (!(duration <= 0f))
			{
				CancelClawWindup();
				_staggerUntil = Mathf.Max(_staggerUntil, Time.time + duration);
				_hitAnimUntil = Mathf.Max(_hitAnimUntil, Time.time + duration);
				if (_agent != null)
				{
					_agent.avoidancePriority = 99;
				}
			}
		}

		public void ApplySkillStagger(float duration = 0.4f)
		{
			float value = ((_prog != null) ? _prog.GetKnockbackResist() : 0f);
			float factor = Mathf.Lerp(0.35f, 0.6f, Mathf.Clamp01(value));
			ApplyWeaponSlow(factor, duration + 0.15f);
		}

		private void UpdateKnockback()
		{
			if (Time.time >= _knockUntil)
			{
				return;
			}
			Vector3 vector = _knockDir * (_knockSpeed * Time.deltaTime);
			Vector3 vector2 = base.transform.position + vector;
			float radius = (_isMother ? 0.48f : 0.34f);
			if (!BotPerception.WorldCapsuleBlocked(base.transform.position + Vector3.up, vector2 + Vector3.up, radius))
			{
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.Warp(vector2);
				}
				else
				{
					base.transform.position = vector2;
				}
			}
			else
			{
				_knockUntil = 0f;
			}
		}

		private void OnZombieActiveFired(MutationSkillDef def)
		{
			if (def.effect == MutationEffect.SlimeZone)
			{
				UseSkull();
			}
			else if (def.effect == MutationEffect.GhostHandPull)
			{
				TryStartGhostHandChannel();
			}
		}

		public void TickPassiveSkills(float dt)
		{
			if (_prog == null || _isHound || !_prog.HasPassive(MutationEffect.HoundCall))
			{
				return;
			}
			if (!_houndSkillInit)
			{
				_houndSkillInit = true;
				_houndSpawnTimer = 0f;
			}
			for (int num = _hounds.Count - 1; num >= 0; num--)
			{
				if (_hounds[num] == null || _hounds[num].IsDead)
				{
					_hounds.RemoveAt(num);
				}
			}
			if (_hounds.Count >= 1)
			{
				_houndSpawnTimer = 30f;
				return;
			}
			_houndSpawnTimer -= dt;
			if (!(_houndSpawnTimer > 0f))
			{
				SummonHounds(1);
				_houndSpawnTimer = 30f;
			}
		}

		public bool TryUseSkull(Vector3 aimPoint)
		{
			LastSkullFail = "";
			if (_prog == null)
			{
				LastSkullFail = "僵尸成长组件为空";
				Debug.Log("[BioZ] 兽颅失败：" + LastSkullFail);
				return false;
			}
			if (_state == State.Die)
			{
				LastSkullFail = "僵尸已死亡";
				Debug.Log("[BioZ] 兽颅失败：" + LastSkullFail);
				return false;
			}
			if (!_prog.HasSkill(MutationEffect.SlimeZone))
			{
				LastSkullFail = "未学会粘液兽颅";
				Debug.Log("[BioZ] 兽颅失败：" + LastSkullFail);
				return false;
			}
			_pendingSkullAim = aimPoint;
			_hasPendingSkullAim = true;
			bool num = _prog.ActivateByEffect(MutationEffect.SlimeZone);
			if (!num)
			{
				_hasPendingSkullAim = false;
				LastSkullFail = "兽颅冷却中或激活失败";
				Debug.Log("[BioZ] 兽颅失败：" + LastSkullFail);
				return num;
			}
			Debug.Log("[BioZ] \ud83d\udc80 兽颅已使用");
			return num;
		}

		private void UseSkull()
		{
			Vector3 center;
			if (_hasPendingSkullAim)
			{
				center = _pendingSkullAim;
				_hasPendingSkullAim = false;
			}
			else
			{
				center = base.transform.position + base.transform.forward * 3f + Vector3.up * 0.5f;
				FpsPlayerController instance = FpsPlayerController.Instance;
				if (instance != null && !instance.IsDead && !instance.IsZombieForm)
				{
					center = instance.transform.position;
				}
				else if (_match != null)
				{
					MercAIController nearestAliveMerc = _match.GetNearestAliveMerc(base.transform.position);
					if (nearestAliveMerc != null)
					{
						center = nearestAliveMerc.transform.position;
					}
				}
			}
			ExplodeSkull(center);
		}

		private void ApplySkullLaunch(Vector3 direction, float force)
		{
			if (IsSpawnInvulnerable)
			{
				return;
			}
			if (_isHound)
			{
				AddKnockback(direction, force);
				return;
			}
			float num = force * (1f - (_prog?.GetKnockbackResist() ?? 0f));
			Vector3 position = base.transform.position;
			Vector3 p = position + direction * (num * 0.18f);
			float rise = num * 0.045f;
			if (_body != null && !IsHopping && FindGroundNear(p, 1.2f, 4f, out var ground) && HopArcClear(position, ground, HopArcFor(rise)))
			{
				StartHop(position, ground, rise);
			}
			else
			{
				AddKnockback(direction, force);
			}
		}

		private void ExplodeSkull(Vector3 center)
		{
			float num = 12f * _prog.SkillLevelScale();
			ZombieFx.Explosion(center, 1.1f);
			Debug.Log($"[BioZ] \ud83d\udc80 粘液兽颅爆炸 center={center:0.0} radius={6f}");
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && !instance.IsRespawning)
			{
				Vector3 vector = instance.transform.position - center;
				vector.y = 0f;
				if (Vector3.Distance(instance.transform.position, center) <= 6f)
				{
					instance.ApplySkullLaunch(vector.normalized * num, num);
				}
			}
			if (_match == null)
			{
				return;
			}
			IReadOnlyList<MercAIController> mercs = _match.Mercs;
			for (int i = 0; i < mercs.Count; i++)
			{
				MercAIController mercAIController = mercs[i];
				if (!(mercAIController == null) && !mercAIController.IsDead && Vector3.Distance(mercAIController.transform.position, center) <= 6f)
				{
					mercAIController.ApplySkullLaunch(center, num);
				}
			}
			IReadOnlyList<ZombieEnemy> zombies = _match.Zombies;
			for (int j = 0; j < zombies.Count; j++)
			{
				ZombieEnemy zombieEnemy = zombies[j];
				if (!(zombieEnemy == null) && !zombieEnemy.IsDead && !zombieEnemy.IsPlayerProxy)
				{
					Vector3 vector2 = zombieEnemy.transform.position - center;
					vector2.y = 0f;
					if (Vector3.Distance(zombieEnemy.transform.position, center) <= 6f)
					{
						zombieEnemy.ApplySkullLaunch(vector2.normalized, num);
					}
				}
			}
		}

		private void SummonHounds(int count)
		{
			if (_match == null)
			{
				return;
			}
			for (int num = _hounds.Count - 1; num >= 0; num--)
			{
				if (_hounds[num] == null || _hounds[num].IsDead)
				{
					_hounds.RemoveAt(num);
				}
			}
			int num2 = Mathf.Min(count, 1 - _hounds.Count);
			if (num2 > 0)
			{
				for (int i = 0; i < num2; i++)
				{
					float y = UnityEngine.Random.Range(0f, 360f);
					Vector3 position = base.transform.position + Quaternion.Euler(0f, y, 0f) * Vector3.forward * 1.5f;
					ZombieEnemy zombieEnemy = Create(base.transform.parent, position, ZombieForm.Normal, FpsPlayerController.Instance, _match, ZombieClassId.Normal, -1f, -1f, buildVisual: true, asHound: true);
					zombieEnemy.ApplyHoundForm(_prog?.Level ?? 1);
					_match.RegisterZombie(zombieEnemy);
					_hounds.Add(zombieEnemy);
				}
				EventBus.Publish(new ZombieRoarEvent
				{
					position = base.transform.position,
					radius = 20f
				});
				Debug.Log($"[BioZ] \ud83d\udc15 僵尸猎犬（被动）生成 {num2} 只（当前 {_hounds.Count}/{1}，死亡后 {30f:0}s 再生成）");
			}
		}

		private void UpdateHound()
		{
			if (_match == null || _agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			{
				return;
			}
			if (!_match.DamageAllowed || !_match.MercDamageAllowed || Time.time < _staggerUntil)
			{
				_agent.isStopped = true;
				_windupUntil = 0f;
			}
			else
			{
				if (_agent.isOnOffMeshLink)
				{
					return;
				}
				UpdateKnockback();
				if (TryFindMeleeTarget(out var position))
				{
					if (_state != State.Attack)
					{
						_stateTimer = 1.2f;
					}
					_state = State.Attack;
					HandleAttack(position);
					_houndNextRoute = 0f;
					return;
				}
				_state = State.Chase;
				_windupUntil = 0f;
				if (Time.time >= _houndNextRoute)
				{
					_houndNextRoute = Time.time + 0.45f;
					RefreshHoundRoute();
				}
				Vector3 desiredVelocity = _agent.desiredVelocity;
				desiredVelocity.y = 0f;
				if (desiredVelocity.sqrMagnitude > 0.01f)
				{
					_baseRot = Quaternion.LookRotation(desiredVelocity);
				}
			}
		}

		private void RefreshHoundRoute()
		{
			if (_houndProbePath == null)
			{
				_houndProbePath = new NavMeshPath();
			}
			if (_houndChosenPath == null)
			{
				_houndChosenPath = new NavMeshPath();
			}
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			float best = float.PositiveInfinity;
			bool complete = false;
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && !instance.IsZombieForm)
			{
				ConsiderHoundRoute(instance.transform.position, filter, ref best, ref complete);
			}
			foreach (MercAIController merc in _match.Mercs)
			{
				if (merc != null && !merc.IsDead)
				{
					ConsiderHoundRoute(merc.transform.position, filter, ref best, ref complete);
				}
			}
			if (float.IsPositiveInfinity(best) || !_agent.SetPath(_houndChosenPath))
			{
				_agent.ResetPath();
				_agent.isStopped = true;
			}
			else
			{
				_agent.speed = GetChaseSpeed();
				_agent.isStopped = false;
			}
		}

		private void ConsiderHoundRoute(Vector3 target, NavMeshQueryFilter filter, ref float best, ref bool complete)
		{
			if (!NavMesh.SamplePosition(target, out var hit, 1.5f, filter) || !_agent.CalculatePath(hit.position, _houndProbePath) || _houndProbePath.status == NavMeshPathStatus.PathInvalid)
			{
				return;
			}
			Vector3[] corners = _houndProbePath.corners;
			if (corners.Length == 0)
			{
				return;
			}
			bool flag = _houndProbePath.status == NavMeshPathStatus.PathComplete && Mathf.Abs(hit.position.y - target.y) <= 0.65f;
			if (!complete || flag)
			{
				float num = 0f;
				for (int i = 1; i < corners.Length; i++)
				{
					num += Vector3.Distance(corners[i - 1], corners[i]);
				}
				if (!flag)
				{
					num += Vector3.Distance(corners[^1], target) * 3f;
				}
				if (complete != flag || !(num >= best))
				{
					best = num;
					complete = flag;
					NavMeshPath houndChosenPath = _houndChosenPath;
					_houndChosenPath = _houndProbePath;
					_houndProbePath = houndChosenPath;
				}
			}
		}

		public void ApplyHoundForm(int summonerLevel = 1)
		{
			_isHound = true;
			base.name = "Zombie_Hound";
			_hp = (_maxHp = (_baseMaxHp = BioZConfig.HoundHpForLevel(summonerLevel)));
			if (_agent != null)
			{
				_agent.autoTraverseOffMeshLink = false;
				_agent.areaMask = 1 << NavMesh.GetAreaFromName("Walkable");
				_agent.stoppingDistance = 0.75f;
			}
			_speed = Mathf.Max(_speed, 3f) * 1.35f;
			_attackDamage = Mathf.Max(12f, _attackDamage * 0.8f);
			if (_prog != null)
			{
				_prog.SkillsEnabled = false;
			}
			CapsuleCollider component = GetComponent<CapsuleCollider>();
			if (component != null)
			{
				component.radius = 0.38f;
				component.height = 1.2f;
				component.center = new Vector3(0f, component.height * 0.5f, 0f);
				_baseColliderCenter = component.center;
			}
			if (_body != null)
			{
				_body.transform.localScale = Vector3.one * 0.62f;
			}
			_bodyScale = 0.62f;
			CalibrateHitVolumes();
		}

		private void SampleLocomotion()
		{
			Vector3 position = base.transform.position;
			Vector3 vector = position - _lastLocomotionPosition;
			vector.y = 0f;
			_lastLocomotionPosition = position;
			float deltaTime = Time.deltaTime;
			if (!_hasLocomotionSample || IsClimbingVertically || IsSpawnInvulnerable || vector.sqrMagnitude > 0.36f)
			{
				_hasLocomotionSample = true;
				_locomotionSpeed = 0f;
				_locomotionMoving = false;
			}
			else if (!(deltaTime <= 0f))
			{
				float b = Mathf.Min(vector.magnitude / deltaTime, GetChaseSpeed());
				_locomotionSpeed = Mathf.Lerp(_locomotionSpeed, b, 1f - Mathf.Exp(-12f * deltaTime));
				_locomotionMoving = _locomotionSpeed >= (_locomotionMoving ? 0.23f : 0.55f);
			}
		}

		private void UpdateAnimator()
		{
			if (!_hasModel || _animator == null || _animator.runtimeAnimatorController == null)
			{
				return;
			}
			if (Time.time < _hitStopUntil)
			{
				_animator.speed = 0f;
				return;
			}
			if (Time.time < _attackAnimUntil)
			{
				_animator.speed = _attackAnimSpeed;
				return;
			}
			float num = (_hpEnraged ? 1.5f : 1f) * ((Time.time < _rageUntil) ? _rageFactor : 1f);
			float target = Mathf.Clamp(0.9f + (num - 1f) * 0.5f, 0.9f, 1.6f);
			string text = ((Time.time < _hitAnimUntil && !string.IsNullOrEmpty(_hitState)) ? _hitState : ((_state != State.Chase && _state != State.Attack) ? _idleState : _walkState));
			if (text == _walkState)
			{
				if (!_locomotionMoving)
				{
					text = _idleState;
				}
				else
				{
					target = Mathf.Clamp(_locomotionSpeed / 2.6f, 0.35f, 2.2f);
				}
			}
			CrossFadeTo(text);
			_animator.speed = Mathf.MoveTowards(_animator.speed, target, 4f * Time.deltaTime);
		}

		private void UpdateFootsteps()
		{
			if (_state != State.Chase)
			{
				_footstepMeter = 0f;
			}
			else
			{
				if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
				{
					return;
				}
				Vector3 velocity = _agent.velocity;
				velocity.y = 0f;
				float magnitude = velocity.magnitude;
				if (magnitude < 0.6f)
				{
					_footstepMeter = 0f;
					return;
				}
				_footstepMeter += magnitude * Time.deltaTime;
				if (!(_footstepMeter < 1.8f))
				{
					_footstepMeter = 0f;
					FpsSfx.PlayFootstepAt(base.transform.position, zombieForm: true, _isMother ? 1.25f : 1f);
				}
			}
		}

		private void CrossFadeTo(string stateName, float fade = 0.18f)
		{
			if (string.IsNullOrEmpty(stateName) || _animator == null || _animator.runtimeAnimatorController == null)
			{
				return;
			}
			AnimatorStateInfo currentAnimatorStateInfo = _animator.GetCurrentAnimatorStateInfo(0);
			if (_animator.IsInTransition(0))
			{
				if (!_animator.GetNextAnimatorStateInfo(0).IsName(stateName))
				{
					_animator.CrossFadeInFixedTime(stateName, 0.05f, 0);
					_currentAnimState = stateName;
				}
			}
			else if (currentAnimatorStateInfo.IsName(stateName))
			{
				_currentAnimState = stateName;
			}
			else
			{
				_animator.CrossFadeInFixedTime(stateName, fade, 0);
				_currentAnimState = stateName;
			}
		}

		private void ApplyHitFeedback()
		{
			if (Time.time < _flashUntil)
			{
				SetEmission(Color.white * 2.5f);
				SetTint(Color.white);
			}
			else if (Time.time < _rageUntil)
			{
				SetEmission(new Color(0.55f, 0.04f, 0.02f));
				SetTint(_baseColor);
			}
			else if (Time.time < _speedBoostUntil)
			{
				SetEmission(TierFxColor(_form) * 0.55f);
				SetTint(_baseColor);
			}
			else if (_classId == ZombieClassId.ShadowBarbie && Time.time < _stealthPulseUntil)
			{
				float num = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
				SetEmission(Color.black * (0.25f + 0.2f * num));
				SetTint(Color.Lerp(_baseColor, Color.black, 0.65f));
			}
			else
			{
				SetEmission(Color.black);
				SetTint(_baseColor);
			}
		}

		private void SetEmission(Color color)
		{
			if (_renderers == null || _renderers.Length == 0 || _lastEmission == color)
			{
				return;
			}
			_lastEmission = color;
			if (_mpb == null)
			{
				_mpb = new MaterialPropertyBlock();
			}
			for (int i = 0; i < _renderers.Length; i++)
			{
				Renderer renderer = _renderers[i];
				if (!(renderer == null))
				{
					renderer.GetPropertyBlock(_mpb);
					float num = ((_handTintMul != null && i < _handTintMul.Length) ? _handTintMul[i] : 1f);
					_mpb.SetColor(EmissionColorId, (num > 1f) ? (color + HandEmissionLift) : color);
					renderer.SetPropertyBlock(_mpb);
				}
			}
		}

		private void SetTint(Color color)
		{
			if (_renderers == null || _renderers.Length == 0 || _lastTint == color)
			{
				return;
			}
			_lastTint = color;
			if (_mpb == null)
			{
				_mpb = new MaterialPropertyBlock();
			}
			for (int i = 0; i < _renderers.Length; i++)
			{
				Renderer renderer = _renderers[i];
				if (!(renderer == null))
				{
					renderer.GetPropertyBlock(_mpb);
					float num = ((_handTintMul != null && i < _handTintMul.Length) ? _handTintMul[i] : 1f);
					_mpb.SetColor(MainColorId, color * num);
					renderer.SetPropertyBlock(_mpb);
				}
			}
		}

		private void LateUpdate()
		{
			if (_motherBoostExpireTime > 0f && Time.time >= _motherBoostExpireTime)
			{
				_speed = _baseSpeed;
				_motherBoostExpireTime = 0f;
			}
			ClampMotionRootDrift();
			DampenWalkArmSwing();
			FaceHpBarToCamera();
			UpdateHpBar();
			EnforcePhysicsMoveGuard();
			if (_state != State.Die)
			{
				UpdateVisualDepenetration();
				UpdateBracePose();
				SampleLocomotion();
			}
		}

		private void CacheArmBones()
		{
			_upperArmL = null;
			_upperArmR = null;
			_upperArmSmoothReady = false;
			if (_animator != null && _animator.avatar != null && _animator.avatar.isHuman)
			{
				_upperArmL = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
				_upperArmR = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
			}
			if ((_upperArmL == null || _upperArmR == null) && _body != null)
			{
				_upperArmL = FindUpperArmBone(_body.transform, left: true);
				_upperArmR = FindUpperArmBone(_body.transform, left: false);
			}
		}

		private static Transform FindUpperArmBone(Transform root, bool left)
		{
			Transform[] componentsInChildren = root.GetComponentsInChildren<Transform>(includeInactive: true);
			foreach (Transform transform in componentsInChildren)
			{
				if (transform == null)
				{
					continue;
				}
				string text = transform.name.ToLowerInvariant();
				if (text.Contains("upperarm") || text.Contains("upper_arm"))
				{
					bool flag = text.Contains("left") || text.Contains("_l") || text.Contains("l_") || text.Contains(" l ") || text.Contains("l upperarm") || text.Contains("l_upperarm");
					bool flag2 = text.Contains("right") || text.Contains("_r") || text.Contains("r_") || text.Contains(" r ") || text.Contains("r upperarm") || text.Contains("r_upperarm");
					if (left && flag && !flag2)
					{
						return transform;
					}
					if (!left && flag2 && !flag)
					{
						return transform;
					}
				}
			}
			return null;
		}

		private void DampenWalkArmSwing()
		{
			if ((_upperArmL == null && _upperArmR == null) || (_state != State.Chase && _state != 0) || _hopTime > 0f || _pendingLeap || Time.time < _hitAnimUntil)
			{
				return;
			}
			float t = 1f - Mathf.Exp(-6f * Time.deltaTime);
			if (!_upperArmSmoothReady)
			{
				if (_upperArmL != null)
				{
					_upperArmLSmoothed = _upperArmL.localRotation;
				}
				if (_upperArmR != null)
				{
					_upperArmRSmoothed = _upperArmR.localRotation;
				}
				_upperArmSmoothReady = true;
			}
			float t2 = 0.65f;
			if (_upperArmL != null)
			{
				_upperArmLSmoothed = Quaternion.Slerp(_upperArmLSmoothed, _upperArmL.localRotation, t);
				_upperArmL.localRotation = Quaternion.Slerp(_upperArmL.localRotation, _upperArmLSmoothed, t2);
			}
			if (_upperArmR != null)
			{
				_upperArmRSmoothed = Quaternion.Slerp(_upperArmRSmoothed, _upperArmR.localRotation, t);
				_upperArmR.localRotation = Quaternion.Slerp(_upperArmR.localRotation, _upperArmRSmoothed, t2);
			}
		}

		private void ClampMotionRootDrift()
		{
			if (_state == State.Die)
			{
				return;
			}
			if (_motionRoot != null)
			{
				Vector3 localPosition = _motionRoot.localPosition;
				Vector3 motionRootBindPos = _motionRootBindPos;
				float x = localPosition.x;
				float z = localPosition.z;
				bool flag = false;
				if (Mathf.Abs(localPosition.x - motionRootBindPos.x) > 0.05f)
				{
					x = motionRootBindPos.x;
					flag = true;
				}
				if (Mathf.Abs(localPosition.z - motionRootBindPos.z) > 0.05f)
				{
					z = motionRootBindPos.z;
					flag = true;
				}
				if (flag)
				{
					_motionRoot.localPosition = new Vector3(x, localPosition.y, z);
				}
			}
			if (_hipsBone != null)
			{
				Vector3 localPosition2 = _hipsBone.localPosition;
				float x2 = localPosition2.x;
				float z2 = localPosition2.z;
				bool flag2 = false;
				if (Mathf.Abs(localPosition2.x - _hipsBindLocalPos.x) > 0.35f)
				{
					x2 = _hipsBindLocalPos.x;
					flag2 = true;
				}
				if (Mathf.Abs(localPosition2.z - _hipsBindLocalPos.z) > 0.35f)
				{
					z2 = _hipsBindLocalPos.z;
					flag2 = true;
				}
				if (flag2)
				{
					_hipsBone.localPosition = new Vector3(x2, localPosition2.y, z2);
				}
			}
		}

		private bool TryResnapToNavMesh(float radius)
		{
			if (_agent == null || !MapNavMeshBaker.IsReady || _agent.enabled)
			{
				return false;
			}
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			Vector3 position = base.transform.position;
			if (!NavMesh.SamplePosition(position, out var hit, radius, filter))
			{
				return false;
			}
			if (Mathf.Abs(hit.position.y - position.y) > 0.35f)
			{
				return false;
			}
			if (!BotPerception.TryFindWalkSupport(hit.position, out var _))
			{
				return false;
			}
			if (!BotPerception.StandingMoveClear(position, hit.position, ChaseBodyRadius, ChaseBodyHeight))
			{
				return false;
			}
			_agent.enabled = true;
			if (_agent.Warp(hit.position))
			{
				_guardInit = false;
				_physicalLedgeUntil = 0f;
				_navRetryTimer = 0f;
				_destTimer = 0f;
				_noPathTimer = 0f;
				_pathPendingAt = 0f;
				_degradedSearchDest = Vector3.zero;
				_degradedDetourDest = Vector3.zero;
				if (_agent.isOnNavMesh)
				{
					_agent.isStopped = false;
				}
				return true;
			}
			_agent.enabled = false;
			return false;
		}

		private void TickNoIdleGuard()
		{
			if (IsPlayerProxy || _isHound || _state == State.Die)
			{
				return;
			}
			if (_match == null || _match.IsEnded || _match.AliveHumanCount <= 0)
			{
				_idleGuardPrimed = false;
				return;
			}
			if (IsSpawnInvulnerable || IsHopping || _pendingLeap || Time.time < _staggerUntil || Time.time < _stackBaseUntil || _state == State.Attack)
			{
				_idleGuardPrimed = false;
				return;
			}
			Vector3 position = base.transform.position;
			if (!_idleGuardPrimed)
			{
				_idleGuardPrimed = true;
				_idleGuardPos = position;
				_idleGuardSince = Time.time;
				return;
			}
			Vector3 vector = position - _idleGuardPos;
			vector.y = 0f;
			if (vector.magnitude > 0.5f)
			{
				_idleGuardPos = position;
				_idleGuardSince = Time.time;
			}
			else if (!(Time.time - _idleGuardSince < 3f))
			{
				_idleGuardPos = position;
				_idleGuardSince = Time.time;
				BreakIdleStall();
			}
		}

		private void BreakIdleStall()
		{
			string text = $"state={_state} agent={((_agent != null && _agent.enabled) ? 1 : 0)} " + $"onNav={((_agent != null && _agent.enabled && _agent.isOnNavMesh) ? 1 : 0)} " + $"updPos={((_agent != null && _agent.updatePosition) ? 1 : 0)} " + $"stop={((_agent != null && _agent.enabled && _agent.isStopped) ? 1 : 0)} " + $"ladder={_ladderStep} hop={_hopTime:F2} pend={_pendingLeap} " + $"wallWait={Mathf.Max(0f, _wallWaitUntil - Time.time):F1} justClimb={Mathf.Max(0f, _justClimbedUntil - Time.time):F1} " + $"stack={Mathf.Max(0f, _stackBaseUntil - Time.time):F1} corridor={_corridorMode} pos={base.transform.position:F1}";
			Debug.Log("[ZIdleGuard] " + base.name + " 3 秒无位移，强制解除并恢复搜索：" + text, this);
			_wallWaitUntil = 0f;
			_justClimbedUntil = 0f;
			_stackBaseUntil = 0f;
			_verticalHopTimer = 0f;
			_hopTime = 0f;
			_pendingLeap = false;
			_pendingLeapFrom = Vector3.zero;
			_pendingLeapLanding = Vector3.zero;
			_pathPendingAt = 0f;
			_moveStallSince = 0f;
			_stuckTimer = 0f;
			_verticalProbeTimer = 0f;
			_verticalApproach = Vector3.zero;
			_verticalApproachIsJumpStage = false;
			_jumpStageRetryAt = 0f;
			_wallFailCount = 0;
			_searchTimeout = 0f;
			_destTimer = 0f;
			_noPathTimer = 0f;
			_navRetryTimer = 0f;
			_degradedSearchDest = Vector3.zero;
			_degradedDetourDest = Vector3.zero;
			_degradedSearchUntil = 0f;
			_degradedDetourUntil = 0f;
			_responding = false;
			_corridorCacheUntil = 0f;
			_corridorProbeTimer = 0f;
			if (_corridorTokenHolder == this)
			{
				_corridorTokenHolder = null;
			}
			if (!_targetDirectlySeen)
			{
				_lastKnownHumanUntil = 0f;
			}
			if (OnChaseLadder || _chaseLadder != null)
			{
				_ladderStep = 0;
				RejectChaseLadder();
				ResumeLadderNavigation();
			}
			if (_agent == null)
			{
				return;
			}
			if (_hopAgentSuspended || !_agent.updatePosition)
			{
				_agent.updatePosition = _hopAgentUpdatePos;
				_hopAgentSuspended = false;
			}
			if (_agent.enabled && _agent.isOnNavMesh)
			{
				_agent.ResetPath();
				_agent.isStopped = false;
				return;
			}
			if (_agent.enabled)
			{
				_agent.enabled = false;
			}
			if (!TryResnapToNavMesh(1f))
			{
				TryDropToLowerGround(base.transform.position + _baseRot * Vector3.forward * 4f);
			}
		}

		private bool MoveAlongNav(Vector3 dest, float speed, bool exactJumpStage = false, bool closeChase = false)
		{
			TickAgentMoveStall(dest);
			if (_agent != null && _agent.enabled)
			{
				if (!_agent.isOnNavMesh)
				{
					if (!BotPerception.SampleNavPoint(base.transform.position, out var snapped) || BotPerception.WorldCapsuleBlocked(base.transform.position + Vector3.up, snapped + Vector3.up, 0.4f))
					{
						_agent.enabled = false;
						return false;
					}
					_agent.Warp(snapped);
				}
				_agent.isStopped = false;
				if (exactJumpStage || closeChase)
				{
					float valueOrDefault = _ordinaryStoppingDistance.GetValueOrDefault();
					if (!_ordinaryStoppingDistance.HasValue)
					{
						valueOrDefault = _agent.stoppingDistance;
						_ordinaryStoppingDistance = valueOrDefault;
					}
					_agent.stoppingDistance = (exactJumpStage ? 0.1f : Mathf.Min(0.75f, ScratchReach * 0.8f));
				}
				else if (_ordinaryStoppingDistance.HasValue)
				{
					if (_chaseLadder == null)
					{
						_agent.stoppingDistance = _ordinaryStoppingDistance.Value;
					}
					_ordinaryStoppingDistance = null;
				}
				float speed2 = speed;
				if (_agent.isOnNavMesh && _agent.isOnOffMeshLink)
				{
					OffMeshLinkData currentOffMeshLinkData = _agent.currentOffMeshLinkData;
					if (currentOffMeshLinkData.valid && Mathf.Abs(currentOffMeshLinkData.endPos.y - currentOffMeshLinkData.startPos.y) > 2f)
					{
						speed2 = BioZConfig.ZombieLadderClimbSpeed;
					}
				}
				_agent.speed = speed2;
				_destTimer -= Time.deltaTime;
				if (!_agent.pathPending)
				{
					float num = Vector3.Distance(_agent.destination, dest);
					bool flag = exactJumpStage || (_chaseLadder != null && (dest - _ladderEntry).sqrMagnitude < 0.0001f);
					float num2 = (flag ? 0.15f : 1.5f);
					if ((!_navDestRedirected || flag || !(Vector3.Distance(_agent.destination, _navRedirectedDest) < 0.05f) || !(Vector3.Distance(_navRedirectedRaw, dest) <= 1.5f)) ? (num > num2 || (!_agent.hasPath && _destTimer <= 0f)) : (!_agent.hasPath && _agent.pathStatus != 0 && _destTimer <= 0f))
					{
						_destTimer = 0.5f;
						Vector3 vector = dest;
						if (!flag && MapNavMeshBaker.IsReady && NavMesh.SamplePosition(dest, out var hit, 4f, new NavMeshQueryFilter
						{
							agentTypeID = _agent.agentTypeID,
							areaMask = _agent.areaMask
						}) && Mathf.Abs(hit.position.y - dest.y) < 0.65f)
						{
							vector = hit.position;
						}
						Vector3 vector2 = (_navRedirectedDest = ResolveReachableDestination(vector, flag));
						_navRedirectedRaw = dest;
						_navDestRedirected = !flag && (vector2 - vector).sqrMagnitude > 0.01f;
						_agent.SetDestination(vector2);
					}
				}
				bool pathPending = _agent.pathPending;
				if ((_agent.hasPath && !pathPending && _agent.pathStatus != NavMeshPathStatus.PathInvalid && (_agent.pathStatus != NavMeshPathStatus.PathPartial || !(_agent.remainingDistance <= _agent.stoppingDistance + 0.2f))) || !(Vector3.Distance(base.transform.position, dest) > 1.2f))
				{
					_noPathTimer = 0f;
					return true;
				}
				_noPathTimer += Time.deltaTime;
				if (_noPathTimer < 1.5f)
				{
					return true;
				}
				_noPathTimer = 0f;
				_agent.ResetPath();
				_agent.enabled = false;
				_navRetryTimer = 6f;
			}
			if (_agent != null && MapNavMeshBaker.IsReady)
			{
				_navRetryTimer -= Time.deltaTime;
				if (_navRetryTimer <= 0f)
				{
					_navRetryTimer = 0.5f;
					if (TryResnapToNavMesh(0.5f))
					{
						return true;
					}
				}
			}
			Vector3 vector3 = dest - base.transform.position;
			float magnitude = new Vector2(vector3.x, vector3.z).magnitude;
			vector3.y = 0f;
			if (magnitude < 0.3f && dest.y < base.transform.position.y - 0.55f && TryDropToLowerGround(dest))
			{
				return false;
			}
			if (vector3.sqrMagnitude > 0.0001f)
			{
				Vector3 position = base.transform.position;
				Vector3 feet = position + Vector3.ClampMagnitude(vector3, Mathf.Min(speed * Time.deltaTime, 0.12f));
				bool num3 = Time.time < _physicalLedgeUntil;
				float radius = (num3 ? 0.12f : ChaseBodyRadius);
				float height = (num3 ? 1.2f : ChaseBodyHeight);
				if (!BotPerception.TryFindWalkSupport(feet, out var supported) || !BotPerception.StandingMoveClear(position, supported, radius, height))
				{
					if (_degradedDetourDest == Vector3.zero || Time.time >= _degradedDetourUntil || HorizontalDistanceTo(_degradedDetourDest) < 0.25f)
					{
						if (TryPickDegradedStep(vector3, 1.4f, out var dest2))
						{
							_degradedDetourDest = dest2;
							_degradedDetourUntil = Time.time + 0.6f;
						}
						else
						{
							_degradedDetourDest = Vector3.zero;
							_degradedDetourUntil = Time.time + 0.3f;
						}
					}
					Vector3 vector4 = _degradedDetourDest - position;
					vector4.y = 0f;
					if (vector4.sqrMagnitude > 0.01f)
					{
						bool flag2 = Time.time < _physicalLedgeUntil;
						if (BotPerception.TryFindWalkSupport(position + Vector3.ClampMagnitude(vector4, Mathf.Min(speed * Time.deltaTime, 0.12f)), out var supported2) && BotPerception.StandingMoveClear(position, supported2, flag2 ? 0.12f : ChaseBodyRadius, flag2 ? 1.2f : ChaseBodyHeight))
						{
							base.transform.position = supported2;
							_baseRot = Quaternion.LookRotation(vector4);
							return false;
						}
					}
					if (_navRetryTimer <= 0f)
					{
						_navRetryTimer = 0.5f;
					}
					TryDropToLowerGround(dest);
					return false;
				}
				base.transform.position = supported;
				_baseRot = Quaternion.LookRotation(vector3);
				_degradedDetourDest = Vector3.zero;
			}
			return false;
		}

		private bool ShouldWalkReachableEndpoint(Vector3 targetPos)
		{
			if (Time.time < _reachEndCheckAt && FlatDistance(_reachEndCheckTarget, targetPos) < 0.5f)
			{
				return _reachEndCheckResult;
			}
			_reachEndCheckAt = Time.time + 0.35f;
			_reachEndCheckTarget = targetPos;
			_reachEndCheckResult = false;
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || !MapNavMeshBaker.IsReady)
			{
				return false;
			}
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			if (!NavMesh.SamplePosition(targetPos, out var hit, 0.8f, filter))
			{
				return false;
			}
			if (_routeCheckPath == null)
			{
				_routeCheckPath = new NavMeshPath();
			}
			if (!NavMesh.CalculatePath(base.transform.position, hit.position, filter, _routeCheckPath))
			{
				return false;
			}
			if (_routeCheckPath.status == NavMeshPathStatus.PathComplete)
			{
				_reachEndCheckResult = true;
				return true;
			}
			if (_routeCheckPath.status != NavMeshPathStatus.PathPartial)
			{
				return false;
			}
			int num = _routeCheckPath.corners.Length;
			if (num == 0)
			{
				return false;
			}
			Vector3 vector = _routeCheckPath.corners[num - 1];
			float num2 = FlatDistance(base.transform.position, vector);
			float num3 = FlatDistance(vector, targetPos);
			float num4 = FlatDistance(base.transform.position, targetPos);
			_reachEndCheckResult = num4 > 8f && num2 > 2.2f && num3 + 3f < num4;
			return _reachEndCheckResult;
		}

		private Vector3 ResolveReachableDestination(Vector3 navDest, bool closeApproach)
		{
			if (closeApproach || !MapNavMeshBaker.IsReady || _agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			{
				return navDest;
			}
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			if (_destReachPath == null)
			{
				_destReachPath = new NavMeshPath();
			}
			if (!NavMesh.CalculatePath(base.transform.position, navDest, filter, _destReachPath))
			{
				return navDest;
			}
			if (_destReachPath.status != NavMeshPathStatus.PathPartial)
			{
				return navDest;
			}
			int num = _destReachPath.corners.Length;
			if (num == 0)
			{
				return navDest;
			}
			Vector3 vector = _destReachPath.corners[num - 1];
			if (Vector3.Distance(vector, navDest) < 1f)
			{
				return navDest;
			}
			if (FlatDistance(vector, base.transform.position) < 0.5f)
			{
				return navDest;
			}
			return vector;
		}

		public void TickTouchInfection()
		{
			if (_prog == null || !_prog.HasPassive(MutationEffect.ContactInfect) || IsDead || IsHopping || (_match != null && !_match.DamageAllowed))
			{
				return;
			}
			_touchInfectTimer -= Time.deltaTime;
			if (_touchInfectTimer > 0f)
			{
				return;
			}
			_touchInfectTimer = 0.1f;
			Collider collider = _rootCol;
			if (IsPlayerProxy)
			{
				collider = FpsPlayerController.Instance?.GetComponent<CharacterController>();
			}
			if (collider == null || !collider.enabled)
			{
				return;
			}
			Vector3 center = collider.bounds.center;
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && !instance.IsZombieForm && Touches(collider, instance.GetComponent<CharacterController>()))
			{
				instance.TakeDamage(9999f, center, this, fromMelee: false);
			}
			else
			{
				if (_match == null)
				{
					return;
				}
				foreach (MercAIController merc in _match.Mercs)
				{
					if (!(merc == null) && !merc.IsDead && Touches(collider, merc.GetComponent<CapsuleCollider>()))
					{
						merc.TakeDamage(9999f, center, this);
						break;
					}
				}
			}
		}

		private static bool Touches(Collider a, Collider b)
		{
			if (b == null || !b.enabled)
			{
				return false;
			}
			if (!TryGetUprightCapsule(a, out var center, out var radius, out var halfSegment) || !TryGetUprightCapsule(b, out var center2, out var radius2, out var halfSegment2))
			{
				return false;
			}
			Vector3 vector = center2 - center;
			vector.y = Mathf.Max(0f, Mathf.Abs(vector.y) - halfSegment - halfSegment2);
			float num = radius + radius2;
			if (vector.sqrMagnitude <= num * num)
			{
				return !BotPerception.WorldLineBlocked(center, center2, a, b);
			}
			return false;
		}

		internal static bool TryGetUprightCapsule(Collider collider, out Vector3 center, out float radius, out float halfSegment)
		{
			center = default(Vector3);
			radius = (halfSegment = 0f);
			CapsuleCollider capsuleCollider = collider as CapsuleCollider;
			Vector3 center2;
			float height;
			if ((object)capsuleCollider != null && capsuleCollider.direction == 1)
			{
				center2 = capsuleCollider.center;
				radius = capsuleCollider.radius;
				height = capsuleCollider.height;
			}
			else
			{
				CharacterController characterController = collider as CharacterController;
				if ((object)characterController == null)
				{
					return false;
				}
				center2 = characterController.center;
				radius = characterController.radius;
				height = characterController.height;
			}
			Transform transform = collider.transform;
			Vector3 lossyScale = transform.lossyScale;
			center = transform.TransformPoint(center2);
			radius *= Mathf.Max(Mathf.Abs(lossyScale.x), Mathf.Abs(lossyScale.z));
			halfSegment = Mathf.Max(0f, height * Mathf.Abs(lossyScale.y) * 0.5f - radius);
			return true;
		}

		private int CountMercsNear(Vector3 center, float radius)
		{
			int num = 0;
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && Vector3.Distance(center, instance.transform.position) <= radius)
			{
				num++;
			}
			if (_match != null)
			{
				IReadOnlyList<MercAIController> mercs = _match.Mercs;
				for (int i = 0; i < mercs.Count; i++)
				{
					MercAIController mercAIController = mercs[i];
					if (mercAIController != null && !mercAIController.IsDead && Vector3.Distance(center, mercAIController.transform.position) <= radius)
					{
						num++;
					}
				}
			}
			return num;
		}

		private bool TryChaseByLadder(Vector3 target, float speed)
		{
			if (OnChaseLadder)
			{
				if (Vector3.Distance(base.transform.position, _ladderStallPos) > 0.05f)
				{
					_ladderStallPos = base.transform.position;
					_ladderStallAt = Time.time + 0.6f;
				}
				else if (Time.time >= _ladderStallAt)
				{
					_ladderStallAt = 0f;
					RejectChaseLadder();
					ResumeLadderNavigation();
					return false;
				}
				if (_chaseLadder == null || !_chaseLadder.isActiveAndEnabled)
				{
					_ladderReturning = true;
				}
				Vector3 vector = _ladderRoute[_ladderReturning ? (_ladderStep - 1) : _ladderStep];
				Vector3 vector2 = Vector3.MoveTowards(base.transform.position, vector, Mathf.Min(speed, 2.8f) * Time.deltaTime);
				if (BotPerception.WorldCapsuleBlocked(vector2 + Vector3.up * 0.25f, vector2 + Vector3.up * 1.1f, 0.1f))
				{
					_ladderReturning = true;
					return true;
				}
				base.transform.position = vector2;
				if ((vector2 - vector).sqrMagnitude > 1E-06f)
				{
					return true;
				}
				if (_ladderReturning)
				{
					if (--_ladderStep == 0)
					{
						RejectChaseLadder();
						ResumeLadderNavigation();
					}
				}
				else if (++_ladderStep == _ladderRoute.Length)
				{
					_ladderStep = 0;
					_chaseLadder = null;
					ResumeLadderNavigation();
				}
				return true;
			}
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || BspLadderVolume.Active.Count == 0)
			{
				if (_chaseLadder != null)
				{
					RejectChaseLadder();
				}
				return false;
			}
			if (_chaseLadder != null && (!_chaseLadder.isActiveAndEnabled || Time.time >= _ladderApproachUntil || (target - _ladderGoal).sqrMagnitude > 9f))
			{
				RejectChaseLadder();
			}
			if (_chaseLadder == null)
			{
				if (Time.time < _ladderProbeAt || target.y - base.transform.position.y <= 1.2f)
				{
					return false;
				}
				_ladderProbeAt = Time.time + 0.75f + UnityEngine.Random.Range(0f, 0.15f);
				if (IsPathReachable(target))
				{
					return false;
				}
				FindChaseLadder(target);
				if (_chaseLadder == null)
				{
					return false;
				}
			}
			_chaseDest = _ladderEntry;
			if (Vector3.Distance(base.transform.position, _ladderEntry) > 0.25f)
			{
				_agent.stoppingDistance = 0.1f;
				MoveAlongNav(_ladderEntry, speed);
				Vector3 velocity = _agent.velocity;
				velocity.y = 0f;
				if (velocity.sqrMagnitude > 0.01f)
				{
					_baseRot = Quaternion.LookRotation(velocity);
				}
				return true;
			}
			_agent.stoppingDistance = 1f;
			_ladderRoute[0] = base.transform.position;
			if (!BotPerception.StandingMoveClear(_ladderRoute[0], _ladderRoute[1], ChaseBodyRadius, ChaseBodyHeight))
			{
				RejectChaseLadder();
				return false;
			}
			_baseRot = Quaternion.LookRotation(-_chaseLadder.transform.right);
			_agent.enabled = false;
			_ladderStep = 1;
			_ladderReturning = false;
			_ladderStallPos = base.transform.position;
			_ladderStallAt = Time.time + 0.6f;
			_physicsBlockedTime = 0f;
			return true;
		}

		private static bool FindGroundNear(Vector3 p, float maxRadius, float maxDrop, out Vector3 ground)
		{
			ground = Vector3.zero;
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			for (int i = 0; i <= 7; i++)
			{
				float num = (float)i * 0.4f;
				int num2 = ((i == 0) ? 1 : 8);
				for (int j = 0; j < num2; j++)
				{
					float f = (float)j * 45f * (MathF.PI / 180f);
					if (Physics.Raycast(p + new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f)) * num + Vector3.up * 0.6f, Vector3.down, out var hitInfo, maxDrop + 0.6f, layerMask, QueryTriggerInteraction.Ignore) && hitInfo.normal.y >= 0.6f && hitInfo.point.y <= p.y + 0.1f && p.y - hitInfo.point.y <= maxDrop)
					{
						ground = hitInfo.point;
						return true;
					}
				}
			}
			return false;
		}

		private void FindChaseLadder(Vector3 target)
		{
			NavMeshPath navMeshPath = _verticalPath ?? (_verticalPath = new NavMeshPath());
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			NavMeshHit hit;
			bool flag = NavMesh.SamplePosition(target, out hit, 2.5f, filter) && Mathf.Abs(hit.position.y - target.y) <= 1.2f;
			Vector3 targetPosition = (flag ? hit.position : target);
			float num = float.PositiveInfinity;
			float chaseBodyRadius = ChaseBodyRadius;
			foreach (BspLadderVolume item in BspLadderVolume.Active)
			{
				if (item == _failedLadder && Time.time < _ladderRetryAt)
				{
					continue;
				}
				float num2 = item.size.y * 0.5f;
				float num3 = item.size.x * 0.5f + chaseBodyRadius + 0.04f;
				Vector3 vector = item.transform.TransformPoint(new Vector3(num3, 0f - num2 - item.bottomExtension, 0f));
				Vector3 vector2 = item.transform.TransformPoint(new Vector3(num3, num2 + 0.15f, 0f));
				Vector3 vector3 = item.transform.TransformPoint(new Vector3(0f - num3 - 0.15f, num2 + 0.15f, 0f));
				if (vector2.y < base.transform.position.y + 0.5f)
				{
					continue;
				}
				NavMeshHit hit2;
				bool num4 = NavMesh.SamplePosition(vector, out hit2, 2.5f, filter) && Mathf.Abs(hit2.position.y - vector.y) <= 1.5f;
				Vector3 ground = (num4 ? hit2.position : vector);
				if (!num4 && !FindGroundNear(vector, 2f, 1.5f, out ground))
				{
					continue;
				}
				NavMeshHit hit3;
				bool flag2 = NavMesh.SamplePosition(vector3, out hit3, 2.5f, filter) && Mathf.Abs(hit3.position.y - vector3.y) <= 1.5f;
				Vector3 vector4 = (flag2 ? hit3.position : vector3);
				if (!flag2 && FindGroundNear(vector3, 3f, 2.5f, out var ground2))
				{
					vector4 = ground2;
				}
				if (Vector3.Distance(vector4, vector3) > 3f || vector4.y > target.y + 2.5f || ground.y >= vector2.y - 0.25f)
				{
					continue;
				}
				Vector3 vector5 = ground;
				if (!_agent.CalculatePath(vector5, navMeshPath) || navMeshPath.status != 0)
				{
					if (!NavMesh.SamplePosition(ground, out var hit4, 3f, filter))
					{
						continue;
					}
					vector5 = hit4.position;
					if (!_agent.CalculatePath(vector5, navMeshPath) || navMeshPath.status != 0)
					{
						continue;
					}
				}
				float num5 = 0f;
				Vector3 a = base.transform.position;
				Vector3[] corners = navMeshPath.corners;
				foreach (Vector3 vector6 in corners)
				{
					num5 += Vector3.Distance(a, vector6);
					a = vector6;
				}
				float num6 = num5 + Vector3.Distance(vector, vector2);
				if (flag2 && flag)
				{
					if (!NavMesh.CalculatePath(vector4, targetPosition, filter, navMeshPath) || navMeshPath.status != 0)
					{
						continue;
					}
					a = vector4;
					corners = navMeshPath.corners;
					foreach (Vector3 vector7 in corners)
					{
						num6 += Vector3.Distance(a, vector7);
						a = vector7;
					}
				}
				else
				{
					num6 += Vector3.Distance(vector4, target);
				}
				if (!(num6 >= num))
				{
					num = num6;
					_chaseLadder = item;
					_ladderEntry = vector5;
					_ladderRoute[1] = vector;
					_ladderRoute[2] = vector2;
					_ladderRoute[3] = vector3;
					_ladderRoute[4] = vector4;
					_ladderGoal = target;
					_ladderApproachUntil = Time.time + Mathf.Max(4f, num5 / Mathf.Max(_speed, 0.5f) * 2f + 2f);
				}
			}
		}

		private void RejectChaseLadder()
		{
			_failedLadder = _chaseLadder;
			_ladderRetryAt = Time.time + 5f;
			_chaseLadder = null;
			_ladderStep = 0;
			_ladderReturning = false;
			_ladderStallAt = 0f;
			if (_agent != null)
			{
				_agent.stoppingDistance = 1f;
			}
		}

		private void ResumeLadderNavigation()
		{
			if (_agent != null && MapNavMeshBaker.IsReady)
			{
				NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
				navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
				navMeshQueryFilter.areaMask = _agent.areaMask;
				NavMeshQueryFilter filter = navMeshQueryFilter;
				if (NavMesh.SamplePosition(base.transform.position, out var hit, 1.5f, filter) && Mathf.Abs(hit.position.y - base.transform.position.y) <= 0.6f)
				{
					_agent.enabled = true;
					_agent.Warp(hit.position);
					base.transform.position = hit.position;
				}
				else
				{
					_agent.enabled = false;
					_navRetryTimer = 2f;
				}
			}
			else if (_agent != null)
			{
				_agent.enabled = true;
			}
			_guardInit = false;
			_physicsBlockedTime = 0f;
			_verticalProbeTimer = 0f;
			_targetUnreachable = false;
			_destTimer = 0f;
		}

		private float GetChaseSpeed()
		{
			float num = 1f;
			if (Time.time < _rageUntil)
			{
				num *= _rageFactor;
			}
			if (Time.time < _speedBoostUntil)
			{
				num *= 1.5f;
			}
			if (!IsPlayerProxy)
			{
				num = Mathf.Min(num, 1.8f);
			}
			float num2 = (_hpEnraged ? 1.5f : 1f) * num;
			if (Time.time < _heroBerserkUntil)
			{
				num2 *= 1.25f;
			}
			if (_prog != null)
			{
				num2 *= _prog.GetSpeedMul();
				float crisisDashPerMissingPercent = _prog.GetCrisisDashPerMissingPercent();
				if (crisisDashPerMissingPercent > 0f)
				{
					num2 *= 1f + crisisDashPerMissingPercent * (1f - Mathf.Clamp01(_hp / _maxHp));
				}
			}
			if (Time.time < _weaponSlowUntil)
			{
				num2 *= _weaponSlowFactor;
			}
			return _speed * num2;
		}

		private void TickPathPendingStall()
		{
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || !_agent.pathPending)
			{
				_pathPendingAt = 0f;
			}
			else if (Time.time < _stackBaseUntil || _pendingLeap || Time.time < _staggerUntil || Time.time < _wallWaitUntil || Time.time < _justClimbedUntil || _state == State.Attack)
			{
				_pathPendingAt = 0f;
			}
			else if (_pathPendingAt <= 0f)
			{
				_pathPendingAt = Time.time;
			}
			else if (!(Time.time - _pathPendingAt < 1.5f))
			{
				_pathPendingAt = 0f;
				_agent.ResetPath();
				if (_agent.pathPending || !_agent.hasPath)
				{
					_agent.enabled = false;
					_navRetryTimer = 4f;
					_noPathTimer = 0f;
					_destTimer = 0f;
				}
			}
		}

		private bool TickAgentMoveStall(Vector3 dest)
		{
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			{
				_moveStallSince = 0f;
				_moveStallPos = base.transform.position;
				return false;
			}
			if (Time.time < _stackBaseUntil || _pendingLeap || Time.time < _staggerUntil || Time.time < _wallWaitUntil || Time.time < _justClimbedUntil || _state == State.Attack || !_agent.hasPath || _agent.isStopped || _agent.pathPending)
			{
				_moveStallSince = 0f;
				_moveStallPos = base.transform.position;
				return false;
			}
			if (_moveStallSince <= 0f)
			{
				_moveStallSince = Time.time;
				_moveStallPos = base.transform.position;
				return false;
			}
			if (Vector3.Distance(base.transform.position, _moveStallPos) > 0.35f)
			{
				_moveStallPos = base.transform.position;
				_moveStallSince = Time.time;
				return false;
			}
			if (HorizontalDistanceTo(dest) <= 1.5f)
			{
				_moveStallSince = Time.time;
				return false;
			}
			if (Time.time - _moveStallSince < 2f)
			{
				return false;
			}
			_moveStallSince = 0f;
			_agent.ResetPath();
			_agent.enabled = false;
			_navRetryTimer = 4f;
			_noPathTimer = 0f;
			_destTimer = 0f;
			return true;
		}

		private void HandleChase()
		{
			if (Time.time < _stackBaseUntil)
			{
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = true;
				}
				return;
			}
			if (_pendingLeap)
			{
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = true;
				}
				return;
			}
			if (Time.time < _staggerUntil)
			{
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = true;
				}
				return;
			}
			float chaseSpeed = GetChaseSpeed();
			TickPathPendingStall();
			if (OnChaseLadder)
			{
				TryChaseByLadder(default(Vector3), chaseSpeed);
				return;
			}
			if (TryFindMeleeTarget(out var position))
			{
				if (_chaseLadder != null)
				{
					RejectChaseLadder();
				}
				_state = State.Attack;
				_stateTimer = 1.2f;
				HandleAttack(position);
				return;
			}
			Vector3 vector = GetChaseTargetPos();
			if (vector != default(Vector3) && !_targetDirectlySeen && HorizontalDistanceTo(vector) <= 1.5f)
			{
				_lastKnownHumanUntil = 0f;
				vector = default(Vector3);
			}
			if (vector == default(Vector3))
			{
				if (_chaseLadder != null)
				{
					RejectChaseLadder();
				}
				if (!TryRespondToSharedSighting(chaseSpeed) && !TryWalkDustRim(Vector3.zero, chaseSpeed) && !TrySearchLastKnownHuman(chaseSpeed) && !TryDegradedSearch(chaseSpeed))
				{
					_state = State.Idle;
					_stateTimer = UnityEngine.Random.Range(0.2f, 0.4f);
				}
			}
			else
			{
				if (TryChaseByLadder(vector, chaseSpeed))
				{
					return;
				}
				float num = HorizontalDistanceTo(vector);
				bool flag = Mathf.Abs(vector.y - base.transform.position.y) <= 1.2f;
				if (TryWalkDustRim(vector, chaseSpeed))
				{
					return;
				}
				if (_targetDirectlySeen && num <= Mathf.Min(1.6f, ScratchReach) && flag && !BioZZone.IsConcealed(vector) && !BotPerception.WorldLineBlocked(base.transform.position + Vector3.up, vector + Vector3.up))
				{
					_state = State.Attack;
					_stateTimer = 1.2f;
					return;
				}
				Vector3 vector2 = vector;
				float num2 = float.MaxValue;
				Vector3 entry;
				bool flag2 = TryResolveCorridorEntry(vector, out entry);
				bool flag3 = false;
				if (flag2)
				{
					num2 = HorizontalDistanceTo(entry);
					Vector3 vector3 = CorridorQueueOffset();
					if (num2 <= 3.7f)
					{
						if (_corridorTokenHolder == null || Time.time >= _corridorTokenUntil || _corridorTokenHolder.IsDead || !_corridorTokenHolder._corridorMode)
						{
							_corridorTokenHolder = this;
							_corridorTokenUntil = Time.time + 2.2f;
						}
						flag3 = true;
					}
					if (flag3)
					{
						Vector3 dir = vector - base.transform.position;
						dir.y = 0f;
						if (dir.sqrMagnitude > 0.04f)
						{
							dir.Normalize();
						}
						float num3 = vector.y - base.transform.position.y;
						if (num3 > 1.2f)
						{
							if (TryClimbToTarget(vector) || TryCorridorStackLeap(vector, dir, base.transform.position.y))
							{
								return;
							}
						}
						else if (0f - num3 > 0.55f && TryDropIntoCorridor(vector))
						{
							return;
						}
						vector2 = vector;
						if (num <= 2.4f)
						{
							_corridorTokenHolder = null;
						}
					}
					else
					{
						vector2 = ((num2 <= 2.2f) ? (entry + vector3) : (entry + vector3 * 0.4f));
					}
					VLog($"[DustCorridor] 入口={entry:F1} d={num2:F1} 令牌={flag3} dy={vector.y - base.transform.position.y:F1}");
				}
				else
				{
					if (_corridorTokenHolder == this)
					{
						_corridorTokenHolder = null;
					}
					Vector3 point;
					if (_corridorDirect || (_agent != null && !_agent.enabled))
					{
						vector2 = vector;
					}
					else if (num > 25f && Time.time - _rallyTime < 5f)
					{
						vector2 = _rallyPos;
					}
					else if (flag && TryPickPursuitIntercept(vector, chaseSpeed, out point))
					{
						vector2 = point;
					}
				}
				_chaseDest = vector2;
				if (flag2 && !flag3 && num2 <= 2.2f)
				{
					if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
					{
						_agent.isStopped = true;
					}
					Vector3 vector4 = vector - base.transform.position;
					vector4.y = 0f;
					if (vector4.sqrMagnitude > 0.01f)
					{
						_baseRot = Quaternion.LookRotation(vector4.normalized);
					}
					return;
				}
				if (!flag2 && vector.y - base.transform.position.y > 1.2f)
				{
					if (ShouldWalkReachableEndpoint(vector))
					{
						_targetUnreachable = false;
						_verticalApproach = Vector3.zero;
						_verticalApproachIsJumpStage = false;
					}
					else if (HandleVerticalChase(vector, chaseSpeed))
					{
						return;
					}
					vector2 = (_chaseDest = vector);
				}
				else if (!flag2 && _targetUnreachable)
				{
					_targetUnreachable = false;
					_verticalApproach = Vector3.zero;
					_verticalApproachIsJumpStage = false;
				}
				if (!flag2 && vector.y - base.transform.position.y < -1.2f && TryDropDownChase(vector))
				{
					return;
				}
				bool flag4 = !flag2 && !_corridorDirect && num <= 1.6f;
				if (flag4)
				{
					vector2 = (_chaseDest = vector);
				}
				if (!flag2 && !_corridorDirect && ((vector.y - base.transform.position.y < -1.2f && TryDirectHeightShortcut(vector)) || TryRecoverNearChase(vector)))
				{
					return;
				}
				if (_agent != null && _agent.enabled)
				{
					MoveAlongNav(vector2, chaseSpeed, exactJumpStage: false, flag4);
					Vector3 velocity = _agent.velocity;
					velocity.y = 0f;
					if (velocity.sqrMagnitude > 0.01f)
					{
						_baseRot = Quaternion.LookRotation(velocity.normalized);
					}
				}
				else
				{
					MoveAlongNav(vector2, chaseSpeed);
				}
			}
		}

		private bool TryWalkDustRim(Vector3 target, float speed)
		{
			if (IsPlayerProxy || _agent == null || SceneManager.Instance?.CurrentSceneName != "Dawn_Dust")
			{
				return false;
			}
			Vector3 position = base.transform.position;
			Vector3 vector = new Vector3(31.75f, 1.705f, 91.8f);
			Vector3 vector2 = new Vector3(20.25f, 1.705f, 91.8f);
			if (!_onRim && (!_agent.enabled || !_agent.isOnNavMesh) && Mathf.Abs(position.z - 91.15f) < 0.45f && position.x > 20.3f && position.x < 31.7f && Mathf.Abs(position.y - 1.7f) < 0.45f && BotPerception.TryFindWalkSupport(position, out var _))
			{
				_onRim = true;
				_physicalLedgeUntil = Time.time + 2f;
			}
			if (_onRim && _rimEntry == Vector3.zero)
			{
				_rimEntry = ((position.x > 26f) ? vector : vector2);
			}
			bool flag = target.y > 0.6f && target.y < 3.4f;
			bool num = flag && target.x > 20.6f && target.x < 31.4f && Mathf.Abs(target.z - 91.15f) < 0.65f;
			NavMeshHit hit = default(NavMeshHit);
			bool flag2 = target.x >= 31.4f && target.x <= 47f && target.z >= 87f && target.z <= 97.8f && flag && NavMesh.SamplePosition(new Vector3(target.x, 1.6f, target.z), out hit, 1.8f, _agent.areaMask) && hit.position.y > 1f && hit.position.y < 2.2f;
			bool flag3 = flag2 && Mathf.Abs(target.z - 91.15f) < 0.35f;
			bool flag4 = num || flag2;
			if (!flag4 && _onRim)
			{
				_rimEntry = ((position.x > 26f) ? vector : vector2);
			}
			if (_onRim && (_agent.enabled || Mathf.Abs(position.y - 1.65f) > 0.32f))
			{
				_onRim = false;
			}
			if (!_onRim)
			{
				if (!flag4 || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink)
				{
					return false;
				}
				if (Time.time >= _rimProbeAt)
				{
					_rimProbeAt = Time.time + 0.7f;
					bool num2 = position.x > 26f;
					Vector3 vector3 = (num2 ? vector : vector2);
					Vector3 vector4 = (num2 ? vector2 : vector);
					_rimEntry = (IsPathReachable(vector3) ? vector3 : (IsPathReachable(vector4) ? vector4 : Vector3.zero));
				}
				if (_rimEntry == Vector3.zero)
				{
					return false;
				}
				if (flag2 && !flag3 && _rimEntry == vector && IsPathReachable(hit.position))
				{
					_targetUnreachable = false;
					_chaseDest = hit.position;
					MoveAlongNav(hit.position, speed);
					Vector3 velocity = _agent.velocity;
					velocity.y = 0f;
					if (velocity.sqrMagnitude > 0.01f)
					{
						_baseRot = Quaternion.LookRotation(velocity);
					}
					return true;
				}
				if (!(Mathf.Abs(position.y - 1.65f) <= 0.32f) || !(position.x > 19.6f) || !(position.x <= 32.4f) || !(position.z > 90.4f) || !(position.z < 92.2f))
				{
					_targetUnreachable = false;
					_chaseDest = _rimEntry;
					MoveAlongNav(_rimEntry, speed, exactJumpStage: true);
					Vector3 velocity2 = _agent.velocity;
					velocity2.y = 0f;
					if (velocity2.sqrMagnitude > 0.01f)
					{
						_baseRot = Quaternion.LookRotation(velocity2);
					}
					return true;
				}
			}
			bool flag5 = flag2 && !flag3 && position.x >= vector.x - 0.03f;
			if (position.x >= vector.x - 0.03f && flag2)
			{
				_rimEntry = new Vector3(position.x, vector.y, vector.z);
			}
			Vector3 vector5 = new Vector3(_rimEntry.x, position.y, 91.15f);
			Vector3 vector6 = (flag5 ? _rimEntry : ((!flag4) ? ((Mathf.Abs(position.x - vector5.x) > 0.03f) ? vector5 : _rimEntry) : ((!(Mathf.Abs(position.z - vector5.z) > 0.03f)) ? new Vector3((flag2 && !flag3) ? vector.x : target.x, position.y, vector5.z) : vector5)));
			vector6.y = position.y;
			Vector3 vector7 = Vector3.MoveTowards(position, vector6, Mathf.Min(speed * Time.deltaTime, 0.12f));
			_physicalLedgeUntil = Time.time + 2f;
			_rimGoal = vector6;
			if (_match != null)
			{
				IReadOnlyList<ZombieEnemy> zombies = _match.Zombies;
				Vector3 vector8 = vector6 - position;
				vector8.y = 0f;
				if (vector8.sqrMagnitude > 0.0001f)
				{
					vector8.Normalize();
				}
				for (int i = 0; i < zombies.Count; i++)
				{
					ZombieEnemy zombieEnemy = zombies[i];
					if (zombieEnemy == null || zombieEnemy == this || zombieEnemy.IsDead)
					{
						continue;
					}
					Vector3 position2 = zombieEnemy.transform.position;
					if (Mathf.Abs(position2.y - position.y) > 0.8f || position2.y < 1.45f || Mathf.Abs(position2.z - 91.15f) > 0.55f)
					{
						continue;
					}
					Vector3 lhs = position2 - position;
					float num3 = Mathf.Abs(Vector3.Dot(lhs, Vector3.Cross(Vector3.up, vector8)));
					float num4 = Vector3.Dot(lhs, vector8);
					bool num5 = num4 > 0.08f && num4 < 0.95f && num3 < 0.72f;
					bool flag6 = lhs.sqrMagnitude < 0.3025f && (num4 > 0.05f || (Mathf.Abs(num4) <= 0.05f && zombieEnemy.GetInstanceID() < GetInstanceID()));
					if (!num5 && !flag6)
					{
						continue;
					}
					Vector3 rhs = zombieEnemy._rimGoal - position2;
					rhs.y = 0f;
					if (!(rhs.sqrMagnitude > 0.04f) || !(Vector3.Dot(vector8, rhs) < 0f) || zombieEnemy.GetInstanceID() <= GetInstanceID())
					{
						if (_agent.enabled)
						{
							_agent.isStopped = true;
						}
						return true;
					}
				}
			}
			if (!BotPerception.TryFindWalkSupport(vector7, out var supported2) || Mathf.Abs(supported2.y - position.y) > 0.18f || !BotPerception.StandingMoveClear(position, supported2, 0.12f, 1.2f))
			{
				return false;
			}
			_agent.enabled = false;
			_onRim = true;
			_guardInit = false;
			_stuckTimer = 0f;
			_physicsBlockedTime = 0f;
			_physicalLedgeUntil = Time.time + 2f;
			base.transform.position = supported2;
			if ((vector7 - position).sqrMagnitude > 1E-06f)
			{
				_baseRot = Quaternion.LookRotation(vector7 - position);
			}
			if ((flag5 || !flag4) && Vector3.Distance(supported2, _rimEntry) < 0.25f)
			{
				_onRim = false;
				_rimGoal = Vector3.zero;
				_rimProbeAt = 0f;
				_navRetryTimer = 0f;
				_agent.enabled = true;
				if (NavMesh.SamplePosition(supported2, out var hit2, 0.9f, _agent.areaMask) && _agent.Warp(hit2.position))
				{
					_guardInit = false;
				}
				else if (!_agent.Warp(supported2))
				{
					_agent.enabled = false;
				}
				if (flag5 && _agent.enabled)
				{
					MoveAlongNav(hit.position, speed);
				}
			}
			return true;
		}

		private bool TryResolveCorridorEntry(Vector3 targetPos, out Vector3 entry)
		{
			entry = Vector3.zero;
			if (IsPlayerProxy || _agent == null || !_agent.enabled || !_agent.isOnNavMesh || !MapNavMeshBaker.IsReady)
			{
				_corridorDirect = false;
				return false;
			}
			if (SceneManager.Instance?.CurrentSceneName != "Dawn_Dust")
			{
				return false;
			}
			_corridorProbeTimer -= Time.deltaTime;
			if (_corridorProbeTimer > 0f)
			{
				entry = _corridorEntry;
				if (_corridorMode)
				{
					return entry != Vector3.zero;
				}
				return false;
			}
			_corridorProbeTimer = 0.5f + UnityEngine.Random.Range(0f, 0.08f);
			_corridorDirect = TryGetCorridorAxis(targetPos, out var _) && IsPathReachable(targetPos);
			if (_corridorDirect)
			{
				_corridorEntry = Vector3.zero;
				_corridorMode = false;
				return false;
			}
			if (Time.time < _corridorCacheUntil && Vector3.Distance(_corridorCacheTarget, targetPos) < 2.5f)
			{
				_corridorEntry = _corridorCacheEntry;
			}
			else
			{
				if (_corridorTokenHolder != null && Vector3.Distance(_corridorCacheTarget, targetPos) >= 2.5f)
				{
					_corridorTokenHolder = null;
				}
				_corridorEntry = FindDustCorridorEntry(targetPos);
				_corridorCacheTarget = targetPos;
				_corridorCacheEntry = _corridorEntry;
				_corridorCacheUntil = Time.time + 2f;
			}
			_corridorMode = _corridorEntry != Vector3.zero;
			entry = _corridorEntry;
			return _corridorMode;
		}

		private bool TryGetCorridorAxis(Vector3 target, out Vector3 axis)
		{
			axis = Vector3.zero;
			Vector3 vector = base.transform.position - target;
			vector.y = 0f;
			if (vector.sqrMagnitude > 0.25f)
			{
				vector.Normalize();
			}
			else
			{
				vector = Vector3.right;
			}
			Vector3 normalized = new Vector3(vector.z, 0f, 0f - vector.x).normalized;
			Vector3[] array = new Vector3[4]
			{
				vector,
				normalized,
				Vector3.right,
				Vector3.forward
			};
			for (int i = 0; i < array.Length; i++)
			{
				Vector3 vector2 = array[i];
				if (vector2.sqrMagnitude < 0.5f)
				{
					continue;
				}
				Vector3 normalized2 = Vector3.Cross(vector2, Vector3.up).normalized;
				if (!(normalized2.sqrMagnitude < 0.5f))
				{
					bool num = CorridorSideBlocked(target, normalized2);
					bool flag = CorridorSideBlocked(target, -normalized2);
					bool flag2 = CorridorSideBlocked(target, vector2, 4.5f);
					bool flag3 = CorridorSideBlocked(target, -vector2, 4.5f);
					if (num && flag && (!flag2 || !flag3))
					{
						axis = vector2;
						return true;
					}
				}
			}
			return false;
		}

		private static bool CorridorSideBlocked(Vector3 ground, Vector3 dir, float dist = 3.2f)
		{
			for (int i = 0; i < 2; i++)
			{
				Vector3 origin = ground + Vector3.up * ((i == 0) ? 0.6f : 1.4f);
				int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
				int num = Physics.RaycastNonAlloc(origin, dir, _corridorHits, dist, layerMask, QueryTriggerInteraction.Ignore);
				for (int j = 0; j < num; j++)
				{
					RaycastHit raycastHit = _corridorHits[j];
					if (!(raycastHit.collider == null) && !BotPerception.IsCharacterCollider(raycastHit.collider) && Vector3.Dot(raycastHit.normal, -dir) > 0.3f)
					{
						return true;
					}
				}
			}
			return false;
		}

		private Vector3 FindDustCorridorEntry(Vector3 targetPos)
		{
			if (!NavMesh.SamplePosition(targetPos, out var hit, 1.5f, -1))
			{
				return Vector3.zero;
			}
			Vector3 position = hit.position;
			if (!TryGetCorridorAxis(position, out var axis))
			{
				return Vector3.zero;
			}
			Vector3 normalized = Vector3.Cross(axis, Vector3.up).normalized;
			Vector3 lhs = base.transform.position - position;
			lhs.y = 0f;
			float num = ((Vector3.Dot(lhs, axis) >= 0f) ? 1f : (-1f));
			float[] array = new float[6] { 4f, 6f, 9f, 12f, 16f, 22f };
			for (int i = 0; i < array.Length; i++)
			{
				for (int j = 0; j < 2; j++)
				{
					float num2 = ((j == 0) ? num : (0f - num));
					if (WalkableNear(position + axis * num2 * array[i], position.y, out var pos, 1.2f) && !(pos.y < position.y - 0.35f) && (!CorridorSideBlocked(pos, normalized) || !CorridorSideBlocked(pos, -normalized)) && IsPathReachable(pos))
					{
						return pos;
					}
				}
			}
			return Vector3.zero;
		}

		private static bool WalkableNear(Vector3 p, float refY)
		{
			Vector3 pos;
			return WalkableNear(p, refY, out pos, 0.9f);
		}

		private static bool WalkableNear(Vector3 p, float refY, out Vector3 pos, float yTolerance)
		{
			pos = Vector3.zero;
			if (!NavMesh.SamplePosition(p, out var hit, 1f, -1))
			{
				return false;
			}
			if (Mathf.Abs(hit.position.y - refY) > yTolerance)
			{
				return false;
			}
			pos = hit.position;
			return true;
		}

		private Vector3 CorridorQueueOffset()
		{
			float f = _siegeOrbitAngle * (MathF.PI / 180f);
			return new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f)) * 0.9f;
		}

		private bool TryRecoverNearChase(Vector3 target)
		{
			if (_body == null || _isHound || Time.time < _nextHeightShortcut || _agent == null || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink || _agent.pathPending)
			{
				return false;
			}
			Vector3 position = base.transform.position;
			Vector3 vector = target - position;
			float y = vector.y;
			vector.y = 0f;
			float magnitude = vector.magnitude;
			if (magnitude < 0.25f || magnitude > 4f || Mathf.Abs(y) > 1.2f)
			{
				return false;
			}
			if (_agent.hasPath && _agent.pathStatus != NavMeshPathStatus.PathInvalid && _agent.remainingDistance > _agent.stoppingDistance + 0.2f && _physicsBlockedTime < 0.15f)
			{
				return false;
			}
			_nextHeightShortcut = Time.time + 0.35f;
			vector /= magnitude;
			if (y > 0.15f && TryHopLowObstacle(target))
			{
				return true;
			}
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			if (!NavMesh.SamplePosition(target - vector * 0.35f, out var hit, 0.65f, filter) || !BotPerception.TryFindWalkSupport(hit.position, out var supported) || Mathf.Abs(supported.y - target.y) > 0.35f || FlatDistance(supported, target) >= magnitude - 0.2f || (Mathf.Abs(supported.y - position.y) < 0.25f && BotPerception.StandingMoveClear(position, supported, ChaseBodyRadius, ChaseBodyHeight) && !NavMesh.Raycast(position, hit.position, out var _, filter)) || !HopArcClear(position, supported, HopArcFor(supported.y - position.y)))
			{
				return false;
			}
			StartHop(position, supported, supported.y - position.y);
			_usedAirJump = true;
			_baseRot = Quaternion.LookRotation(vector);
			return true;
		}

		private bool TryDirectHeightShortcut(Vector3 target)
		{
			if (_body == null || _isHound || _agent == null || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink || Time.time < _verticalHopTimer || Time.time < _nextHeightShortcut)
			{
				return false;
			}
			Vector3 position = base.transform.position;
			Vector3 vector = target - position;
			float y = vector.y;
			vector.y = 0f;
			float magnitude = vector.magnitude;
			if (magnitude < 0.8f || magnitude > 8f)
			{
				return false;
			}
			_nextHeightShortcut = Time.time + 0.25f;
			vector /= magnitude;
			bool flag = y > 0f;
			float num = 3.5f;
			bool flag2 = flag && _prog != null && _prog.HasDoubleJump;
			float num2 = num + (flag2 ? JumpHeight : 0f);
			float num3 = JumpHeight + 1.5f;
			float[] heightShortcutOffsets = HeightShortcutOffsets;
			foreach (float num4 in heightShortcutOffsets)
			{
				if (num4 > magnitude + 0.55f)
				{
					break;
				}
				Vector3 sourcePosition = position + vector * num4;
				sourcePosition.y = target.y;
				if (!NavMesh.SamplePosition(sourcePosition, out var hit, 0.65f, _agent.areaMask) || !BotPerception.TryFindWalkSupport(hit.position, out var supported) || Mathf.Abs(supported.y - hit.position.y) > 0.3f || FlatDistance(supported, target) >= magnitude - 0.5f)
				{
					continue;
				}
				float num5 = supported.y - position.y;
				if (((!flag) ? (num5 > -0.55f || num5 < 0f - num3) : (num5 < 1f || num5 > num2)) || Mathf.Abs(supported.y - target.y) > Mathf.Abs(y) - 0.3f)
				{
					continue;
				}
				if (flag2 && num5 > num)
				{
					Vector3 vector2 = Vector3.Lerp(position, supported, 0.3f);
					vector2.y = position.y + num;
					if (!HopArcClear(position, vector2, HopArcFor(num)) || !HopArcClear(vector2, supported, HopArcFor(supported.y - vector2.y)))
					{
						continue;
					}
					_pendingLeap = true;
					_pendingLeapLanding = supported;
					_pendingLeapRise = supported.y - vector2.y;
					StartHop(position, vector2, num);
				}
				else
				{
					if (!HopArcClear(position, supported, HopArcFor(num5)))
					{
						continue;
					}
					StartHop(position, supported, num5);
				}
				_usedAirJump = true;
				_baseRot = Quaternion.LookRotation(vector);
				_verticalHopTimer = Time.time + 1.2f;
				_verticalProbeTimer = 0f;
				return true;
			}
			return false;
		}

		private bool TryDropIntoCorridor(Vector3 targetPos)
		{
			float num = base.transform.position.y - targetPos.y;
			if (num <= 0.55f || num > JumpHeight + 1.5f)
			{
				return false;
			}
			if (Time.time < _verticalHopTimer)
			{
				return false;
			}
			Vector3 vector = targetPos - base.transform.position;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.04f)
			{
				vector = _baseRot * Vector3.forward;
			}
			vector.Normalize();
			float[] array = new float[5] { 1.5f, 2.5f, 4f, 6f, 9f };
			for (int i = 0; i < array.Length; i++)
			{
				if (NavMesh.SamplePosition(base.transform.position + vector * array[i], out var hit, 1.2f, -1))
				{
					Vector3 position = hit.position;
					float num2 = base.transform.position.y - position.y;
					if (!(num2 < 0.55f) && !(num2 > JumpHeight + 1.5f) && HopArcClear(base.transform.position, position, HopArcFor(num2)))
					{
						_verticalHopTimer = Time.time + 1.2f;
						WarpHop(position, 0f - num2);
						VLog($"跳入窄路 drop={num2:0.0} landing={position:F1}");
						return true;
					}
				}
			}
			return false;
		}

		private bool TryDropToLowerGround(Vector3 target)
		{
			if (_body == null || _isHound || Time.time < _nextDropTry || Time.time < _justClimbedUntil || _hopTime > 0f || _pendingLeap || Time.time < _stackBaseUntil)
			{
				return false;
			}
			if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
			{
				return false;
			}
			_nextDropTry = Time.time + 0.6f;
			Vector3 position = base.transform.position;
			Vector3 vector = target - position;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.04f)
			{
				vector = _baseRot * Vector3.forward;
			}
			vector.Normalize();
			float num = Mathf.Max(JumpHeight + 1.5f, 8f);
			float[] array = new float[6] { 1.4f, 2.2f, 3.2f, 4.5f, 6.5f, 9f };
			float[] array2 = new float[10] { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f, 180f };
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			for (int i = 0; i < array2.Length; i++)
			{
				Vector3 vector2 = Quaternion.AngleAxis(array2[i], Vector3.up) * vector;
				for (int j = 0; j < array.Length; j++)
				{
					Vector3 vector3 = position + vector2 * array[j];
					Vector3 vector4;
					if (NavMesh.SamplePosition(vector3, out var hit, 1f, -1) && Mathf.Abs(hit.position.x - vector3.x) + Mathf.Abs(hit.position.z - vector3.z) < 2f)
					{
						vector4 = hit.position;
					}
					else
					{
						if (!Physics.Raycast(vector3 + Vector3.up * 0.5f, Vector3.down, out var hitInfo, num + 1f, layerMask, QueryTriggerInteraction.Ignore) || !(hitInfo.normal.y > 0.65f))
						{
							continue;
						}
						vector4 = hitInfo.point;
					}
					float num2 = position.y - vector4.y;
					if (!(num2 < 0.55f) && !(num2 > num) && !(FlatDistance(position, vector4) < 1f) && BotPerception.TryFindWalkSupport(vector4, out var supported))
					{
						vector4 = supported;
						if (DropArcClear(position, vector4))
						{
							_verticalHopTimer = Time.time + 1.2f;
							WarpHop(vector4, 0f - num2);
							VLog($"高处跳下 drop={num2:0.0} landing={vector4:F1} 目标={target:F1}");
							return true;
						}
					}
				}
			}
			return false;
		}

		private static bool DropArcClear(Vector3 from, Vector3 to)
		{
			return BotPerception.DropArcClear(from, to);
		}

		private bool TryDropDownChase(Vector3 targetPos)
		{
			if (_body == null || _isHound || _hopTime > 0f || _pendingLeap || Time.time < _verticalHopTimer || Time.time < _nextDropChaseTry || Time.time < _staggerUntil || Time.time < _stackBaseUntil || IsPlayerProxy)
			{
				return false;
			}
			Vector3 position = base.transform.position;
			float num = position.y - targetPos.y;
			if (num <= 1.2f)
			{
				return false;
			}
			_nextDropChaseTry = Time.time + 0.35f;
			float num2 = Mathf.Max(JumpHeight + 1.5f, 8f);
			if (num > num2 + 2.5f)
			{
				return false;
			}
			bool flag = Time.time < _physicalLedgeUntil;
			if (!BotPerception.TryFindDropLanding(position, targetPos, 0.55f, num2, 9f, flag ? 0.12f : ChaseBodyRadius, flag ? 1.2f : ChaseBodyHeight, out var landing, out var drop))
			{
				return false;
			}
			_verticalHopTimer = Time.time + 1.2f;
			WarpHop(landing, 0f - drop);
			VLog($"高台跳下追击 drop={drop:0.0} landing={landing:F1} 目标={targetPos:F1}");
			return true;
		}

		private bool TryCorridorStackLeap(Vector3 targetPos, Vector3 dir, float feetY)
		{
			if (_match == null || Time.time < _stackTryTimer)
			{
				return false;
			}
			IReadOnlyList<ZombieEnemy> zombies = _match.Zombies;
			for (int i = 0; i < zombies.Count; i++)
			{
				ZombieEnemy zombieEnemy = zombies[i];
				if (!(zombieEnemy == null) && !(zombieEnemy == this) && !zombieEnemy.IsDead && Vector3.Distance(base.transform.position, zombieEnemy.transform.position) <= 2.4f)
				{
					zombieEnemy._targetUnreachable = true;
				}
			}
			bool targetUnreachable = _targetUnreachable;
			_targetUnreachable = true;
			bool result = TryStackLeap(targetPos, dir, feetY);
			_targetUnreachable = targetUnreachable;
			return result;
		}

		private bool HandleVerticalChase(Vector3 targetPos, float speed)
		{
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || !MapNavMeshBaker.IsReady)
			{
				return false;
			}
			_verticalProbeTimer -= Time.deltaTime;
			if (_verticalProbeTimer <= 0f)
			{
				_verticalProbeTimer = 0.5f + UnityEngine.Random.Range(0f, 0.15f);
				if (IsPathReachable(targetPos))
				{
					_targetUnreachable = false;
					_verticalApproach = Vector3.zero;
					_verticalApproachIsJumpStage = false;
					VLog($"可达 dy={targetPos.y - base.transform.position.y:0.0} → 走常规路径");
					return false;
				}
				_targetUnreachable = true;
				float num = HorizontalDistanceTo(_verticalApproach);
				if (!(_verticalApproach != Vector3.zero) || (!(num > 1.2f) && (!_verticalApproachIsJumpStage || !(num <= 2.4f))) || !(FlatDistance(_verticalApproach, targetPos) <= (_verticalApproachIsJumpStage ? 4f : 12f)))
				{
					if (Time.time >= _jumpStageRetryAt && TryFindPartialPathJumpStage(targetPos, out var stage))
					{
						_verticalApproach = stage;
						_verticalApproachIsJumpStage = true;
						VLog($"路径末段跳跃 起跳点={stage:F1} dy={targetPos.y - stage.y:0.0} 目标={targetPos:F1}");
					}
					else
					{
						_verticalApproachIsJumpStage = false;
						_verticalApproach = PickVerticalApproach(targetPos);
						VLog($"不可达 dy={targetPos.y - base.transform.position.y:0.0} 接近点={_verticalApproach}");
					}
				}
			}
			if (!_targetUnreachable)
			{
				return false;
			}
			if (Time.time < _justClimbedUntil)
			{
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = true;
				}
				bool flag = false;
				if (_hopTime <= 0f && Time.time >= _verticalHopTimer)
				{
					flag = true;
					if (TryClimbToTarget(targetPos))
					{
						_verticalProbeTimer = 0f;
						_justClimbedUntil = Time.time + 2.5f;
						_verticalHopTimer = Time.time;
						_wallFailCount = 0;
						_wallWaitUntil = 0f;
						return true;
					}
				}
				if (!flag || _hopTime > 0f)
				{
					return true;
				}
				_justClimbedUntil = 0f;
			}
			if (Time.time < _wallWaitUntil)
			{
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = true;
				}
				return true;
			}
			if (!_verticalApproachIsJumpStage && TryDirectHeightShortcut(targetPos))
			{
				return true;
			}
			Vector3 vector = (_chaseDest = ((_verticalApproach != Vector3.zero) ? _verticalApproach : targetPos));
			bool verticalApproachIsJumpStage = _verticalApproachIsJumpStage;
			float num2 = (verticalApproachIsJumpStage ? 0.25f : 1.6f);
			if (verticalApproachIsJumpStage && Vector3.Distance(base.transform.position, vector) <= num2)
			{
				_agent.isStopped = true;
			}
			else
			{
				MoveAlongNav(vector, speed, verticalApproachIsJumpStage);
			}
			if (_agent != null && _agent.enabled)
			{
				Vector3 velocity = _agent.velocity;
				velocity.y = 0f;
				if (velocity.sqrMagnitude > 0.01f)
				{
					_baseRot = Quaternion.LookRotation(velocity.normalized);
				}
			}
			if (_verticalApproach != Vector3.zero && (verticalApproachIsJumpStage ? Vector3.Distance(base.transform.position, vector) : HorizontalDistanceTo(vector)) > num2)
			{
				_verticalProgressTimer += Time.deltaTime;
				if (_verticalProgressTimer >= 1.5f)
				{
					if (Vector3.Distance(base.transform.position, _verticalLastPos) < 0.4f)
					{
						_verticalApproach = NextSiegeOrbitPoint(targetPos);
						_verticalApproachIsJumpStage = false;
						if (verticalApproachIsJumpStage)
						{
							_jumpStageRetryAt = Time.time + 2f;
						}
						_verticalProgressTimer = 0f;
						_verticalLastPos = base.transform.position;
						return true;
					}
					_verticalProgressTimer = 0f;
					_verticalLastPos = base.transform.position;
				}
			}
			else
			{
				_verticalProgressTimer = 0f;
				_verticalLastPos = base.transform.position;
			}
			if (((_verticalApproach != Vector3.zero) ? ((verticalApproachIsJumpStage ? Vector3.Distance(base.transform.position, vector) : HorizontalDistanceTo(vector)) <= num2) : (HorizontalDistanceTo(targetPos) <= 6f)) && Time.time >= _verticalHopTimer)
			{
				_verticalHopTimer = Time.time + 1.2f;
				if (TryClimbToTarget(targetPos))
				{
					_verticalProbeTimer = 0f;
					_justClimbedUntil = Time.time + 2.5f;
					_verticalHopTimer = Time.time;
					_wallFailCount = 0;
					_wallWaitUntil = 0f;
					return true;
				}
				if (verticalApproachIsJumpStage)
				{
					_jumpStageRetryAt = Time.time + 2f;
					_verticalApproach = NextSiegeOrbitPoint(targetPos);
					_verticalApproachIsJumpStage = false;
					return true;
				}
				_wallFailCount++;
				VLog($"攀爬失败#{_wallFailCount} pos={base.transform.position} 接近点={_verticalApproach} 目标={targetPos}");
				if (_wallFailCount >= 3)
				{
					_wallFailCount = 0;
					_wallWaitUntil = 0f;
					_verticalApproach = NextSiegeOrbitPoint(targetPos);
					_verticalApproachIsJumpStage = false;
				}
				else
				{
					_wallWaitUntil = Time.time + 1.2f;
				}
			}
			return true;
		}

		private bool IsPathReachable(Vector3 targetPos)
		{
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			{
				return true;
			}
			if (_verticalPath == null)
			{
				_verticalPath = new NavMeshPath();
			}
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			if (!NavMesh.SamplePosition(targetPos, out var hit, 0.8f, filter) || Mathf.Abs(hit.position.y - targetPos.y) > 0.55f)
			{
				_verticalPath = new NavMeshPath();
				return false;
			}
			if (!_agent.CalculatePath(hit.position, _verticalPath))
			{
				_verticalPath.ClearCorners();
				return false;
			}
			if (_verticalPath.status != 0)
			{
				return false;
			}
			int num = _verticalPath.corners.Length;
			if (num == 0)
			{
				return false;
			}
			return Vector3.Distance(_verticalPath.corners[num - 1], targetPos) <= 1.2f;
		}

		private bool TryFindPartialPathJumpStage(Vector3 targetPos, out Vector3 stage)
		{
			stage = Vector3.zero;
			if (_verticalPath == null || _verticalPath.status != NavMeshPathStatus.PathPartial)
			{
				return false;
			}
			int num = _verticalPath.corners.Length;
			if (num == 0)
			{
				return false;
			}
			Vector3 vector = _verticalPath.corners[num - 1];
			float num2 = FlatDistance(vector, targetPos);
			if (num2 < 0.5f || num2 > 6.5f)
			{
				return false;
			}
			float num3 = targetPos.y - vector.y;
			if (num3 < 1f)
			{
				return false;
			}
			bool skillLeap;
			float maxClimbRise = GetMaxClimbRise(out skillLeap);
			if (num3 > maxClimbRise + 0.8f)
			{
				return false;
			}
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			if (_stagePath == null)
			{
				_stagePath = new NavMeshPath();
			}
			float num4 = float.MaxValue;
			bool flag = false;
			for (int i = 0; i <= 5; i++)
			{
				if (flag)
				{
					break;
				}
				float num5 = ((i == 0) ? 0f : ((float)i * 0.8f));
				int num6 = ((i == 0) ? 1 : 8);
				for (int j = 0; j < num6; j++)
				{
					float f = (float)j * (MathF.PI * 2f / (float)num6);
					if (!NavMesh.SamplePosition(vector + new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f)) * num5, out var hit, 0.8f, filter))
					{
						continue;
					}
					Vector3 position = hit.position;
					if (Mathf.Abs(position.y - vector.y) > 0.6f || !_agent.CalculatePath(position, _stagePath) || _stagePath.status != 0)
					{
						continue;
					}
					Vector3 dir = targetPos - position;
					dir.y = 0f;
					if (dir.sqrMagnitude < 0.04f)
					{
						continue;
					}
					dir.Normalize();
					if (TryFindClearClimbLanding(position, dir, targetPos, maxClimbRise, out var landing, out var _, out skillLeap))
					{
						float num7 = num5 + Vector3.Distance(landing, targetPos) * 0.1f;
						if (num7 < num4)
						{
							num4 = num7;
							stage = position;
							flag = true;
						}
					}
				}
			}
			return flag;
		}

		private float GetMaxClimbRise(out bool skillLeap)
		{
			float num = ((_prog != null) ? _prog.GetJumpBoost() : 1f);
			skillLeap = num > 1.01f;
			if (!skillLeap)
			{
				return 3.5f;
			}
			return Mathf.Min(7f, 3.5f * num);
		}

		private bool TryFindClimbLanding(Vector3 from, Vector3 dir, Vector3 targetPos, float maxRise, out Vector3 landing, out float rise, out bool physicalLedge)
		{
			physicalLedge = false;
			if (BotPerception.TryFindLedgeCrossing(from, dir, maxRise, out landing, out rise, maxRise + 0.5f, 1f) && Vector3.Distance(landing, targetPos) <= 3.5f)
			{
				return true;
			}
			physicalLedge = BotPerception.TryFindPhysicalLedgeLanding(from, dir, maxRise, 1f, targetPos, out landing, out rise);
			return physicalLedge;
		}

		private bool TryFindClearClimbLanding(Vector3 from, Vector3 dir, Vector3 targetPos, float maxRise, out Vector3 landing, out float rise, out bool physicalLedge)
		{
			landing = from;
			rise = 0f;
			physicalLedge = false;
			float[] array = new float[9] { 0f, 12f, -12f, 24f, -24f, 36f, -36f, 48f, -48f };
			float num = float.MaxValue;
			bool result = false;
			for (int i = 0; i < array.Length; i++)
			{
				Vector3 dir2 = Quaternion.AngleAxis(array[i], Vector3.up) * dir;
				if (BotPerception.TryFindLedgeCrossing(from, dir2, maxRise, out var landing2, out var rise2, maxRise + 0.5f, 1f) && landing2.y - from.y >= 1f && Vector3.Distance(landing2, targetPos) <= 3.5f && HopArcClear(from, landing2, HopArcFor(landing2.y - from.y)))
				{
					float num2 = Vector3.Distance(landing2, targetPos) + Mathf.Abs(array[i]) * 0.02f;
					if (num2 < num)
					{
						num = num2;
						landing = landing2;
						rise = landing2.y - from.y;
						physicalLedge = false;
						result = true;
					}
				}
				if (BotPerception.TryFindPhysicalLedgeLanding(from, dir2, maxRise, 1f, targetPos, out landing2, out rise2) && landing2.y - from.y >= 1f && Vector3.Distance(landing2, targetPos) <= 3.5f && HopArcClear(from, landing2, HopArcFor(landing2.y - from.y), 0.18f))
				{
					float num3 = Vector3.Distance(landing2, targetPos) + Mathf.Abs(array[i]) * 0.02f;
					if (num3 < num)
					{
						num = num3;
						landing = landing2;
						rise = landing2.y - from.y;
						physicalLedge = true;
						result = true;
					}
				}
			}
			return result;
		}

		private Vector3 PickVerticalApproach(Vector3 targetPos)
		{
			IReadOnlyList<Vector3> points = BioZClimbPoints.Points;
			Vector3 vector = Vector3.zero;
			float num = float.MaxValue;
			for (int i = 0; i < points.Count; i++)
			{
				Vector3 vector2 = points[i];
				float num2 = HorizontalDistanceTo(vector2);
				if (num2 > 30f)
				{
					continue;
				}
				float num3 = FlatDistance(vector2, targetPos);
				if (!(num3 > 8f) && IsPathReachable(vector2))
				{
					float num4 = num3 + num2 * 0.25f;
					if (num4 < num)
					{
						num = num4;
						vector = vector2;
					}
				}
			}
			if (vector != Vector3.zero)
			{
				return vector;
			}
			bool skillLeap;
			float maxClimbRise = GetMaxClimbRise(out skillLeap);
			Vector3 sourcePosition = targetPos;
			sourcePosition.y = base.transform.position.y;
			Vector3 vector3 = Vector3.zero;
			if (NavMesh.SamplePosition(sourcePosition, out var hit, 6f, -1) && Mathf.Abs(hit.position.y - base.transform.position.y) <= 1.5f && IsPathReachable(hit.position))
			{
				vector3 = hit.position;
			}
			if (vector3 != Vector3.zero && CanClimbFrom(vector3, targetPos, maxClimbRise))
			{
				_sharedSiegePoint = vector3;
				_sharedSiegeTarget = targetPos;
				_sharedSiegeUntil = Time.time + 2f;
				return vector3;
			}
			if (_sharedSiegePoint != Vector3.zero && Time.time < _sharedSiegeUntil && FlatDistance(_sharedSiegeTarget, targetPos) < 3f && CanClimbFrom(_sharedSiegePoint, targetPos, maxClimbRise))
			{
				return _sharedSiegePoint;
			}
			int num5 = 0;
			Vector3[] ringCandidates = _ringCandidates;
			float[] ringDistances = _ringDistances;
			for (int j = 0; j < 8; j++)
			{
				float angRad = (float)j * (MathF.PI / 4f);
				Vector3 vector4 = SampleRingGround(targetPos, angRad);
				if (!(vector4 == Vector3.zero))
				{
					ringCandidates[num5] = vector4;
					ringDistances[num5] = FlatDistance(vector4, targetPos);
					num5++;
				}
			}
			for (int k = 1; k < num5; k++)
			{
				Vector3 vector5 = ringCandidates[k];
				float num6 = ringDistances[k];
				int num7 = k - 1;
				while (num7 >= 0 && ringDistances[num7] > num6)
				{
					ringCandidates[num7 + 1] = ringCandidates[num7];
					ringDistances[num7 + 1] = ringDistances[num7];
					num7--;
				}
				ringCandidates[num7 + 1] = vector5;
				ringDistances[num7 + 1] = num6;
			}
			Vector3 vector6 = Vector3.zero;
			float num8 = float.MaxValue;
			for (int l = 0; l < num5 && !(ringDistances[l] > 8f); l++)
			{
				Vector3 vector7 = ringCandidates[l];
				if (CanClimbFrom(vector7, targetPos, maxClimbRise))
				{
					float num9 = ringDistances[l] + HorizontalDistanceTo(vector7) * 0.25f;
					if (num9 < num8)
					{
						num8 = num9;
						vector6 = vector7;
					}
				}
			}
			if (vector6 != Vector3.zero)
			{
				_sharedSiegePoint = vector6;
				_sharedSiegeTarget = targetPos;
				_sharedSiegeUntil = Time.time + 2f;
				return vector6;
			}
			if (vector3 != Vector3.zero)
			{
				_sharedSiegePoint = vector3;
				_sharedSiegeTarget = targetPos;
				_sharedSiegeUntil = Time.time + 2f;
				return vector3;
			}
			if (num5 > 0)
			{
				Vector3 result = (_sharedSiegePoint = ringCandidates[0]);
				_sharedSiegeTarget = targetPos;
				_sharedSiegeUntil = Time.time + 2f;
				return result;
			}
			return Vector3.zero;
		}

		private bool CanClimbFrom(Vector3 feet, Vector3 targetPos, float maxRise)
		{
			Vector3 dir = targetPos - feet;
			dir.y = 0f;
			if (dir.sqrMagnitude < 0.04f)
			{
				return false;
			}
			dir.Normalize();
			Vector3 landing;
			float rise;
			bool flag = BotPerception.TryFindLedgeCrossing(feet, dir, maxRise, out landing, out rise, maxRise + 0.5f, 1f);
			bool flag2 = false;
			if (!flag)
			{
				flag = BotPerception.TryFindPhysicalLedgeLanding(feet, dir, maxRise, 1f, targetPos, out landing, out rise);
				flag2 = true;
			}
			if (!flag)
			{
				return false;
			}
			float num = landing.y - feet.y;
			if (num < 1f)
			{
				return false;
			}
			if (!HopArcClear(feet, landing, HopArcFor(num), flag2 ? 0.18f : (-1f)))
			{
				return false;
			}
			return FlatDistance(landing, targetPos) + 0.5f < FlatDistance(feet, targetPos);
		}

		private Vector3 SampleRingGround(Vector3 targetPos, float angRad)
		{
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			Vector3 vector = new Vector3(Mathf.Cos(angRad), 0f, Mathf.Sin(angRad));
			float[] roofSiegeRingRadii = BioZConfig.RoofSiegeRingRadii;
			float y = base.transform.position.y;
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			for (int i = 0; i < roofSiegeRingRadii.Length; i++)
			{
				Vector3 sourcePosition = targetPos + vector * roofSiegeRingRadii[i];
				sourcePosition.y = y;
				if (!NavMesh.SamplePosition(sourcePosition, out var hit, 4f, filter) || hit.position.y > y + 1.2f || hit.position.y < y - 2.5f)
				{
					continue;
				}
				Vector3 position = hit.position;
				Vector3 vector2 = targetPos - position;
				vector2.y = 0f;
				float magnitude = vector2.magnitude;
				if (magnitude > 2f)
				{
					Vector3 vector3 = vector2 / magnitude;
					if (Physics.Raycast(position + Vector3.up * 1f, vector3, out var hitInfo, magnitude, layerMask, QueryTriggerInteraction.Ignore) && Vector3.Dot(hitInfo.normal, -vector3) > 0.5f)
					{
						Vector3 sourcePosition2 = hitInfo.point - vector3 * 1.6f;
						sourcePosition2.y = y;
						if (NavMesh.SamplePosition(sourcePosition2, out var hit2, 2f, filter) && Mathf.Abs(hit2.position.y - y) <= 1.2f)
						{
							position = hit2.position;
						}
					}
				}
				if (!Physics.Raycast(position + Vector3.up * 0.5f, Vector3.up, out var _, 1.2f, layerMask, QueryTriggerInteraction.Ignore) && IsPathReachable(position))
				{
					return position;
				}
			}
			return Vector3.zero;
		}

		private Vector3 NextSiegeOrbitPoint(Vector3 targetPos)
		{
			_siegeOrbitAngle += UnityEngine.Random.Range(50f, 80f);
			for (int i = 0; i < 4; i++)
			{
				float angRad = (_siegeOrbitAngle + (float)i * 90f) * (MathF.PI / 180f);
				Vector3 vector = SampleRingGround(targetPos, angRad);
				if (vector != Vector3.zero)
				{
					return vector;
				}
			}
			return Vector3.zero;
		}

		private bool TryClimbToTarget(Vector3 targetPos)
		{
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			{
				return false;
			}
			Vector3 dir = targetPos - base.transform.position;
			dir.y = 0f;
			if (dir.sqrMagnitude < 0.04f)
			{
				dir = _baseRot * Vector3.forward;
			}
			else
			{
				dir.Normalize();
			}
			float y = base.transform.position.y;
			float num = ((_prog != null) ? _prog.GetJumpBoost() : 1f);
			bool flag = num > 1.01f;
			float num2 = (flag ? Mathf.Min(7f, 3.5f * num) : 3.5f);
			if ((_verticalApproachIsJumpStage || _targetUnreachable) && TryFindClearClimbLanding(base.transform.position, dir, targetPos, num2, out var landing, out var _, out var _))
			{
				float rise2 = Mathf.Max(0.5f, landing.y - y);
				WarpHop(landing, rise2);
				VLog($"路径末段攀爬成功 rise={landing.y - y:0.0} landing={landing}");
				_verticalApproachIsJumpStage = false;
				if (flag)
				{
					_verticalHopTimer = Time.time + 4f;
				}
				return true;
			}
			Vector3 landing2;
			float rise3;
			bool flag2 = BotPerception.TryFindLedgeCrossing(base.transform.position, dir, num2, out landing2, out rise3, num2 + 0.5f, 1f);
			bool flag3 = false;
			if (!flag2)
			{
				flag3 = BotPerception.TryFindPhysicalLedgeLanding(base.transform.position, dir, num2, 1f, targetPos, out landing2, out rise3);
				flag2 = flag3;
			}
			if (flag2 && landing2.y - y >= 1f)
			{
				float rise4 = Mathf.Max(0.5f, landing2.y - y);
				float arc = HopArcFor(rise4);
				if (HopArcClear(base.transform.position, landing2, arc, flag3 ? 0.18f : (-1f)))
				{
					WarpHop(landing2, rise4);
					VLog($"攀爬成功 rise={landing2.y - y:0.0} skillLeap={flag} landing={landing2}");
					if (flag)
					{
						_verticalHopTimer = Time.time + 4f;
					}
					return true;
				}
				VLog($"弧线受阻 landing={landing2}");
			}
			if (Time.time >= _stackTryTimer && TryStackLeap(targetPos, dir, y))
			{
				return true;
			}
			if (BioZClimbPoints.Nearest(base.transform.position, 2.2f).HasValue)
			{
				TryStackAtClimbPoint();
				if (BotPerception.FindVaultPoint(base.transform.position, targetPos, out var vault) && vault.y - y >= -0.5f)
				{
					float rise5 = Mathf.Max(0.5f, vault.y - y);
					if (HopArcClear(base.transform.position, vault, HopArcFor(rise5)))
					{
						WarpHop(vault, rise5);
						return true;
					}
				}
			}
			return false;
		}

		private bool TryStackLeap(Vector3 targetPos, Vector3 dir, float feetY)
		{
			if (_match == null)
			{
				return false;
			}
			IReadOnlyList<ZombieEnemy> zombies = _match.Zombies;
			int num = 0;
			float num2 = base.transform.position.y;
			Vector3 position = base.transform.position;
			int instanceID = GetInstanceID();
			for (int i = 0; i < zombies.Count; i++)
			{
				if (num >= 2)
				{
					break;
				}
				ZombieEnemy zombieEnemy = zombies[i];
				if (!(zombieEnemy == null) && !(zombieEnemy == this) && !zombieEnemy.IsDead && !zombieEnemy.IsPlayerProxy && zombieEnemy._targetUnreachable && !(zombieEnemy._hopTime > 0f) && zombieEnemy.GetInstanceID() <= instanceID && !(Time.time < zombieEnemy._stackBaseUntil) && !(Vector3.Distance(base.transform.position, zombieEnemy.transform.position) > 2.4f))
				{
					zombieEnemy.BraceAsStackBase();
					if (num == 0)
					{
						position = zombieEnemy.transform.position;
					}
					num++;
					num2 = Mathf.Max(num2, zombieEnemy.transform.position.y + 1.8f * (float)num);
				}
			}
			if (num == 0)
			{
				return false;
			}
			_stackTryTimer = Time.time + 1.5f;
			float num3 = 3.5f;
			float num4 = ((_prog != null) ? _prog.GetJumpBoost() : 1f);
			if (num4 > 1.01f)
			{
				num3 = Mathf.Min(7f, num3 * num4);
			}
			num3 += 0.9f;
			Vector3 vector = new Vector3(position.x, num2, position.z);
			Vector3 landing;
			float rise;
			bool flag = BotPerception.TryFindLedgeCrossing(vector, dir, num3, out landing, out rise, num3 + 0.5f, -0.5f);
			bool flag2 = false;
			if (!flag)
			{
				flag2 = BotPerception.TryFindPhysicalLedgeLanding(vector, dir, num3, -0.5f, targetPos, out landing, out rise);
				flag = flag2;
			}
			if (!flag)
			{
				return false;
			}
			if (landing.y < vector.y - 0.8f)
			{
				return false;
			}
			if (landing.y - feetY < 1f)
			{
				return false;
			}
			float arc = HopArcFor(Mathf.Max(0.5f, vector.y - base.transform.position.y));
			if (!HopArcClear(base.transform.position, vector, arc))
			{
				return false;
			}
			float num5 = Mathf.Max(0.5f, landing.y - vector.y);
			float arc2 = HopArcFor(num5);
			if (!HopArcClear(vector, landing, arc2, flag2 ? 0.18f : (-1f)))
			{
				VLog($"人梯弧线受阻 landing={landing}");
				return false;
			}
			_stackTryTimer = Time.time + 3f;
			if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
			{
				_agent.isStopped = true;
			}
			_stackExemptUntil = Time.time + 2.2f;
			if (_body == null)
			{
				_agent.Warp(landing);
				return true;
			}
			Vector3 position2 = base.transform.position;
			StartHop(position2, vector, Mathf.Max(0.5f, vector.y - position2.y));
			_pendingLeap = true;
			_pendingLeapFrom = vector;
			_pendingLeapLanding = landing;
			_pendingLeapRise = num5;
			VLog($"人梯 {num + 1} 层 → 落差 {landing.y - feetY:0.0} landing={landing}");
			return true;
		}

		private static float FlatDistance(Vector3 a, Vector3 b)
		{
			a.y = 0f;
			b.y = 0f;
			return Vector3.Distance(a, b);
		}

		private void CancelClawWindup()
		{
			if (!(_windupUntil <= 0f))
			{
				_windupUntil = 0f;
				_lungeUntil = 0f;
			}
		}

		private void HandleAttack(Vector3? closeTarget = null)
		{
			if (Time.time < _staggerUntil)
			{
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = true;
				}
				return;
			}
			if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
			{
				_agent.isStopped = true;
			}
			if (!closeTarget.HasValue && TryFindMeleeTarget(out var position))
			{
				closeTarget = position;
			}
			Vector3 vector;
			if (closeTarget.HasValue)
			{
				vector = closeTarget.Value;
			}
			else
			{
				vector = GetChaseTargetPos();
				if (vector == default(Vector3) || !_targetDirectlySeen)
				{
					CancelClawWindup();
					_state = State.Chase;
					return;
				}
			}
			float num = HorizontalDistanceTo(vector);
			if (Mathf.Abs(vector.y - base.transform.position.y) > 1.2f)
			{
				CancelClawWindup();
				_state = State.Chase;
				return;
			}
			Vector3 vector2 = vector - base.transform.position;
			vector2.y = 0f;
			if (_windupUntil <= 0f && vector2.sqrMagnitude > 0.0001f)
			{
				_baseRot = Quaternion.LookRotation(vector2.normalized);
			}
			if (num > 3.2f || (!closeTarget.HasValue && (BioZZone.IsConcealed(vector) || BotPerception.WorldLineBlocked(base.transform.position + Vector3.up, vector + Vector3.up))))
			{
				CancelClawWindup();
				_state = State.Chase;
				return;
			}
			float num2 = ((_prog != null) ? _prog.GetAttackIntervalMul() : 1f);
			if (Time.time < _heroBerserkUntil)
			{
				num2 /= 1.3f;
			}
			_stateTimer += Time.deltaTime / num2;
			if (_stateTimer >= 1.2f && _windupUntil <= 0f && Time.time >= _nextClawAt && Time.time >= _knockUntil)
			{
				_stateTimer = 0f;
				_windupUntil = Time.time + 0.35f;
				_nextClawAt = Time.time + Mathf.Max(0.4f, 1.2f * num2);
				PlayAttackAnimation(1.2f * Mathf.Max(0.15f, num2));
				_lungeUntil = Time.time + 0.22f;
				_lungeOrigin = base.transform.position;
				_lungeDirection = vector2.normalized;
				_lungeDistance = Mathf.Clamp(num - 1f + 0.02f, 0f, 0.75f);
			}
			if (_windupUntil > 0f && Time.time >= _windupUntil)
			{
				_windupUntil = 0f;
				if (num > ScratchReach)
				{
					_state = State.Chase;
				}
				else
				{
					HitClosestMerc(vector);
				}
			}
		}

		private Vector3 GetChaseTargetPos()
		{
			Transform human = null;
			Vector3 best = Vector3.zero;
			float bestDist = float.MaxValue;
			_targetDirectlySeen = false;
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && !instance.IsZombieForm && instance.Progression != null && instance.Progression.TauntActive && HorizontalDistanceTo(instance.transform.position) <= 15f)
			{
				_targetDirectlySeen = true;
				return instance.transform.position;
			}
			if (_match != null)
			{
				IReadOnlyList<MercAIController> mercs = _match.Mercs;
				for (int i = 0; i < mercs.Count; i++)
				{
					MercAIController mercAIController = mercs[i];
					if (!(mercAIController == null) && !mercAIController.IsDead && !(mercAIController.Progression == null) && mercAIController.Progression.TauntActive && HorizontalDistanceTo(mercAIController.transform.position) <= 15f)
					{
						_targetDirectlySeen = true;
						return mercAIController.transform.position;
					}
				}
			}
			if (instance != null && !instance.IsDead && !instance.IsZombieForm)
			{
				ConsiderHuman(instance.transform.position, ref best, ref bestDist);
				if (bestDist < float.MaxValue)
				{
					human = instance.transform;
				}
			}
			if (_match != null)
			{
				IReadOnlyList<MercAIController> mercs2 = _match.Mercs;
				for (int j = 0; j < mercs2.Count; j++)
				{
					MercAIController mercAIController2 = mercs2[j];
					if (mercAIController2 != null && !mercAIController2.IsDead)
					{
						float num = bestDist;
						ConsiderHuman(mercAIController2.transform.position, ref best, ref bestDist);
						if (bestDist < num)
						{
							human = mercAIController2.transform;
						}
					}
				}
			}
			if (bestDist < float.MaxValue)
			{
				_targetDirectlySeen = true;
				RecordPursuitObservation(human, best);
				_lastKnownHuman = best;
				_responding = false;
				_searchTimeout = 0f;
				if (!_isHound)
				{
					_sightingPoint = best;
					_sightingAt = Time.time;
					BroadcastHumanSighting(best);
				}
				_lastKnownHumanUntil = Time.time + 6f;
				return best;
			}
			_observedHuman = null;
			if (!(Time.time < _lastKnownHumanUntil))
			{
				return Vector3.zero;
			}
			return _lastKnownHuman;
		}

		private void RecordPursuitObservation(Transform human, Vector3 position)
		{
			float num = Time.time - _observedAt;
			if (human != _observedHuman || num > 0.45f)
			{
				_observedHuman = human;
				_observedPosition = position;
				_observedAt = Time.time;
				_observedVelocity = Vector3.zero;
				_nextInterceptProbe = 0f;
				_hasIntercept = false;
			}
			else if (num >= 0.12f)
			{
				Vector3 vector = position - _observedPosition;
				_observedVelocity = ((Mathf.Abs(vector.y) <= 0.45f) ? Vector3.ClampMagnitude(new Vector3(vector.x, 0f, vector.z) / num, 7f) : Vector3.zero);
				_observedPosition = position;
				_observedAt = Time.time;
			}
		}

		private bool TryPickPursuitIntercept(Vector3 target, float speed, out Vector3 point)
		{
			point = target;
			if (_isHound || _observedHuman == null || Time.time - _observedAt > 0.25f || _agent == null || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink || (target - _observedPosition).sqrMagnitude > 1f)
			{
				return false;
			}
			Vector3 vector = target - base.transform.position;
			vector.y = 0f;
			float magnitude = vector.magnitude;
			if (magnitude < 3f || magnitude > 18f || Vector3.Dot(_observedVelocity, vector / magnitude) < 1.1f)
			{
				return false;
			}
			if (Time.time >= _nextInterceptProbe)
			{
				_nextInterceptProbe = Time.time + UnityEngine.Random.Range(0.3f, 0.4f);
				using (InterceptProbeMarker.Auto())
				{
					_hasIntercept = false;
					NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
					navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
					navMeshQueryFilter.areaMask = _agent.areaMask;
					NavMeshQueryFilter filter = navMeshQueryFilter;
					float num = Mathf.Clamp(magnitude / Mathf.Max(1f, speed) * 0.35f, 0.25f, 0.9f);
					Vector3 sourcePosition = target + Vector3.ClampMagnitude(_observedVelocity * num, 3.5f);
					if (_interceptPath == null)
					{
						_interceptPath = new NavMeshPath();
					}
					if (NavMesh.SamplePosition(target, out var hit, 0.6f, filter) && NavMesh.SamplePosition(sourcePosition, out var hit2, 0.65f, filter) && Mathf.Abs(hit2.position.y - target.y) < 0.45f && FlatDistance(hit.position, hit2.position) >= 0.8f && !NavMesh.Raycast(hit.position, hit2.position, out var _, filter) && _agent.CalculatePath(hit2.position, _interceptPath) && _interceptPath.status == NavMeshPathStatus.PathComplete)
					{
						float num2 = 0f;
						Vector3 a = base.transform.position;
						Vector3[] corners = _interceptPath.corners;
						foreach (Vector3 vector2 in corners)
						{
							num2 += Vector3.Distance(a, vector2);
							a = vector2;
						}
						_hasIntercept = num2 <= magnitude * 1.3f + 2f;
						_interceptPoint = hit2.position;
					}
				}
			}
			if (!_hasIntercept || FlatDistance(target, _interceptPoint) > 4f)
			{
				return false;
			}
			point = _interceptPoint;
			return true;
		}

		private void BroadcastHumanSighting(Vector3 point)
		{
			if (!_isHound && (_match != _sightingSignalMatch || !(Time.time - _sightingSignalTime < 0.12f) || !(Vector3.Distance(_sightingSignalPoint, point) < 1.2f)))
			{
				_sightingSignalMatch = _match;
				_sightingSignalPoint = point;
				_sightingSignalTime = Time.time;
				_sightingSignalVersion++;
			}
		}

		private bool TryGetSharedSighting(out Vector3 point)
		{
			point = default(Vector3);
			if (_isHound || _match == null)
			{
				return false;
			}
			ZombieEnemy zombieEnemy = null;
			float num = float.PositiveInfinity;
			IReadOnlyList<ZombieEnemy> zombies = _match.Zombies;
			for (int i = 0; i < zombies.Count; i++)
			{
				ZombieEnemy zombieEnemy2 = zombies[i];
				if (!(zombieEnemy2 == null) && !(zombieEnemy2 == this) && !zombieEnemy2.IsDead && !(Time.time - zombieEnemy2._sightingAt >= 8f))
				{
					float num2 = Vector3.Distance(base.transform.position, zombieEnemy2._sightingPoint);
					if (!(num2 <= 2.5f) && !(num2 >= num))
					{
						num = num2;
						zombieEnemy = zombieEnemy2;
					}
				}
			}
			if (zombieEnemy == null)
			{
				return false;
			}
			point = zombieEnemy._sightingPoint;
			return true;
		}

		private bool TryRespondToSharedSighting(float speed)
		{
			bool flag = !_isHound && _sightingSignalMatch == _match && _sightingSignalSeen != _sightingSignalVersion && Time.time - _sightingSignalTime < 8f;
			if (flag)
			{
				_sightingSignalSeen = _sightingSignalVersion;
			}
			if (flag || Time.time >= _searchNext)
			{
				_searchNext = Time.time + UnityEngine.Random.Range(0.35f, 0.55f);
				bool responding = _responding;
				_responding = false;
				Vector3 point = default(Vector3);
				bool flag2;
				if (flag)
				{
					point = _sightingSignalPoint;
					flag2 = true;
				}
				else
				{
					flag2 = TryGetSharedSighting(out point);
				}
				if (flag2)
				{
					_responsePoint = point;
					if (_agent != null && _agent.enabled && _agent.isOnNavMesh && !_agent.isOnOffMeshLink)
					{
						if (_humanSearchPath == null)
						{
							_humanSearchPath = new NavMeshPath();
						}
						if (NavMesh.SamplePosition(point, out var hit, 1.2f, _agent.areaMask) && _agent.CalculatePath(hit.position, _humanSearchPath) && _humanSearchPath.status != NavMeshPathStatus.PathInvalid)
						{
							Vector3[] corners = _humanSearchPath.corners;
							if (corners.Length >= 2 && Vector3.Distance(base.transform.position, corners[^1]) > 2f)
							{
								Vector3 vector = corners[^1];
								if (!responding || !_agent.hasPath || _agent.pathPending || Vector3.Distance(_chaseDest, vector) > 1f)
								{
									if (_agent.SetPath(_humanSearchPath))
									{
										_responding = true;
										_agent.speed = speed;
										_agent.isStopped = false;
										_chaseDest = vector;
										_patrolLastPos = base.transform.position;
										_patrolProgressAt = Time.time + 1.5f;
									}
								}
								else
								{
									_responding = true;
									_agent.speed = speed;
									_agent.isStopped = false;
								}
							}
						}
					}
					else
					{
						_responding = true;
					}
				}
				if (responding && !_responding && _agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.ResetPath();
				}
			}
			if (!_responding)
			{
				return false;
			}
			if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
			{
				if (_agent.isOnOffMeshLink)
				{
					return true;
				}
				if (!_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + 0.3f)
				{
					_responding = false;
					_agent.ResetPath();
					_searchTimeout = 0f;
					return false;
				}
				if (Vector3.Distance(base.transform.position, _patrolLastPos) > 0.35f)
				{
					_patrolLastPos = base.transform.position;
					_patrolProgressAt = Time.time + 1.5f;
				}
				else if (Time.time >= _patrolProgressAt)
				{
					_patrolProgressAt = Time.time + 1.5f;
					_agent.ResetPath();
					_agent.enabled = false;
					_navRetryTimer = 2f;
				}
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					Vector3 velocity = _agent.velocity;
					velocity.y = 0f;
					if (velocity.sqrMagnitude > 0.01f)
					{
						_baseRot = Quaternion.LookRotation(velocity);
					}
					return true;
				}
			}
			if (TryWalkDustRim(_responsePoint, speed))
			{
				return true;
			}
			if (TrySteerDegradedToward(_responsePoint, speed))
			{
				return true;
			}
			return false;
		}

		private bool TrySearchLastKnownHuman(float speed)
		{
			if (_agent == null)
			{
				return TryDegradedSearch(speed);
			}
			if (!_agent.enabled || !_agent.isOnNavMesh)
			{
				return TryDegradedSearch(speed);
			}
			if (_agent.isOnOffMeshLink)
			{
				return true;
			}
			if (_agent.pathPending)
			{
				return true;
			}
			if (Time.time >= _patrolProgressAt)
			{
				_patrolProgressAt = Time.time + 1.5f;
				if (Vector3.Distance(base.transform.position, _patrolLastPos) > 0.35f)
				{
					_patrolLastPos = base.transform.position;
				}
				else if (_agent.hasPath)
				{
					_agent.ResetPath();
					_searchTimeout = 0f;
				}
			}
			if ((!_agent.hasPath || _agent.pathStatus == NavMeshPathStatus.PathInvalid || !(_agent.remainingDistance > _agent.stoppingDistance + 0.3f)) && Time.time >= _searchTimeout)
			{
				if (!TryPickPatrolPoint(out var dest))
				{
					_agent.enabled = false;
					_navRetryTimer = 1.5f;
					_physicalLedgeUntil = Mathf.Max(_physicalLedgeUntil, Time.time + 0.5f);
					return TryDegradedSearch(speed);
				}
				_agent.speed = speed * 0.7f;
				_agent.isStopped = false;
				_chaseDest = dest;
				_searchTimeout = 0f;
				_patrolLastPos = base.transform.position;
				_patrolProgressAt = Time.time + 1.5f;
			}
			if (_agent.hasPath && _agent.isStopped)
			{
				_agent.isStopped = false;
			}
			Vector3 desiredVelocity = _agent.desiredVelocity;
			desiredVelocity.y = 0f;
			if (desiredVelocity.sqrMagnitude > 0.01f)
			{
				_baseRot = Quaternion.LookRotation(desiredVelocity);
			}
			else
			{
				_baseRot = Quaternion.AngleAxis(90f * Time.deltaTime, Vector3.up) * _baseRot;
			}
			return true;
		}

		private bool TryPickPatrolPoint(out Vector3 dest)
		{
			dest = default(Vector3);
			if (_humanSearchPath == null)
			{
				_humanSearchPath = new NavMeshPath();
			}
			if (_patrolFallbackPath == null)
			{
				_patrolFallbackPath = new NavMeshPath();
			}
			Vector3 position = base.transform.position;
			Vector3 targetPosition = default(Vector3);
			bool flag = false;
			for (int i = 0; i < 26; i++)
			{
				Vector2 vector = UnityEngine.Random.insideUnitCircle;
				if (vector.sqrMagnitude < 0.01f)
				{
					vector = Vector2.right;
				}
				vector.Normalize();
				float num = ((i < 12) ? UnityEngine.Random.Range(10f, 38f) : ((i < 20) ? UnityEngine.Random.Range(4f, 10f) : UnityEngine.Random.Range(1.2f, 4f)));
				if (!NavMesh.SamplePosition(position + new Vector3(vector.x, 0f, vector.y) * num, out var hit, (i < 12) ? 5f : 2.5f, _agent.areaMask) || Vector3.Distance(position, hit.position) < 1f || !_agent.CalculatePath(hit.position, _humanSearchPath))
				{
					continue;
				}
				Vector3[] corners = _humanSearchPath.corners;
				if (corners.Length < 2)
				{
					continue;
				}
				float num2 = Vector3.Distance(position, corners[^1]);
				if (_humanSearchPath.status == NavMeshPathStatus.PathComplete)
				{
					if (!(num2 < 1f) && _agent.SetPath(_humanSearchPath))
					{
						dest = corners[^1];
						return true;
					}
				}
				else if (_humanSearchPath.status == NavMeshPathStatus.PathPartial && !flag && num2 >= 1.2f)
				{
					flag = true;
					targetPosition = hit.position;
				}
			}
			if (!flag)
			{
				float num3 = UnityEngine.Random.Range(0f, 360f);
				for (int j = 0; j < 8; j++)
				{
					float f = (num3 + (float)j * 45f) * (MathF.PI / 180f);
					if (!NavMesh.SamplePosition(position + new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f)) * UnityEngine.Random.Range(0.8f, 1.8f), out var hit2, 1.5f, _agent.areaMask) || Vector3.Distance(position, hit2.position) < 0.5f || !_agent.CalculatePath(hit2.position, _humanSearchPath))
					{
						continue;
					}
					Vector3[] corners2 = _humanSearchPath.corners;
					if (corners2.Length < 2)
					{
						continue;
					}
					if (_humanSearchPath.status == NavMeshPathStatus.PathComplete)
					{
						if (_agent.SetPath(_humanSearchPath))
						{
							dest = corners2[^1];
							return true;
						}
					}
					else if (_humanSearchPath.status == NavMeshPathStatus.PathPartial && !flag)
					{
						flag = true;
						targetPosition = hit2.position;
					}
				}
			}
			if (flag && _agent.CalculatePath(targetPosition, _patrolFallbackPath) && _patrolFallbackPath.status != NavMeshPathStatus.PathInvalid)
			{
				Vector3[] corners3 = _patrolFallbackPath.corners;
				if (corners3.Length >= 2 && Vector3.Distance(position, corners3[^1]) >= 1f && _agent.SetPath(_patrolFallbackPath))
				{
					dest = corners3[^1];
					return true;
				}
			}
			return false;
		}

		private bool TryDegradedSearch(float speed)
		{
			if (SceneManager.Instance?.CurrentSceneName == "Dawn_Dust" && Mathf.Abs(base.transform.position.z - 91.15f) < 0.5f && base.transform.position.x > 20.3f && base.transform.position.x < 31.7f)
			{
				_physicalLedgeUntil = Time.time + 2f;
			}
			if (Time.time >= _degradedSearchUntil || _degradedSearchDest == Vector3.zero || HorizontalDistanceTo(_degradedSearchDest) < 0.4f)
			{
				float f = UnityEngine.Random.Range(0f, 360f) * (MathF.PI / 180f);
				Vector3 desiredDir = new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f));
				if (TryPickDegradedStep(desiredDir, 4f, out var dest))
				{
					_degradedSearchDest = dest;
					_chaseDest = dest;
					_degradedSearchUntil = Time.time + UnityEngine.Random.Range(1.2f, 2.2f);
				}
				else if (TryDropToLowerGround(base.transform.position + base.transform.forward * 4f))
				{
					_degradedSearchDest = Vector3.zero;
					_degradedSearchUntil = Time.time + 0.3f;
				}
				else if (TryResnapToNavMesh(1f))
				{
					_degradedSearchDest = Vector3.zero;
					_degradedSearchUntil = Time.time + 0.3f;
				}
				else
				{
					_degradedSearchDest = Vector3.zero;
					_degradedSearchUntil = Time.time + UnityEngine.Random.Range(0.35f, 0.6f);
				}
			}
			MoveDegraded(speed);
			return true;
		}

		private bool TrySteerDegradedToward(Vector3 point, float speed)
		{
			Vector3 desiredDir = point - base.transform.position;
			desiredDir.y = 0f;
			if (desiredDir.magnitude < 0.5f)
			{
				return false;
			}
			if (Time.time >= _degradedSearchUntil || _degradedSearchDest == Vector3.zero)
			{
				if (TryPickDegradedStep(desiredDir, Mathf.Min(4f, desiredDir.magnitude), out var dest))
				{
					_degradedSearchDest = dest;
					_chaseDest = dest;
					_degradedSearchUntil = Time.time + 0.35f;
				}
				else
				{
					_degradedSearchDest = Vector3.zero;
					_degradedSearchUntil = Time.time + 0.3f;
				}
			}
			MoveDegraded(speed);
			return true;
		}

		private void MoveDegraded(float speed)
		{
			if (_degradedSearchDest == Vector3.zero)
			{
				_baseRot = Quaternion.AngleAxis(90f * Time.deltaTime, Vector3.up) * _baseRot;
				return;
			}
			Vector3 position = base.transform.position;
			MoveAlongNav(_degradedSearchDest, speed * 0.7f);
			Vector3 forward = base.transform.position - position;
			forward.y = 0f;
			if (forward.sqrMagnitude > 1E-06f)
			{
				_baseRot = Quaternion.LookRotation(forward);
			}
			else
			{
				_baseRot = Quaternion.AngleAxis(90f * Time.deltaTime, Vector3.up) * _baseRot;
			}
		}

		private bool TryPickDegradedStep(Vector3 desiredDir, float maxStep, out Vector3 dest)
		{
			dest = default(Vector3);
			desiredDir.y = 0f;
			if (desiredDir.sqrMagnitude < 0.0001f)
			{
				return false;
			}
			desiredDir.Normalize();
			float num = Mathf.Atan2(desiredDir.x, desiredDir.z) * 57.29578f;
			float[] array = new float[14]
			{
				0f, 25f, -25f, 50f, -50f, 75f, -75f, 100f, -100f, 130f,
				-130f, 160f, -160f, 180f
			};
			for (int i = 0; i < 2; i++)
			{
				float radius = ((i == 0) ? ChaseBodyRadius : 0.12f);
				float height = ((i == 0) ? ChaseBodyHeight : 1.2f);
				for (int j = 0; j < array.Length; j++)
				{
					float f = (num + array[j]) * (MathF.PI / 180f);
					Vector3 vector = new Vector3(Mathf.Sin(f), 0f, Mathf.Cos(f));
					for (float num2 = maxStep; num2 >= 0.5f; num2 -= 0.5f)
					{
						if (BotPerception.TryFindWalkSupport(base.transform.position + vector * num2, out var supported) && !(Mathf.Abs(supported.y - base.transform.position.y) > 0.35f) && BotPerception.StandingMoveClear(base.transform.position, supported, radius, height) && (!(_rootCol != null) || !_rootCol.enabled || !BotPerception.BodyStepBlocked(_rootCol, base.transform.position, supported)))
						{
							if (i == 1)
							{
								_physicalLedgeUntil = Mathf.Max(_physicalLedgeUntil, Time.time + 0.4f);
							}
							dest = supported;
							return true;
						}
					}
				}
			}
			return false;
		}

		private void ConsiderHuman(Vector3 position, ref Vector3 best, ref float bestDist)
		{
			float num = Vector3.Distance(base.transform.position, position);
			if (!(num >= bestDist) && !(num > 45f) && !BioZZone.IsConcealed(position) && !BioZZone.CrossesSmoke(base.transform.position + Vector3.up, position + Vector3.up) && BotPerception.CanSee(base.transform, position + Vector3.up))
			{
				best = position;
				bestDist = num;
			}
		}

		private bool InMeleeFront(Vector3 targetPos)
		{
			Vector3 vector = targetPos - base.transform.position;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.09f)
			{
				return true;
			}
			return Vector3.Dot(base.transform.forward, vector.normalized) >= 0.35f;
		}

		private bool CanReachMeleeTarget(Vector3 position)
		{
			if (Mathf.Abs(position.y - base.transform.position.y) <= (_isHound ? 0.65f : 1.2f) && HorizontalDistanceTo(position) <= ScratchReach && (_isHound || !BioZZone.IsConcealed(position)))
			{
				return !BotPerception.WorldLineBlocked(base.transform.position + Vector3.up, position + Vector3.up);
			}
			return false;
		}

		private bool TryFindMeleeTarget(out Vector3 position)
		{
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && !instance.IsZombieForm && InMeleeFront(instance.transform.position) && CanReachMeleeTarget(instance.transform.position))
			{
				position = instance.transform.position;
				BroadcastHumanSighting(position);
				return true;
			}
			MercAIController mercAIController = FindMeleeMerc();
			position = ((mercAIController != null) ? mercAIController.transform.position : default(Vector3));
			if (mercAIController != null)
			{
				BroadcastHumanSighting(position);
			}
			return mercAIController != null;
		}

		private MercAIController FindMeleeMerc()
		{
			if (_match == null)
			{
				return null;
			}
			MercAIController result = null;
			float num = float.PositiveInfinity;
			foreach (MercAIController merc in _match.Mercs)
			{
				if (!(merc == null) && !merc.IsDead)
				{
					Vector3 position = merc.transform.position;
					float num2 = HorizontalDistanceTo(position);
					if (!(num2 >= num) && InMeleeFront(position) && CanReachMeleeTarget(position))
					{
						result = merc;
						num = num2;
					}
				}
			}
			return result;
		}

		private void HitClosestMerc(Vector3 fromPos)
		{
			if (IsHopping)
			{
				return;
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && !instance.IsZombieForm && InMeleeFront(instance.transform.position) && CanReachMeleeTarget(instance.transform.position))
			{
				float num;
				if (_lightDamage >= 0f)
				{
					_attackCounter++;
					num = ((_attackCounter % _heavyEveryN == 0) ? _heavyDamage : _lightDamage);
				}
				else
				{
					num = _attackDamage;
				}
				float dmg = (_isHound ? num : 9999f);
				instance.TakeDamage(dmg, base.transform.position, this, fromMelee: false);
				if (_prog != null)
				{
					_prog.AddDamageXp(dmg);
					_prog.AddEnergyDealt(dmg);
				}
				return;
			}
			MercAIController mercAIController = FindMeleeMerc();
			if (mercAIController != null)
			{
				float dmg2 = (_isHound ? _attackDamage : 9999f);
				mercAIController.TakeDamage(dmg2, base.transform.position, this);
				if (_prog != null)
				{
					_prog.AddDamageXp(dmg2);
					_prog.AddEnergyDealt(dmg2);
				}
			}
		}

		public bool RegisterMercKill(int evolveThreshold)
		{
			_mercKills++;
			return _mercKills >= evolveThreshold;
		}

		private float HorizontalDistanceTo(Vector3 targetPos)
		{
			Vector3 vector = targetPos - base.transform.position;
			vector.y = 0f;
			return vector.magnitude;
		}

		public void TakeDamage(float dmg, Vector3 hitPoint)
		{
			TakeDamage(dmg, hitPoint, fromMelee: false);
		}

		public void TakeDamage(float dmg, Vector3 hitPoint, bool fromMelee, float pierce01 = 0f, bool fromLocalPlayer = false, bool isDot = false)
		{
			TakeDamage(dmg, hitPoint, fromMelee, pierce01, WeaponKind.Rifle, null, headshot: false, applyStagger: true, fromLocalPlayer, isDot);
		}

		public void TakeDamage(float dmg, Vector3 hitPoint, bool fromMelee, float pierce01, WeaponKind weaponKind, string attackerName = null, bool headshot = false, bool applyStagger = true, bool fromLocalPlayer = false, bool isDot = false, UnityEngine.Object directHumanGunSource = null, HitZone hitZone = HitZone.Torso, WeaponData weaponData = null, float knockbackScale = 1f)
		{
			if (_state == State.Die || (_match != null && !_match.DamageAllowed) || IsSpawnInvulnerable)
			{
				return;
			}
			if (!string.IsNullOrEmpty(attackerName))
			{
				_lastAttackerName = attackerName;
			}
			if (isDot)
			{
				directHumanGunSource = null;
			}
			object attacker = ((directHumanGunSource != null) ? ((object)directHumanGunSource) : ((object)attackerName));
			FpsPlayerController fpsPlayerController = (IsPlayerProxy ? FpsPlayerController.Instance : null);
			if (IsPlayerProxy && (fpsPlayerController == null || fpsPlayerController.IsDead || fpsPlayerController.IsRespawning || !fpsPlayerController.IsZombieForm))
			{
				return;
			}
			if (dmg > 0f)
			{
				InterruptStaticRegen();
			}
			if (ShieldActive)
			{
				dmg *= 0.5f;
			}
			dmg *= _defenseMul;
			float num = ((weaponData != null) ? weaponData.EffectiveHeadshotMultiplier : 2f);
			float num2 = ((weaponData != null) ? weaponData.EffectiveLimbMultiplier : 0.6f);
			if (!fromMelee && !isDot)
			{
				switch (hitZone)
				{
				case HitZone.Head:
					headshot = true;
					break;
				case HitZone.Limb:
					dmg *= num2;
					break;
				}
			}
			bool flag = !fromMelee && !isDot && headshot;
			if (flag)
			{
				dmg *= 1f + (num - 1f) * (1f - ((_prog != null) ? _prog.GetHeadshotResist() : 0f));
				FpsPlayerController fpsPlayerController2 = directHumanGunSource as FpsPlayerController;
				dmg *= (((object)fpsPlayerController2 != null) ? fpsPlayerController2.ActiveProgression : (directHumanGunSource as MercAIController)?.Progression)?.GetCriticalDamageMultiplier() ?? 1f;
			}
			if (!fromMelee && directHumanGunSource != null && directHumanGunSource == ((fpsPlayerController != null) ? fpsPlayerController.ZombiePainMemorySource : PainMemorySource))
			{
				dmg *= ((_prog != null) ? _prog.GetPainMemoryMultiplier() : 1f);
			}
			if (FleshShieldActive)
			{
				float num3 = Mathf.Min(_fleshShieldHp, dmg);
				_fleshShieldHp -= num3;
				dmg -= num3;
				if (num3 > 0f && !isDot && !IsPlayerProxy)
				{
					ZombieFx.Blood(hitPoint, Vector3.up, 5, 0.75f);
				}
				if (_fleshShieldHp <= 0f)
				{
					BreakFleshShield();
				}
				if (dmg <= 0f)
				{
					if (applyStagger)
					{
						ApplyWeaponStagger(weaponData, weaponKind, hitPoint, isDot, knockbackScale * 0.5f, attacker);
					}
					return;
				}
			}
			if (_prog != null)
			{
				dmg *= 1f - _prog.GetDamageTakenReduce();
				float num4 = dmg - _prog.ConsumeAbsorb(dmg, pierce01);
				if (num4 > 0f && num4 < dmg)
				{
					ZombieFx.Blood(hitPoint, Vector3.up, 4, 0.8f);
				}
				dmg -= num4;
				if (dmg <= 0f)
				{
					if (applyStagger)
					{
						ApplyWeaponStagger(weaponData, weaponKind, hitPoint, isDot, knockbackScale * 0.5f, attacker);
					}
					return;
				}
				float shareDamageRatio = _prog.GetShareDamageRatio();
				if (shareDamageRatio > 0f)
				{
					float num5 = dmg * Mathf.Clamp01(shareDamageRatio);
					if (DistributeSharedDamage(num5) > 0)
					{
						dmg -= num5;
						if (fpsPlayerController != null)
						{
							fpsPlayerController.HealZombie(num5 * 0.5f);
						}
						else
						{
							_hp = Mathf.Min(_maxHp, _hp + num5 * 0.5f);
						}
					}
				}
				_prog.AddTakenXp(dmg);
			}
			float num6 = ((fpsPlayerController != null) ? fpsPlayerController.Hp : _hp);
			if (fromMelee && num6 > 0f && num6 <= _maxHp * 0.1f)
			{
				dmg = Mathf.Max(dmg, num6 + 1f);
				ZombieFx.Blood(hitPoint, Vector3.up, 16, 1.4f);
			}
			if (fpsPlayerController != null)
			{
				if (applyStagger)
				{
					ApplyWeaponStagger(weaponData, weaponKind, hitPoint, isDot, knockbackScale, attacker);
				}
				fpsPlayerController.ApplyResolvedDamage(dmg, hitPoint, null, fromMelee, directHumanGunSource);
				return;
			}
			_hp -= dmg;
			_killedByMelee = fromMelee;
			_totalDamageTaken += dmg;
			_flashUntil = Time.time + 0.12f;
			_hitAnimUntil = Time.time + 0.28f;
			if (fromLocalPlayer)
			{
				FpsDamagePopup.Spawn(hitPoint, dmg, isDot ? FpsDamagePopup.DamageKind.OverTime : (flag ? FpsDamagePopup.DamageKind.Critical : FpsDamagePopup.DamageKind.Normal));
			}
			UpdateHpBar();
			if (applyStagger)
			{
				ApplyWeaponStagger(weaponData, weaponKind, hitPoint, isDot, knockbackScale, attacker);
			}
			Vector3 normal = hitPoint - (base.transform.position + Vector3.up * (_isMother ? 1.1f : 0.95f));
			ZombieFx.Blood(hitPoint, normal, _isMother ? 12 : 8, _isMother ? 1.25f : 1f);
			if (!_hpEnraged && _hp > 0f && _hp < _maxHp * 0.3f)
			{
				_hpEnraged = true;
			}
			if (_hp <= 0f)
			{
				Die(directHumanGunSource);
			}
		}

		private int DistributeSharedDamage(float transfer)
		{
			if (_match == null || transfer <= 0f)
			{
				return 0;
			}
			IReadOnlyList<ZombieEnemy> zombies = _match.Zombies;
			List<ZombieEnemy> list = new List<ZombieEnemy>(4);
			for (int i = 0; i < zombies.Count; i++)
			{
				ZombieEnemy zombieEnemy = zombies[i];
				if (zombieEnemy == null || zombieEnemy == this || zombieEnemy.IsDead)
				{
					continue;
				}
				if (zombieEnemy.IsPlayerProxy)
				{
					FpsPlayerController instance = FpsPlayerController.Instance;
					if (instance == null || instance.IsDead || instance.IsRespawning || !instance.IsZombieForm)
					{
						continue;
					}
				}
				if (Vector3.Distance(base.transform.position, zombieEnemy.transform.position) <= 4f)
				{
					list.Add(zombieEnemy);
				}
			}
			if (list.Count == 0)
			{
				return 0;
			}
			float v = transfer / (float)list.Count;
			for (int j = 0; j < list.Count; j++)
			{
				list[j].ApplySharedDamage(v);
			}
			return list.Count;
		}

		private void ApplySharedDamage(float v)
		{
			if (_state == State.Die)
			{
				return;
			}
			if (v > 0f)
			{
				InterruptStaticRegen();
			}
			if (IsPlayerProxy)
			{
				FpsPlayerController.Instance?.ApplyResolvedDamage(v, base.transform.position, null, fromMelee: false, null);
				return;
			}
			_hp -= v;
			_flashUntil = Time.time + 0.1f;
			if (_hp <= 0f)
			{
				_killedByMelee = false;
				Die();
			}
		}

		private void RecomputeMaxHpFromSkills()
		{
			float num = _baseMaxHp * ((_prog != null) ? _prog.GetMaxHpMul() : 1f);
			float num2 = num - _maxHp;
			_maxHp = num;
			if (num2 > 0f)
			{
				_hp += num2;
			}
		}

		public void ApplyRage(float duration, float factor)
		{
			_rageUntil = Time.time + duration;
			_rageFactor = factor;
			_stateTimer += 1.2f * (factor - 1f) * 0.5f;
			ZombieFx.SkillBurst(base.transform.position, RageFxColor, 30, 1.15f);
			ShowSkillLabel("狂暴", RageFxColor);
		}

		public void PlayStompShockwave()
		{
			ZombieFx.Stomp(base.transform.position);
			ZombieFx.SkillBurst(base.transform.position, RageFxColor, 30, 1.3f);
			ShowSkillLabel("践踏", RageFxColor);
		}

		public void ApplyMotherBoost(float duration)
		{
			if (_isMother)
			{
				if (_motherBoostExpireTime == 0f)
				{
					_baseSpeed = _speed;
				}
				_speed = _baseSpeed * 1.5f;
				_motherBoostExpireTime = Time.time + duration;
			}
		}

		private void Die(UnityEngine.Object directHumanGunSource = null)
		{
			PainMemorySource = directHumanGunSource;
			_state = State.Die;
			if (_ghostHandActive || _ghostHandMissUntil > 0f)
			{
				EndGhostHandChannel();
			}
			if (_fleshShieldUntil > 0f || _fleshShieldHp > 0f || _fleshShieldVisual != null)
			{
				BreakFleshShield();
			}
			if (!_isHound && !IsPlayerProxy)
			{
				(_match as BiochemicalZMatch)?.SpawnBlackHole(base.transform.position, _prog);
			}
			_prog?.MarkDead();
			FpsSfx.PlayZombieDeath(base.transform.position, _isMother);
			if (_match != null)
			{
				_match.OnZombieKilled(this, _killedByMelee, _lastAttackerName);
			}
			if (_agent != null)
			{
				_agent.enabled = false;
			}
			Collider component = GetComponent<Collider>();
			if (component != null)
			{
				component.enabled = false;
			}
			if (_hpBarRoot != null)
			{
				_hpBarRoot.gameObject.SetActive(value: false);
			}
			if (_animator != null && _animator.runtimeAnimatorController != null)
			{
				_animator.speed = 1f;
				_currentAnimState = null;
				_animator.CrossFadeInFixedTime(_dieState, 0.1f, 0);
				_currentAnimState = _dieState;
			}
			ZombieFx.Blood(base.transform.position + Vector3.up * (_isMother ? 1.1f : 0.95f), Vector3.up, _isMother ? 18 : 12, _isMother ? 1.4f : 1.1f);
			StartCoroutine(DeathRoutine());
		}

		private IEnumerator DeathRoutine()
		{
			if (_hasModel && _fakeDeathFall && _body != null)
			{
				yield return new WaitForSeconds(0.3f);
				Quaternion start = _body.transform.localRotation;
				Quaternion end = start * Quaternion.Euler(0f, 0f, 78f);
				float t3 = 0f;
				while (t3 < 0.5f)
				{
					t3 += Time.deltaTime;
					_body.transform.localRotation = Quaternion.Slerp(start, end, Mathf.Clamp01(t3 / 0.5f));
					yield return null;
				}
				Vector3 p = base.transform.position;
				t3 = 0f;
				while (t3 < 0.35f)
				{
					t3 += Time.deltaTime;
					base.transform.position = p + Vector3.down * (0.25f * Mathf.Clamp01(t3 / 0.35f));
					yield return null;
				}
				SetTint(new Color(0.35f, 0.32f, 0.3f));
			}
			else
			{
				yield return new WaitForSeconds(0.9f);
				Vector3 p = base.transform.position;
				float t3 = 0f;
				while (t3 < 0.45f)
				{
					t3 += Time.deltaTime;
					base.transform.position = p + Vector3.down * (0.35f * Mathf.Clamp01(t3 / 0.45f));
					yield return null;
				}
				SetTint(new Color(0.35f, 0.32f, 0.3f));
			}
			SetEmission(Color.black);
			yield return new WaitForSeconds(2f);
			ReturnBodyToPool();
			UnityEngine.Object.Destroy(base.gameObject);
		}
	}
}
