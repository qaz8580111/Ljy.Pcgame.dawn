using System;
using System.Collections.Generic;
using Dawn.Scene;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class BioZZone : MonoBehaviour
	{
		public enum Kind
		{
			Fire,
			Web,
			Slime,
			Smoke,
			Vaccine
		}

		private const float DamageVisualHeight = 0.65f;

		private const float DamageVisualScale = 0.55f;

		private Kind _kind;

		private float _radius;

		private float _lifeUntil;

		private float _tickTimer;

		private float _fxTimer;

		private Color _fxColor = Color.white;

		private float _vaccineDamageAcc;

		private FpsPlayerController _vaccinePlayer;

		private MercAIController _vaccineBot;

		private readonly HashSet<ZombieEnemy> _vaccineVictims = new HashSet<ZombieEnemy>();

		private readonly Dictionary<Transform, float> _dwell = new Dictionary<Transform, float>();

		private static readonly List<BioZZone> _smokes = new List<BioZZone>(4);

		private readonly List<Transform> _liveBuf = new List<Transform>(16);

		private readonly List<Transform> _staleBuf = new List<Transform>(16);

		public static bool IsConcealed(Vector3 worldPos)
		{
			for (int i = 0; i < _smokes.Count; i++)
			{
				BioZZone bioZZone = _smokes[i];
				if (!(bioZZone == null))
				{
					Vector3 vector = worldPos - bioZZone.transform.position;
					vector.y = 0f;
					if (vector.sqrMagnitude <= bioZZone._radius * bioZZone._radius)
					{
						return true;
					}
				}
			}
			return false;
		}

		internal static bool CrossesSmoke(Vector3 from, Vector3 to)
		{
			Vector2 vector = new Vector2(from.x, from.z);
			Vector2 vector2 = new Vector2(to.x - from.x, to.z - from.z);
			float sqrMagnitude = vector2.sqrMagnitude;
			foreach (BioZZone smoke in _smokes)
			{
				if (!(smoke == null))
				{
					Vector3 position = smoke.transform.position;
					Vector2 vector3 = new Vector2(position.x, position.z) - vector;
					float num = ((sqrMagnitude > 0f) ? Mathf.Clamp01(Vector2.Dot(vector3, vector2) / sqrMagnitude) : 0f);
					if ((vector3 - vector2 * num).sqrMagnitude <= smoke._radius * smoke._radius)
					{
						return true;
					}
				}
			}
			return false;
		}

		public static BioZZone Spawn(Kind kind, Vector3 pos, float vaccineScale = 1f, FpsPlayerController vaccinePlayer = null, MercAIController vaccineBot = null)
		{
			GameObject gameObject = new GameObject($"BioZZone_{kind}");
			BioZZone bioZZone = gameObject.AddComponent<BioZZone>();
			gameObject.transform.position = pos;
			Color color;
			float num;
			switch (kind)
			{
			case Kind.Fire:
				color = new Color(1f, 0.45f, 0.1f);
				num = 0.65f;
				bioZZone._radius = 5f;
				bioZZone._lifeUntil = Time.time + 8f;
				break;
			case Kind.Web:
				color = new Color(0.85f, 0.9f, 1f);
				num = 0.6f;
				bioZZone._radius = 5f;
				bioZZone._lifeUntil = Time.time + 4f;
				break;
			case Kind.Smoke:
				color = new Color(0.72f, 0.75f, 0.8f);
				num = 2.6f;
				bioZZone._radius = 6f;
				bioZZone._lifeUntil = Time.time + 8f;
				break;
			case Kind.Vaccine:
				color = new Color(0.35f, 0.95f, 0.45f);
				num = 0.65f;
				bioZZone._radius = 6f;
				bioZZone._lifeUntil = Time.time + 8f * vaccineScale;
				break;
			default:
				color = new Color(0.4f, 0.85f, 0.3f);
				num = 0.8f;
				bioZZone._radius = 4f;
				bioZZone._lifeUntil = Time.time + 6f;
				break;
			}
			bioZZone._kind = kind;
			bioZZone._vaccinePlayer = vaccinePlayer;
			bioZZone._vaccineBot = vaccineBot;
			bioZZone._fxColor = color;
			if (kind == Kind.Smoke)
			{
				_smokes.Add(bioZZone);
			}
			int num2 = LayerMask.NameToLayer("MinimapHidden");
			switch (kind)
			{
			case Kind.Smoke:
			case Kind.Vaccine:
				BioZSmokeFx.Attach(gameObject.transform, bioZZone._radius, kind == Kind.Vaccine, bioZZone._lifeUntil);
				return bioZZone;
			case Kind.Fire:
				BioZZoneFlame.Attach(gameObject.transform, bioZZone._radius, color, 0.55f, bioZZone._lifeUntil);
				ZombieFx.Flame(gameObject.transform.position, bioZZone._radius * 0.78f, new Color(1f, 0.52f, 0.1f, 0.95f), 40);
				return bioZZone;
			default:
			{
				GameObject gameObject2 = WhiteboxFactory.CreateBox(gameObject, "Zone", PrimitiveType.Cube, new Vector3(0f, num * 0.5f, 0f), new Vector3(bioZZone._radius * 2f, num, bioZZone._radius * 2f), color, emissive: true);
				if (gameObject2 != null)
				{
					Collider component = gameObject2.GetComponent<Collider>();
					if (component != null)
					{
						UnityEngine.Object.Destroy(component);
					}
					MeshRenderer component2 = gameObject2.GetComponent<MeshRenderer>();
					if (component2 != null)
					{
						component2.material.SetFloat("_Surface", 1f);
						component2.material.renderQueue = 3000;
						Color color2 = component2.material.color;
						color2.a = 0.35f;
						component2.material.color = color2;
					}
					if (num2 >= 0)
					{
						Transform[] componentsInChildren = gameObject2.GetComponentsInChildren<Transform>(includeInactive: true);
						for (int i = 0; i < componentsInChildren.Length; i++)
						{
							componentsInChildren[i].gameObject.layer = num2;
						}
					}
					gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
				}
				return bioZZone;
			}
			}
		}

		private void OnDestroy()
		{
			if (_kind == Kind.Smoke)
			{
				_smokes.Remove(this);
			}
		}

		private void Update()
		{
			if (Time.time >= _lifeUntil)
			{
				UnityEngine.Object.Destroy(base.gameObject);
				return;
			}
			_fxTimer -= Time.deltaTime;
			if (_fxTimer <= 0f)
			{
				_fxTimer = 0.12f;
				if (_kind == Kind.Fire)
				{
					ZombieFx.Flame(base.transform.position, _radius * 0.72f, _fxColor, 8, lowProfile: true);
				}
			}
			if (_kind == Kind.Smoke)
			{
				return;
			}
			_tickTimer -= Time.deltaTime;
			if (_tickTimer > 0f)
			{
				return;
			}
			_tickTimer = 0.5f;
			Collider[] array = Physics.OverlapSphere(base.transform.position, _radius);
			switch (_kind)
			{
			case Kind.Fire:
			{
				FpsPlayerController instance = FpsPlayerController.Instance;
				Collider[] array2 = array;
				foreach (Collider collider2 in array2)
				{
					ZombieEnemy componentInParent = collider2.GetComponentInParent<ZombieEnemy>();
					if (!(componentInParent == null) && !componentInParent.IsDead && !componentInParent.IsPlayerProxy)
					{
						Vector3 vector = componentInParent.transform.position - base.transform.position;
						vector.y = 0f;
						float num = Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(vector.magnitude / _radius));
						float dmg = 25f * num;
						ZombieFx.Blood(collider2.ClosestPoint(base.transform.position), Vector3.up, 4, 0.9f);
						componentInParent.TakeDamage(dmg, collider2.ClosestPoint(base.transform.position), fromMelee: false, 0f, fromLocalPlayer: true, isDot: true);
						if (instance != null)
						{
							instance.AddZoneDamageResult(dmg, componentInParent.IsDead);
						}
					}
				}
				break;
			}
			case Kind.Web:
			{
				Collider[] array2 = array;
				for (int i = 0; i < array2.Length; i++)
				{
					ZombieEnemy componentInParent2 = array2[i].GetComponentInParent<ZombieEnemy>();
					if (componentInParent2 != null && !componentInParent2.IsDead)
					{
						componentInParent2.ApplyRoot(2f);
					}
				}
				break;
			}
			case Kind.Vaccine:
			{
				_vaccineVictims.Clear();
				Collider[] array2 = array;
				foreach (Collider collider3 in array2)
				{
					ZombieEnemy zombieEnemy = collider3.GetComponentInParent<ZombieEnemy>();
					if (zombieEnemy == null)
					{
						FpsPlayerController componentInParent3 = collider3.GetComponentInParent<FpsPlayerController>();
						if ((object)componentInParent3 != null && componentInParent3.IsZombieForm)
						{
							zombieEnemy = componentInParent3.ZombieProxy;
						}
					}
					if (zombieEnemy == null || zombieEnemy.IsDead)
					{
						continue;
					}
					FpsPlayerController fpsPlayerController = (zombieEnemy.IsPlayerProxy ? FpsPlayerController.Instance : null);
					if ((zombieEnemy.IsPlayerProxy && (fpsPlayerController == null || fpsPlayerController == _vaccinePlayer || fpsPlayerController.IsDead || fpsPlayerController.IsRespawning || !fpsPlayerController.IsZombieForm)) || !_vaccineVictims.Add(zombieEnemy))
					{
						continue;
					}
					Vector3 vector2 = zombieEnemy.transform.position - base.transform.position;
					vector2.y = 0f;
					float num2 = Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(vector2.magnitude / _radius));
					float dmg2 = 15f * num2;
					ZombieFx.Blood(collider3.ClosestPoint(base.transform.position), Vector3.up, 3, 0.8f);
					float num3 = ((fpsPlayerController != null) ? fpsPlayerController.Hp : zombieEnemy.HpValue);
					zombieEnemy.TakeDamage(dmg2, collider3.ClosestPoint(base.transform.position), fromMelee: false, 0f, _vaccinePlayer != null, isDot: true);
					float num4 = Mathf.Max(0f, num3 - Mathf.Max(0f, (fpsPlayerController != null) ? fpsPlayerController.Hp : zombieEnemy.HpValue));
					if (num4 <= 0f)
					{
						continue;
					}
					if (_vaccinePlayer != null && !_vaccinePlayer.IsZombieForm)
					{
						_vaccinePlayer.AddZoneDamageResult(num4, zombieEnemy.IsDead);
					}
					if (_vaccineBot != null && !_vaccineBot.IsDead)
					{
						_vaccineBot.Progression?.AddDamageXp(num4);
					}
					_vaccineDamageAcc += num4;
					while (_vaccineDamageAcc >= 20f)
					{
						_vaccineDamageAcc -= 20f;
						if (_vaccinePlayer != null && !_vaccinePlayer.IsZombieForm)
						{
							_vaccinePlayer.AddVaccineReserveBullet();
						}
						if (_vaccineBot != null && !_vaccineBot.IsDead)
						{
							_vaccineBot.AddVaccineReserveBullet();
						}
					}
				}
				break;
			}
			case Kind.Slime:
			{
				Collider[] array2 = array;
				foreach (Collider collider in array2)
				{
					MercAIController merc = collider.GetComponentInParent<MercAIController>();
					if (merc != null && !merc.IsDead)
					{
						merc.ApplySlimeSlow();
						DwellCheck(merc.transform, 2f, delegate
						{
							merc.ApplySlimeRoot(2f);
						});
						continue;
					}
					FpsPlayerController pc = collider.GetComponentInParent<FpsPlayerController>();
					if (pc != null && !pc.IsDead && !pc.IsZombieForm)
					{
						pc.ApplySlimeSlow();
						DwellCheck(pc.transform, 2f, delegate
						{
							pc.ApplySlimeRoot(2f);
						});
					}
				}
				CleanupDwell(array);
				break;
			}
			case Kind.Smoke:
				break;
			}
		}

		private void DwellCheck(Transform t, float rootAfter, Action rootFn)
		{
			_dwell.TryGetValue(t, out var value);
			value += 0.5f;
			if (value >= rootAfter)
			{
				rootFn();
				_dwell[t] = 0f;
			}
			else
			{
				_dwell[t] = value;
			}
		}

		private void CleanupDwell(Collider[] inZone)
		{
			if (_dwell.Count == 0)
			{
				return;
			}
			_liveBuf.Clear();
			for (int i = 0; i < inZone.Length; i++)
			{
				Transform root = inZone[i].transform.root;
				if (root != null && !_liveBuf.Contains(root))
				{
					_liveBuf.Add(root);
				}
			}
			Dictionary<Transform, float>.KeyCollection keys = _dwell.Keys;
			_staleBuf.Clear();
			foreach (Transform item in keys)
			{
				if (item == null || !_liveBuf.Contains(item.root))
				{
					_staleBuf.Add(item);
				}
			}
			foreach (Transform item2 in _staleBuf)
			{
				_dwell.Remove(item2);
			}
		}
	}
}
