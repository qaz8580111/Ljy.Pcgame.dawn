using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Dawn.Gameplay.FPS
{
	public static class BotPerception
	{
		public const float VisionRange = 45f;

		public const float VisionAngleDeg = 110f;

		public const float LostSightMemory = 6f;

		private static readonly RaycastHit[] _losBuf = new RaycastHit[32];

		private static readonly Collider[] _geomBuf = new Collider[32];

		private static readonly RaycastHit[] _geomHits = new RaycastHit[24];

		private static readonly Collider[] _bodyContactHits = new Collider[64];

		private static readonly Collider[] _vaultBuf = new Collider[24];

		private static readonly float[] _ledgeH = new float[16];

		private static readonly float[] _ledgeD = new float[16];

		private static readonly RaycastHit[] _ledgeHits = new RaycastHit[32];

		private static NavMeshPath _coverPath;

		private const float DropArcRadiusDefault = 0.12f;

		private const float DropArcHeightDefault = 1.2f;

		private static readonly float[] DropScanDistances = new float[7] { 1.2f, 2f, 3f, 4.2f, 5.6f, 7f, 8.5f };

		private static readonly float[] DropScanAngles = new float[16]
		{
			0f, 22.5f, -22.5f, 45f, -45f, 67.5f, -67.5f, 90f, -90f, 112.5f,
			-112.5f, 135f, -135f, 157.5f, -157.5f, 180f
		};

		private static readonly float[] PerchRingDistances = new float[5] { 1.6f, 2.2f, 2.9f, 3.6f, 4.4f };

		private static readonly float[] PerchSurroundRadii = new float[3] { 1f, 1.8f, 2.8f };

		public static bool HasLineOfSight(Vector3 from, Vector3 to)
		{
			Vector3 direction = to - from;
			float magnitude = direction.magnitude;
			if (magnitude < 0.001f)
			{
				return true;
			}
			direction /= magnitude;
			int num = Physics.RaycastNonAlloc(from, direction, _losBuf, magnitude, ~LayerMask.GetMask("ViewModel"), QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num; i++)
			{
				if (!IsCharacterCollider(_losBuf[i].collider))
				{
					return false;
				}
			}
			return true;
		}

		public static bool WorldCapsuleBlocked(Vector3 from, Vector3 to, float radius)
		{
			Collider blocker;
			return WorldCapsuleBlocked(from, to, radius, out blocker);
		}

		internal static bool WorldCapsuleBlocked(Vector3 from, Vector3 to, float radius, out Collider blocker)
		{
			int layerMask = ~LayerMask.GetMask("ViewModel");
			int num = Physics.OverlapCapsuleNonAlloc(from, to, Mathf.Max(0.05f, radius), _geomBuf, layerMask, QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num; i++)
			{
				Collider collider = _geomBuf[i];
				if (!(collider == null) && !ZombieEnemy.IsWallProbe(collider) && !IsCharacterCollider(collider))
				{
					blocker = collider;
					return true;
				}
			}
			blocker = null;
			return false;
		}

		internal static bool StandingMoveClear(Vector3 from, Vector3 to, float radius, float height)
		{
			float radius2 = Mathf.Max(0.05f, radius - 0.025f);
			Vector3 vector = Vector3.up * radius;
			Vector3 vector2 = Vector3.up * Mathf.Max(radius, height - radius);
			if (WorldCapsuleBlocked(to + vector, to + vector2, radius2))
			{
				return false;
			}
			Vector3 vector3 = to - from;
			float magnitude = vector3.magnitude;
			if (magnitude < 0.001f)
			{
				return true;
			}
			int num = Physics.CapsuleCastNonAlloc(from + vector, from + vector2, radius2, vector3 / magnitude, _geomHits, magnitude, ~LayerMask.GetMask("ViewModel"), QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num; i++)
			{
				Collider collider = _geomHits[i].collider;
				if (collider != null && !ZombieEnemy.IsWallProbe(collider) && !IsCharacterCollider(collider))
				{
					return false;
				}
			}
			return num < _geomHits.Length;
		}

		internal static bool TryFindWalkSupport(Vector3 feet, out Vector3 supported)
		{
			supported = feet;
			float num = 0.32f;
			int num2 = Physics.RaycastNonAlloc(feet + Vector3.up * 0.16f, Vector3.down, _geomHits, num, ~LayerMask.GetMask("MinimapHidden", "ViewModel"), QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num2; i++)
			{
				RaycastHit raycastHit = _geomHits[i];
				if (!(raycastHit.collider == null) && !IsCharacterCollider(raycastHit.collider) && !(raycastHit.normal.y < 0.65f) && !(raycastHit.distance > num))
				{
					num = raycastHit.distance;
					supported.y = raycastHit.point.y + 0.01f;
				}
			}
			if (num < 0.32f)
			{
				return num2 < _geomHits.Length;
			}
			return false;
		}

		internal static Vector3 JumpPoint(Vector3 from, Vector3 to, float arc, float p)
		{
			float num = to.y - from.y;
			float num2 = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(to.x, to.z));
			if (num > 1.2f && num > num2 * 0.75f)
			{
				float num3 = Mathf.Clamp(0.5f + num * 0.08f, 0.45f, 0.95f);
				float b = to.y + num3;
				float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p / 0.6f));
				float t2 = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p - 0.45f) / 0.55f));
				float t3 = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p - 0.62f) / 0.38f));
				Vector3 result = Vector3.Lerp(from, to, t2);
				float a = Mathf.Lerp(from.y, b, t);
				result.y = Mathf.Lerp(a, to.y, t3);
				return result;
			}
			Vector3 result2 = Vector3.Lerp(from, to, p * p * (3f - 2f * p));
			result2.y = Mathf.Lerp(from.y, to.y, p) + arc * 4f * p * (1f - p);
			return result2;
		}

		internal static float AdvanceGlideHop(Vector3 from, Vector3 to, float arc, float duration, float remaining, float dt, float fallSpeed)
		{
			float num = Mathf.Max(0f, remaining - dt);
			if (fallSpeed <= 0f || duration <= 0f || dt <= 0f)
			{
				return num;
			}
			float num2 = Mathf.Clamp01(1f - remaining / duration);
			float num3 = Mathf.Clamp01(1f - num / duration);
			float b = ((arc > 0f) ? Mathf.Clamp01(0.5f + (to.y - from.y) / (8f * arc)) : 0f);
			float num4 = Mathf.Max(num2, b);
			if (num3 <= num4)
			{
				return num;
			}
			float num5 = Mathf.Max(0f, dt - (num4 - num2) * duration);
			float num6 = JumpPoint(from, to, arc, num4).y - fallSpeed * num5;
			if (JumpPoint(from, to, arc, num3).y >= num6)
			{
				return num;
			}
			float num7 = num3;
			for (int i = 0; i < 20; i++)
			{
				float num8 = (num4 + num7) * 0.5f;
				if (JumpPoint(from, to, arc, num8).y >= num6)
				{
					num4 = num8;
				}
				else
				{
					num7 = num8;
				}
			}
			return duration * (1f - num4);
		}

		internal static bool JumpPathClear(Vector3 from, Vector3 to, float arc, float radius, float height)
		{
			radius = Mathf.Max(0.05f, radius - 0.04f);
			Vector3 vector = Vector3.up * (radius + 0.04f);
			Vector3 vector2 = Vector3.up * Mathf.Max(radius + 0.04f, height - radius);
			int layerMask = ~LayerMask.GetMask("ViewModel");
			for (int i = 0; i < 12; i++)
			{
				Vector3 vector3 = JumpPoint(from, to, arc, (float)i / 12f);
				Vector3 vector4 = JumpPoint(from, to, arc, (float)(i + 1) / 12f);
				Vector3 vector5 = vector4 - vector3;
				float magnitude = vector5.magnitude;
				if (WorldCapsuleBlocked(vector4 + vector, vector4 + vector2, radius))
				{
					return false;
				}
				if (magnitude < 0.001f)
				{
					continue;
				}
				int num = Physics.CapsuleCastNonAlloc(vector3 + vector, vector3 + vector2, radius, vector5 / magnitude, _geomHits, magnitude, layerMask, QueryTriggerInteraction.Ignore);
				for (int j = 0; j < num; j++)
				{
					if (!IsCharacterCollider(_geomHits[j].collider) && !ZombieEnemy.IsWallProbe(_geomHits[j].collider))
					{
						return false;
					}
				}
			}
			return true;
		}

		public static bool WorldLineBlocked(Vector3 from, Vector3 to, Collider ignoreA = null, Collider ignoreB = null)
		{
			Vector3 vector = to - from;
			float magnitude = vector.magnitude;
			if (magnitude < 0.01f)
			{
				return false;
			}
			int layerMask = ~LayerMask.GetMask("ViewModel");
			int num = Physics.RaycastNonAlloc(from, vector / magnitude, _geomHits, magnitude, layerMask, QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num; i++)
			{
				Collider collider = _geomHits[i].collider;
				if (!(collider == null) && !(collider == ignoreA) && !(collider == ignoreB) && !IsCharacterCollider(collider))
				{
					return true;
				}
			}
			return false;
		}

		public static bool IsCharacterCollider(Collider c)
		{
			if (c == null)
			{
				return false;
			}
			if (c.GetComponentInParent<ZombieEnemy>() != null)
			{
				return true;
			}
			if (c.GetComponentInParent<MercAIController>() != null)
			{
				return true;
			}
			if (c.GetComponentInParent<FpsPlayerController>() != null)
			{
				return true;
			}
			return false;
		}

		public static bool CanSee(Transform eye, Vector3 targetCenter)
		{
			Vector3 vector = targetCenter - eye.position;
			float magnitude = vector.magnitude;
			if (magnitude > 45f)
			{
				return false;
			}
			Vector3 to = vector;
			to.y = 0f;
			Vector3 forward = eye.forward;
			forward.y = 0f;
			if (to.sqrMagnitude > 0.01f && forward.sqrMagnitude > 0.01f && Vector3.Angle(forward, to) > 55f)
			{
				return false;
			}
			if (Mathf.Asin(Mathf.Clamp(Mathf.Abs(vector.y) / Mathf.Max(magnitude, 0.001f), -1f, 1f)) * 57.29578f > 75f)
			{
				return false;
			}
			return HasLineOfSight(eye.position, targetCenter);
		}

		public static Vector3 WithSeparation(Transform self, Vector3 destination, IReadOnlyList<Transform> friendlies, float radius = 1.2f)
		{
			if (!MapNavMeshBaker.IsReady || self == null || friendlies == null)
			{
				return destination;
			}
			Vector3 position = self.position;
			Vector3 zero = Vector3.zero;
			int num = 0;
			for (int i = 0; i < friendlies.Count; i++)
			{
				if (num >= 6)
				{
					break;
				}
				Transform transform = friendlies[i];
				if (transform == null || transform == self)
				{
					continue;
				}
				Vector3 vector = position - transform.position;
				vector.y = 0f;
				float magnitude = vector.magnitude;
				if (!(magnitude >= radius))
				{
					if (magnitude < 0.01f)
					{
						zero += new Vector3(UnityEngine.Random.value - 0.5f, 0f, UnityEngine.Random.value - 0.5f);
						num++;
					}
					else
					{
						zero += vector / magnitude * (radius - magnitude);
						num++;
					}
				}
			}
			if (num == 0)
			{
				return destination;
			}
			return destination + zero.normalized * Mathf.Min(zero.magnitude * 2.5f, 2.5f);
		}

		internal static bool BodyStepBlocked(Collider body, Vector3 from, Vector3 to)
		{
			Vector3 blockerCenter;
			return BodyStepBlocked(body, from, to, out blockerCenter);
		}

		internal static bool BodyStepBlocked(Collider body, Vector3 from, Vector3 to, out Vector3 blockerCenter)
		{
			blockerCenter = default(Vector3);
			if (body == null || !body.enabled || !ZombieEnemy.TryGetUprightCapsule(body, out var center, out var radius, out var half))
			{
				return false;
			}
			Vector3 step = to - from;
			if (step.sqrMagnitude < 1E-06f)
			{
				return false;
			}
			Vector3 start = center + (from - body.transform.position);
			Vector3 end = start + step;
			Vector3 obj = ((start.y <= end.y) ? start : end);
			int num = Physics.OverlapCapsuleNonAlloc(point1: ((start.y <= end.y) ? end : start) + Vector3.up * half, point0: obj - Vector3.up * half, radius: radius + step.magnitude, results: _bodyContactHits, layerMask: ~LayerMask.GetMask("ViewModel"), queryTriggerInteraction: QueryTriggerInteraction.Ignore);
			Vector3 foundCenter = default(Vector3);
			for (int i = 0; i < num; i++)
			{
				if (CheckOther(_bodyContactHits[i]))
				{
					blockerCenter = foundCenter;
					return true;
				}
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (instance != null && !instance.IsDead)
			{
				CharacterController component = instance.GetComponent<CharacterController>();
				if (component != null && component != body && component.enabled && CheckOther(component))
				{
					blockerCenter = foundCenter;
					return true;
				}
			}
			return false;
			bool CheckOther(Collider other)
			{
				if (other == null || other == body || other.transform == body.transform)
				{
					return false;
				}
				ZombieEnemy component2;
				MercAIController component3;
				FpsPlayerController component4;
				bool flag = (other.TryGetComponent<ZombieEnemy>(out component2) ? (!component2.IsDead && !component2.IsPlayerProxy) : ((!other.TryGetComponent<MercAIController>(out component3)) ? (other.TryGetComponent<FpsPlayerController>(out component4) && !component4.IsDead) : (!component3.IsDead)));
				if (!flag || !ZombieEnemy.TryGetUprightCapsule(other, out var center2, out var radius2, out var otherHalf))
				{
					return false;
				}
				float num2 = radius + radius2 - 0.005f;
				float num3 = Mathf.Min(DistanceSq(start) - 1E-05f, num2 * num2);
				Vector3 rhs = step;
				rhs.y = 0f;
				Vector3 lhs = center2 - start;
				lhs.y = 0f;
				float num4 = ((rhs.sqrMagnitude > 1E-06f) ? Mathf.Clamp01(Vector3.Dot(lhs, rhs) / rhs.sqrMagnitude) : 1f);
				if (DistanceSq(end) < num3 || DistanceSq(start + step * num4) < num3)
				{
					foundCenter = center2;
					return true;
				}
				return false;
				float DistanceSq(Vector3 sample)
				{
					Vector3 vector = sample - center2;
					vector.y = Mathf.Max(0f, Mathf.Abs(vector.y) - half - otherHalf);
					return vector.sqrMagnitude;
				}
			}
		}

		internal static Vector3 SlideHorizontalStep(Collider body, Vector3 from, Vector3 horizontal)
		{
			if (horizontal.sqrMagnitude < 1E-06f)
			{
				return Vector3.zero;
			}
			if (!BodyStepBlocked(body, from, from + horizontal, out var blockerCenter))
			{
				return horizontal;
			}
			if (body == null || !body.enabled || !ZombieEnemy.TryGetUprightCapsule(body, out var center, out var _, out var _))
			{
				return Vector3.zero;
			}
			Vector3 vector = center + (from - body.transform.position) - blockerCenter;
			vector.y = 0f;
			if (vector.sqrMagnitude < 1E-06f)
			{
				return Vector3.zero;
			}
			vector.Normalize();
			Vector3 vector2 = horizontal - vector * Vector3.Dot(horizontal, vector);
			if (vector2.sqrMagnitude < 1E-06f)
			{
				return Vector3.zero;
			}
			if (!BodyStepBlocked(body, from, from + vector2))
			{
				return vector2;
			}
			return Vector3.zero;
		}

		public static bool SampleNavPoint(Vector3 pos, out Vector3 snapped)
		{
			if (MapNavMeshBaker.IsReady && NavMesh.SamplePosition(pos, out var hit, 2.5f, -1))
			{
				snapped = hit.position;
				return true;
			}
			snapped = pos;
			return false;
		}

		public static bool IsPointNearEntity(Vector3 p, float radius = 0.85f)
		{
			Vector3 position = p + Vector3.up * 0.9f;
			int layerMask = ~LayerMask.GetMask("ViewModel");
			int num = Physics.OverlapSphereNonAlloc(position, radius, _vaultBuf, layerMask, QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num; i++)
			{
				Collider collider = _vaultBuf[i];
				if (!(collider == null))
				{
					if (collider.GetComponentInParent<ZombieEnemy>() != null)
					{
						return true;
					}
					if (collider.GetComponentInParent<MercAIController>() != null)
					{
						return true;
					}
					if (collider.GetComponentInParent<FpsPlayerController>() != null)
					{
						return true;
					}
				}
			}
			return false;
		}

		public static bool TryFindLedgeCrossing(Vector3 feet, Vector3 dir, float maxRise, out Vector3 landing, out float rise, float probeHeight = 3f, float minRise = 0.35f)
		{
			landing = feet;
			rise = 0f;
			dir.y = 0f;
			if (dir.sqrMagnitude < 0.04f)
			{
				return false;
			}
			dir.Normalize();
			int layerMask = ~LayerMask.GetMask("ViewModel");
			probeHeight = Mathf.Max(probeHeight, maxRise);
			int num = 0;
			for (int i = 0; i < 3; i++)
			{
				if (num >= _ledgeH.Length)
				{
					break;
				}
				float num2 = 1f + (float)i * 0.7f;
				int num3 = Physics.RaycastNonAlloc(feet + dir * num2 + Vector3.up * probeHeight, Vector3.down, _ledgeHits, probeHeight + 1.5f, layerMask, QueryTriggerInteraction.Ignore);
				for (int j = 0; j < num3; j++)
				{
					if (num >= _ledgeH.Length)
					{
						break;
					}
					RaycastHit raycastHit = _ledgeHits[j];
					if (raycastHit.normal.y < 0.6f || IsCharacterCollider(raycastHit.collider))
					{
						continue;
					}
					float num4 = raycastHit.point.y - feet.y;
					if (num4 < minRise || num4 > maxRise)
					{
						continue;
					}
					bool flag = false;
					for (int k = 0; k < num; k++)
					{
						if (Mathf.Abs(_ledgeH[k] - num4) < 0.05f)
						{
							flag = true;
							break;
						}
					}
					if (!flag)
					{
						_ledgeH[num] = num4;
						_ledgeD[num] = num2;
						num++;
					}
				}
			}
			if (num == 0)
			{
				return false;
			}
			for (int l = 1; l < num; l++)
			{
				float num5 = _ledgeH[l];
				float num6 = _ledgeD[l];
				int num7 = l - 1;
				while (num7 >= 0 && _ledgeH[num7] > num5)
				{
					_ledgeH[num7 + 1] = _ledgeH[num7];
					_ledgeD[num7 + 1] = _ledgeD[num7];
					num7--;
				}
				_ledgeH[num7 + 1] = num5;
				_ledgeD[num7 + 1] = num6;
			}
			for (int m = 0; m < num; m++)
			{
				rise = _ledgeH[m];
				float num8 = _ledgeD[m];
				for (int n = 0; n < 3; n++)
				{
					float num9 = num8 + 1.2f + (float)n * 0.7f;
					Vector3 vector = feet + dir * num9;
					if (!MapNavMeshBaker.IsReady || !NavMesh.SamplePosition(vector + Vector3.up * rise, out var hit, 2.5f, -1))
					{
						continue;
					}
					Vector3 position = hit.position;
					Vector3 vector2 = position - feet;
					vector2.y = 0f;
					if (vector2.magnitude < 1.6f)
					{
						continue;
					}
					float num10 = position.y - feet.y;
					if (num10 > maxRise + 0.4f || num10 < -2.5f || position.y < feet.y + rise - 1f || IsPointNearEntity(position))
					{
						continue;
					}
					int num11 = Physics.OverlapSphereNonAlloc(position + Vector3.up * 0.9f, 0.4f, _vaultBuf, layerMask, QueryTriggerInteraction.Ignore);
					bool flag2 = false;
					for (int num12 = 0; num12 < num11; num12++)
					{
						Collider collider = _vaultBuf[num12];
						if (!(collider == null) && !IsCharacterCollider(collider))
						{
							flag2 = true;
							break;
						}
					}
					if (!flag2)
					{
						landing = position;
						rise = position.y - feet.y;
						return true;
					}
				}
			}
			return false;
		}

		public static bool TryFindPhysicalLedgeLanding(Vector3 feet, Vector3 dir, float maxRise, float minRise, Vector3 target, out Vector3 landing, out float rise)
		{
			landing = feet;
			rise = 0f;
			dir.y = 0f;
			if (dir.sqrMagnitude < 0.04f)
			{
				return false;
			}
			dir.Normalize();
			int layerMask = ~LayerMask.GetMask("ViewModel");
			float num = Mathf.Min(feet.y + maxRise + 1.5f, target.y + 1.2f);
			if (num <= feet.y + minRise)
			{
				return false;
			}
			bool flag = false;
			float num2 = float.MaxValue;
			Vector3 vector = feet;
			float num3 = 0f;
			for (int i = 0; i < 16; i++)
			{
				float num4 = 0.35f + (float)i * 0.12f;
				int num5 = Physics.RaycastNonAlloc(feet + dir * num4 + Vector3.up * (num - feet.y), Vector3.down, _ledgeHits, num - feet.y + 1.2f, layerMask, QueryTriggerInteraction.Ignore);
				for (int j = 0; j < num5; j++)
				{
					RaycastHit raycastHit = _ledgeHits[j];
					if (raycastHit.normal.y < 0.6f || IsCharacterCollider(raycastHit.collider))
					{
						continue;
					}
					float num6 = raycastHit.point.y - feet.y;
					if (num6 < minRise || num6 > maxRise || Mathf.Abs(raycastHit.point.y - target.y) > 1.2f)
					{
						continue;
					}
					Vector3 vector2 = raycastHit.point - feet;
					vector2.y = 0f;
					if (vector2.magnitude < 0.45f)
					{
						continue;
					}
					Vector3 vector3 = raycastHit.point - target;
					vector3.y = 0f;
					if (!(vector3.magnitude > 2.5f) && (!Physics.Raycast(raycastHit.point + Vector3.up * 0.1f, Vector3.up, out var hitInfo, 1.2f, layerMask, QueryTriggerInteraction.Ignore) || IsCharacterCollider(hitInfo.collider)))
					{
						float num7 = vector3.magnitude + num4 * 0.05f;
						if (num7 < num2)
						{
							num2 = num7;
							vector = raycastHit.point;
							num3 = num6;
							flag = true;
						}
					}
				}
			}
			if (!flag)
			{
				return false;
			}
			landing = vector;
			rise = num3;
			return true;
		}

		public static bool FindVaultPoint(Vector3 from, Vector3 dest, out Vector3 vault)
		{
			Vector3 vector = dest - from;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.04f)
			{
				vector = UnityEngine.Random.insideUnitSphere;
			}
			else
			{
				vector.Normalize();
			}
			Vector3 normalized = Vector3.Cross(vector, Vector3.up).normalized;
			vault = from;
			Vector3[] array = new Vector3[3]
			{
				from + (vector + normalized * 1.4f).normalized * 2.6f,
				from + (vector - normalized * 1.4f).normalized * 2.6f,
				from + vector * 2.8f
			};
			for (int i = 0; i < array.Length; i++)
			{
				if (SampleNavPoint(array[i], out var snapped) && !(Vector3.Distance(snapped, from) < 1f) && !IsPointNearEntity(snapped))
				{
					float num = snapped.y - from.y;
					if (!(num > 1.2f) && !(num < -2.5f) && !WorldLineBlocked(from + Vector3.up * 1.2f, snapped + Vector3.up * 1.2f))
					{
						vault = snapped;
						return true;
					}
				}
			}
			return false;
		}

		public static bool FindCoverPoint(NavMeshAgent agent, Vector3 self, Vector3 threat, out Vector3 cover)
		{
			cover = self;
			if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.isOnOffMeshLink)
			{
				return false;
			}
			if (_coverPath == null)
			{
				_coverPath = new NavMeshPath();
			}
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = agent.agentTypeID;
			navMeshQueryFilter.areaMask = agent.areaMask;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			Vector3 vector = threat - self;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.04f)
			{
				vector = UnityEngine.Random.insideUnitSphere;
			}
			else
			{
				vector.Normalize();
			}
			Vector3 normalized = Vector3.Cross(vector, Vector3.up).normalized;
			Vector3 vector2 = -vector;
			Vector3[] array = new Vector3[5]
			{
				self + (vector2 + normalized * 1.2f).normalized * 3f,
				self + (vector2 - normalized * 1.2f).normalized * 3f,
				self + vector2 * 3.2f,
				self + normalized * 2.8f,
				self - normalized * 2.8f
			};
			for (int i = 0; i < array.Length; i++)
			{
				if (NavMesh.SamplePosition(array[i], out var hit, 0.8f, filter))
				{
					Vector3 position = hit.position;
					if (!(Mathf.Abs(position.y - self.y) > 0.65f) && !(Vector3.Distance(position, self) < 1.2f) && !HasLineOfSight(position + Vector3.up * 1.2f, threat + Vector3.up * 1.2f) && !HasLineOfSight(position + Vector3.up * 1.6f, threat + Vector3.up * 1.6f) && agent.CalculatePath(position, _coverPath) && _coverPath.status == NavMeshPathStatus.PathComplete)
					{
						cover = position;
						return true;
					}
				}
			}
			return false;
		}

		public static bool DropArcClear(Vector3 from, Vector3 to, float radius = 0.12f, float height = 1.2f)
		{
			Vector3 vector = Vector3.up * (radius + 0.04f);
			Vector3 vector2 = Vector3.up * Mathf.Max(radius + 0.04f, height - radius);
			float num = Mathf.Max(0f, from.y - to.y);
			Vector3 vector3 = to + Vector3.up * num;
			if (WorldCapsuleBlocked(from + vector, from + vector2, radius))
			{
				return false;
			}
			if (WorldCapsuleBlocked(to + vector, vector3 + vector2, radius))
			{
				return false;
			}
			if (WorldCapsuleBlocked(from + vector, vector3 + vector, radius))
			{
				return false;
			}
			if (WorldCapsuleBlocked(from + vector2, vector3 + vector2, radius))
			{
				return false;
			}
			return true;
		}

		public static bool TryFindDropLanding(Vector3 from, Vector3 target, float minDrop, float maxDrop, float maxHorizontal, float radius, float height, out Vector3 landing, out float drop, bool requireTargetProgress = true)
		{
			landing = from;
			drop = 0f;
			Vector3 vector = target - from;
			vector.y = 0f;
			float magnitude = vector.magnitude;
			if (vector.sqrMagnitude < 0.04f)
			{
				vector = Vector3.forward;
			}
			else
			{
				vector /= magnitude;
			}
			float num = Vector3.Distance(from, target);
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			float num2 = float.MaxValue;
			bool result = false;
			for (int i = 0; i < DropScanAngles.Length; i++)
			{
				Vector3 vector2 = Quaternion.AngleAxis(DropScanAngles[i], Vector3.up) * vector;
				float num3 = Mathf.Abs(DropScanAngles[i]) * 0.025f;
				for (int j = 0; j < DropScanDistances.Length; j++)
				{
					float num4 = DropScanDistances[j];
					if (num4 > maxHorizontal)
					{
						break;
					}
					Vector3 vector3 = from + vector2 * num4;
					vector3.y = from.y;
					Vector3 vector4;
					if (Physics.Raycast(vector3 + Vector3.up * 0.5f, Vector3.down, out var hitInfo, maxDrop + 1f, layerMask, QueryTriggerInteraction.Ignore) && hitInfo.normal.y >= 0.65f)
					{
						vector4 = hitInfo.point;
					}
					else
					{
						if (!NavMesh.SamplePosition(vector3, out var hit, 1.2f, -1))
						{
							continue;
						}
						vector4 = hit.position;
					}
					float num5 = from.y - vector4.y;
					if (!(num5 < minDrop) && !(num5 > maxDrop) && TryFindWalkSupport(vector4, out var supported) && !(Mathf.Abs(supported.y - vector4.y) > 0.35f) && !(Vector3.Distance(from, vector4) < 0.9f) && !IsPointNearEntity(supported, 0.75f) && StandingMoveClear(supported, supported, radius, height) && DropArcClear(from, supported, radius, height) && (!requireTargetProgress || !(Vector3.Distance(supported, target) >= num - 0.25f)))
					{
						float num6 = (requireTargetProgress ? Vector3.Distance(supported, target) : (magnitude * 0.1f)) + num3 + num4 * 0.02f;
						if (num6 < num2)
						{
							num2 = num6;
							landing = supported;
							drop = num5;
							result = true;
						}
						break;
					}
				}
			}
			return result;
		}

		public static bool TryFindHighGroundPerch(Vector3 from, Vector3 threatPos, float maxRise, float maxJumpDistance, float arc, float radius, float height, out Vector3 perch, out float heightAboveGround)
		{
			perch = from;
			heightAboveGround = 0f;
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			float num = float.MaxValue;
			bool result = false;
			for (int i = 0; i < PerchRingDistances.Length; i++)
			{
				float num2 = PerchRingDistances[i];
				if (num2 > maxJumpDistance)
				{
					break;
				}
				for (int j = 0; j < 16; j++)
				{
					float f = (float)j * (MathF.PI / 8f);
					Vector3 vector = from + new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f)) * num2;
					if (!Physics.Raycast(new Vector3(vector.x, from.y + maxRise + 0.75f, vector.z), Vector3.down, out var hitInfo, maxRise + 1.05f, layerMask, QueryTriggerInteraction.Ignore) || hitInfo.normal.y < 0.7f || IsCharacterCollider(hitInfo.collider))
					{
						continue;
					}
					float num3 = hitInfo.point.y - from.y;
					if (num3 < 0.5f || num3 > maxRise || !TryFindWalkSupport(hitInfo.point + Vector3.up * 0.02f, out var supported) || Mathf.Abs(supported.y - hitInfo.point.y) > 0.12f)
					{
						continue;
					}
					Vector3 vector2 = supported;
					float num4 = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(vector2.x, vector2.z));
					if (num4 < 1.2f || num4 > maxJumpDistance || IsPointNearEntity(vector2, 0.7f) || !StandingMoveClear(vector2, vector2, radius, height) || !HasSameTopSupport(vector2, Vector3.right * 0.32f) || !HasSameTopSupport(vector2, Vector3.left * 0.32f) || !HasSameTopSupport(vector2, Vector3.forward * 0.32f) || !HasSameTopSupport(vector2, Vector3.back * 0.32f) || (threatPos != default(Vector3) && Vector2.Distance(new Vector2(vector2.x, vector2.z), new Vector2(threatPos.x, threatPos.z)) < 3f) || !JumpPathClear(from, vector2, arc, radius, height))
					{
						continue;
					}
					int num5 = 0;
					float num6 = vector2.y;
					for (int k = 0; k < 4; k++)
					{
						Vector3 dir = k switch
						{
							2 => Vector3.forward, 
							1 => Vector3.left, 
							0 => Vector3.right, 
							_ => Vector3.back, 
						};
						if (HasLowerGroundNear(vector2, dir, out var lowY))
						{
							num5++;
							if (lowY < num6)
							{
								num6 = lowY;
							}
						}
					}
					if (num5 < 2)
					{
						continue;
					}
					float num7 = vector2.y - num6;
					if (num7 < 0.5f)
					{
						continue;
					}
					float num8 = num4 * 0.35f - num7 * 0.45f;
					if (threatPos != default(Vector3))
					{
						float num9 = Vector3.Distance(vector2, threatPos);
						num8 += Mathf.Max(0f, 8f - num9) * 0.12f;
						if (HasLineOfSight(vector2 + Vector3.up * 1.5f, threatPos + Vector3.up))
						{
							num8 -= 0.5f;
						}
					}
					if (num8 < num)
					{
						num = num8;
						perch = vector2;
						heightAboveGround = num7;
						result = true;
					}
				}
			}
			return result;
		}

		private static bool HasSameTopSupport(Vector3 feet, Vector3 offset)
		{
			if (TryFindWalkSupport(feet + offset + Vector3.up * 0.05f, out var supported))
			{
				return Mathf.Abs(supported.y - feet.y) <= 0.16f;
			}
			return false;
		}

		private static bool HasLowerGroundNear(Vector3 feet, Vector3 dir, out float lowY)
		{
			lowY = feet.y;
			bool result = false;
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			for (int i = 0; i < PerchSurroundRadii.Length; i++)
			{
				if (Physics.Raycast(feet + dir * PerchSurroundRadii[i] + Vector3.up * 0.3f, Vector3.down, out var hitInfo, 3.2f, layerMask, QueryTriggerInteraction.Ignore) && !(hitInfo.normal.y < 0.65f) && !IsCharacterCollider(hitInfo.collider) && hitInfo.point.y <= feet.y - 0.4f)
				{
					result = true;
					if (hitInfo.point.y < lowY)
					{
						lowY = hitInfo.point.y;
					}
				}
			}
			return result;
		}

		public static bool TryGetHoldHeight(Vector3 feet, out float height)
		{
			height = 0f;
			if (!TryFindWalkSupport(feet, out var supported) || Mathf.Abs(supported.y - feet.y) > 0.2f)
			{
				return false;
			}
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			int num = 0;
			float y = feet.y;
			for (int i = 0; i < 8; i++)
			{
				Vector3 vector = Quaternion.AngleAxis((float)i * 45f, Vector3.up) * Vector3.forward;
				bool flag = false;
				for (int j = 0; j < PerchSurroundRadii.Length; j++)
				{
					if (Physics.Raycast(feet + vector * PerchSurroundRadii[j] + Vector3.up * 0.3f, Vector3.down, out var hitInfo, 3.2f, layerMask, QueryTriggerInteraction.Ignore) && !(hitInfo.normal.y < 0.65f) && !IsCharacterCollider(hitInfo.collider) && hitInfo.point.y <= feet.y - 0.4f)
					{
						flag = true;
						if (hitInfo.point.y < y)
						{
							y = hitInfo.point.y;
						}
					}
				}
				if (flag)
				{
					num++;
				}
			}
			height = feet.y - y;
			if (num >= 2)
			{
				return height >= 0.5f;
			}
			return false;
		}
	}
}
