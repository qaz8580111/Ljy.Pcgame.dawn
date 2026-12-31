// Dawn 恢复构建脚本：把从打包产物（F:\Dawn）反解出来的数据重建成 Unity 资源。
// 数据来源：Assets/Editor/DawnRecovery~/（目录以 ~ 结尾，不会被 Unity 导入）
// 使用方式：菜单栏 Tools/Dawn 恢复/...
using System;
using System.Collections.Generic;
using System.IO;
using Dawn.Gameplay.FPS;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class DawnRecoveryBuild
{
    private const string DataRoot = "Assets/Editor/DawnRecovery~";
    private const string GoldSrcRoot = "Assets/Stories/Dawn/Maps/GoldSrc";
    private const string SkyboxDir = "Assets/Resources/dawnmap/textures/skyboxes/skybox_v1";
    private const string SkyboxCubemapGuid = "0000000deadbeef15deadf00d0000000";

    // ------------------------------------------------------------------ 菜单
    [MenuItem("Tools/Dawn 恢复/1. 恢复 GoldSrc 三张地图 (cf_area13 / cs_assault_1337 / cs_italy)")]
    public static void RebuildGoldSrcMaps()
    {
        try
        {
            EditorUtility.DisplayProgressBar("Dawn 恢复", "刷新资源数据库...", 0.05f);
            AssetDatabase.Refresh();
            EditorUtility.DisplayProgressBar("Dawn 恢复", "重建 GoldSrc 地图...", 0.1f);
            RebuildMap("cf_area13", "f27e080c3aed5754fb753ae5b0a1204c");
            RebuildMap("cs_assault_1337", "aabe96c57ca37164ab2fabe326ff15cc");
            RebuildMap("cs_italy", "40eb08266d75fc84892fd670ab64d7a0");
            AssetDatabase.SaveAssets();
            Debug.Log("[Dawn恢复] GoldSrc 三张地图重建完成。");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    [MenuItem("Tools/Dawn 恢复/2. 恢复 Resources 预制体 / 网格 / 材质 / Sprite 设置")]
    public static void RebuildResources()
    {
        try
        {
            AssetDatabase.Refresh();
            EditorUtility.DisplayProgressBar("Dawn 恢复", "重建资源侧网格与材质...", 0.05f);
            RebuildResMeshes();
            RebuildResMaterials();
            EditorUtility.DisplayProgressBar("Dawn 恢复", "重建资源侧预制体...", 0.3f);
            RebuildResPrefabs();
            EditorUtility.DisplayProgressBar("Dawn 恢复", "设置 Sprite 导入选项...", 0.9f);
            ApplySpriteImportSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[Dawn恢复] Resources 预制体/网格/材质/Sprite 重建完成。");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    [MenuItem("Tools/Dawn 恢复/3. 恢复天空盒 Cubemap (Skybox_v1)")]
    public static void RebuildSkyboxCubemap()
    {
        try
        {
            AssetDatabase.Refresh();
            RebuildCubemap();
            AssetDatabase.SaveAssets();
            Debug.Log("[Dawn恢复] Skybox_v1 Cubemap 重建完成。");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    [MenuItem("Tools/Dawn 恢复/全部执行 (1 → 2 → 3)")]
    public static void RebuildAll()
    {
        RebuildGoldSrcMaps();
        RebuildResources();
        RebuildSkyboxCubemap();
    }

    // ------------------------------------------------------------------ JSON 结构
    [Serializable]
    private class FloatEntry { public string name; public float value; }
    [Serializable]
    private class ColorEntry { public string name; public float[] value; }

    [Serializable]
    private class MatRef { public string key; public string guid; public string path; public string create; }
    [Serializable]
    private class MRData { public MatRef[] mats; public bool enabled; public int castShadows; public bool receiveShadows; }
    [Serializable]
    private class BoxData { public float[] center; public float[] size; public bool enabled; public bool isTrigger; }
    [Serializable]
    private class MCData { public string mesh; public bool convex; public bool enabled; public bool isTrigger; }
    [Serializable]
    private class CapsuleData { public float[] center; public float radius; public float height; public int direction; public bool enabled; public bool isTrigger; }
    [Serializable]
    private class SphereData { public float[] center; public float radius; public bool enabled; public bool isTrigger; }
    [Serializable]
    private class LightData { public bool enabled; public int type; public float[] color; public float intensity; public float range; public float spotAngle; }
    [Serializable]
    private class ClipInfo { public string file; public int pid; public string name; }
    [Serializable]
    private class PrefabAudioData
    {
        public bool enabled; public float volume; public float pitch; public bool loop; public bool playOnAwake;
        public float spatialBlend; public float minDistance; public float maxDistance; public ClipInfo clip; public string clipPath;
    }
    [Serializable]
    private class NodeData
    {
        public string name; public bool active; public int layer; public int tag;
        public float[] pos; public float[] rot; public float[] scale; public int parent;
        public string mesh; public MRData mr; public BoxData bc; public MCData mc; public CapsuleData capsule; public SphereData sphere;
        public LightData light; public PrefabAudioData audio; public bool animator; public bool skinned; public bool camera;
    }
    [Serializable]
    private class PrefabData { public string container; public string rootName; public string file; public string prefabPath; public NodeData[] nodes; }
    [Serializable]
    private class PrefabFile { public PrefabData[] prefabs; }
    [Serializable]
    private class MeshSub { public int topology; public int indexStart; public int indexCount; public int baseVertex; }
    [Serializable]
    private class MeshMeta
    {
        public string key; public int pid; public string name; public int vcount; public string[] has; public int idxCount;
        public MeshSub[] subs; public float[] min; public float[] max; public string assetPath;
    }
    [Serializable]
    private class MeshFile { public MeshMeta[] meshes; }

    // 资源侧材质
    [Serializable]
    private class ResTexEnv { public string name; public string tex; public string texPath; public float[] scale; public float[] offset; }
    [Serializable]
    private class ResMat
    {
        public string key; public string name; public string kind; public string shaderName; public string path;
        public ResTexEnv[] texEnvs; public FloatEntry[] floats; public ColorEntry[] colors;
        public string[] keywords; public int renderQueue;
    }
    [Serializable]
    private class ResMatFile { public ResMat[] materials; }
    [Serializable]
    private class SpriteRec
    {
        public string name; public int pid; public int texPid; public bool inContainer; public string texPath; public string texFile;
        public int w; public int h; public float ppu; public float extrude;
    }
    [Serializable]
    private class SpriteFile { public SpriteRec[] sprites; }

    // 地图侧
    [Serializable]
    private class MapTexRef { public string key; public int pid; public string name; public int width; public int height; public int format; public string file; public string source; }
    [Serializable]
    private class MapTexEnv { public string name; public MapTexRef tex; public float[] scale; public float[] offset; }
    [Serializable]
    private class MapMat
    {
        public string key; public string name; public string kind; public MapTexEnv[] texEnvs; public FloatEntry[] floats; public ColorEntry[] colors;
        public string[] keywords; public int renderQueue; public bool doubleSided;
    }
    [Serializable]
    private class MapMatFile { public MapMat[] materials; }
    [Serializable]
    private class MapTexEntry { public string key; public int pid; public string name; public int width; public int height; public int format; public string file; }
    [Serializable]
    private class MapTexFile { public MapTexEntry[] textures; }
    [Serializable]
    private class MapLadder { public float[] size; public float bottomExtension; public bool crouchDismount; }
    [Serializable]
    private class MapAudio
    {
        public bool enabled; public float volume; public float pitch; public bool loop; public bool playOnAwake;
        public float spatialBlend; public float minDistance; public float maxDistance; public float dopplerLevel; public int rolloffMode;
        public string clipFile;
    }
    [Serializable]
    private class MapMR { public string[] mats; public bool enabled; public int castShadows; public bool receiveShadows; }
    [Serializable]
    private class MapNode
    {
        public string name; public bool active; public int layer; public int tag;
        public float[] pos; public float[] rot; public float[] scale; public int parent;
        public string mesh; public MapMR mr; public BoxData bc; public MCData mc;
        public LightData light; public MapAudio audio; public MapLadder ladder; public bool skinned;
    }
    [Serializable]
    private class MapRS
    {
        public string skybox; public int ambientMode; public float[] ambientSkyColor; public float[] ambientEquatorColor;
        public float[] ambientGroundColor; public float[] ambientLight; public float ambientIntensity; public bool fog;
        public float[] fogColor; public int fogMode; public float fogDensity; public float fogStart; public float fogEnd;
    }
    [Serializable]
    private class MapSceneFile { public string map; public string sceneGuid; public MapNode[] nodes; public MapRS renderSettings; }

    // ------------------------------------------------------------------ 通用工具
    private static T LoadJson<T>(string path)
    {
        if (!File.Exists(path))
        {
            Debug.LogError("[Dawn恢复] 缺少数据文件: " + path);
            return default(T);
        }
        return JsonUtility.FromJson<T>(File.ReadAllText(path));
    }

    private static void EnsureFolder(string assetDir)
    {
        if (string.IsNullOrEmpty(assetDir) || Directory.Exists(assetDir)) return;
        Directory.CreateDirectory(assetDir);
        AssetDatabase.Refresh();
    }

    private static void DeleteAssetIfExists(string assetPath)
    {
        if (File.Exists(assetPath) || File.Exists(assetPath + ".meta"))
        {
            if (!AssetDatabase.DeleteAsset(assetPath))
            {
                if (File.Exists(assetPath)) File.Delete(assetPath);
                if (File.Exists(assetPath + ".meta")) File.Delete(assetPath + ".meta");
                AssetDatabase.Refresh();
            }
        }
    }

    private static Vector3 V3(float[] a, Vector3 fallback)
    {
        if (a == null || a.Length < 3) return fallback;
        return new Vector3(a[0], a[1], a[2]);
    }

    private static Quaternion Q4(float[] a)
    {
        if (a == null || a.Length < 4) return Quaternion.identity;
        return new Quaternion(a[0], a[1], a[2], a[3]);
    }

    private static Color C4(float[] a, float defA)
    {
        if (a == null || a.Length < 3) return new Color(1, 1, 1, defA);
        return new Color(a[0], a[1], a[2], a.Length > 3 ? a[3] : defA);
    }

    private static void ReplaceGuidInMeta(string assetPath, string guid)
    {
        string meta = assetPath + ".meta";
        if (!File.Exists(meta)) return;
        string text = File.ReadAllText(meta);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"guid: [0-9a-fA-F]{32}", "guid: " + guid);
        File.WriteAllText(meta, text);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
    }

    /// <summary>按顺序从 meshes.bin 读出网格数组并创建 Mesh 资产。返回 key -> Mesh。</summary>
    private static Dictionary<string, Mesh> BuildMeshesFromData(MeshMeta[] metas, string binPath, string folder, string fileNamePrefix)
    {
        var dict = new Dictionary<string, Mesh>();
        if (metas == null || metas.Length == 0) return dict;
        EnsureFolder(folder);
        using (var br = new BinaryReader(File.OpenRead(binPath)))
        {
            foreach (var m in metas)
            {
                int vc = m.vcount;
                var verts = new Vector3[vc];
                for (int i = 0; i < vc; i++)
                {
                    float x = br.ReadSingle(), y = br.ReadSingle(), z = br.ReadSingle();
                    verts[i] = new Vector3(x, y, z);
                }
                Vector3[] normals = null;
                Vector4[] tangents = null;
                Color[] colors = null;
                Vector2[] uv0 = null, uv1 = null;
                if (m.has != null)
                {
                    foreach (var ch in m.has)
                    {
                        switch (ch)
                        {
                            case "nrm":
                                normals = new Vector3[vc];
                                for (int i = 0; i < vc; i++)
                                    normals[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                                break;
                            case "tan":
                                tangents = new Vector4[vc];
                                for (int i = 0; i < vc; i++)
                                    tangents[i] = new Vector4(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                                break;
                            case "col":
                                colors = new Color[vc];
                                for (int i = 0; i < vc; i++)
                                    colors[i] = new Color(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                                break;
                            case "uv0":
                                uv0 = new Vector2[vc];
                                for (int i = 0; i < vc; i++)
                                    uv0[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                                break;
                            case "uv1":
                                uv1 = new Vector2[vc];
                                for (int i = 0; i < vc; i++)
                                    uv1[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                                break;
                            default:
                                Debug.LogError("[Dawn恢复] 未知顶点通道: " + ch + " (" + m.name + ")");
                                break;
                        }
                    }
                }
                int idxCount = m.idxCount;
                var idx = new int[idxCount];
                for (int i = 0; i < idxCount; i++) idx[i] = br.ReadInt32();

                var mesh = new Mesh();
                mesh.name = string.IsNullOrEmpty(m.name) ? m.key : m.name;
                if (vc > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(verts);
                if (normals != null) mesh.SetNormals(normals);
                if (tangents != null) mesh.SetTangents(tangents);
                if (colors != null) mesh.SetColors(colors);
                if (uv0 != null) mesh.SetUVs(0, uv0);
                if (uv1 != null) mesh.SetUVs(1, uv1);
                int subCount = m.subs != null ? m.subs.Length : 1;
                mesh.subMeshCount = subCount;
                if (m.subs != null)
                {
                    for (int s = 0; s < m.subs.Length; s++)
                    {
                        var sub = m.subs[s];
                        var topo = (MeshTopology)sub.topology;
                        if (idxCount == 0 || sub.indexCount == 0)
                        {
                            mesh.SetIndices(new int[0], 0, 0, topo, s, false);
                        }
                        else
                        {
                            mesh.SetIndices(idx, sub.indexStart, sub.indexCount, topo, s, false, sub.baseVertex);
                        }
                    }
                }
                mesh.RecalculateBounds();
                string assetPath = folder + "/" + fileNamePrefix + m.key + ".asset";
                DeleteAssetIfExists(assetPath);
                AssetDatabase.CreateAsset(mesh, assetPath);
                dict[m.key] = mesh;
            }
        }
        return dict;
    }

    private static void ApplyStandardProperties(Material mat, FloatEntry[] floats, ColorEntry[] colors, string[] keywords, int renderQueue)
    {
        if (floats != null)
        {
            foreach (var f in floats)
            {
                if (string.IsNullOrEmpty(f.name)) continue;
                mat.SetFloat(f.name, f.value);
            }
        }
        if (colors != null)
        {
            foreach (var c in colors)
            {
                if (string.IsNullOrEmpty(c.name) || c.value == null || c.value.Length < 3) continue;
                mat.SetColor(c.name, C4(c.value, 1f));
            }
        }
        if (keywords != null)
        {
            foreach (var k in keywords)
            {
                if (!string.IsNullOrEmpty(k)) mat.EnableKeyword(k);
            }
        }
        if (renderQueue >= 0) mat.renderQueue = renderQueue;
    }

    // ------------------------------------------------------------------ GoldSrc 地图
    private static void RebuildMap(string id, string sceneGuid)
    {
        string mapRoot = GoldSrcRoot + "/" + id;
        string gen = mapRoot + "/_DawnBspGenerated";
        string dataDir = DataRoot + "/maps/" + id;
        var sceneFile = LoadJson<MapSceneFile>(dataDir + "/scene.json");
        if (sceneFile == null) { Debug.LogError("[Dawn恢复] 地图数据缺失: " + id); return; }
        var meshFile = LoadJson<MeshFile>(dataDir + "/meshes.json");
        var matFile = LoadJson<MapMatFile>(dataDir + "/materials.json");
        var texFile = LoadJson<MapTexFile>(dataDir + "/textures.json");

        // 1) 贴图导入设置：关闭 NPOT 缩放，避免像素贴图被拉伸
        if (texFile != null && texFile.textures != null)
        {
            foreach (var t in texFile.textures)
            {
                string p = gen + "/textures/" + t.file;
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) { Debug.LogWarning("[Dawn恢复] 贴图未导入: " + p); continue; }
                if (ti.npotScale != TextureImporterNPOTScale.None)
                {
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.SaveAndReimport();
                }
            }
        }

        // 2) 网格
        var meshes = BuildMeshesFromData(meshFile != null ? meshFile.meshes : null, dataDir + "/meshes.bin", gen + "/Meshes", "");

        // 3) 材质
        var mats = new Dictionary<string, Material>();
        Shader bspShader = AssetDatabase.LoadAssetAtPath<Shader>(gen + "/BspAtlas.shader");
        if (bspShader == null) Debug.LogWarning("[Dawn恢复] 未找到 BspAtlas.shader: " + gen);
        EnsureFolder(gen + "/Materials");
        if (matFile != null && matFile.materials != null)
        {
            foreach (var m in matFile.materials)
            {
                Shader sh = null;
                if (m.kind == "bspatlas") sh = bspShader != null ? bspShader : Shader.Find("Standard");
                else if (m.kind == "skybox6") sh = Shader.Find("Skybox/6 Sided");
                else sh = Shader.Find("Standard");
                if (sh == null)
                {
                    Debug.LogWarning("[Dawn恢复] Shader 缺失 (" + m.kind + ")，回退 Standard: " + m.key);
                    sh = Shader.Find("Standard");
                }
                var mat = new Material(sh);
                mat.name = m.key;
                if (m.texEnvs != null)
                {
                    foreach (var e in m.texEnvs)
                    {
                        if (e.tex == null || string.IsNullOrEmpty(e.tex.file)) continue;
                        string tp = gen + "/textures/" + e.tex.file;
                        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
                        if (tex == null) { Debug.LogWarning("[Dawn恢复] 贴图未找到: " + tp); continue; }
                        mat.SetTexture(e.name, tex);
                        if (e.scale != null && e.scale.Length >= 2) mat.SetTextureScale(e.name, new Vector2(e.scale[0], e.scale[1]));
                        if (e.offset != null && e.offset.Length >= 2) mat.SetTextureOffset(e.name, new Vector2(e.offset[0], e.offset[1]));
                    }
                }
                ApplyStandardProperties(mat, m.floats, m.colors, m.keywords, m.renderQueue);
                string mp = gen + "/Materials/" + m.key + ".mat";
                DeleteAssetIfExists(mp);
                AssetDatabase.CreateAsset(mat, mp);
                mats[m.key] = mat;
            }
        }

        // 4) 场景
        EnsureFolder(mapRoot);
        string scenePath = mapRoot + "/" + id + ".unity";
        DeleteAssetIfExists(scenePath);
        var prevActive = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var nodes = sceneFile.nodes;
        var goArr = new GameObject[nodes.Length];
        Light sunLight = null;
        for (int i = 0; i < nodes.Length; i++)
        {
            var nd = nodes[i];
            var go = new GameObject(string.IsNullOrEmpty(nd.name) ? ("Node_" + i) : nd.name);
            if (nd.parent >= 0 && nd.parent < i)
            {
                go.transform.SetParent(goArr[nd.parent].transform, false);
            }
            go.transform.localPosition = V3(nd.pos, Vector3.zero);
            go.transform.localRotation = Q4(nd.rot);
            go.transform.localScale = V3(nd.scale, Vector3.one);
            go.layer = nd.layer;
            if (nd.tag > 0)
            {
                try { go.tag = GetTagName(nd.tag); } catch (Exception) { }
            }
            if (!nd.active) go.SetActive(false);

            if (!string.IsNullOrEmpty(nd.mesh) && meshes.ContainsKey(nd.mesh))
            {
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = meshes[nd.mesh];
            }
            if (nd.mr != null)
            {
                var mr = go.AddComponent<MeshRenderer>();
                mr.enabled = nd.mr.enabled;
                mr.shadowCastingMode = (ShadowCastingMode)nd.mr.castShadows;
                mr.receiveShadows = nd.mr.receiveShadows;
                var list = new List<Material>();
                if (nd.mr.mats != null)
                {
                    foreach (var mk in nd.mr.mats)
                    {
                        Material mm;
                        if (!string.IsNullOrEmpty(mk) && mats.TryGetValue(mk, out mm)) list.Add(mm);
                    }
                }
                mr.sharedMaterials = list.ToArray();
            }
            if (nd.mc != null && !string.IsNullOrEmpty(nd.mc.mesh) && meshes.ContainsKey(nd.mc.mesh))
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = meshes[nd.mc.mesh];
                mc.convex = nd.mc.convex;
                mc.enabled = nd.mc.enabled;
                mc.isTrigger = nd.mc.isTrigger;
            }
            if (nd.bc != null)
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.center = V3(nd.bc.center, Vector3.zero);
                bc.size = V3(nd.bc.size, Vector3.one);
                bc.enabled = nd.bc.enabled;
                bc.isTrigger = nd.bc.isTrigger;
            }
            if (nd.light != null)
            {
                var l = go.AddComponent<Light>();
                l.type = (LightType)nd.light.type;
                l.color = C4(nd.light.color, 1f);
                l.intensity = nd.light.intensity;
                l.range = nd.light.range;
                if (nd.light.spotAngle > 0f) l.spotAngle = nd.light.spotAngle;
                l.enabled = nd.light.enabled;
                if (sunLight == null) sunLight = l;
            }
            if (nd.audio != null)
            {
                var src = go.AddComponent<AudioSource>();
                src.enabled = nd.audio.enabled;
                src.volume = nd.audio.volume;
                src.pitch = nd.audio.pitch;
                src.loop = nd.audio.loop;
                src.playOnAwake = nd.audio.playOnAwake;
                src.spatialBlend = nd.audio.spatialBlend;
                src.minDistance = nd.audio.minDistance;
                src.maxDistance = nd.audio.maxDistance;
                src.dopplerLevel = nd.audio.dopplerLevel;
                src.rolloffMode = (AudioRolloffMode)nd.audio.rolloffMode;
                if (!string.IsNullOrEmpty(nd.audio.clipFile))
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(gen + "/audio/" + nd.audio.clipFile);
                    if (clip == null) Debug.LogWarning("[Dawn恢复] 音频未找到: " + nd.audio.clipFile);
                    src.clip = clip;
                }
            }
            if (nd.ladder != null)
            {
                var lv = go.AddComponent<BspLadderVolume>();
                lv.size = V3(nd.ladder.size, Vector3.one);
                lv.bottomExtension = nd.ladder.bottomExtension;
                lv.crouchDismount = nd.ladder.crouchDismount;
            }
            goArr[i] = go;
        }

        // 5) RenderSettings
        var rs = sceneFile.renderSettings;
        if (rs != null)
        {
            RenderSettings.ambientMode = (AmbientMode)rs.ambientMode;
            var amb = rs.ambientLight;
            if (amb != null && (amb[0] > 0f || amb[1] > 0f || amb[2] > 0f)) RenderSettings.ambientLight = C4(amb, 1f);
            else if (rs.ambientSkyColor != null) RenderSettings.ambientLight = C4(rs.ambientSkyColor, 1f);
            else RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.45f, 1f);
            RenderSettings.ambientIntensity = rs.ambientIntensity;
            RenderSettings.fog = rs.fog;
            if (rs.fogColor != null) RenderSettings.fogColor = C4(rs.fogColor, 1f);
            RenderSettings.fogMode = (FogMode)rs.fogMode;
            RenderSettings.fogDensity = rs.fogDensity;
            RenderSettings.fogStartDistance = rs.fogStart;
            RenderSettings.fogEndDistance = rs.fogEnd;
            if (!string.IsNullOrEmpty(rs.skybox))
            {
                Material sky;
                if (mats.TryGetValue(rs.skybox, out sky)) RenderSettings.skybox = sky;
            }
            if (sunLight != null) RenderSettings.sun = sunLight;
        }

        bool saved = EditorSceneManager.SaveScene(scene, scenePath);
        if (!saved) Debug.LogError("[Dawn恢复] 场景保存失败: " + scenePath);
        if (scene.IsValid() && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);
        if (prevActive.IsValid() && prevActive.isLoaded) SceneManager.SetActiveScene(prevActive);
        ReplaceGuidInMeta(scenePath, sceneGuid);
        Debug.Log("[Dawn恢复] 地图完成: " + id + " 节点=" + nodes.Length + " 网格=" + meshes.Count + " 材质=" + mats.Count);
    }

    private static string GetTagName(int tag)
    {
        var tags = UnityEditorInternal.InternalEditorUtility.tags;
        if (tag >= 0 && tag < tags.Length) return tags[tag];
        return "Untagged";
    }

    // ------------------------------------------------------------------ Resources 侧：网格 / 材质 / 预制体 / Sprite
    private static Dictionary<string, string> resMeshAssetPath; // key -> assetPath
    private static Dictionary<string, Material> resMatCache;

    private static void RebuildResMeshes()
    {
        string dataDir = DataRoot + "/res";
        var meshFile = LoadJson<MeshFile>(dataDir + "/meshes.json");
        var metas = meshFile.meshes;
        // 资源侧网格路径各不相同，逐网格创建
        resMeshAssetPath = new Dictionary<string, string>();
        using (var br = new BinaryReader(File.OpenRead(dataDir + "/meshes.bin")))
        {
            foreach (var m in metas)
            {
                var mesh = ReadMeshFromBinary(br, m);
                string assetPath = m.assetPath;
                EnsureFolder(Path.GetDirectoryName(assetPath).Replace('\\', '/'));
                DeleteAssetIfExists(assetPath);
                AssetDatabase.CreateAsset(mesh, assetPath);
                resMeshAssetPath[m.key] = assetPath;
            }
        }
        Debug.Log("[Dawn恢复] 资源侧网格创建: " + metas.Length);
    }

    private static Mesh ReadMeshFromBinary(BinaryReader br, MeshMeta m)
    {
        int vc = m.vcount;
        var verts = new Vector3[vc];
        for (int i = 0; i < vc; i++) verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
        Vector3[] normals = null;
        Vector4[] tangents = null;
        Color[] colors = null;
        Vector2[] uv0 = null, uv1 = null;
        if (m.has != null)
        {
            foreach (var ch in m.has)
            {
                switch (ch)
                {
                    case "nrm": normals = new Vector3[vc]; for (int i = 0; i < vc; i++) normals[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()); break;
                    case "tan": tangents = new Vector4[vc]; for (int i = 0; i < vc; i++) tangents[i] = new Vector4(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle()); break;
                    case "col": colors = new Color[vc]; for (int i = 0; i < vc; i++) colors[i] = new Color(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle()); break;
                    case "uv0": uv0 = new Vector2[vc]; for (int i = 0; i < vc; i++) uv0[i] = new Vector2(br.ReadSingle(), br.ReadSingle()); break;
                    case "uv1": uv1 = new Vector2[vc]; for (int i = 0; i < vc; i++) uv1[i] = new Vector2(br.ReadSingle(), br.ReadSingle()); break;
                    default: Debug.LogError("[Dawn恢复] 未知顶点通道: " + ch + " (" + m.name + ")"); break;
                }
            }
        }
        var idx = new int[m.idxCount];
        for (int i = 0; i < m.idxCount; i++) idx[i] = br.ReadInt32();
        var mesh = new Mesh();
        mesh.name = string.IsNullOrEmpty(m.name) ? m.key : m.name;
        if (vc > 65535) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        if (normals != null) mesh.SetNormals(normals);
        if (tangents != null) mesh.SetTangents(tangents);
        if (colors != null) mesh.SetColors(colors);
        if (uv0 != null) mesh.SetUVs(0, uv0);
        if (uv1 != null) mesh.SetUVs(1, uv1);
        mesh.subMeshCount = m.subs != null ? m.subs.Length : 1;
        if (m.subs != null)
        {
            for (int s = 0; s < m.subs.Length; s++)
            {
                var sub = m.subs[s];
                var topo = (MeshTopology)sub.topology;
                if (m.idxCount == 0 || sub.indexCount == 0) mesh.SetIndices(new int[0], 0, 0, topo, s, false);
                else mesh.SetIndices(idx, sub.indexStart, sub.indexCount, topo, s, false, sub.baseVertex);
            }
        }
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void RebuildResMaterials()
    {
        string dataDir = DataRoot + "/res";
        var matFile = LoadJson<ResMatFile>(dataDir + "/materials.json");
        resMatCache = new Dictionary<string, Material>();
        if (matFile == null || matFile.materials == null) return;
        foreach (var m in matFile.materials)
        {
            Shader sh = Shader.Find("Standard");
            if (!string.IsNullOrEmpty(m.shaderName) && m.shaderName == "Skybox/Cubemap") sh = Shader.Find("Skybox/Cubemap");
            if (sh == null) sh = Shader.Find("Standard");
            var mat = new Material(sh);
            mat.name = m.name;
            if (m.texEnvs != null)
            {
                foreach (var e in m.texEnvs)
                {
                    if (string.IsNullOrEmpty(e.tex) || string.IsNullOrEmpty(e.texPath)) continue;
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(e.texPath);
                    if (tex == null) { Debug.LogWarning("[Dawn恢复] 材质贴图缺失: " + e.texPath + " (" + m.name + ")"); continue; }
                    mat.SetTexture(e.name, tex);
                    if (e.scale != null && e.scale.Length >= 2) mat.SetTextureScale(e.name, new Vector2(e.scale[0], e.scale[1]));
                    if (e.offset != null && e.offset.Length >= 2) mat.SetTextureOffset(e.name, new Vector2(e.offset[0], e.offset[1]));
                }
            }
            ApplyStandardProperties(mat, m.floats, m.colors, m.keywords, m.renderQueue);
            string mp = m.path;
            EnsureFolder(Path.GetDirectoryName(mp).Replace('\\', '/'));
            DeleteAssetIfExists(mp);
            AssetDatabase.CreateAsset(mat, mp);
            resMatCache[m.key] = mat;
        }
        Debug.Log("[Dawn恢复] 资源侧材质创建: " + matFile.materials.Length);
    }

    private static Material ResolvePrefabMaterial(MatRef r, Dictionary<string, Material> created)
    {
        if (r == null) return null;
        Material mm = null;
        if (!string.IsNullOrEmpty(r.key) && created.TryGetValue(r.key, out mm)) return mm;
        if (!string.IsNullOrEmpty(r.create))
        {
            mm = AssetDatabase.LoadAssetAtPath<Material>(r.create);
            if (mm != null && !string.IsNullOrEmpty(r.key)) created[r.key] = mm;
            return mm;
        }
        if (!string.IsNullOrEmpty(r.path))
        {
            mm = AssetDatabase.LoadAssetAtPath<Material>(r.path);
            if (mm != null && !string.IsNullOrEmpty(r.key)) created[r.key] = mm;
            return mm;
        }
        if (!string.IsNullOrEmpty(r.guid))
        {
            string p = AssetDatabase.GUIDToAssetPath(r.guid);
            if (!string.IsNullOrEmpty(p)) mm = AssetDatabase.LoadAssetAtPath<Material>(p);
            return mm;
        }
        return null;
    }

    private static void RebuildResPrefabs()
    {
        string dataDir = DataRoot + "/res";
        var pf = LoadJson<PrefabFile>(dataDir + "/prefabs.json");
        var meshPathFile = LoadJson<MeshFile>(dataDir + "/meshes.json");
        if (pf == null || pf.prefabs == null) return;
        // key -> mesh 资产路径
        var meshAssets = new Dictionary<string, string>();
        foreach (var m in meshPathFile.meshes) meshAssets[m.key] = m.assetPath;
        var meshCache = new Dictionary<string, Mesh>();
        var matCache = new Dictionary<string, Material>();
        int done = 0;
        foreach (var p in pf.prefabs)
        {
            var nodes = p.nodes;
            if (nodes == null || nodes.Length == 0) continue;
            var goArr = new GameObject[nodes.Length];
            for (int i = 0; i < nodes.Length; i++)
            {
                var nd = nodes[i];
                var go = new GameObject(string.IsNullOrEmpty(nd.name) ? ("Node_" + i) : nd.name);
                if (nd.parent >= 0 && nd.parent < i) go.transform.SetParent(goArr[nd.parent].transform, false);
                go.transform.localPosition = V3(nd.pos, Vector3.zero);
                go.transform.localRotation = Q4(nd.rot);
                go.transform.localScale = V3(nd.scale, Vector3.one);
                go.layer = nd.layer;
                if (nd.tag > 0) { try { go.tag = GetTagName(nd.tag); } catch (Exception) { } }
                if (!nd.active) go.SetActive(false);
                goArr[i] = go;

                if (!string.IsNullOrEmpty(nd.mesh))
                {
                    Mesh mesh = null;
                    if (!meshCache.TryGetValue(nd.mesh, out mesh))
                    {
                        string mp;
                        if (meshAssets.TryGetValue(nd.mesh, out mp)) mesh = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                        meshCache[nd.mesh] = mesh;
                    }
                    if (mesh != null)
                    {
                        var mf = go.AddComponent<MeshFilter>();
                        mf.sharedMesh = mesh;
                    }
                    else
                    {
                        Debug.LogWarning("[Dawn恢复] 网格缺失: " + nd.mesh + " (" + p.container + ")");
                    }
                }
                if (nd.mr != null)
                {
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.enabled = nd.mr.enabled;
                    mr.shadowCastingMode = (ShadowCastingMode)nd.mr.castShadows;
                    mr.receiveShadows = nd.mr.receiveShadows;
                    var list = new List<Material>();
                    if (nd.mr.mats != null)
                    {
                        foreach (var r in nd.mr.mats)
                        {
                            var mm = ResolvePrefabMaterial(r, matCache);
                            if (mm != null) list.Add(mm);
                        }
                    }
                    mr.sharedMaterials = list.ToArray();
                }
                if (nd.bc != null)
                {
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = V3(nd.bc.center, Vector3.zero);
                    bc.size = V3(nd.bc.size, Vector3.one);
                    bc.enabled = nd.bc.enabled;
                    bc.isTrigger = nd.bc.isTrigger;
                }
                if (nd.capsule != null)
                {
                    var cc = go.AddComponent<CapsuleCollider>();
                    cc.center = V3(nd.capsule.center, Vector3.zero);
                    cc.radius = nd.capsule.radius;
                    cc.height = nd.capsule.height;
                    cc.direction = nd.capsule.direction;
                    cc.enabled = nd.capsule.enabled;
                    cc.isTrigger = nd.capsule.isTrigger;
                }
                if (nd.sphere != null)
                {
                    var sc = go.AddComponent<SphereCollider>();
                    sc.center = V3(nd.sphere.center, Vector3.zero);
                    sc.radius = nd.sphere.radius;
                    sc.enabled = nd.sphere.enabled;
                    sc.isTrigger = nd.sphere.isTrigger;
                }
                if (nd.mc != null && !string.IsNullOrEmpty(nd.mc.mesh))
                {
                    Mesh cm = null;
                    if (!meshCache.TryGetValue(nd.mc.mesh, out cm))
                    {
                        string mp;
                        if (meshAssets.TryGetValue(nd.mc.mesh, out mp)) cm = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                        meshCache[nd.mc.mesh] = cm;
                    }
                    if (cm != null)
                    {
                        var col = go.AddComponent<MeshCollider>();
                        col.sharedMesh = cm;
                        col.convex = nd.mc.convex;
                        col.enabled = nd.mc.enabled;
                        col.isTrigger = nd.mc.isTrigger;
                    }
                }
                if (nd.light != null)
                {
                    var l = go.AddComponent<Light>();
                    l.type = (LightType)nd.light.type;
                    l.color = C4(nd.light.color, 1f);
                    l.intensity = nd.light.intensity;
                    l.range = nd.light.range;
                    l.enabled = nd.light.enabled;
                }
                if (nd.audio != null)
                {
                    var src = go.AddComponent<AudioSource>();
                    src.enabled = nd.audio.enabled;
                    src.volume = nd.audio.volume;
                    src.pitch = nd.audio.pitch;
                    src.loop = nd.audio.loop;
                    src.playOnAwake = nd.audio.playOnAwake;
                    src.spatialBlend = nd.audio.spatialBlend;
                    src.minDistance = nd.audio.minDistance;
                    src.maxDistance = nd.audio.maxDistance;
                    if (!string.IsNullOrEmpty(nd.audio.clipPath))
                    {
                        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(nd.audio.clipPath);
                        if (clip == null) Debug.LogWarning("[Dawn恢复] 预制体音频缺失: " + nd.audio.clipPath);
                        src.clip = clip;
                    }
                }
                if (nd.animator) { var an = go.AddComponent<Animator>(); an.enabled = true; }
                if (nd.camera) { go.AddComponent<Camera>(); }
            }

            string prefabPath = p.prefabPath;
            EnsureFolder(Path.GetDirectoryName(prefabPath).Replace('\\', '/'));
            DeleteAssetIfExists(prefabPath);
            var root = goArr[0];
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            done++;
            if (done % 20 == 0) EditorUtility.DisplayProgressBar("Dawn 恢复", "重建预制体 " + done + "/" + pf.prefabs.Length, 0.3f + 0.6f * done / pf.prefabs.Length);
        }
        Debug.Log("[Dawn恢复] 预制体创建: " + done);
    }

    private static void ApplySpriteImportSettings()
    {
        string dataDir = DataRoot + "/res";
        var sf = LoadJson<SpriteFile>(dataDir + "/sprites.json");
        if (sf == null || sf.sprites == null) return;
        int n = 0;
        foreach (var s in sf.sprites)
        {
            if (!s.inContainer || string.IsNullOrEmpty(s.texPath)) continue;
            var ti = AssetImporter.GetAtPath(s.texPath) as TextureImporter;
            if (ti == null) { Debug.LogWarning("[Dawn恢复] Sprite 贴图未导入: " + s.texPath); continue; }
            bool changed = false;
            if (ti.textureType != TextureImporterType.Sprite) { ti.textureType = TextureImporterType.Sprite; changed = true; }
            if (ti.spriteImportMode != SpriteImportMode.Single) { ti.spriteImportMode = SpriteImportMode.Single; changed = true; }
            if (!Mathf.Approximately(ti.spritePixelsPerUnit, s.ppu)) { ti.spritePixelsPerUnit = s.ppu > 0 ? s.ppu : 100f; changed = true; }
            if (changed) { ti.SaveAndReimport(); n++; }
        }
        Debug.Log("[Dawn恢复] Sprite 导入设置更新: " + n);
    }

    // ------------------------------------------------------------------ 天空盒 Cubemap
    private static void RebuildCubemap()
    {
        string dataDir = DataRoot + "/res";
        var cf = LoadJson<CubemapFile>(dataDir + "/cubemap.json");
        if (cf == null || cf.faces == null || cf.faces.Length < 6) { Debug.LogError("[Dawn恢复] cubemap.json 缺失"); return; }
        string facesDir = SkyboxDir + "/faces";
        var faceTex = new Texture2D[6];
        for (int i = 0; i < 6; i++)
        {
            string p = facesDir + "/" + cf.faces[i];
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti == null) { Debug.LogError("[Dawn恢复] 天空盒面贴图未导入: " + p); return; }
            bool changed = false;
            if (!ti.isReadable) { ti.isReadable = true; changed = true; }
            if (ti.maxTextureSize < cf.size) { ti.maxTextureSize = cf.size; changed = true; }
            if (ti.npotScale != TextureImporterNPOTScale.None) { ti.npotScale = TextureImporterNPOTScale.None; changed = true; }
            if (changed) ti.SaveAndReimport();
            faceTex[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            if (faceTex[i] == null) { Debug.LogError("[Dawn恢复] 天空盒面贴图加载失败: " + p); return; }
        }
        int size = cf.size;
        var cube = new Cubemap(size, TextureFormat.RGB24, true);
        cube.name = cf.name;
        for (int f = 0; f < 6; f++)
        {
            var px = faceTex[f].GetPixels();
            if (px.Length != size * size)
            {
                Debug.LogError("[Dawn恢复] 天空盒面尺寸不符: " + cf.faces[f] + " " + faceTex[f].width + "x" + faceTex[f].height);
                return;
            }
            cube.SetPixels(px, (CubemapFace)f);
        }
        cube.Apply(true);
        string assetPath = SkyboxDir + "/" + cf.name + ".cubemap";
        DeleteAssetIfExists(assetPath);
        AssetDatabase.CreateAsset(cube, assetPath);
        // 让既有 Skybox_v1.mat 中的占位 GUID 指向该 Cubemap
        ReplaceGuidInMeta(assetPath, SkyboxCubemapGuid);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(SkyboxDir + "/Skybox_v1.mat");
        if (mat != null)
        {
            var loaded = AssetDatabase.LoadAssetAtPath<Cubemap>(assetPath);
            if (loaded != null && mat.GetTexture("_Tex") != loaded)
            {
                mat.SetTexture("_Tex", loaded);
                EditorUtility.SetDirty(mat);
            }
        }
    }

    [Serializable]
    private class CubemapFile { public string name; public int pid; public int size; public int format; public int mipCount; public string[] faces; public string container; }
}
