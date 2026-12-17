/**
 * DawnShipSceneBuilder.cs
 * ------------------------------------------------------
 * 《曙光》FPS 玩家工厂 —— 创建玩家/相机，并提供出生点贴地与净空校验。
 *
 * 地图几何与对战流程已迁移到 DawnIndustrialSceneBuilder；
 * 本文件只保留被两张保留地图（废墟工厂 / Dust）共用的玩家生成链路。
 */

using UnityEngine;
using Dawn.Gameplay.FPS;   // FpsPlayerController / MapNavMeshBaker

namespace Dawn.Stories.Dawn
{
    public static class DawnShipSceneBuilder
    {
        /// <summary>出生点相对主地面层的高度容差（米）—— 超出即视为箱顶/上层台面/地下夹层</summary>
        private const float SpawnGroundTolerance = 0.8f;

        // ================================================================
        // FPS 玩家生成 —— 场景层负责（与 Adventure 的"场景生成器 CreatePlayer"约定一致）
        // ================================================================

        /// <summary>
        /// 构建 FPS 玩家：Player(CharacterController) → HeadAnchor(1.65m) → Camera。
        /// 相机复用手法照抄 WhiteboxFactory.CreatePlayer：优先复用 Camera.main
        /// （Boot 兜底相机），把它挂到玩家头部下跟随；没有才新建。
        /// 不挂 PlayerController/PlayerInteractor（那是 Adventure 玩法组件，FPS 不复用）
        /// </summary>
        public static FpsPlayerController CreateFpsPlayer(GameObject root, Vector3 spawnPos, float yaw,
            float groundY = float.NaN)
        {
            // 【2026-11 修"出生点漂浮在空中"】最终兜底贴地：出生点无论来自射线/网面校验，
            // 创建玩家前再从脚上方 0.6m 向下打 8m 找实地 —— 命中水平面就把脚放到地面上。
            // 【2026-12-09】新增 groundY 参数：只接受主地面层（±0.8m），不再吸到木箱顶/上层台面
            spawnPos = SnapSpawnToGround(spawnPos, groundY);

            // 【2026-11 用户需求】出生点不能在物体内部 —— 用真实玩家胶囊(半径0.42/高1.8)体检，
            // 重叠或偏离主地面层时走 ValidateSpawnPoint 的完整校验链重定位（不再本地螺旋吸到箱顶）
            spawnPos = EnsureSpawnClear(spawnPos, groundY);

            var player = new GameObject("Player");
            player.tag = "Player";
            player.transform.SetParent(root.transform, false);
            player.transform.position = spawnPos;
            player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            // 移动碰撞体 —— 与僵尸同规格（2026-11 修穿模：radius 0.35→0.42，
            // 旧值比僵尸胶囊还细，贴身时玩家身体会插进对方模型）
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.42f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            // 【2026-11 修"部分地图无法通过"】楼梯/台阶落差多在 0.4~0.55m，
            // 旧 stepOffset=0.4 刚好卡在边缘（脚被台阶挡住上不去）；斜坡常在 45~52°，
            // 旧 slopeLimit=45 会把可走斜坡判成墙。放宽到 0.6 / 52 覆盖可见通行面
            cc.slopeLimit = 52f;
            cc.stepOffset = 0.6f;

            // 【2026-11 修"出生即浮空"】CC 刚 AddComponent 时 Unity 会检测 capsule 是否与场景碰撞体重叠，
            // 若重叠会自动 depenetrate（弹出方向取决于碰撞体形状，可能向上弹到半空）。
            // 先禁用 CC → 射线贴地 → 重新启用，绕开 depenetrate 不确定性
            ForceCcToGround(cc, player.transform.position);

            // 头部锚点 —— 第一人称眼睛高度
            var head = new GameObject("HeadAnchor");
            head.transform.SetParent(player.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.65f, 0f);

            // 相机 —— 复用 Boot 兜底相机避免双相机/双 AudioListener 冲突
            Camera existingCam = Camera.main;
            GameObject camGo;
            if (existingCam != null)
            {
                camGo = existingCam.gameObject;
                // Boot 相机可能挂 DontDestroyOnLoad 容器 —— 强制归位到玩家头部
                camGo.transform.SetParent(head.transform, false);
                camGo.transform.localPosition = Vector3.zero;
                camGo.transform.localRotation = Quaternion.identity;
                Debug.Log("[DawnShipSceneBuilder] 复用 Camera.main 作为第一人称相机");
            }
            else
            {
                camGo = new GameObject("FpsCamera");
                camGo.transform.SetParent(head.transform, false);
                camGo.AddComponent<Camera>();
                camGo.tag = "MainCamera";
                camGo.AddComponent<AudioListener>();
                Debug.Log("[DawnShipSceneBuilder] 无既有相机 —— 新建 FPS 相机");
            }

            var cam = camGo.GetComponent<Camera>();
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.fieldOfView = 70f;   // FPS 常见视场（比 Adventure 的 60 稍广）
                cam.nearClipPlane = 0.05f;   // 近裁小 —— viewmodel（枪贴脸）不被裁掉
            }

