using System;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Scene;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Dawn.Gameplay.FPS
{
	public class MercAIController : MonoBehaviour, IDamageable
	{
		private const float MaxHp = 100f;

		private const float Damage = 28f;

		private const float FireRate = 4f;

		private const float AttackRange = 40f;

		private const float ChaseRange = 80f;

		private const float BackstepHpRatio = 0.3f;

		private const float WalkSpeed = 3.8f;

		private const float SprintSpeed = 6f;

		private const float GunshotHearRadius = 30f;

		private BiochemicalMatchBase _match;

		private NavMeshAgent _agent;

		private BotProfile _profile = BotProfile.Get("default");

		private float _hp = 100f;

		private float _fireCooldown;

		private Vector2 _gunRecoil;

		private bool _isDead;

		private ZombieEnemy _lastAttacker;

		private ZombieEnemy _hateTarget;

		private float _perceptTimer;

		private ZombieEnemy _target;

		private bool _targetVisible;

		private Vector3 _lastSeenPos;

		private float _lastSeenTime = -999f;

		private float _acquiredTime;

		private Vector3 _soundPos;

		private float _soundTime = -999f;

		private Vector3 _destination;

		private float _destTimer;

		private bool _onDustRim;

		private Vector3 _dustRimEntry;

		private Vector3 _dustRimGoal;

		private float _dustRimProbeAt;

		private NavMeshPath _dustPath;

		private Vector3 _guardPost;

		private float _guardPostUntil;

		private NavMeshPath _guardPostPath;

		private float _navRetryTimer;

		private float _strafeDir = 1f;

		private float _strafeFlipTimer;

		private Action<GunshotEvent> _onGunshot;

		private Action<ZombieRoarEvent> _onRoar;

		private Action _unsubGunshot;

		private Action _unsubRoar;

		public Action<MercAIController, ZombieEnemy> OnMercKilled;

		public string BotId = "BOT";

		public int Kills;

		private WeaponBase _primary = FpsWeaponFactory.CreateAk47();

		private readonly WeaponBase _secondary = FpsWeaponFactory.CreateDesert();

		private readonly WeaponBase _knife = FpsWeaponFactory.CreateKnife();

		private float _disarmUntil;

		private float _shopReadyAt;

		private float _switchRewardUntil;

		private float _switchRewardReadyAt;

		private bool _switchPrimary = true;

		private const float FragFuseSeconds = 2.6f;

		private const float FragGravity = 18f;

		private const float FragProjectileRadius = 0.07f;

		private int _regenGrenadeRound = -1;

		private float _regenGrenadeProgress;

		private int _regenGrenadeAmmo;

		private Transform _fragProjectile;

		private bool _vaccineUsed;

		private bool _projectileIsVaccine;

		private Vector3 _fragStart;

		private Vector3 _fragVelocity;

		private float _fragAge;

		private float _fragFlightTime;

		private readonly HashSet<ZombieEnemy> _fragVictims = new HashSet<ZombieEnemy>();

		private BioZProgression _prog;

		private bool _isHero;

		private float _heroDamageMul = 1f;

		private float _crateBoostUntil;

		private float _lodCheckTimer;

		private GameObject _body;

		private bool _bodyNeedsFit;

		private float _fitRetryTimer;

		private int _fitAttempts;

		private const int FitMaxAttempts = 16;

		private Transform[] _pinNodes;

		private Quaternion[] _pinRots;

		private Vector3[] _pinPos;

		private bool[] _pinPosEnabled;

		private CapsuleCollider _contactBody;

		private Vector3 _lastGroundPosition;

		private bool _hasGroundPosition;

		private float _bodyContactUntil;

		private GameObject _rifleGo;

		private Renderer _gunRenderer;

		private Transform _rifleHand;

		private static readonly Vector3 RiflePosOffset = Vector3.zero;

		private static readonly Quaternion RifleRotOffset = Quaternion.Euler(0f, 0f, 180f) * Quaternion.Euler(-90f, 0f, 0f);

		private const float RifleHoldLift = 0.03f;

		private const float RifleHoldFwd = 0.1f;

		private bool _isGhostHunter;

		private int _hunterAttackCounter;

		private float _slimeSlowUntil;

		private float _slimeRootUntil;

		private float _ghostPullBusyUntil;

		private float _blackHolePullReadyAt;

		private bool _ghostHandPulled;

		private Vector3 _ghostHandPullSource;

		private float _nextThrowProbe;

		private Vector3 _soundTurnPos;

		private float _soundTurnUntil = -999f;

		private Vector3 _coverPos;

		private float _coverHoldUntil = -999f;

		private float _retreatCheckTimer;

		private Vector3 _retreatCover;

		private bool _lmsCached;

		private float _lmsCheckTimer;

		private float _wanderTimer;

		private Vector3 _wanderDest;

		private float _offMeshSettleUntil;

		private bool _wasOnOffMesh;

		private Animator _anim;

		private string _animState = "";

		private int _shotSerial;

		private int _shotAnimSerial;

		private float _shotAnimUntil;

		private float _crouchHoldUntil;

		private Vector3 _lastAnimPos;

		private float _footstepMeter;

		private float _stuckTimer;

		private Vector3 _stuckPos;

		private float _ledgeProbeTimer;

		private float _nextLedgeHopTry;

		private float _hopTime;

		private Vector3 _hopFrom;

		private Vector3 _hopTo;

		private bool _hopUpdatePosition;

		private const float HopArc = 1.1f;

		private const float HopDuration = 0.45f;

		private const float HighGroundMaxRise = 1.05f;

		private const float HighGroundMinHeight = 0.5f;

		private const float HighGroundJumpSpan = 4.6f;

		private bool _hopIsPerch;

		private bool _onPerch;

		private Vector3 _perchPos;

		private float _perchProbeAt;

		private float _perchExitRetryAt;

		private NavMeshPath _perchPath;

		private float _teamHoldProbeAt;

		private Vector3 _teamHoldPoint;

		private bool _teamHoldValid;

		private int _visibleThreats;

		private float _threatSpanDeg;

		private bool _sandwiched;

		private float _nextGlideProbe;

		private bool _glideShortcut;

		private const float KangarooMinRise = 1.14f;

		private const float KangarooSupportTolerance = 0.15f;

		private const int KangarooProbeDirections = 12;

		private const int KangarooArcSegments = 16;

		private float _nextKangarooProbe;

		private float _kangarooHoldUntil;

		private Vector3 _kangarooPerch;

		private int _kangarooRound;

		private float _kangarooHopDuration;

		private float _kangarooLaunchSpeed;

		private float _kangarooRadius;

		private float _kangarooHeight;

		private NavMeshPath _kangarooPath;

		private Collider[] _kangarooLandingHits;

		private static readonly float[] KangarooProbeDistances = new float[5] { 0.95f, 1.5f, 2.2f, 3f, 3.7f };

		private int _burstLeft;

		private float _burstPauseUntil = -999f;

		private static readonly WeaponKind[] ShopMasteryKinds = new WeaponKind[4]
		{
			WeaponKind.Rifle,
			WeaponKind.Smg,
			WeaponKind.Shotgun,
			WeaponKind.Sniper
		};

		private float _nextCombatSwitchAt;

		private readonly List<Transform> _friendBuf = new List<Transform>(20);

		private readonly RaycastHit[] _shotBuf = new RaycastHit[16];

		private WeaponBase ActiveGun
		{
			get
			{
				if (!_switchPrimary)
				{
					return _secondary;
				}
				return _primary;
			}
		}

		public BioZProgression Progression => _prog;

		public bool IsHero => _isHero;

		private float MaxHpLive
		{
			get
			{
				if (_isHero)
				{
					return 2000f;
				}
				if (_isGhostHunter)
				{
					return 8000f;
				}
				return ((_match != null) ? _match.HumanBaseHp : 100f) * ((_prog != null) ? _prog.GetMaxHpMul() : 1f);
			}
		}

		public bool IsGhostHunter => _isGhostHunter;

		public float HunterMeleeDamage
		{
			get
			{
				_hunterAttackCounter++;
				if (_hunterAttackCounter % 3 != 0)
				{
					return 1000f;
				}
				return 4000f;
			}
		}

		public float ReserveRatio
		{
			get
			{
				if (!ActiveGun.InfiniteReserve)
				{
					return (float)ActiveGun.ReserveAmmo / (float)Mathf.Max(1, ActiveGun.ReserveMax);
				}
				return 1f;
			}
		}

		public bool IsGhostHandPulled => _ghostHandPulled;

		private bool HumanSkillTacticsEnabled
		{
			get
			{
				if (_match != null && _match.DamageAllowed && _match.MercDamageAllowed && !_isGhostHunter && _prog != null && _prog.SkillsEnabled)
				{
					return _prog.Faction == SkillFaction.Human;
				}
				return false;
			}
		}

		private float CombatReactionTime => Mathf.Max(0.15f, _profile.reactionTime);

		internal ZombieEnemy LethalDamageSource { get; private set; }

		public float Hp => _hp;

		public bool IsDead => _isDead;

		public float BodyRadius => 0.45f;

		internal void AddVaccineReserveBullet()
		{
			RefillVaccineRound(_primary);
			RefillVaccineRound(_secondary);
		}

		private void Awake()
		{
			BuildBody();
			CapsuleCollider capsuleCollider = (_contactBody = base.gameObject.AddComponent<CapsuleCollider>());
			capsuleCollider.radius = 0.45f;
			capsuleCollider.height = 1.8f;
			capsuleCollider.center = new Vector3(0f, 0.9f, 0f);
			_agent = base.gameObject.AddComponent<NavMeshAgent>();
			_agent.acceleration = 8f;
			_agent.stoppingDistance = 1.2f;
			_agent.radius = 0.5f;
			_agent.height = 1.8f;
			_agent.baseOffset = 0f;
			_agent.updateUpAxis = true;
			_agent.updateRotation = false;
			_agent.autoTraverseOffMeshLink = true;
			_agent.enabled = MapNavMeshBaker.IsReady;
			if (_agent.enabled)
			{
				if (MapNavMeshBaker.IsReady && BotPerception.SampleNavPoint(base.transform.position, out var snapped))
				{
					_agent.Warp(snapped);
				}
				else
				{
					_agent.enabled = false;
				}
			}
		}

		private void BuildBody()
		{
			GameObject gameObject = Resources.Load<GameObject>("Dawn/Characters/Arch");
			if (gameObject != null)
			{
				_body = UnityEngine.Object.Instantiate(gameObject, base.transform);
				_body.transform.localPosition = Vector3.zero;
				_body.transform.localScale = Vector3.one;
				_body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
				_body.name = "Body";
				_bodyNeedsFit = true;
				Collider[] componentsInChildren = _body.GetComponentsInChildren<Collider>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					UnityEngine.Object.Destroy(componentsInChildren[i]);
				}
				Animator animator = _body.GetComponentInChildren<Animator>(includeInactive: true);
				if (animator == null)
				{
					animator = _body.AddComponent<Animator>();
				}
				RuntimeAnimatorController runtimeAnimatorController = Resources.Load<RuntimeAnimatorController>("Dawn/Characters/Person-Loco") ?? Resources.Load<RuntimeAnimatorController>("Dawn/Characters/Person");
				if (runtimeAnimatorController != null)
				{
					animator.runtimeAnimatorController = runtimeAnimatorController;
					animator.applyRootMotion = false;
					animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
					_anim = animator;
					CaptureAxisPins();
				}
			}
			else
			{
				_body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
				_body.transform.SetParent(base.transform);
				_body.transform.localPosition = new Vector3(0f, 1f, 0f);
				_body.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f);
				bool flag = GraphicsSettings.currentRenderPipeline != null;
				_body.GetComponent<Renderer>().material = new Material(Shader.Find(flag ? "Universal Render Pipeline/Lit" : "Standard"))
				{
					color = new Color(0.28f, 0.55f, 0.95f)
				};
				Collider component = _body.GetComponent<Collider>();
				if (component != null)
				{
					UnityEngine.Object.Destroy(component);
				}
			}
		}

		private void LateUpdate()
		{
			Vector3 position = base.transform.position;
			if (_hasGroundPosition && _hopTime <= 0f && !IsDead && _agent != null && _agent.enabled && _agent.isOnNavMesh && (position - _lastGroundPosition).sqrMagnitude > 0.0001f && BotPerception.WorldCapsuleBlocked(_lastGroundPosition + Vector3.up, position + Vector3.up, 0.35f))
			{
				_agent.Move(_lastGroundPosition - position);
			}
			if (_hasGroundPosition && _hopTime <= 0f && !IsDead && Time.time >= _ghostPullBusyUntil && Time.time >= _blackHolePullReadyAt && (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || !_agent.isOnOffMeshLink) && BotPerception.BodyStepBlocked(_contactBody, _lastGroundPosition, base.transform.position))
			{
				_bodyContactUntil = Time.time + 0.35f;
				_stuckTimer = 0f;
				_stuckPos = _lastGroundPosition;
				Vector3 vector = base.transform.position - _lastGroundPosition;
				Vector3 vector2 = BotPerception.SlideHorizontalStep(_contactBody, _lastGroundPosition, new Vector3(vector.x, 0f, vector.z));
				bool flag = false;
				if (vector2.sqrMagnitude > 1E-06f)
				{
					Vector3 vector3 = _lastGroundPosition + vector2;
					if (!BotPerception.WorldCapsuleBlocked(_lastGroundPosition + Vector3.up, vector3 + Vector3.up, 0.35f))
					{
						if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
						{
							_agent.nextPosition = vector3;
						}
						base.transform.position = vector3;
						flag = true;
					}
				}
				if (!flag)
				{
					if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
					{
						_agent.nextPosition = _lastGroundPosition;
					}
					base.transform.position = _lastGroundPosition;
				}
			}
			_lastGroundPosition = base.transform.position;
			_hasGroundPosition = _hopTime <= 0f;
			RestoreAxisPins();
			AlignRifleToBody();
			if (!_bodyNeedsFit)
			{
				return;
			}
			if (_fitRetryTimer > 0f)
			{
				_fitRetryTimer -= Time.deltaTime;
				return;
			}
			bool num = FitBody();
			if (!num)
			{
				_fitAttempts++;
			}
			if (num || _fitAttempts >= 16)
			{
				_bodyNeedsFit = false;
				AttachRifle();
			}
			else
			{
				_fitRetryTimer = 0.25f;
			}
		}

		private void AttachRifle()
		{
			if (_body == null || _rifleGo != null)
			{
				return;
			}
			Transform transform = (_rifleHand = FindDeep(_body.transform, "M-bone R Hand"));
			GameObject gameObject = Resources.Load<GameObject>("Dawn/Weapons/AK47/Prefab/AK47");
			if (gameObject != null && transform != null)
			{
				GameObject gameObject2 = UnityEngine.Object.Instantiate(gameObject, transform);
				gameObject2.name = "Rifle";
				float num = Mathf.Max(_body.transform.localScale.x, 0.001f);
				gameObject2.transform.localPosition = RiflePosOffset / num;
				gameObject2.transform.localScale = Vector3.one / num;
				Renderer[] componentsInChildren = gameObject2.GetComponentsInChildren<Renderer>(includeInactive: true);
				foreach (Renderer renderer in componentsInChildren)
				{
					bool flag2 = (renderer.enabled = renderer.name.StartsWith("PV-"));
					if (flag2 && _gunRenderer == null)
					{
						_gunRenderer = renderer;
					}
				}
				Animator componentInChildren = gameObject2.GetComponentInChildren<Animator>(includeInactive: true);
				if (componentInChildren != null)
				{
					componentInChildren.enabled = false;
				}
				Collider[] componentsInChildren2 = gameObject2.GetComponentsInChildren<Collider>(includeInactive: true);
				for (int i = 0; i < componentsInChildren2.Length; i++)
				{
					UnityEngine.Object.Destroy(componentsInChildren2[i]);
				}
				Transform[] componentsInChildren3 = gameObject2.GetComponentsInChildren<Transform>(includeInactive: true);
				for (int i = 0; i < componentsInChildren3.Length; i++)
				{
					componentsInChildren3[i].gameObject.layer = _body.layer;
				}
				_rifleGo = gameObject2;
				if (_gunRenderer == null)
				{
					Debug.LogWarning("[Merc] AK47 prefab 未找到 PV-* 枪体节点 —— 枪可能不显示（检查素材命名）");
				}
			}
			else
			{
				_rifleGo = BuildWhiteboxRifle(transform ?? _body.transform);
			}
		}

		private GameObject BuildWhiteboxRifle(Transform parent)
		{
			GameObject gameObject = new GameObject("Rifle_Whitebox");
			gameObject.transform.SetParent(parent, worldPositionStays: false);
			float num = Mathf.Max(_body.transform.localScale.x, 0.001f);
			gameObject.transform.localPosition = RiflePosOffset / num;
			gameObject.transform.localScale = Vector3.one / num;
			GameObject obj = new GameObject("AxisFix");
			obj.transform.SetParent(gameObject.transform, worldPositionStays: false);
			obj.transform.localRotation = Quaternion.Inverse(RifleRotOffset);
			parent = obj.transform;
			Material material = new Material(Shader.Find((GraphicsSettings.currentRenderPipeline != null) ? "Universal Render Pipeline/Lit" : "Standard"))
			{
				color = new Color(0.22f, 0.22f, 0.25f)
			};
			GameObject obj2 = GameObject.CreatePrimitive(PrimitiveType.Cube);
			obj2.name = "GunBody";
			obj2.transform.SetParent(parent, worldPositionStays: false);
			obj2.transform.localScale = new Vector3(0.06f, 0.09f, 0.45f);
			obj2.transform.localPosition = new Vector3(0f, 0f, 0.12f);
			GameObject obj3 = GameObject.CreatePrimitive(PrimitiveType.Cube);
			obj3.name = "Barrel";
			obj3.transform.SetParent(parent, worldPositionStays: false);
			obj3.transform.localScale = new Vector3(0.035f, 0.035f, 0.3f);
			obj3.transform.localPosition = new Vector3(0f, 0.02f, 0.45f);
			GameObject obj4 = GameObject.CreatePrimitive(PrimitiveType.Cube);
			obj4.name = "Mag";
			obj4.transform.SetParent(parent, worldPositionStays: false);
			obj4.transform.localScale = new Vector3(0.05f, 0.14f, 0.08f);
			obj4.transform.localPosition = new Vector3(0f, -0.1f, 0.08f);
			obj4.transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
			Collider[] componentsInChildren = gameObject.GetComponentsInChildren<Collider>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				UnityEngine.Object.Destroy(componentsInChildren[i]);
			}
			MeshRenderer[] componentsInChildren2 = gameObject.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
			for (int i = 0; i < componentsInChildren2.Length; i++)
			{
				componentsInChildren2[i].material = material;
			}
			Transform[] componentsInChildren3 = gameObject.GetComponentsInChildren<Transform>(includeInactive: true);
			for (int i = 0; i < componentsInChildren3.Length; i++)
			{
				componentsInChildren3[i].gameObject.layer = _body.layer;
			}
			return gameObject;
		}

		private void AlignRifleToBody()
		{
			if (!(_rifleGo == null) && _rifleGo.activeInHierarchy)
			{
				_rifleGo.transform.rotation = base.transform.rotation * RifleRotOffset;
				if (!(_rifleHand == null) && !(_gunRenderer == null))
				{
					Vector3 vector = _rifleHand.position + base.transform.up * 0.03f + base.transform.forward * 0.1f;
					_rifleGo.transform.position += vector - _gunRenderer.bounds.center;
				}
			}
		}

		private static Transform FindDeep(Transform root, string name)
		{
			if (root.name == name)
			{
				return root;
			}
			foreach (Transform item in root)
			{
				Transform transform = FindDeep(item, name);
				if (transform != null)
				{
					return transform;
				}
			}
			return null;
		}

		private void CaptureAxisPins()
		{
			List<Transform> list = new List<Transform> { _body.transform };
			foreach (Transform item in _body.transform)
			{
				if (item.name == "Scene Root" || item.name == "M-bone")
				{
					list.Add(item);
				}
			}
			_pinNodes = list.ToArray();
			_pinRots = new Quaternion[_pinNodes.Length];
			_pinPos = new Vector3[_pinNodes.Length];
			_pinPosEnabled = new bool[_pinNodes.Length];
			for (int i = 0; i < _pinNodes.Length; i++)
			{
				_pinRots[i] = _pinNodes[i].localRotation;
				_pinPos[i] = _pinNodes[i].localPosition;
				_pinPosEnabled[i] = _pinNodes[i] != _body.transform;
			}
		}

		private void RestoreAxisPins()
		{
			if (_anim == null || _pinNodes == null)
			{
				return;
			}
			for (int i = 0; i < _pinNodes.Length; i++)
			{
				if (!(_pinNodes[i] == null))
				{
					_pinNodes[i].localRotation = _pinRots[i];
					if (_pinPosEnabled[i])
					{
						_pinNodes[i].localPosition = _pinPos[i];
					}
				}
			}
		}

		private bool FitBody()
		{
			if (_body == null)
			{
				return true;
			}
			Renderer[] componentsInChildren = _body.GetComponentsInChildren<Renderer>(includeInactive: false);
			if (componentsInChildren.Length == 0)
			{
				return false;
			}
			Matrix4x4 worldToLocalMatrix = base.transform.worldToLocalMatrix;
			Bounds bounds = default(Bounds);
			bool flag = false;
			Renderer[] array = componentsInChildren;
			for (int i = 0; i < array.Length; i++)
			{
				Bounds bounds2 = array[i].bounds;
				if (bounds2.size.sqrMagnitude < 0.0001f)
				{
					continue;
				}
				for (int j = 0; j < 8; j++)
				{
					Vector3 point = new Vector3(((j & 1) == 0) ? bounds2.min.x : bounds2.max.x, ((j & 2) == 0) ? bounds2.min.y : bounds2.max.y, ((j & 4) == 0) ? bounds2.min.z : bounds2.max.z);
					Vector3 vector = worldToLocalMatrix.MultiplyPoint3x4(point);
					if (!flag)
					{
						bounds = new Bounds(vector, Vector3.zero);
						flag = true;
					}
					else
					{
						bounds.Encapsulate(vector);
					}
				}
			}
			if (!flag)
			{
				return false;
			}
			float num = 1.8f / bounds.size.y;
			if (num < 0.1f || num > 10f)
			{
				return false;
			}
			_body.transform.localScale = Vector3.one * num;
			Vector3 vector2 = new Vector3((0f - bounds.center.x) * num, (0f - bounds.min.y) * num, (0f - bounds.center.z) * num);
			vector2 = Vector3.ClampMagnitude(vector2, 2f);
			_body.transform.localPosition = vector2;
			return true;
		}

		private void OnEnable()
		{
			_onGunshot = delegate(GunshotEvent e)
			{
				OnHeardSound(e.position, e.radius);
			};
			_onRoar = delegate(ZombieRoarEvent e)
			{
				OnHeardSound(e.position, e.radius);
			};
			_unsubGunshot = EventBus.Subscribe(_onGunshot);
			_unsubRoar = EventBus.Subscribe(_onRoar);
			_lastAnimPos = base.transform.position;
		}

		private void OnDisable()
		{
			ResetRegenGrenade();
			_onPerch = false;
			_hopIsPerch = false;
			_unsubGunshot?.Invoke();
			_unsubRoar?.Invoke();
			_unsubGunshot = (_unsubRoar = null);
		}

		public void Setup(BiochemicalMatchBase match, BotProfile profile)
		{
			ResetRegenGrenade();
			_match = match;
			if (profile != null)
			{
				_profile = profile;
			}
			_perceptTimer = UnityEngine.Random.Range(0f, 0.1f);
			_wanderTimer = UnityEngine.Random.Range(0f, 3f);
			_onPerch = false;
			_hopIsPerch = false;
			_perchPos = Vector3.zero;
			_perchProbeAt = Time.time + UnityEngine.Random.Range(0.4f, 0.9f);
			InitBioZ();
		}

		private void InitBioZ()
		{
			_prog = base.gameObject.AddComponent<BioZProgression>();
			if (_match != null)
			{
				_prog.SkillsEnabled = _match.SupportsSkillProgression;
			}
			_prog.Faction = SkillFaction.Human;
			_prog.IsPlayerControlled = false;
			_prog.HostTransform = base.transform;
			_prog.LevelCap = ((_match != null) ? _match.CurrentLevelCap : 30);
			if (_match != null)
			{
				_prog.AiXpRateMul = ((_match.Dda != null) ? _match.Dda.AiXpRateMul : 1f);
			}
			_prog.HealHook = delegate(float v)
			{
				_hp = Mathf.Min(MaxHpLive, _hp + v);
			};
			_prog.GetMaxHpHook = () => MaxHpLive;
			_prog.OnMaxHpGrew = delegate
			{
				_hp = Mathf.Min(MaxHpLive, _hp + MaxHpLive * 0.2f);
			};
			_prog.InCombatHook = () => _target != null || _hateTarget != null;
		}

		public void BecomeHero()
		{
			if (_isHero || _isDead)
			{
				return;
			}
			_isHero = true;
			_heroDamageMul = 2.5f;
			_hp = 2000f;
			_primary.ReserveAmmo = _primary.ReserveMax;
			_secondary.ReserveAmmo = _secondary.ReserveMax;
			if (_body != null)
			{
				Renderer[] componentsInChildren = _body.GetComponentsInChildren<Renderer>();
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].material.color = new Color(1f, 0.85f, 0.25f);
				}
			}
			Debug.Log("[BioZ] " + BotId + " 成为英雄！");
		}

		public void BecomeGhostHunter()
		{
			if (_isGhostHunter || _isDead)
			{
				return;
			}
			_isGhostHunter = true;
			_hp = 8000f;
			_hunterAttackCounter++;
			if (_body != null)
			{
				Renderer[] componentsInChildren = _body.GetComponentsInChildren<Renderer>();
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].material.color = new Color(0.85f, 0.55f, 0.2f);
				}
			}
			Debug.Log("[BioMatch] \ud83d\udde1\ufe0f " + BotId + " 变身为幽灵猎手！");
		}

		public void ApplyCrateBoost(float duration)
		{
			_crateBoostUntil = Time.time + duration;
			ActiveGun.CurrentAmmo = (ActiveGun.InfiniteMagazine ? 1 : ActiveGun.MagSize);
			_primary.ReserveAmmo = _primary.ReserveMax;
			_secondary.ReserveAmmo = _secondary.ReserveMax;
			ActiveGun.CancelReload();
		}

		public void ApplySlimeSlow()
		{
			if (!_isDead)
			{
				_slimeSlowUntil = Time.time + 0.8f;
			}
		}

		public void ApplySlimeRoot(float seconds)
		{
			if (!_isDead)
			{
				_slimeRootUntil = Time.time + seconds;
			}
		}

		public void BeginGhostHandPull(Vector3 source)
		{
			if (!_isDead)
			{
				_ghostHandPulled = true;
				_ghostHandPullSource = source;
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = true;
				}
			}
		}

		public void UpdateGhostHandPullSource(Vector3 source)
		{
			_ghostHandPullSource = source;
		}

		public void EndGhostHandPull()
		{
			if (_ghostHandPulled)
			{
				_ghostHandPulled = false;
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = false;
				}
			}
		}

		public bool PullTowards(Vector3 src, float dist, bool blackHole = false)
		{
			if (_isDead || (blackHole && (Time.time < _ghostPullBusyUntil || Time.time < _blackHolePullReadyAt)))
			{
				return false;
			}
			Vector3 vector = src - base.transform.position;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.01f)
			{
				return false;
			}
			Vector3 vector2 = base.transform.position + vector.normalized * Mathf.Min(dist, vector.magnitude);
			if (BotPerception.WorldCapsuleBlocked(base.transform.position + Vector3.up * 1f, vector2 + Vector3.up * 1f, 0.35f))
			{
				return false;
			}
			if (!NavMesh.SamplePosition(vector2, out var hit, blackHole ? 0.25f : 1.5f, -1))
			{
				return false;
			}
			vector2 = hit.position;
			if (blackHole && (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || NavMesh.Raycast(base.transform.position, vector2, out var _, _agent.areaMask) || BotPerception.WorldCapsuleBlocked(base.transform.position + Vector3.up, vector2 + Vector3.up, 0.35f)))
			{
				return false;
			}
			if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
			{
				if (!_agent.Warp(vector2))
				{
					return false;
				}
			}
			else
			{
				base.transform.position = vector2;
			}
			if (blackHole)
			{
				_blackHolePullReadyAt = Time.time + 0.25f;
			}
			else
			{
				_ghostPullBusyUntil = Time.time + 0.2f;
			}
			return true;
		}

		private void TickGhostHandPull()
		{
			if (_isDead)
			{
				_ghostHandPulled = false;
				return;
			}
			Vector3 vector = _ghostHandPullSource - base.transform.position;
			vector.y = 0f;
			float magnitude = vector.magnitude;
			if (magnitude <= 1.8f || magnitude < 0.01f)
			{
				EndGhostHandPull();
				return;
			}
			Vector3 vector2 = vector / magnitude;
			Vector3 vector3 = base.transform.position + vector2 * Mathf.Min(2.2f * Time.deltaTime, magnitude - 1.8f);
			if (BotPerception.WorldCapsuleBlocked(base.transform.position + Vector3.up, vector3 + Vector3.up, 0.35f))
			{
				EndGhostHandPull();
				return;
			}
			if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
			{
				if (NavMesh.SamplePosition(vector3, out var hit, 1f, _agent.areaMask) && Mathf.Abs(hit.position.y - vector3.y) <= 0.8f)
				{
					vector3 = hit.position;
				}
				if (!_agent.Warp(vector3))
				{
					EndGhostHandPull();
					return;
				}
			}
			else
			{
				base.transform.position = vector3;
			}
			base.transform.rotation = Quaternion.RotateTowards(base.transform.rotation, Quaternion.LookRotation(vector2), 720f * Time.deltaTime);
		}

		public void PushAway(Vector3 from, float dist)
		{
			if (_isDead)
			{
				return;
			}
			Vector3 vector = base.transform.position - from;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.01f)
			{
				vector = new Vector3(UnityEngine.Random.Range(-1f, 1f), 0f, UnityEngine.Random.Range(-1f, 1f));
			}
			Vector3 vector2 = base.transform.position + vector.normalized * dist;
			if (!BotPerception.WorldCapsuleBlocked(base.transform.position + Vector3.up, vector2 + Vector3.up, 0.35f))
			{
				if (NavMesh.SamplePosition(vector2, out var hit, 4f, -1))
				{
					vector2 = hit.position;
				}
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.Warp(vector2);
				}
				else
				{
					base.transform.position = vector2;
				}
			}
		}

		private void Update()
		{
			if (_isDead || _match == null || (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused))
			{
				return;
			}
			TickRegenGrenade();
			_fireCooldown -= Time.deltaTime;
			if (_fireCooldown <= 0f)
			{
				_gunRecoil *= Mathf.Exp((0f - ActiveGun.RecoilRecovery) * Time.deltaTime);
			}
			_strafeFlipTimer -= Time.deltaTime;
			if (_strafeFlipTimer <= 0f)
			{
				_strafeFlipTimer = UnityEngine.Random.Range(1.2f, 2.8f);
				_strafeDir = 0f - _strafeDir;
			}
			if (_ghostHandPulled)
			{
				TickGhostHandPull();
				UpdateBodyAnimation();
				return;
			}
			bool flag = _agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.isOnOffMeshLink;
			if (_wasOnOffMesh && !flag)
			{
				_offMeshSettleUntil = Time.time + 1f;
			}
			_wasOnOffMesh = flag;
			SyncWeaponSkills(_primary);
			SyncWeaponSkills(_secondary);
			WeaponBase activeGun = ActiveGun;
			bool flag2 = _targetVisible && _target != null && Vector3.Distance(base.transform.position, _lastSeenPos) < 5f;
			if ((!activeGun.CanShoot && (!flag2 || !(_switchPrimary ? _secondary : _primary).CanShoot)) || (_target == null && activeGun.CurrentAmmo <= activeGun.MagSize / 2))
			{
				activeGun.TryStartReload();
			}
			activeGun.TickReload(Time.deltaTime * (_prog?.GetReloadSpeedMul() ?? 1f));
			_lodCheckTimer -= Time.deltaTime;
			if (_lodCheckTimer <= 0f)
			{
				_lodCheckTimer = 0.5f;
				UpdateLod();
			}
			UpdateBodyAnimation();
			UpdateHop();
			if (_hopTime > 0f)
			{
				return;
			}
			UpdateFootsteps();
			bool flag3 = IsHoldingKangarooPerch();
			bool flag4 = IsHoldingHighGround();
			if (!flag3 && !flag4)
			{
				CheckStuck();
			}
			if (_hopTime > 0f)
			{
				return;
			}
			if (Time.time < _soundTurnUntil)
			{
				Vector3 vector = _soundTurnPos - base.transform.position;
				vector.y = 0f;
				if (vector.sqrMagnitude > 0.04f)
				{
					Quaternion to = Quaternion.LookRotation(vector.normalized);
					base.transform.rotation = Quaternion.RotateTowards(base.transform.rotation, to, 240f * Time.deltaTime);
				}
				if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = true;
				}
				return;
			}
			_perceptTimer -= Time.deltaTime;
			if (_perceptTimer <= 0f)
			{
				_perceptTimer = UnityEngine.Random.Range(0.085f, 0.115f);
				try
				{
					UpdatePerception();
				}
				finally
				{
				}
			}
			TryUsePocketShop();
			if (flag3 || flag4 || (!TryHandleSupplyRun() && !TryStartKangarooPerch()))
			{
				if (_target != null)
				{
					HandleCombat(flag3, flag4);
				}
				else if (!flag3)
				{
					HandleNoTarget();
				}
			}
		}

		private void TickRegenGrenade()
		{
			if (!(_match is BiochemicalZMatch) || !_match.DamageAllowed || !_match.MercDamageAllowed || _prog == null || !_prog.SkillsEnabled || _prog.Faction != 0)
			{
				ResetRegenGrenade();
				return;
			}
			if (_regenGrenadeRound != _match.currentRound)
			{
				ResetRegenGrenade();
				_regenGrenadeRound = _match.currentRound;
				_vaccineUsed = false;
			}
			float regenGrenadeInterval = _prog.GetRegenGrenadeInterval();
			if (regenGrenadeInterval <= 0f)
			{
				if (_fragProjectile != null)
				{
					TickFragProjectile();
				}
				return;
			}
			if (_regenGrenadeAmmo >= 3)
			{
				_regenGrenadeProgress = 0f;
			}
			else
			{
				_regenGrenadeProgress += Time.deltaTime / regenGrenadeInterval;
				if (_regenGrenadeProgress >= 1f)
				{
					_regenGrenadeAmmo++;
					_regenGrenadeProgress = ((_regenGrenadeAmmo == 3) ? 0f : (_regenGrenadeProgress - 1f));
				}
			}
			if (_fragProjectile != null)
			{
				TickFragProjectile();
			}
		}

		private void ResetRegenGrenade()
		{
			_regenGrenadeRound = -1;
			_regenGrenadeProgress = 0f;
			_regenGrenadeAmmo = 0;
			ClearFragProjectile();
		}

		private static void RefillVaccineRound(WeaponBase gun)
		{
			if (!gun.InfiniteReserve)
			{
				gun.ReserveAmmo = Mathf.Min(gun.ReserveMax, gun.ReserveAmmo + 1);
			}
		}

		private void ClearFragProjectile()
		{
			if (!(_fragProjectile == null))
			{
				UnityEngine.Object.Destroy(_fragProjectile.gameObject);
				_fragProjectile = null;
			}
		}

		private bool TryThrowSkillGrenade(ZombieEnemy target, float distance)
		{
			if (!HumanSkillTacticsEnabled || !(_match is BiochemicalZMatch) || _fireCooldown > 0f || !_targetVisible || target == null || target.IsDead || target.IsPlayerProxy || target.IsSpawnInvulnerable || _wasOnOffMesh || Time.time < _disarmUntil || Time.time < _nextThrowProbe || _fragProjectile != null || distance < 4.5f || distance > 20f)
			{
				return false;
			}
			bool flag = !_vaccineUsed && _prog.HasPassive(MutationEffect.VaccineBomb);
			if (!flag && _regenGrenadeAmmo <= 0)
			{
				return false;
			}
			_nextThrowProbe = Time.time + 0.45f;
			Vector3 vector = base.transform.position + Vector3.up * 1.5f;
			Vector3 position = target.transform.position;
			if (BotPerception.WorldLineBlocked(vector, position + Vector3.up) || !BotPerception.TryFindWalkSupport(position, out var supported) || Mathf.Abs(position.y - supported.y) > 0.4f)
			{
				return false;
			}
			Vector3 vector2 = supported + Vector3.up * 0.11f;
			if (Vector3.Distance(base.transform.position, vector2) < 4.5f)
			{
				return false;
			}
			int num = 1;
			int num2 = 1;
			foreach (ZombieEnemy zombie in _match.Zombies)
			{
				if (zombie == null || zombie == target || zombie.IsDead || zombie.IsPlayerProxy || zombie.IsSpawnInvulnerable)
				{
					continue;
				}
				Vector3 vector3 = zombie.transform.position + Vector3.up;
				float num3 = Vector3.Distance(vector2, vector3);
				if (!(num3 > 6f) && BotPerception.CanSee(base.transform, vector3) && !BotPerception.WorldLineBlocked(vector2, vector3))
				{
					num2++;
					if (num3 <= 4.5f)
					{
						num++;
					}
				}
			}
			bool flag2 = (!_primary.InfiniteReserve && (float)_primary.ReserveAmmo < (float)_primary.ReserveMax * 0.6f) || (!_secondary.InfiniteReserve && (float)_secondary.ReserveAmmo < (float)_secondary.ReserveMax * 0.6f);
			bool flag3 = flag && (num2 >= 2 || (flag2 && distance >= 9f));
			if (!flag3 && (_regenGrenadeAmmo <= 0 || (num < 2 && distance > 9f && (_regenGrenadeAmmo < 3 || distance > 14f))))
			{
				return false;
			}
			Vector3 vector4 = vector2 - vector;
			float num4 = Mathf.Clamp(new Vector2(vector4.x, vector4.z).magnitude / 14f, 0.35f, 1.5f);
			Vector3 vector5 = vector4 / num4 + Vector3.up * (9f * num4);
			Vector3 from = vector;
			for (int i = 1; i <= 12; i++)
			{
				float num5 = num4 * (float)i / 12f;
				Vector3 vector6 = vector + vector5 * num5 - Vector3.up * (9f * num5 * num5);
				if (FragSegmentBlocked(from, vector6, out var _))
				{
					return false;
				}
				from = vector6;
			}
			_fragFlightTime = num4;
			_fragStart = vector;
			_fragVelocity = vector5;
			_fragAge = 0f;
			GameObject gameObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
			gameObject.name = (flag3 ? "BOT_Vaccine_Projectile" : "BOT_Frag_Projectile");
			_projectileIsVaccine = flag3;
			gameObject.GetComponent<Collider>().enabled = false;
			_fragProjectile = gameObject.transform;
			_fragProjectile.position = vector;
			_fragProjectile.localScale = Vector3.one * 0.14f;
			if (flag3)
			{
				_vaccineUsed = true;
			}
			else
			{
				_regenGrenadeAmmo--;
			}
			_fireCooldown = Mathf.Max(_fireCooldown, 0.45f);
			return true;
		}

		private bool FragSegmentBlocked(Vector3 from, Vector3 to, out float nearest)
		{
			nearest = float.MaxValue;
			Vector3 vector = to - from;
			float magnitude = vector.magnitude;
			if (magnitude < 0.001f)
			{
				return false;
			}
			int num = Physics.SphereCastNonAlloc(from, 0.07f, vector / magnitude, _shotBuf, magnitude, ~LayerMask.GetMask("MinimapHidden", "ViewModel"), QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num; i++)
			{
				RaycastHit raycastHit = _shotBuf[i];
				if (!(raycastHit.collider == null) && !ZombieEnemy.IsWallProbe(raycastHit.collider) && !BotPerception.IsCharacterCollider(raycastHit.collider))
				{
					nearest = Mathf.Min(nearest, raycastHit.distance);
				}
			}
			if (num == _shotBuf.Length && nearest == float.MaxValue)
			{
				nearest = 0f;
			}
			return nearest < float.MaxValue;
		}

		private void TickFragProjectile()
		{
			float fragAge = _fragAge;
			_fragAge += Time.deltaTime;
			if (fragAge < _fragFlightTime)
			{
				float num = Mathf.Min(_fragAge, _fragFlightTime);
				Vector3 vector = _fragStart + _fragVelocity * num - Vector3.up * (9f * num * num);
				Vector3 position = _fragProjectile.position;
				Vector3 vector2 = vector - position;
				float magnitude = vector2.magnitude;
				if (magnitude > 0.001f)
				{
					Vector3 vector3 = vector2 / magnitude;
					if (FragSegmentBlocked(position, vector, out var nearest))
					{
						vector = position + vector3 * Mathf.Max(0f, nearest - 0.01f);
						_fragFlightTime = num;
					}
				}
				_fragProjectile.position = vector;
			}
			if (!(_fragAge < 2.6f))
			{
				Vector3 position2 = _fragProjectile.position;
				ClearFragProjectile();
				if (_projectileIsVaccine)
				{
					BioZZone.Spawn(BioZZone.Kind.Vaccine, position2, _prog.SkillLevelScale(), null, this);
				}
				else
				{
					ExplodeRegenGrenade(position2);
				}
			}
		}

		private void ExplodeRegenGrenade(Vector3 center)
		{
			FpsSfx.PlayThrowableExplosion(center, ThrowableKind.Frag);
			ZombieFx.Explosion(center, 1.2f);
			ZombieFx.Blood(center, Vector3.up, 6);
			_fragVictims.Clear();
			Collider[] array = Physics.OverlapSphere(center, 4.5f);
			foreach (Collider collider in array)
			{
				if (!_match.DamageAllowed)
				{
					break;
				}
				ZombieEnemy componentInParent = collider.GetComponentInParent<ZombieEnemy>();
				if (!(componentInParent == null) && !componentInParent.IsDead && !componentInParent.IsPlayerProxy && !componentInParent.IsSpawnInvulnerable && !BotPerception.WorldLineBlocked(center, collider.ClosestPoint(center)) && _fragVictims.Add(componentInParent))
				{
					float num = Vector3.Distance(center, componentInParent.transform.position);
					float dmg = 800f * Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(num / 4.5f));
					componentInParent.TakeDamage(dmg, collider.ClosestPoint(center), fromMelee: false, 0f, WeaponKind.Throwable, BotId);
					if (componentInParent.IsDead)
					{
						Kills++;
						_match.OnBotKill(this);
					}
					_prog.AddDamageXp(dmg);
					_prog.AddEnergyDealt(dmg);
				}
			}
			_fragVictims.Clear();
		}

		private bool TryHandleSupplyRun()
		{
			if (_isGhostHunter || ActiveGun.InfiniteReserve)
			{
				return false;
			}
			if ((float)(ActiveGun.CurrentAmmo + ActiveGun.ReserveAmmo) > (float)ActiveGun.MagSize * 0.3f && ReserveRatio > 0.3f)
			{
				return false;
			}
			if (ActiveGun.IsReloading && ActiveGun.CurrentAmmo > 0)
			{
				return false;
			}
			Vector3? vector = _match.FindNearestSupplyCrate(base.transform.position, 60f);
			if (!vector.HasValue)
			{
				return false;
			}
			float num = Vector3.Distance(base.transform.position, vector.Value);
			if (_target != null)
			{
				Vector3 b = (_targetVisible ? _target.transform.position : _lastSeenPos);
				float num2 = Vector3.Distance(base.transform.position, b);
				if (_targetVisible && num2 < 8f && _hp < MaxHpLive * 0.65f)
				{
					return false;
				}
				if (num2 < 5f && num > 12f)
				{
					return false;
				}
				if (_targetVisible && num2 < 3.5f && !ActiveGun.CanShoot && ActiveGun.ReserveAmmo == 0)
				{
					return false;
				}
			}
			MoveTo(vector.Value, (num < 12f) ? 3.8f : 6f);
			if (_target != null && _targetVisible && ActiveGun.CanShoot && _fireCooldown <= 0f)
			{
				FireAt(_target);
			}
			return true;
		}

		private void UpdateLod()
		{
			if (_anim == null)
			{
				return;
			}
			Camera main = Camera.main;
			if (!(main == null))
			{
				AnimatorCullingMode animatorCullingMode = ((Vector3.Distance(main.transform.position, base.transform.position) > 40f) ? AnimatorCullingMode.CullUpdateTransforms : AnimatorCullingMode.AlwaysAnimate);
				if (_anim.cullingMode != animatorCullingMode)
				{
					_anim.cullingMode = animatorCullingMode;
				}
			}
		}

		private void OnHeardSound(Vector3 pos, float radius)
		{
			if (!(Vector3.Distance(base.transform.position, pos) > radius))
			{
				_soundPos = pos;
				_soundTime = Time.time;
				Vector3 to = pos - base.transform.position;
				to.y = 0f;
				if (_target == null && to.sqrMagnitude > 1f && Vector3.Angle(base.transform.forward, to) > 90f)
				{
					_soundTurnPos = pos;
					_soundTurnUntil = Time.time + 0.6f;
				}
			}
		}

		private bool IsLastManStanding()
		{
			if (Time.time < _lmsCheckTimer)
			{
				return _lmsCached;
			}
			_lmsCheckTimer = Time.time + 1f;
			IReadOnlyList<MercAIController> mercs = _match.Mercs;
			for (int i = 0; i < mercs.Count; i++)
			{
				MercAIController mercAIController = mercs[i];
				if (mercAIController != null && !mercAIController.IsDead && mercAIController != this)
				{
					_lmsCached = false;
					return false;
				}
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			_lmsCached = instance == null || instance.IsDead || instance.IsZombieForm;
			return _lmsCached;
		}

		private void UpdatePerception()
		{
			IReadOnlyList<ZombieEnemy> zombies = _match.Zombies;
			ZombieEnemy zombieEnemy = null;
			float num = -1f;
			bool flag = false;
			int num2 = 0;
			Vector3 vector = Vector3.zero;
			float num3 = 0f;
			for (int i = 0; i < zombies.Count; i++)
			{
				ZombieEnemy zombieEnemy2 = zombies[i];
				if (zombieEnemy2 == null || zombieEnemy2.IsDead)
				{
					continue;
				}
				float num4 = Vector3.Distance(base.transform.position, zombieEnemy2.transform.position);
				float num5 = 50f * (1f - num4 / 80f);
				bool flag2 = num4 <= 80f && CanSeeCombatTarget(zombieEnemy2);
				bool flag3 = zombieEnemy2 == _target && Time.time - _lastSeenTime <= 6f;
				if (!flag2 && !flag3)
				{
					continue;
				}
				if (flag2 && num4 <= 16f)
				{
					Vector3 to = zombieEnemy2.transform.position - base.transform.position;
					to.y = 0f;
					num2++;
					if (vector == Vector3.zero)
					{
						vector = ((to.sqrMagnitude > 0.01f) ? to.normalized : base.transform.forward);
					}
					else if (to.sqrMagnitude > 0.01f)
					{
						float num6 = Vector3.Angle(vector, to);
						if (num6 > num3)
						{
							num3 = num6;
						}
					}
				}
				if (!flag2)
				{
					num5 = 50f * (1f - Mathf.Clamp01(Vector3.Distance(base.transform.position, _lastSeenPos) / 80f));
				}
				num5 = ((!flag2) ? (num5 - 20f) : (num5 + 25f));
				if (flag2 && zombieEnemy2 == _hateTarget)
				{
					num5 += 12f;
				}
				if (_match.Squad != null && zombieEnemy2 == _match.Squad.FocusTarget && flag2)
				{
					num5 += 10f;
				}
				if (flag2 && zombieEnemy2 == _target && _targetVisible)
				{
					num5 += 8f;
				}
				if (flag2 && !zombieEnemy2.IsPlayerProxy && zombieEnemy2.HpValue <= ActiveGun.Damage * 2f)
				{
					num5 += 7f;
				}
				if (flag2 && num4 < 4f)
				{
					num5 += 24f;
				}
				if (num5 > num)
				{
					num = num5;
					zombieEnemy = zombieEnemy2;
					flag = flag2;
				}
			}
			_visibleThreats = num2;
			_threatSpanDeg = num3;
			_sandwiched = num2 >= 2 && num3 >= 100f;
			if (zombieEnemy != _target)
			{
				_target = zombieEnemy;
				_acquiredTime = Time.time;
				_targetVisible = false;
			}
			if (_target == null)
			{
				return;
			}
			if (flag)
			{
				if (!_targetVisible)
				{
					_acquiredTime = Time.time;
				}
				_targetVisible = true;
				_lastSeenPos = _target.transform.position;
				_lastSeenTime = Time.time;
			}
			else
			{
				_targetVisible = false;
				float num7 = 6f * (2f - _profile.aggression);
				if (Time.time - _lastSeenTime > num7)
				{
					if (_target == _hateTarget)
					{
						_hateTarget = null;
					}
					_target = null;
				}
			}
			if (_hateTarget != null && _hateTarget.IsDead)
			{
				_hateTarget = null;
			}
		}

		private void HandleNoTarget()
		{
			SquadCoordinator squad = _match.Squad;
			FpsPlayerController instance = FpsPlayerController.Instance;
			SquadCoordinator.Role role = ((squad != null) ? squad.GetRole(this) : SquadCoordinator.Role.Assault);
			bool flag = squad != null && squad.InfectionStarted;
			bool flag2 = IsLastManStanding();
			if (IsHoldingHighGround())
			{
				Vector3 goal = ((instance != null && !instance.IsDead) ? instance.transform.position : (base.transform.position + base.transform.forward * 3f));
				if (TryLeaveHighGround(goal, 6f))
				{
					return;
				}
			}
			if (flag)
			{
				if (Time.time >= _teamHoldProbeAt)
				{
					_teamHoldProbeAt = Time.time + 0.7f;
					_teamHoldValid = TryGetTeamHoldPoint(out _teamHoldPoint, out var _);
				}
				if (_teamHoldValid)
				{
					if (FlatDistanceXZ(base.transform.position, _teamHoldPoint) <= 4.2f && Mathf.Abs(_teamHoldPoint.y - base.transform.position.y) <= 1.3f)
					{
						if (!TryStartHighGroundPerch(default(Vector3)) && _agent != null && _agent.enabled && _agent.isOnNavMesh)
						{
							_agent.isStopped = true;
						}
						return;
					}
					if (TryGetHoldApproach(_teamHoldPoint, out var approach))
					{
						if (FlatDistanceXZ(base.transform.position, approach) > 1f || Mathf.Abs(approach.y - base.transform.position.y) > 0.8f)
						{
							MoveTo(approach, (role == SquadCoordinator.Role.Guardian) ? 4.8f : 3.8f);
						}
						else if (!TryStartHighGroundPerch(default(Vector3)) && _agent != null && _agent.enabled && _agent.isOnNavMesh)
						{
							_agent.isStopped = true;
						}
						return;
					}
				}
			}
			if (flag && role == SquadCoordinator.Role.Guardian && instance != null && !instance.IsDead && Vector3.Distance(base.transform.position, instance.transform.position) > 14f)
			{
				MoveTo(GuardianPost(squad.GuardAnchor, 6f));
				return;
			}
			if (flag && squad != null && squad.RegroupActive && role != SquadCoordinator.Role.Scout)
			{
				MoveTo(GuardianPost(squad.RegroupPoint, 4f));
				return;
			}
			float num = ((flag && role == SquadCoordinator.Role.Scout) ? 8f : (flag2 ? 10f : 4f));
			float num2 = Vector3.Distance(base.transform.position, _soundPos);
			if (flag && num2 > (flag2 ? 6f : 3f) && Time.time - _soundTime < num)
			{
				MoveTo(_soundPos, flag2 ? 2.28f : 3.8f);
				return;
			}
			_wanderTimer -= Time.deltaTime;
			bool flag3 = Vector3.Distance(base.transform.position, _wanderDest) < 1.5f;
			if (_wanderTimer <= 0f || flag3 || _wanderDest == default(Vector3))
			{
				_wanderTimer = (flag2 ? UnityEngine.Random.Range(4f, 7f) : UnityEngine.Random.Range(3f, 6f));
				_wanderDest = PickWanderPoint(role, instance, flag2 ? 8f : 16f);
			}
			MoveTo(_wanderDest, flag2 ? 2.28f : 3.23f);
		}

		private void UpdateBodyAnimation()
		{
			if (_anim == null)
			{
				return;
			}
			if (_hopTime > 0f)
			{
				_anim.SetFloat("Walk", 0f);
				return;
			}
			Vector3 vector = ((_agent != null && _agent.enabled && _agent.isOnNavMesh) ? _agent.velocity : Vector3.zero);
			Vector3 vector2 = base.transform.position - _lastAnimPos;
			vector2.y = 0f;
			_lastAnimPos = base.transform.position;
			float b = ((Time.deltaTime > 0.001f) ? (vector2.magnitude / Time.deltaTime) : 0f);
			float num = Mathf.Max(vector.magnitude, b);
			bool flag = num > 0.4f;
			_anim.SetFloat("Walk", flag ? Mathf.Clamp01(num / 6f) : 0f);
			WeaponBase activeGun = ActiveGun;
			bool reloading = activeGun != null && activeGun.IsReloading;
			bool shooting = Time.time < _shotAnimUntil;
			bool combatVisible = _targetVisible && _target != null;
			if (combatVisible && (reloading || !flag))
			{
				_crouchHoldUntil = Time.time + 1.1f;
			}
			else if (flag)
			{
				_crouchHoldUntil = 0f;
			}
			bool crouch = Time.time < _crouchHoldUntil;
			bool restartShot = shooting && _shotSerial != _shotAnimSerial;
			if (restartShot)
			{
				_shotAnimSerial = _shotSerial;
			}
			string text;
			if (shooting)
			{
				text = (crouch ? "CrouchShoot" : "Shoot");
			}
			else if (flag)
			{
				text = (crouch ? "CrouchWalk" : "Walk");
			}
			else if (reloading)
			{
				text = (crouch ? "CrouchReload" : "Reload");
			}
			else
			{
				text = (crouch ? "CrouchIdle" : "Idle");
			}
			if (!_anim.HasState(0, Animator.StringToHash(text)))
			{
				text = (flag ? "Walk" : "Idle");
			}
			if (text != _animState || restartShot)
			{
				float fade = ((text == "Shoot" || text == "CrouchShoot") ? 0.05f : (crouch ? 0.14f : 0.18f));
				_animState = text;
				_anim.CrossFadeInFixedTime(text, fade, 0);
			}
			if ((text == "Reload" || text == "CrouchReload") && activeGun != null)
			{
				_anim.speed = Mathf.Clamp(3f / Mathf.Max(0.6f, activeGun.ReloadTime), 0.8f, 2.2f);
			}
			else
			{
				_anim.speed = ((flag && !crouch && !shooting) ? Mathf.Clamp(num / 4.5f, 0.85f, 1.6f) : 1f);
			}
		}

		private void UpdateFootsteps()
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
			float num = ((magnitude > 5.5f) ? 2.4f : 1.9f);
			if (!(_footstepMeter < num))
			{
				_footstepMeter = 0f;
				FpsSfx.PlayFootstepAt(base.transform.position, zombieForm: false, (magnitude > 5.5f) ? 1.15f : 1f);
			}
		}

		private void CheckStuck()
		{
			if (Time.time < _bodyContactUntil)
			{
				_stuckTimer = 0f;
				_stuckPos = base.transform.position;
				return;
			}
			if (!(_agent != null) || !_agent.enabled || !_agent.isOnNavMesh || !(_agent.remainingDistance > 1.5f) || !(_hopTime <= 0f))
			{
				_stuckTimer = 0f;
				_stuckPos = base.transform.position;
				return;
			}
			_ledgeProbeTimer -= Time.deltaTime;
			if (_ledgeProbeTimer <= 0f)
			{
				_ledgeProbeTimer = 0.3f;
				if (TryLedgeHop())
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
			if (_stuckTimer >= 1.2f)
			{
				if (Vector3.Distance(base.transform.position, _stuckPos) < 0.35f && BotPerception.FindVaultPoint(base.transform.position, _destination, out var vault))
				{
					TryStartHop(vault);
				}
				_stuckTimer = 0f;
				_stuckPos = base.transform.position;
			}
		}

		private bool TryLedgeHop()
		{
			if (Time.time < _nextLedgeHopTry || _hopTime > 0f)
			{
				return false;
			}
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			{
				return false;
			}
			Vector3 dir = _destination - base.transform.position;
			dir.y = 0f;
			if (dir.sqrMagnitude < 0.25f)
			{
				return false;
			}
			if (!BotPerception.TryFindLedgeCrossing(base.transform.position, dir, 1.1f, out var landing, out var _))
			{
				return false;
			}
			_nextLedgeHopTry = Time.time + 1.2f;
			return TryStartHop(landing);
		}

		internal void ApplySkullLaunch(Vector3 center, float force)
		{
			if (!(_agent == null) && _agent.enabled && _agent.isOnNavMesh)
			{
				Vector3 vector = base.transform.position - center;
				vector.y = 0f;
				if (!NavMesh.SamplePosition(base.transform.position + vector.normalized * (force * 0.18f), out var hit, 0.75f, _agent.areaMask) || !TryStartHop(hit.position))
				{
					TryStartHop(base.transform.position);
				}
			}
		}

		private bool TryStartHop(Vector3 landing, bool highGroundHold = false)
		{
			if (_hopTime > 0f || landing.y - base.transform.position.y > 1.1f)
			{
				return false;
			}
			CapsuleCollider component = GetComponent<CapsuleCollider>();
			if (component == null || !BotPerception.JumpPathClear(base.transform.position, landing, 1.1f, component.bounds.extents.x, component.bounds.size.y))
			{
				return false;
			}
			if (highGroundHold)
			{
				if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink)
				{
					return false;
				}
				if (!BotPerception.TryFindWalkSupport(landing, out var supported) || Mathf.Abs(supported.y - landing.y) > 0.3f)
				{
					return false;
				}
				landing = supported;
				if (!HasSafeHighGroundExit(landing, component))
				{
					return false;
				}
				_hopIsPerch = true;
			}
			else
			{
				_hopIsPerch = false;
				if (MapNavMeshBaker.UsesGoldSrcSpawnProbes)
				{
					if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || !NavMesh.SamplePosition(landing, out var hit, 0.25f, _agent.areaMask))
					{
						return false;
					}
					NavMeshPath navMeshPath = new NavMeshPath();
					if (!_agent.CalculatePath(hit.position, navMeshPath) || navMeshPath.status != 0)
					{
						return false;
					}
					landing = hit.position;
				}
			}
			BeginHop(landing, 0.45f);
			return true;
		}

		private bool HasSafeHighGroundExit(Vector3 feet, CapsuleCollider body)
		{
			float radius = Mathf.Max(body.bounds.extents.x, body.bounds.extents.z);
			float y = body.bounds.size.y;
			if (!BotPerception.TryFindDropLanding(feet, base.transform.position, 0.45f, 8f, 5.5f, radius, y, out var landing, out var _, requireTargetProgress: false))
			{
				return false;
			}
			int areaMask = ((_agent != null) ? _agent.areaMask : (-1));
			if (NavMesh.SamplePosition(landing, out var hit, 1f, areaMask))
			{
				return Mathf.Abs(hit.position.y - landing.y) <= 0.35f;
			}
			return false;
		}

		private bool TryStartGlideShortcut(Vector3 goal)
		{
			if (!HumanSkillTacticsEnabled || !_prog.HasGlide || Time.time < _nextGlideProbe || Time.time < _slimeRootUntil || Time.time < _offMeshSettleUntil || _hopTime > 0f || _agent == null || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink)
			{
				return false;
			}
			SquadCoordinator squad = _match.Squad;
			if (squad != null && squad.GetRole(this) == SquadCoordinator.Role.Guardian)
			{
				return false;
			}
			Vector3 position = base.transform.position;
			Vector3 vector = goal - position;
			vector.y = 0f;
			if (vector.sqrMagnitude < 9f)
			{
				return false;
			}
			_nextGlideProbe = Time.time + 1.5f;
			CapsuleCollider component = GetComponent<CapsuleCollider>();
			if (component == null || !component.enabled)
			{
				return false;
			}
			float radius = Mathf.Max(component.bounds.extents.x, component.bounds.extents.z);
			float y = component.bounds.size.y;
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			int layerMask = ~LayerMask.GetMask("ViewModel", "MinimapHidden");
			if (_kangarooPath == null)
			{
				_kangarooPath = new NavMeshPath();
			}
			for (int i = 2; i <= 4; i++)
			{
				if (!Physics.Raycast(position + vector.normalized * i + Vector3.up * 0.25f, Vector3.down, out var hitInfo, 3.25f, layerMask, QueryTriggerInteraction.Ignore) || hitInfo.normal.y < 0.75f || !NavMesh.SamplePosition(hitInfo.point, out var hit, 0.22f, filter))
				{
					continue;
				}
				Vector3 position2 = hit.position;
				float num = position.y - position2.y;
				if (!(num < 0.8f) && !(num > 3f) && !(Vector3.Distance(position2, goal) >= Vector3.Distance(position, goal)) && KangarooLandingClear(position2, radius, y) && _agent.CalculatePath(position2, _kangarooPath) && _kangarooPath.status == NavMeshPathStatus.PathComplete)
				{
					float num2 = 0f;
					Vector3 a = position;
					Vector3[] corners = _kangarooPath.corners;
					foreach (Vector3 vector2 in corners)
					{
						num2 += Vector3.Distance(a, vector2);
						a = vector2;
					}
					if (!(num2 < Vector3.Distance(position, position2) * 2f + 2f) && BotPerception.JumpPathClear(position, position2, 1.1f, radius, y))
					{
						_glideShortcut = true;
						_hopIsPerch = false;
						BeginHop(position2, 0.45f);
						return true;
					}
				}
			}
			return false;
		}

		private void BeginHop(Vector3 landing, float duration)
		{
			_hopFrom = base.transform.position;
			_hopTo = landing;
			_hopTime = duration;
			_hopUpdatePosition = _agent == null || !_agent.enabled || _agent.updatePosition;
			if (_agent != null && _agent.enabled)
			{
				_agent.isStopped = true;
				_agent.updatePosition = false;
			}
			if (_anim != null && _anim.HasState(0, Animator.StringToHash("Jump")))
			{
				_anim.CrossFadeInFixedTime("Jump", 0.08f, 0);
				_anim.speed = 2f;
			}
		}

		private void UpdateHop()
		{
			if (_hopTime <= 0f)
			{
				return;
			}
			if (_kangarooHopDuration <= 0f && (_prog?.HasGlide ?? false))
			{
				_hopTime = BotPerception.AdvanceGlideHop(_hopFrom, _hopTo, 1.1f, 0.45f, _hopTime, Time.deltaTime, _prog.GetGlideFallSpeed(1.6f));
			}
			else
			{
				_hopTime = Mathf.Max(0f, _hopTime - Time.deltaTime);
			}
			if (_kangarooHopDuration > 0f)
			{
				UpdateKangarooHop();
				return;
			}
			Vector3 vector = BotPerception.JumpPoint(_hopFrom, _hopTo, 1.1f, 1f - _hopTime / 0.45f);
			if (_glideShortcut)
			{
				CapsuleCollider component = GetComponent<CapsuleCollider>();
				if (component == null || !BotPerception.StandingMoveClear(base.transform.position, vector, Mathf.Max(component.bounds.extents.x, component.bounds.extents.z), component.bounds.size.y))
				{
					_hopTime = 0f;
					_hopTo = _hopFrom;
					vector = _hopFrom;
				}
			}
			base.transform.position = vector;
			if (_hopTime > 0f)
			{
				return;
			}
			_glideShortcut = false;
			Vector3 supported;
			bool flag = BotPerception.TryFindWalkSupport(_hopTo, out supported);
			if (!flag)
			{
				supported = _hopTo;
			}
			if (_agent != null)
			{
				NavMeshHit hit2;
				if (_agent.enabled && _agent.isOnNavMesh)
				{
					_agent.updatePosition = _hopUpdatePosition;
					if (flag && NavMesh.SamplePosition(supported, out var hit, 0.35f, _agent.areaMask) && Mathf.Abs(hit.position.y - supported.y) <= 0.25f && _agent.Warp(hit.position))
					{
						supported = hit.position;
						_agent.isStopped = false;
					}
					else if (_hopIsPerch && flag)
					{
						_agent.enabled = false;
					}
					else if (_agent.Warp(_hopTo))
					{
						supported = _hopTo;
						_agent.isStopped = false;
					}
					else
					{
						base.transform.position = _hopFrom;
						_agent.Warp(_hopFrom);
						supported = _hopFrom;
					}
				}
				else if (flag && NavMesh.SamplePosition(supported, out hit2, 0.6f, _agent.areaMask) && Mathf.Abs(hit2.position.y - supported.y) <= 0.3f)
				{
					_agent.enabled = true;
					_agent.updatePosition = true;
					if (_agent.Warp(hit2.position))
					{
						supported = hit2.position;
						_agent.isStopped = false;
					}
					else
					{
						_agent.enabled = false;
					}
				}
			}
			base.transform.position = supported;
			float height;
			bool flag2 = (_onPerch = _hopIsPerch && flag && BotPerception.TryGetHoldHeight(supported, out height));
			_perchPos = (flag2 ? supported : Vector3.zero);
			if (flag2)
			{
				_perchProbeAt = Time.time + 1.2f;
			}
			_hopIsPerch = false;
			_hasGroundPosition = false;
			_animState = "";
		}

		private bool IsHoldingHighGround()
		{
			if (!_onPerch || _hopTime > 0f || _kangarooHoldUntil > 0f)
			{
				return false;
			}
			Vector3 position = base.transform.position;
			if (FlatDistanceXZ(position, _perchPos) > 1.2f || Mathf.Abs(position.y - _perchPos.y) > 0.7f)
			{
				_onPerch = false;
				return false;
			}
			return true;
		}

		private void ClearPerch()
		{
			_onPerch = false;
			_perchPos = Vector3.zero;
			_perchProbeAt = Mathf.Max(_perchProbeAt, Time.time + 0.6f);
		}

		private bool ShouldSeekHighGround(Vector3 tPos, float dist)
		{
			if (Time.time < _perchProbeAt)
			{
				return false;
			}
			if (_isGhostHunter || _hopTime > 0f)
			{
				return false;
			}
			if (Time.time < _slimeRootUntil || Time.time < _offMeshSettleUntil)
			{
				return false;
			}
			SquadCoordinator squadCoordinator = ((_match != null) ? _match.Squad : null);
			if (squadCoordinator == null || !squadCoordinator.InfectionStarted || _match.IsEnded)
			{
				return false;
			}
			if (!_targetVisible || Time.time - _lastSeenTime > 1.5f)
			{
				return false;
			}
			if (dist > 18f && !_sandwiched)
			{
				return false;
			}
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink)
			{
				return false;
			}
			return true;
		}

		private bool TryStartHighGroundPerch(Vector3 threatPos)
		{
			if (Time.time < _perchProbeAt || _hopTime > 0f || _isGhostHunter)
			{
				return false;
			}
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink)
			{
				return false;
			}
			if (Time.time < _slimeRootUntil || Time.time < _offMeshSettleUntil)
			{
				return false;
			}
			_perchProbeAt = Time.time + UnityEngine.Random.Range(0.65f, 0.95f);
			CapsuleCollider component = GetComponent<CapsuleCollider>();
			if (component == null || !component.enabled)
			{
				return false;
			}
			float radius = Mathf.Max(component.bounds.extents.x, component.bounds.extents.z);
			float y = component.bounds.size.y;
			if (!BotPerception.TryFindHighGroundPerch(base.transform.position, threatPos, 1.05f, 4.6f, 1.1f, radius, y, out var perch, out var _))
			{
				return false;
			}
			if (!TryStartHop(perch, highGroundHold: true))
			{
				return false;
			}
			Vector3 forward = perch - base.transform.position;
			forward.y = 0f;
			if (forward.sqrMagnitude > 0.01f)
			{
				base.transform.rotation = Quaternion.LookRotation(forward);
			}
			return true;
		}

		private bool TryLeaveHighGround(Vector3 goal, float speed)
		{
			if (!IsHoldingHighGround())
			{
				_onPerch = false;
				return false;
			}
			if (_hopTime > 0f)
			{
				return true;
			}
			if (Time.time < _perchExitRetryAt)
			{
				return true;
			}
			_perchExitRetryAt = Time.time + 0.4f;
			if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
			{
				if (_perchPath == null)
				{
					_perchPath = new NavMeshPath();
				}
				NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
				navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
				navMeshQueryFilter.areaMask = _agent.areaMask;
				NavMeshQueryFilter filter = navMeshQueryFilter;
				if (NavMesh.SamplePosition(goal, out var hit, 1.5f, filter) && NavMesh.CalculatePath(base.transform.position, hit.position, filter, _perchPath) && _perchPath.status == NavMeshPathStatus.PathComplete)
				{
					ClearPerch();
					_destTimer = 0f;
					return false;
				}
			}
			CapsuleCollider component = GetComponent<CapsuleCollider>();
			if (component == null)
			{
				return true;
			}
			float radius = Mathf.Max(component.bounds.extents.x, component.bounds.extents.z);
			float y = component.bounds.size.y;
			if (!BotPerception.TryFindDropLanding(base.transform.position, goal, 0.45f, 8f, 6f, radius, y, out var landing, out var _, requireTargetProgress: false))
			{
				return true;
			}
			int areaMask = ((_agent != null) ? _agent.areaMask : (-1));
			if (!NavMesh.SamplePosition(landing, out var hit2, 1f, areaMask) || Mathf.Abs(hit2.position.y - landing.y) > 0.35f)
			{
				return true;
			}
			landing = hit2.position;
			ClearPerch();
			_hopIsPerch = false;
			_destTimer = 0f;
			BeginHop(landing, 0.45f);
			return true;
		}

		private bool TryGetTeamHoldPoint(out Vector3 hold, out float holdHeight)
		{
			hold = Vector3.zero;
			holdHeight = 0f;
			if (_match == null)
			{
				return false;
			}
			Vector3 position = base.transform.position;
			float best = 30f;
			Vector3 bestPos = Vector3.zero;
			float bestHeight = 0f;
			bool found = false;
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && !instance.IsZombieForm)
			{
				ConsiderTeamHold(instance.transform.position, position, ref best, ref bestPos, ref bestHeight, ref found);
			}
			IReadOnlyList<MercAIController> mercs = _match.Mercs;
			for (int i = 0; i < mercs.Count; i++)
			{
				MercAIController mercAIController = mercs[i];
				if (!(mercAIController == null) && !mercAIController.IsDead && !(mercAIController == this))
				{
					ConsiderTeamHold(mercAIController.transform.position, position, ref best, ref bestPos, ref bestHeight, ref found);
				}
			}
			if (!found)
			{
				return false;
			}
			hold = bestPos;
			holdHeight = bestHeight;
			return true;
		}

		private static void ConsiderTeamHold(Vector3 pos, Vector3 from, ref float best, ref Vector3 bestPos, ref float bestHeight, ref bool found)
		{
			float num = FlatDistanceXZ(from, pos);
			if (!(num >= best) && !(num < 1.6f) && BotPerception.TryGetHoldHeight(pos, out var height) && !(height < 0.5f))
			{
				best = num;
				bestPos = pos;
				bestHeight = height;
				found = true;
			}
		}

		private bool TryGetHoldApproach(Vector3 hold, out Vector3 approach)
		{
			approach = hold;
			Vector3 position = base.transform.position;
			Vector3 vector = position - hold;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.01f)
			{
				vector = -base.transform.forward;
			}
			vector.Normalize();
			int areaMask = ((_agent != null) ? _agent.areaMask : (-1));
			bool flag = _agent != null && _agent.enabled && _agent.isOnNavMesh;
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = ((_agent != null) ? _agent.agentTypeID : 0);
			navMeshQueryFilter.areaMask = areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			if (_perchPath == null)
			{
				_perchPath = new NavMeshPath();
			}
			float[] array = new float[4] { 1.8f, 2.4f, 3f, 3.6f };
			float[] array2 = new float[10] { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 120f, -120f, 180f };
			for (int i = 0; i < array.Length; i++)
			{
				for (int j = 0; j < array2.Length; j++)
				{
					Vector3 vector2 = Quaternion.AngleAxis(array2[j], Vector3.up) * vector;
					Vector3 sourcePosition = hold + vector2 * array[i];
					sourcePosition.y = position.y;
					if (NavMesh.SamplePosition(sourcePosition, out var hit, 1.5f, areaMask) && !(Mathf.Abs(hit.position.y - position.y) > 1.5f) && (!flag || (NavMesh.CalculatePath(position, hit.position, filter, _perchPath) && _perchPath.status == NavMeshPathStatus.PathComplete)))
					{
						approach = hit.position;
						return true;
					}
				}
			}
			return false;
		}

		private bool TryGetTeamHoldApproachNear(out Vector3 approach)
		{
			approach = Vector3.zero;
			if (_match == null || _match.Squad == null || !_match.Squad.InfectionStarted)
			{
				return false;
			}
			if (Time.time >= _teamHoldProbeAt)
			{
				_teamHoldProbeAt = Time.time + 0.7f;
				_teamHoldValid = TryGetTeamHoldPoint(out _teamHoldPoint, out var _);
			}
			if (!_teamHoldValid)
			{
				return false;
			}
			if (FlatDistanceXZ(_teamHoldPoint, base.transform.position) > 20f)
			{
				return false;
			}
			return TryGetHoldApproach(_teamHoldPoint, out approach);
		}

		private bool CanUseKangarooPerch()
		{
			SquadCoordinator squadCoordinator = _match?.Squad;
			if (squadCoordinator != null && !_match.InWarmup && !_match.IsEnded && squadCoordinator.InfectionStarted && squadCoordinator.GetRole(this) != SquadCoordinator.Role.Guardian && _prog != null && _prog.SkillsEnabled && _prog.Faction == SkillFaction.Human && _prog.HasPassive(MutationEffect.JumpHeight))
			{
				return _prog.GetJumpHeightMul() > 1f;
			}
			return false;
		}

		private bool IsHoldingKangarooPerch()
		{
			if (_kangarooHoldUntil <= 0f)
			{
				return false;
			}
			if (Time.time < _kangarooHoldUntil && _kangarooRound == _match.currentRound && CanUseKangarooPerch() && _agent != null && _agent.enabled && _agent.isOnNavMesh && (base.transform.position - _kangarooPerch).sqrMagnitude <= 0.42249995f)
			{
				return true;
			}
			_kangarooHoldUntil = 0f;
			_destTimer = 0f;
			_wanderTimer = 0f;
			_nextKangarooProbe = Time.time + 5f;
			return false;
		}

		private bool TryStartKangarooPerch()
		{
			if (Time.time < _nextKangarooProbe || !CanUseKangarooPerch() || Time.time < _slimeRootUntil || _agent == null || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink || Time.time < _offMeshSettleUntil)
			{
				return false;
			}
			_nextKangarooProbe = Time.time + UnityEngine.Random.Range(1.8f, 2.6f);
			CapsuleCollider component = GetComponent<CapsuleCollider>();
			if (component == null || !component.enabled)
			{
				return false;
			}
			float num = Mathf.Max(component.bounds.extents.x, component.bounds.extents.z);
			float y = component.bounds.size.y;
			Vector3 position = base.transform.position;
			if (!BotPerception.TryFindWalkSupport(position, out var supported) || Mathf.Abs(position.y - supported.y) > 0.15f)
			{
				return false;
			}
			float num2 = 5f * _prog.GetJumpHeightMul();
			float num3 = num2 * num2 / 30f - 0.06f;
			if (num3 <= 1.14f)
			{
				return false;
			}
			float num4 = 6f * _prog.GetSpeedMul() * ((Time.time < _slimeSlowUntil) ? 0.5f : 1f);
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			int layerMask = ~LayerMask.GetMask("ViewModel", "MinimapHidden");
			Vector3 forward = base.transform.forward;
			forward.y = 0f;
			forward.Normalize();
			float num5 = UnityEngine.Random.Range(0f, 30f);
			float num6 = float.NegativeInfinity;
			float num7 = 0f;
			Vector3 vector = default(Vector3);
			if (_kangarooPath == null)
			{
				_kangarooPath = new NavMeshPath();
			}
			float[] kangarooProbeDistances = KangarooProbeDistances;
			foreach (float num8 in kangarooProbeDistances)
			{
				for (int j = 0; j < 12; j++)
				{
					Vector3 vector2 = Quaternion.AngleAxis(num5 + (float)j * 30f, Vector3.up) * forward;
					if (!Physics.Raycast(position + vector2 * num8 + Vector3.up * (num3 + 0.2f), Vector3.down, out var hitInfo, num3 + 0.2f - 1.14f, layerMask, QueryTriggerInteraction.Ignore) || hitInfo.normal.y < 0.75f || !NavMesh.SamplePosition(hitInfo.point, out var hit, 0.22f, filter))
					{
						continue;
					}
					Vector3 position2 = hit.position;
					Vector3 vector3 = position2 - position;
					float y2 = vector3.y;
					vector3.y = 0f;
					float magnitude = vector3.magnitude;
					if (y2 < 1.14f || y2 > num3 || magnitude < 0.8f)
					{
						continue;
					}
					float num9 = (num2 + Mathf.Sqrt(num2 * num2 + -30f * y2)) / 15f;
					if (magnitude > num4 * num9)
					{
						continue;
					}
					float num10 = y2 - 0.12f * magnitude;
					if (num10 <= num6 || !KangarooLandingClear(position2, num, y))
					{
						continue;
					}
					if (_agent.CalculatePath(position2, _kangarooPath) && _kangarooPath.status == NavMeshPathStatus.PathComplete)
					{
						float num11 = 0f;
						Vector3 a = position;
						Vector3[] corners = _kangarooPath.corners;
						foreach (Vector3 vector4 in corners)
						{
							num11 += Vector3.Distance(a, vector4);
							a = vector4;
						}
						num11 += Vector3.Distance(a, position2);
						if (num11 <= Mathf.Max(5f, Vector3.Distance(position, position2) * 2.5f))
						{
							continue;
						}
					}
					if (!NavMesh.CalculatePath(position2, position, filter, _kangarooPath) || _kangarooPath.status != 0)
					{
						continue;
					}
					Vector3 from = position;
					bool flag = true;
					for (int l = 1; l <= 16; l++)
					{
						Vector3 vector5 = KangarooJumpPoint(position, position2, num2, num9, num9 * (float)l / 16f);
						if (!BotPerception.StandingMoveClear(from, vector5, num, y))
						{
							flag = false;
							break;
						}
						from = vector5;
					}
					if (flag)
					{
						num6 = num10;
						vector = position2;
						num7 = num9;
					}
				}
			}
			if (num7 <= 0f)
			{
				return false;
			}
			_kangarooRound = _match.currentRound;
			_kangarooLaunchSpeed = num2;
			_kangarooRadius = num;
			_kangarooHeight = y;
			_kangarooHopDuration = num7;
			Vector3 forward2 = vector - position;
			forward2.y = 0f;
			base.transform.rotation = Quaternion.LookRotation(forward2);
			_hopIsPerch = false;
			BeginHop(vector, num7);
			return true;
		}

		private void UpdateKangarooHop()
		{
			Vector3 vector = KangarooJumpPoint(_hopFrom, _hopTo, _kangarooLaunchSpeed, _kangarooHopDuration, _kangarooHopDuration - _hopTime);
			bool flag = _kangarooRound == _match.currentRound && CanUseKangarooPerch() && _agent != null && _agent.enabled && _agent.isOnNavMesh && BotPerception.StandingMoveClear(base.transform.position, vector, _kangarooRadius, _kangarooHeight);
			if (flag && _hopTime > 0f)
			{
				base.transform.position = vector;
				return;
			}
			bool flag2 = flag && KangarooLandingClear(_hopTo, _kangarooRadius, _kangarooHeight) && _agent.Warp(_hopTo);
			if (flag2)
			{
				_agent.ResetPath();
				_kangarooPerch = _hopTo;
				_kangarooHoldUntil = Time.time + 9f;
				_coverHoldUntil = 0f;
				_stuckTimer = 0f;
			}
			else
			{
				if (_agent != null && _agent.enabled && !_agent.Warp(_hopFrom))
				{
					_agent.enabled = false;
				}
				base.transform.position = _hopFrom;
				_nextKangarooProbe = Time.time + 5f;
			}
			if (_agent != null)
			{
				_agent.updatePosition = _hopUpdatePosition;
				if (_agent.enabled && _agent.isOnNavMesh)
				{
					_agent.isStopped = flag2;
				}
			}
			_hopTime = 0f;
			_kangarooHopDuration = 0f;
			_hasGroundPosition = false;
			_animState = "";
		}

		private bool KangarooLandingClear(Vector3 feet, float radius, float height)
		{
			if (!KangarooFootSupported(feet))
			{
				return false;
			}
			float num = radius * 0.85f;
			if (!KangarooFootSupported(feet + Vector3.right * num) || !KangarooFootSupported(feet - Vector3.right * num) || !KangarooFootSupported(feet + Vector3.forward * num) || !KangarooFootSupported(feet - Vector3.forward * num))
			{
				return false;
			}
			if (!BotPerception.StandingMoveClear(feet, feet, radius, height))
			{
				return false;
			}
			if (_kangarooLandingHits == null)
			{
				_kangarooLandingHits = new Collider[16];
			}
			int num2 = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * (radius + 0.04f), feet + Vector3.up * Mathf.Max(radius + 0.04f, height - radius), radius, _kangarooLandingHits, ~LayerMask.GetMask("ViewModel"), QueryTriggerInteraction.Ignore);
			if (num2 >= _kangarooLandingHits.Length)
			{
				return false;
			}
			for (int i = 0; i < num2; i++)
			{
				Collider collider = _kangarooLandingHits[i];
				if (collider != null && !collider.transform.IsChildOf(base.transform) && BotPerception.IsCharacterCollider(collider))
				{
					return false;
				}
			}
			return true;
		}

		private static bool KangarooFootSupported(Vector3 feet)
		{
			if (BotPerception.TryFindWalkSupport(feet, out var supported))
			{
				return Mathf.Abs(supported.y - feet.y) <= 0.15f;
			}
			return false;
		}

		private static Vector3 KangarooJumpPoint(Vector3 from, Vector3 to, float launch, float duration, float elapsed)
		{
			if (elapsed >= duration)
			{
				return to;
			}
			Vector3 result = Vector3.Lerp(from, to, elapsed / duration);
			result.y = from.y + launch * elapsed + -7.5f * elapsed * elapsed;
			return result;
		}

		private Vector3 PickWanderPoint(SquadCoordinator.Role role, FpsPlayerController player, float maxRadius = 16f)
		{
			SquadCoordinator squad = _match.Squad;
			bool flag = squad != null && squad.InfectionStarted;
			bool flag2 = flag && role == SquadCoordinator.Role.Guardian && player != null && !player.IsDead;
			if (flag2 && MapNavMeshBaker.IsReady)
			{
				return PickRallyPoint(player.transform.position, 8f);
			}
			Vector3 vector = (flag2 ? player.transform.position : base.transform.position);
			float num = (flag2 ? 8f : ((flag && role == SquadCoordinator.Role.Scout) ? (maxRadius * 1.5f) : maxRadius));
			for (int i = 0; i < 6; i++)
			{
				Vector3 vector2 = vector + UnityEngine.Random.insideUnitSphere * num;
				vector2.y = base.transform.position.y;
				if (!MapNavMeshBaker.IsReady)
				{
					return vector2;
				}
				if (BotPerception.SampleNavPoint(vector2, out var snapped))
				{
					return snapped;
				}
			}
			return base.transform.position;
		}

		private Vector3 PickRallyPoint(Vector3 anchor, float radius)
		{
			if (!MapNavMeshBaker.IsReady || _agent == null)
			{
				return anchor;
			}
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			if (!NavMesh.SamplePosition(anchor, out var hit, 2.5f, filter))
			{
				return anchor;
			}
			if (_guardPostPath == null)
			{
				_guardPostPath = new NavMeshPath();
			}
			for (int i = 0; i < 8; i++)
			{
				Vector2 vector = UnityEngine.Random.insideUnitCircle * radius;
				if (NavMesh.SamplePosition(hit.position + new Vector3(vector.x, 0f, vector.y), out var hit2, 1.5f, filter) && !(Mathf.Abs(hit2.position.y - hit.position.y) > 2.2f) && !(FlatDistanceXZ(hit2.position, base.transform.position) < 1f) && NavMesh.CalculatePath(hit.position, hit2.position, filter, _guardPostPath) && _guardPostPath.status == NavMeshPathStatus.PathComplete)
				{
					return hit2.position;
				}
			}
			return hit.position;
		}

		private Vector3 GuardianPost(Vector3 anchor, float radius)
		{
			if (Time.time < _guardPostUntil && FlatDistanceXZ(_guardPost, anchor) <= radius + 1f)
			{
				return _guardPost;
			}
			_guardPostUntil = Time.time + UnityEngine.Random.Range(3.5f, 5.5f);
			_guardPost = PickRallyPoint(anchor, radius);
			return _guardPost;
		}

		private void SyncWeaponSkills(WeaponBase gun)
		{
			gun.ApplyReserveBonus(_prog?.GetReserveAmmoMul() ?? 0f);
			gun.ApplyInfiniteMagazine(_prog?.HasInstantReload ?? false);
		}

		private float GunMastery(WeaponKind kind)
		{
			return kind switch
			{
				WeaponKind.Pistol => _prog?.GetPistolDamageMul() ?? 0f, 
				WeaponKind.Smg => _prog?.GetSmgMasterMul() ?? 0f, 
				WeaponKind.Shotgun => _prog?.GetShotgunMasterMul() ?? 0f, 
				WeaponKind.Sniper => _prog?.GetSniperMasterMul() ?? 0f, 
				_ => _prog?.GetGunDamageMul(kind) ?? 0f, 
			};
		}

		private float WeaponUtility(WeaponKind kind, float distance)
		{
			return kind switch
			{
				WeaponKind.Shotgun => Mathf.Lerp(1.65f, 0.35f, Mathf.InverseLerp(6f, 24f, distance)), 
				WeaponKind.Smg => Mathf.Lerp(1.25f, 0.7f, Mathf.InverseLerp(8f, 28f, distance)), 
				WeaponKind.Sniper => Mathf.Lerp(0.55f, 1.4f, Mathf.InverseLerp(8f, 32f, distance)), 
				WeaponKind.Pistol => Mathf.Lerp(1.25f, 0.7f, Mathf.InverseLerp(8f, 24f, distance)), 
				_ => 1f, 
			} * (1f + GunMastery(kind));
		}

		private void TryUsePocketShop()
		{
			if (!HumanSkillTacticsEnabled || !_prog.HasPocketShop || Time.time < _shopReadyAt || Time.time < _disarmUntil || _wasOnOffMesh)
			{
				return;
			}
			float num = ((_target == null) ? float.PositiveInfinity : Vector3.Distance(base.transform.position, _targetVisible ? _target.transform.position : _lastSeenPos));
			int num2 = _primary.ReserveAmmo + ((!_primary.InfiniteMagazine) ? _primary.CurrentAmmo : 0);
			if ((_primary.InfiniteReserve || num2 > 0) && num < 12f)
			{
				return;
			}
			float distance = ((_targetVisible && _target != null) ? num : 15f);
			WeaponKind weaponKind = _primary.Kind;
			float num3 = WeaponUtility(weaponKind, distance);
			float num4 = num3;
			WeaponKind[] shopMasteryKinds = ShopMasteryKinds;
			foreach (WeaponKind weaponKind2 in shopMasteryKinds)
			{
				if (!(GunMastery(weaponKind2) <= 0f))
				{
					float num5 = WeaponUtility(weaponKind2, distance);
					if (!(num5 <= num4))
					{
						weaponKind = weaponKind2;
						num4 = num5;
					}
				}
			}
			if ((!_primary.InfiniteReserve && num2 <= _primary.MagSize / 2) || !(num4 < num3 * 1.2f))
			{
				_primary = weaponKind switch
				{
					WeaponKind.Smg => FpsWeaponFactory.CreateMp5(), 
					WeaponKind.Shotgun => FpsWeaponFactory.CreateM3(), 
					WeaponKind.Sniper => FpsWeaponFactory.CreateAwp(), 
					_ => FpsWeaponFactory.CreateAk47(), 
				};
				SyncWeaponSkills(_primary);
				if (_switchPrimary)
				{
					_fireCooldown = Mathf.Max(_fireCooldown, 0.25f);
				}
				_shopReadyAt = Time.time + 12f * (2f - _prog.SkillLevelScale());
			}
		}

		private void SelectCombatWeapon(float distance)
		{
			if (_isGhostHunter || Time.time < _disarmUntil || Time.time < _nextCombatSwitchAt || !_match.DamageAllowed || !_match.MercDamageAllowed)
			{
				return;
			}
			WeaponBase activeGun = ActiveGun;
			WeaponBase weaponBase = (_switchPrimary ? _secondary : _primary);
			if (!weaponBase.CanShoot)
			{
				return;
			}
			bool flag = HumanSkillTacticsEnabled && _prog.GetWeaponSwitchReward() > 0f && Time.time >= _switchRewardReadyAt;
			float num = WeaponUtility(activeGun.Kind, distance);
			float num2 = WeaponUtility(weaponBase.Kind, distance);
			float num3 = Mathf.Max(_fireCooldown, _burstPauseUntil - Time.time);
			bool flag2 = flag && distance >= 6f && num2 >= num * 0.95f && num3 >= 0.25f && num3 < 2.75f;
			if (!activeGun.CanShoot || (!(Time.time < _switchRewardUntil) && (!(num2 <= num * 1.2f) || flag2)))
			{
				activeGun.CancelReload();
				_switchPrimary = !_switchPrimary;
				_nextCombatSwitchAt = Time.time + 1.15f;
				_fireCooldown = Mathf.Max(_fireCooldown, 0.25f);
				if (flag)
				{
					_switchRewardUntil = Time.time + 3f;
					_switchRewardReadyAt = Time.time + 5f;
				}
			}
		}

		private void HandleCombat(bool holdingKangarooPerch, bool holdingHighGround)
		{
			SquadCoordinator squad = _match.Squad;
			if (squad != null && squad.InfectionStarted && squad.GetRole(this) == SquadCoordinator.Role.Guardian && FpsPlayerController.Instance != null && !FpsPlayerController.Instance.IsDead && Vector3.Distance(base.transform.position, squad.GuardAnchor) > 12f)
			{
				if (!holdingHighGround || !TryLeaveHighGround(squad.GuardAnchor, 6f))
				{
					MoveTo(GuardianPost(squad.GuardAnchor, 6f), 6f);
				}
				return;
			}
			Vector3 vector = (_targetVisible ? _target.transform.position : _lastSeenPos);
			float num = Vector3.Distance(base.transform.position, vector);
			float num2 = _prog?.GetGlassCannonTakenMultiplier() ?? 1f;
			bool flag = _hp < MaxHpLive * Mathf.Min(0.75f, 0.3f * num2);
			if (!holdingKangarooPerch && !holdingHighGround && _targetVisible && ShouldSeekHighGround(vector, num) && TryStartHighGroundPerch(vector))
			{
				return;
			}
			if (_targetVisible && num <= 40f)
			{
				if (!holdingKangarooPerch && !holdingHighGround && _coverHoldUntil > Time.time)
				{
					Vector3 vector2 = _coverPos - base.transform.position;
					vector2.y = 0f;
					if (vector2.magnitude > 0.8f)
					{
						MoveTo(_coverPos, 6f);
					}
					else if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
					{
						_agent.isStopped = true;
					}
					return;
				}
				Vector3 vector3 = vector - base.transform.position;
				vector3.y = 0f;
				if (vector3.sqrMagnitude > 0.01f)
				{
					Quaternion to = Quaternion.LookRotation(vector3);
					base.transform.rotation = Quaternion.RotateTowards(base.transform.rotation, to, 220f * Time.deltaTime);
				}
				Vector3 vector4 = -vector3.normalized;
				Vector3 vector5 = Vector3.Cross(vector3.normalized, Vector3.up);
				if (holdingHighGround)
				{
					if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
					{
						_agent.isStopped = true;
					}
					if (Mathf.Abs(vector.y - base.transform.position.y) <= 1.3f && num <= 4.2f)
					{
						Vector3 vector6 = base.transform.position + vector4 * 4f;
						if (!TryLeaveHighGround(vector6, 6f))
						{
							MoveTo(vector6, 6f, autoFace: false);
						}
						return;
					}
				}
				else
				{
					float num3 = vector.y - base.transform.position.y;
					Vector3 vector7;
					float speed;
					if (_sandwiched && TryGetTeamHoldApproachNear(out var approach))
					{
						vector7 = approach;
						speed = 6f;
					}
					else if (num3 > 2.5f)
					{
						vector7 = vector;
						speed = 6f;
					}
					else if (flag)
					{
						_retreatCheckTimer -= Time.deltaTime;
						if (_retreatCheckTimer <= 0f)
						{
							_retreatCheckTimer = 1f;
							_retreatCover = (BotPerception.FindCoverPoint(_agent, base.transform.position, vector, out var cover) ? cover : (base.transform.position + vector4 * 8f));
						}
						vector7 = _retreatCover;
						speed = 3.04f;
					}
					else if (num < 10f)
					{
						vector7 = base.transform.position + vector4 * 4f;
						speed = 6f;
					}
					else if (num > 30f)
					{
						vector7 = vector;
						speed = 6f;
					}
					else
					{
						vector7 = base.transform.position + vector5 * _strafeDir * 3f;
						speed = 3.8f;
					}
					if (squad != null && squad.InfectionStarted && squad.GetRole(this) == SquadCoordinator.Role.Guardian && FpsPlayerController.Instance != null && !FpsPlayerController.Instance.IsDead)
					{
						Vector3 vector8 = vector7 - squad.GuardAnchor;
						vector8.y = 0f;
						if (vector8.magnitude > 12f)
						{
							vector7 = squad.GuardAnchor + vector8.normalized * 12f;
						}
					}
					if (!holdingKangarooPerch && flag && TryStartGlideShortcut(vector7))
					{
						return;
					}
					if (!holdingKangarooPerch)
					{
						MoveTo(vector7, speed, autoFace: false);
					}
				}
				bool flag2 = Time.time - _acquiredTime >= CombatReactionTime && Vector3.Angle(base.transform.forward, vector3) < 12f && CanSeeCombatTarget(_target);
				if (flag2 && TryMeleeAt(_target, num))
				{
					return;
				}
				if (flag2)
				{
					SelectCombatWeapon(num);
				}
				if (flag2 && TryThrowSkillGrenade(_target, num))
				{
					return;
				}
				bool num4 = Time.time >= _burstPauseUntil;
				if (num4 && _burstLeft <= 0)
				{
					_burstLeft = ((num > 22f) ? UnityEngine.Random.Range(1, 3) : ((num < 8f) ? UnityEngine.Random.Range(4, 7) : UnityEngine.Random.Range(2, 5)));
				}
				if (!(num4 && flag2) || !(_fireCooldown <= 0f) || !ActiveGun.CanShoot)
				{
					return;
				}
				FireAt(_target);
				_burstLeft--;
				if (_burstLeft <= 0)
				{
					_burstPauseUntil = Time.time + UnityEngine.Random.Range(0.3f, 0.6f);
					if (!holdingKangarooPerch && !holdingHighGround && UnityEngine.Random.value < 0.35f - _profile.aggression * 0.1f && BotPerception.FindCoverPoint(_agent, base.transform.position, vector, out var cover2))
					{
						_coverPos = cover2;
						_coverHoldUntil = _burstPauseUntil + 0.6f;
					}
				}
			}
			else if ((!holdingHighGround || !TryLeaveHighGround(_lastSeenPos, 6f)) && !holdingKangarooPerch && !TryStartGlideShortcut(_lastSeenPos))
			{
				MoveTo(_lastSeenPos, 6f);
			}
		}

		private void MoveTo(Vector3 dest, float speed = 3.8f, bool autoFace = true)
		{
			if (TryWalkDustRim(dest, speed, autoFace))
			{
				return;
			}
			if (_agent != null && _agent.enabled)
			{
				if (!_agent.isOnNavMesh)
				{
					if (!BotPerception.SampleNavPoint(base.transform.position, out var snapped) || BotPerception.WorldCapsuleBlocked(base.transform.position + Vector3.up, snapped + Vector3.up, 0.4f))
					{
						_agent.enabled = false;
						return;
					}
					_agent.Warp(snapped);
				}
				_agent.isStopped = false;
				float num = ((_prog != null) ? _prog.GetSpeedMul() : 1f);
				if (Time.time < _slimeSlowUntil)
				{
					num *= 0.5f;
				}
				if (Time.time < _slimeRootUntil)
				{
					num = 0f;
				}
				_agent.speed = speed * num;
				if (autoFace)
				{
					Vector3 vector = _agent.velocity;
					vector.y = 0f;
					if (vector.sqrMagnitude < 0.04f)
					{
						vector = dest - base.transform.position;
						vector.y = 0f;
					}
					if (vector.sqrMagnitude > 0.01f)
					{
						Quaternion to = Quaternion.LookRotation(vector.normalized);
						base.transform.rotation = Quaternion.RotateTowards(base.transform.rotation, to, 360f * Time.deltaTime);
					}
				}
				if (_agent.isOnNavMesh && _agent.isOnOffMeshLink)
				{
					_destTimer = 0.5f;
					return;
				}
				_destTimer -= Time.deltaTime;
				if (_destTimer <= 0f || Vector3.Distance(_destination, dest) > 1f)
				{
					_destTimer = 0.25f;
					_destination = dest;
					_agent.stoppingDistance = 1.2f;
					List<Transform> friendlies = ((Time.time < _offMeshSettleUntil) ? null : CollectFriendlyTransforms());
					_agent.SetDestination(BotPerception.WithSeparation(base.transform, dest, friendlies));
				}
				return;
			}
			if (_agent != null && MapNavMeshBaker.IsReady)
			{
				_navRetryTimer -= Time.deltaTime;
				if (_navRetryTimer <= 0f)
				{
					_navRetryTimer = 2f;
					if (BotPerception.SampleNavPoint(base.transform.position, out var snapped2) && !BotPerception.WorldCapsuleBlocked(base.transform.position + Vector3.up, snapped2 + Vector3.up, 0.4f))
					{
						_agent.enabled = true;
						_agent.Warp(snapped2);
						return;
					}
				}
			}
			Vector3 vector2 = dest - base.transform.position;
			vector2.y = 0f;
			if (!(vector2.sqrMagnitude > 0.04f))
			{
				return;
			}
			vector2.Normalize();
			float num2 = speed * ((_prog != null) ? _prog.GetSpeedMul() : 1f);
			if (Time.time < _slimeSlowUntil)
			{
				num2 *= 0.5f;
			}
			if (Time.time < _slimeRootUntil)
			{
				num2 = 0f;
			}
			Vector3 vector3 = base.transform.position + vector2 * (num2 * Time.deltaTime);
			CapsuleCollider component = GetComponent<CapsuleCollider>();
			bool flag = component != null && component.enabled;
			if (component != null)
			{
				component.enabled = false;
			}
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			bool num3 = BotPerception.WorldCapsuleBlocked(base.transform.position + Vector3.up, vector3 + Vector3.up, 0.4f);
			if (component != null)
			{
				component.enabled = flag;
			}
			if (!num3)
			{
				if (Physics.Raycast(vector3 + Vector3.up * 0.6f, Vector3.down, out var hitInfo, 2.5f, layerMask, QueryTriggerInteraction.Ignore) && hitInfo.normal.y > 0.6f)
				{
					vector3.y = hitInfo.point.y + 0.05f;
				}
				base.transform.position = vector3;
				if (autoFace)
				{
					base.transform.rotation = Quaternion.LookRotation(vector2);
				}
			}
		}

		private bool TryWalkDustRim(Vector3 target, float speed, bool autoFace)
		{
			if (_agent == null)
			{
				return false;
			}
			if (SceneManager.Instance?.CurrentSceneName != "Dawn_Dust")
			{
				return false;
			}
			Vector3 position = base.transform.position;
			Vector3 vector = new Vector3(31.75f, 1.705f, 91.8f);
			Vector3 vector2 = new Vector3(20.25f, 1.705f, 91.8f);
			if (!_onDustRim && (!_agent.enabled || !_agent.isOnNavMesh) && Mathf.Abs(position.z - 91.15f) < 0.45f && position.x > 20.3f && position.x < 31.7f && Mathf.Abs(position.y - 1.7f) < 0.45f && BotPerception.TryFindWalkSupport(position, out var _))
			{
				_onDustRim = true;
				_dustRimEntry = ((position.x > 26f) ? vector : vector2);
			}
			if (_onDustRim && _agent.enabled && Mathf.Abs(position.y - 1.65f) > 0.32f)
			{
				_onDustRim = false;
			}
			bool flag = target.y > 0.6f && target.y < 3.4f;
			bool flag2 = flag && target.x > 20.6f && target.x < 31.4f && Mathf.Abs(target.z - 91.15f) < 0.9f;
			NavMeshHit hit = default(NavMeshHit);
			bool flag3 = target.x >= 31.4f && target.x <= 47f && target.z >= 87f && target.z <= 97.8f && flag && NavMesh.SamplePosition(new Vector3(target.x, 1.6f, target.z), out hit, 1.8f, -1) && hit.position.y > 1f && hit.position.y < 2.2f;
			bool flag4 = flag && target.x <= 20.6f && target.x >= 12f && target.z >= 87f && target.z <= 95f;
			bool flag5 = flag3 && Mathf.Abs(target.z - 91.15f) < 0.35f;
			bool flag6 = flag2 || flag3 || flag4;
			if (!_onDustRim)
			{
				if (!flag6)
				{
					return false;
				}
				if (!flag2 && _agent.enabled && _agent.isOnNavMesh && IsDustPathComplete(target))
				{
					return false;
				}
				if (!_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink)
				{
					return false;
				}
				if (Time.time >= _dustRimProbeAt)
				{
					_dustRimProbeAt = Time.time + 0.7f;
					bool num = position.x > 26f;
					Vector3 vector3 = (num ? vector : vector2);
					Vector3 vector4 = (num ? vector2 : vector);
					_dustRimEntry = (IsDustPathComplete(vector3) ? vector3 : (IsDustPathComplete(vector4) ? vector4 : Vector3.zero));
				}
				if (_dustRimEntry == Vector3.zero)
				{
					return false;
				}
				if (!(Mathf.Abs(position.y - 1.65f) <= 0.32f) || !(position.x > 19.6f) || !(position.x <= 32.4f) || !(position.z > 90.4f) || !(position.z < 92.2f))
				{
					if (flag3 && !flag5 && _dustRimEntry == vector)
					{
						if (IsDustPathComplete(hit.position))
						{
							MoveAgentTo(hit.position, speed, autoFace);
							return true;
						}
						return false;
					}
					if (flag4 && _dustRimEntry == vector2)
					{
						return false;
					}
					MoveAgentTo(_dustRimEntry, speed, autoFace, exact: true);
					return true;
				}
				if (flag3 && !flag5 && _dustRimEntry == vector)
				{
					if (IsDustPathComplete(hit.position))
					{
						MoveAgentTo(hit.position, speed, autoFace);
						return true;
					}
					return false;
				}
				if (flag4 && _dustRimEntry == vector2)
				{
					return false;
				}
				if (flag2 && FlatDistanceXZ(position, target) <= 1.2f)
				{
					return false;
				}
			}
			Vector3 vector5;
			if (flag2)
			{
				vector5 = new Vector3(target.x, position.y, 91.15f);
			}
			else if (flag3)
			{
				vector5 = new Vector3(vector.x, position.y, 91.15f);
			}
			else if (flag4)
			{
				vector5 = new Vector3(vector2.x, position.y, 91.15f);
			}
			else
			{
				if (FlatDistanceXZ(position, target) < 6f && Mathf.Abs(target.y - position.y) < 1.8f)
				{
					return true;
				}
				_dustRimEntry = ((position.x > 26f) ? vector : vector2);
				vector5 = new Vector3(_dustRimEntry.x, position.y, 91.15f);
			}
			bool flag7 = false;
			if (Mathf.Abs(position.z - 91.15f) > 0.12f)
			{
				float num2 = ((_dustRimEntry != Vector3.zero) ? _dustRimEntry.x : position.x);
				if (Mathf.Abs(position.x - num2) <= 1.6f)
				{
					vector5 = new Vector3(position.x, position.y, 91.15f);
					flag7 = true;
				}
				else if (position.z > 91.15f)
				{
					vector5 = new Vector3(num2, position.y, position.z);
					flag7 = true;
				}
			}
			if (!flag7 && FlatDistanceXZ(position, vector5) <= 0.15f)
			{
				bool flag8 = position.x >= vector.x - 0.25f;
				bool flag9 = position.x <= vector2.x + 0.25f;
				if (flag3 && flag8)
				{
					if (TryExitDustRim(vector))
					{
						if (!flag5 && IsDustPathComplete(hit.position))
						{
							MoveAgentTo(hit.position, speed, autoFace);
							return true;
						}
						return false;
					}
					return true;
				}
				if (flag4 && flag9)
				{
					TryExitDustRim(vector2);
					return false;
				}
				if (flag2)
				{
					return true;
				}
				_dustRimProbeAt = 0f;
				return false;
			}
			Vector3 vector6 = Vector3.MoveTowards(position, vector5, Mathf.Min(speed * Time.deltaTime, 0.12f));
			if (_match != null)
			{
				IReadOnlyList<ZombieEnemy> zombies = _match.Zombies;
				for (int i = 0; i < zombies.Count; i++)
				{
					ZombieEnemy zombieEnemy = zombies[i];
					if (!(zombieEnemy == null) && !zombieEnemy.IsDead)
					{
						Vector3 position2 = zombieEnemy.transform.position;
						if (!(Mathf.Abs(position2.y - position.y) > 0.8f) && FlatDistanceXZ(position, position2) < 0.8f)
						{
							return true;
						}
					}
				}
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead && Mathf.Abs(instance.transform.position.y - position.y) <= 0.8f && FlatDistanceXZ(position, instance.transform.position) < 0.8f)
			{
				return true;
			}
			_dustRimGoal = vector5;
			if (_match != null)
			{
				IReadOnlyList<MercAIController> mercs = _match.Mercs;
				Vector3 vector7 = vector5 - position;
				vector7.y = 0f;
				if (vector7.sqrMagnitude > 0.0001f)
				{
					vector7.Normalize();
				}
				for (int j = 0; j < mercs.Count; j++)
				{
					MercAIController mercAIController = mercs[j];
					if (mercAIController == null || mercAIController == this || mercAIController.IsDead)
					{
						continue;
					}
					Vector3 position3 = mercAIController.transform.position;
					if (Mathf.Abs(position3.y - position.y) > 0.8f || Mathf.Abs(position3.z - 91.15f) > 0.6f)
					{
						continue;
					}
					Vector3 lhs = position3 - position;
					float num3 = Mathf.Abs(Vector3.Dot(lhs, Vector3.Cross(Vector3.up, vector7)));
					float num4 = Vector3.Dot(lhs, vector7);
					bool num5 = num4 > 0.08f && num4 < 0.95f && num3 < 0.72f;
					bool flag10 = lhs.sqrMagnitude < 0.3025f && (num4 > 0.05f || (Mathf.Abs(num4) <= 0.05f && mercAIController.GetInstanceID() < GetInstanceID()));
					if (num5 || flag10)
					{
						Vector3 rhs = mercAIController._dustRimGoal - position3;
						rhs.y = 0f;
						if (!(rhs.sqrMagnitude > 0.04f) || !(Vector3.Dot(vector7, rhs) < 0f) || mercAIController.GetInstanceID() <= GetInstanceID())
						{
							return true;
						}
					}
				}
			}
			if (!BotPerception.TryFindWalkSupport(vector6, out var supported2) || Mathf.Abs(supported2.y - position.y) > 0.18f || !BotPerception.StandingMoveClear(position, supported2, 0.12f, 1.2f))
			{
				if (_agent != null && !_agent.enabled && Mathf.Abs(position.y - 1.65f) > 0.25f)
				{
					_onDustRim = false;
					_agent.enabled = true;
					if (_agent.Warp(position))
					{
						_destTimer = 0f;
					}
					else
					{
						_agent.enabled = false;
					}
					return false;
				}
				return true;
			}
			_agent.enabled = false;
			_onDustRim = true;
			_stuckTimer = 0f;
			base.transform.position = supported2;
			if (autoFace)
			{
				Vector3 forward = vector6 - position;
				forward.y = 0f;
				if (forward.sqrMagnitude > 0.0001f)
				{
					base.transform.rotation = Quaternion.LookRotation(forward);
				}
			}
			return true;
		}

		private static float FlatDistanceXZ(Vector3 a, Vector3 b)
		{
			float num = a.x - b.x;
			float num2 = a.z - b.z;
			return Mathf.Sqrt(num * num + num2 * num2);
		}

		private void MoveAgentTo(Vector3 dest, float speed, bool autoFace, bool exact = false)
		{
			_agent.isStopped = false;
			float num = ((_prog != null) ? _prog.GetSpeedMul() : 1f);
			if (Time.time < _slimeSlowUntil)
			{
				num *= 0.5f;
			}
			if (Time.time < _slimeRootUntil)
			{
				num = 0f;
			}
			_agent.speed = speed * num;
			_agent.stoppingDistance = (exact ? 0.1f : 1.2f);
			_destTimer -= Time.deltaTime;
			if (_destTimer <= 0f || Vector3.Distance(_destination, dest) > 1f)
			{
				_destTimer = 0.25f;
				_destination = dest;
				List<Transform> list = ((exact || Time.time < _offMeshSettleUntil) ? null : CollectFriendlyTransforms());
				_agent.SetDestination((list == null) ? dest : BotPerception.WithSeparation(base.transform, dest, list));
			}
			if (autoFace)
			{
				Vector3 vector = _agent.velocity;
				vector.y = 0f;
				if (vector.sqrMagnitude < 0.04f)
				{
					vector = dest - base.transform.position;
					vector.y = 0f;
				}
				if (vector.sqrMagnitude > 0.01f)
				{
					Quaternion to = Quaternion.LookRotation(vector.normalized);
					base.transform.rotation = Quaternion.RotateTowards(base.transform.rotation, to, 360f * Time.deltaTime);
				}
			}
		}

		private bool IsDustPathComplete(Vector3 target)
		{
			if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			{
				return false;
			}
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = _agent.agentTypeID;
			navMeshQueryFilter.areaMask = _agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			if (!NavMesh.SamplePosition(target, out var hit, 0.8f, filter))
			{
				return false;
			}
			if (_dustPath == null)
			{
				_dustPath = new NavMeshPath();
			}
			if (!NavMesh.CalculatePath(base.transform.position, hit.position, filter, _dustPath))
			{
				return false;
			}
			Vector3[] corners = _dustPath.corners;
			if (_dustPath.status == NavMeshPathStatus.PathComplete && corners.Length != 0)
			{
				return Vector3.Distance(corners[^1], hit.position) <= 1.2f;
			}
			return false;
		}

		private bool TryExitDustRim(Vector3 exit)
		{
			_onDustRim = false;
			_dustRimEntry = Vector3.zero;
			_dustRimGoal = Vector3.zero;
			_dustRimProbeAt = 0f;
			_destTimer = 0f;
			if (_agent == null)
			{
				return false;
			}
			_agent.enabled = true;
			_agent.stoppingDistance = 1.2f;
			if (_agent.Warp(exit))
			{
				_agent.isStopped = false;
				return true;
			}
			_agent.enabled = false;
			return false;
		}

		private List<Transform> CollectFriendlyTransforms()
		{
			_friendBuf.Clear();
			IReadOnlyList<MercAIController> mercs = _match.Mercs;
			for (int i = 0; i < mercs.Count; i++)
			{
				MercAIController mercAIController = mercs[i];
				if (mercAIController != null && !mercAIController.IsDead && mercAIController != this)
				{
					_friendBuf.Add(mercAIController.transform);
				}
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead)
			{
				_friendBuf.Add(instance.transform);
			}
			return _friendBuf;
		}

		private bool TryMeleeAt(ZombieEnemy target, float distance)
		{
			if (_fireCooldown > 0f || Time.time < _disarmUntil || distance > _knife.MeleeRange)
			{
				return false;
			}
			if (target == null || target.IsDead || target.IsSpawnInvulnerable)
			{
				return false;
			}
			float num = _prog?.GetMeleeKnockback() ?? 0f;
			float num2 = _prog?.GetMeleeDamageMul() ?? 0f;
			if (!_isGhostHunter && ActiveGun.CanShoot)
			{
				bool num3 = num > 0f && distance <= 0.9f * _knife.MeleeRange;
				bool flag = num2 > 0f && !target.IsPlayerProxy && target.HpValue <= _knife.Damage * _heroDamageMul * (1f + num2);
				if (!num3 && !flag)
				{
					return false;
				}
			}
			Vector3 vector = target.transform.position + Vector3.up;
			if (BotPerception.WorldLineBlocked(base.transform.position + Vector3.up, vector))
			{
				return false;
			}
			float num4 = (_isGhostHunter ? HunterMeleeDamage : (_knife.Damage * _heroDamageMul));
			num4 *= (1f + (_prog?.GetMeleeDamageMul() ?? 0f)) * (_prog?.GetFrontAssaultMultiplier(target.transform, base.transform.position) ?? 1f);
			target.TakeDamage(num4, vector, fromMelee: true, 0f, WeaponKind.Melee, BotId, headshot: false, applyStagger: true, fromLocalPlayer: false, isDot: false, this);
			if (!target.IsDead)
			{
				target.AddKnockback(target.transform.position - base.transform.position, _prog?.GetMeleeKnockback() ?? 0f);
			}
			_fireCooldown = 0.55f;
			return true;
		}

		private void AccumulateGunRecoil(WeaponBase gun)
		{
			float num = 1f - (_prog?.GetRecoilReduce() ?? 0f);
			_gunRecoil += new Vector2(UnityEngine.Random.Range(0f - gun.RecoilHorizontal, gun.RecoilHorizontal), gun.RecoilVertical) * num;
			_gunRecoil = Vector2.ClampMagnitude(_gunRecoil, 10f);
		}

		private bool CanSeeCombatTarget(ZombieEnemy target)
		{
			Vector3 position = target.transform.position;
			if (!BioZZone.IsConcealed(position) && !BioZZone.CrossesSmoke(base.transform.position + Vector3.up * 1.6f, position + Vector3.up))
			{
				return BotPerception.CanSee(base.transform, position + Vector3.up);
			}
			return false;
		}

		private bool TraceCombatShot(ZombieEnemy target, Vector3 origin, Vector3 direction, float range, out Vector3 end, out ZombieEnemy.HitZone hitZone)
		{
			end = origin + direction * range;
			hitZone = ZombieEnemy.HitZone.Torso;
			float num = range;
			float num2 = float.PositiveInfinity;
			FpsPlayerController instance = FpsPlayerController.Instance;
			int num3 = Physics.RaycastNonAlloc(origin, direction, _shotBuf, range, ~LayerMask.GetMask("ViewModel"), QueryTriggerInteraction.Ignore);
			if (num3 == _shotBuf.Length)
			{
				return false;
			}
			for (int i = 0; i < num3; i++)
			{
				RaycastHit raycastHit = _shotBuf[i];
				Collider collider = raycastHit.collider;
				if (!(collider == null) && !collider.transform.IsChildOf(base.transform) && !ZombieEnemy.IsWallProbe(collider))
				{
					if (collider.GetComponentInParent<ZombieEnemy>() == target || (target.IsPlayerProxy && instance != null && collider.GetComponentInParent<FpsPlayerController>() == instance))
					{
						num2 = Mathf.Min(num2, raycastHit.distance);
					}
					else
					{
						num = Mathf.Min(num, raycastHit.distance);
					}
				}
			}
			end = origin + direction * num;
			if (target.TryRaycastHitZone(origin, direction, Mathf.Max(0f, num - 0.002f), out var distance, out var zone))
			{
				end = origin + direction * distance;
				hitZone = zone;
				return true;
			}
			if (num2 >= num)
			{
				return false;
			}
			end = origin + direction * num2;
			if (!target.IsPlayerProxy)
			{
				hitZone = ZombieEnemy.HitZone.Limb;
			}
			return true;
		}

		private void FireAt(ZombieEnemy target)
		{
			if (Time.time < _disarmUntil || _isGhostHunter || target == null || target.IsDead || !_targetVisible || Time.time - _acquiredTime < CombatReactionTime || !CanSeeCombatTarget(target))
			{
				return;
			}
			WeaponBase activeGun = ActiveGun;
			if (!activeGun.CanShoot)
			{
				return;
			}
			activeGun.CancelReload();
			activeGun.ConsumeShot();
			_shotSerial++;
			_shotAnimUntil = Time.time + 0.17f;
			_fireCooldown = Mathf.Max(_fireCooldown, 1f / (activeGun.FireRate * (_prog?.GetFireRateMul() ?? 1f)));
			bool flag = Time.time < _switchRewardUntil;
			_switchRewardUntil = 0f;
			Vector3 vector = base.transform.position + Vector3.up * 1.6f;
			Vector3 vector2 = target.transform.position + Vector3.up * 1.2f;
			if (_prog != null && _prog.GetCriticalDamageMultiplier() > 1f && !target.IsPlayerProxy && Vector3.Distance(vector, vector2) <= 18f && _gunRecoil.magnitude < 3f)
			{
				for (int i = 0; i < 4; i++)
				{
					Vector3 vector3 = vector2 + Vector3.up * (0.18f + (float)i * 0.16f) - vector;
					if (target.TryRaycastHitZone(vector, vector3.normalized, vector3.magnitude + 0.1f, out var distance, out var zone) && zone == ZombieEnemy.HitZone.Head)
					{
						Vector3 vector4 = vector + vector3.normalized * (distance + 0.015f);
						if (!BotPerception.WorldLineBlocked(vector, vector4))
						{
							vector2 = vector4;
							break;
						}
					}
				}
			}
			float t = Mathf.Clamp01((Time.time - _acquiredTime - CombatReactionTime) / 0.65f);
			float num = _profile.aimErrorDeg * Mathf.Lerp(1.35f, 0.55f, t) + _gunRecoil.magnitude;
			num *= 1f + Mathf.Clamp01(target.StealthFactor);
			Quaternion quaternion = Quaternion.LookRotation(vector2 - vector);
			Vector2 vector5 = UnityEngine.Random.insideUnitCircle * Mathf.Tan(Mathf.Clamp(num, 0.2f, 30f) * (MathF.PI / 180f));
			Vector3 vector6 = quaternion * new Vector3(vector5.x, vector5.y, 1f).normalized;
			AccumulateGunRecoil(activeGun);
			if (TraceCombatShot(target, vector, vector6, 40f, out var end, out var hitZone))
			{
				float num2 = activeGun.Damage * activeGun.FalloffMul(Vector3.Distance(vector, end)) * _heroDamageMul;
				if (Time.time < _crateBoostUntil)
				{
					num2 *= 2f;
				}
				if (_match != null)
				{
					num2 *= _match.MoraleBonusMul;
				}
				if (_prog != null)
				{
					num2 *= (1f + GunMastery(activeGun.Kind)) * _prog.GetGlassCannonGunMultiplier();
					if (flag)
					{
						num2 *= 1f + _prog.GetWeaponSwitchReward();
					}
				}
				bool flag2 = _prog != null && _prog.HasActive(MutationEffect.LethalEdge);
				if (flag2)
				{
					num2 = 99999f;
					_prog.TryConsumeActive(MutationEffect.LethalEdge);
				}
				if (_prog != null)
				{
					num2 *= _prog.GetFrontAssaultMultiplier(target.transform, base.transform.position);
				}
				float num3 = ((target.IsPlayerProxy && FpsPlayerController.Instance != null) ? FpsPlayerController.Instance.Hp : target.HpValue);
				target.TakeDamage(num2, end, flag2, 0f, activeGun.Kind, BotId, headshot: false, applyStagger: true, fromLocalPlayer: false, isDot: false, this, hitZone, activeGun.Data);
				BiochemicalZMatch biochemicalZMatch = _match as BiochemicalZMatch;
				if ((object)biochemicalZMatch != null && (_prog?.HasHuntingInstinct ?? false) && ((target.IsPlayerProxy && FpsPlayerController.Instance != null) ? FpsPlayerController.Instance.Hp : target.HpValue) < num3)
				{
					biochemicalZMatch.MarkHuntingZombie(target);
				}
				if (target.IsDead)
				{
					Kills++;
					_match?.OnBotKill(this);
				}
				if (_prog != null)
				{
					_prog.AddDamageXp(num2);
					_prog.AddEnergyDealt(num2);
				}
			}
			Vector3 vector7 = GunMuzzleTip(vector + vector6 * 0.4f, vector6);
			BotTracerPool.Spawn(vector7, end);
			MuzzleFxPool.Spawn(vector7, vector6);
			FpsSfx.PlayBotGunshot(vector7);
			EventBus.Publish(new GunshotEvent
			{
				position = vector,
				radius = 30f
			});
		}

		private Vector3 GunMuzzleTip(Vector3 fallback, Vector3 dir)
		{
			if (_gunRenderer == null || !_gunRenderer.enabled)
			{
				return fallback;
			}
			Bounds bounds = _gunRenderer.bounds;
			if (bounds.size.sqrMagnitude < 0.0001f)
			{
				return fallback;
			}
			return bounds.center + Vector3.Scale(bounds.extents, new Vector3(Mathf.Sign(dir.x), Mathf.Sign(dir.y), Mathf.Sign(dir.z)));
		}

		public void TakeDamage(float dmg, Vector3 hitPoint)
		{
			TakeDamage(dmg, hitPoint, null);
		}

		public void TakeDamage(float dmg, Vector3 hitPoint, ZombieEnemy attacker, bool scratchOnly = false)
		{
			if (_isDead || (_match != null && !_match.MercDamageAllowed) || (_match != null && !_match.DamageAllowed))
			{
				return;
			}
			if (scratchOnly)
			{
				if (_prog != null)
				{
					dmg *= (1f - _prog.GetDamageTakenReduce()) * _prog.GetGlassCannonTakenMultiplier();
				}
				_hp -= Mathf.Clamp(dmg, 0f, Mathf.Max(0f, _hp - 1f));
				return;
			}
			if (attacker != null)
			{
				_lastAttacker = attacker;
				_hateTarget = attacker;
				_perceptTimer = 0f;
			}
			if (_prog != null)
			{
				_prog.AddEnergyTaken(dmg);
			}
			if (_prog != null)
			{
				dmg *= (1f - _prog.GetDamageTakenReduce()) * _prog.GetGlassCannonTakenMultiplier();
			}
			_hp -= dmg;
			if (_hp <= 0f)
			{
				_hp = 0f;
				LethalDamageSource = attacker;
				Die();
			}
		}

		private void Die()
		{
			if (_isDead)
			{
				return;
			}
			_isDead = true;
			_onPerch = false;
			_hopIsPerch = false;
			if (_contactBody != null)
			{
				_contactBody.enabled = false;
			}
			ResetRegenGrenade();
			_prog?.MarkDead();
			if (_agent != null && _agent.isOnNavMesh)
			{
				_agent.isStopped = true;
			}
			OnMercKilled?.Invoke(this, _lastAttacker);
			if (_rifleGo != null)
			{
				_rifleGo.SetActive(value: false);
			}
			if (_body != null)
			{
				Renderer[] componentsInChildren = _body.GetComponentsInChildren<Renderer>();
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].material.color = new Color(0.45f, 0.7f, 0.3f);
				}
			}
		}

		private void OnDestroy()
		{
			ClearFragProjectile();
			if (_body != null)
			{
				UnityEngine.Object.Destroy(_body);
			}
		}

		public void RefillMagazine()
		{
			if (!_isDead)
			{
				ActiveGun.CurrentAmmo = (ActiveGun.InfiniteMagazine ? 1 : ActiveGun.MagSize);
				ActiveGun.CancelReload();
			}
		}
	}
}
