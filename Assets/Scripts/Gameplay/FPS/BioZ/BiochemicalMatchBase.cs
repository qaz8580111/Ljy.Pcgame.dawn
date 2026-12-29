using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Settings;
using Dawn.Story;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public abstract class BiochemicalMatchBase : MonoBehaviour
	{
		protected enum Phase
		{
			Warmup,
			Battle,
			End
		}

		protected enum MatchResult
		{
			None,
			Win,
			Lose
		}

		public struct ScoreRow
		{
			public string name;

			public int level;

			public int kills;

			public int deaths;

			public bool alive;

			public bool isPlayer;

			public bool infected;

			public bool dead;
		}

		protected class BotScore
		{
			public string botId;

			public int level;

			public int kills;

			public int deaths;

			public bool alive;

			public bool infected;

			public bool dead;
		}

		public enum FeedKind
		{
			Kill,
			Infect,
			Death,
			Info
		}

		public struct FeedEntry
		{
			public string text;

			public FeedKind kind;

			public float time;

			public bool skull;
		}

		protected struct PendingZombieSpawn
		{
			public Vector3 pos;

			public ZombieForm form;

			public ZombieClassId classId;

			public float lightDmg;

			public float heavyDmg;

			public string originBot;

			public float roarRadius;

			public float spawnInvuln;

			public UnityEngine.Object painMemorySource;

			public MutationSkillDef? painMemorySkill;

			public BioZProgression.Snapshot progression;
		}

		internal struct BotMatchSample
		{
			public float RemainingSeconds;

			public int Humans;

			public int Zombies;

			public int PendingZombies;
		}

		public struct BotNameplate
		{
			public Vector3 anchor;

			public Vector3 visibilityPoint;

			public string text;

			public bool isZombie;
		}

		protected Phase _phase;

		protected MatchResult _result;

		public static Action OnSeriesOver;

		protected Func<IEnumerator> _sceneRebuilder;

		[Header("对战时序")]
		public float warmupDuration = 20f;

		public float battleDuration = 180f;

		[Header("BOT配置")]
		public int aiCount = 16;

		public string botProfileId = "default";

		protected Vector3[] _mercSpawns;

		protected Vector3[] _motherSpawns;

		protected Vector3[] _crateSpawns;

		protected FpsPlayerController _player;

		protected Bounds _mapBounds;

		protected float _groundY = float.NaN;

		protected readonly List<MercAIController> _mercs = new List<MercAIController>();

		protected readonly List<ZombieEnemy> _zombies = new List<ZombieEnemy>();

		protected int _aliveMercCount;

		protected bool _infectionStarted;

		private int _roundStartHumanCount = -1;

		protected readonly List<BotScore> _botScores = new List<BotScore>();

		private static readonly Dictionary<string, BioZProgression.Snapshot> _carryBotProgression = new Dictionary<string, BioZProgression.Snapshot>();

		private static bool _hasBotProgressionCarry;

		protected int _playerKills;

		protected int _playerDeaths;

		protected static readonly Dictionary<string, Vector2Int> _carryBotScores = new Dictionary<string, Vector2Int>();

		protected static int _carryPlayerKills;

		protected static int _carryPlayerDeaths;

		private readonly Dictionary<string, BioZProgression.Snapshot> _departedBotProgression = new Dictionary<string, BioZProgression.Snapshot>();

		protected readonly List<FeedEntry> _feed = new List<FeedEntry>(8);

		protected readonly Dictionary<ZombieEnemy, string> _zombieOriginBot = new Dictionary<ZombieEnemy, string>();

		protected readonly List<PendingZombieSpawn> _pendingZombieSpawns = new List<PendingZombieSpawn>(16);

		protected float _phaseTimer;

		protected float _crateTimer;

		protected bool _playerSideZombieAtDeath;

		protected int _pendingRespawns;

		protected const float ZombieRespawnDelay = 3f;

		protected const float ZombieRespawnInvuln = 1f;

		private int _respawnRoundVersion;

		protected bool _ghostHunterUsed;

		protected int _ghostHunterThreshold;

		private float _hunterCheckTimer;

		public const string ModeBioZ = "生化Z";

		public const string ModeTerminator = "终结者模式";

		public const string ModeCompetitive = "竞技模式";

		public int humanRoundWins { get; protected set; }

		public int zombieRoundWins { get; protected set; }

		public int totalRounds { get; protected set; } = 9;


		public int currentRound { get; protected set; } = 1;


		public int RoundsToWin => totalRounds;

		public SquadCoordinator Squad { get; protected set; }

		public IReadOnlyList<MercAIController> Mercs => _mercs;

		public IReadOnlyList<ZombieEnemy> Zombies => _zombies;

		public IReadOnlyList<FeedEntry> Feed => _feed;

		public int FeedVersion { get; private set; }

		public virtual bool SupportsSkillProgression => true;

		public virtual float HumanBaseHp => 100f;

		public virtual bool GhostHunterEnabled => false;

		public virtual BioZDDA Dda => null;

		public float MoraleBonusMul => 1f + (float)MoraleLostHumans * 0.1f;

		public int MoraleLostHumans
		{
			get
			{
				if (_roundStartHumanCount >= 0)
				{
					return Mathf.Max(0, _roundStartHumanCount - AliveHumanCount);
				}
				return 0;
			}
		}

		public virtual bool IsHeroPhase { get; protected set; }

		public Bounds MapBounds => _mapBounds;

		protected virtual int InitialInfectionCount => 2;

		public virtual int ZombieEvolveKills => 3;

		public bool PlayerIsZombieSide
		{
			get
			{
				if (_player == null)
				{
					return false;
				}
				if (!_player.IsDead || _player.IsRespawning)
				{
					return _player.IsZombieForm;
				}
				return _playerSideZombieAtDeath;
			}
		}

		protected virtual float RespawnLightDmg => -1f;

		protected virtual float RespawnHeavyDmg => -1f;

		public bool MercDamageAllowed => _phase != Phase.Warmup;

		public bool DamageAllowed => _phase != Phase.End;

		public bool IsSpectating
		{
			get
			{
				if (_player != null && _player.IsDead && !_player.IsRespawning)
				{
					return _phase != Phase.End;
				}
				return false;
			}
		}

		public Transform SpectateTarget { get; protected set; }

		public string SpectateTargetName
		{
			get
			{
				Transform spectateTarget = SpectateTarget;
				if (spectateTarget == null)
				{
					return null;
				}
				MercAIController component = spectateTarget.GetComponent<MercAIController>();
				if (component != null)
				{
					return component.BotId;
				}
				ZombieEnemy component2 = spectateTarget.GetComponent<ZombieEnemy>();
				if (component2 != null)
				{
					return component2.DisplayName;
				}
				return null;
			}
		}

		public int GhostHunterThreshold => _ghostHunterThreshold;

		public string PhaseName => _phase.ToString();

		public int AliveMercs => _aliveMercCount;

		public int ZombiesAlive => _zombies.Count;

		public float BattleTimeLeft => Mathf.Max(0f, (_phase == Phase.Battle) ? _phaseTimer : 0f);

		public float PhaseTimeRemaining
		{
			get
			{
				if (_phase != Phase.End)
				{
					return _phaseTimer;
				}
				return 0f;
			}
		}

		public bool InWarmup => _phase == Phase.Warmup;

		public bool IsEnded => _phase == Phase.End;

		public int AliveHumanCount
		{
			get
			{
				int num = ((_player != null && !_player.IsDead && !_player.IsZombieForm) ? 1 : 0);
				foreach (MercAIController merc in _mercs)
				{
					if (merc != null && !merc.IsDead)
					{
						num++;
					}
				}
				return num;
			}
		}

		public int AliveZombieCount
		{
			get
			{
				int num = _pendingRespawns;
				foreach (ZombieEnemy zombie in _zombies)
				{
					if (zombie != null && !zombie.IsDead && !zombie.IsHound && !zombie.IsPlayerProxy)
					{
						num++;
					}
				}
				if (_player != null && !_player.IsDead && _player.IsZombieForm)
				{
					num++;
				}
				return num;
			}
		}

		public int CurrentLevelCap => BioZConfig.LevelCapForRound(currentRound);

		public event Action<int, bool> OnRoundEnded;

		public void RestoreSeriesState(int humanWins, int zombieWins, int round)
		{
			humanRoundWins = humanWins;
			zombieRoundWins = zombieWins;
			currentRound = round;
		}

		private void CaptureBotProgressionCarry()
		{
			_carryBotProgression.Clear();
			foreach (KeyValuePair<string, BioZProgression.Snapshot> item in _departedBotProgression)
			{
				_carryBotProgression[item.Key] = item.Value;
			}
			foreach (PendingZombieSpawn pendingZombieSpawn in _pendingZombieSpawns)
			{
				if (!string.IsNullOrEmpty(pendingZombieSpawn.originBot) && pendingZombieSpawn.progression != null)
				{
					_carryBotProgression[pendingZombieSpawn.originBot] = pendingZombieSpawn.progression;
				}
			}
			_hasBotProgressionCarry = true;
			foreach (MercAIController merc in _mercs)
			{
				if (merc != null && merc.Progression != null)
				{
					_carryBotProgression[merc.BotId] = merc.Progression.CaptureSnapshot();
				}
			}
			foreach (ZombieEnemy zombie in _zombies)
			{
				if (zombie != null && !zombie.IsPlayerProxy && !zombie.IsHound && zombie.Progression != null && _zombieOriginBot.TryGetValue(zombie, out var value) && !string.IsNullOrEmpty(value))
				{
					_carryBotProgression[value] = zombie.Progression.CaptureSnapshot();
				}
			}
		}

		protected void CaptureScoreboardCarry()
		{
			_carryPlayerKills = _playerKills;
			_carryPlayerDeaths = _playerDeaths;
			_carryBotScores.Clear();
			for (int i = 0; i < _botScores.Count; i++)
			{
				BotScore botScore = _botScores[i];
				_carryBotScores[botScore.botId] = new Vector2Int(botScore.kills, botScore.deaths);
			}
		}

		protected static void ClearScoreboardCarry()
		{
			_hasBotProgressionCarry = false;
			_carryBotProgression.Clear();
			_carryBotScores.Clear();
			_carryPlayerKills = 0;
			_carryPlayerDeaths = 0;
			BotNamePool.Reset();
		}

		protected void PushFeed(string text, FeedKind kind, bool skull = false)
		{
			_feed.Add(new FeedEntry
			{
				text = text,
				kind = kind,
				time = Time.time,
				skull = skull
			});
			while (_feed.Count > 6)
			{
				_feed.RemoveAt(0);
			}
			FeedVersion++;
		}

		protected static void PushPlayerFeedback(string text, OnCombatFeedbackEvent.Kind kind)
		{
			if (!string.IsNullOrEmpty(text))
			{
				EventBus.Publish(new OnCombatFeedbackEvent
				{
					kind = kind,
					text = text
				});
			}
		}

		protected void EnqueueZombieSpawn(Vector3 pos, ZombieForm form, ZombieClassId classId, float lightDmg = -1f, float heavyDmg = -1f, string originBot = null, float roarRadius = 35f, float spawnInvuln = 0f, UnityEngine.Object painMemorySource = null, MutationSkillDef? painMemorySkill = null, BioZProgression.Snapshot progression = null)
		{
			if (_phase != Phase.End)
			{
				_pendingZombieSpawns.Add(new PendingZombieSpawn
				{
					pos = pos,
					form = form,
					classId = classId,
					lightDmg = lightDmg,
					heavyDmg = heavyDmg,
					originBot = originBot,
					roarRadius = roarRadius,
					spawnInvuln = spawnInvuln,
					painMemorySource = painMemorySource,
					painMemorySkill = painMemorySkill,
					progression = progression
				});
			}
		}

		private void ProcessPendingZombieSpawns()
		{
			if (_pendingZombieSpawns.Count == 0)
			{
				return;
			}
			if (_player == null)
			{
				_pendingZombieSpawns.Clear();
				return;
			}
			PendingZombieSpawn pendingZombieSpawn = _pendingZombieSpawns[0];
			_pendingZombieSpawns.RemoveAt(0);
			ZombieEnemy zombieEnemy = CreateZombie(pendingZombieSpawn.pos, pendingZombieSpawn.form, pendingZombieSpawn.classId, pendingZombieSpawn.lightDmg, pendingZombieSpawn.heavyDmg);
			if (!(zombieEnemy == null))
			{
				zombieEnemy.PainMemorySource = pendingZombieSpawn.painMemorySource;
				if (zombieEnemy.Progression != null && zombieEnemy.Progression.SkillsEnabled)
				{
					zombieEnemy.Progression.RestoreSnapshot(pendingZombieSpawn.progression);
				}
				if (pendingZombieSpawn.painMemorySkill.HasValue && zombieEnemy.Progression != null && zombieEnemy.Progression.SkillsEnabled)
				{
					zombieEnemy.Progression.GrantSkill(pendingZombieSpawn.painMemorySkill.Value);
				}
				if (pendingZombieSpawn.spawnInvuln > 0f)
				{
					zombieEnemy.BeginSpawnInvulnerability(pendingZombieSpawn.spawnInvuln);
				}
				_zombies.Add(zombieEnemy);
				if (!string.IsNullOrEmpty(pendingZombieSpawn.originBot))
				{
					_zombieOriginBot[zombieEnemy] = pendingZombieSpawn.originBot;
				}
				if (pendingZombieSpawn.roarRadius > 0f)
				{
					EventBus.Publish(new ZombieRoarEvent
					{
						position = pendingZombieSpawn.pos,
						radius = pendingZombieSpawn.roarRadius
					});
				}
				_infectionStarted = true;
				RecalcAliveMercs();
			}
		}

		public virtual void Setup(FpsPlayerController player, Vector3[] mercSpawns, Vector3[] crateSpawns, Bounds mapBounds, float groundY = float.NaN, Func<IEnumerator> sceneRebuilder = null)
		{
			_player = player;
			_playerKills = _carryPlayerKills;
			_playerDeaths = _carryPlayerDeaths;
			_mercSpawns = mercSpawns;
			_crateSpawns = crateSpawns;
			_mapBounds = mapBounds;
			_groundY = groundY;
			_sceneRebuilder = sceneRebuilder;
			_motherSpawns = mercSpawns;
			totalRounds = SettingsManager.Current.general.dawnRoundCount;
		}

		public virtual void ApplyRoomSettings(int roundsToWin, float warmup, float battle, int bots, int mothers, string profile)
		{
			if (roundsToWin > 0)
			{
				totalRounds = roundsToWin;
			}
			if (warmup > 0f)
			{
				warmupDuration = warmup;
			}
			if (battle > 0f)
			{
				battleDuration = battle;
			}
			aiCount = Mathf.Max(0, bots);
			if (!string.IsNullOrEmpty(profile))
			{
				botProfileId = profile;
			}
			_ghostHunterThreshold = Mathf.Clamp(Mathf.CeilToInt((float)(aiCount + 1) / 4f), 2, 4);
			ApplyModeRoomSettings(mothers);
			Debug.Log($"[BioMatch] 房间配置已应用: 回合{totalRounds} 热身{warmupDuration:0}s 对局{battleDuration:0}s " + $"BOT{aiCount} 难度{botProfileId}");
		}

		protected virtual void ApplyModeRoomSettings(int mothers)
		{
		}

		public virtual void StartMatch()
		{
			_phaseTimer = warmupDuration;
			_phase = Phase.Warmup;
			SafePrewarm("FpsSfx", FpsSfx.Prewarm);
			SafePrewarm("BotTracerPool", BotTracerPool.Prewarm);
			SafePrewarm("MuzzleFxPool", MuzzleFxPool.Prewarm);
			SafePrewarm("BulletHolePool", BulletHolePool.Prewarm);
			StartCoroutine(SpawnMercsRoutine());
		}

		private static void SafePrewarm(string name, Action prewarm)
		{
			try
			{
				prewarm();
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[BioMatch] " + name + " 预热失败（已忽略，不影响开局）：" + ex.Message);
			}
		}

		protected virtual void Update()
		{
			if (_phase != Phase.End && !(_player == null) && (!(GameManager.Instance != null) || GameManager.Instance.CurrentState != GameState.Paused))
			{
				ProcessPendingZombieSpawns();
				if (_phase == Phase.Warmup)
				{
					FpsSfx.UpdateCountdown(_phaseTimer, warmup: true);
				}
				switch (_phase)
				{
				case Phase.Warmup:
					HandleWarmup();
					break;
				case Phase.Battle:
					HandleBattle();
					break;
				}
			}
		}

		protected virtual void HandleWarmup()
		{
			_phaseTimer -= Time.deltaTime;
			if (_phaseTimer <= 0f)
			{
				StartBattlePhase();
				StartCoroutine(CreateInitialZombiesRoutine());
			}
		}

		protected virtual void StartBattlePhase()
		{
			_phase = Phase.Battle;
			_phaseTimer = battleDuration;
			_crateTimer = 45f;
			FpsSfx.StopCountdown();
			_roundStartHumanCount = Mathf.Max(0, AliveHumanCount - Mathf.Min(InitialInfectionCount, AliveHumanCount));
			EventBus.Publish(new OnPlayerTriggerEvent
			{
				triggerId = "fps_match_start"
			});
		}

		protected virtual void HandleBattle()
		{
			_phaseTimer -= Time.deltaTime;
			UpdateGhostHunterBots();
			HandleBattleExtras();
			CheckWinCondition();
		}

		protected virtual void HandleBattleExtras()
		{
		}

		protected virtual IEnumerator CreateInitialZombiesRoutine()
		{
			yield return RandomizeMothersDefault();
		}

		protected List<MercAIController> PickInitialInfectionVictims(int count)
		{
			List<MercAIController> list = new List<MercAIController>(_mercs.Count + 1);
			list.AddRange(_mercs);
			if (_player != null && !_player.IsDead && !_player.IsZombieForm)
			{
				list.Add(null);
			}
			int num = Mathf.Clamp(count, 0, list.Count);
			for (int i = 0; i < num; i++)
			{
				int index = UnityEngine.Random.Range(i, list.Count);
				MercAIController value = list[i];
				list[i] = list[index];
				list[index] = value;
			}
			return list.GetRange(0, num);
		}

		protected IEnumerator RandomizeMothersDefault()
		{
			List<MercAIController> victims = PickInitialInfectionVictims(InitialInfectionCount);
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
					BioZProgression.Snapshot progressionSnapshot = mercAIController.Progression?.CaptureSnapshot();
					ZombieForm initialForm = mercAIController.Progression?.ResolveInfectionForm(ZombieForm.Mother) ?? ZombieForm.Mother;
					mercAIController.OnMercKilled = null;
					if (Squad != null)
					{
						Squad.Unassign(mercAIController);
					}
					MarkInfected(victimId);
					FpsSfx.PlayInfection(pos);
					UnityEngine.Object.Destroy(mercAIController.gameObject);
					_mercs.Remove(mercAIController);
					yield return null;
					ZombieClassDef zombieClassDef2 = BioZConfig.RollZombieClass();
					ZombieEnemy zombieEnemy = CreateZombie(pos, initialForm, zombieClassDef2.id);
					zombieEnemy?.Progression?.RestoreSnapshot(progressionSnapshot);
					TrackZombieOrigin(zombieEnemy, victimId);
					PushFeed(victimId + " 变异为" + zombieClassDef2.name + "母体", FeedKind.Infect);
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

		protected virtual ZombieEnemy CreateZombie(Vector3 pos, ZombieForm form, ZombieClassId classId = ZombieClassId.Normal, float lightDmg = -1f, float heavyDmg = -1f)
		{
			return ZombieEnemy.Create(base.transform.parent, pos, form, _player, this, classId, lightDmg, heavyDmg);
		}

		protected void TrackZombieOrigin(ZombieEnemy z, string originBotId)
		{
			if (!(z == null) && !string.IsNullOrEmpty(originBotId))
			{
				_zombieOriginBot[z] = originBotId;
			}
		}

		protected virtual IEnumerator SpawnMercsRoutine()
		{
			Physics.SyncTransforms();
			BotProfile profile = BotProfile.Get(botProfileId);
			int spawned = 0;
			for (int i = 0; i < aiCount; i++)
			{
				string text = BotNamePool.GetName(i);
				try
				{
					int num = i % _mercSpawns.Length;
					int num2 = i / _mercSpawns.Length;
					float f = (float)num2 * 2.399f + (float)num * 0.7f;
					float num3 = 1.2f + (float)num2 * 0.9f;
					Vector3 vector = _mercSpawns[num] + new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f)) * num3 + new Vector3(UnityEngine.Random.Range(-0.3f, 0.3f), 0f, UnityEngine.Random.Range(-0.3f, 0.3f));
					if (Physics.Raycast(vector + Vector3.up * 3f, Vector3.down, out var hitInfo, 40f))
					{
						vector = hitInfo.point + Vector3.up * 0.1f;
					}
					vector = MapNavMeshBaker.WarpToNavMesh(vector);
					if (!MapNavMeshBaker.TryValidateSpawnPoint(vector, _groundY, out var valid))
					{
						Debug.LogWarning("[BioMatch] " + text + " 跳过生成：NavMesh 主岛未就绪或未找到合法出生点，候选坐标 " + vector.ToString("F2"));
					}
					else
					{
						GameObject obj = new GameObject("Merc_" + text);
						obj.transform.SetParent(base.transform.parent);
						obj.transform.position = valid;
						obj.tag = "Player";
						MercAIController mercAIController = obj.AddComponent<MercAIController>();
						mercAIController.Setup(this, profile);
						mercAIController.BotId = text;
						bool flag = currentRound > 1 && _hasBotProgressionCarry;
						if (flag && _carryBotProgression.TryGetValue(mercAIController.BotId, out var value))
						{
							mercAIController.Progression?.RestoreSnapshot(value);
						}
						mercAIController.Progression?.BeginRound(flag);
						mercAIController.OnMercKilled = (Action<MercAIController, ZombieEnemy>)Delegate.Combine(mercAIController.OnMercKilled, new Action<MercAIController, ZombieEnemy>(OnMercKilled));
						if (Squad != null)
						{
							Squad.AssignRole(mercAIController, i);
						}
						obj.AddComponent<FallGuard>().Init(_mapBounds, _groundY);
						_mercs.Add(mercAIController);
						RegisterBotScore(mercAIController.BotId);
						spawned++;
					}
				}
				catch (Exception ex)
				{
					Debug.LogError("[BioMatch] " + text + " 生成失败: " + ex.Message + "\n" + ex.StackTrace);
				}
				if ((i + 1) % 3 == 0)
				{
					yield return null;
				}
			}
			RecalcAliveMercs();
			Debug.Log($"[BioMatch] 人类 BOT 生成完成 {spawned}/{aiCount}（profile={profile.id}）");
			if (spawned == 0)
			{
				Debug.LogError("[BioMatch] ⚠\ufe0f 一个 BOT 都没生成成功 —— 请把上面的错误日志发出来");
			}
		}

		protected void RegisterBotScore(string botId)
		{
			BotScore botScore = null;
			for (int i = 0; i < _botScores.Count; i++)
			{
				if (_botScores[i].botId == botId)
				{
					botScore = _botScores[i];
					break;
				}
			}
			if (botScore == null)
			{
				botScore = new BotScore
				{
					botId = botId
				};
				if (_carryBotScores.TryGetValue(botId, out var value))
				{
					botScore.kills = value.x;
					botScore.deaths = value.y;
				}
				_botScores.Add(botScore);
			}
			botScore.alive = true;
			botScore.infected = false;
			botScore.dead = false;
		}

		protected virtual void OnMercKilled(MercAIController merc, ZombieEnemy killer)
		{
			if (merc == null || !_mercs.Contains(merc) || _phase == Phase.End)
			{
				return;
			}
			Vector3 position = merc.transform.position;
			string botId = merc.BotId;
			_mercs.Remove(merc);
			if (Squad != null)
			{
				Squad.Unassign(merc);
			}
			MarkInfected(botId);
			FpsSfx.PlayInfection(position);
			string text = ((killer != null) ? ZombieDisplayName(killer) : "未知");
			PushFeed(text + " 感染 " + botId, FeedKind.Infect);
			if (text == "你")
			{
				PushPlayerFeedback("你感染了 " + botId, OnCombatFeedbackEvent.Kind.Infect);
			}
			UnityEngine.Object.Destroy(merc.gameObject);
			ConvertMercToZombie(merc, botId, position, killer, text);
			RecalcAliveMercs();
			for (int i = 0; i < _botScores.Count; i++)
			{
				if (_botScores[i].botId == botId)
				{
					_botScores[i].deaths++;
					_botScores[i].alive = false;
					break;
				}
			}
			if (!(killer != null))
			{
				return;
			}
			if (killer.IsPlayerProxy)
			{
				OnPlayerKill();
			}
			else
			{
				if (!_zombieOriginBot.TryGetValue(killer, out var value) || string.IsNullOrEmpty(value))
				{
					return;
				}
				for (int j = 0; j < _botScores.Count; j++)
				{
					if (_botScores[j].botId == value)
					{
						_botScores[j].kills++;
						break;
					}
				}
			}
		}

		protected virtual void ConvertMercToZombie(MercAIController merc, string botId, Vector3 pos, ZombieEnemy killer, string killerName)
		{
		}

		protected static ZombieForm InfectionTier(ZombieEnemy killer)
		{
			if (!(killer != null) || (!killer.IsMother && killer.Form != ZombieForm.Terminator))
			{
				return ZombieForm.Normal;
			}
			return ZombieForm.Evolved;
		}

		protected void TryEvolveKiller(ZombieEnemy killer, int killsPerTier, float lightDmg = -1f, float heavyDmg = -1f)
		{
			if (killer == null || killer.IsHound || killer.Form == ZombieForm.Mother || killer.Form == ZombieForm.Terminator)
			{
				return;
			}
			if (killer.IsPlayerProxy)
			{
				if (killer.RegisterMercKill(killsPerTier) && _player != null)
				{
					ZombieForm next = ((killer.Form == ZombieForm.Normal) ? ZombieForm.Evolved : ZombieForm.Mother);
					_player.EvolveZombieProxy(next);
				}
			}
			else if (_zombies.Contains(killer) && killer.RegisterMercKill(killsPerTier))
			{
				ZombieForm zombieForm = ((killer.Form == ZombieForm.Normal) ? ZombieForm.Evolved : ZombieForm.Mother);
				Vector3 position = killer.transform.position;
				ZombieClassId classId = killer.ClassId;
				_zombies.Remove(killer);
				_zombieOriginBot.TryGetValue(killer, out var value);
				_zombieOriginBot.Remove(killer);
				UnityEngine.Object painMemorySource = killer.PainMemorySource;
				BioZProgression.Snapshot snapshot = killer.Progression?.CaptureSnapshot();
				UnityEngine.Object.Destroy(killer.gameObject);
				string originBot = value;
				float roarRadius = ((zombieForm == ZombieForm.Mother) ? 40f : 20f);
				BioZProgression.Snapshot progression = snapshot;
				EnqueueZombieSpawn(position, zombieForm, classId, lightDmg, heavyDmg, originBot, roarRadius, 0f, painMemorySource, null, progression);
			}
		}

		protected void RecalcAliveMercs()
		{
			bool flag = _player != null && !_player.IsDead && !_player.IsZombieForm;
			_aliveMercCount = _mercs.Count + (flag ? 1 : 0);
		}

		protected virtual void CheckWinCondition()
		{
			bool humanFactionWon;
			if (_aliveMercCount <= 0)
			{
				humanFactionWon = false;
			}
			else if (_infectionStarted && _zombies.Count == 0 && _pendingRespawns == 0 && _pendingZombieSpawns.Count == 0)
			{
				humanFactionWon = true;
			}
			else
			{
				if (!(_phaseTimer <= 0f))
				{
					return;
				}
				humanFactionWon = true;
			}
			FinishMatch(humanFactionWon);
		}

		public void OnZombieKilled(ZombieEnemy zombie)
		{
			OnZombieKilled(zombie, killedByMelee: false);
		}

		public string ZombieDisplayName(ZombieEnemy z)
		{
			if (z == null)
			{
				return "僵尸";
			}
			if (z.IsPlayerProxy)
			{
				return "你";
			}
			if (_zombieOriginBot.TryGetValue(z, out var value) && !string.IsNullOrEmpty(value))
			{
				return value;
			}
			return z.DisplayName;
		}

		public void OnZombieKilled(ZombieEnemy zombie, bool killedByMelee)
		{
			OnZombieKilled(zombie, killedByMelee, null);
		}

		public virtual void OnZombieKilled(ZombieEnemy zombie, bool killedByMelee, string killerName)
		{
			if (_zombies.Contains(zombie))
			{
				_zombies.Remove(zombie);
			}
			string text = ZombieDisplayName(zombie);
			string text2 = (string.IsNullOrEmpty(killerName) ? "未知" : killerName);
			if (!zombie.IsHound)
			{
				PushFeed(text2 + " 击杀 " + text, FeedKind.Kill, killedByMelee);
				if (text2 == "你")
				{
					PushPlayerFeedback("你击杀了 " + text, OnCombatFeedbackEvent.Kind.Kill);
				}
			}
			_zombieOriginBot.TryGetValue(zombie, out var value);
			_zombieOriginBot.Remove(zombie);
			if (!string.IsNullOrEmpty(value) && zombie.Progression != null)
			{
				_departedBotProgression[value] = zombie.Progression.CaptureSnapshot();
			}
			if (!string.IsNullOrEmpty(value))
			{
				for (int i = 0; i < _botScores.Count; i++)
				{
					if (!(_botScores[i].botId != value))
					{
						_botScores[i].deaths++;
						if (killedByMelee)
						{
							_botScores[i].dead = true;
						}
						break;
					}
				}
			}
			if (!killedByMelee && zombie.CanRespawn && _phase != Phase.End && _motherSpawns != null && _motherSpawns.Length != 0)
			{
				_pendingRespawns++;
				StartCoroutine(RespawnZombieAfterDelay(zombie.transform.position, zombie.Form, value, zombie.PainMemorySource, zombie.Progression?.CaptureSnapshot()));
			}
			EventBus.Publish(new OnPlayerTriggerEvent
			{
				triggerId = "zombie_killed"
			});
		}

		protected IEnumerator RespawnZombieAfterDelay(Vector3 deathPos, ZombieForm wasForm, string originBotId = null, UnityEngine.Object painMemorySource = null, BioZProgression.Snapshot progression = null)
		{
			int roundVersion = _respawnRoundVersion;
			yield return new WaitForSeconds(3f);
			if (roundVersion != _respawnRoundVersion)
			{
				yield break;
			}
			_pendingRespawns--;
			if (_phase == Phase.End)
			{
				yield break;
			}
			Vector3 pos = deathPos;
			if (_motherSpawns != null && _motherSpawns.Length != 0)
			{
				int num = UnityEngine.Random.Range(0, _motherSpawns.Length);
				float num2 = -1f;
				for (int i = 0; i < _motherSpawns.Length; i++)
				{
					float num3 = FlatDist(_motherSpawns[i], deathPos);
					if (num3 > num2)
					{
						num2 = num3;
						num = i;
					}
				}
				int num4 = ((num2 >= 10f) ? num : UnityEngine.Random.Range(0, _motherSpawns.Length));
				pos = MapNavMeshBaker.WarpToNavMesh(_motherSpawns[num4]);
			}
			EnqueueZombieSpawn(pos, wasForm, BioZConfig.RollZombieClass().id, RespawnLightDmg, RespawnHeavyDmg, originBotId, 0f, 1f, painMemorySource, null, progression);
		}

		protected static float FlatDist(Vector3 a, Vector3 b)
		{
			a.y = 0f;
			b.y = 0f;
			return Vector3.Distance(a, b);
		}

		public void OnPlayerKill()
		{
			_playerKills++;
			EventBus.Publish(new GameModeEvent
			{
				key = "fps_kill",
				value = _playerKills
			});
		}

		public void OnBotKill(MercAIController bot)
		{
			for (int i = 0; i < _botScores.Count; i++)
			{
				if (_botScores[i].botId == bot.BotId)
				{
					_botScores[i].kills++;
					break;
				}
			}
		}

		public void CollectBotNameplates(List<BotNameplate> output)
		{
			output.Clear();
			BotNameplate item;
			for (int i = 0; i < _mercs.Count; i++)
			{
				MercAIController mercAIController = _mercs[i];
				if (!(mercAIController == null) && !mercAIController.IsDead)
				{
					int num = ((!(mercAIController.Progression != null)) ? 1 : mercAIController.Progression.Level);
					Vector3 anchor = mercAIController.transform.position + Vector3.up * 2.15f;
					item = new BotNameplate
					{
						anchor = anchor,
						visibilityPoint = mercAIController.transform.position + Vector3.up * 1.6f,
						text = $"LV.{num} {mercAIController.BotId}",
						isZombie = false
					};
					output.Add(item);
				}
			}
			for (int j = 0; j < _zombies.Count; j++)
			{
				ZombieEnemy zombieEnemy = _zombies[j];
				if (!(zombieEnemy == null) && !zombieEnemy.IsDead && !zombieEnemy.IsPlayerProxy && !zombieEnemy.IsHound)
				{
					int num2 = ((!(zombieEnemy.Progression != null)) ? 1 : zombieEnemy.Progression.Level);
					Vector3 anchor2 = zombieEnemy.HpBarAnchor + Vector3.up * 0.28f;
					item = new BotNameplate
					{
						anchor = anchor2,
						visibilityPoint = zombieEnemy.HpBarAnchor - Vector3.up * 0.25f,
						text = $"LV.{num2} {ZombieDisplayName(zombieEnemy)}",
						isZombie = true
					};
					output.Add(item);
				}
			}
		}

		public IReadOnlyList<ScoreRow> GetScoreboard()
		{
			Dictionary<string, int> dictionary = new Dictionary<string, int>(_mercs.Count + _zombies.Count);
			for (int i = 0; i < _mercs.Count; i++)
			{
				MercAIController mercAIController = _mercs[i];
				if (mercAIController != null && !string.IsNullOrEmpty(mercAIController.BotId))
				{
					dictionary[mercAIController.BotId] = ((!(mercAIController.Progression != null)) ? 1 : mercAIController.Progression.Level);
				}
			}
			for (int j = 0; j < _zombies.Count; j++)
			{
				ZombieEnemy zombieEnemy = _zombies[j];
				if (!(zombieEnemy == null) && !zombieEnemy.IsPlayerProxy)
				{
					string text = ZombieDisplayName(zombieEnemy);
					if (!string.IsNullOrEmpty(text))
					{
						dictionary[text] = ((!(zombieEnemy.Progression != null)) ? 1 : zombieEnemy.Progression.Level);
					}
				}
			}
			List<ScoreRow> list = new List<ScoreRow>(_botScores.Count + 1);
			bool flag = _player != null && _player.IsDead;
			ScoreRow item = new ScoreRow
			{
				name = "玩家",
				level = ((!(_player != null) || !(_player.ActiveProgression != null)) ? 1 : _player.ActiveProgression.Level),
				kills = _playerKills,
				deaths = _playerDeaths,
				alive = (_player != null && !_player.IsDead),
				isPlayer = true,
				dead = (_player == null || flag),
				infected = (_player != null && _player.IsZombieForm && !flag)
			};
			list.Add(item);
			for (int k = 0; k < _botScores.Count; k++)
			{
				BotScore botScore = _botScores[k];
				if (dictionary.TryGetValue(botScore.botId, out var value))
				{
					botScore.level = value;
				}
				item = new ScoreRow
				{
					name = botScore.botId,
					level = botScore.level,
					kills = botScore.kills,
					deaths = botScore.deaths,
					alive = botScore.alive,
					isPlayer = false,
					dead = botScore.dead,
					infected = (botScore.infected && !botScore.dead)
				};
				list.Add(item);
			}
			list.Sort(delegate(ScoreRow a, ScoreRow b)
			{
				int num = b.kills.CompareTo(a.kills);
				if (num != 0)
				{
					return num;
				}
				int num2 = a.deaths.CompareTo(b.deaths);
				return (num2 != 0) ? num2 : string.CompareOrdinal(a.name, b.name);
			});
			return list;
		}

		protected void MarkInfected(string botId)
		{
			for (int i = 0; i < _botScores.Count; i++)
			{
				if (_botScores[i].botId == botId)
				{
					_botScores[i].infected = true;
					break;
				}
			}
		}

		public void OnPlayerDied(string killerName = null)
		{
			if (_player != null)
			{
				_playerSideZombieAtDeath = _player.IsZombieForm;
			}
			_playerDeaths++;
			string text = (string.IsNullOrEmpty(killerName) ? "未知" : killerName);
			PushFeed(text + " 击杀 玩家", FeedKind.Death, skull: true);
			PushPlayerFeedback("你被 " + text + " 击杀", OnCombatFeedbackEvent.Kind.Death);
			if (_phase != Phase.End)
			{
				PickSpectateTarget();
			}
		}

		public void OnPlayerZombieDowned()
		{
			_playerDeaths++;
		}

		public Transform PickSpectateTarget()
		{
			Transform spectateTarget = SpectateTarget;
			if (spectateTarget != null && SpectateTargetAlive(spectateTarget))
			{
				return spectateTarget;
			}
			SpectateTarget = null;
			if (_player != null && _player.IsZombieForm)
			{
				List<ZombieEnemy> list = new List<ZombieEnemy>();
				foreach (ZombieEnemy zombie in _zombies)
				{
					if (zombie != null && !zombie.IsDead && !zombie.IsPlayerProxy)
					{
						list.Add(zombie);
					}
				}
				if (list.Count > 0)
				{
					SpectateTarget = list[UnityEngine.Random.Range(0, list.Count)].transform;
				}
			}
			else
			{
				List<MercAIController> list2 = new List<MercAIController>();
				foreach (MercAIController merc in _mercs)
				{
					if (merc != null && !merc.IsDead)
					{
						list2.Add(merc);
					}
				}
				if (list2.Count > 0)
				{
					SpectateTarget = list2[UnityEngine.Random.Range(0, list2.Count)].transform;
				}
			}
			return SpectateTarget;
		}

		protected static bool SpectateTargetAlive(Transform t)
		{
			MercAIController component = t.GetComponent<MercAIController>();
			if (component != null)
			{
				return !component.IsDead;
			}
			ZombieEnemy component2 = t.GetComponent<ZombieEnemy>();
			if (component2 != null)
			{
				return !component2.IsDead;
			}
			return t.gameObject.activeInHierarchy;
		}

		public virtual void OnPlayerBecameZombie(ZombieEnemy proxy, string killerName = null, ZombieEnemy attacker = null)
		{
			if (proxy == null)
			{
				return;
			}
			if (!_zombies.Contains(proxy))
			{
				_zombies.Add(proxy);
			}
			string text = (string.IsNullOrEmpty(killerName) ? "僵尸" : killerName);
			PushFeed(text + " 感染 玩家", FeedKind.Infect);
			PushPlayerFeedback("你被 " + text + " 感染了！", OnCombatFeedbackEvent.Kind.Infected);
			_playerDeaths++;
			if (attacker != null && !attacker.IsPlayerProxy && _zombieOriginBot.TryGetValue(attacker, out var value) && !string.IsNullOrEmpty(value))
			{
				for (int i = 0; i < _botScores.Count; i++)
				{
					if (_botScores[i].botId == value)
					{
						_botScores[i].kills++;
						break;
					}
				}
			}
			RecalcAliveMercs();
		}

		public Vector3 GetZombieRespawnPos(Vector3 fallback)
		{
			if (_motherSpawns != null && _motherSpawns.Length != 0)
			{
				return MapNavMeshBaker.WarpToNavMesh(_motherSpawns[UnityEngine.Random.Range(0, _motherSpawns.Length)]);
			}
			return fallback;
		}

		public void RemovePlayerProxy(ZombieEnemy proxy)
		{
			if (!(proxy == null))
			{
				_zombies.Remove(proxy);
				UnityEngine.Object.Destroy(proxy.gameObject);
			}
		}

		internal void NotifyPlayerZombieEvolved(ZombieForm next)
		{
			ZombieEnemy zombieEnemy = ((_player != null) ? _player.ZombieProxy : null);
			if (zombieEnemy != null && !_zombies.Contains(zombieEnemy))
			{
				_zombies.Add(zombieEnemy);
			}
			string text = ((next == ZombieForm.Mother) ? "母体" : "进化体");
			PushFeed("你进化为" + text, FeedKind.Infect);
			PushPlayerFeedback("你进化为" + text + "！", OnCombatFeedbackEvent.Kind.Infect);
			if (_player != null)
			{
				EventBus.Publish(new ZombieRoarEvent
				{
					position = _player.transform.position,
					radius = 30f
				});
			}
			Debug.Log($"[BioZ] 玩家僵尸进化 → {text}（阈值 {ZombieEvolveKills}）");
		}

		public void SpawnZombieAt(Vector3 pos, ZombieForm form)
		{
			ZombieEnemy item = CreateZombie(pos, form);
			_zombies.Add(item);
		}

		public void RegisterZombie(ZombieEnemy z)
		{
			if (z != null && !_zombies.Contains(z))
			{
				_zombies.Add(z);
			}
		}

		protected virtual void FinishMatch(bool humanFactionWon)
		{
			if (_phase == Phase.End)
			{
				return;
			}
			_phase = Phase.End;
			_phaseTimer = 0f;
			FpsSfx.StopCountdown();
			bool flag = (PlayerIsZombieSide ? (!humanFactionWon) : humanFactionWon);
			_result = (flag ? MatchResult.Win : MatchResult.Lose);
			if (humanFactionWon)
			{
				humanRoundWins++;
			}
			else
			{
				zombieRoundWins++;
			}
			OnRoundSettledForMode(humanFactionWon);
			EventBus.Publish(new OnPlayerTriggerEvent
			{
				triggerId = "fps_match_end"
			});
			bool flag2 = humanRoundWins >= totalRounds || zombieRoundWins >= totalRounds;
			EventBus.Publish(new OnRoundResultEvent
			{
				playerWon = flag,
				humanWon = humanFactionWon,
				round = currentRound,
				seriesOver = flag2
			});
			if (flag2)
			{
				Time.timeScale = 0f;
				if (GameManager.Instance != null)
				{
					GameManager.Instance.ChangeState(GameState.Paused);
				}
				if (StoryFlags.Instance != null)
				{
					StoryFlags.Instance.SetFlag(flag ? "flag_dawn_win" : "flag_dawn_lose");
				}
				BioZProgression.ClearPlayerCarry();
				ClearScoreboardCarry();
				OnSeriesOver?.Invoke();
				OnSeriesOver = null;
				return;
			}
			if (_player != null)
			{
				_player.SyncZombieSkillsBack();
			}
			BioZProgression.CapturePlayerCarry((_player != null) ? _player.Progression : null);
			CaptureScoreboardCarry();
			CaptureBotProgressionCarry();
			int arg = currentRound;
			currentRound++;
			this.OnRoundEnded?.Invoke(arg, flag);
			if (_sceneRebuilder != null)
			{
				StartCoroutine(_sceneRebuilder());
			}
			else
			{
				Debug.LogWarning("[BioMatch] 回合结束但场景重建回调未注入 —— 回合流程停滞");
			}
		}

		protected virtual void OnRoundSettledForMode(bool humanWon)
		{
		}

		public virtual void RestartRound()
		{
			_respawnRoundVersion++;
			_departedBotProgression.Clear();
			if (_player != null)
			{
				_player.ClearRoundSkillState();
			}
			foreach (ZombieEnemy zombie in _zombies)
			{
				if (zombie != null)
				{
					zombie.PainMemorySource = null;
				}
			}
			_mercs.Clear();
			_zombies.Clear();
			for (int i = 0; i < _botScores.Count; i++)
			{
				_botScores[i].alive = false;
				_botScores[i].infected = false;
				_botScores[i].dead = false;
			}
			_pendingRespawns = 0;
			_pendingZombieSpawns.Clear();
			_aliveMercCount = 0;
			_infectionStarted = false;
			_roundStartHumanCount = -1;
			_ghostHunterUsed = false;
			_crateTimer = 45f;
			_result = MatchResult.None;
			_playerSideZombieAtDeath = false;
			_phase = Phase.Warmup;
			_phaseTimer = warmupDuration;
			OnRoundReset();
			BioZCardUI.ForceClose();
			BioZSkillHub.ForceClose();
			BioZLoadoutPanel.ForceClose();
			StartMatch();
		}

		protected virtual void OnRoundReset()
		{
		}

		public bool CanBecomeGhostHunter(bool isZombieForm, bool isDead)
		{
			if (!GhostHunterEnabled)
			{
				return false;
			}
			if (_ghostHunterUsed)
			{
				return false;
			}
			if (_phase != Phase.Battle)
			{
				return false;
			}
			if (isDead || isZombieForm)
			{
				return false;
			}
			return AliveHumanCount <= _ghostHunterThreshold;
		}

		public bool TryBecomeGhostHunter(FpsPlayerController player)
		{
			if (player == null)
			{
				return false;
			}
			if (!CanBecomeGhostHunter(player.IsZombieForm, player.IsDead))
			{
				return false;
			}
			_ghostHunterUsed = true;
			player.BecomeGhostHunter();
			PushFeed("玩家 变身为 幽灵猎手", FeedKind.Info);
			EventBus.Publish(new ZombieRoarEvent
			{
				position = player.transform.position,
				radius = 30f
			});
			return true;
		}

		private void UpdateGhostHunterBots()
		{
			if (!GhostHunterEnabled || _ghostHunterUsed || _phase != Phase.Battle || AliveHumanCount > _ghostHunterThreshold)
			{
				return;
			}
			_hunterCheckTimer -= Time.deltaTime;
			if (_hunterCheckTimer > 0f)
			{
				return;
			}
			_hunterCheckTimer = 2f;
			foreach (MercAIController merc in _mercs)
			{
				if (!(merc == null) && !merc.IsDead && !merc.IsGhostHunter)
				{
					_ghostHunterUsed = true;
					merc.BecomeGhostHunter();
					PushFeed(merc.BotId + " 变身为 幽灵猎手", FeedKind.Info);
					break;
				}
			}
		}

		public ZombieEnemy GetNearestAliveZombie(Vector3 from)
		{
			ZombieEnemy result = null;
			float num = float.MaxValue;
			foreach (ZombieEnemy zombie in _zombies)
			{
				if (!(zombie == null) && !zombie.IsDead)
				{
					float num2 = Vector3.Distance(from, zombie.transform.position);
					if (num2 < num)
					{
						num = num2;
						result = zombie;
					}
				}
			}
			return result;
		}

		public MercAIController GetNearestAliveMerc(Vector3 from, bool respectSmoke = true)
		{
			MercAIController result = null;
			float num = float.MaxValue;
			foreach (MercAIController merc in _mercs)
			{
				if (!(merc == null) && !merc.IsDead && (!respectSmoke || !BioZZone.IsConcealed(merc.transform.position)))
				{
					float num2 = Vector3.Distance(from, merc.transform.position);
					if (num2 < num)
					{
						num = num2;
						result = merc;
					}
				}
			}
			return result;
		}

		public virtual Vector3? FindNearestSupplyCrate(Vector3 from, float maxDist)
		{
			return null;
		}

		public virtual void GetSupplyCratePositions(List<Vector3> results)
		{
			results?.Clear();
		}

		public virtual bool CanInteractCrate(FpsPlayerController player)
		{
			return false;
		}

		public virtual bool TryInteractCrate(FpsPlayerController player)
		{
			return false;
		}

		public static BiochemicalMatchBase Create(string modeId, Transform parent)
		{
			BiochemicalMatchBase biochemicalMatchBase;
			if (modeId == "终结者模式")
			{
				GameObject obj = new GameObject("TerminatorMatchController");
				obj.transform.SetParent(parent, worldPositionStays: false);
				biochemicalMatchBase = obj.AddComponent<BiochemicalTerminatorMatch>();
			}
			else if (modeId == "竞技模式")
			{
				GameObject obj2 = new GameObject("CompetitiveMatchController");
				obj2.transform.SetParent(parent, worldPositionStays: false);
				biochemicalMatchBase = obj2.AddComponent<CompetitiveMatch>();
			}
			else
			{
				GameObject obj3 = new GameObject("BiochemicalMatchController");
				obj3.transform.SetParent(parent, worldPositionStays: false);
				biochemicalMatchBase = obj3.AddComponent<BiochemicalZMatch>();
			}
			Debug.Log("[BioMatch] 模式工厂创建: " + modeId + " → " + biochemicalMatchBase.GetType().Name);
			return biochemicalMatchBase;
		}
	}
}
