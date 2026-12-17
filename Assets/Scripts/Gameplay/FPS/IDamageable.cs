/**
 * IDamageable.cs
 * ------------------------------------------------------
 * 可受击接口 —— FPS 玩法里"能被打"的一切实体的统一契约
 *
 * 为什么定义在 FPS 目录而不是 Core：
 *   它是 FPS 玩法域内的协议（玩家/僵尸都实现），不属于框架级事件或公共设施。
 *   也不是事件类（铁律：事件类只能定义在 EventBus.cs）—— 纯接口无此约束。
 *
 * 命中链路：
 *   玩家相机射线 → hit.collider.GetComponentInParent<IDamageable>()
 *   → TakeDamage(dmg, hitPoint)。
 *   用 GetComponentInParent 而不是 GetComponent：子弹应该能命中实体的任意子级
 *   碰撞体（比如僵尸身上的多个碰撞盒），伤害落到持有逻辑的根组件上。
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    /// <summary>可受击实体 —— 玩家（FpsPlayerController）与僵尸（ZombieEnemy）都实现它</summary>
    public interface IDamageable
    {
        /// <summary>
        /// 承受一次伤害
        /// </summary>
        /// <param name="dmg">本次伤害值（已含伤害加成/减免，调用方算好最终值）</param>
        /// <param name="hitPoint">命中点（预留：受击特效/部位判定用，框架阶段未消费）</param>
        void TakeDamage(float dmg, Vector3 hitPoint);

        /// <summary>
        /// 是否已死亡 —— 射击方打完这一枪后检查，判定"这一枪是不是我收的人头"
        /// （击杀归属：玩家走 MatchController.OnPlayerKill，BOT 走 OnBotKill）
        /// </summary>
        bool IsDead { get; }
    }
}
