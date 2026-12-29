using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class BiochemicalZMatch : BiochemicalMatchBase
	{
		private sealed class BlackHoleField
		{
			public Vector3 Center;

			public float StartsAt;

			public float NextPull;

			public LineRenderer Ring;
		}

		private class ZCrateInfo
		{
			public GameObject go;
		}

		[Header("生化Z配置")]
		public int motherCount = 2;

		public int zombieEvolveKills = 3;

		[Header("Z箱")]
		public float crateInterval = 45f;

		public float cratePickupRadius = 1.5f;

		private const float CrateInteractRadius = 2.2f;

		public float crateBoostDuration = 10f;

		private BioZDDA _dda;

		private bool _heroAnnounced;

		private readonly Dictionary<ZombieEnemy, float> _huntingMarks = new Dictionary<ZombieEnemy, float>();

		private readonly List<ZombieEnemy> _expiredHuntingMarks = new List<ZombieEnemy>();

		private const float BlackHoleRadius = 4f;

		private const float BlackHoleWarning = 1f;

		private const float BlackHoleDuration = 1f;

		private readonly List<BlackHoleField> _blackHoles = new List<BlackHoleField>();

		private Material _blackHoleMaterial;

		private readonly List<ZCrateInfo> _zCrates = new List<ZCrateInfo>();

		public override BioZDDA Dda => _dda;

		protected override int InitialInfectionCount => motherCount;

		public override int ZombieEvolveKills => zombieEvolveKills;

		protected override void ApplyModeRoomSettings(int mothers)
		{
			if (mothers >= 0)
			{
				motherCount = Mathf.Clamp(mothers, 0, Mathf.Max(0, aiCount));
			}
		}

		public override void StartMatch()
		{
			if (_dda == null)
			{
				_dda = new BioZDDA();
			}
			if (base.Squad == null)
			{
				base.Squad = base.gameObject.AddComponent<SquadCoordinator>();
				base.Squad.Init(this);
			}
			base.StartMatch();
		}

		protected override IEnumerator CreateInitialZombiesRoutine()
		{
			List<MercAIController> victims = PickInitialInfectionVictims(motherCount);
			for (int i = 0; i < victims.Count; i++)
			{
				MercAIController mercAIController = victims[i];
				if (mercAIController == null)
				{
					if (!(_player == null))
					{
						ZombieClassDef zombieClassDef = BioZConfig.RollZombieClass();
						_player.InfectAsInitialMother(zombieClassDef.id);
						EventBus.Publish(new ZombieRoarEvent
						{
							position = _player.transform.position,
							radius = 45f
						});
						yield return null;
					}
				}
				else if (_mercs.Contains(mercAIController))
				{
					Vector3 pos = mercAIController.transform.position;
					string victimId = mercAIController.BotId;
					BioZProgression.Snapshot progression = mercAIController.Progression?.CaptureSnapshot();
					mercAIController.OnMercKilled = null;
					if (base.Squad != null)
					{
						base.Squad.Unassign(mercAIController);
					}
					MarkInfected(victimId);
					FpsSfx.PlayInfection(pos);
					UnityEngine.Object.Destroy(mercAIController.gameObject);
					_mercs.Remove(mercAIController);
					yield return null;
					ZombieClassDef zombieClassDef2 = BioZConfig.RollZombieClass();
					ZombieEnemy zombieEnemy = CreateZombie(pos, ZombieForm.Mother, zombieClassDef2.id);
					if (!(zombieEnemy == null))
					{
						zombieEnemy.Progression?.RestoreSnapshot(progression);
						_zombies.Add(zombieEnemy);
						_zombieOriginBot[zombieEnemy] = victimId;
						PushFeed(victimId + " 变异为" + zombieClassDef2.name + "母体", FeedKind.Infect);
						EventBus.Publish(new ZombieRoarEvent
						{
							position = pos,
							radius = 45f
						});
						yield return null;
					}
				}
			}
			RecalcAliveMercs();
			_infectionStarted = _zombies.Count > 0;
		}

		internal void ApplyInfectionRally(ZombieEnemy source)
		{
			if (_phase != Phase.Battle || source == null || source.IsDead || source.IsHound)
			{
				return;
			}
			bool flag = source.IsPlayerProxy && _player != null && _player.ZombieProxy == source;
			if (!flag && !_zombies.Contains(source))
			{
				return;
			}
			float num = ((source.Progression != null) ? source.Progression.GetInfectionRallyHealRatio() : 0f);
			if (num <= 0f)
			{
				return;
			}
			Vector3 vector = (flag ? _player.transform.position : source.transform.position);
			float num2 = 36f;
			foreach (ZombieEnemy zombie in _zombies)
			{
				if (!(zombie == null) && !(zombie == source) && !zombie.IsDead && !zombie.IsHound && !zombie.IsPlayerProxy && (zombie.transform.position - vector).sqrMagnitude <= num2)
				{
					zombie.HealFromAlly(zombie.MaxHpValue * num);
				}
			}
			if (!flag && _player != null && (_player.transform.position - vector).sqrMagnitude <= num2)
			{
				_player.HealZombieFromInfection(num);
			}
		}

		protected override void ConvertMercToZombie(MercAIController merc, string botId, Vector3 pos, ZombieEnemy killer, string killerName)
		{
			ApplyInfectionRally(merc.LethalDamageSource);
			BioZProgression progression = merc.Progression;
			ZombieForm zombieForm = BiochemicalMatchBase.InfectionTier(killer);
			ZombieForm form = progression?.ResolveInfectionForm(zombieForm) ?? zombieForm;
			ZombieClassId id = BioZConfig.RollZombieClass().id;
			BioZProgression.Snapshot progression2 = progression?.CaptureSnapshot();
			EnqueueZombieSpawn(pos, form, id, -1f, -1f, botId, 35f, 0f, null, null, progression2);
			if (killer != null && killer.Progression != null)
			{
				killer.Progression.AddInfectionXp();
			}
			TryEvolveKiller(killer, zombieEvolveKills);
		}

		internal void MarkHuntingHit(FpsPlayerController player, ZombieEnemy target)
		{
			if (!(player == null) && !(player != _player) && !player.IsDead && !player.IsZombieForm)
			{
				BioZProgression activeProgression = player.ActiveProgression;
				if ((object)activeProgression != null && activeProgression.HasHuntingInstinct)
				{
					MarkHuntingZombie(target);
				}
			}
		}

		internal void MarkHuntingZombie(ZombieEnemy target)
		{
			if (_phase == Phase.Battle && !(target == null) && !target.IsDead)
			{
				_huntingMarks[target] = Time.time + 15f;
			}
		}

		internal void CollectHuntingMarks(List<Vector3> anchors)
		{
			anchors.Clear();
			if (_phase != Phase.Battle)
			{
				return;
			}
			_expiredHuntingMarks.Clear();
			foreach (KeyValuePair<ZombieEnemy, float> huntingMark in _huntingMarks)
			{
				if (huntingMark.Key == null || huntingMark.Key.IsDead || huntingMark.Value <= Time.time)
				{
					_expiredHuntingMarks.Add(huntingMark.Key);
				}
				else if (_player != null && !_player.IsDead && !_player.IsZombieForm)
				{
					anchors.Add(huntingMark.Key.transform.position + Vector3.up * 1.15f);
				}
			}
			foreach (ZombieEnemy expiredHuntingMark in _expiredHuntingMarks)
			{
				_huntingMarks.Remove(expiredHuntingMark);
			}
		}

		internal bool IsHuntingMarked(ZombieEnemy target)
		{
			if (_phase == Phase.Battle && target != null && !target.IsDead && _huntingMarks.TryGetValue(target, out var value))
			{
				return Time.time < value;
			}
			return false;
		}

		internal void InvalidateHuntingTarget()
		{
			_huntingMarks.Clear();
		}

		private void ClearHuntingMark()
		{
			InvalidateHuntingTarget();
		}

		internal void SpawnBlackHole(Vector3 deathPoint, BioZProgression progression)
		{
			if (_phase != Phase.Battle || progression == null || !progression.HasBlackHole)
			{
				return;
			}
			if (_blackHoleMaterial == null)
			{
				Shader shader = Shader.Find("Sprites/Default");
				if (shader == null)
				{
					return;
				}
				_blackHoleMaterial = new Material(shader);
			}
			GameObject obj = new GameObject("BioZ Black Hole Warning");
			obj.transform.SetParent(base.transform);
			obj.transform.position = deathPoint + Vector3.up * 0.1f;
			LineRenderer lineRenderer = obj.AddComponent<LineRenderer>();
			lineRenderer.sharedMaterial = _blackHoleMaterial;
			lineRenderer.useWorldSpace = false;
			lineRenderer.loop = true;
			lineRenderer.positionCount = 48;
			lineRenderer.widthMultiplier = 0.12f;
			Color color3 = (lineRenderer.startColor = (lineRenderer.endColor = new Color(1f, 0.65f, 0.1f)));
			for (int i = 0; i < lineRenderer.positionCount; i++)
			{
				float f = (float)i * (MathF.PI * 2f / (float)lineRenderer.positionCount);
				lineRenderer.SetPosition(i, new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f)) * 4f);
			}
			float num = Time.time + 1f;
			_blackHoles.Add(new BlackHoleField
			{
				Center = deathPoint,
				Ring = lineRenderer,
				StartsAt = num,
				NextPull = num
			});
		}

		private void LateUpdate()
		{
			if (_phase != Phase.Battle)
			{
				return;
			}
			float time = Time.time;
			for (int num = _blackHoles.Count - 1; num >= 0; num--)
			{
				BlackHoleField blackHoleField = _blackHoles[num];
				if (time >= blackHoleField.StartsAt + 1f)
				{
					UnityEngine.Object.Destroy(blackHoleField.Ring.gameObject);
					_blackHoles.RemoveAt(num);
				}
				else if (!(time < blackHoleField.NextPull))
				{
					blackHoleField.NextPull = time + 0.25f;
					Color color3 = (blackHoleField.Ring.startColor = (blackHoleField.Ring.endColor = new Color(0.85f, 0.25f, 1f)));
					if (_player != null && !_player.IsDead && !_player.IsZombieForm && InBlackHoleReach(_player.transform.position, blackHoleField.Center, out var distance))
					{
						_player.PullTowardsInstant(blackHoleField.Center, Mathf.Max(0.9f, distance - 0.45f), blackHole: true);
					}
					foreach (MercAIController merc in _mercs)
					{
						if (merc != null && !merc.IsDead && InBlackHoleReach(merc.transform.position, blackHoleField.Center, out var distance2))
						{
							merc.PullTowards(blackHoleField.Center, Mathf.Min(0.45f, distance2 - 0.9f), blackHole: true);
						}
					}
				}
			}
		}

		private static bool InBlackHoleReach(Vector3 pos, Vector3 center, out float distance)
		{
			Vector3 vector = pos - center;
			float num = Mathf.Abs(vector.y);
			vector.y = 0f;
			distance = vector.magnitude;
			if (num <= 0.75f && distance > 0.95f && distance <= 4f)
			{
				return !BotPerception.WorldLineBlocked(pos + Vector3.up, center + Vector3.up);
			}
			return false;
		}

		private void ClearBlackHoles()
		{
			foreach (BlackHoleField blackHole in _blackHoles)
			{
				if (blackHole.Ring != null)
				{
					UnityEngine.Object.Destroy(blackHole.Ring.gameObject);
				}
			}
			_blackHoles.Clear();
			if (_player != null)
			{
				_player.CancelBlackHolePull();
			}
		}

		private void OnDisable()
		{
			ClearBlackHoles();
			ClearHuntingMark();
		}

		private void OnDestroy()
		{
			if (_blackHoleMaterial != null)
			{
				UnityEngine.Object.Destroy(_blackHoleMaterial);
			}
		}

		protected override void HandleBattleExtras()
		{
			_crateTimer -= Time.deltaTime;
			if (_crateTimer <= 0f)
			{
				_crateTimer = crateInterval;
				SpawnCrate();
				SpawnCrate(playArrivalSound: false);
			}
			CheckCratePickup();
		}

		private void SpawnCrate(bool playArrivalSound = true)
		{
			if (_crateSpawns == null || _crateSpawns.Length == 0)
			{
				return;
			}
			Vector3 vector = Vector3.zero;
			for (int i = 0; i < 8; i++)
			{
				vector = _crateSpawns[UnityEngine.Random.Range(0, _crateSpawns.Length)] + new Vector3(UnityEngine.Random.Range(-1.2f, 1.2f), 0f, UnityEngine.Random.Range(-1.2f, 1.2f));
				vector = ZSupplyCrate.SnapToGround(vector);
				if (!CrateSpotOccupied(vector, 1.4f))
				{
					break;
				}
			}
			GameObject gameObject = ZSupplyCrate.Create(base.transform, vector);
			_zCrates.Add(new ZCrateInfo
			{
				go = gameObject
			});
			if (playArrivalSound)
			{
				FpsSfx.PlayCrateSpawn(gameObject.transform.position);
			}
		}

		private void CheckCratePickup()
		{
			for (int num = _zCrates.Count - 1; num >= 0; num--)
			{
				ZCrateInfo zCrateInfo = _zCrates[num];
				if (zCrateInfo.go == null)
				{
					_zCrates.RemoveAt(num);
				}
				else
				{
					Vector3 position = zCrateInfo.go.transform.position;
					for (int i = 0; i < _mercs.Count; i++)
					{
						MercAIController mercAIController = _mercs[i];
						if (!(mercAIController == null) && !mercAIController.IsDead && !(Vector3.Distance(position, mercAIController.transform.position) > cratePickupRadius))
						{
							mercAIController.ApplyCrateBoost(crateBoostDuration);
							_zCrates.RemoveAt(num);
							UnityEngine.Object.Destroy(zCrateInfo.go);
							break;
						}
					}
				}
			}
		}

		private bool CrateSpotOccupied(Vector3 p, float minDist)
		{
			float num = minDist * minDist;
			for (int i = 0; i < _zCrates.Count; i++)
			{
				ZCrateInfo zCrateInfo = _zCrates[i];
				if (!(zCrateInfo.go == null))
				{
					Vector3 position = zCrateInfo.go.transform.position;
					float num2 = position.x - p.x;
					float num3 = position.z - p.z;
					if (num2 * num2 + num3 * num3 < num)
					{
						return true;
					}
				}
			}
			return false;
		}

		public override bool CanInteractCrate(FpsPlayerController player)
		{
			return FindInteractableCrate(player) != null;
		}

		public override bool TryInteractCrate(FpsPlayerController player)
		{
			ZCrateInfo zCrateInfo = FindInteractableCrate(player);
			if (zCrateInfo == null)
			{
				return false;
			}
			string text = ZSupplyCrate.GrantRandomReward(player, SupportsSkillProgression);
			if (!string.IsNullOrEmpty(text))
			{
				PushFeed("拾取补给箱：" + text, FeedKind.Info);
			}
			_zCrates.Remove(zCrateInfo);
			if (zCrateInfo.go != null)
			{
				UnityEngine.Object.Destroy(zCrateInfo.go);
			}
			return true;
		}

		private ZCrateInfo FindInteractableCrate(FpsPlayerController player)
		{
			if (player == null || player.IsDead || player.IsZombieForm || _zCrates.Count == 0)
			{
				return null;
			}
			Vector3 position = player.transform.position;
			ZCrateInfo result = null;
			float num = 2.2f;
			for (int i = 0; i < _zCrates.Count; i++)
			{
				ZCrateInfo zCrateInfo = _zCrates[i];
				if (zCrateInfo.go == null)
				{
					continue;
				}
				Vector3 position2 = zCrateInfo.go.transform.position;
				if (!(Mathf.Abs(position2.y - position.y) > 1.8f))
				{
					float num2 = position2.x - position.x;
					float num3 = position2.z - position.z;
					float num4 = Mathf.Sqrt(num2 * num2 + num3 * num3);
					if (num4 < num)
					{
						num = num4;
						result = zCrateInfo;
					}
				}
			}
			return result;
		}

		public override Vector3? FindNearestSupplyCrate(Vector3 from, float maxDist)
		{
			Vector3 value = Vector3.zero;
			float num = maxDist;
			bool flag = false;
			foreach (ZCrateInfo zCrate in _zCrates)
			{
				if (!(zCrate.go == null))
				{
					float num2 = Vector3.Distance(from, zCrate.go.transform.position);
					if (num2 < num)
					{
						num = num2;
						value = zCrate.go.transform.position;
						flag = true;
					}
				}
			}
			if (!flag)
			{
				return null;
			}
			return value;
		}

		public override void GetSupplyCratePositions(List<Vector3> results)
		{
			if (results == null)
			{
				return;
			}
			results.Clear();
			foreach (ZCrateInfo zCrate in _zCrates)
			{
				if (zCrate.go != null)
				{
					results.Add(zCrate.go.transform.position);
				}
			}
		}

		protected override void OnRoundSettledForMode(bool humanWon)
		{
			ClearBlackHoles();
			ClearHuntingMark();
			if (Dda != null)
			{
				float playerHp = ((_player != null && _player.MaxHpValue > 0f) ? Mathf.Clamp01(_player.Hp / _player.MaxHpValue) : 0f);
				Dda.OnRoundSettled(humanWon, _playerKills, _playerDeaths, playerHp);
			}
		}

		protected override void OnRoundReset()
		{
			ClearBlackHoles();
			ClearHuntingMark();
			_zCrates.Clear();
			IsHeroPhase = false;
			_heroAnnounced = false;
		}

		private void EnterHeroPhase()
		{
			IsHeroPhase = true;
			if (_player != null && !_player.IsDead && !_player.IsZombieForm)
			{
				_player.BecomeHero();
			}
			else
			{
				List<MercAIController> list = new List<MercAIController>();
				foreach (MercAIController merc in _mercs)
				{
					if (merc != null && !merc.IsDead)
					{
						list.Add(merc);
					}
				}
				if (list.Count > 0)
				{
					list[UnityEngine.Random.Range(0, list.Count)].BecomeHero();
				}
			}
			foreach (ZombieEnemy zombie in _zombies)
			{
				if (zombie != null && !zombie.IsDead)
				{
					zombie.ApplyHeroBerserk();
				}
			}
			if (!_heroAnnounced)
			{
				_heroAnnounced = true;
				Debug.Log("[BioZ] ⚡ 英雄决战阶段开启 —— 僵尸陷入狂暴！");
			}
		}
	}
}
