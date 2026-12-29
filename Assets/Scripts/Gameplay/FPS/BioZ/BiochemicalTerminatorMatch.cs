using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class BiochemicalTerminatorMatch : BiochemicalMatchBase
	{
		private class TCrateInfo
		{
			public GameObject go;
		}

		private BioZDDA _dda;

		private const int EvolveKills = 3;

		private int _initialInfection;

		private readonly List<TCrateInfo> _tCrates = new List<TCrateInfo>();

		public override bool SupportsSkillProgression => false;

		public override float HumanBaseHp => 1000f;

		public override bool GhostHunterEnabled => true;

		public override BioZDDA Dda => _dda;

		protected override float RespawnLightDmg => 1000f;

		protected override float RespawnHeavyDmg => 2000f;

		protected override int InitialInfectionCount => Mathf.Max(1, _initialInfection);

		protected override void ApplyModeRoomSettings(int mothers)
		{
			_initialInfection = Mathf.Clamp((aiCount + 4) / 8, 1, Mathf.Max(1, Mathf.Min(4, aiCount)));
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
			List<MercAIController> victims = PickInitialInfectionVictims(InitialInfectionCount);
			bool terminatorAssigned = false;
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
					mercAIController.OnMercKilled = null;
					if (base.Squad != null)
					{
						base.Squad.Unassign(mercAIController);
					}
					MarkInfected(victimId);
					FpsSfx.PlayInfection(pos);
					Object.Destroy(mercAIController.gameObject);
					_mercs.Remove(mercAIController);
					yield return null;
					bool flag = !terminatorAssigned;
					terminatorAssigned = true;
					ZombieForm form = (flag ? ZombieForm.Terminator : ZombieForm.Mother);
					ZombieClassId classId = ((!flag) ? BioZConfig.RollZombieClass().id : ZombieClassId.Normal);
					ZombieEnemy zombieEnemy = CreateZombie(pos, form, classId, flag ? 1000f : 1000f, flag ? 4000f : 2000f);
					_zombies.Add(zombieEnemy);
					_zombieOriginBot[zombieEnemy] = victimId;
					PushFeed(flag ? ("⚠\ufe0f " + victimId + " 变异为 终结者！") : (victimId + " 变异为" + zombieEnemy.DisplayName), FeedKind.Infect);
					EventBus.Publish(new ZombieRoarEvent
					{
						position = pos,
						radius = 45f
					});
					yield return null;
				}
			}
			RecalcAliveMercs();
			_infectionStarted = _zombies.Count > 0;
		}

		protected override void ConvertMercToZombie(MercAIController merc, string botId, Vector3 pos, ZombieEnemy killer, string killerName)
		{
			ZombieForm form = BiochemicalMatchBase.InfectionTier(killer);
			ZombieClassId id = BioZConfig.RollZombieClass().id;
			BioZProgression.Snapshot progression = merc.Progression?.CaptureSnapshot();
			EnqueueZombieSpawn(pos, form, id, 1000f, 2000f, botId, 35f, 0f, null, null, progression);
			TryEvolveKiller(killer, 3, 1000f, 2000f);
		}

		protected override void HandleBattleExtras()
		{
			_crateTimer -= Time.deltaTime;
			if (_crateTimer <= 0f)
			{
				_crateTimer = 45f;
				SpawnSharedCrate();
				SpawnSharedCrate(playArrivalSound: false);
			}
			PickupSharedCrate();
		}

		private void SpawnSharedCrate(bool playArrivalSound = true)
		{
			if (_crateSpawns == null || _crateSpawns.Length == 0)
			{
				return;
			}
			Vector3 vector = Vector3.zero;
			for (int i = 0; i < 8; i++)
			{
				vector = _crateSpawns[Random.Range(0, _crateSpawns.Length)] + new Vector3(Random.Range(-1.2f, 1.2f), 0f, Random.Range(-1.2f, 1.2f));
				vector = ZSupplyCrate.SnapToGround(vector);
				if (!CrateSpotOccupied(vector, 1.4f))
				{
					break;
				}
			}
			GameObject gameObject = ZSupplyCrate.Create(base.transform, vector);
			_tCrates.Add(new TCrateInfo
			{
				go = gameObject
			});
			if (playArrivalSound)
			{
				FpsSfx.PlayCrateSpawn(gameObject.transform.position);
			}
		}

		private void PickupSharedCrate()
		{
			for (int num = _tCrates.Count - 1; num >= 0; num--)
			{
				TCrateInfo tCrateInfo = _tCrates[num];
				if (tCrateInfo.go == null)
				{
					_tCrates.RemoveAt(num);
				}
				else
				{
					Vector3 position = tCrateInfo.go.transform.position;
					for (int i = 0; i < _mercs.Count; i++)
					{
						MercAIController mercAIController = _mercs[i];
						if (!(mercAIController == null) && !mercAIController.IsDead && !(Vector3.Distance(position, mercAIController.transform.position) > 1.5f))
						{
							mercAIController.ApplyCrateBoost(10f);
							_tCrates.RemoveAt(num);
							Object.Destroy(tCrateInfo.go);
							break;
						}
					}
				}
			}
		}

		private bool CrateSpotOccupied(Vector3 p, float minDist)
		{
			float num = minDist * minDist;
			for (int i = 0; i < _tCrates.Count; i++)
			{
				TCrateInfo tCrateInfo = _tCrates[i];
				if (!(tCrateInfo.go == null))
				{
					Vector3 position = tCrateInfo.go.transform.position;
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
			TCrateInfo tCrateInfo = FindInteractableCrate(player);
			if (tCrateInfo == null)
			{
				return false;
			}
			string text = ZSupplyCrate.GrantRandomReward(player, SupportsSkillProgression);
			if (!string.IsNullOrEmpty(text))
			{
				PushFeed("拾取补给箱：" + text, FeedKind.Info);
			}
			_tCrates.Remove(tCrateInfo);
			if (tCrateInfo.go != null)
			{
				Object.Destroy(tCrateInfo.go);
			}
			return true;
		}

		private TCrateInfo FindInteractableCrate(FpsPlayerController player)
		{
			if (player == null || player.IsDead || player.IsZombieForm || _tCrates.Count == 0)
			{
				return null;
			}
			Vector3 position = player.transform.position;
			TCrateInfo result = null;
			float num = 2.2f;
			for (int i = 0; i < _tCrates.Count; i++)
			{
				TCrateInfo tCrateInfo = _tCrates[i];
				if (tCrateInfo.go == null)
				{
					continue;
				}
				Vector3 position2 = tCrateInfo.go.transform.position;
				if (!(Mathf.Abs(position2.y - position.y) > 1.8f))
				{
					float num2 = position2.x - position.x;
					float num3 = position2.z - position.z;
					float num4 = Mathf.Sqrt(num2 * num2 + num3 * num3);
					if (num4 < num)
					{
						num = num4;
						result = tCrateInfo;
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
			foreach (TCrateInfo tCrate in _tCrates)
			{
				if (!(tCrate.go == null))
				{
					float num2 = Vector3.Distance(from, tCrate.go.transform.position);
					if (num2 < num)
					{
						num = num2;
						value = tCrate.go.transform.position;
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
			foreach (TCrateInfo tCrate in _tCrates)
			{
				if (tCrate.go != null)
				{
					results.Add(tCrate.go.transform.position);
				}
			}
		}

		protected override void OnRoundSettledForMode(bool humanWon)
		{
			if (_dda != null)
			{
				float playerHp = ((_player != null && _player.MaxHpValue > 0f) ? Mathf.Clamp01(_player.Hp / _player.MaxHpValue) : 0f);
				_dda.OnRoundSettled(humanWon, _playerKills, _playerDeaths, playerHp);
			}
		}

		protected override void OnRoundReset()
		{
			_tCrates.Clear();
		}
	}
}
