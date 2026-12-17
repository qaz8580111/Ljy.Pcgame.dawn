/**
 * BioZClimbPointScanner.cs
 * ------------------------------------------------------
 * 跳跃点预计算扫描器（PRD v1.1 §3.2 "NavMesh + 跳跃点标记"）——
 * 场景构建器在 NavMesh 烘焙完成后调用一次：网格采样找"低墙/平台边缘"，
 * 注册进 BioZClimbPoints 供僵尸卡死翻越决策使用。
 *
 * 判定口径（全部用物理射线，不依赖场景结构知识 —— 外部导入地图也适用）：
 *   1. 采样点在主地面 NavMesh 上（僵尸能走到跟前）
 *   2. 四方向 1.5~3m 处有竖直障碍（墙/箱侧壁，法线近水平）
 *   3. 障碍顶部在 1.2~3.5m 高（太高低跳不上，太矮直接走上去不算跳跃点）
 *   4. 顶部有可站立面（向下射线命中朝上面）
 * 输出：贴地坐标（僵尸奔向它后执行 FindVaultPoint 翻越），间距 ≥4m、上限 24 个。
 */

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Dawn.Gameplay.FPS
{
    public static class BioZClimbPointScanner
    {
        /// <summary>扫描并注册（构建器烘焙完成后调用；重复调用先 Clear 幂等）</summary>
        public static int Scan(Bounds mapBounds, float groundY)
        {
            BioZClimbPoints.Clear();

            var accepted = new List<Vector3>(24);
            const float step = 5f;             // 网格采样密度
            const float ledgeMinH = 1.2f;      // 可跳上矮墙下限
            const float ledgeMaxH = 3.5f;      // 上限（再高跳不上）
            int wallMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");

            Vector3 min = mapBounds.min, max = mapBounds.max;
            // 只在主地面层高度附近采样（屋顶/钢架不算出生活动区）
            for (float x = min.x + 3f; x < max.x - 3f && accepted.Count < 24; x += step)
            {
                for (float z = min.z + 3f; z < max.z - 3f && accepted.Count < 24; z += step)
                {
                    Vector3 probe = new Vector3(x, groundY + 0.3f, z);

                    // 1. 脚下必须在 NavMesh 上
                    if (!NavMesh.SamplePosition(probe, out var navHit, 1.5f, NavMesh.AllAreas)) continue;
                    Vector3 groundPos = navHit.position;

                    // 间距约束 —— 跳跃点别挤一坨
                    bool tooClose = false;
                    for (int i = 0; i < accepted.Count; i++)
                        if (Vector3.Distance(accepted[i], groundPos) < 4f) { tooClose = true; break; }
                    if (tooClose) continue;

                    // 2+3+4. 四方向找"面前有矮墙且墙顶可站"
                    for (int d = 0; d < 4; d++)
                    {
                        Vector3 dir = d == 0 ? Vector3.forward : d == 1 ? Vector3.back
                                    : d == 2 ? Vector3.right : Vector3.left;

                        if (!Physics.Raycast(groundPos + Vector3.up * 1.0f, dir, out var wallHit, 3.0f, wallMask,
                                QueryTriggerInteraction.Ignore)) continue;
                        // 必须是近竖直面（斜面/顶面不算墙）
                        if (Vector3.Dot(wallHit.normal, -dir) < 0.7f) continue;

                        // 墙顶探面：从障碍另一侧上方向下打
                        Vector3 overTop = wallHit.point + wallHit.normal * 0.5f + Vector3.up * (ledgeMaxH + 1f);
                        if (!Physics.Raycast(overTop, Vector3.down, out var topHit, ledgeMaxH + 2f, wallMask,
                                QueryTriggerInteraction.Ignore)) continue;
                        if (topHit.normal.y < 0.7f) continue;                       // 顶面要可站
                        float ledgeH = topHit.point.y - groundPos.y;
                        if (ledgeH < ledgeMinH || ledgeH > ledgeMaxH) continue;     // 高度窗口
                        if (!NavMesh.SamplePosition(topHit.point + Vector3.up * 0.3f, out _, 1.2f, NavMesh.AllAreas)
                            && topHit.distance <= 0.01f) continue;                  // 顶面最好在网面（非强制，烘焙缝隙容忍）

                        accepted.Add(groundPos);
                        break;
                    }
                }
            }

            BioZClimbPoints.RegisterRange(accepted);
            Debug.Log($"[BioZ] 跳跃点扫描完成：{accepted.Count} 个（bounds {mapBounds.size.x:0}×{mapBounds.size.z:0}m，groundY={groundY:0.0}）");
            return accepted.Count;
        }
    }
}