            // 玩法控制器 —— 武器/技能/输入都在 Initialize 里装配
            var controller = player.AddComponent<FpsPlayerController>();
            controller.Initialize(null);   // MatchController 随后由 DawnIndustrialSceneBuilder 注入

            Debug.Log($"[DawnShipSceneBuilder] FPS 玩家已生成 @ ({spawnPos.x:0.0},{spawnPos.y:0.0},{spawnPos.z:0.0})");
            return controller;
        }

        /// <summary>
        /// 出生点最终贴地 —— 从脚上方 1m 向下 10m 找"接近水平"的实体面，命中则站上去。
        /// 【修正】起点只抬 1m、射程 10m —— 只找"出生点所在房间"的地板；
        /// 之前起点抬 5m/射程 30m 会越过天花板命中屋顶顶面，把室内出生点放到屋顶上（浮空）
        /// </summary>
        private static Vector3 SnapSpawnToGround(Vector3 p, float groundY)
        {
            int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
            Vector3 from = p + Vector3.up * 1f;
            if (Physics.Raycast(from, Vector3.down, out var hit, 10f, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y > 0.55f)
                {
                    // 【2026-12-09 修"出生在木箱顶"】只接受主地面层 ——
                    // 日志实锤：SnapSpawn 曾把玩家吸到 Wooden_box_v1 顶面 y=0.9，
                    // 随后审计又把人丢到 y=0.1 的路面夹层。非主地面层一律不贴地。
                    if (!float.IsNaN(groundY) && Mathf.Abs(hit.point.y - groundY) > SpawnGroundTolerance)
                    {
                        Debug.LogWarning($"[SnapSpawn] 命中 '{hit.collider.name}' y={hit.point.y:0.0} " +
                                         $"偏离主地面 groundY={groundY:0.0}（箱顶/上层/夹层）—— 不贴地，保持原值");
                        return p;
                    }
                    Vector3 snapped = new Vector3(p.x, hit.point.y + 0.05f, p.z);
                    Debug.Log($"[SnapSpawn] 命中 {hit.collider.name} (y={hit.point.y:0.0}, normal.y={hit.normal.y:0.00}) " +
                              $"→ 出生点 {p.y:0.0} → {snapped.y:0.0}");
                    return snapped;
                }
                Debug.LogWarning($"[SnapSpawn] 命中但 normal.y={hit.normal.y:0.00}（过斜） —— 起点 p={p}, collider={hit.collider.name}");
            }
            else
            {
                Debug.LogWarning($"[SnapSpawn] ❌ Raycast 落空 —— 起点 p=({p.x:0.0},{p.y:0.0},{p.z:0.0}) " +
                                 "地面可能无碰撞体，由 FallGuard 兜底");
            }
            return p;
        }

        /// <summary>
        /// 【2026-11 用户需求】出生点不能在物体内部 —— 用真实玩家胶囊(半径 0.42、高 1.8) 做重叠体检；
        /// 重叠或偏离主地面层时，统一走 MapNavMeshBaker.ValidateSpawnPoint 的完整校验链重定位
        ///（主岛 + 主地面层 ±0.8m + 胶囊净空 + 可脱身 + 螺旋/全局兜底）。
        /// </summary>
        private static Vector3 EnsureSpawnClear(Vector3 p, float groundY)
        {
            int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
            bool blocked = Blocked(p, mask);
            bool wrongLayer = !float.IsNaN(groundY) && Mathf.Abs(p.y - groundY) > SpawnGroundTolerance;
            if (!blocked && !wrongLayer)
                return p;   // 空位且在主地面层，直接可用

            Debug.LogWarning($"[Spawn] 出生点 ({p.x:0.0},{p.y:0.0},{p.z:0.0}) " +
                             $"{(blocked ? "胶囊与物体重叠" : "不在主地面层")} → 走出生校验链重定位");

            // 【2026-12-09 修"出生在箱子夹缝/箱顶出不来"】旧版本地螺旋只用向下射线找"任意朝上面"，
            // 会再次选中木箱顶/上层台面。统一改走 MapNavMeshBaker 的完整校验链
            //（主岛 + 主地面层 ±0.8m + 胶囊净空 + 可脱身 + 螺旋/全局兜底）。
            Vector3 valid = MapNavMeshBaker.ValidateSpawnPoint(p, groundY);
            Debug.Log($"[Spawn] 重定位结果 ({valid.x:0.0},{valid.y:0.0},{valid.z:0.0})");
            return valid;
        }

