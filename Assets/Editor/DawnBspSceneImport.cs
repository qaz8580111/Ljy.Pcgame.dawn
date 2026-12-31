#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Batch entry points: DawnBspSceneImport.Import / DawnBspSceneImport.Verify -dawnBspId <id>
public static class DawnBspSceneImport
{
    private const string Maps = "Assets/Stories/Dawn/Maps/GoldSrc";
    private const string Generated = "_DawnBspGenerated";
    private const string SpawnRoot = "GoldSrcSpawns";
    private const string ManifestFile = "unity-manifest.json";
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly string[] SkySlots = { "_RightTex", "_LeftTex", "_UpTex", "_DownTex", "_FrontTex", "_BackTex" };

    [Serializable] private sealed class MapData
    {
        public string id, displayName;
        public string[] sky, notes;
        public MeshData[] meshes;
        public SpawnData[] spawns;
        public AudioData[] audio;
        public LadderData[] ladders;
    }

    [Serializable] private sealed class MeshData
    {
        public string name, texture, lightmap;
        public float[] vertices, uv, uv2, colors;
        public int[] triangles;
        public bool collider, render;
    }

    [Serializable] private sealed class LadderData { public int model; public float[] center, size; }
    [Serializable] private sealed class SpawnData { public string name; public float x, y, z, yaw; }
    [Serializable] private sealed class AudioData { public string name, file; public float x, y, z; }
    [Serializable] private sealed class AssetEntry { public string path, guid; public bool sceneDependency; }
    [Serializable] private sealed class PackageManifest
    {
        public string id, displayName, scenePath, sceneGuid, skyboxPath;
        public int renderers, colliders, wallBoxes, visibleWallTriangles, spawns, audioSources;
        public AssetEntry[] assets;
    }

    private const string WallRoot = "GoldSrcSolidWalls";
    private const float WallDepth = 0.04f;
    // 从源墙面向实体内侧微量缩进，避免共面射线误擦墙盒端面；后沿保持不变。
    private const float WallFrontInset = 0.00001f;
    private const float WallBoxDepth = WallDepth - WallFrontInset;
    private const float PlaneTolerance = 0.00015f;
    private static readonly string[] BatchIds = { "zm_assault_2014_beta", "zm_italy_v3", "zm_zod_dust" };

