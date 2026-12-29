using UnityEngine;
using UnityEngine.AI;

namespace Dawn.Gameplay.FPS
{
	public class FallGuard : MonoBehaviour
	{
		private const float BoundsMargin = 0.75f;

		private readonly RaycastHit[] _groundHits = new RaycastHit[24];

		private Bounds _mapBounds;

		private float _killY;

		private float _groundY;

		private Vector3 _lastSafePos;

		private Vector3 _spawnPos;

		private float _cooldown;

		private float _sampleTimer;

		private bool _initialized;

		private int _consecutivePulls;

		private float _lastPullAt = -999f;

		private Vector3 _lastPullTarget;

		public float fallDamage;

		private CharacterController _cc;

		private IDamageable _damageable;

		private NavMeshAgent _agent;

		public void Init(Bounds mapBounds, float groundY = float.NaN)
		{
			_mapBounds = mapBounds;
			_killY = mapBounds.min.y - 2f;
			_groundY = groundY;
			_spawnPos = (_lastSafePos = base.transform.position);
			_lastPullTarget = _spawnPos;
			_cc = GetComponent<CharacterController>();
			_agent = GetComponent<NavMeshAgent>();
			_damageable = GetComponent<IDamageable>();
			_initialized = true;
		}

		private void Update()
		{
			if (!_initialized || Time.time < _cooldown || (_cc != null && !_cc.enabled))
			{
				return;
			}
			Vector3 position = base.transform.position;
			bool flag = IsOutsideBounds(position);
			bool flag2 = ((_cc != null) ? _cc.isGrounded : (_agent != null && _agent.isOnNavMesh && !_agent.isOnOffMeshLink));
			if (flag || position.y < _killY)
			{
				PullBack(flag ? "越过地图水平边界" : "跌破地图底部");
				return;
			}
			if (Time.time - _lastPullAt > 4f)
			{
				_consecutivePulls = 0;
			}
			_sampleTimer -= Time.deltaTime;
			if (flag2 && !(_sampleTimer > 0f))
			{
				_sampleTimer = 0.5f;
				if (HasWorldSupport(position))
				{
					_lastSafePos = position;
				}
			}
		}

		private bool IsOutsideBounds(Vector3 pos)
		{
			if (!(pos.x < _mapBounds.min.x - 0.75f) && !(pos.x > _mapBounds.max.x + 0.75f) && !(pos.z < _mapBounds.min.z - 0.75f))
			{
				return pos.z > _mapBounds.max.z + 0.75f;
			}
			return true;
		}

		private bool HasWorldSupport(Vector3 pos)
		{
			int num = Physics.RaycastNonAlloc(pos + Vector3.up * 0.15f, Vector3.down, _groundHits, 0.4f, ~LayerMask.GetMask("ViewModel"), QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num; i++)
			{
				RaycastHit raycastHit = _groundHits[i];
				if (!(raycastHit.collider == null) && !(raycastHit.collider.name == "FallFloor") && !BotPerception.IsCharacterCollider(raycastHit.collider) && raycastHit.normal.y >= 0.55f)
				{
					return true;
				}
			}
			return false;
		}

		private bool IsSpotClear(Vector3 pos)
		{
			int layerMask = ~LayerMask.GetMask("ViewModel");
			return !Physics.CheckCapsule(pos + Vector3.up * 0.47f, pos + Vector3.up * 1.35f, 0.42f, layerMask, QueryTriggerInteraction.Ignore);
		}

		private void PullBack(string reason)
		{
			if (Time.time - _lastPullAt < 4f)
			{
				_consecutivePulls++;
			}
			else
			{
				_consecutivePulls = 0;
			}
			_lastPullAt = Time.time;
			Vector3 vector = ((HasWorldSupport(_lastSafePos) && !IsOutsideBounds(_lastSafePos)) ? _lastSafePos : _spawnPos);
			if ((_consecutivePulls >= 2 && Vector3.Distance(new Vector3(vector.x, 0f, vector.z), new Vector3(_lastPullTarget.x, 0f, _lastPullTarget.z)) < 0.6f) || !HasWorldSupport(vector) || IsOutsideBounds(vector))
			{
				Vector3 vector2 = MapNavMeshBaker.ValidateSpawnPoint(vector + new Vector3(Random.Range(-3f, 3f), 0f, Random.Range(-3f, 3f)), _groundY);
				if (!IsOutsideBounds(vector2) && HasWorldSupport(vector2) && IsSpotClear(vector2))
				{
					vector = vector2;
					_spawnPos = (_lastSafePos = vector);
					Debug.LogWarning($"[FallGuard] {base.gameObject.name} 连续回退，改换安全点 {vector:F2}");
				}
			}
			_lastPullTarget = vector;
			if (_cc != null)
			{
				_cc.enabled = false;
				Physics.SyncTransforms();
				base.transform.position = vector;
				Physics.SyncTransforms();
				_cc.enabled = true;
				_cc.Move(Vector3.down * 0.2f);
				if (TryGetComponent<FpsPlayerController>(out var component))
				{
					component.ResetAfterFallRecovery();
				}
			}
			else if (_agent != null && _agent.enabled)
			{
				if (!_agent.Warp(vector) && !_agent.Warp(_spawnPos))
				{
					return;
				}
			}
			else
			{
				base.transform.position = vector;
			}
			if (fallDamage > 0f && _damageable != null)
			{
				_damageable.TakeDamage(fallDamage, vector);
			}
			_cooldown = Time.time + Mathf.Min(0.5f + 0.25f * (float)_consecutivePulls, 1.5f);
			Debug.LogWarning($"[FallGuard] {base.gameObject.name} {reason} → 拉回 {base.transform.position:F2} (连退={_consecutivePulls})");
		}
	}
}
