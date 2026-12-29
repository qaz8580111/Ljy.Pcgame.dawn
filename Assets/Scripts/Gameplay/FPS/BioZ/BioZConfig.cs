using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public static class BioZConfig
	{
		public const float XpHumanDamageRate = 0.2f;

		public const float XpZombieTakenRate = 0.1f;

		public const float XpInfectionBonus = 150f;

		public const int LevelCapBase = 30;

		public const int LevelCapMax = 30;

		public const int MaxSkills = 30;

		public const float EnergyMax = 100f;

		public const float EnergyDealtRate = 0.05f;

		public const float EnergyTakenRate = 0.08f;

		public const float EnergyRerollCost = 100f;

		public const float MoralePerDeathBonus = 0.1f;

		public const float HeroTriggerTimeLeft = 30f;

		public const float HeroPlayerHp = 5000f;

		public const float HeroDamageMul = 3f;

		public const float HeroMeleeDamage = 1500f;

		public const float HeroMercHp = 2000f;

		public const float HeroMercDamageMul = 2.5f;

		public const float HeroZombieBerserkSpeed = 1.25f;

		public const float HeroZombieBerserkAttack = 1.3f;

		public const float AiHumanSkillChance = 0.2f;

		public const float AiZombieSkillChance = 0.4f;

		public const float AiFleeHpRatio = 0.3f;

		public const float DdaStepPerSignal = 0.08f;

		public const float DdaMin = 0.8f;

		public const float DdaMax = 1.3f;

		public const float DdaLowHpThreshold = 0.3f;

		public const float CrateZombieConvertSeconds = 15f;

		public const float CrateAmmoRefillRatio = 0.5f;

		public const float NormalZombieHp = 2400f;

		public const float EvolvedZombieHp = 4000f;

		public const float MotherZombieHp = 6000f;

		public const float HumanWalkSpeed = 4.5f;

		public const float HumanSprintSpeed = 7f;

		public const float HumanJumpForce = 5f;

		public const float HumanGravity = -15f;

		public const float HumanJumpHeight = 5f / 6f;

		public const float ZombieMobilityMultiplier = 1.1f;

		public const float HumanLadderClimbSpeed = 2.8f;

		public const float ZombieBaseSpeed = 4.9500003f;

		public const float ZombieSpeedNormal = 3f;

		public const float ZombieSpeedEvolved = 3.5f;

		public const float ZombieSpeedMother = 4f;

		public const float ZombieJumpHeight = 11f / 12f;

		public const float HumanHpTerminator = 1000f;

		public const float TerminatorHp = 20000f;

		public const float TerminatorSpeed = 4.9500003f;

		public const float TerminatorLight = 1000f;

		public const float TerminatorHeavy = 4000f;

		public const float TermZombieLight = 1000f;

		public const float TermZombieHeavy = 2000f;

		public const int TermZombieHeavyEveryN = 3;

		public const int TermEvolveKills = 3;

		public const float GhostHunterHp = 8000f;

		public const float HunterMeleeLight = 1000f;

		public const float HunterMeleeHeavy = 4000f;

		public const float SkillGDuration = 5f;

		public const float SkillGCooldown = 15f;

		public const float SkillGShieldReduce = 0.5f;

		public const float SkillGSpeedMul = 1.5f;

		public const float SkillGStealthDuration = 5f;

		public const float SkillGStealthCooldown = 15f;

		public const float SkillGCurseHealRadius = 6f;

		public const float SkillGCurseHealRatio = 0.03f;

		public const float SkillGCurseHealCooldown = 8f;

		public const float AiZombieGSkillChance = 0.4f;

		public const float FleshShieldAbsorb = 2000f;

		public const float FleshShieldDuration = 5f;

		public const float FleshShieldCooldown = 20f;

		public const float GhostHandRange = 9f;

		public const float GhostHandPullSpeed = 2.2f;

		public const float GhostHandMaxDuration = 5f;

		public const float GhostHandStopDistance = 1.8f;

		public const float GhostHandCooldown = 14f;

		public const float GhostHandEscapeChance = 0.25f;

		public const float GhostHandEscapeInterval = 0.15f;

		public const float HoundRespawnInterval = 30f;

		public const int HoundMaxCount = 1;

		public const float ZombieRegenDelay = 5f;

		public const float ZombieRegenRate = 0.1f;

		public const float ZombieRegenMoveThreshold = 0.1f;

		public const float ClimbPointRadius = 6f;

		public const float StackAllyRadius = 1.2f;

		public const float StackExemptSeconds = 2f;

		public const float RoofChaseProbeInterval = 0.5f;

		public const float RoofApproachRadius = 30f;

		public const float MaxVerticalHopRise = 3.5f;

		public const float SkillLeapRise = 7f;

		public const float VerticalHopCooldown = 1.2f;

		public static readonly float[] RoofSiegeRingRadii = new float[5] { 5f, 8f, 11f, 15f, 20f };

		public const float VerticalClimbArriveDist = 1.6f;

		public const float PartialPathJumpMaxHorizontal = 6.5f;

		public const float PartialPathJumpLandingRadius = 3.5f;

		public const float StackBoostPerZombie = 1.8f;

		public const int StackMaxBases = 2;

		public const float StackAllySearchRadius = 2.4f;

		public const float StackBraceSeconds = 2.2f;

		public const float StackTryCooldown = 3f;

		public const float StackWaitSeconds = 1.2f;

		public const float HeadshotDamageMul = 2f;

		public const float LimbDamageMul = 0.6f;

		public const float HeadZoneRatio = 0.1f;

		public const float HeadHitRadius = 0.28f;

		public const float HeadVerticalBand = 0.14f;

		public const float HeadFallbackTopRatio = 0.08f;

		public const float RageBombRadius = 4f;

		public const float RageBombBaseDamage = 150f;

		public const float RageBombLowHpExtraMul = 2f;

		public const float MeleeHeavyDamageMul = 2f;

		public const float MeleeHeavyInterval = 1.4f;

		public const float ThrowMaxDist = 22f;

		public const float FragRadius = 4.5f;

		public const float FragDamage = 800f;

		public const float FragEdgeDamageMul = 0.6f;

		public const float FlashRadius = 6f;

		public const float FlashStunSeconds = 3f;

		public const float SmokeRadius = 6f;

		public const float SmokeSeconds = 8f;

		public const float VaccineDamagePerReserveBullet = 20f;

		public const float MolotovRadius = 5f;

		public const float SporeStageSeconds = 10f;

		public const float SporeDotStage1 = 4f;

		public const float SporeDotStage2 = 8f;

		public const float SporeBurstDamage = 80f;

		public const float SporeInvertSeconds = 4f;

		public const float GlassCannonTakenRatio = 5f / 6f;

		public const float InfectionRallyRadius = 6f;

		public static readonly MutationSkillDef[] SharedSkills = new MutationSkillDef[3]
		{
			new MutationSkillDef("glide", "滑翔", "下落时按住跳跃键滑翔：垂直缓慢下落，水平移动速度加快", SkillFaction.Shared, SkillKind.Passive, MutationEffect.Glide, 1f),
			new MutationSkillDef("life_fluid", "生命补液", "生命上限 +20%（随等级成长）", SkillFaction.Shared, SkillKind.Passive, MutationEffect.MaxHpMul, 0.2f, 0f, 0f, 3),
			new MutationSkillDef("special_bonus", "特别奖励", "经验获取 +15%（随等级成长）", SkillFaction.Shared, SkillKind.Passive, MutationEffect.XpGainMul, 0.15f, 0f, 0f, 2)
		};

		public static readonly MutationSkillDef[] HumanSkills = new MutationSkillDef[21]
		{
			new MutationSkillDef("hunting_instinct", "狩猎本能", "直接命中并扣血后标记僵尸 15 秒，可隔墙看到标记；再次命中刷新。", SkillFaction.Human, SkillKind.Triggered, MutationEffect.HuntingInstinct, 1f),
			new MutationSkillDef("weapon_switch_reward", "切枪奖励", $"主副枪互切后 {3f:0} 秒内的下一发枪伤提升（打空也消耗）；触发冷却 {5f:0} 秒。", SkillFaction.Human, SkillKind.Triggered, MutationEffect.WeaponSwitchReward, 0.15f),
			new MutationSkillDef("glass_cannon", "玻璃大炮", "提高直接枪械命中伤害，同时提高自身承伤；仅人类玩家和佣兵生效。", SkillFaction.Human, SkillKind.Passive, MutationEffect.GlassCannon, 0.12f),
			new MutationSkillDef("fast_reload", "高速填装", "换弹速度 +50%（随等级成长，满 100% 后无需换弹）", SkillFaction.Human, SkillKind.Passive, MutationEffect.ReloadSpeedMul, 0.5f, 0f, 0f, 2),
			new MutationSkillDef("adrenaline", "肾上腺素", "移动速度 +15%（随等级成长）", SkillFaction.Human, SkillKind.Passive, MutationEffect.SpeedMul, 0.15f, 0f, 0f, 2),
			new MutationSkillDef("heavy_strike", "重击", "近战命中把僵尸击退（触发即生效）", SkillFaction.Human, SkillKind.Triggered, MutationEffect.MeleeKnockback, 9f),
			new MutationSkillDef("regen_grenade", "再生手雷", $"人类玩家和 BOT 每 {30f:0} 秒获得 1 枚手雷，最多存 {3} 枚，回合结束后重置", SkillFaction.Human, SkillKind.Passive, MutationEffect.RegenGrenade, 1f),
			new MutationSkillDef("kangaroo", "袋鼠", "起跳初速 +30%，LV20 提升至 +60%", SkillFaction.Human, SkillKind.Passive, MutationEffect.JumpHeight, 0.3f),
			new MutationSkillDef("ammo_logistics", "备弹补充", "备弹上限 +50%（随等级成长，满 100% 后无限备弹）", SkillFaction.Human, SkillKind.Passive, MutationEffect.ReserveAmmoMul, 0.5f, 0f, 0f, 2),
			new MutationSkillDef("rifle_master", "步枪大师", "步枪伤害 +20%（随等级成长）", SkillFaction.Human, SkillKind.Passive, MutationEffect.GunDamageMul, 0.2f, 0f, 0f, 2),
			new MutationSkillDef("rapid_fire", "快速射击", "所有枪械射击速度 +20%（随等级成长，满级 +40%）", SkillFaction.Human, SkillKind.Passive, MutationEffect.FireRateMul, 0.2f, 0f, 0f, 2),
			new MutationSkillDef("pistol_master", "手枪大师", "手枪伤害 +30%（随等级成长）", SkillFaction.Human, SkillKind.Passive, MutationEffect.PistolDamageMul, 0.3f, 0f, 0f, 2),
			new MutationSkillDef("melee_master", "格斗大师", "近战伤害 +50%（随等级成长，范围不缩放）", SkillFaction.Human, SkillKind.Passive, MutationEffect.MeleeDamageMul, 0.5f, 0f, 0f, 2),
			new MutationSkillDef("armor_pierce", "破甲弹头", "枪械暴击伤害额外乘以 1.15，Lv20 提升至 1.30", SkillFaction.Human, SkillKind.Passive, MutationEffect.ArmorPierce, 0.15f, 0f, 0f, 2),
			new MutationSkillDef("charge_advance", "冲锋推进", "后坐力 -20%（随等级成长）", SkillFaction.Human, SkillKind.Passive, MutationEffect.RecoilReduce, 0.2f, 0f, 0f, 2),
			new MutationSkillDef("front_assault", "正面突击", "从目标正面命中时伤害 +15%（随等级成长）", SkillFaction.Human, SkillKind.Passive, MutationEffect.FrontDamageBonus, 0.15f, 0f, 0f, 2),
			new MutationSkillDef("shotgun_master", "霰弹大师", "霰弹枪伤害 +40%（随等级成长）", SkillFaction.Human, SkillKind.Passive, MutationEffect.ShotgunMasterMul, 0.4f, 0f, 0f, 2),
			new MutationSkillDef("smg_master", "冲锋枪大师", "冲锋枪伤害 +25%（随等级成长）", SkillFaction.Human, SkillKind.Passive, MutationEffect.SmgMasterMul, 0.25f, 0f, 0f, 2),
			new MutationSkillDef("sniper_master", "狙击大师", "狙击枪伤害 +35%（随等级成长）", SkillFaction.Human, SkillKind.Passive, MutationEffect.SniperMasterMul, 0.35f, 0f, 0f, 2),
			new MutationSkillDef("pocket_shop", "口袋商店", "战斗中随时按 B 购买/更换主武器（不限倒计时）", SkillFaction.Human, SkillKind.Passive, MutationEffect.PocketShop, 1f),
			new MutationSkillDef("vaccine_bomb", "疫苗炸弹", "获得疫苗弹（烟雾弹模型）：疫苗雾持续伤害僵尸，造成的伤害按比例转化为所有枪械备弹（每把各补 1 发，伤害越高备弹越多）", SkillFaction.Human, SkillKind.Passive, MutationEffect.VaccineBomb, 1f)
		};

		public const float RegenGrenadeInterval = 30f;

		public const int RegenGrenadeMaxAmmo = 3;

		public const float WeaponSwitchRewardWindow = 3f;

		public const float WeaponSwitchRewardCooldown = 5f;

		public static readonly MutationSkillDef[] ZombieSkills = new MutationSkillDef[14]
		{
			new MutationSkillDef("steel_armor", "钢铁铠甲", "受到的所有伤害 -8%（随等级成长）", SkillFaction.Zombie, SkillKind.Passive, MutationEffect.DamageTakenReduce, 0.08f, 0f, 0f, 1, zombieOnly: true),
			new MutationSkillDef("pure_bloodline", "纯正血统", "被感染时直接成为母体，获得母体的基础属性和固有技能。", SkillFaction.Zombie, SkillKind.Passive, MutationEffect.PureBloodline, 1f, 0f, 0f, 1, zombieOnly: true),
			new MutationSkillDef("icarus", "二段跳", "僵尸专属：空中可以再跳一次", SkillFaction.Zombie, SkillKind.Passive, MutationEffect.DoubleJump, 1f, 0f, 0f, 1, zombieOnly: true),
			new MutationSkillDef("black_hole", "黑洞", "在死亡原点预警 1 秒，再短时牵引 4 米内同层人类；不造成伤害或感染。", SkillFaction.Zombie, SkillKind.Triggered, MutationEffect.BlackHole, 1f, 0f, 0f, 1, zombieOnly: true),
			new MutationSkillDef("infection_rally", "战地恢复", $"感染成功时治疗 {6f:0} 米内其他存活僵尸，不含猎犬和新感染者。", SkillFaction.Zombie, SkillKind.Passive, MutationEffect.InfectionRally, 0.015f),
			new MutationSkillDef("iron_wall", "铁壁", "受到致命伤害时吸收 500 点（随等级成长）", SkillFaction.Zombie, SkillKind.Triggered, MutationEffect.AbsorbShield, 500f, 0f, 0f, 2),
			new MutationSkillDef("share_damage", "分摊伤害", "受击时将 10% 伤害转嫁给 4 米内友军，并回复转嫁量的一半；转嫁比例在 LV20 提升至 20%", SkillFaction.Zombie, SkillKind.Passive, MutationEffect.ShareDamage, 0.1f, 0f, 0f, 2),
			new MutationSkillDef("contact_infection", "接触感染", "机制型：无需攻击，僵尸触碰到人类即感染（无成长）", SkillFaction.Zombie, SkillKind.Passive, MutationEffect.ContactInfect, 1f),
			new MutationSkillDef("z_adaptability", "适应力", "技能冷却时间 -10%（随等级成长）", SkillFaction.Zombie, SkillKind.Passive, MutationEffect.CooldownReduce, 0.1f, 0f, 0f, 2),
			new MutationSkillDef("z_perseverance", "坚持不懈", "受到的击退效果 -40%（随等级成长）", SkillFaction.Zombie, SkillKind.Passive, MutationEffect.KnockbackResist, 0.4f, 0f, 0f, 2, zombieOnly: true),
			new MutationSkillDef("slime_skull", "粘液兽颅", "按 4 使用兽颅：爆炸并炸飞范围内所有人类和僵尸（CD18）", SkillFaction.Zombie, SkillKind.Active, MutationEffect.SlimeZone, 1f, 0.1f, 18f),
			new MutationSkillDef("ghost_hand", "鬼手", $"伸出一条鬼手/绳索，命中 {9f:0}m 内人类后缓慢拉向自己；被拉者连续按跳跃有 {0.25f:0%} 概率挣脱（机制技能）", SkillFaction.Zombie, SkillKind.Active, MutationEffect.GhostHandPull, 1f, 0f, 14f, 1, zombieOnly: true),
			new MutationSkillDef("hound_call", "僵尸猎犬", "变成僵尸时立即携带 1 只猎犬；猎犬死亡后 30 秒再生成 1 只（最多存活 1 只）", SkillFaction.Zombie, SkillKind.Passive, MutationEffect.HoundCall, 1f),
			new MutationSkillDef("steel_helmet", "钢铁头盔", "受到爆头增伤减免 35%（随等级成长，爆头判定见 ZombieEnemy）", SkillFaction.Zombie, SkillKind.Passive, MutationEffect.HeadshotResist, 0.35f, 0f, 0f, 2)
		};

		private static MutationSkillDef[] _zombiePool;

		private static MutationSkillDef[] _humanPool;

		public static readonly ZombieClassDef[] ZombieClasses = new ZombieClassDef[4]
		{
			new ZombieClassDef(ZombieClassId.Normal, "感染者", 1f, 1f, 1f, 1f, new Color(0.75f, 0.85f, 0.75f), 40),
			new ZombieClassDef(ZombieClassId.ShadowBarbie, "暗影芭比", 0.6f, 1.3f, 0.8f, 0.78f, new Color(0.75f, 0.55f, 0.95f), 20, "Zombies/ShadowBarbie", 1.4f),
			new ZombieClassDef(ZombieClassId.Butcher, "憎恶屠夫", 2f, 0.9f, 1.6f, 1f, new Color(0.85f, 0.35f, 0.3f), 20, "Zombies/Butcher"),
			new ZombieClassDef(ZombieClassId.Witch, "巫蛊术尸", 1.3f, 0.95f, 0.9f, 1f, new Color(0.6f, 0.95f, 0.45f), 20, "Zombies/Witch", 1f, 0.75f)
		};

		private static int _classWeightSum;

		private static readonly List<int> _weights = new List<int>(4);

		public static float ZombieLadderClimbSpeed => 3.08f;

		public static float ZombieJumpForce => 5f * Mathf.Sqrt(1.1f);

		public static float XpToNext(int level)
		{
			int num = Mathf.Max(0, level - 1);
			return 300f + 130f * (float)num + 8f * (float)num * (float)num;
		}

		public static int LevelCapForRound(int round)
		{
			return 30;
		}

		public static float HoundHpForLevel(int level)
		{
			return Mathf.Lerp(200f, 320f, Mathf.Clamp01(((float)level - 1f) / 19f));
		}

		public static MutationSkillDef[] PoolFor(SkillFaction f)
		{
			if (_humanPool == null)
			{
				List<MutationSkillDef> list = new List<MutationSkillDef>(SharedSkills.Length + HumanSkills.Length + ZombieSkills.Length);
				list.AddRange(SharedSkills);
				list.AddRange(HumanSkills);
				list.AddRange(ZombieSkills);
				List<MutationSkillDef> list2 = new List<MutationSkillDef>(list.Count);
				List<MutationSkillDef> list3 = new List<MutationSkillDef>(list.Count);
				foreach (MutationSkillDef item in list)
				{
					if (!item.zombieOnly)
					{
						list2.Add(item);
					}
					if (item.effect != MutationEffect.JumpHeight && item.effect != MutationEffect.HuntingInstinct)
					{
						list3.Add(item);
					}
				}
				_humanPool = list2.ToArray();
				_zombiePool = list3.ToArray();
			}
			if (f != 0)
			{
				return _zombiePool;
			}
			return _humanPool;
		}

		public static MutationSkillDef FindDef(string id)
		{
			MutationSkillDef[] sharedSkills = SharedSkills;
			for (int i = 0; i < sharedSkills.Length; i++)
			{
				MutationSkillDef result = sharedSkills[i];
				if (result.id == id)
				{
					return result;
				}
			}
			sharedSkills = HumanSkills;
			for (int i = 0; i < sharedSkills.Length; i++)
			{
				MutationSkillDef result2 = sharedSkills[i];
				if (result2.id == id)
				{
					return result2;
				}
			}
			sharedSkills = ZombieSkills;
			for (int i = 0; i < sharedSkills.Length; i++)
			{
				MutationSkillDef result3 = sharedSkills[i];
				if (result3.id == id)
				{
					return result3;
				}
			}
			return default(MutationSkillDef);
		}

		public static ZombieClassDef RollZombieClass()
		{
			if (_classWeightSum == 0)
			{
				ZombieClassDef[] zombieClasses = ZombieClasses;
				for (int i = 0; i < zombieClasses.Length; i++)
				{
					ZombieClassDef zombieClassDef = zombieClasses[i];
					_weights.Add(zombieClassDef.weight);
					_classWeightSum += zombieClassDef.weight;
				}
			}
			int num = Random.Range(0, _classWeightSum);
			for (int j = 0; j < ZombieClasses.Length; j++)
			{
				num -= ZombieClasses[j].weight;
				if (num < 0)
				{
					return ZombieClasses[j];
				}
			}
			return ZombieClasses[0];
		}

		public static ZombieClassDef GetClass(ZombieClassId id)
		{
			ZombieClassDef[] zombieClasses = ZombieClasses;
			for (int i = 0; i < zombieClasses.Length; i++)
			{
				ZombieClassDef result = zombieClasses[i];
				if (result.id == id)
				{
					return result;
				}
			}
			return ZombieClasses[0];
		}
	}
}
