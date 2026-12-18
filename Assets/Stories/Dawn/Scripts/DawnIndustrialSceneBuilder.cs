/**
 * DawnIndustrialSceneBuilder.cs
 * ------------------------------------------------------
 * 《曙光》地图 —— 追加加载沙漠 BSP 场景
 *
 * 坑位记录（教训沉淀）：
 *   1. root.tag = "自定义tag" —— tag 必须在 TagManager 里预定义，否则抛 UnityException
 *      → 构建器在最后一步崩掉。改用组件标记（Marker MonoBehaviour），零配置零风险
 *   2. 导入材质是 Built-in Pipeline：粉色 = shader 不存在（非 Standard 的 Legacy/Particles
 *      shader 在 URP 下缺失）。只换 "Standard" 不够，要把所有非 URP shader 全换，
 *      并迁移贴图属性 _MainTex → _BaseMap（URP/Lit 属性名不同）
 *   3. 构建器任何一步抛异常都会被 SceneManager 的安全包装吞掉 → 玩家不创建
 *      → 输入无人监听 → "卡住"。所以每个有风险的步骤单独 try-catch，
 *      保证"创建玩家+MatchController"永远执行
 */

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngineScene = UnityEngine.SceneManagement.SceneManager;
using Dawn.Core;        // EventBus / OnSceneLoadRequestEvent —— 回合重建的场景请求
using Dawn.Gameplay.FPS;
using Dawn.Scene;

namespace Dawn.Stories.Dawn
{
    /// <summary>
    /// FPS 场景构建完成标记 —— 挂在 [ProceduralScene] 容器上。
    /// SceneManager 看到它就跳过 ApplySpawnToPlayer（冒险模式的玩家查找逻辑不适用 FPS）。
    /// 为什么不用 tag：自定义 tag 未在 TagManager 定义时赋值会抛 UnityException（已踩坑）。
    /// </summary>
    public class DawnBuiltMarker : MonoBehaviour { }

    public static class DawnIndustrialSceneBuilder
    {
        private const string DustScenePath = "Assets/Stories/Dawn/Maps/Dust/Scenes/de_dust.unity";

        // ================================================================
        // 回合制比分暂存（静态 —— MatchController 随场景销毁重建，比分要跨场景传递）
        // 比赛结束（某方夺冠）后清零 —— 下次进《曙光》是全新比赛
        // ================================================================
        private static int _carryHumanWins;
        private static int _carryZombieWins;

