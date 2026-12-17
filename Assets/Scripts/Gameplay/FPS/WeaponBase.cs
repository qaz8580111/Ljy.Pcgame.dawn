/**
 * WeaponBase.cs
 * ------------------------------------------------------
 * 武器数据层 —— 纯数据 + 弹药/换弹状态机（非 MonoBehaviour）
 *
 * 为什么不放 MonoBehaviour：
 *   框架阶段武器没有独立 GameObject 行为（射击射线在玩家控制器里做，
 *   视觉 viewmodel 由 prefab 实例化），武器只是"一组数值 + 弹药状态"。
 *   纯类最轻，也方便未来做掉落/拾取（数据可以脱离场景存在）。
 *
 * 设计取舍（防过度设计）：
 *   不做武器配件/复杂后坐力曲线 —— 后坐力是"每发固定垂直上抬 + 水平随机"的
 *   简单模型（RecoilVertical/RecoilHorizontal/RecoilRecovery），由玩家控制器结算。
 *   霰弹的多弹丸散布锥是唯一例外，见 PelletCount/SpreadDeg。
 *
 * 4 槽位结构（2026-11 武器槽位改造 —— CF/CS 经典四槽）：
 *   槽1 主武器（步枪/冲锋枪/霰弹/狙击/机枪，只能装一把，武器箱拾取换枪）
 *   槽2 副武器（DESERT 手枪）    槽3 近战（Knife）    槽4 投掷（手雷/闪光/烟雾/燃烧瓶，键4连按循环）
 *
 * 数值表（与 Docs/故事/曙光/生化Z模式设计文档.md 武器章节同步）：
 *   AK47   步枪   dmg28  10/s   35/140 换弹2.2s —— 主力，火力持续
 *   MP5    冲锋枪 dmg17  13/s   30/150 换弹1.9s —— 高射速低单发，中近距泼洒
 *   M3     霰弹枪 8弹丸×dmg24 1.1/s 7/28 换弹2.4s —— 贴脸爆发，10m 外衰减
 *   AWP    狙击枪 dmg300 0.9/s  10/30  换弹3.4s —— 单发重狙，两枪爆头
 *   M60    机枪   dmg20  8/s   100/200 换弹5.5s —— 大弹匣压制，后坐持续上抬
 *   DESERT 手枪   dmg80  2.5/s  7/42  换弹1.8s —— 半自动重炮，点杀母体
 *   Knife  近战   dmg40  1.2/s  射程2m —— 近身保命（无弹药概念）
 *   投掷类 —— MagSize=携带数（CurrentAmmo=剩余），FireRate=投掷间隔，
 *            Damage/效果半径见 BioZConfig 投掷常量区，结算在 FpsPlayerController
 *   （MP5/M3/AWP/M60/投掷为程序化白模 viewmodel，真实素材到位后在
 *    FpsPlayerController.ResolveWeaponAsset 的 kind 分支填 Resources 路径即可替换）
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    /// <summary>武器类型（CF/CS 经典枪械分类 —— 生化Z 武器大师按 Kind 各吃各的加成：
    /// 步枪大师→Rifle、手枪大师→Pistol、冲锋枪大师→Smg、霰弹大师→Shotgun、狙击大师→Sniper；
    /// 机枪 Lmg 无对应大师技能（CF 口径），近战 Melee 吃格斗大师；
    /// Throwable=投掷武器（4 号槽位，走独立抛掷结算，不吃任何枪械/近战加成）</summary>
    public enum WeaponKind { Rifle, Pistol, Smg, Shotgun, Sniper, Lmg, Melee, Throwable }

    /// <summary>投掷武器子类型（4 号槽位内循环切换 —— 键 4 连按）</summary>
    public enum ThrowableKind { Frag, Flash, Smoke, Molotov }

    /// <summary>武器实例 —— 一把枪的所有运行时状态</summary>
    public class WeaponBase
    {
        // ---- 静态数值（只读语义，构造时定死）----
        public string Name;          // HUD 显示名
        public WeaponKind Kind;      // 武器类型（Rifle=AK47 / Pistol=DESERT / Melee=Knife）
        public float Damage;         // 单发伤害（Z 箱强化时由玩家控制器 ×2）
        public float FireRate;       // 发/秒（近战=次/秒）
        public int MagSize;          // 弹匣容量（近战武器忽略）
        public int ReserveAmmo;      // 备弹（近战武器忽略）
        public int ReserveMax;       // 备弹上限（构造=初始 ReserveAmmo；生化Z"备弹补充"按等级动态放大）
        public int BaseReserveMax;   // 【2026-12-06】基础备弹上限 —— 等级加成按它动态重算
        public bool InfiniteReserve; // 【2026-12-06】备弹补充满 100% → 备弹无限
        public bool InfiniteMagazine;// 【2026-12-06】高速填装满 100% → 弹匣固定 1（不消耗、HUD 不变）
        public float ReloadTime;     // 换弹耗时秒
        public bool IsMelee;         // 近战武器（无弹药，按攻速挥击）
        public float MeleeRange;     // 近战有效距离（米）

        // ---- CF/CS 扩展枪械参数（2026-11 武器类型扩充）----
        public int PelletCount;      // 每次击发的弹丸数（霰弹枪 8，其余 1）
        public float SpreadDeg;      // 弹丸散布锥半角（度；仅 PelletCount>1 时消费）
        public float FalloffStart;   // 伤害衰减起点（米；<=0 = 不衰减）
        public float FalloffEnd;     // 衰减终点（米）
        public float FalloffMinMul;  // 终点伤害倍率（线性插值）

        // ---- 投掷武器参数（Kind==Throwable 时消费）----
        public ThrowableKind ThrowKind;  // 投掷子类型（手雷/闪光/烟雾/燃烧瓶）

        /// <summary>
        /// 【2026-12-02 击退数据】本武器命中的基础击退强度（米/秒·瞬冲量口径）。
        /// 排行：霰弹枪 &gt; 狙击枪 &gt; 步枪 &gt; 机枪 &gt; 冲锋枪 &gt; 手枪；
        /// 近战以轻击为基准、重击 ×3.6。
        /// 独立成字段是为了可扩展：技能附加击退（叠加）、特殊武器自定义值、优先级覆盖等
        /// 都只需改数据/调用处，不再用 Kind switch 硬编码。
        /// </summary>
        public float Knockback;

        // ---- 【2026-12-04 后坐力数据】每把枪独立的镜头后坐参数 ----
        /// <summary>单发垂直上抬（度）—— 越大枪口越"跳"</summary>
        public float RecoilVertical;
        /// <summary>单发水平随机偏移幅度（度，±该值）</summary>
        public float RecoilHorizontal;
        /// <summary>后坐力回落速度（每秒收敛系数）—— 越小回正越慢、连射越飘</summary>
        public float RecoilRecovery;

        /// <summary>距离伤害衰减倍率（霰弹枪口径：近距全伤、远距锐减）</summary>
        public float FalloffMul(float dist)
        {
            if (FalloffStart <= 0f || dist <= FalloffStart) return 1f;
            if (dist >= FalloffEnd) return FalloffMinMul;
            float k = (dist - FalloffStart) / Mathf.Max(FalloffEnd - FalloffStart, 0.01f);
            return Mathf.Lerp(1f, FalloffMinMul, k);
        }

        // ---- 运行时弹药状态 ----
        public int CurrentAmmo;      // 弹匣内当前弹药
        public bool IsReloading;     // 换弹进行中（期间不能开火）
        public float ReloadTimer;    // 换弹剩余时间

        public WeaponBase(string name, float damage, float fireRate,
            int magSize, int reserveAmmo, float reloadTime,
            bool isMelee = false, float meleeRange = 0f, WeaponKind kind = WeaponKind.Rifle,
            int pelletCount = 1, float spreadDeg = 0f,
            float falloffStart = 0f, float falloffEnd = 0f, float falloffMinMul = 1f,
            ThrowableKind throwKind = ThrowableKind.Frag, float knockback = 0f,
            float recoilVertical = 0f, float recoilHorizontal = 0f, float recoilRecovery = 6f)
        {
            Name = name;
            Kind = kind;
            Damage = damage;
            FireRate = fireRate;
            MagSize = magSize;
            ReserveAmmo = reserveAmmo;
            ReserveMax = reserveAmmo;
            BaseReserveMax = reserveAmmo;
            ReloadTime = reloadTime;
            IsMelee = isMelee;
            MeleeRange = meleeRange;
            PelletCount = Mathf.Max(1, pelletCount);
            SpreadDeg = spreadDeg;
            FalloffStart = falloffStart;
            FalloffEnd = falloffEnd;
            FalloffMinMul = falloffMinMul;
            ThrowKind = throwKind;
            Knockback = knockback;
            RecoilVertical = recoilVertical;
            RecoilHorizontal = recoilHorizontal;
            RecoilRecovery = recoilRecovery;
            CurrentAmmo = magSize;
        }

        /// <summary>是否处于可开火状态（弹药足够且不在换弹；霰弹枪逐发装填时允许打断）</summary>
        /// <summary>
        /// 能否开火。
        /// 【2026-12-09 修复】高速填装满值（InfiniteMagazine）不再等于无限弹药：
        /// 弹匣固定 1，但每次射击消耗备弹；备弹耗尽且没有「备弹补充」（InfiniteReserve）时不能开火。
        /// </summary>
        public bool CanShoot =>
            (IsMelee
                || (InfiniteMagazine ? (InfiniteReserve || ReserveAmmo > 0) : CurrentAmmo > 0))
            && (!IsReloading || CanFireWhileReloading);

        /// <summary>【2026-12-06】霰弹枪逐发装填 —— 每装 1 发即可开火，不必等整轮装完</summary>
        public bool UsesShellReload => Kind == WeaponKind.Shotgun;

        /// <summary>逐发装填单发耗时 —— 0.35s/发；M3 满弹匣全装约 2.45s（与旧整轮 2.4s 基本一致）</summary>
        public const float ShellReloadSeconds = 0.35f;

        /// <summary>装填中仍允许开火（霰弹枪且弹匣非空）</summary>
        public bool CanFireWhileReloading => UsesShellReload && CurrentAmmo > 0;

        /// <summary>
        /// 消耗一次射击 —— 扣一发弹（近战不扣）。
        /// 调用方负责保证 CanShoot 为 true（先查再扣，避免负弹药）
        /// </summary>
        public void ConsumeShot()
        {
            if (IsMelee) return;
            if (InfiniteMagazine)
            {
                // 高速填装满 100%：弹匣固定 1、HUD 不变化；
                // 【2026-12-09 修复】但没有「备弹补充」（InfiniteReserve=false）时，
                // 每发仍要从备弹里扣除 1 发 —— 否则等于白送无限弹药。
                CurrentAmmo = 1;
                if (!InfiniteReserve && ReserveAmmo > 0) ReserveAmmo--;
                return;
            }
            if (CurrentAmmo > 0) CurrentAmmo--;
        }

        /// <summary>
        /// 【2026-12-06 高速填装满 100%】弹匣固定为 1 且不消耗。
        /// </summary>
        public void ApplyInfiniteMagazine(bool on)
        {
            if (IsMelee || Kind == WeaponKind.Throwable) return;
            InfiniteMagazine = on;
            if (on)
            {
                CurrentAmmo = 1;
                IsReloading = false;
                ReloadTimer = 0f;
            }
        }

        /// <summary>
        /// 【2026-12-06 备弹补充】按等级加成动态重算备弹上限。
        /// bonus 0~1（1=满值无限）；上限变大时把差额直接补进备弹，避免"学了不生效"。
        /// </summary>
        public void ApplyReserveBonus(float bonus)
        {
            if (IsMelee || Kind == WeaponKind.Throwable) return;
            bonus = Mathf.Clamp01(bonus);
            InfiniteReserve = bonus >= 1f - 0.0001f;
            int newMax = Mathf.CeilToInt(BaseReserveMax * (1f + bonus));
            if (newMax > ReserveMax)
            {
                ReserveAmmo += newMax - ReserveMax;
            }
            ReserveMax = newMax;
            if (ReserveAmmo > ReserveMax) ReserveAmmo = ReserveMax;
            if (ReserveAmmo < 0) ReserveAmmo = 0;
        }

        /// <summary>尝试开始换弹 —— 弹匣已满/备弹为空/已在换弹中/无限弹匣则失败</summary>
        public bool TryStartReload()
        {
            if (IsMelee || InfiniteMagazine || IsReloading || CurrentAmmo >= MagSize) return false;
            if (!InfiniteReserve && ReserveAmmo <= 0) return false;
            IsReloading = true;
            ReloadTimer = UsesShellReload ? ShellReloadSeconds : ReloadTime;
            return true;
        }

        /// <summary>
        /// 【2026-12-06 高速填装满值】瞬间完成换弹（不播放换弹等待，直接补满弹匣）。
        /// 备弹无限时不消耗备弹。
        /// </summary>
        public void FinishReloadInstant()
        {
            if (IsMelee) return;
            int need = MagSize - CurrentAmmo;
            if (need > 0)
            {
                int take = InfiniteReserve ? need : Mathf.Min(need, ReserveAmmo);
                CurrentAmmo += take;
                if (!InfiniteReserve) ReserveAmmo -= take;
            }
            IsReloading = false;
            ReloadTimer = 0f;
        }

        /// <summary>取消换弹（霰弹枪装填中开火 / 切枪时调用）</summary>
        public void CancelReload()
        {
            IsReloading = false;
            ReloadTimer = 0f;
        }

        /// <summary>
        /// 换弹计时推进。
        /// 整弹匣：到点一次性补满；霰弹枪：每 ShellReloadSeconds 装 1 发，
        /// 返回 true 表示"本帧有子弹入膛或换弹完成"（供换弹动画按单发节奏重播）。
        /// </summary>
        public bool TickReload(float dt)
        {
            if (!IsReloading) return false;

            if (UsesShellReload)
            {
                ReloadTimer -= dt;
                if (ReloadTimer > 0f) return false;

                if (CurrentAmmo >= MagSize || (!InfiniteReserve && ReserveAmmo <= 0))
                {
                    IsReloading = false;
                    return false;
                }

                CurrentAmmo++;
                if (!InfiniteReserve) ReserveAmmo--;
                if (CurrentAmmo >= MagSize || (!InfiniteReserve && ReserveAmmo <= 0))
                {
                    IsReloading = false;
                    return true;
                }
                ReloadTimer += ShellReloadSeconds;   // 继续下一发（保留帧超时余量）
                return true;
            }

            ReloadTimer -= dt;
            if (ReloadTimer > 0f) return false;

            IsReloading = false;
            int need = MagSize - CurrentAmmo;
            int take = InfiniteReserve ? need : Mathf.Min(need, ReserveAmmo);
            CurrentAmmo += take;
            if (!InfiniteReserve) ReserveAmmo -= take;
            return true;
        }
    }

    // ================================================================
    // 武器工厂 —— 框架阶段的三把枪（数值集中在这一处，调平衡只改这里）
    // ================================================================

    public static class FpsWeaponFactory
    {
        /// <summary>AK47 —— 全自动主力，火力和续航兼顾（击退 4.0：步枪档）</summary>
        public static WeaponBase CreateAk47()
        {
            return new WeaponBase("AK47", damage: 28f, fireRate: 10f,
                magSize: 35, reserveAmmo: 140, reloadTime: 2.2f, kind: WeaponKind.Rifle, knockback: 4f,
                recoilVertical: 1.7f, recoilHorizontal: 0.45f, recoilRecovery: 4.0f);
        }

        /// <summary>DESERT（沙漠之鹰）—— 半自动重炮，单发高伤打母体（击退 1.2：最低档）</summary>
        public static WeaponBase CreateDesert()
        {
            return new WeaponBase("DESERT", damage: 80f, fireRate: 2.5f,
                magSize: 7, reserveAmmo: 42, reloadTime: 1.8f, kind: WeaponKind.Pistol, knockback: 1.2f,
                recoilVertical: 3.2f, recoilHorizontal: 0.35f, recoilRecovery: 5f);
        }

        /// <summary>MP5 —— 冲锋枪：高射速低单发（击退 2.2）</summary>
        public static WeaponBase CreateMp5()
        {
            return new WeaponBase("MP5", damage: 17f, fireRate: 13f,
                magSize: 30, reserveAmmo: 150, reloadTime: 1.9f, kind: WeaponKind.Smg, knockback: 2.2f,
                recoilVertical: 1.0f, recoilHorizontal: 0.35f, recoilRecovery: 5.5f);
        }

        /// <summary>M3 —— 霰弹枪：8 弹丸贴脸之王（击退 7.0：最高档，推飞效果明显）</summary>
        public static WeaponBase CreateM3()
        {
            return new WeaponBase("M3", damage: 24f, fireRate: 1.1f,
                magSize: 7, reserveAmmo: 28, reloadTime: 2.4f, kind: WeaponKind.Shotgun,
                pelletCount: 8, spreadDeg: 3.5f,
                falloffStart: 10f, falloffEnd: 25f, falloffMinMul: 0.3f, knockback: 7f,
                recoilVertical: 4.0f, recoilHorizontal: 1.0f, recoilRecovery: 3.0f);
        }

        /// <summary>AWP —— 狙击枪：单发 300（击退 5.5：第二档）</summary>
        public static WeaponBase CreateAwp()
        {
            return new WeaponBase("AWP", damage: 300f, fireRate: 0.9f,
                magSize: 10, reserveAmmo: 30, reloadTime: 3.4f, kind: WeaponKind.Sniper, knockback: 5.5f,
                recoilVertical: 5.5f, recoilHorizontal: 0.15f, recoilRecovery: 2.0f);
        }

        /// <summary>M60 —— 机枪：100 发持续压制（击退 3.2：机枪档）</summary>
        public static WeaponBase CreateM60()
        {
            return new WeaponBase("M60", damage: 20f, fireRate: 8f,
                magSize: 100, reserveAmmo: 200, reloadTime: 5.5f, kind: WeaponKind.Lmg, knockback: 3.2f,
                recoilVertical: 1.9f, recoilHorizontal: 0.7f, recoilRecovery: 2.8f);
        }

        /// <summary>Knife —— 近战保命（击退 2.5 为轻击基准；重击 ×3.6 = 9.0，远高于轻击）</summary>
        public static WeaponBase CreateKnife()
        {
            return new WeaponBase("Knife", damage: 40f, fireRate: 1.2f,
                magSize: 0, reserveAmmo: 0, reloadTime: 0f,
                isMelee: true, meleeRange: 2f, kind: WeaponKind.Melee, knockback: 2.5f);
        }

        /// <summary>主武器池随机换枪 —— 武器箱拾取调用（只能装一把，替换槽位 1）。
        /// 排除当前已持有的同名枪（拿到重复枪没意义），5 类全等权</summary>
        public static WeaponBase CreateRandomPrimary(string excludeName)
        {
            var pool = new System.Collections.Generic.List<WeaponBase>();
            if (excludeName != "AK47") pool.Add(CreateAk47());
            if (excludeName != "MP5") pool.Add(CreateMp5());
            if (excludeName != "M3") pool.Add(CreateM3());
            if (excludeName != "AWP") pool.Add(CreateAwp());
            if (excludeName != "M60") pool.Add(CreateM60());
            return pool[UnityEngine.Random.Range(0, pool.Count)];
        }

        // ---------------- 投掷武器（4 号槽位）----------------
        // MagSize = 携带数（CurrentAmmo 即剩余），FireRate = 投掷间隔；
        // Damage/半径/时长等效果参数在 BioZConfig 投掷常量区，结算在 FpsPlayerController
        /// <summary>手雷 —— 落点爆炸，范围伤害（投掷类主力输出）</summary>
        public static WeaponBase CreateFrag(int count)
        {
            return new WeaponBase("手雷", damage: 0f, fireRate: 1f,
                magSize: count, reserveAmmo: 0, reloadTime: 0f, kind: WeaponKind.Throwable,
                throwKind: ThrowableKind.Frag);
        }
        /// <summary>闪光弹 —— 致盲定身僵尸（无伤害，控场）</summary>
        public static WeaponBase CreateFlash(int count)
        {
            return new WeaponBase("闪光弹", damage: 0f, fireRate: 1f,
                magSize: count, reserveAmmo: 0, reloadTime: 0f, kind: WeaponKind.Throwable,
                throwKind: ThrowableKind.Flash);
        }
        /// <summary>【2026-12-09】疫苗弹 —— 沿用烟雾弹模型；落点生成疫苗雾（持续少量伤害 + 回复弹夹）</summary>
        public static WeaponBase CreateSmoke(int count)
        {
            return new WeaponBase("疫苗弹", damage: 0f, fireRate: 1f,
                magSize: count, reserveAmmo: 0, reloadTime: 0f, kind: WeaponKind.Throwable,
                throwKind: ThrowableKind.Smoke);
        }
        /// <summary>燃烧瓶 —— 落点生成燃烧区（复用火焰球区域，持续伤害）</summary>
        public static WeaponBase CreateMolotov(int count)
        {
            return new WeaponBase("燃烧瓶", damage: 0f, fireRate: 1f,
                magSize: count, reserveAmmo: 0, reloadTime: 0f, kind: WeaponKind.Throwable,
                throwKind: ThrowableKind.Molotov);
        }
    }
}