        /// <summary>玩家胶囊(半径0.42/高1.8)是否被实体遮挡（脚底抬 0.05m，头部留 0.05m 余量）</summary>
        private static bool Blocked(Vector3 feet, int mask)
        {
            return Physics.CheckCapsule(feet + Vector3.up * 0.47f, feet + Vector3.up * 1.35f, 0.42f,
                mask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// CharacterController 刚 AddComponent 后的显式落地 —— 绕开 Unity CC depenetrate 不确定性：
        /// CC 创建时 capsule 若与碰撞体重叠，Unity 自动弹出（方向取决于 mesh 形状，可能向上弹到半空）。
        /// 铁律流程：
        ///   1. Disable CC（让它完全脱离物理场景）
        ///   2. Physics.SyncTransforms（确保物理场景刷新到最新状态）
        ///   3. 射线从足够高处向下找主地面层
        ///   4. Set transform.position 到精确位置（CC 脚底 = hit.point.y）
        ///   5. Enable CC + 立刻做一次 Move(0, -0.2f, 0) —— 让 CC 自己做最终碰撞调整
        ///      （skinWidth + stepOffset 机制会自动让 capsule 微微悬浮，isGrounded 变 true）
        /// </summary>
        private static void ForceCcToGround(CharacterController cc, Vector3 origin)
        {
            int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
            Vector3 target = origin;   // 兜底：不改动

            cc.enabled = false;
            Physics.SyncTransforms();

            // 【修正】射线起点只抬 +2m、射程 12m —— 找"出生点所在房间"的地板。
            // 之前抬 50m 会越过天花板打到屋顶顶面，把室内出生点的玩家放到屋顶上（= 浮空）
            Vector3 rayFrom = origin + Vector3.up * 2f;
            if (Physics.Raycast(rayFrom, Vector3.down, out var hit, 12f, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y > 0.55f)
                {
                    // CC 脚底 y = transform.y + center.y - height/2 = transform.y + 0（center=0.9, h/2=0.9）
                    // 所以要让脚底在 hit.point.y，transform.y 必须 = hit.point.y
                    target = new Vector3(origin.x, hit.point.y, origin.z);
                    Debug.Log($"[ForceCcToGround] 命中 {hit.collider.name} y={hit.point.y:0.0} " +
                              $"normal.y={hit.normal.y:0.00} → transform.y: {origin.y:0.0} → {target.y:0.0}");
                }
                else
                {
                    Debug.LogWarning($"[ForceCcToGround] 命中但 normal.y={hit.normal.y:0.00}（过斜），" +
                                     $"collider={hit.collider.name} @ y={hit.point.y:0.0}");
                }
            }
            else
            {
                Debug.LogWarning($"[ForceCcToGround] ❌ Raycast 完全落空 —— " +
                                 $"起点 {rayFrom}，射程 50m，mask 排除 MinimapHidden/ViewModel");
            }

            cc.transform.position = target;
            Physics.SyncTransforms();
            cc.enabled = true;

            // 让 CC 自己做一次"微下落"——触发 skinWidth 碰撞 + isGrounded=true 的内部机制
            // 这一步是关键：仅仅 Set transform.position 后 Enable CC，depenetrate 仍可能向上弹；
            // Move(0, -0.2, 0) 让 CC 的碰撞检测主动压向地面，会被地面阻挡住（isGrounded=true）
            cc.Move(new Vector3(0f, -0.2f, 0f));
            Debug.Log($"[ForceCcToGround] 最终结果: pos=({cc.transform.position.x:0.0}, " +
                      $"{cc.transform.position.y:0.0}, {cc.transform.position.z:0.0}) " +
                      $"isGrounded={cc.isGrounded}");
        }
    }
}