        /// <summary>
        /// 回合重建协程 —— 等待 2.5s 让玩家看清回合结果，再重发场景请求（整场景重建）。
        /// 【比分延续】重建前从旧 MatchController 抓比分存入静态暂存 ——
        /// 新场景的 Setup 流程（上面玩家创建步骤）会把暂存注入新实例。
        /// 回合重建时沿用本局加载的地图标识。
        /// </summary>
        private static IEnumerator RoundRebuildEnumerator(string sceneId)
        {
            // 抓旧比分 —— 此时旧场景还没销毁，FindObjectOfType 还能找到
            var old = UnityEngine.Object.FindObjectOfType<BiochemicalMatchBase>();
            if (old != null)
            {
                _carryHumanWins = old.humanRoundWins;
                _carryZombieWins = old.zombieRoundWins;
            }

            yield return new WaitForSeconds(2.5f);
            // 【2026-12-04 用户需求】回合之间不显示"正在进入 XXX"加载过场 ——
            // 结果文字由 RoundResultOverlay 接管并覆盖重建过程
            EventBus.Publish(new OnSceneLoadRequestEvent
            {
                sceneName = sceneId,
                suppressLoadingScreen = true
            });
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Register()
        {
            SceneManager.RegisterProceduralScene(FpsRoomConfig.DustSceneId, BuildMapCoroutine);
            foreach (var map in FpsRoomConfig.Maps)
            {
                var id = map.sceneId;
                if (id == FpsRoomConfig.DustSceneId || !FpsRoomConfig.IsMapAvailable(id)) continue;
                var path = FpsRoomConfig.GoldSrcScenePath(id);
                SceneManager.RegisterProceduralScene(id, root => BuildMapCoroutine(root, id, path));
            }
        }

        private static IEnumerator BuildMapCoroutine(GameObject root)
            => BuildMapCoroutine(root, FpsRoomConfig.DustSceneId, DustScenePath);

        private static IEnumerator BuildMapCoroutine(GameObject root, string sceneId, string additivePath)
        {
            // 【2026-12-02 修"第二回合出现空气墙"】Additive 场景加载后根节点被挪进
            // [ProceduralScene] 容器，但 Unity 侧这个场景仍处于"已加载"状态、回合重建时
            // 容器销毁并不会卸载它。再次 LoadSceneAsync 同名场景 → 加载出第二份几何与
            // 碰撞体，GetSceneByName 返回旧的空实例（roots=0）→ 新实例永远留在场景根部
            // 不被销毁 → 第二回合起几何/碰撞体逐回合叠加 → 重叠 MeshCollider 产生隐形墙
            // （与 P1 事故档案"多块重叠碰撞体"同源）。修法：加载前卸载所有同名已加载实例。
            var staleScene = UnityEngineScene.GetSceneByPath(additivePath);
            while (staleScene.IsValid() && staleScene.isLoaded)
            {
                Debug.LogWarning($"[DawnIndustrialSceneBuilder] 检测到残留地图场景 '{additivePath}' —— 先卸载再重建（防几何/碰撞体叠加）");
                yield return UnityEngineScene.UnloadSceneAsync(staleScene);
                staleScene = UnityEngineScene.GetSceneByPath(additivePath);
            }

            // Additive 直接 allowSceneActivation=true + yield return，
            // 不要用"progress<0.9f 再放行"——那是主场景独占加载的写法，Additive 会死等
            AsyncOperation loadOp;
            try
            {
                loadOp = UnityEngineScene.LoadSceneAsync(additivePath, UnityEngine.SceneManagement.LoadSceneMode.Additive);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[DawnIndustrialSceneBuilder] LoadSceneAsync 抛异常: {ex.Message}");
                yield break;
            }
            if (loadOp == null)
            {
                Debug.LogError($"[DawnIndustrialSceneBuilder] ❌ 场景 '{additivePath}' 加载失败（不在 BuildSettings 或路径错误）");
                yield break;
            }
            loadOp.allowSceneActivation = true;
            yield return loadOp;
            yield return null;   // 等一帧让场景 Awake/Start 跑完

            // ============ 2. 根节点合并到 [ProceduralScene] ============
            var loadedScene = UnityEngineScene.GetSceneByPath(additivePath);
            if (!loadedScene.IsValid())
            {
                Debug.LogError("[DawnIndustrialSceneBuilder] ❌ 场景加载后 Scene 无效");
                yield break;
            }
            // 读取附加场景独立的天空盒，恢复主场景后只应用到本图的玩家相机。
            Material mapSkybox = null;
            if (sceneId != FpsRoomConfig.DustSceneId)
            {
                var previousScene = UnityEngineScene.GetActiveScene();
                if (UnityEngineScene.SetActiveScene(loadedScene))
                {
                    mapSkybox = RenderSettings.skybox;
                    UnityEngineScene.SetActiveScene(previousScene);
                }
            }

            var roots = loadedScene.GetRootGameObjects();
            if (roots.Length == 0)
            {
                // 【2026-12-02 诊断】拿到的是旧的空实例 → 几何会残留在场景根部无法随回合销毁
                Debug.LogError("[DawnIndustrialSceneBuilder] ❌ 加载到的地图场景根节点为 0（疑似残留空实例）—— " +
                               "该份几何不会随回合重建销毁，将导致碰撞体叠加/空气墙");
            }
            foreach (var go in roots) go.transform.SetParent(root.transform, false);
            Debug.Log($"[DawnIndustrialSceneBuilder] {loadedScene.name} Additive 加载成功 —— {roots.Length} 根节点已合并");

            // ============ 3~5. 修复步骤：每步独立防炸，失败只警告不中断 ============
            // Dust 已自带地图碰撞和触发器。
            SafeStep("Shader替换", () =>
            {
                int n = FixBuiltInShaders(root);
                bool isSRP = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
                Debug.Log($"[DawnIndustrialSceneBuilder] Shader 校正: {n} 个材质已调整（当前管线: {(isSRP ? "SRP/URP" : "Built-in")}）");
            });

            // ============ 6. 出生点计算 + 玩家创建：核心步骤，永远执行 ============
            Bounds bounds = new Bounds(Vector3.zero, new Vector3(60f, 10f, 60f));
            SafeStep("Bounds计算", () => bounds = ComputeBounds(root));
            SafeStep("防坠挡墙", () => BuildFallWalls(root, bounds));   // 第一层防掉落
            float topY = bounds.max.y + 1f;

            // 【共性检查：模型尺度】OBJ/3DS 导入单位错误（厘米/米）会把地图放大 100 倍或缩成火柴盒
            // —— bounds 一错，探地/出生/防坠/NavMesh 全错。
            // 超出合理区间先查 ModelImporter 的 globalScale（0.01 / 100）再查别的
            float maxSpan = Mathf.Max(bounds.size.x, bounds.size.z);
            if (maxSpan > 500f || maxSpan < 10f)
                Debug.LogWarning($"[DawnIndustrialSceneBuilder] ⚠ 地图尺寸 {bounds.size.x:0}×{bounds.size.y:0}×{bounds.size.z:0}m " +
                                 "超出合理区间（10~500m）—— 疑似模型缩放错误，检查 ModelImporter globalScale");

            // 【出生点贴地实测 —— 2026-11 根治"地图里看不到队友/敌人"】
            // topY 是地图包围盒最高点（吊塔/钢架顶，可达十几米），直接拿它当出生 Y
            // → BOT 生成在半空 → 一直掉落被 FallGuard 拉回原位 → 无限循环，地面永远看不见。
            // 改为向下射线实测地面高度（多个 XZ 探测取最高命中 = 主甲板面）。
            // 注意：运行时新建的碰撞体必须先 SyncTransforms 才进物理场景，否则射线全打空
            Physics.SyncTransforms();
            float groundY = ProbeGroundY(bounds) + 0.1f;
            // 【2026-11 浮空根因诊断】groundY 是整个出生链的锚，如果偏高（比如 >5m）
            // 说明 ProbeGroundY 射线命中了上层的装饰/钢架/屋顶而非主地面层 —— 后面出生点
            // 和 FallGuard 甲板下方判定全部跟着错
            Debug.Log($"[DawnIndustrialSceneBuilder] 🔑 关键锚点 groundY={groundY:0.0}m " +
                      $"bounds.min.y={bounds.min.y:0.0}m bounds.max.y={bounds.max.y:0.0}m");

            // 暴力诊断：直接从 bounds.top 最高处向下打一根中心射线看看打到什么
            Vector3 diagFrom = new Vector3(bounds.center.x, bounds.max.y + 20f, bounds.center.z);
            Physics.Raycast(diagFrom, Vector3.down, out var diagHit, bounds.size.y + 40f,
                ~LayerMask.GetMask("MinimapHidden"));
            Debug.Log($"[DawnIndustrialSceneBuilder] 🔍 中心射线诊断: from={diagFrom} " +
                      $"→ hit={(diagHit.collider != null ? diagHit.collider.name + " y=" + diagHit.point.y.ToString("0.0") : "NOTHING (无碰撞体!)")}");

            // 【NavMesh 运行时烘焙 —— 高智商 BOT 寻路地基（P1）】
            // 时序铁律：全部世界几何碰撞体（含刚建的防坠挡墙）就位之后、
            // 玩家/佣兵出生之前烘焙 —— BOT 出生 Warp 才能贴到网面。
            // 烘焙失败不中断构建（MapNavMeshBaker 内部置 IsReady=false，BOT 降级直线移动）
            SafeStep("NavMesh 烘焙", () => groundY = MapNavMeshBaker.Bake(root, groundY, sceneId != FpsRoomConfig.DustSceneId) ?? groundY);

            // 【2026-11 卡顿优化】僵尸/母体模型预热 —— 把 Resources.Load（磁盘+贴图上传）
            // 挪到加载阶段，避免"第一只僵尸出生""母体变异"瞬间掉帧
            // 【2026-12-05 对象池】模型骨架预实例化进池（6 普通 + 2 母体）——
            // 把首批感染的 Instantiate 成本挪到加载阶段；运行时死亡/进化会持续归还复用。
            // 回合内重建不显示加载遮罩（结果层覆盖），此时只做资源预热、不批量实例化，
            // 避免在可见画面下集中生成 8 具骨架造成掉帧。
            bool roundRebuild = _carryHumanWins > 0 || _carryZombieWins > 0;
            SafeStep("僵尸模型预热", () =>
            {
                if (roundRebuild) ZombieEnemy.Prewarm();
                else ZombieEnemy.PrewarmBodyPool(6, 2);
                // 补给箱木箱模型/识别材质同样提前加载（否则首箱生成时 Resources.Load 卡一下）
                global::Dawn.Gameplay.FPS.ZSupplyCrate.Prewarm();
            });

            // 【生化Z】跳跃点预计算 —— 烘焙后扫描"低墙/平台边缘"，僵尸卡死时走点翻越（v1.1 §3.2）
            SafeStep("生化Z 跳跃点扫描", () => global::Dawn.Gameplay.FPS.BioZClimbPointScanner.Scan(bounds, groundY));

            // 【2026-11 修"出生在进不去的封闭房间"·根治】
            // 旧做法是"随机撒点 → 逐个否决"，否决失败时 ValidateSpawnPoint 会退回原位，
            // 于是密室点位又活过来（实测主岛统计还因为顶点不共享而失效，1635 个三角只认出 4 个岛）。
            // 现在改为**直接从 NavMesh 主连通岛采样**出生点：密室是孤岛，压根不在候选集里。
            // 采样不可用（NavMesh 未就绪/主岛被切碎）时才退回旧的随机散布。
            var mercSpawns = MapNavMeshBaker.GetMainIslandSpawnPoints(8, groundY, 9f)
                             ?? ComputeMercSpawns(bounds, groundY);
            var zombieSpawns = MapNavMeshBaker.GetMainIslandSpawnPoints(6, groundY, 7f)
                               ?? ComputeZombieSpawns(bounds, groundY);
            var crateSpawns = ComputeCrateSpawns(bounds, groundY);

            // 【2026-11 修"出生在物体里/到不了的地方"】佣兵出生点逐个验证：
            // NavMesh 吸附（排除钢架顶/屋顶夹层等"最高面"点位）+ 站立胶囊净空体检，
            // 不合格螺旋搜索最近合法点 —— 保证玩家/佣兵出生在"能进能出"的正常地面
            // GoldSrc 的原始标记只作为候选，最终位置仍必须通过主岛、贴地和净空校验。
            float playerYaw = 0f;
            if (sceneId != FpsRoomConfig.DustSceneId)
            {
                var originalSpawns = root.GetComponentsInChildren<Transform>(true);
                foreach (var marker in originalSpawns)
                {
                    if (marker.parent == null || marker.parent.name != "GoldSrcSpawns") continue;
                    if (!MapNavMeshBaker.TryValidateSpawnPoint(marker.position, groundY, out var valid)) continue;
                    // 拒绝被重定位到远处的标记；其朝向在新位置不再可信。
                    var offset = valid - marker.position;
                    if (offset.x * offset.x + offset.z * offset.z > 2.25f) continue;
                    mercSpawns[0] = valid;
                    playerYaw = marker.eulerAngles.y;
                    break;
                }
                for (int i = 0; i < mercSpawns.Length; i++)
                {
                    if (!MapNavMeshBaker.TryValidateSpawnPoint(mercSpawns[i], groundY, out var valid))
                    {
                        Debug.LogError($"[DawnIndustrialSceneBuilder] {sceneId} 无可用的主连通区出生点，取消生成玩家。");
                        yield break;
                    }
                    mercSpawns[i] = valid;
                }
            }
            else
            {
                for (int i = 0; i < mercSpawns.Length; i++)
                    mercSpawns[i] = MapNavMeshBaker.ValidateSpawnPoint(mercSpawns[i], groundY);
            }

            // 玩家 + MatchController —— 整个构建器最重要的输出，单独防炸
            bool playerCreated = false;
            FpsPlayerController prewarmPlayer = null;
            SafeStep("玩家+MatchController创建", () =>
            {
                var player = DawnShipSceneBuilder.CreateFpsPlayer(root, mercSpawns[0], playerYaw, groundY);
                prewarmPlayer = player;
                if (mapSkybox != null)
                {
                    var view = player.GetComponentInChildren<Camera>(true);
                    if (view != null)
                    {
                        view.clearFlags = CameraClearFlags.Skybox;
                        view.gameObject.AddComponent<Skybox>().material = mapSkybox;
                    }
                }

                // 【2026-11 注入主地面层高度】玩家出生审计用它做"站在屋顶/通风口顶"的兜底纠偏 ——
                // 出生点统计万一再偏差，控制器仍会把玩家拉回主地面层（保证绝不浮空）
                player.groundY = groundY;

                // 【出生漂浮自检】玩家最终 Y 必须贴近 groundY，否则就是站在了屋顶/通风口顶
                float playerY = player.transform.position.y;
                if (Mathf.Abs(playerY - groundY) > 2f)
                    Debug.LogWarning($"[出生自检] ⚠️ 玩家 y={playerY:0.0} 与主地面 groundY={groundY:0.0} 相差 " +
                                     $"{Mathf.Abs(playerY - groundY):0.0}m —— 出生点不在主地面层！");
                else
                    Debug.Log($"[出生自检] ✅ 玩家 y={playerY:0.0} ≈ 主地面 groundY={groundY:0.0}");

                // 第二层防掉落：兜住挡墙拦不住的内部空隙（拉回最近安全点）
                player.gameObject.AddComponent<FallGuard>().Init(bounds, groundY);

                // 【2026-12-03 模式工厂】按房间界面选的模式创建 MatchController
                // （生化Z=BiochemicalZMatch / 终结者=BiochemicalTerminatorMatch）
                var match = BiochemicalMatchBase.Create(FpsRoomConfig.CurrentMode, root.transform);
                // 配置入口（代码侧）：字段初始化值即默认值，需要改对战时序/BOT数量/档案标识
                // 就在这里覆盖，例如 match.aiCount = 4; match.botProfileId = "dawn_hard";

                // 【回合制】场景重建回调 —— 回合结束（一方达成胜利条件）后：
                // MatchController 触发 OnRoundEnded → FpsGameplayMode 收到 → 等待后重发
                // 沙漠场景请求 → SceneManager 整体重跑本构建器
                // （"回到《曙光》游戏开头"：玩家/BOT/僵尸/比分 HUD 全部重新生成，
                //   比分 humanRoundWins/zombieRoundWins 挂在 MatchController 新实例上，
                //   所以新回合创建时要把上回合比分带过去 —— 见下）
                match.Setup(player, mercSpawns, crateSpawns, bounds, groundY, () => RoundRebuildEnumerator(sceneId));

                // 【2026-11 房间配置】应用房间界面选的地图/赛制/回合时间/BOT 数量/难度
                // （必须在 Setup 之后 —— Setup 会从 Settings 写入默认回合数，这里再覆盖）
                match.ApplyRoomSettings(
                    FpsRoomConfig.Rounds,
                    FpsRoomConfig.WarmupDuration,
                    FpsRoomConfig.BattleDuration,
                    FpsRoomConfig.AiCount,
                    FpsRoomConfig.MotherCount,
                    FpsRoomConfig.ProfileId);

                // 【比分跨回合延续】新场景的 MatchController 是全新实例 ——
                // 把上一局比分（静态暂存）注入，比分板才不会每回合清零
                if (_carryHumanWins > 0 || _carryZombieWins > 0)
                {
                    match.RestoreSeriesState(_carryHumanWins, _carryZombieWins,
                        _carryHumanWins + _carryZombieWins + 1);
                }
                // 夺冠回调 —— 清静态比分暂存，下次进《曙光》全新比赛
                BiochemicalMatchBase.OnSeriesOver = () =>
                {
                    _carryHumanWins = 0;
                    _carryZombieWins = 0;
                };
                player.BindMatch(match);
                match.StartMatch();
                playerCreated = true;
            });

            if (!playerCreated)
            {
                Debug.LogError("[DawnIndustrialSceneBuilder] ❌ 玩家创建失败 —— 本次无法进行对战，请把上方'XX步骤失败'日志发给开发者");
            }

            // 【2026-12-06 卡顿优化】战斗资源首次渲染预热 —— 玩家/相机就位后、加载遮罩仍在时执行。
            // 把"买枪那一帧才加载/首渲染""感染爆发那一帧才渲染僵尸/建粒子/建音源"的开销提前。
            if (playerCreated)
            {
                yield return CombatPrewarmRoutine(prewarmPlayer);
            }

            // ============ 7. SceneBootstrap + 完成标记 ============
            SafeStep("SceneBootstrap", () =>
            {
                var bootGo = new GameObject("SceneBootstrap");
                bootGo.transform.SetParent(root.transform, false);
                var boot = bootGo.AddComponent<SceneBootstrap>();
                boot.sceneId = sceneId;
                boot.InitializeScene();
            });

            // 完成标记：SceneManager 据此跳过 ApplySpawnToPlayer（组件方案，不用 tag）
            root.AddComponent<DawnBuiltMarker>();

            Debug.Log($"[DawnIndustrialSceneBuilder] ✅ 构建完成 —— 玩家就位={playerCreated}, " +
                      $"佣兵×{mercSpawns.Length}, 僵尸×{zombieSpawns.Length}, Z箱×{crateSpawns.Length}, " +
                      $"地图 {bounds.size.x:F0}×{bounds.size.z:F0}m");
        }

        /// <summary>
        /// 防炸步骤执行器 —— 单步失败只打日志，绝不让异常往上跑炸掉整个构建器。
        /// 这是本次修复的核心：之前任何一步抛异常 → 后续步骤（含玩家创建）全部被跳过
        /// </summary>
        private static void SafeStep(string stepName, System.Action step)
        {
            try { step(); }
            catch (System.Exception ex)
            {
                Debug.LogError($"[DawnIndustrialSceneBuilder] '{stepName}' 步骤失败（已跳过继续构建）: {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>
        /// 【2026-12-06 卡顿优化】战斗资源首次渲染预热 —— 必须在玩家/相机就位之后、
        /// 加载遮罩（首局）或回合结算黑幕（回合重建）仍覆盖屏幕时执行。
        /// 各步骤内部自带容错，单项失败不影响场景构建与对战。
        /// </summary>
        private static IEnumerator CombatPrewarmRoutine(FpsPlayerController player)
        {
            Camera cam = Camera.main;
            if (cam == null || player == null) yield break;

            // 预热展示位：镜头正前方（被遮罩挡住，玩家看不到；只要在视锥内能被渲染即可）
            Vector3 viewPos = cam.transform.position + cam.transform.rotation * new Vector3(0f, -0.2f, 2.6f);
            Quaternion viewRot = Quaternion.LookRotation(-cam.transform.forward, Vector3.up);   // 模型正面朝镜头

            // 1) 未装配过的 4 把主武器 + 投掷物世界模型 + 狙击镜贴图
            yield return FpsPlayerController.PrewarmPrimaryViewmodelsRoutine(cam);
            // 2) 已装配但从未显示过的手枪/刀/投掷 viewmodel
            yield return player.PrewarmBuiltViewmodelsRoutine();
            // 3) 僵尸模型首渲染 + Animator 首次绑定 + 血条材质
            yield return ZombieEnemy.PrewarmRenderRoutine(viewPos, viewRot);
            // 4) 血雾/火焰粒子系统（ParticleSystem 创建 + Shader + 程序化贴图）
            yield return ZombieFx.PrewarmRoutine(viewPos);
            // 5) 伤害飘字 TextMesh + 字体图集
            yield return FpsDamagePopup.PrewarmRoutine(viewPos + Vector3.up * 0.5f);

            // 6) 局内"首次打开才建 UI"的面板（不暂停、不动光标、不置 IsOpen）
            yield return BioZLoadoutPanel.PrewarmRoutine(player);
            yield return BioZSkillHub.PrewarmRoutine(player.Progression);
            if (global::Dawn.UI.UIManager.Instance != null)
                yield return global::Dawn.UI.UIManager.Instance.PrewarmHudPanelRoutine<FpsScoreboardPanel>();

            Debug.Log("[DawnIndustrialSceneBuilder] ✅ 战斗资源预热完成（武器/僵尸/特效/UI 首次渲染已提前到加载期）");
        }

        // ================================================================
        // 材质修复 —— 按当前渲染管线校正 shader + 贴图属性迁移
        // ================================================================
        private static int FixBuiltInShaders(GameObject root)
        {
            // ===== 关键：按「当前实际生效的渲染管线」选 shader，不能硬编码 URP =====
            // 本工程 GraphicsSettings.m_CustomRenderPipeline 为 0、QualitySettings 无 URP asset，
            // 实际跑的是 Built-in 管线（URP 包已装但未启用）。在 Built-in 下把材质换成 URP/Lit
            // 会直接渲染成粉红 —— 这正是 Dawn 地图一直粉红、越修越粉的根本原因。
            bool isSRP = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;

            Shader target = null;
            if (isSRP)
            {
                // SRP 管线（URP/HDRP）：用 URP/Lit，多级后备（Shader.Find 可能返回 null）
                target = Shader.Find("Universal Render Pipeline/Lit");
                if (target == null) target = Shader.Find("Universal Render Pipeline/Simple Lit");
                if (target == null)
                {
                    foreach (var s in Resources.FindObjectsOfTypeAll<Shader>())
                    {
                        if (s != null && s.name == "Universal Render Pipeline/Lit") { target = s; break; }
                    }
                }
            }
            else
            {
                // Built-in 管线：用 Standard（与本工程 NightShift 等已正常显示的材质保持一致）
                target = Shader.Find("Standard");
                if (target == null)
                {
                    foreach (var s in Resources.FindObjectsOfTypeAll<Shader>())
                    {
                        if (s != null && s.name == "Standard") { target = s; break; }
                    }
                }
            }
            if (target == null)
            {
                Debug.LogWarning($"[DawnIndustrialSceneBuilder] 找不到目标 shader（isSRP={isSRP}）—— 保留原 shader");
                return 0;
            }

            int fixedCount = 0;
            var seen = new HashSet<Material>();   // 材质是共享实例，同一个别重复处理
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                if (mats == null) continue;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (mat == null || seen.Contains(mat)) continue;
                    seen.Add(mat);

                    // 换 shader 时单材质 try-catch —— 一个坏材质不能炸掉整个替换流程
                    try
                    {
                        var cur = mat.shader;
                        bool broken = cur == null || string.IsNullOrEmpty(cur.name) || cur.name.Contains("Error");
                        bool mismatched = false;
                        if (!broken)
                        {
                            // 管线与材质 shader 不匹配才需要换（例如 Built-in 下挂着 URP shader，或反之）
                            if (isSRP) mismatched = !cur.name.StartsWith("Universal Render Pipeline");
                            else mismatched = cur.name.StartsWith("Universal Render Pipeline");
                        }
                        if (!broken && !mismatched) continue;   // 已经是对的，不要动

                        // 双向属性迁移：目标是 URP 取 Built-in 字段，目标是 Built-in 取 URP 字段
                        // 注意：HasProperty 必须用 Material.HasProperty（Shader 类没有此方法，已踩坑）
                        Texture mainTex = null;
                        Color col = Color.white;
                        float gloss = 0.5f;
                        if (mat.HasProperty("_MainTex")) { var t = mat.GetTexture("_MainTex"); if (t != null) mainTex = t; }
                        if (mat.HasProperty("_BaseMap")) { var t = mat.GetTexture("_BaseMap"); if (t != null) mainTex = t; }
                        if (mat.HasProperty("_Color")) col = mat.GetColor("_Color");
                        else if (mat.HasProperty("_BaseColor")) col = mat.GetColor("_BaseColor");
                        if (mat.HasProperty("_Glossiness")) gloss = mat.GetFloat("_Glossiness");
                        else if (mat.HasProperty("_Smoothness")) gloss = mat.GetFloat("_Smoothness");

                        mat.shader = target;

                        if (isSRP)
                        {
                            if (mainTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", gloss);
                        }
                        else
                        {
                            if (mainTex != null && mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", mainTex);
                            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
                            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", gloss);
                        }
                        fixedCount++;
                        changed = true;
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning($"[DawnIndustrialSceneBuilder] 材质 '{mat.name}' 替换失败，跳过: {ex.Message}");
                    }
                }
                if (changed) r.sharedMaterials = mats;   // 触发 Renderer 刷新
            }
            return fixedCount;
        }

        /// <summary>
        /// 第一层防掉落 —— 四面隐形挡墙 + 底部接底板（纯 BoxCollider，零渲染）。
        /// 挡墙拦"走出边界"，
        /// 接底板接住"从空隙漏下去"的（FallGuard 组件是第三层：拉回安全点）。
        /// 挡墙竖直覆盖整个 Bounds 再加高（宁高不漏 —— 高墙反正不可见）
        /// </summary>
        private static void BuildFallWalls(GameObject root, Bounds b)
        {
            float thickness = 0.5f;
            float height = b.size.y + 20f;
            float yCenter = (b.min.y + b.max.y) * 0.5f;

            MakeWall(root, "FallWall_North",
                new Vector3(b.center.x, yCenter, b.min.z - thickness * 0.5f),
                new Vector3(b.size.x + thickness * 2f, height, thickness));
            MakeWall(root, "FallWall_South",
                new Vector3(b.center.x, yCenter, b.max.z + thickness * 0.5f),
                new Vector3(b.size.x + thickness * 2f, height, thickness));
            MakeWall(root, "FallWall_West",
                new Vector3(b.min.x - thickness * 0.5f, yCenter, b.center.z),
                new Vector3(thickness, height, b.size.z + thickness * 2f));
            MakeWall(root, "FallWall_East",
                new Vector3(b.max.x + thickness * 0.5f, yCenter, b.center.z),
                new Vector3(thickness, height, b.size.z + thickness * 2f));

            // 接底板 —— 内部空隙掉落先触板（放 bounds 底下 5m，正常行走永远碰不到）
            MakeWall(root, "FallFloor",
                new Vector3(b.center.x, b.min.y - 5f, b.center.z),
                new Vector3(b.size.x + thickness * 4f, 1f, b.size.z + thickness * 4f));

            Debug.Log($"[DawnIndustrialSceneBuilder] 防坠挡墙 ×4 + 接底板 已就位（bounds {b.size.x:0}×{b.size.z:0}m）");
        }

        /// <summary>建一个纯 BoxCollider 墙体（无 Renderer = 隐形且零渲染开销）</summary>
        private static void MakeWall(GameObject root, string name, Vector3 center, Vector3 size)
        {
            var wall = new GameObject(name);
            wall.transform.SetParent(root.transform, false);
            wall.transform.position = center;
            var col = wall.AddComponent<BoxCollider>();
            col.size = size;
            // 【2026-11 修"全出生在接底板"】防坠墙/接底板挂 MinimapHidden 层：
            // 该层已被 NavMesh 烘焙、ProbeGroundY、ScatterSpawns 三处射线/烘焙 mask 排除 ——
            // 否则接底板一整块 9 根探地射线全命中，众数 bin 直选板顶 → groundY 错锚板顶，
            // 出生点全"合法"落在隐形板上（画面=全员站在地图下方的灰雾上）。
            // 物理碰撞不受层影响：玩家照样被墙拦、漏下去照样被板接住
            wall.layer = LayerMask.NameToLayer("MinimapHidden");
        }

        private static Bounds ComputeBounds(GameObject root)
        {
            var r = root.GetComponentsInChildren<Renderer>(true);
            if (r.Length == 0) return new Bounds(Vector3.zero, new Vector3(60f, 10f, 60f));
            // 【共性检查】排除天空穹顶/海面网格 —— 部分导入地图会带这类巨型装饰。
            // 穹顶/海面是几百米级的巨型网格：进 Bounds → 防坠墙建到几百米外（拦不住真实边缘）、
            // ProbeGroundY 探针起点被抬高、FallGuard 拉回范围全错 —— 整条出生/防坠链路失效
            Bounds b = default;
            bool has = false;
            foreach (var rr in r)
            {
                if (IsSkyOrWater(rr)) continue;
                if (!has) { b = rr.bounds; has = true; }
                else b.Encapsulate(rr.bounds);
            }
            if (!has) return new Bounds(Vector3.zero, new Vector3(60f, 10f, 60f));
            return b;
        }

        /// <summary>
        /// 天空/海面网格判定 —— **全部**材质（或主贴图）名含 sky/water 才算。
        /// 覆盖 CF 素材命名习惯：sky.bmp / boat_boatblendsky / boat_water_* / materials_skybox_*。
        /// 用"全部"而不是"任意"：OBJ 地图整张图只有 1 个 MeshRenderer（多 submesh），
        /// 只要其中一个材质叫 water 就把整张图从 Bounds/碰撞里剔掉 = 地图消失。
        /// 单独的天空或海面网格不计入地图包围盒。
        /// </summary>
        private static bool IsSkyOrWater(Renderer r)
        {
            var mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0) return false;
            bool any = false;
            foreach (var m in mats)
            {
                if (m == null) continue;
                any = true;
                string mn = m.name.ToLowerInvariant();
                if (mn.Contains("sky") || mn.Contains("water")) continue;
                var tex = m.mainTexture;
                if (tex != null)
                {
                    string tn = tex.name.ToLowerInvariant();
                    if (tn.Contains("sky") || tn.Contains("water")) continue;
                }
                return false;   // 有任何一个材质不是天空/海水 → 不是纯天空网格
            }
            return any;
        }

        /// <summary>
        /// 主地面层高度 —— 5×5 向下探针，**每根射线取最低的朝上面，再取中位数**。
        ///
       /// 正确解法：**每根射线取它命中的最低朝上面**（= 该 XZ 列的实体地面；上层甲板/钢架/
        /// 管道顶都在它之上，天然被排除），再对所有射线取**中位数**。
        /// 中位数对"个别列地面缺失（落空 / 法线朝下）导致取到地下管顶"这类离群值免疫。
        /// </summary>
        private static float ProbeGroundY(Bounds b)
        {
            int N = 5;        // 5×5=25 根探针
            float fromY = b.max.y + 12f;
            float rayLen = fromY - b.min.y + 5f;
            int mask = ~LayerMask.GetMask("MinimapHidden");

            var lowestPerRay = new System.Collections.Generic.List<float>(N * N);

            for (int ix = 0; ix < N; ix++)
                for (int iz = 0; iz < N; iz++)
                {
                    Vector3 from = new Vector3(
                        b.min.x + b.size.x * (ix + 0.5f) / N, fromY,
                        b.min.z + b.size.z * (iz + 0.5f) / N);

                    // RaycastAll：全量命中（RaycastNonAlloc 会静默截断，丢掉最深的地板命中）
                    var hits = Physics.RaycastAll(from, Vector3.down, rayLen, mask,
                        QueryTriggerInteraction.Ignore);
                    var list = new System.Collections.Generic.List<float>(hits.Length);
                    foreach (var h in hits)
                        if (h.normal.y > 0.7f) list.Add(h.point.y);
                    // 【关键】每根射线取**最低**的朝上面 —— 即该 XZ 列的实体地面。
                    // 上层甲板 / 钢架 / 管道通风口顶都在它之上，天然被排除。
                    if (list.Count > 0)
                    {
                        float lo = list[0];
                        for (int k = 1; k < list.Count; k++) if (list[k] < lo) lo = list[k];
                        lowestPerRay.Add(lo);
                    }
                }

            if (lowestPerRay.Count < 3) return b.min.y + 0.5f;

            // ---- 每射线最低命中取中位数（见下方历史注释）----
            lowestPerRay.Sort();
            float bestY = lowestPerRay[lowestPerRay.Count / 2];

            Debug.Log($"[ProbeGroundY] 探针={N * N} 有效射线={lowestPerRay.Count} " +
                      $"groundY={bestY:0.0}（每射线最低命中中位数）" +
                      $" 每列最低值=[{string.Join(",", lowestPerRay)}]");

            // 【出生漂浮自检】groundY 若贴近包围盒顶面 = 选中了屋顶/结构顶而非主地板
            if (bestY > b.max.y - 2f)
                Debug.LogWarning($"[ProbeGroundY] ⚠️ groundY={bestY:0.0} 贴近包围盒顶 {b.max.y:0.0} —— " +
                                 "疑似选中屋顶/结构顶而非主地板，出生点将浮空，请把此行反馈给开发者");

            return bestY;
        }

        /// <summary>
        /// 全图随机散布出生点 —— 每个候选点过三道合法性检查（用户反馈"不能出生在房顶"）：
        ///   1. 向下射线命中朝上面（斜面/墙侧不能站）
        ///   2. 命中面在"主地面层" ±1.5m 内 —— 屋顶/钢架顶/集装箱顶直接排除
        ///   3. NavMesh 采样可达 —— 烘焙就绪时不在可走网面上的点（墙缝/封闭空间）排除
        /// 点间最小间距 4m；凑不够时放宽间距继续，保证数量且绝不返回非法位置。
        /// </summary>
        private static Vector3[] ScatterSpawns(Bounds b, float groundY, int count)
        {
            var pts = new System.Collections.Generic.List<Vector3>(count);
            int guard = 0;
            while (pts.Count < count && guard++ < count * 40)
            {
                // 80% 内缩范围 —— 不贴防坠墙，避开边缘死角
                Vector3 cand = b.center + new Vector3(
                    Random.Range(-0.4f, 0.4f) * b.size.x, 0f,
                    Random.Range(-0.4f, 0.4f) * b.size.z);
                if (TryValidateSpawn(cand, groundY, out var valid))
                {
                    bool tooClose = false;
                    foreach (var p in pts)
                        if (Vector3.Distance(p, valid) < 4f) { tooClose = true; break; }
                    if (!tooClose) pts.Add(valid);
                }
            }
            guard = 0;
            while (pts.Count < count && guard++ < 200)   // 兜底：放宽间距（仍保证合法）
                if (TryValidateSpawn(b.center + new Vector3(Random.Range(-10f, 10f), 0f, Random.Range(-10f, 10f)),
                        groundY, out var v))
                    pts.Add(v);
            // 最终保底：一个合法点都没有（NavMesh 全灭/几何异常）→ 地图中心硬打一根射线，
            // 保证调用方永远拿到 ≥1 个点，绝不因空数组炸掉玩家/佣兵创建
            if (pts.Count == 0)
            {
                Vector3 fallback = new Vector3(b.center.x, groundY, b.center.z);
                // 【2026-11 修"出生漂浮"】旧版只取射线第一个命中 → 可能是屋顶/通风口顶
                // （就会生在 10m 高的通风口上 = 漂浮）。改为在"离 groundY 最近"的朝上面上取点
                var fHits = Physics.RaycastAll(fallback + Vector3.up * 25f, Vector3.down, 60f,
                    ~LayerMask.GetMask("MinimapHidden"), QueryTriggerInteraction.Ignore);
                float bestY = float.NaN, bestDelta = float.MaxValue;
                foreach (var h in fHits)
                {
                    if (h.normal.y < 0.7f) continue;
                    float d = Mathf.Abs(h.point.y - groundY);
                    if (d > 2.5f) continue;
                    if (d < bestDelta) { bestDelta = d; bestY = h.point.y; }
                }
                if (!float.IsNaN(bestY)) fallback = new Vector3(fallback.x, bestY + 0.1f, fallback.z);
                pts.Add(fallback);
                Debug.LogWarning($"[ScatterSpawns] 无合法散布点 —— 保底使用地图中心 {fallback}");
            }
            return pts.ToArray();
        }

        private static bool TryValidateSpawn(Vector3 cand, float groundY, out Vector3 valid)
        {
            valid = default;
            // 从候选点上方足够高处向下探地面（起点保证高于任何屋顶）
            float fromY = Mathf.Max(cand.y, groundY) + 25f;
            int mask = ~LayerMask.GetMask("MinimapHidden");

            // 【2026-11 修"出生漂浮"】旧版用 Physics.Raycast 只取**第一个**命中：
            // 起点在屋顶之上时，第一个命中是屋顶/通风口顶面（normal.y=1 但高度不对）
            // → |hit.y - groundY|>1.5 直接否决 → 候选点被白白浪费，
            //   哪怕它正下方 20m 处的**真实地面完全合法**。
            // 改为 RaycastAll 取全量命中，在"离 groundY 最近"的那一层上选点。
            var hits = Physics.RaycastAll(new Vector3(cand.x, fromY, cand.z), Vector3.down,
                60f, mask, QueryTriggerInteraction.Ignore);

            float bestY = float.NaN;
            float bestDelta = float.MaxValue;
            foreach (var h in hits)
            {
                if (h.normal.y < 0.7f) continue;                          // 斜面/墙侧
                float delta = Mathf.Abs(h.point.y - groundY);
                // 容差 2.5m —— 与 ProbeGroundY 的同层判定一致（地面微倾斜 + 网格分段）。
                // 实测真地面命中分布在 0.1~3.2（groundY=2.1），上层甲板在 6.0 以上（|Δ|=3.9 被排除）
                if (delta > 2.5f) continue;                               // 非主地面层（屋顶/通风口顶）
                if (delta < bestDelta) { bestDelta = delta; bestY = h.point.y; }
            }
            if (float.IsNaN(bestY)) return false;                         // 该列没有主地面层

            Vector3 stand = new Vector3(cand.x, bestY + 0.1f, cand.z);
            if (MapNavMeshBaker.IsReady && !BotPerception.SampleNavPoint(stand, out stand))
                return false;                                             // NavMesh 不可达（封闭空间/墙缝）
            valid = stand;
            return true;
        }

        /// <summary>佣兵出生点 —— 全图随机散布 8 个合法地面点（旧版固定 3 点且可能上房顶）</summary>
        private static Vector3[] ComputeMercSpawns(Bounds b, float safeY)
            => ScatterSpawns(b, safeY, 8);

        /// <summary>僵尸出生点 —— 同样全图散布 6 个（旧版全挤东侧）</summary>
        private static Vector3[] ComputeZombieSpawns(Bounds b, float safeY)
            => ScatterSpawns(b, safeY, 6);

        /// <summary>
        /// 补给箱刷点 —— 【2026-12-05 修"箱子漂浮在空中"】优先取 NavMesh 主岛上的可行走点
        /// （保证落在地面而不是俯视包围盒里的半空/集装箱顶）；不足时用向下射线兜底。
        /// </summary>
        private static Vector3[] ComputeCrateSpawns(Bounds b, float safeY)
        {
            const int Count = 3;
            var pts = new Vector3[Count];
            int filled = 0;

            var nav = MapNavMeshBaker.GetMainIslandSpawnPoints(Count, safeY, 9f);
            if (nav != null)
            {
                for (int i = 0; i < nav.Length && filled < Count; i++)
                    pts[filled++] = nav[i];
            }

            int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
            while (filled < Count)
            {
                Vector3 p = new Vector3(
                    b.center.x + Random.Range(-b.size.x * 0.25f, b.size.x * 0.25f),
                    safeY + 5f,
                    b.center.z + Random.Range(-b.size.z * 0.25f, b.size.z * 0.25f));
                // 向下找真实地面；找不到就退回主地面高度
                if (Physics.Raycast(p, Vector3.down, out var hit, 60f, mask, QueryTriggerInteraction.Ignore))
                    p = hit.point;
                else
                    p.y = safeY;
                pts[filled++] = p;
            }
            return pts;
        }
    }
}
