using System;
using System.Collections.Generic;
using Dawn.Core;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	[DisallowMultipleComponent]
	public class BioZProgression : MonoBehaviour
	{
		public class CarryData
		{
			public int level;

			public float xpIntoLevel;

			public int skillPoints;

			public readonly List<(string id, int stacks)> skills = new List<(string, int)>();
		}

		public sealed class Snapshot
		{
			public int level;

			public float xpIntoLevel;

			public int skillPoints;

			public readonly List<MutationSkillDef> skills = new List<MutationSkillDef>();
		}

		public Transform HostTransform;

		public Action<float> HealHook;

		public Func<float> GetMaxHpHook;

		public Action OnMaxHpGrew;

		public Func<bool> InCombatHook;

		public Func<bool> RegenAllowedHook;

		public SkillFaction Faction;

		public bool IsPlayerControlled;

		public bool AutoCastActiveSkills = true;

		public int LevelCap = 30;

		public float AiXpRateMul = 1f;

		private readonly List<MutationSkillInstance> _skills = new List<MutationSkillInstance>(8);

		private readonly Dictionary<MutationEffect, float> _passive = new Dictionary<MutationEffect, float>(8);

		private readonly Dictionary<MutationEffect, float> _active = new Dictionary<MutationEffect, float>(8);

		private float _absorbPool;

		private float _skillRestoreReadyAt;

		public bool SkillsEnabled = true;

		private static CarryData _playerCarry;

		public const int SkillMaxLevel = 20;

		private bool _dead;

		private float _botSkillTimer;

		private float _regenTimer;

		public int Level { get; private set; } = 1;


		public float XpIntoLevel { get; private set; }

		public float XpToNext => BioZConfig.XpToNext(Mathf.Min(Level, LevelCap));

		public float Energy { get; private set; }

		public int SkillPoints { get; private set; }

		public int TotalEarnedSkillPoints => SkillPoints + _skills.Count;

		public int RemainingSkillCount
		{
			get
			{
				if (_skills.Count >= 30)
				{
					return 0;
				}
				int num = 0;
				MutationSkillDef[] array = BioZConfig.PoolFor(Faction);
				foreach (MutationSkillDef def in array)
				{
					if (CanDraw(def))
					{
						num++;
					}
				}
				return num;
			}
		}

		public bool AllSkillsLearned => RemainingSkillCount == 0;

		public string LastSkillLearnFail { get; private set; } = "";


		public float TauntUntil { get; private set; }

		public IReadOnlyList<MutationSkillInstance> Skills => _skills;

		public bool EnergyFull => Energy >= 99.99f;

		public bool HasDoubleJump
		{
			get
			{
				if (SkillsEnabled && Faction == SkillFaction.Zombie)
				{
					return _passive.ContainsKey(MutationEffect.DoubleJump);
				}
				return false;
			}
		}

		public bool HasGlide
		{
			get
			{
				if (SkillsEnabled)
				{
					return _passive.ContainsKey(MutationEffect.Glide);
				}
				return false;
			}
		}

		public bool HasRegenGrenade => _passive.ContainsKey(MutationEffect.RegenGrenade);

		public bool CanExtraJump
		{
			get
			{
				if (!HasDoubleJump)
				{
					return _passive.ContainsKey(MutationEffect.TripleJump);
				}
				return true;
			}
		}

		internal bool HasBlackHole
		{
			get
			{
				if (SkillsEnabled && Faction == SkillFaction.Zombie)
				{
					return Bonus(MutationEffect.BlackHole) > 0f;
				}
				return false;
			}
		}

		internal bool HasHuntingInstinct
		{
			get
			{
				if (SkillsEnabled && Faction == SkillFaction.Human)
				{
					return Bonus(MutationEffect.HuntingInstinct) > 0f;
				}
				return false;
			}
		}

		public bool HasInstantReload => Bonus(MutationEffect.ReloadSpeedMul) >= 0.9999f;

		public bool HasInfiniteReserve => Bonus(MutationEffect.ReserveAmmoMul) >= 0.9999f;

		public bool HasGlideLanding => _passive.ContainsKey(MutationEffect.GlideLandingBlast);

		public bool HasMeleeHeavy => _passive.ContainsKey(MutationEffect.MeleeHeavy);

		public bool HasBombShield => _passive.ContainsKey(MutationEffect.BombShield);

		public bool HasPocketShop => _passive.ContainsKey(MutationEffect.PocketShop);

		public float AbsorbPool => _absorbPool * SkillLevelScale();

		public bool TauntActive => Time.time < TauntUntil;

		public event Action<MutationSkillDef> OnSkillGranted;

		public event Action<MutationSkillDef> OnActiveActivated;

		public void AddSkillPoints(int n)
		{
			if (SkillsEnabled && n > 0)
			{
				SkillPoints += n;
			}
		}

		public int TakeAllSkillPoints()
		{
			int skillPoints = SkillPoints;
			SkillPoints = 0;
			return skillPoints;
		}

		public void ImportLevelFrom(BioZProgression src)
		{
			if (!(src == null))
			{
				int num = Mathf.Clamp(src.Level, 1, LevelCap);
				if (num >= Level)
				{
					Level = num;
					XpIntoLevel = src.XpIntoLevel;
				}
			}
		}

		public void AddDamageXp(float dmg)
		{
			AddXp(dmg * 0.2f);
		}

		public void AddTakenXp(float dmg)
		{
			AddXp(dmg * 0.1f);
		}

		public void AddInfectionXp()
		{
			AddXp(150f);
		}

		public void AddXp(float raw)
		{
			if (!(raw <= 0f) && !_dead && SkillsEnabled)
			{
				float num = raw;
				num *= 1f + GetXpGainMul();
				XpIntoLevel += num;
				AddEnergy(num * 0.1f);
				int num2 = 0;
				float xpToNext = XpToNext;
				while (XpIntoLevel >= xpToNext && num2++ < 64)
				{
					XpIntoLevel -= xpToNext;
					AwardSkillPoints(1);
					xpToNext = XpToNext;
				}
			}
		}

		private void AwardSkillPoints(int n)
		{
			if (SkillsEnabled && n > 0)
			{
				SkillPoints += n;
				if (!IsPlayerControlled)
				{
					AutoBotLevelUp();
				}
			}
		}

		private void AutoBotLevelUp()
		{
			int num = 0;
			while (SkillPoints > 0 && num++ < 64 && TryLevelUp())
			{
			}
		}

		public bool TryLevelUp()
		{
			LastSkillLearnFail = "";
			if (!SkillsEnabled)
			{
				LastSkillLearnFail = "技能成长已关闭";
				return false;
			}
			if (_dead)
			{
				LastSkillLearnFail = "角色已死亡";
				return false;
			}
			if (Level >= LevelCap)
			{
				LastSkillLearnFail = "已达最高等级";
				return false;
			}
			if (_skills.Count >= 30)
			{
				LastSkillLearnFail = "技能已达上限";
				return false;
			}
			if (SkillPoints <= 0)
			{
				LastSkillLearnFail = "技能点不足";
				return false;
			}
			List<MutationSkillDef> list = BuildDrawPool();
			if (list.Count == 0)
			{
				LastSkillLearnFail = "所有技能已学会";
				return false;
			}
			MutationSkillDef? mutationSkillDef = WeightedRandomPick(list);
			if (!mutationSkillDef.HasValue)
			{
				LastSkillLearnFail = "没有可抽取的技能";
				return false;
			}
			SkillPoints--;
			Level++;
			GrantSkill(mutationSkillDef.Value);
			if (IsPlayerControlled)
			{
				FpsSfx.PlayLevelUp();
				EventBus.Publish(new OnLevelUpFeedbackEvent
				{
					level = Level,
					skillName = mutationSkillDef.Value.name
				});
			}
			return true;
		}

		internal void BeginRound(bool continuing)
		{
			if (SkillsEnabled)
			{
				AwardSkillPoints(1);
			}
		}

		public bool TryAcquireRandomNewSkill()
		{
			return TryLevelUp();
		}

		public bool IsSkillOwned(MutationSkillDef def)
		{
			if (FindInstance(def.id) != null)
			{
				return true;
			}
			foreach (MutationSkillInstance skill in _skills)
			{
				if (skill.Def.name == def.name)
				{
					return true;
				}
			}
			return false;
		}

		public bool HasSkill(MutationEffect effect)
		{
			foreach (MutationSkillInstance skill in _skills)
			{
				if (skill.Def.effect == effect)
				{
					return true;
				}
			}
			return false;
		}

		public List<MutationSkillDef> ExportSkillDefs()
		{
			List<MutationSkillDef> list = new List<MutationSkillDef>(_skills.Count);
			foreach (MutationSkillInstance skill in _skills)
			{
				list.Add(skill.Def);
			}
			return list;
		}

		public void ImportSkills(List<MutationSkillDef> defs)
		{
			if (defs == null || defs.Count == 0)
			{
				return;
			}
			int num = 0;
			foreach (MutationSkillDef def in defs)
			{
				if (_skills.Count >= 30)
				{
					break;
				}
				if (string.IsNullOrEmpty(def.id) || IsSkillOwned(def))
				{
					continue;
				}
				MutationSkillInstance item = new MutationSkillInstance(def);
				_skills.Add(item);
				if (def.kind == SkillKind.Passive)
				{
					Accumulate(_passive, def.effect, def.value);
					if (def.effect == MutationEffect.MaxHpMul)
					{
						OnMaxHpGrew?.Invoke();
					}
				}
				else if (def.kind == SkillKind.Triggered)
				{
					if (def.effect == MutationEffect.AbsorbShield)
					{
						_absorbPool += def.value;
					}
					else
					{
						Accumulate(_passive, def.effect, def.value);
					}
				}
				this.OnSkillGranted?.Invoke(def);
				num++;
			}
			if (num > 0)
			{
				Debug.Log($"[BioZ] 形态切换随迁：导入 {num} 项技能（现持有 {_skills.Count} 项）");
			}
		}

		public Snapshot CaptureSnapshot()
		{
			Snapshot snapshot = new Snapshot
			{
				level = Level,
				xpIntoLevel = XpIntoLevel,
				skillPoints = SkillPoints
			};
			foreach (MutationSkillInstance skill in _skills)
			{
				snapshot.skills.Add(skill.Def);
			}
			return snapshot;
		}

		public void RestoreSnapshot(Snapshot snapshot)
		{
			if (snapshot != null && SkillsEnabled)
			{
				Level = Mathf.Clamp(snapshot.level, 1, LevelCap);
				XpIntoLevel = Mathf.Max(0f, snapshot.xpIntoLevel);
				SkillPoints = Mathf.Max(0, snapshot.skillPoints);
				_skills.Clear();
				RebuildPassive();
				ImportSkills(snapshot.skills);
				SkillPoints = Mathf.Max(0, snapshot.skillPoints);
			}
		}

		public static void ClearPlayerCarry()
		{
			_playerCarry = null;
		}

		public static void CapturePlayerCarry(BioZProgression prog)
		{
			if (prog == null)
			{
				return;
			}
			CarryData carryData = new CarryData
			{
				level = prog.Level,
				xpIntoLevel = prog.XpIntoLevel,
				skillPoints = prog.SkillPoints
			};
			foreach (MutationSkillInstance skill in prog._skills)
			{
				carryData.skills.Add((skill.Def.id, skill.Stacks));
			}
			_playerCarry = carryData;
		}

		public void RestorePlayerCarry()
		{
			if (!SkillsEnabled)
			{
				_skills.Clear();
				RebuildPassive();
				return;
			}
			if (_playerCarry == null)
			{
				BeginRound(continuing: false);
				return;
			}
			Level = Mathf.Min(_playerCarry.level, LevelCap);
			XpIntoLevel = _playerCarry.xpIntoLevel;
			SkillPoints = _playerCarry.skillPoints;
			_skills.Clear();
			foreach (var skill in _playerCarry.skills)
			{
				string item = skill.id;
				if (_skills.Count >= 30)
				{
					break;
				}
				MutationSkillDef def = BioZConfig.FindDef(item);
				if (!string.IsNullOrEmpty(def.id))
				{
					_skills.Add(new MutationSkillInstance(def));
				}
			}
			RebuildPassive();
			BeginRound(continuing: true);
			Debug.Log($"[BioZ] ⟳ 跨回合成长继承：Lv{Level} 技能点×{SkillPoints} 技能{_skills.Count}项");
		}

		public void AddEnergyDealt(float dmg)
		{
			AddEnergy(dmg * 0.05f);
		}

		public void AddEnergyTaken(float dmg)
		{
			AddEnergy(dmg * 0.08f);
		}

		public void AddEnergy(float v)
		{
			if (!(v <= 0f))
			{
				Energy = Mathf.Min(100f, Energy + v);
			}
		}

		public bool ConsumeEnergy()
		{
			if (!EnergyFull)
			{
				return false;
			}
			Energy = 0f;
			return true;
		}

		private bool CanDraw(MutationSkillDef def)
		{
			return !IsSkillOwned(def);
		}

		public bool IsSkillEffectiveForHost(MutationSkillDef def)
		{
			if (!def.AppliesTo(Faction))
			{
				return false;
			}
			switch (def.effect)
			{
			case MutationEffect.MeleeKnockback:
			case MutationEffect.JumpHeight:
			case MutationEffect.PistolDamageMul:
			case MutationEffect.MeleeDamageMul:
			case MutationEffect.RecoilReduce:
			case MutationEffect.ShotgunMasterMul:
			case MutationEffect.SmgMasterMul:
			case MutationEffect.SniperMasterMul:
			case MutationEffect.PocketShop:
			case MutationEffect.VaccineBomb:
				return Faction == SkillFaction.Human;
			case MutationEffect.FireRateMul:
				return Faction == SkillFaction.Human;
			default:
				return true;
			}
		}

		private List<MutationSkillDef> BuildDrawPool()
		{
			List<MutationSkillDef> list = new List<MutationSkillDef>();
			MutationSkillDef[] array = BioZConfig.PoolFor(Faction);
			foreach (MutationSkillDef mutationSkillDef in array)
			{
				if (CanDraw(mutationSkillDef))
				{
					list.Add(mutationSkillDef);
				}
			}
			return list;
		}

		public MutationSkillDef?[] DrawThree()
		{
			List<MutationSkillDef> list = BuildDrawPool();
			MutationSkillDef?[] array = new MutationSkillDef?[Mathf.Min(3, list.Count)];
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = WeightedRandomPick(list);
				if (!array[i].HasValue)
				{
					break;
				}
				list.Remove(array[i].Value);
			}
			return array;
		}

		private int DrawTickets(MutationSkillDef def)
		{
			if (!IsSkillEffectiveForHost(def))
			{
				return 3;
			}
			return 4;
		}

		private MutationSkillDef? WeightedRandomPick(List<MutationSkillDef> pool)
		{
			if (pool.Count == 0)
			{
				return null;
			}
			int num = 0;
			foreach (MutationSkillDef item in pool)
			{
				num += DrawTickets(item);
			}
			int num2 = UnityEngine.Random.Range(0, num);
			foreach (MutationSkillDef item2 in pool)
			{
				num2 -= DrawTickets(item2);
				if (num2 < 0)
				{
					return item2;
				}
			}
			return pool[pool.Count - 1];
		}

		public void GrantSkill(MutationSkillDef def)
		{
			MutationSkillInstance mutationSkillInstance = FindInstance(def.id);
			if (mutationSkillInstance == null && IsSkillOwned(def))
			{
				return;
			}
			if (mutationSkillInstance != null)
			{
				if (def.kind == SkillKind.Active)
				{
					mutationSkillInstance.CooldownRemaining = 0f;
				}
			}
			else
			{
				if (_skills.Count >= 30)
				{
					return;
				}
				mutationSkillInstance = new MutationSkillInstance(def);
				_skills.Add(mutationSkillInstance);
				if (def.kind == SkillKind.Passive)
				{
					Accumulate(_passive, def.effect, def.value);
					if (def.effect == MutationEffect.MaxHpMul)
					{
						OnMaxHpGrew?.Invoke();
					}
				}
				else if (def.kind == SkillKind.Triggered)
				{
					if (def.effect == MutationEffect.AbsorbShield)
					{
						_absorbPool += def.value;
					}
					else
					{
						Accumulate(_passive, def.effect, def.value);
					}
				}
				Debug.Log("[BioZ] " + (IsPlayerControlled ? "玩家" : base.name) + " 学会变异技能：" + def.name);
				this.OnSkillGranted?.Invoke(def);
			}
		}

		private void RebuildPassive()
		{
			_passive.Clear();
			_absorbPool = 0f;
			foreach (MutationSkillInstance skill in _skills)
			{
				if (skill.Def.effect == MutationEffect.AbsorbShield)
				{
					_absorbPool += skill.Def.value * (float)skill.Stacks;
				}
				else if (skill.Def.kind == SkillKind.Passive || skill.Def.kind == SkillKind.Triggered)
				{
					Accumulate(_passive, skill.Def.effect, skill.Def.value * (float)skill.Stacks);
				}
			}
		}

		private static void Accumulate(Dictionary<MutationEffect, float> dict, MutationEffect key, float v)
		{
			dict.TryGetValue(key, out var value);
			dict[key] = value + v;
		}

		private MutationSkillInstance FindInstance(string id)
		{
			foreach (MutationSkillInstance skill in _skills)
			{
				if (skill.Def.id == id)
				{
					return skill;
				}
			}
			return null;
		}

		internal bool IsActiveReady(MutationEffect effect)
		{
			if (!SkillsEnabled)
			{
				return false;
			}
			foreach (MutationSkillInstance skill in _skills)
			{
				if (skill.Def.effect == effect && skill.Def.kind == SkillKind.Active && skill.IsReady)
				{
					return true;
				}
			}
			return false;
		}

		public bool ActivateByEffect(MutationEffect effect)
		{
			foreach (MutationSkillInstance skill in _skills)
			{
				if (skill.Def.effect == effect && DoActivate(skill))
				{
					return true;
				}
			}
			return false;
		}

		private bool DoActivate(MutationSkillInstance s)
		{
			if (!s.TryActivate())
			{
				return false;
			}
			if (s.Def.effect == MutationEffect.Taunt)
			{
				TauntUntil = Time.time + s.Def.duration;
			}
			float num = Bonus(MutationEffect.SkillUseRestore);
			if (num > 0f)
			{
				AddEnergy(20f);
				if (Time.time >= _skillRestoreReadyAt)
				{
					_skillRestoreReadyAt = Time.time + 6f;
					if (Faction == SkillFaction.Zombie)
					{
						HealHook?.Invoke(((GetMaxHpHook != null) ? GetMaxHpHook() : 0f) * num);
					}
					else
					{
						HealHook?.Invoke(num);
					}
				}
			}
			this.OnActiveActivated?.Invoke(s.Def);
			return true;
		}

		public MutationSkillDef?[] Reroll()
		{
			if (!ConsumeEnergy())
			{
				return null;
			}
			return DrawThree();
		}

		public static bool EffectScalesWithLevel(MutationEffect e)
		{
			switch (e)
			{
			case MutationEffect.MaxHpMul:
			case MutationEffect.ReloadSpeedMul:
			case MutationEffect.SpeedMul:
			case MutationEffect.MeleeKnockback:
			case MutationEffect.RegenPerSec:
			case MutationEffect.AttackSpeedMul:
			case MutationEffect.AbsorbShield:
			case MutationEffect.JumpBoost:
			case MutationEffect.Stealth:
			case MutationEffect.JumpHeight:
			case MutationEffect.ReserveAmmoMul:
			case MutationEffect.GunDamageMul:
			case MutationEffect.FireRateMul:
			case MutationEffect.ShareDamage:
			case MutationEffect.ContactInfect:
			case MutationEffect.KnockbackResist:
			case MutationEffect.DamageTakenReduce:
			case MutationEffect.CooldownReduce:
			case MutationEffect.XpGainMul:
			case MutationEffect.SkillUseRestore:
			case MutationEffect.PistolDamageMul:
			case MutationEffect.MeleeDamageMul:
			case MutationEffect.ArmorPierce:
			case MutationEffect.RecoilReduce:
			case MutationEffect.FrontDamageBonus:
			case MutationEffect.CrisisDash:
			case MutationEffect.AuraDamage:
			case MutationEffect.BombShield:
			case MutationEffect.HeadshotResist:
			case MutationEffect.ShotgunMasterMul:
			case MutationEffect.SmgMasterMul:
			case MutationEffect.SniperMasterMul:
			case MutationEffect.GlassCannon:
			case MutationEffect.InfectionRally:
			case MutationEffect.WeaponSwitchReward:
			case MutationEffect.PainMemory:
			case MutationEffect.AlloyClaws:
				return true;
			default:
				return false;
			}
		}

		private static float SkillLevelScale(int level)
		{
			return 1f + Mathf.Clamp01(((float)level - 1f) / 19f);
		}

		public float SkillLevelScale()
		{
			return SkillLevelScale(Level);
		}

		public static bool IsPercentEffect(MutationEffect e)
		{
			switch (e)
			{
			case MutationEffect.AbsorbShield:
			case MutationEffect.HealPulse:
			case MutationEffect.FoulAura:
			case MutationEffect.AuraDamage:
			case MutationEffect.BombShield:
				return false;
			default:
				return true;
			}
		}

		public static string SkillValueText(MutationSkillDef def, int level)
		{
			float num = SkillLevelScale(level);
			switch (def.effect)
			{
			case MutationEffect.GlassCannon:
			{
				float num4 = def.value * (5f / 6f);
				return $"枪伤 +{def.value * num:0.#%} / +{def.value * 2f:0.#%}；承伤 +{num4 * num:0.#%} / +{num4 * 2f:0.#%}";
			}
			case MutationEffect.WeaponSwitchReward:
				return $"首发枪伤 +{def.value * num:0.#%} / +{def.value * 2f:0.#%}";
			case MutationEffect.PainMemory:
				return $"记忆来源枪伤减免 {def.value * num:0.#%} / {def.value * 2f:0.#%}";
			case MutationEffect.InfectionRally:
				return $"回复最大生命 {def.value * num:0.##%} / {def.value * 2f:0.##%}";
			case MutationEffect.RegenPerSec:
				return $"每秒回复最大生命 {def.value * num:0.##%} / {def.value * 2f:0.##%}";
			case MutationEffect.RegenGrenade:
				return $"每 {30f:0} 秒补 1 枚，最多 {3} 枚";
			case MutationEffect.DoubleJump:
				return $"额外跳起跳速度 ×{1f + 0.25f * (num - 1f):0.00} / ×1.25";
			case MutationEffect.Glide:
				return $"滑翔下降 {Mathf.Lerp(1.6f, 0.8f, num - 1f):0.00}m/s / 0.80m/s";
			case MutationEffect.PocketShop:
				return $"战斗换装冷却 {12f * (2f - num):0.0}s / 0s";
			case MutationEffect.VaccineBomb:
				return $"疫苗雾时长 ×{num:0.00} / ×2.00";
			case MutationEffect.SlimeZone:
				return $"击飞力度 ×{num:0.00} / ×2.00";
			case MutationEffect.HoundCall:
				return "1 只 / 死亡后 30 秒再生成";
			case MutationEffect.GhostHandPull:
				return "能力已解锁";
			default:
			{
				if (!EffectScalesWithLevel(def.effect))
				{
					return "能力已解锁";
				}
				float num2 = def.value * num;
				float num3 = def.value * 2f;
				if (def.effect == MutationEffect.ReloadSpeedMul || def.effect == MutationEffect.ReserveAmmoMul)
				{
					num2 = Mathf.Min(num2, 1f);
					num3 = Mathf.Min(num3, 1f);
				}
				string text = (IsPercentEffect(def.effect) ? $"+{Mathf.RoundToInt(num2 * 100f)}%" : Mathf.RoundToInt(num2).ToString());
				string text2 = (IsPercentEffect(def.effect) ? $"+{Mathf.RoundToInt(num3 * 100f)}%" : Mathf.RoundToInt(num3).ToString());
				return "当前 " + text + " / 最大 " + text2;
			}
			}
		}

		public string SkillValueText(MutationSkillDef def)
		{
			return SkillValueText(def, Level);
		}

		private float Bonus(MutationEffect e)
		{
			float num = 0f;
			if (_passive.TryGetValue(e, out var value))
			{
				num += value;
			}
			if (_active.TryGetValue(e, out var value2))
			{
				num += value2;
			}
			if (!EffectScalesWithLevel(e))
			{
				return num;
			}
			return num * SkillLevelScale();
		}

		public float GetSpeedMul()
		{
			return 1f + Bonus(MutationEffect.SpeedMul);
		}

		public float GetReloadSpeedMul()
		{
			return 1f + Mathf.Min(Bonus(MutationEffect.ReloadSpeedMul), 1f);
		}

		public float GetMaxHpMul()
		{
			return 1f + Bonus(MutationEffect.MaxHpMul);
		}

		public float GetRegenPerSec()
		{
			if (!SkillsEnabled || Faction != SkillFaction.Zombie)
			{
				return 0f;
			}
			return Bonus(MutationEffect.RegenPerSec);
		}

		public float GetMeleeKnockback()
		{
			return Bonus(MutationEffect.MeleeKnockback);
		}

		public float GetGlideFallSpeed(float baseSpeed)
		{
			if (!HasGlide)
			{
				return baseSpeed;
			}
			return Mathf.Lerp(baseSpeed, 0.8f, SkillLevelScale() - 1f);
		}

		public float GetGlideHorizontalMul()
		{
			if (!HasGlide)
			{
				return 1f;
			}
			return 1.45f;
		}

		public float GetRegenGrenadeInterval()
		{
			if (!SkillsEnabled || Faction != 0 || !HasRegenGrenade)
			{
				return 0f;
			}
			return 30f;
		}

		public float GetJumpBoost()
		{
			return 1f + Bonus(MutationEffect.JumpBoost);
		}

		public float GetJumpHeightMul()
		{
			if (Faction != 0)
			{
				return 1f;
			}
			return 1f + Bonus(MutationEffect.JumpHeight);
		}

		public float GetGunDamageMul(WeaponKind kind)
		{
			if (kind != 0)
			{
				return 0f;
			}
			return Bonus(MutationEffect.GunDamageMul);
		}

		internal ZombieForm ResolveInfectionForm(ZombieForm fallback)
		{
			if (!SkillsEnabled || !HasPassive(MutationEffect.PureBloodline))
			{
				return fallback;
			}
			return ZombieForm.Mother;
		}

		public float GetFireRateMul()
		{
			if (!SkillsEnabled || Faction != 0)
			{
				return 1f;
			}
			return Mathf.Max(1f, 1f + Bonus(MutationEffect.FireRateMul));
		}

		public float GetGlassCannonGunMultiplier()
		{
			if (!SkillsEnabled || Faction != 0)
			{
				return 1f;
			}
			return 1f + Bonus(MutationEffect.GlassCannon);
		}

		internal float GetWeaponSwitchReward()
		{
			if (!SkillsEnabled || Faction != 0)
			{
				return 0f;
			}
			return Bonus(MutationEffect.WeaponSwitchReward);
		}

		public float GetArmorPierce()
		{
			return GetCriticalDamageMultiplier() - 1f;
		}

		internal float ScratchReach(float baseReach)
		{
			return baseReach * (1f + ((SkillsEnabled && Faction == SkillFaction.Zombie) ? Bonus(MutationEffect.AlloyClaws) : 0f));
		}

		internal float GetPainMemoryMultiplier()
		{
			if (!SkillsEnabled || Faction != SkillFaction.Zombie)
			{
				return 1f;
			}
			return 1f - Bonus(MutationEffect.PainMemory);
		}

		internal MutationSkillDef? ExportPainMemorySkill()
		{
			if (!SkillsEnabled)
			{
				return null;
			}
			foreach (MutationSkillInstance skill in _skills)
			{
				if (skill.Def.effect == MutationEffect.PainMemory)
				{
					return skill.Def;
				}
			}
			return null;
		}

		public float GetGlassCannonTakenMultiplier()
		{
			return 1f + (GetGlassCannonGunMultiplier() - 1f) * (5f / 6f);
		}

		public float GetInfectionRallyHealRatio()
		{
			if (!SkillsEnabled || Faction != SkillFaction.Zombie)
			{
				return 0f;
			}
			return Bonus(MutationEffect.InfectionRally);
		}

		public float GetReserveAmmoMul()
		{
			return Mathf.Min(Bonus(MutationEffect.ReserveAmmoMul), 1f);
		}

		public float GetMeleeComboEvery()
		{
			return Bonus(MutationEffect.MeleeCombo);
		}

		public bool HasPassive(MutationEffect e)
		{
			return _passive.ContainsKey(e);
		}

		public float GetShareDamageRatio()
		{
			return Mathf.Min(Bonus(MutationEffect.ShareDamage), 0.2f);
		}

		public bool HasActive(MutationEffect e)
		{
			for (int i = 0; i < _skills.Count; i++)
			{
				MutationSkillInstance mutationSkillInstance = _skills[i];
				if (mutationSkillInstance.Def.effect == e && mutationSkillInstance.IsActiveNow)
				{
					return true;
				}
			}
			return false;
		}

		public bool TryConsumeActive(MutationEffect e)
		{
			for (int i = 0; i < _skills.Count; i++)
			{
				MutationSkillInstance mutationSkillInstance = _skills[i];
				if (mutationSkillInstance.Def.effect == e && mutationSkillInstance.IsActiveNow)
				{
					mutationSkillInstance.ActiveUntil = 0f;
					return true;
				}
			}
			return false;
		}

		public float GetKnockbackResist()
		{
			if (!SkillsEnabled || Faction != SkillFaction.Zombie)
			{
				return 0f;
			}
			return Mathf.Clamp01(Bonus(MutationEffect.KnockbackResist));
		}

		public float GetDamageTakenReduce()
		{
			if (!SkillsEnabled || Faction != SkillFaction.Zombie)
			{
				return 0f;
			}
			return Mathf.Clamp01(Bonus(MutationEffect.DamageTakenReduce));
		}

		public float GetFrontAssaultMultiplier(Transform target, Vector3 attackerPosition)
		{
			float num = Bonus(MutationEffect.FrontDamageBonus);
			if (num <= 0f || Faction != 0)
			{
				return 1f;
			}
			Vector3 vector = attackerPosition - target.position;
			vector.y = 0f;
			Vector3 forward = target.forward;
			forward.y = 0f;
			if (!(Vector3.Dot(forward.normalized, vector.normalized) >= 0.5f))
			{
				return 1f;
			}
			return 1f + num;
		}

		public float GetCooldownReduce()
		{
			return Mathf.Clamp01(Bonus(MutationEffect.CooldownReduce));
		}

		public float GetXpGainMul()
		{
			return Bonus(MutationEffect.XpGainMul);
		}

		public float GetPistolDamageMul()
		{
			return Bonus(MutationEffect.PistolDamageMul);
		}

		public float GetMeleeDamageMul()
		{
			return Bonus(MutationEffect.MeleeDamageMul);
		}

		public float GetCriticalDamageMultiplier()
		{
			if (!SkillsEnabled || Faction != 0)
			{
				return 1f;
			}
			return 1f + Bonus(MutationEffect.ArmorPierce);
		}

		public float GetRecoilReduce()
		{
			return Mathf.Clamp01(Bonus(MutationEffect.RecoilReduce));
		}

		public float GetCrisisDashPerMissingPercent()
		{
			return Bonus(MutationEffect.CrisisDash);
		}

		public float GetAuraDamage()
		{
			return Bonus(MutationEffect.AuraDamage);
		}

		public float GetMeleeHeavyMul()
		{
			float num = Bonus(MutationEffect.MeleeHeavy);
			if (!(num > 0f))
			{
				return 1f;
			}
			return num;
		}

		public int GetMaxAirJumps()
		{
			for (int i = 0; i < _skills.Count; i++)
			{
				if (_skills[i].Def.effect == MutationEffect.TripleJump)
				{
					return Mathf.Clamp(_skills[i].Stacks, 1, 2);
				}
			}
			return 1;
		}

		public float GetHeadshotResist()
		{
			return Mathf.Clamp01(Bonus(MutationEffect.HeadshotResist));
		}

		public float GetShotgunMasterMul()
		{
			return Bonus(MutationEffect.ShotgunMasterMul);
		}

		public float GetSmgMasterMul()
		{
			return Bonus(MutationEffect.SmgMasterMul);
		}

		public float GetSniperMasterMul()
		{
			return Bonus(MutationEffect.SniperMasterMul);
		}

		public void GrantAbsorb(float v)
		{
			_absorbPool += v / SkillLevelScale();
		}

		public float GetAttackIntervalMul()
		{
			float num = Bonus(MutationEffect.AttackSpeedMul);
			if (!(num > 0f))
			{
				return 1f;
			}
			return 1f / (1f + num);
		}

		public float GetStealthFactor()
		{
			return Bonus(MutationEffect.Stealth);
		}

		public float ConsumeAbsorb(float dmg, float pierce01 = 0f)
		{
			if (_absorbPool <= 0f)
			{
				return dmg;
			}
			float b = dmg * (1f - Mathf.Clamp01(pierce01));
			float num = SkillLevelScale();
			float num2 = Mathf.Min(_absorbPool * num, b);
			_absorbPool -= num2 / num;
			return dmg - num2;
		}

		private void OnEnable()
		{
			_dead = false;
		}

		public void MarkDead()
		{
			_dead = true;
		}

		private void Update()
		{
			if (_dead)
			{
				return;
			}
			float deltaTime = Time.deltaTime;
			if (deltaTime <= 0f)
			{
				return;
			}
			_active.Clear();
			float num = 1f + GetCooldownReduce();
			for (int i = 0; i < _skills.Count; i++)
			{
				MutationSkillInstance mutationSkillInstance = _skills[i];
				mutationSkillInstance.Tick(deltaTime * num);
				if (mutationSkillInstance.IsActiveNow)
				{
					Accumulate(_active, mutationSkillInstance.Def.effect, mutationSkillInstance.BonusValue);
				}
			}
			float regenPerSec = GetRegenPerSec();
			bool flag = ((RegenAllowedHook != null) ? RegenAllowedHook() : (InCombatHook == null || !InCombatHook()));
			if (regenPerSec > 0f && flag)
			{
				_regenTimer += deltaTime;
				if (_regenTimer >= 1f)
				{
					_regenTimer = 0f;
					float num2 = ((GetMaxHpHook != null) ? GetMaxHpHook() : 0f);
					if (num2 > 0f)
					{
						HealHook?.Invoke(num2 * regenPerSec);
					}
				}
			}
			else
			{
				_regenTimer = 0f;
			}
			if (!IsPlayerControlled && AutoCastActiveSkills)
			{
				_botSkillTimer -= deltaTime;
				if (_botSkillTimer <= 0f)
				{
					_botSkillTimer = 0.5f;
					BotSkillRoll();
				}
			}
		}

		private void BotSkillRoll()
		{
			if (Faction == SkillFaction.Zombie)
			{
				return;
			}
			bool flag = InCombatHook == null || InCombatHook();
			float num = ((Faction == SkillFaction.Zombie) ? 0.4f : 0.2f);
			if (EnergyFull && AutoCastActiveSkills)
			{
				bool flag2 = false;
				foreach (MutationSkillInstance skill in _skills)
				{
					if (skill.Def.kind == SkillKind.Active && skill.IsReady && DoActivate(skill))
					{
						flag2 = true;
						break;
					}
				}
				if (flag2 && Faction == SkillFaction.Zombie)
				{
					ConsumeEnergy();
				}
			}
			if ((!flag && Faction == SkillFaction.Human && UnityEngine.Random.value > 0.35f) || UnityEngine.Random.value > num)
			{
				return;
			}
			foreach (MutationSkillInstance skill2 in _skills)
			{
				if (skill2.IsReady && DoActivate(skill2))
				{
					break;
				}
			}
			if (!(Faction == SkillFaction.Zombie && EnergyFull && AutoCastActiveSkills && flag))
			{
				return;
			}
			ConsumeEnergy();
			foreach (MutationSkillInstance skill3 in _skills)
			{
				if (skill3.Def.kind == SkillKind.Active)
				{
					skill3.ActiveUntil = Time.time + 3f;
					skill3.CooldownRemaining = 6f;
				}
			}
		}
	}
}