    // 逐图进入真实 Play 对局；不用改正式场景清单或房间地图池。
    // 只在三张地图完成 Play 门控后执行，把已验收场景加入构建清单。
    public static void InstallVerifiedScenes()
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        scenes.RemoveAll(scene => scene == null || string.IsNullOrEmpty(scene.path) ||
            AssetDatabase.LoadAssetAtPath<SceneAsset>(scene.path) == null);
        foreach (var map in Dawn.Gameplay.FPS.FpsRoomConfig.Maps)
        {
            var path = $"{Maps}/{map.sceneId}/{map.sceneId}.unity";
            Require(AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null, "找不到已验收场景: " + path);
            int index = scenes.FindIndex(scene => scene.path == path);
            var entry = new EditorBuildSettingsScene(path, true);
            if (index < 0) scenes.Add(entry);
            else scenes[index] = entry;
        }
        EditorBuildSettings.scenes = scenes.ToArray();
        AssetDatabase.SaveAssets();
    }

    public static void PlayAudit()
    {
        var id = ReadId(true);
        EditorSceneManager.OpenScene("Assets/Scenes/Boot.unity", OpenSceneMode.Single);
        SessionState.SetString("DawnBspPlayAudit", id);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void BindPlayAudit()
    {
        if (string.IsNullOrEmpty(SessionState.GetString("DawnBspPlayAudit", ""))) return;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            var id = SessionState.GetString("DawnBspPlayAudit", "");
            SessionState.EraseString("DawnBspPlayAudit");
            var path = $"{Maps}/{id}/{id}.unity";
            Require(SceneUtility.GetBuildIndexByScenePath(path) >= 0, "候选场景未加入 Build Settings: " + path);
            Dawn.Gameplay.FPS.FpsRoomConfig.AddBots = true;
            Dawn.Gameplay.FPS.FpsRoomConfig.RoundIndex = 1;
            var start = EditorApplication.timeSinceStartup;
            Dawn.Gameplay.FPS.BiochemicalMatchBase first = null;
            int firstColliders = 0;
            bool requested = false;
            Dawn.Gameplay.FPS.BiochemicalMatchBase sampledMatch = null;
            float sampleAt = 0f;
            var botStarts = new Dictionary<string, Vector3>();
            void Tick()
            {
                try
                {
                    if (EditorApplication.timeSinceStartup - start > 100) throw new TimeoutException("Play 验收超时");
                    var manager = Dawn.Scene.SceneManager.Instance;
                    if (!requested) { requested = true; manager.LoadScene(id); return; }
                    if (manager.IsLoading) return;
                    var marker = UnityEngine.Object.FindObjectOfType<Dawn.Stories.Dawn.DawnBuiltMarker>();
                    if (!ReferenceEquals(first, null) && first != null && marker != null && marker.GetComponentInChildren<Dawn.Gameplay.FPS.BiochemicalMatchBase>() == first) return;
                    Require(marker != null, "Play 对局未完成构建，请检查出生与 NavMesh 日志: " + id);
                    var player = marker.GetComponentInChildren<Dawn.Gameplay.FPS.FpsPlayerController>();
                    Require(player != null, "Play 未生成玩家: " + id);
                    var match = marker.GetComponentInChildren<Dawn.Gameplay.FPS.BiochemicalMatchBase>();
                    Require(match != null, "Play 未生成对局: " + id);
                    int colliders = marker.GetComponentsInChildren<Collider>(true).Length;
                    var bots = marker.GetComponentsInChildren<Dawn.Gameplay.FPS.MercAIController>();
                    if (sampledMatch != match)
                    {
                        sampledMatch = match;
                        sampleAt = Time.time + 2f;
                        botStarts.Clear();
                    }
                    if (Time.time < sampleAt)
                    {
                        foreach (var bot in bots)
                            if (!botStarts.ContainsKey(bot.BotId)) botStarts.Add(bot.BotId, bot.transform.position);
                        return;
                    }
                    Require(bots.Length == match.aiCount, $"Bot 生成数量不符: {bots.Length}/{match.aiCount}");
                    var cc = player.GetComponent<CharacterController>();
                    var feet = player.transform.TransformPoint(cc.center - Vector3.up * cc.height * 0.5f);
                    var spawn = Mathf.Abs(feet.y - player.groundY) <= 0.8f && cc.isGrounded &&
                        Dawn.Gameplay.FPS.MapNavMeshBaker.IsOnMainIsland(feet);
                    var nav = new UnityEngine.AI.NavMeshPath();
                    int paths = 0, moved = 0;
                    foreach (var bot in bots)
                    {
                        if (botStarts.TryGetValue(bot.BotId, out var origin) && (bot.transform.position - origin).sqrMagnitude >= 0.25f) moved++;
                        var agent = bot.GetComponent<UnityEngine.AI.NavMeshAgent>();
                        bool onMesh = agent != null && agent.enabled && agent.isOnNavMesh;
                        if (onMesh && UnityEngine.AI.NavMesh.SamplePosition(feet, out var to, 1f, agent.areaMask) &&
                            agent.CalculatePath(to.position, nav) && nav.status == UnityEngine.AI.NavMeshPathStatus.PathComplete)
                        {
                            paths++;
                            continue;
                        }
                        Debug.LogWarning($"[DawnBspPlay] {id} round={match.currentRound} bot={bot.BotId} position={bot.transform.position:F3} onMesh={onMesh} path={nav.status}");
                    }
                    Debug.Log($"[DawnBspPlay] {id} round={match.currentRound} spawn={spawn} feet={feet:F3} ground={player.groundY:F3} BotRoute={paths}/{bots.Length} BotMoved={moved}/{bots.Length} colliders={colliders}");
                    Require(spawn && paths == bots.Length && moved > 0, "出生、Bot 路径或实际移动未通过: " + id);
                    if (ReferenceEquals(first, null)) AuditPlayCapsule(id, cc);
                    if (ReferenceEquals(first, null))
                    {
                        first = match;
                        firstColliders = colliders;
                        // 走真实结算分支以触发下一回合，避免等待正式对局计时结束。
                        typeof(Dawn.Gameplay.FPS.BiochemicalMatchBase).GetMethod("FinishMatch", System.Reflection.BindingFlags.Instance |
                            System.Reflection.BindingFlags.NonPublic).Invoke(match, new object[] { true });
                        return;
                    }
                    var geometry = marker.transform.Find("GoldSrcGeometry");
                    Require(first == null && geometry != null && match.currentRound == 2 && colliders == firstColliders &&
                        UnityEngine.Object.FindObjectsOfType<Dawn.Stories.Dawn.DawnBuiltMarker>().Length == 1,
                        "回合重建的场景、回合号或碰撞数量不一致: " + id);
                    Debug.Log($"[DawnBspPlay] {id} 出生、Bot 路径和回合重建通过；全图胶囊通行及 Bot 实际追踪仍需验证。");
                    EditorApplication.update -= Tick;
                    EditorApplication.Exit(0);
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    EditorApplication.update -= Tick;
                    EditorApplication.Exit(1);
                }
            }
            EditorApplication.update += Tick;
        };
    }

    // 先从源图选近似平坦的开口，再在 Play 中用玩家同规格胶囊双向通过。
    private static void AuditPlayCapsule(string id, CharacterController player)
    {
        var stage = Path.Combine(Path.GetTempPath(), "DawnBspStage", id);
        var map = JsonUtility.FromJson<MapData>(File.ReadAllText(Path.Combine(stage, "map.json"), Utf8));
        var planes = FindWalls(map, out _);
        var solid = new List<BspTriangle>();
        var floors = new List<BspTriangle>();
        foreach (var mesh in map.meshes)
        {
            if (!mesh.collider) continue;
            foreach (var triangle in Triangles(mesh))
            {
                solid.Add(triangle);
                if (triangle.normal.y >= 0.7f) floors.Add(triangle);
            }
        }
        var probe = new GameObject("[PlayAudit] Capsule");
        var capsule = probe.AddComponent<CharacterController>();
        capsule.enabled = false;
        capsule.radius = player.radius;
        capsule.height = player.height;
        capsule.skinWidth = player.skinWidth;
        capsule.stepOffset = player.stepOffset;
        capsule.slopeLimit = player.slopeLimit;
        probe.layer = player.gameObject.layer;
        capsule.center = Vector3.up * (capsule.height * 0.5f);
        // 每次启用探针后重新隔离角色碰撞，避免把动态占道误判为静态地图阻挡。
        var actors = new List<Collider>(player.GetComponentsInChildren<Collider>());
        foreach (var bot in UnityEngine.Object.FindObjectsOfType<Dawn.Gameplay.FPS.MercAIController>())
            actors.AddRange(bot.GetComponentsInChildren<Collider>());
        var seen = new HashSet<Vector3Int>();
        int tested = 0, passed = 0;
        float widthMin = player.radius * 2.6f;
        try
        {
            foreach (var plane in planes)
            {
                var levels = WallHeights(plane);
                for (int i = 1; i < levels.Count && tested < 12; i++)
                {
                    float sliceY = (levels[i - 1] + levels[i]) * 0.5f;
                    var spans = WallSpans(plane, sliceY - 0.00001f, sliceY + 0.00001f);
                    spans.Sort((a, b) => a.l0.CompareTo(b.l0));
                    float edge = float.NegativeInfinity;
                    foreach (var span in spans)
                    {
                        float width = span.l0 - edge;
                        float x = edge + width * 0.5f;
                        edge = Mathf.Max(edge, span.r0);
                        if (width < widthMin || width > 5f) continue;
                        var center = plane.World(x, sliceY);
                        float floorOffset = SourceDistance(floors, center, Vector3.up, capsule.height);
                        if (float.IsInfinity(floorOffset) || floorOffset >= -0.15f) continue;
                        center.y += floorOffset;
                        if (seen.Contains(Vector3Int.RoundToInt(center * 2f))) continue;
                        bool sourceClear = true;
                        for (int d = -2; d <= 2 && sourceClear; d++)
                        {
                            var point = center + plane.normal * (d * 0.5f);
                            // 从胶囊头顶向下找实际先接触的源地面，不能隔着上层地板取下层托底。
                            float offset = SourceDistance(floors, point + Vector3.up * capsule.height, Vector3.up,
                                capsule.height + 0.18f, downwardOnly: true);
                            if (Mathf.Abs(offset + capsule.height) > 0.12f)
                            {
                                sourceClear = false;
                                if (id == "cs_italy" && Vector3.Distance(center, new Vector3(-30.175f, -3.861f, 46.533f)) < 0.1f)
                                    Debug.Log($"[DawnCapsule] 源图落差反例 center={center:F3} at={point:F3} 支撑高度={point.y + capsule.height + offset:F3}，不计入平地通过数");
                            }
                        }
                        for (int u = -1; u <= 1 && sourceClear; u++)
                            for (int h = 1; h <= 7 && sourceClear; h++)
                            {
                                var point = center + plane.right * (u * capsule.radius) + Vector3.up * (h * capsule.height / 7f);
                                sourceClear = float.IsInfinity(SourceDistance(solid, point, plane.normal, 1f + capsule.radius));
                            }
                        if (!sourceClear) continue;
                        seen.Add(Vector3Int.RoundToInt(center * 2f));
                        tested++;
                        bool crossed = true;
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            var direction = plane.normal * sign;
                            capsule.enabled = false;
                            probe.transform.position = center - direction + Vector3.up * 0.15f;
                            capsule.enabled = true;
                            foreach (var actor in actors)
                                if (actor != null && actor.enabled) Physics.IgnoreCollision(capsule, actor);
                            Physics.SyncTransforms();
                            capsule.Move(Vector3.down * 0.32f);
                            bool supported = capsule.isGrounded;
                            for (int step = 0; step < 20; step++)
                                capsule.Move(direction * 0.1f + Vector3.down * 0.03f);
                            bool arrived = Vector3.Dot(probe.transform.position - center, direction) >= 0.8f;
                            if (!supported || !capsule.isGrounded || !arrived)
                            {
                                var at = probe.transform.position;
                                var blockers = Physics.CapsuleCastAll(at + Vector3.up * (capsule.radius + 0.08f),
                                    at + Vector3.up * (capsule.height - capsule.radius), capsule.radius - 0.02f,
                                    direction, 2f, ~0, QueryTriggerInteraction.Ignore);
                                Debug.LogWarning($"[DawnCapsule] {id} 方向={direction:F3} 起点托底={supported} 终点托底={capsule.isGrounded} 终点={at:F3} 阻挡={string.Join(",", Array.ConvertAll(blockers, hit => hit.collider.name))}");
                            }
                            crossed &= supported && capsule.isGrounded && arrived;
                        }
                        if (crossed) passed++;
                        else
                        {
                            // 保留失败样本，对照路线上的源地面与 Play 地面高度。
                            for (int d = -2; d <= 2; d++)
                            {
                                var point = center + plane.normal * (d * 0.5f);
                                var sourceY = new List<string>();
                                foreach (var floor in floors)
                                {
                                    var offset = SourceDistance(new List<BspTriangle> { floor }, point, Vector3.up, 3f);
                                    if (!float.IsInfinity(offset)) sourceY.Add((point.y + offset).ToString("F3"));
                                }
                                var playHits = Physics.RaycastAll(point + Vector3.up * 3f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
                                Debug.Log($"[DawnFloorEvidence] at={point:F3} source={string.Join(",", sourceY)} play={string.Join(",", Array.ConvertAll(playHits, hit => $"{hit.collider.name}:{hit.point.y:F3}"))}");
                            }
                        }
                        Debug.Log($"[DawnCapsule] {id} center={center:F3} width={width:F2} passed={crossed}");
                        if (tested >= 12) break;
                    }
                }
                if (tested >= 12) break;
            }
            AuditPlayRegions(id, capsule, actors, solid, floors);
        }
        finally
        {
            capsule.enabled = false;
            UnityEngine.Object.Destroy(probe);
        }
        Debug.Log($"[DawnCapsule] {id} 双向站立胶囊开口抽查 {passed}/{tested}");
        Require(tested > 0 && passed == tested, "源开口胶囊抽查未通过: " + id);
    }

    // 在主岛包围范围内选取四角及中央的近似平坦路线，先用源图筛选，再用 Play 胶囊验证。
    private static void AuditPlayRegions(string id, CharacterController capsule, List<Collider> actors,
        List<BspTriangle> solid, List<BspTriangle> floors)
    {
        var mesh = UnityEngine.AI.NavMesh.CalculateTriangulation();
        var points = new List<Vector3>();
        for (int i = 0; i < mesh.indices.Length; i += 3)
        {
            var point = (mesh.vertices[mesh.indices[i]] + mesh.vertices[mesh.indices[i + 1]] + mesh.vertices[mesh.indices[i + 2]]) / 3f;
            if (Dawn.Gameplay.FPS.MapNavMeshBaker.IsOnMainIsland(point)) points.Add(point);
        }
        Require(points.Count >= 5, "主岛可用区域不足: " + id);
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (var point in points) bounds.Encapsulate(point);
        var used = new List<Vector3>();
        foreach (var region in new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(1, 1), Vector2.zero })
        {
            var target = bounds.center + new Vector3(region.x * bounds.extents.x, 0, region.y * bounds.extents.z);
            float Distance(Vector3 point) => (new Vector2(point.x - target.x, point.z - target.z)).sqrMagnitude;
            points.Sort((a, b) => Distance(a).CompareTo(Distance(b)));
            bool found = false;
            foreach (var candidate in points)
            {
                if (used.Exists(point => (point - candidate).sqrMagnitude < 9f)) continue;
                float floor = SourceDistance(floors, candidate + Vector3.up * 0.2f, Vector3.up, 0.4f, downwardOnly: true);
                if (float.IsInfinity(floor)) continue;
                var center = candidate + Vector3.up * (floor + 0.2f);
                foreach (var direction in new[] { Vector3.right, Vector3.forward })
                {
                    bool clear = true;
                    var lateral = Vector3.Cross(Vector3.up, direction);
                    for (int a = -3; a <= 3 && clear; a++)
                        for (int b = -1; b <= 1 && clear; b++)
                        {
                            var point = center + direction * (a * 0.5f) + lateral * (b * capsule.radius);
                            float support = SourceDistance(floors, point + Vector3.up * capsule.height, Vector3.up, capsule.height + 0.16f, downwardOnly: true);
                            clear = Mathf.Abs(support + capsule.height) <= 0.12f;
                        }
                    for (int b = -1; b <= 1 && clear; b++)
                        for (int h = 1; h <= 7 && clear; h++)
                            clear = float.IsInfinity(SourceDistance(solid,
                                center + lateral * (b * capsule.radius) + Vector3.up * (h * capsule.height / 7f), direction, 1.5f));
                    if (!clear) continue;
                    used.Add(candidate);
                    found = true;
                    capsule.enabled = false;
                    capsule.transform.position = center - direction + Vector3.up * 0.15f;
                    capsule.enabled = true;
                    foreach (var actor in actors)
                        if (actor != null && actor.enabled) Physics.IgnoreCollision(capsule, actor);
                    Physics.SyncTransforms();
                    capsule.Move(Vector3.down * 0.32f);
                    bool grounded = capsule.isGrounded;
                    float distance = 0f;
                    for (int step = 0; step < 20; step++)
                    {
                        capsule.Move(direction * 0.1f + Vector3.down * 0.06f);
                        grounded &= capsule.isGrounded;
                        distance = Vector3.Dot(capsule.transform.position - center + direction, direction);
                    }
                    Debug.Log($"[DawnRegions] {id} region={region} point={center:F3} direction={direction:F2} distance={distance:F2} grounded={grounded}");
                    Require(grounded && distance >= 1.8f, $"区域胶囊测试失败: {id} {region} {center:F3}");
                    break;
                }
                if (found) break;
            }
            Require(found, $"未找到源图可验证路线: {id} {region}");
        }
    }

    public static void Import() => Run(true, ReadId(true));
    public static void Verify() => Run(false, ReadId(true));

    public static void RegenerateAndAudit()
    {
        foreach (var id in RequestedIds())
        {
            Run(true, id);
            Run(false, id);
        }
        AuditWalls();
    }

    private static string[] RequestedIds()
    {
        var id = ReadId(false);
        return id == null ? BatchIds : new[] { id };
    }

    private static string ReadId(bool required)
    {
        var args = Environment.GetCommandLineArgs();
        var index = Array.IndexOf(args, "-dawnBspId");
        if (index < 0 && !required) return null;
        var id = index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        Require(id != null && Regex.IsMatch(id, @"\A[A-Za-z0-9_][A-Za-z0-9_-]*\z") && !InvalidSegment(id),
            "Specify an ASCII map ID with -dawnBspId <id>.");
        return id;
    }

    public static void AuditWalls()
    {
        foreach (var id in RequestedIds())
        {
            var stage = Path.Combine(Path.GetTempPath(), "DawnBspStage", id);
            var manifest = JsonUtility.FromJson<PackageManifest>(File.ReadAllText(Path.Combine(stage, ManifestFile), Utf8));
            var map = JsonUtility.FromJson<MapData>(File.ReadAllText(Path.Combine(stage, "map.json"), Utf8));
            using (var log = new StreamWriter(Path.Combine(stage, "unity-wall-audit.log"), false, Utf8))
            {
                VerifyPackage(id, manifest, log);
                EditorSceneManager.OpenScene(manifest.scenePath, OpenSceneMode.Single);
                try
                {
                    Physics.SyncTransforms();
                    var planes = FindWalls(map, out var visible);
                    Require(visible.Count == manifest.visibleWallTriangles, "Stage wall triangle count differs from manifest: " + id);
                    var solid = new List<BspTriangle>();
                    foreach (var mesh in map.meshes)
                        if (mesh.collider) solid.AddRange(Triangles(mesh));

                    bool HitsWall(Vector3 p, Vector3 normal)
                    {
                        foreach (var hit in Physics.RaycastAll(p + normal * 0.12f, -normal, 0.24f, ~0, QueryTriggerInteraction.Ignore))
                            if (hit.collider is BoxCollider && hit.collider.transform.parent.name == WallRoot) return true;
                        return false;
                    }

                    int original = 0, originalBlocked = 0, positive = 0, positiveBlocked = 0, allBlocked = 0;
                    foreach (var t in solid)
                    {
                        if (t.area2 < 1f || Mathf.Abs(t.normal.y) > 0.01f) continue;
                        original++;
                        if (HitsWall(t.Center, Horizontal(t.normal))) originalBlocked++;
                    }
                    foreach (var t in visible)
                    {
                        if (!HitsWall(t.Center, Horizontal(t.normal))) { if (t.area2 >= 1f) positive++; continue; }
                        allBlocked++;
                        if (t.area2 >= 1f) { positive++; positiveBlocked++; }
                    }

                    // Derive gaps from horizontal slices through source triangles, not from generated boxes.
                    // Nine short rays across a gap are local samples, not a player capsule traversal test.
                    int apertures = 0, blocked = 0, expandedApertures = 0, expandedBlocked = 0, unexplainedGroups = 0;
                    var seen = new HashSet<Vector3Int>();
                    foreach (var plane in planes)
                    {
                        if (apertures >= 256) break;
                        var levels = WallHeights(plane);
                        for (var i = 1; i < levels.Count && apertures < 256; i++)
                        {
                            var y = (levels[i - 1] + levels[i]) * 0.5f;
                            var slice = WallSpans(plane, y - 0.00001f, y + 0.00001f);
                            slice.Sort((a, b) => a.l0.CompareTo(b.l0));
                            var end = float.NegativeInfinity;
                            foreach (var span in slice)
                            {
                                var width = span.l0 - end;
                                var x = end + width * 0.5f;
                                end = Mathf.Max(end, span.r0);
                                if (width < 1.09f || width > 5f) continue;
                                var center = plane.World(x, y);
                                if (!seen.Add(Vector3Int.RoundToInt(center * 2f))) continue;
                                var clearInSource = true;
                                var expandedClear = true;
                                var hits = false;
                                var unexplained = false;
                                var evidence = new List<string>();
                                for (var v = -1; v <= 1 && clearInSource; v++)
                                    for (var u = -1; u <= 1 && clearInSource; u++)
                                    {
                                        var p = plane.World(x + u * 0.42f, y + v * 0.6f);
                                        var sourceDistance = SourceDistance(solid, p, plane.normal, 0.12f + WallDepth);
                                        clearInSource = Mathf.Abs(sourceDistance) > 0.12f;
                                        var nearby = !float.IsInfinity(sourceDistance);
                                        expandedClear &= !nearby;
                                        if (!HitsWall(p, plane.normal)) continue;
                                        hits = true;
                                        unexplained |= !nearby;
                                        evidence.Add($"ray {p.ToString("F4")}: nearest signed source offset {sourceDistance:F5} m");
                                    }
                                if (!clearInSource) continue;
                                apertures++;
                                if (expandedClear) { expandedApertures++; if (hits) expandedBlocked++; }
                                if (hits)
                                {
                                    blocked++;
                                    if (unexplained) unexplainedGroups++;
                                    log.WriteLine($"Blocked source gap near {center.ToString("F3")}; unexplained={unexplained}; {string.Join("; ", evidence)}");
                                }
                                if (apertures >= 256) break;
                            }
                        }
                    }
                    var result = $"[DawnBspWallAudit] {id}: original vertical {originalBlocked}/{original} blocked by wall boxes; " +
                        $"visible world {positiveBlocked}/{positive} blocked (area2 >= 1), {allBlocked}/{visible.Count} including small triangles; " +
                        $"source aperture bundles ±0.12 m {apertures - blocked}/{apertures} clear, ±0.16 m baseline {expandedApertures - expandedBlocked}/{expandedApertures} clear; " +
                        $"{unexplainedGroups} groups with a wall hit lacking nearby source geometry (short rays, not capsule traversal); {manifest.wallBoxes} boxes.";
                    log.WriteLine(result);
                    Debug.Log(result);
                    Require(visible.Count == 0 || allBlocked > 0, "No source wall samples blocked: " + id);
                    Require(unexplainedGroups == 0, "Wall boxes obstruct source aperture samples without nearby source geometry: " + id);
                }
                finally { EditorSceneManager.OpenScene("Assets/Scenes/Boot.unity", OpenSceneMode.Single); }
            }
        }
    }

    private static Vector3 Horizontal(Vector3 normal) => new Vector3(normal.x, 0f, normal.z).normalized;

    private static float SourceDistance(List<BspTriangle> solid, Vector3 p, Vector3 normal, float limit, bool downwardOnly = false)
    {
        var nearest = float.PositiveInfinity;
        foreach (var t in solid)
        {
            var dot = Vector3.Dot(t.normal, normal);
            if (Mathf.Abs(dot) < 0.00001f) continue;
            var d = Vector3.Dot(t.normal, t.a - p) / dot;
            if ((downwardOnly && d > 0f) || Mathf.Abs(d) > limit || Mathf.Abs(d) >= Mathf.Abs(nearest)) continue;
            var onPlane = p + normal * d;
            if (Vector3.Dot(Vector3.Cross(t.b - t.a, onPlane - t.a), t.normal) >= -0.000001f &&
                Vector3.Dot(Vector3.Cross(t.c - t.b, onPlane - t.b), t.normal) >= -0.000001f &&
                Vector3.Dot(Vector3.Cross(t.a - t.c, onPlane - t.c), t.normal) >= -0.000001f) nearest = d;
        }
        return nearest;
    }

    private static void Run(bool import, string id)
    {
        var stage = Path.Combine(Path.GetTempPath(), "DawnBspStage", id);
        Require(Directory.Exists(stage), "Stage folder does not exist: " + stage);
        // 批处理可能带着未命名的默认场景启动，团结不允许在该状态下追加新场景。
        if (Application.isBatchMode && string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
            EditorSceneManager.OpenScene("Assets/Scenes/Boot.unity", OpenSceneMode.Single);

        var logPath = Path.Combine(stage, import ? "unity-conversion.log" : "unity-verification.log");
        using (var log = new StreamWriter(logPath, false, Utf8))
        {
            try
            {
                var manifestPath = Path.Combine(stage, ManifestFile);
                if (import)
                {
                    var manifest = Generate(id, stage, log);
                    VerifyPackage(id, manifest, log);
                    File.WriteAllText(manifestPath, JsonUtility.ToJson(manifest, true) + "\n", Utf8);
                }
                else
                {
                    VerifyPackage(id, JsonUtility.FromJson<PackageManifest>(File.ReadAllText(manifestPath, Utf8)), log);
                }
                Debug.Log("[DawnBspSceneImport] " + id + " verified: " + logPath);
            }
            catch (Exception ex)
            {
                log.WriteLine(ex);
                throw; // Let -executeMethod fail the batch process.
            }
        }
    }

    private static PackageManifest Generate(string id, string stage, TextWriter log)
    {
        Require(GraphicsSettings.currentRenderPipeline == null, "Dawn BSP packages require Built-in render pipeline.");
        var map = JsonUtility.FromJson<MapData>(File.ReadAllText(Path.Combine(stage, "map.json"), Utf8));
        Require(map != null && map.id == id && !string.IsNullOrWhiteSpace(map.displayName), "Invalid id or displayName in map.json.");
        Require(map.meshes != null && Array.Exists(map.meshes, m => m != null && m.render), "No renderable mesh in map.json.");
        var output = Maps + "/" + id;
        var generated = output + "/" + Generated;
        var scenePath = output + "/" + id + ".unity";
        Require(!SceneManager.GetSceneByPath(scenePath).isLoaded, "Close the destination scene before importing: " + scenePath);
        var assets = new SortedDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var inputs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        string Input(string relative, bool audio, bool dependency)
        {
            var path = ResolveInput(relative, audio);
            var source = Path.Combine(stage, path);
            Require(File.Exists(source), "Missing staged asset: " + source);
            CheckNoLinks(stage, path);
            var destination = output + "/" + path;
            if (inputs.ContainsKey(destination))
                Require(assets.ContainsKey(destination) && inputs[destination] == source, "Inconsistent asset path casing: " + path);
            inputs[destination] = source;
            assets[destination] = dependency || (assets.TryGetValue(destination, out var used) && used);
            return destination;
        }

        var hasSky = map.sky != null && map.sky.Length != 0;
        Require(!hasSky || map.sky.Length == SkySlots.Length, "sky must be empty or contain six paths: right,left,up,down,front,back.");
        var sky = hasSky ? Array.ConvertAll(map.sky, p => Input(p, false, true)) : Array.Empty<string>();
        var textures = new string[map.meshes.Length];
        var lightmaps = new string[map.meshes.Length];
        for (var i = 0; i < map.meshes.Length; i++)
        {
            var m = map.meshes[i];
            var label = "meshes[" + i + "]";
            Require(m != null, label + " is null.");
            ValidateMesh(m, label);
            if (!string.IsNullOrEmpty(m.texture)) textures[i] = Input(m.texture, false, m.render);
            if (!string.IsNullOrEmpty(m.lightmap)) lightmaps[i] = Input(m.lightmap, false, m.render);
        }
        var ladders = map.ladders ?? Array.Empty<LadderData>();
        Require(id != "cs_assault_1337" ? ladders.Length == 0 : ladders.Length == 1 && ladders[0]?.model == 37,
            "Unexpected ladder pilot data. Re-run DawnBspConvert.py for cs_assault_1337 before rebuilding.");
        foreach (var ladder in ladders)
        {
            Require(ladder.center?.Length == 3 && ladder.size?.Length == 3 &&
                    Array.TrueForAll(ladder.center, Finite) && Array.TrueForAll(ladder.size, s => Finite(s) && s > 0f),
                "Invalid ladder bounds.");
        }
        var spawns = map.spawns ?? Array.Empty<SpawnData>();
        foreach (var s in spawns)
            Require(s != null && Finite(s.x) && Finite(s.y) && Finite(s.z) && Finite(s.yaw), "Invalid spawn transform.");
        var audio = map.audio ?? Array.Empty<AudioData>();
        var clips = new string[audio.Length];
        for (var i = 0; i < audio.Length; i++)
        {
            var a = audio[i];
            Require(a != null && Finite(a.x) && Finite(a.y) && Finite(a.z), "Invalid audio transform.");
            clips[i] = Input(a.file, true, true);
        }

        log.WriteLine("Importing " + id + " (" + map.displayName + ") from " + stage);
        foreach (var note in map.notes ?? Array.Empty<string>()) log.WriteLine("Converter: " + note);
        foreach (var pair in inputs)
        {
            CheckNoLinks(Application.dataPath, pair.Key.Substring("Assets/".Length));
            EnsureFolder(Path.GetDirectoryName(pair.Key).Replace('\\', '/'));
            File.Copy(pair.Value, FullAssetPath(pair.Key), true); // Never copy or replace .meta.
            log.WriteLine("Copied " + pair.Key);
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        EnsureFolder(generated);
        CheckNoLinks(Application.dataPath, (generated + "/BspAtlas.shader").Substring("Assets/".Length));
        CheckNoLinks(Application.dataPath, scenePath.Substring("Assets/".Length));

        var standard = RequireShader("Standard");
        Shader baked = null;
        for (var i = 0; i < lightmaps.Length; i++)
        {
            if (!map.meshes[i].render || lightmaps[i] == null) continue;
            var path = generated + "/BspAtlas.shader";
            File.WriteAllText(FullAssetPath(path), AtlasShader, Utf8);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            baked = LoadAsset<Shader>(path);
            Require(!ShaderUtil.ShaderHasError(baked), "BSP atlas shader compilation failed: " + path);
            assets[path] = true;
            break;
        }

        var manifest = new PackageManifest { id = id, displayName = map.displayName, scenePath = scenePath, spawns = spawns.Length, audioSources = audio.Length };
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
            Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
        try
        {
            Require(SceneManager.GetActiveScene() == scene || SceneManager.SetActiveScene(scene), "Could not activate the generated scene.");
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.45f);
            if (hasSky)
            {
                var material = new Material(RequireShader("Skybox/6 Sided"));
                for (var i = 0; i < sky.Length; i++) material.SetTexture(SkySlots[i], LoadAsset<Texture2D>(sky[i]));
                manifest.skyboxPath = generated + "/Skybox.mat";
                RenderSettings.skybox = SaveAsset(material, manifest.skyboxPath);
                assets[manifest.skyboxPath] = true;
            }
            else log.WriteLine("No sky supplied; scene skybox is null (runtime may choose a fallback).");

            var meshes = new GameObject("GoldSrcGeometry").transform;
            var spawnRoot = new GameObject(SpawnRoot).transform;
            var audioRoot = new GameObject("GoldSrcAudio").transform;
            var materials = new Dictionary<(string, string), Material>();
            for (var i = 0; i < map.meshes.Length; i++)
            {
                var m = map.meshes[i];
                if (!m.render && !m.collider) continue;
                var name = NameOr(m.name, "Mesh", i);
                var path = generated + "/Mesh_" + i + ".asset";
                Require(!m.collider || !m.render, "Collision must use a separate BSP mesh: " + name);
                var candidate = BuildMesh(m, name);
                if (m.collider)
                {
                    log.WriteLine($"可走面碰撞 {name}: 三角形 {m.triangles.Length / 3} → 保留 {candidate.GetIndexCount(0) / 3}");
                    if (candidate.GetIndexCount(0) == 0)
                    {
                        UnityEngine.Object.DestroyImmediate(candidate);
                        continue;
                    }
                }
                var mesh = SaveAsset(candidate, path);
                assets[path] = true;
                var node = Child(meshes, name);
                if (m.render)
                {
                    var key = (textures[i], lightmaps[i]);
                    if (!materials.TryGetValue(key, out var material))
                    {
                        var value = new Material(lightmaps[i] == null ? standard : baked);
                        value.mainTexture = textures[i] == null ? null : LoadAsset<Texture2D>(textures[i]);
                        if (lightmaps[i] == null) value.SetFloat("_Glossiness", 0f);
                        else
                        {
                            value.SetTexture("_BspAtlas", LoadAsset<Texture2D>(lightmaps[i]));
                            if (id == "cs_assault_1337" && m.texture != null &&
                                (m.texture.EndsWith("__ladder2.png", StringComparison.Ordinal) ||
                                 m.texture.EndsWith("__ladder2b.png", StringComparison.Ordinal)))
                            {
                                value.SetFloat("_LadderCutout", 1f);
                                value.SetOverrideTag("RenderType", "TransparentCutout");
                                value.renderQueue = (int)RenderQueue.AlphaTest;
                            }
                        }
                        var materialPath = generated + "/Material_" + i + ".mat";
                        material = SaveAsset(value, materialPath);
                        assets[materialPath] = true;
                        materials.Add(key, material);
                    }
                    node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                    node.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
                    manifest.renderers++;
                }
                if (m.collider)
                {
                    // Use only converter-designated BSP collision; do not infer it from rendering.
                    node.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
                    manifest.colliders++;
                }
            }
            AddWalls(map, meshes, manifest, log);
            foreach (var ladder in ladders)
            {
                var volume = new GameObject("GoldSrcLadder_" + ladder.model).AddComponent<Dawn.Gameplay.FPS.BspLadderVolume>();
                volume.transform.localPosition = new Vector3(ladder.center[0], ladder.center[1], ladder.center[2]);
                volume.size = new Vector3(ladder.size[0], ladder.size[1], ladder.size[2]);
                log.WriteLine($"Non-physical ladder *{ladder.model}: center={volume.transform.localPosition}, size={volume.size}");
            }
            if (manifest.renderers > 0 && Array.Exists(map.meshes, m => m.render && string.IsNullOrEmpty(m.lightmap)))
            {
                var sun = new GameObject("GoldSrcFallbackLight").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 0.8f;
                sun.transform.rotation = Quaternion.Euler(50, -30, 0);
                RenderSettings.sun = sun;
                log.WriteLine("Unbaked meshes use Standard with scene ambient and directional lighting; Standard does not display optional vertex colors.");
            }
            for (var i = 0; i < spawns.Length; i++)
            {
                var s = spawns[i];
                var node = Child(spawnRoot, NameOr(s.name, "Spawn", i));
                node.localPosition = new Vector3(s.x, s.y, s.z);
                node.localRotation = Quaternion.Euler(0, s.yaw, 0);
            }
            for (var i = 0; i < audio.Length; i++)
            {
                var a = audio[i];
                var node = Child(audioRoot, NameOr(a.name, "Audio", i));
                node.localPosition = new Vector3(a.x, a.y, a.z);
                var source = node.gameObject.AddComponent<AudioSource>();
                source.clip = LoadAsset<AudioClip>(clips[i]);
                source.spatialBlend = 1f;
                source.playOnAwake = false;
            }
            AssetDatabase.SaveAssets();
            Require(EditorSceneManager.SaveScene(scene, scenePath), "Could not save " + scenePath);
        }
        finally
        {
            if (Application.isBatchMode)
                EditorSceneManager.OpenScene("Assets/Scenes/Boot.unity", OpenSceneMode.Single);
            else
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }
        manifest.sceneGuid = GuidAt(scenePath);
        var entries = new List<AssetEntry>();
        foreach (var asset in assets)
            entries.Add(new AssetEntry { path = asset.Key, guid = GuidAt(asset.Key), sceneDependency = asset.Value });
        manifest.assets = entries.ToArray();
        return manifest;
    }

    private static void VerifyPackage(string id, PackageManifest manifest, TextWriter log)
    {
        var root = Maps + "/" + id + "/";
        Require(manifest != null && manifest.id == id && manifest.scenePath == root + id + ".unity" && manifest.assets != null,
            "Manifest does not match requested map: " + id);
        Require(LoadAsset<SceneAsset>(manifest.scenePath) != null && GuidAt(manifest.scenePath) == manifest.sceneGuid, "Scene GUID mismatch.");
        var dependencies = new HashSet<string>(AssetDatabase.GetDependencies(manifest.scenePath, true), StringComparer.Ordinal);
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var asset in manifest.assets)
        {
            Require(asset.path.StartsWith(root, StringComparison.Ordinal) && listed.Add(asset.path) && GuidAt(asset.path) == asset.guid,
                "Invalid dependency manifest entry: " + asset.path);
            Require(AssetDatabase.LoadMainAssetAtPath(asset.path) != null, "Missing asset: " + asset.path);
            Require(!asset.sceneDependency || dependencies.Contains(asset.path), "Missing scene dependency: " + asset.path);
            log.WriteLine(asset.guid + " " + asset.path + (asset.sceneDependency ? " [scene dependency]" : " [copied only]"));
        }
        foreach (var dependency in dependencies)
        {
            if (dependency == manifest.scenePath) continue;
            // Unity's built-in shader resources are not package assets.
            if (dependency.StartsWith("Assets/", StringComparison.Ordinal) || dependency.StartsWith("Packages/", StringComparison.Ordinal))
                Require(listed.Contains(dependency), "Unlisted scene dependency: " + dependency);
        }

        Require(!SceneManager.GetSceneByPath(manifest.scenePath).isLoaded, "Close the map scene before verification: " + manifest.scenePath);
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.OpenScene(manifest.scenePath,
            Application.isBatchMode ? OpenSceneMode.Single : OpenSceneMode.Additive);
        try
        {
            Require(SceneManager.GetActiveScene() == scene || SceneManager.SetActiveScene(scene), "Could not activate the reopened map scene.");
            var sky = RenderSettings.skybox;
            Require(manifest.skyboxPath == null || manifest.skyboxPath.Length == 0
                ? sky == null
                : sky != null && AssetDatabase.GetAssetPath(sky) == manifest.skyboxPath &&
                  Array.TrueForAll(SkySlots, slot => sky.HasProperty(slot) && sky.GetTexture(slot) != null), "Reopened skybox mismatch.");
            int renderers = 0, colliders = 0, spawns = 0, audioSources = 0, spawnRoots = 0;
            int wallBoxes = 0;
            foreach (var go in scene.GetRootGameObjects())
            {
                foreach (var collider in go.GetComponentsInChildren<Collider>(true))
                {
                    Require(collider.enabled && collider.gameObject.activeInHierarchy && !collider.isTrigger && collider.attachedRigidbody == null,
                        "Expected an enabled static solid collider: " + collider.name);
                    if (collider is MeshCollider ground)
                    {
                        Require(!ground.convex && ground.transform.rotation == Quaternion.identity && ground.transform.position == Vector3.zero &&
                            ground.transform.lossyScale == Vector3.one, "Expected identity non-convex ground mesh: " + ground.name);
                        continue;
                    }
                    var box = collider as BoxCollider;
                    Require(box != null && box.transform.parent != null && box.transform.parent.name == WallRoot &&
                        box.transform.lossyScale == Vector3.one && box.center == Vector3.zero &&
                        box.size.x > 0f && box.size.y > 0f && Mathf.Approximately(box.size.z, WallBoxDepth) &&
                        Mathf.Abs(box.transform.forward.y) < 0.0001f && box.GetComponent<Renderer>() == null && box.gameObject.layer == 0,
                        "Invalid independent wall box: " + collider.name);
                    wallBoxes++;
                }
                if (go.name == SpawnRoot)
                {
                    spawnRoots++;
                    spawns += go.transform.childCount;
                    Require(go.transform.position == Vector3.zero && go.transform.rotation == Quaternion.identity &&
                        go.transform.localScale == Vector3.one, "Spawn root must use the identity transform.");
                }
                Require(go.GetComponentsInChildren<Camera>(true).Length == 0 && go.GetComponentsInChildren<AudioListener>(true).Length == 0,
                    "Map package must not contain a camera or listener.");
                foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    var mat = renderer.sharedMaterial;
                    Require(filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0 && mat != null &&
                        mat.shader != null && mat.shader.name != "Hidden/InternalErrorShader" && !ShaderUtil.ShaderHasError(mat.shader),
                        "Broken renderer: " + renderer.name);
                    renderers++;
                }
                foreach (var collider in go.GetComponentsInChildren<MeshCollider>(true))
                {
                    Require(collider.sharedMesh != null && collider.sharedMesh.vertexCount > 0, "Broken collider: " + collider.name);
                    var vertices = collider.sharedMesh.vertices;
                    var indices = collider.sharedMesh.triangles;
                    Require(indices.Length > 0 && collider.GetComponent<MeshRenderer>() == null, "Expected an independent walkable collision mesh: " + collider.name);
                    for (var i = 0; i < indices.Length; i += 3)
                        Require(IsWalkable(vertices, indices, i), "Non-walkable triangle in collision mesh: " + collider.name);
                    colliders++;
                }
                foreach (var source in go.GetComponentsInChildren<AudioSource>(true))
                {
                    Require(source.clip != null, "Broken audio source: " + source.name);
                    audioSources++;
                }
            }
            Require(spawnRoots == 1 && renderers > 0 && renderers == manifest.renderers && colliders == manifest.colliders &&
                wallBoxes == manifest.wallBoxes && (manifest.visibleWallTriangles == 0) == (wallBoxes == 0) &&
                spawns == manifest.spawns && audioSources == manifest.audioSources, "Reopened scene component counts do not match the manifest.");
            log.WriteLine("Verified " + manifest.sceneGuid + " " + manifest.scenePath + " (" + manifest.displayName + "): " +
                $"{renderers} renderers, {colliders} upward MeshColliders, {wallBoxes} wall BoxColliders, {spawns} spawn markers, {audioSources} audio sources.");
        }
        finally
        {
            if (Application.isBatchMode)
                EditorSceneManager.OpenScene("Assets/Scenes/Boot.unity", OpenSceneMode.Single);
            else
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static void ValidateMesh(MeshData mesh, string label)
    {
        Require(mesh.vertices != null && mesh.vertices.Length >= 9 && mesh.vertices.Length % 3 == 0 &&
            Array.TrueForAll(mesh.vertices, Finite), label + ": vertices must be finite XYZ triples.");
        var n = mesh.vertices.Length / 3;
        Require(mesh.triangles != null && mesh.triangles.Length >= 3 && mesh.triangles.Length % 3 == 0 &&
            Array.TrueForAll(mesh.triangles, k => k >= 0 && k < n), label + ": invalid triangle indices.");
        Require(ValidChannel(mesh.uv, n * 2) || (!mesh.render && Empty(mesh.uv)), label + ": uv must contain two floats per vertex for renderable meshes.");
        Require(Empty(mesh.uv2) || ValidChannel(mesh.uv2, n * 2), label + ": invalid uv2.");
        Require(Empty(mesh.colors) || ValidChannel(mesh.colors, n * 4), label + ": invalid RGBA colors.");
        Require(!mesh.render || string.IsNullOrEmpty(mesh.lightmap) || !Empty(mesh.uv2), label + ": a lightmap atlas requires uv2.");
    }

    private static Mesh BuildMesh(MeshData data, string name)
    {
        var positions = new Vector3[data.vertices.Length / 3];
        for (var i = 0; i < positions.Length; i++)
            positions[i] = new Vector3(data.vertices[i * 3], data.vertices[i * 3 + 1], data.vertices[i * 3 + 2]);
        var mesh = new Mesh { name = name, indexFormat = positions.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.vertices = positions;
        if (data.collider)
        {
            var indices = new List<int>();
            for (var i = 0; i < data.triangles.Length; i += 3)
            {
                if (!IsWalkable(positions, data.triangles, i)) continue;
                indices.Add(data.triangles[i]);
                indices.Add(data.triangles[i + 1]);
                indices.Add(data.triangles[i + 2]);
            }
            mesh.SetTriangles(indices, 0);
        }
        else mesh.triangles = data.triangles;
        if (!Empty(data.uv)) mesh.uv = Pairs(data.uv);
        if (!Empty(data.uv2)) mesh.uv2 = Pairs(data.uv2);
        if (!Empty(data.colors))
        {
            var colors = new Color[positions.Length];
            for (var i = 0; i < colors.Length; i++)
                colors[i] = new Color(data.colors[i * 4], data.colors[i * 4 + 1], data.colors[i * 4 + 2], data.colors[i * 4 + 3]);
            mesh.colors = colors;
        }
        if (data.render) mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // P1：只接受朝上的可走面，退化三角形的法线为零，也会被排除。
    private struct BspTriangle
    {
        public Vector3 a, b, c, normal;
        public float area2;
        public Vector3 Center => (a + b + c) / 3f;
        // Canonical cyclic order, retaining winding. Vector3.Equals is exact (unlike operator ==).
        public (Vector3, Vector3, Vector3) Key => Before(b, a) && Before(b, c) ? (b, c, a) :
            Before(c, a) && Before(c, b) ? (c, a, b) : (a, b, c);
        private static bool Before(Vector3 p, Vector3 q) => p.x != q.x ? p.x < q.x : p.y != q.y ? p.y < q.y : p.z < q.z;
    }

    private static IEnumerable<BspTriangle> Triangles(MeshData mesh)
    {
        Vector3 Point(int i)
        {
            var k = mesh.triangles[i] * 3;
            return new Vector3(mesh.vertices[k], mesh.vertices[k + 1], mesh.vertices[k + 2]);
        }
        for (var i = 0; i < mesh.triangles.Length; i += 3)
        {
            var a = Point(i); var b = Point(i + 1); var c = Point(i + 2);
            var cross = Vector3.Cross(b - a, c - a);
            var area2 = cross.magnitude;
            if (area2 > 0.000001f)
                yield return new BspTriangle { a = a, b = b, c = c, normal = cross / area2, area2 = area2 };
        }
    }

    private static bool VisibleWorldMesh(MeshData mesh)
    {
        if (!mesh.render || !mesh.name.StartsWith("bsp_000_worldspawn_", StringComparison.Ordinal)) return false;
        var name = Path.GetFileNameWithoutExtension(mesh.texture).ToLowerInvariant();
        return !name.StartsWith("sky", StringComparison.Ordinal) && !name.StartsWith("!", StringComparison.Ordinal) &&
            !name.StartsWith("{", StringComparison.Ordinal) && !name.Contains("water") &&
            !Regex.IsMatch(name, @"\A(?:clip|playerclip|null|nodraw|hint|skip|origin|aaatrigger|bevel|solidhint)\z");
    }

    private sealed class WallPlane
    {
        public Vector3 normal, right;
        public float distance;
        public readonly List<(Vector2 a, Vector2 b, Vector2 c)> triangles = new List<(Vector2, Vector2, Vector2)>();
        public Vector2 Project(Vector3 p) => new Vector2(Vector3.Dot(p, right), p.y);
        public Vector3 World(float x, float y) => right * x + Vector3.up * y + normal * distance;
        public bool Contains(Vector3 p) => Mathf.Abs(Vector3.Dot(normal, p) - distance) <= PlaneTolerance;
    }

    private static List<WallPlane> FindWalls(MapData map, out List<BspTriangle> visible)
    {
        var drawn = new HashSet<(Vector3, Vector3, Vector3)>();
        foreach (var mesh in map.meshes)
            if (VisibleWorldMesh(mesh))
                foreach (var t in Triangles(mesh)) drawn.Add(t.Key);

        visible = new List<BspTriangle>();
        var planes = new List<WallPlane>();
        foreach (var mesh in map.meshes)
        {
            if (!mesh.collider || mesh.name != "collider_000_worldspawn") continue;
            foreach (var t in Triangles(mesh))
            {
                if (Mathf.Abs(t.normal.y) > 0.01f || !drawn.Remove(t.Key)) continue;
                var normal = new Vector3(t.normal.x, 0f, t.normal.z).normalized;
                var distance = Vector3.Dot(normal, t.a);
                // 不把倾斜表面拉成直墙；仅容忍转换浮点误差。
                if (Mathf.Abs(Vector3.Dot(normal, t.b) - distance) > PlaneTolerance ||
                    Mathf.Abs(Vector3.Dot(normal, t.c) - distance) > PlaneTolerance) continue;
                visible.Add(t);
                var plane = planes.Find(p => (p.normal - normal).sqrMagnitude < 1e-8f &&
                    p.Contains(t.a) && p.Contains(t.b) && p.Contains(t.c));
                if (plane == null)
                {
                    plane = new WallPlane { normal = normal, right = Vector3.Cross(Vector3.up, normal), distance = distance };
                    planes.Add(plane);
                }
                plane.triangles.Add((plane.Project(t.a), plane.Project(t.b), plane.Project(t.c)));
            }
        }
        return planes;
    }

    private struct BandSpan
    {
        public float l0, r0, l1, r1;
    }

    private static List<BandSpan> WallSpans(WallPlane plane, float lo, float hi)
    {
        var spans = new List<BandSpan>();
        var middle = (lo + hi) * 0.5f;
        foreach (var t in plane.triangles)
        {
            var l0 = float.PositiveInfinity; var r0 = float.NegativeInfinity;
            var l1 = l0; var r1 = r0;
            Edge(t.a, t.b); Edge(t.b, t.c); Edge(t.c, t.a);
            if (l0 < float.PositiveInfinity) spans.Add(new BandSpan { l0 = l0, r0 = r0, l1 = l1, r1 = r1 });
            void Edge(Vector2 a, Vector2 b)
            {
                if (a.y > b.y) { var swap = a; a = b; b = swap; }
                if (a.y >= middle || b.y <= middle) return;
                var x0 = Mathf.Lerp(a.x, b.x, (lo - a.y) / (b.y - a.y));
                var x1 = Mathf.Lerp(a.x, b.x, (hi - a.y) / (b.y - a.y));
                l0 = Mathf.Min(l0, x0); r0 = Mathf.Max(r0, x0);
                l1 = Mathf.Min(l1, x1); r1 = Mathf.Max(r1, x1);
            }
        }
        // 只合并在带两端均相交的线性区间；边界交叉时保留独立区间，以免填进三角形外侧。
        for (var i = 0; i < spans.Count; i++)
        {
            var a = spans[i];
            for (var j = i + 1; j < spans.Count; j++)
            {
                var b = spans[j];
                const float roundoff = 0.00003f;
                if (Mathf.Max(a.l0, b.l0) > Mathf.Min(a.r0, b.r0) + roundoff ||
                    Mathf.Max(a.l1, b.l1) > Mathf.Min(a.r1, b.r1) + roundoff ||
                    (a.l0 < b.l0 - roundoff && a.l1 > b.l1 + roundoff) ||
                    (a.l0 > b.l0 + roundoff && a.l1 < b.l1 - roundoff) ||
                    (a.r0 < b.r0 - roundoff && a.r1 > b.r1 + roundoff) ||
                    (a.r0 > b.r0 + roundoff && a.r1 < b.r1 - roundoff)) continue;
                spans[i] = new BandSpan { l0 = Mathf.Min(a.l0, b.l0), r0 = Mathf.Max(a.r0, b.r0),
                    l1 = Mathf.Min(a.l1, b.l1), r1 = Mathf.Max(a.r1, b.r1) };
                spans.RemoveAt(j);
                i--; // Restart the same span: its new extent may also touch an earlier candidate.
                break;
            }
        }
        return spans;
    }

    private static List<float> WallHeights(WallPlane plane)
    {
        var levels = new SortedSet<float>();
        foreach (var t in plane.triangles) { levels.Add(t.a.y); levels.Add(t.b.y); levels.Add(t.c.y); }
        return new List<float>(levels);
    }

    private static void AddWalls(MapData map, Transform geometry, PackageManifest manifest, TextWriter log)
    {
        var planes = FindWalls(map, out var visible);
        manifest.visibleWallTriangles = visible.Count;
        if (planes.Count == 0) return;
        var root = Child(geometry, WallRoot);
        foreach (var plane in planes)
        {
            var heights = WallHeights(plane);
            var bands = new List<Rect>();
            for (var i = 1; i < heights.Count; i++) AddBand(heights[i - 1], heights[i], true);
            foreach (var band in bands)
            {
                var node = Child(root, "Wall_" + manifest.wallBoxes++);
                node.localRotation = Quaternion.LookRotation(plane.normal, Vector3.up);
                // 前沿微量缩入实体，避免与原墙面共面的射线擦中盒体侧面；后沿不动。
                node.localPosition = plane.World(band.center.x, band.center.y) - plane.normal * ((WallDepth + WallFrontInset) * 0.5f);
                node.gameObject.AddComponent<BoxCollider>().size = new Vector3(band.width, band.height, WallBoxDepth);
            }
            void AddBand(float lo, float hi, bool subdivide)
            {
                if (hi - lo < 0.001f) return;
                var spans = WallSpans(plane, lo, hi);
                if (subdivide && hi - lo > 0.2f && spans.Exists(s => Mathf.Abs(s.l0 - s.l1) > 0.0001f || Mathf.Abs(s.r0 - s.r1) > 0.0001f))
                {
                    var steps = Mathf.CeilToInt((hi - lo) / 0.2f);
                    for (var j = 0; j < steps; j++) AddBand(Mathf.Lerp(lo, hi, (float)j / steps), Mathf.Lerp(lo, hi, (float)(j + 1) / steps), false);
                    return;
                }
                foreach (var span in spans)
                {
                    var left = Mathf.Max(span.l0, span.l1); var right = Mathf.Min(span.r0, span.r1);
                    if (right - left < 0.001f) continue;
                    var previous = bands.FindLastIndex(b => b.yMax == lo && b.xMin == left && b.xMax == right);
                    if (previous >= 0)
                    {
                        var band = bands[previous]; band.yMax = hi; bands[previous] = band;
                    }
                    else bands.Add(Rect.MinMaxRect(left, lo, right, hi));
                }
            }
        }
        log.WriteLine($"P1 visible solid world walls: {visible.Count} matched triangles, {planes.Count} planes, {manifest.wallBoxes} boxes.");
    }

    private static bool IsWalkable(Vector3[] vertices, int[] indices, int i)
    {
        var a = vertices[indices[i]];
        var normal = Vector3.Cross(vertices[indices[i + 1]] - a, vertices[indices[i + 2]] - a);
        return normal.y > 0.5f * normal.magnitude;
    }

    private static Vector2[] Pairs(float[] values)
    {
        var result = new Vector2[values.Length / 2];
        for (var i = 0; i < result.Length; i++) result[i] = new Vector2(values[i * 2], values[i * 2 + 1]);
        return result;
    }

    private static string ResolveInput(string relative, bool audio)
    {
        Require(!string.IsNullOrEmpty(relative), "Empty staged dependency path.");
        var normalized = relative.Replace('\\', '/');
        var segments = normalized.Split('/');
        Require(!Array.Exists(segments, InvalidSegment) && !segments[0].Equals(Generated, StringComparison.OrdinalIgnoreCase),
            "Invalid staged relative path: " + relative);
        var ext = Path.GetExtension(normalized).ToLowerInvariant();
        var allowed = audio ? new[] { ".wav", ".ogg", ".mp3", ".aif", ".aiff", ".flac" } :
            new[] { ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".psd", ".tif", ".tiff", ".exr", ".hdr", ".dds" };
        Require(Array.IndexOf(allowed, ext) >= 0, "Unsupported staged dependency type: " + relative);
        return normalized;
    }

    private static bool InvalidSegment(string value) => string.IsNullOrWhiteSpace(value) || value[0] == '.' ||
        value.EndsWith(".", StringComparison.Ordinal) || value.EndsWith(" ", StringComparison.Ordinal) || value.EndsWith("~", StringComparison.Ordinal) ||
        value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || value.IndexOfAny(new[] { ':', '/', '\\' }) >= 0 ||
        value.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) ||
        Regex.IsMatch(value, @"\A(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|\z)", RegexOptions.IgnoreCase);

    private static void CheckNoLinks(string root, string relative)
    {
        var path = root;
        foreach (var part in relative.Split('/'))
        {
            path = Path.Combine(path, part);
            if (File.Exists(path) || Directory.Exists(path))
                Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0, "Symlink/junction not allowed: " + path);
        }
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        var split = folder.LastIndexOf('/');
        Require(split > 0, "Invalid asset folder: " + folder);
        var parent = folder.Substring(0, split);
        EnsureFolder(parent);
        var name = folder.Substring(split + 1);
        Require(!File.Exists(FullAssetPath(folder)), "Asset blocks folder creation: " + folder);
        Require(!string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, name)) && AssetDatabase.IsValidFolder(folder),
            "Could not create asset folder: " + folder);
    }

    private static T SaveAsset<T>(T value, string path) where T : UnityEngine.Object
    {
        CheckNoLinks(Application.dataPath, path.Substring("Assets/".Length));
        var existing = AssetDatabase.LoadMainAssetAtPath(path);
        if (existing == null)
        {
            Require(!File.Exists(FullAssetPath(path)), "Cannot overwrite an unimported native asset: " + path);
            AssetDatabase.CreateAsset(value, path);
            return value;
        }
        Require(existing is T, "Unexpected asset type at " + path);
        EditorUtility.CopySerialized(value, existing); // Preserve .meta, GUID and main object file ID.
        EditorUtility.SetDirty(existing);
        UnityEngine.Object.DestroyImmediate(value);
        return (T)existing;
    }

    private static T LoadAsset<T>(string path) where T : UnityEngine.Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        Require(asset != null, "Could not load " + typeof(T).Name + ": " + path);
        return asset;
    }

    private static Shader RequireShader(string name)
    {
        var shader = Shader.Find(name);
        Require(shader != null, "Missing shader: " + name);
        return shader;
    }

    private static string GuidAt(string path)
    {
        var guid = AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);
        Require(!string.IsNullOrEmpty(guid) && AssetDatabase.GUIDToAssetPath(guid) == path, "No exact GUID/path round trip: " + path);
        return guid;
    }

    private static Transform Child(Transform parent, string name)
    {
        var child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    private static string FullAssetPath(string path) => Path.Combine(Application.dataPath, path.Substring("Assets/".Length));
    private static string NameOr(string name, string prefix, int i) => string.IsNullOrWhiteSpace(name) ? prefix + "_" + i : name;
    private static bool Empty(float[] values) => values == null || values.Length == 0;
    private static bool ValidChannel(float[] values, int size) => values != null && values.Length == size && Array.TrueForAll(values, Finite);
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    // Plain RGB atlas from the converter (not Unity HDR/RGBM lightmap encoding); no bake or lighting data asset needed.
    private const string AtlasShader = @"Shader ""Dawn/GoldSrc/BspAtlas""
{
    Properties
    {
        _MainTex (""Base texture"", 2D) = ""white"" {}
        _BspAtlas (""BSP light atlas"", 2D) = ""white"" {}
        _LadderCutout (""Ladder alpha cutout"", Float) = 0
    }
    SubShader
    {
        Tags { ""RenderType"" = ""Opaque"" ""Queue"" = ""Geometry"" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include ""UnityCG.cginc""
            sampler2D _MainTex, _BspAtlas;
            float _LadderCutout;
            struct App { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; UNITY_FOG_COORDS(2) };
            Varyings vert(App v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.uv2 = v.uv2;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                fixed4 baseColor = tex2D(_MainTex, i.uv);
                if (_LadderCutout > 0.5) clip(baseColor.a - 0.5);
                fixed4 c = fixed4(baseColor.rgb * tex2D(_BspAtlas, i.uv2).rgb, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    Fallback ""VertexLit""
}";
}
#endif
