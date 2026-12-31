using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace DawnEditor
{
    /// <summary>
    /// Imports GoldSrc (CS 1.6 / Half-Life) studio models into Unity assets and prefabs
    /// used by Dawn (zombies, mercenary body, first-person weapon viewmodels with hands).
    /// </summary>
    public static class DawnMdlImporter
    {
        public const float Scale = 0.0254f; // 1 GoldSrc unit (inch) = 2.54 cm
        public static bool DebugRestPose = false;
        public static int DebugNegateReplace = 0;
        public static int DebugVertexMode = 0;
        const string ArtRoot = "Assets/Stories/Dawn/Art/Models";
        const string CsRoot = @"F:\CS 1.6";

        // ------------------------------------------------------------------ math helpers

        static Quaternion GsQuat(float rx, float ry, float rz)
        {
            float sr = Mathf.Sin(rx * 0.5f), cr = Mathf.Cos(rx * 0.5f);
            float sp = Mathf.Sin(ry * 0.5f), cp = Mathf.Cos(ry * 0.5f);
            float sy = Mathf.Sin(rz * 0.5f), cy = Mathf.Cos(rz * 0.5f);
            return new Quaternion(
                sr * cp * cy - cr * sp * sy,
                cr * sp * cy + sr * cp * sy,
                cr * cp * sy - sr * sp * cy,
                cr * cp * cy + sr * sp * sy);
        }

        // GoldSrc (X right?, Y fwd, Z up) -> Unity (X right, Y up, Z fwd)
        // Characters: standard upright mapping (model forward +Z).
        // Viewmodels: CS 1.6 v_* models have the weapon barrel along -Y; prefab-local layout
        // is designed so FitViewmodel's runtime 180deg Y rotation makes the barrel face +Z.
        static Vector3 MapV(Vector3 g, bool viewmodel)
        {
            return viewmodel ? new Vector3(g.x, g.z, g.y) : new Vector3(-g.y, g.z, g.x);
        }

        static Vector3 MapVInv(Vector3 u, bool viewmodel)
        {
            return viewmodel ? new Vector3(u.x, u.z, u.y) : new Vector3(u.z, -u.x, u.y);
        }

        static Quaternion QuatFromBasis(Vector3 x, Vector3 y, Vector3 z)
        {
            float m00 = x.x, m01 = y.x, m02 = z.x;
            float m10 = x.y, m11 = y.y, m12 = z.y;
            float m20 = x.z, m21 = y.z, m22 = z.z;
            float trace = m00 + m11 + m22;
            float qw, qx, qy, qz;
            if (trace > 0f)
            {
                float s = Mathf.Sqrt(trace + 1f) * 2f;
                qw = 0.25f * s;
                qx = (m21 - m12) / s;
                qy = (m02 - m20) / s;
                qz = (m10 - m01) / s;
            }
            else if (m00 > m11 && m00 > m22)
            {
                float s = Mathf.Sqrt(1f + m00 - m11 - m22) * 2f;
                qw = (m21 - m12) / s;
                qx = 0.25f * s;
                qy = (m01 + m10) / s;
                qz = (m02 + m20) / s;
            }
            else if (m11 > m22)
            {
                float s = Mathf.Sqrt(1f + m11 - m00 - m22) * 2f;
                qw = (m02 - m20) / s;
                qx = (m01 + m10) / s;
                qy = 0.25f * s;
                qz = (m12 + m21) / s;
            }
            else
            {
                float s = Mathf.Sqrt(1f + m22 - m00 - m11) * 2f;
                qw = (m10 - m01) / s;
                qx = (m02 + m20) / s;
                qy = (m12 + m21) / s;
                qz = 0.25f * s;
            }
            var q = new Quaternion(qx, qy, qz, qw);
            float len = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (len > 1e-6f) { q.x /= len; q.y /= len; q.z /= len; q.w /= len; }
            return q;
        }

        static Quaternion MapRot(Quaternion qg, bool viewmodel)
        {
            var m = Matrix4x4.Rotate(qg);
            Vector3 MapAxis(Vector3 axisU)
            {
                Vector3 axisG = MapVInv(axisU, viewmodel);
                Vector3 rG = m.MultiplyVector(axisG);
                return MapV(rG, viewmodel);
            }
            return QuatFromBasis(MapAxis(Vector3.right), MapAxis(Vector3.up), MapAxis(Vector3.forward));
        }

        // ------------------------------------------------------------------ pose / rest data

        class BoneRest
        {
            public Vector3[] localPos;
            public Quaternion[] localRot;
            public Vector3[] worldPos;
            public Quaternion[] worldRot;
        }

        static BoneRest ComputeRest(MdlFile mdl, bool viewmodel)
        {
            int n = mdl.Bones.Count;
            var r = new BoneRest
            {
                localPos = new Vector3[n], localRot = new Quaternion[n],
                worldPos = new Vector3[n], worldRot = new Quaternion[n]
            };
            for (int i = 0; i < n; i++)
            {
                var b = mdl.Bones[i];
                r.localPos[i] = MapV(new Vector3(b.value[0], b.value[1], b.value[2]), viewmodel) * Scale;
                r.localRot[i] = MapRot(GsQuat(b.value[3], b.value[4], b.value[5]), viewmodel);
                int p = b.parent;
                if (p < 0 || p >= i)
                {
                    r.worldPos[i] = r.localPos[i];
                    r.worldRot[i] = r.localRot[i];
                }
                else
                {
                    r.worldRot[i] = r.worldRot[p] * r.localRot[i];
                    r.worldPos[i] = r.worldPos[p] + r.worldRot[p] * r.localPos[i];
                }
            }
            return r;
        }

        // CS HD player model bones split: locomotion sequences only carry meaningful leg/torso keys
        // (arms stay at the T-pose rest), while ref_* sequences only carry meaningful upper-body keys.
        public const int FallbackArms = 1;
        public const int FallbackLegs = 2;
        public const int FallbackRoot = 4;

        static bool IsArmBone(string name)
        {
            string n = name.ToLowerInvariant();
            return n.Contains("clavicle") || n.Contains("upperarm") || n.Contains("forearm") || n.Contains("hand") || n.Contains("finger") || n.Contains("elbow");
        }

        static bool IsLegBone(string name)
        {
            string n = name.ToLowerInvariant();
            return n.Contains("thigh") || n.Contains("calf") || n.Contains("foot") || n.Contains("toe");
        }

        static bool IsRootBone(string name)
        {
            string n = name.Trim().ToLowerInvariant();
            return n == "bip01" || n.Contains("pelvis");
        }

        /// <summary>
        /// Builds a pose. hdModel: position channels are negate-replace (CS HD person convention), rotations additive.
        /// blend: multi-blend sequence blend index (styles such as ref_shoot_ak47 store 9 blends; 4 is the straight-ahead one).
        /// forceFallbackMask: bitmask (FallbackArms/FallbackLegs) whose bones always take the fallback sequence's channels.
        /// </summary>
        static void ComputeFramePose(MdlFile mdl, BoneRest rest, int seqIndex, int frame, bool viewmodel, Vector3[] outPos, Quaternion[] outRot, bool hdModel = false, int fallbackSeq = -1, int fallbackFrame = 0, int blend = 0, int forceFallbackMask = 0)
        {
            int n = mdl.Bones.Count;
            for (int i = 0; i < n; i++)
            {
                var b = mdl.Bones[i];
                float px = b.value[0], py = b.value[1], pz = b.value[2];
                float rx = b.value[3], ry = b.value[4], rz = b.value[5];
                bool forceFallback = fallbackSeq >= 0 && (
                    ((forceFallbackMask & FallbackArms) != 0 && IsArmBone(b.name)) ||
                    ((forceFallbackMask & FallbackLegs) != 0 && IsLegBone(b.name)) ||
                    ((forceFallbackMask & FallbackRoot) != 0 && IsRootBone(b.name)));
                if (seqIndex >= 0)
                {
                    bool posReplaceNeg = hdModel;
                    bool posReplace = false;
                    float v = 0f;
                    bool got;
                    got = !forceFallback && mdl.TryGetAnimatedValue(seqIndex, i, 0, frame, out v, blend);
                    if (!got && fallbackSeq >= 0) got = mdl.TryGetAnimatedValue(fallbackSeq, i, 0, fallbackFrame, out v);
                    if (got) px = posReplaceNeg ? -v * b.scale[0] : (posReplace ? v * b.scale[0] : px + v * b.scale[0]);
                    got = !forceFallback && mdl.TryGetAnimatedValue(seqIndex, i, 1, frame, out v, blend);
                    if (!got && fallbackSeq >= 0) got = mdl.TryGetAnimatedValue(fallbackSeq, i, 1, fallbackFrame, out v);
                    if (got) py = posReplaceNeg ? -v * b.scale[1] : (posReplace ? v * b.scale[1] : py + v * b.scale[1]);
                    got = !forceFallback && mdl.TryGetAnimatedValue(seqIndex, i, 2, frame, out v, blend);
                    if (!got && fallbackSeq >= 0) got = mdl.TryGetAnimatedValue(fallbackSeq, i, 2, fallbackFrame, out v);
                    if (got) pz = posReplaceNeg ? -v * b.scale[2] : (posReplace ? v * b.scale[2] : pz + v * b.scale[2]);
                    got = !forceFallback && mdl.TryGetAnimatedValue(seqIndex, i, 3, frame, out v, blend);
                    if (!got && fallbackSeq >= 0) got = mdl.TryGetAnimatedValue(fallbackSeq, i, 3, fallbackFrame, out v);
                    if (got) rx += v * b.scale[3];
                    got = !forceFallback && mdl.TryGetAnimatedValue(seqIndex, i, 4, frame, out v, blend);
                    if (!got && fallbackSeq >= 0) got = mdl.TryGetAnimatedValue(fallbackSeq, i, 4, fallbackFrame, out v);
                    if (got) ry += v * b.scale[4];
                    got = !forceFallback && mdl.TryGetAnimatedValue(seqIndex, i, 5, frame, out v, blend);
                    if (!got && fallbackSeq >= 0) got = mdl.TryGetAnimatedValue(fallbackSeq, i, 5, fallbackFrame, out v);
                    if (got) rz += v * b.scale[5];
                }
                outPos[i] = MapV(new Vector3(px, py, pz), viewmodel) * Scale;
                outRot[i] = MapRot(GsQuat(rx, ry, rz), viewmodel);
            }
        }
        // ------------------------------------------------------------------ asset helpers

        static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "x";
            var sb = new System.Text.StringBuilder();
            foreach (char c in s)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.') sb.Append(c);
                else sb.Append('_');
            }
            return sb.ToString();
        }

        static void EnsureFolder(string assetDir)
        {
            if (string.IsNullOrEmpty(assetDir)) return;
            assetDir = assetDir.Replace('\\', '/');
            if (AssetDatabase.IsValidFolder(assetDir)) return;
            string parent = Path.GetDirectoryName(assetDir).Replace('\\', '/');
            string leaf = Path.GetFileName(assetDir);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        static void DeleteAsset(string path)
        {
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null) AssetDatabase.DeleteAsset(path);
        }

        static readonly Dictionary<string, Dictionary<int, Material>> MaterialCache = new Dictionary<string, Dictionary<int, Material>>();

        static Material GetMaterial(MdlFile mdl, int texIndex, string modelKey, string prefix)
        {
            if (!MaterialCache.TryGetValue(modelKey, out var cache)) { cache = new Dictionary<int, Material>(); MaterialCache[modelKey] = cache; }
            if (cache.TryGetValue(texIndex, out var cached) && cached != null) return cached;
            if (mdl.Textures.Count == 0) return null;
            texIndex = Mathf.Clamp(texIndex, 0, mdl.Textures.Count - 1);
            var t = mdl.Textures[texIndex];
            string texSlug = Sanitize(Path.GetFileNameWithoutExtension(t.name));
            string texDir = ArtRoot + "/" + modelKey + "/Textures";
            string matDir = ArtRoot + "/" + modelKey + "/Materials";
            EnsureFolder(texDir);
            EnsureFolder(matDir);
            string pngPath = texDir + "/" + prefix + "_" + texIndex + "_" + texSlug + ".png";
            var tex2d = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            if (tex2d == null)
            {
                byte[] rgba = mdl.DecodeTextureRgba(texIndex);
                int w = t.width, h = t.height;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var cols = new Color32[w * h];
                for (int y = 0; y < h; y++)
                {
                    int srcRow = h - 1 - y;
                    for (int x = 0; x < w; x++)
                    {
                        int s = (srcRow * w + x) * 4;
                        cols[y * w + x] = new Color32(rgba[s], rgba[s + 1], rgba[s + 2], rgba[s + 3]);
                    }
                }
                tex.SetPixels32(cols);
                tex.Apply();
                File.WriteAllBytes(pngPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
                tex2d = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            }
            string matPath = matDir + "/" + prefix + "_" + texIndex + "_" + texSlug + ".mat";
            DeleteAsset(matPath);
            var shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Diffuse");
            var mat = new Material(shader);
            mat.name = prefix + "_" + texSlug;
            mat.mainTexture = tex2d;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.12f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
            AssetDatabase.CreateAsset(mat, matPath);
            cache[texIndex] = mat;
            return mat;
        }

        // ------------------------------------------------------------------ mesh building

        class MeshItem
        {
            public MdlModel model;
            public MdlMeshInstance inst;
        }

        static Mesh BuildCombinedMesh(MdlFile mdl, BoneRest rest, bool viewmodel, List<MeshItem> items, string meshAssetName, string assetDir, string modelKey, string matPrefix, out Material[] mats)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var subTris = new Dictionary<int, List<int>>();
            int boneCount = Mathf.Max(1, mdl.Bones.Count);

            foreach (var item in items)
            {
                var model = item.model;
                var inst = item.inst;
                if (model == null || inst == null || inst.triCorners == null || inst.triCorners.Count < 3) continue;
                if (!subTris.TryGetValue(inst.textureIndex, out var tris)) { tris = new List<int>(); subTris[inst.textureIndex] = tris; }
                int texIdx = Mathf.Clamp(inst.textureIndex, 0, Mathf.Max(0, mdl.Textures.Count - 1));
                float texW = mdl.Textures.Count > 0 ? Mathf.Max(1, mdl.Textures[texIdx].width) : 256f;
                float texH = mdl.Textures.Count > 0 ? Mathf.Max(1, mdl.Textures[texIdx].height) : 256f;
                int triCount = inst.triCorners.Count / 3;
                for (int t = 0; t < triCount; t++)
                {
                    int baseIndex = verts.Count;
                    bool valid = true;
                    for (int c = 0; c < 3; c++)
                    {
                        int ci = inst.triCorners[t * 3 + c];
                        if (ci < 0 || ci >= inst.corners.Count) { valid = false; break; }
                        var corner = inst.corners[ci];
                        int vi = corner.vertex;
                        if (vi < 0 || vi >= model.numverts || model.verts == null) { valid = false; break; }
                        int b = model.vertBone != null && vi < model.vertBone.Length ? Mathf.Clamp(model.vertBone[vi], 0, boneCount - 1) : 0;
                        Vector3 local = model.verts[vi];
                        Vector3 wp = rest.worldPos[b] + rest.worldRot[b] * (MapV(local, viewmodel) * Scale);
                        int ni = corner.normal;
                        Vector3 wn = Vector3.up;
                        if (model.norms != null && ni >= 0 && ni < model.norms.Length)
                        {
                            int nb = model.normBone != null && ni < model.normBone.Length ? Mathf.Clamp(model.normBone[ni], 0, boneCount - 1) : b;
                            wn = rest.worldRot[nb] * MapV(model.norms[ni], viewmodel);
                            if (wn.sqrMagnitude < 1e-8f) wn = Vector3.up; else wn.Normalize();
                        }
                        float u, v;
                        if (inst.normalizedUv)
                        {
                            u = corner.s / 65536f + 0.5f;
                            v = 0.5f - corner.t / 65536f;
                        }
                        else
                        {
                            u = corner.s / texW;
                            v = 1f - corner.t / texH;
                        }
                        verts.Add(wp);
                        norms.Add(wn);
                        uvs.Add(new Vector2(u, v));
                        weights.Add(new BoneWeight { boneIndex0 = b, weight0 = 1f, boneIndex1 = 0, weight1 = 0f, boneIndex2 = 0, weight2 = 0f, boneIndex3 = 0, weight3 = 0f });
                    }
                    if (!valid) { continue; }
                    // coordinate reflection flips triangle winding
                    tris.Add(baseIndex);
                    tris.Add(baseIndex + 2);
                    tris.Add(baseIndex + 1);
                }
            }

            var mesh = new Mesh();
            mesh.name = meshAssetName;
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.boneWeights = weights.ToArray();
            var bindposes = new Matrix4x4[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                Matrix4x4 w = Matrix4x4.TRS(rest.worldPos[i], rest.worldRot[i], Vector3.one);
                bindposes[i] = w.inverse;
            }
            mesh.bindposes = bindposes;

            var keys = subTris.Keys.OrderBy(x => x).ToList();
            mesh.subMeshCount = Mathf.Max(1, keys.Count);
            var matList = new List<Material>();
            if (keys.Count == 0)
            {
                mesh.SetTriangles(new int[0], 0);
                matList.Add(GetMaterial(mdl, 0, modelKey, matPrefix));
            }
            else
            {
                for (int i = 0; i < keys.Count; i++)
                {
                    mesh.SetTriangles(subTris[keys[i]], i);
                    matList.Add(GetMaterial(mdl, keys[i], modelKey, matPrefix));
                }
            }
            mesh.RecalculateBounds();
            EnsureFolder(assetDir);
            string mp = assetDir + "/" + meshAssetName + ".asset";
            DeleteAsset(mp);
            AssetDatabase.CreateAsset(mesh, mp);
            mats = matList.ToArray();
            return mesh;
        }
        static SkinnedMeshRenderer AddSkinnedRenderer(Transform parent, string goName, Mesh mesh, Material[] mats, Transform[] bones, Transform rootBone)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(parent, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = bones;
            smr.rootBone = rootBone;
            smr.sharedMaterials = mats;
            smr.updateWhenOffscreen = true;
            return smr;
        }

        // ------------------------------------------------------------------ skeleton

        static string[] MakeUniqueNames(MdlFile mdl, Func<int, string> rename)
        {
            int n = mdl.Bones.Count;
            var names = new string[n];
            var used = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < n; i++)
            {
                string nm = rename != null ? rename(i) : mdl.Bones[i].name;
                nm = Sanitize(nm ?? "");
                if (string.IsNullOrEmpty(nm) || nm == "x") nm = "bone_" + i;
                string baseNm = nm;
                int suffix = 1;
                while (!used.Add(nm)) { nm = baseNm + "_" + suffix; suffix++; }
                names[i] = nm;
            }
            return names;
        }

        static Transform[] BuildSkeleton(MdlFile mdl, Transform parent, Vector3[] posePos, Quaternion[] poseRot, string[] names)
        {
            int n = mdl.Bones.Count;
            var transforms = new Transform[n];
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject(names[i]);
                int p = mdl.Bones[i].parent;
                Transform par = (p >= 0 && p < i) ? transforms[p] : parent;
                go.transform.SetParent(par, false);
                go.transform.localPosition = posePos[i];
                go.transform.localRotation = poseRot[i];
                go.transform.localScale = Vector3.one;
                transforms[i] = go.transform;
            }
            return transforms;
        }

        // ------------------------------------------------------------------ animation clips

        static AnimationClip CreateClip(MdlFile mdl, BoneRest rest, int seqIndex, bool viewmodel, Transform[] bones, Transform animatorRoot, string clipName, string animDir, bool loop, bool hdModel = false, int fallbackSeq = -1, int blend = 0, int forceFallbackMask = 0)
        {
            EnsureFolder(animDir);
            var seq = mdl.Seqs[seqIndex];
            int frames = Mathf.Max(1, seq.numframes);
            float fps = seq.fps > 0.1f ? seq.fps : 30f;
            var clip = new AnimationClip();
            clip.name = clipName;
            clip.frameRate = fps;
            clip.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;

            int nb = mdl.Bones.Count;
            var pos = new Vector3[nb];
            var rot = new Quaternion[nb];
            var posCurves = new AnimationCurve[nb * 3];
            var rotCurves = new AnimationCurve[nb * 4];
            for (int c = 0; c < posCurves.Length; c++) posCurves[c] = new AnimationCurve();
            for (int c = 0; c < rotCurves.Length; c++) rotCurves[c] = new AnimationCurve();

            var prevRot = new Quaternion[nb];
            var hasPrev = new bool[nb];
            for (int f = 0; f < frames; f++)
            {
                float time = f / fps;
                int ff = 0;
                if (fallbackSeq >= 0 && fallbackSeq < mdl.Seqs.Count)
                {
                    int fFrames = Mathf.Max(1, mdl.Seqs[fallbackSeq].numframes);
                    ff = (int)((long)f * fFrames / frames) % fFrames;
                }
                ComputeFramePose(mdl, rest, seqIndex, f, viewmodel, pos, rot, hdModel, fallbackSeq, ff, blend, forceFallbackMask);
                for (int i = 0; i < nb; i++)
                {
                    var p = pos[i];
                    posCurves[i * 3 + 0].AddKey(time, p.x);
                    posCurves[i * 3 + 1].AddKey(time, p.y);
                    posCurves[i * 3 + 2].AddKey(time, p.z);
                    var q = rot[i];
                    if (hasPrev[i] && Quaternion.Dot(prevRot[i], q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    prevRot[i] = q; hasPrev[i] = true;
                    rotCurves[i * 4 + 0].AddKey(time, q.x);
                    rotCurves[i * 4 + 1].AddKey(time, q.y);
                    rotCurves[i * 4 + 2].AddKey(time, q.z);
                    rotCurves[i * 4 + 3].AddKey(time, q.w);
                }
            }
            for (int i = 0; i < nb; i++)
            {
                string path = AnimationUtility.CalculateTransformPath(bones[i], animatorRoot);
                int pi = i * 3, ri = i * 4;
                clip.SetCurve(path, typeof(Transform), "localPosition.x", posCurves[pi]);
                clip.SetCurve(path, typeof(Transform), "localPosition.y", posCurves[pi + 1]);
                clip.SetCurve(path, typeof(Transform), "localPosition.z", posCurves[pi + 2]);
                clip.SetCurve(path, typeof(Transform), "localRotation.x", rotCurves[ri]);
                clip.SetCurve(path, typeof(Transform), "localRotation.y", rotCurves[ri + 1]);
                clip.SetCurve(path, typeof(Transform), "localRotation.z", rotCurves[ri + 2]);
                clip.SetCurve(path, typeof(Transform), "localRotation.w", rotCurves[ri + 3]);
            }
            clip.EnsureQuaternionContinuity();
            string assetPath = animDir + "/" + Sanitize(clipName) + ".anim";
            DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(clip, assetPath);
            return clip;
        }

        // ------------------------------------------------------------------ animator / avatar / prefab

        static AnimatorController CreateController(string assetPath, List<KeyValuePair<string, AnimationClip>> states, string defaultState, params string[] floatParams)
        {
            EnsureFolder(Path.GetDirectoryName(assetPath).Replace('\\', '/'));
            DeleteAsset(assetPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(assetPath);
            foreach (var p in floatParams) ctrl.AddParameter(p, AnimatorControllerParameterType.Float);
            var sm = ctrl.layers[0].stateMachine;
            AnimatorState defState = null;
            foreach (var kv in states)
            {
                var st = sm.AddState(kv.Key);
                st.motion = kv.Value;
                if (kv.Key == defaultState) defState = st;
            }
            if (defState != null) sm.defaultState = defState;
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        static void AttachAnimator(GameObject root, string controllerAssetPath, List<KeyValuePair<string, AnimationClip>> states, string defaultState, string avatarDir, params string[] floatParams)
        {
            var ctrl = CreateController(controllerAssetPath, states, defaultState, floatParams);
            var animator = root.GetComponent<Animator>();
            if (animator == null) animator = root.AddComponent<Animator>();
            animator.runtimeAnimatorController = ctrl;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            try
            {
                var avatar = AvatarBuilder.BuildGenericAvatar(root, "");
                if (avatar != null)
                {
                    avatar.name = Sanitize(root.name) + "Avatar";
                    EnsureFolder(avatarDir);
                    string ap = avatarDir + "/" + Sanitize(root.name) + "Avatar.asset";
                    DeleteAsset(ap);
                    AssetDatabase.CreateAsset(avatar, ap);
                    animator.avatar = avatar;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DawnMdlImporter] BuildGenericAvatar failed for " + root.name + ": " + e.Message);
            }
        }

        static void SavePrefab(GameObject root, string prefabPath)
        {
            EnsureFolder(Path.GetDirectoryName(prefabPath).Replace('\\', '/'));
            DeleteAsset(prefabPath);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
        }

        // ------------------------------------------------------------------ sequence helpers

        static int FindSeq(MdlFile mdl, params string[] patterns)
        {
            foreach (var pat in patterns)
            {
                for (int i = 0; i < mdl.Seqs.Count; i++)
                    if (string.Equals(mdl.Seqs[i].label, pat, StringComparison.OrdinalIgnoreCase)) return i;
            }
            foreach (var pat in patterns)
            {
                for (int i = 0; i < mdl.Seqs.Count; i++)
                    if (!string.IsNullOrEmpty(mdl.Seqs[i].label) && mdl.Seqs[i].label.IndexOf(pat, StringComparison.OrdinalIgnoreCase) >= 0) return i;
            }
            return -1;
        }

        // ------------------------------------------------------------------ viewmodel builders

        class ViewmodelSpec
        {
            public string key;          // art key
            public string mdlPath;
            public string prefabPath;
            public string gunRendererName;
            public string controllerResPath;   // "Dawn/Weapons/.../Animations/xxx-GEN"
            public bool addKnifeChild;
        }

        static void SetLeftHandSuffixNames(MdlFile mdl, out Dictionary<int, string> renameMap, out HashSet<int> leftSet)
        {
            int n = mdl.Bones.Count;
            leftSet = new HashSet<int>();
            // locate left-hand bone, walk up to its root, mark that subtree
            int leftRoot = -1;
            for (int i = 0; i < n; i++)
            {
                string nm = mdl.Bones[i].name.ToLowerInvariant();
                if (nm.Contains("lefthand") || nm.Contains("left_hand"))
                {
                    int r = i;
                    while (mdl.Bones[r].parent >= 0 && mdl.Bones[r].parent < r) r = mdl.Bones[r].parent;
                    // avoid marking the whole skeleton if right hand shares the root
                    bool hasRightInTree = false;
                    for (int k = 0; k < n; k++)
                    {
                        if (k == r) continue;
                        int p = mdl.Bones[k].parent;
                        bool inTree = false;
                        int guard = 0;
                        while (p >= 0 && guard++ < 64) { if (p == r) { inTree = true; break; } p = mdl.Bones[p].parent; }
                        if (inTree && mdl.Bones[k].name.ToLowerInvariant().Contains("righthand")) { hasRightInTree = true; break; }
                    }
                    leftRoot = hasRightInTree ? i : r;
                    break;
                }
            }
            if (leftRoot >= 0)
            {
                leftSet.Add(leftRoot);
                for (int i = 0; i < n; i++)
                {
                    int p = mdl.Bones[i].parent; int guard = 0;
                    while (p >= 0 && guard++ < 64) { if (p == leftRoot) { leftSet.Add(i); break; } p = mdl.Bones[p].parent; }
                }
            }
            renameMap = new Dictionary<int, string>();
            for (int i = 0; i < n; i++)
            {
                string nm = mdl.Bones[i].name;
                string low = nm.ToLowerInvariant();
                if (low.Contains("righthand") || low.Contains("right_hand")) renameMap[i] = "BSP_rig_RightHand";
                else if (leftSet.Contains(i)) renameMap[i] = "VM_L_" + nm;
                else renameMap[i] = "VM_R_" + nm;
            }
        }

        static int FirstIdleSeq(MdlFile mdl)
        {
            int s = FindSeq(mdl, "idle1", "idle");
            if (s < 0) s = 0;
            return s;
        }

        static AnimationClip[] MakeWeaponClips(MdlFile mdl, BoneRest rest, Transform[] bones, Transform animatorRoot, string animDir, string prefix)
        {
            int idle = FirstIdleSeq(mdl);
            int draw = FindSeq(mdl, "draw", "pull");
            int reload = FindSeq(mdl, "reload", "start_reload", "after_reload", "insert");
            int fire = FindSeq(mdl, "shoot1", "shoot", "slash1", "slash", "stab", "attack");
            if (draw < 0) draw = idle;
            if (reload < 0) reload = idle;
            if (fire < 0) fire = idle;
            var idleClip = CreateClip(mdl, rest, idle, true, bones, animatorRoot, prefix + "Idle", animDir, true);
            var drawClip = CreateClip(mdl, rest, draw, true, bones, animatorRoot, prefix + "Draw", animDir, false);
            var reloadClip = CreateClip(mdl, rest, reload, true, bones, animatorRoot, prefix + "Reload", animDir, false);
            var fireClip = CreateClip(mdl, rest, fire, true, bones, animatorRoot, prefix + "Fire", animDir, false);
            return new[] { drawClip, idleClip, idleClip, fireClip, reloadClip };
        }

        static Transform[] BuildViewmodelSkeleton(MdlFile mdl, BoneRest rest, Transform bspRig, Dictionary<int, string> renameMap, int initSeq, out string[] names)
        {
            int n = mdl.Bones.Count;
            var initPos = new Vector3[n];
            var initRot = new Quaternion[n];
            if (initSeq >= 0 && !DebugRestPose) ComputeFramePose(mdl, rest, initSeq, 0, true, initPos, initRot);
            else { Array.Copy(rest.localPos, initPos, n); Array.Copy(rest.localRot, initRot, n); }
            names = MakeUniqueNames(mdl, i => renameMap.TryGetValue(i, out var nm) ? nm : mdl.Bones[i].name);
            return BuildSkeleton(mdl, bspRig, initPos, initRot, names);
        }

        static int FindDominantBone(List<MeshItem> items, int boneCount)
        {
            var counts = new int[Mathf.Max(1, boneCount)];
            foreach (var it in items)
            {
                var m = it.model; var inst = it.inst;
                if (m == null || inst == null || inst.triCorners == null || m.vertBone == null) continue;
                for (int i = 0; i < inst.triCorners.Count; i++)
                {
                    int ci = inst.triCorners[i];
                    if (ci < 0 || ci >= inst.corners.Count) continue;
                    int vi = inst.corners[ci].vertex;
                    if (vi < 0 || vi >= m.vertBone.Length) continue;
                    int b = Mathf.Clamp(m.vertBone[vi], 0, counts.Length - 1);
                    counts[b]++;
                }
            }
            int best = 0;
            for (int i = 1; i < counts.Length; i++) if (counts[i] > counts[best]) best = i;
            return best;
        }

        static void ApplyContentCorrection(Transform content, MdlFile mdl, BoneRest rest, Transform[] bones, int dominantBone, Vector3 restGunCenter, float cameraScale, Vector3 cameraGunTarget)
        {
            int n = mdl.Bones.Count;
            var w = new Matrix4x4[n];
            for (int i = 0; i < n; i++)
            {
                Matrix4x4 local = Matrix4x4.TRS(bones[i].localPosition, bones[i].localRotation, Vector3.one);
                int p = mdl.Bones[i].parent;
                w[i] = (p >= 0 && p < i) ? w[p] * local : local;
            }
            Matrix4x4 restW = Matrix4x4.TRS(rest.worldPos[dominantBone], rest.worldRot[dominantBone], Vector3.one);
            Matrix4x4 align = restW * w[dominantBone].inverse;
            // FitViewmodel rotates the prefab root 180deg around Y; the content is offset/scaled so the
            // rest-pose gun centre lands at cameraGunTarget (camera space) at the requested scale.
            Vector3 prefabTarget = new Vector3(-cameraGunTarget.x, cameraGunTarget.y, -cameraGunTarget.z);
            Vector3 t = prefabTarget - restGunCenter * cameraScale + (Vector3)align.GetColumn(3) * cameraScale;
            content.localPosition = t;
            content.localRotation = align.rotation;
            content.localScale = Vector3.one * cameraScale;
        }

        static void BuildWeaponViewmodel(ViewmodelSpec spec, ref System.Text.StringBuilder log)
        {
            var mdl = MdlFile.Load(spec.mdlPath);
            var rest = ComputeRest(mdl, true);
            SetLeftHandSuffixNames(mdl, out var renameMap, out var leftSet);
            int idleSeq = FirstIdleSeq(mdl);

            var root = new GameObject(Path.GetFileNameWithoutExtension(spec.prefabPath));
            var bspRig = new GameObject("BSP_rig");
            bspRig.transform.SetParent(root.transform, false);
            var content = new GameObject("Content");
            content.transform.SetParent(bspRig.transform, false);

            var bones = BuildViewmodelSkeleton(mdl, rest, content.transform, renameMap, idleSeq, out var boneNames);

            string assetDir = ArtRoot + "/" + spec.key;
            string meshDir = assetDir + "/Meshes";
            Dictionary<int, Material> matCache = new Dictionary<int, Material>();
            // temporarily seed global cache
            MaterialCache[spec.key] = matCache;

            // select hands (rhand/lhand parts) and gun (remaining parts)
            var handItems = new List<MeshItem>();
            var gunItems = new List<MeshItem>();
            foreach (var part in mdl.Parts)
            {
                string pn = part.name.ToLowerInvariant();
                bool isHandPart = pn.Contains("hand");
                foreach (var model in part.models)
                {
                    foreach (var inst in model.meshes)
                    {
                        var item = new MeshItem { model = model, inst = inst };
                        // only model 0 of each part
                        if (part.models.Count > 1 && model != part.models[0]) continue;
                        if (isHandPart) handItems.Add(item); else gunItems.Add(item);
                    }
                }
            }

            int dominantBone = FindDominantBone(gunItems, mdl.Bones.Count);

            Mesh handsMesh = BuildCombinedMesh(mdl, rest, true, handItems, spec.key + "_hands", meshDir, spec.key, "hands", out var handsMats);
            Mesh gunMesh = BuildCombinedMesh(mdl, rest, true, gunItems, spec.key + "_gun", meshDir, spec.key, "gun", out var gunMats);
            ApplyContentCorrection(content.transform, mdl, rest, bones, dominantBone, gunMesh.bounds.center, 0.62f, new Vector3(0.13f, -0.13f, 0.46f));

            AddSkinnedRenderer(content.transform, "hands", handsMesh, handsMats, bones, bones.Length > 0 ? bones[0] : content.transform);
            AddSkinnedRenderer(content.transform, spec.gunRendererName, gunMesh, gunMats, bones, bones.Length > 0 ? bones[0] : content.transform);

            // throw attach bone alias + melee knife
            Transform rightHand = null;
            for (int i = 0; i < boneNames.Length; i++)
            {
                if (boneNames[i] == "BSP_rig_RightHand") { rightHand = bones[i]; break; }
            }
            if (rightHand == null && bones.Length > 0) rightHand = bones[0];
            if (rightHand != null)
            {
                var finger = new GameObject("BSP_rig_R_Finger4");
                finger.transform.SetParent(rightHand, false);
            }

            if (spec.addKnifeChild)
            {
                BuildKnifeChild(mdl, rest, bones, boneNames, content.transform, rightHand, spec, assetDir, meshDir);
            }

            // animation clips & controller
            string animDir = assetDir + "/Animations";
            var clips = MakeWeaponClips(mdl, rest, bones, root.transform, animDir, spec.key + "_");
            var states = new List<KeyValuePair<string, AnimationClip>>
            {
                new KeyValuePair<string, AnimationClip>("Draw", clips[0]),
                new KeyValuePair<string, AnimationClip>("Idle", clips[1]),
                new KeyValuePair<string, AnimationClip>("Walk", clips[2]),
                new KeyValuePair<string, AnimationClip>("Fire", clips[3]),
                new KeyValuePair<string, AnimationClip>("Reload", clips[4]),
            };
            string controllerPath = "Assets/Resources/" + spec.controllerResPath + ".controller";
            // Adopt existing controller asset if repeated, but always rebuild clips & controller
            AttachAnimator(root, controllerPath, states, "Idle", assetDir + "/Avatar", "Walk");

            SavePrefab(root, spec.prefabPath);
            log.AppendLine($"  viewmodel {spec.key}: bones={mdl.Bones.Count} handsTris={handsMesh.triangles.Length / 3} gunTris={gunMesh.triangles.Length / 3} -> {spec.prefabPath}\n");
        }

        static void BuildKnifeChild(MdlFile akMdl, BoneRest akRest, Transform[] akBones, string[] akBoneNames, Transform content, Transform rightHand, ViewmodelSpec spec, string assetDir, string meshDir)
        {
            // Assemble a knife mesh from v_knife (texture knifeskin mesh) expressed relative to the right-hand grip point
            string knifeMdlPath = Path.Combine(CsRoot, "cstrike", "models", "v_knife.mdl").Replace('\\', '/');
            if (!File.Exists(knifeMdlPath)) return;
            var kmdl = MdlFile.Load(knifeMdlPath);
            var krest = ComputeRest(kmdl, true);
            var items = new List<MeshItem>();
            for (int pi = 0; pi < kmdl.Parts.Count; pi++)
            {
                var part = kmdl.Parts[pi];
                if (part.models.Count == 0) continue;
                var model = part.models[0];
                foreach (var inst in model.meshes)
                {
                    string tname = kmdl.Textures.Count > 0 ? kmdl.Textures[Mathf.Clamp(inst.textureIndex, 0, kmdl.Textures.Count - 1)].name.ToLowerInvariant() : "";
                    if (tname.Contains("knife")) items.Add(new MeshItem { model = model, inst = inst });
                }
            }
            if (items.Count == 0) return;
            string kKey = "Knife";
            EnsureFolder(ArtRoot + "/" + kKey + "/Textures");
            EnsureFolder(ArtRoot + "/" + kKey + "/Materials");
            if (!MaterialCache.ContainsKey(kKey)) MaterialCache[kKey] = new Dictionary<int, Material>();
            Mesh km = BuildCombinedMesh(kmdl, krest, true, items, kKey + "_blade", meshDir + "_knife", kKey, "knife", out var kmats);
            // recentre the mesh so the handle end sits at the origin and the blade extends along -Z
            Bounds kb = km.bounds;
            Vector3 handle = new Vector3(kb.center.x, kb.center.y, kb.max.z);
            var mv = km.vertices;
            for (int i = 0; i < mv.Length; i++) mv[i] -= handle;
            km.vertices = mv;
            km.RecalculateBounds();
            EditorUtility.SetDirty(km);

            // Empty grip bone kept for FindDeep("BSP_rig_Knife") / ApplyMeleeKnifeGrip calls.
            var knifeBone = new GameObject("BSP_rig_Knife");
            knifeBone.transform.SetParent(rightHand, false);

            // Knife mesh is parented to Content (not to the grip bone) so the runtime grip override
            // constants cannot displace it; it is placed at the right hand in the rendered camera frame.
            Matrix4x4 handInContent = Matrix4x4.identity;
            var chain = new List<Transform>();
            for (var t = rightHand; t != null && t != content; t = t.parent) chain.Add(t);
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                var t = chain[i];
                handInContent = handInContent * Matrix4x4.TRS(t.localPosition, t.localRotation, Vector3.one);
            }
            Vector3 handPos = (Vector3)handInContent.GetColumn(3);
            var knifeGo = new GameObject("Knife");
            knifeGo.transform.SetParent(content, false);
            knifeGo.transform.localPosition = handPos;
            knifeGo.transform.localRotation = Quaternion.Inverse(content.localRotation);
            knifeGo.transform.localScale = Vector3.one;
            var mf = knifeGo.AddComponent<MeshFilter>();
            mf.sharedMesh = km;
            var mr = knifeGo.AddComponent<MeshRenderer>();
            mr.sharedMaterials = kmats;
        }

        static void BuildAk47WorldPrefab(ref System.Text.StringBuilder log)
        {
            string mdlPath = Path.Combine(CsRoot, "cstrike", "models", "v_ak47.mdl").Replace('\\', '/');
            var mdl = MdlFile.Load(mdlPath);
            var rest = ComputeRest(mdl, false);
            string key = "AK47World";
            string assetDir = ArtRoot + "/" + key;
            if (!MaterialCache.ContainsKey(key)) MaterialCache[key] = new Dictionary<int, Material>();
            var items = new List<MeshItem>();
            // weapon part only
            foreach (var part in mdl.Parts)
            {
                if (part.name.ToLowerInvariant().Contains("hand")) continue;
                if (part.models.Count == 0) continue;
                foreach (var inst in part.models[0].meshes) items.Add(new MeshItem { model = part.models[0], inst = inst });
            }
            // static mesh in rest pose, standard world mapping (A, not viewmodel)
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>();
            var subTris = new Dictionary<int, List<int>>();
            foreach (var it in items)
            {
                var model = it.model; var inst = it.inst;
                if (inst.triCorners == null || inst.triCorners.Count < 3) continue;
                if (!subTris.TryGetValue(inst.textureIndex, out var tris)) { tris = new List<int>(); subTris[inst.textureIndex] = tris; }
                int texIdx = Mathf.Clamp(inst.textureIndex, 0, Mathf.Max(0, mdl.Textures.Count - 1));
                float texW = mdl.Textures.Count > 0 ? Mathf.Max(1, mdl.Textures[texIdx].width) : 256f;
                float texH = mdl.Textures.Count > 0 ? Mathf.Max(1, mdl.Textures[texIdx].height) : 256f;
                for (int t = 0; t < inst.triCorners.Count / 3; t++)
                {
                    int bi = verts.Count; bool ok = true;
                    for (int c = 0; c < 3; c++)
                    {
                        int ci = inst.triCorners[t * 3 + c];
                        if (ci < 0 || ci >= inst.corners.Count) { ok = false; break; }
                        var corner = inst.corners[ci];
                        int vi = corner.vertex;
                        if (vi < 0 || vi >= model.numverts) { ok = false; break; }
                        int b = Mathf.Clamp(model.vertBone[vi], 0, mdl.Bones.Count - 1);
                        Vector3 wp = rest.worldPos[b] + rest.worldRot[b] * (MapV(model.verts[vi], false) * Scale);
                        Vector3 wn = Vector3.up;
                        int ni = corner.normal;
                        if (model.norms != null && ni >= 0 && ni < model.norms.Length)
                        {
                            int nb = Mathf.Clamp(model.normBone[ni], 0, mdl.Bones.Count - 1);
                            wn = rest.worldRot[nb] * MapV(model.norms[ni], false);
                            if (wn.sqrMagnitude > 1e-8f) wn.Normalize();
                        }
                        float u, v;
                        if (inst.normalizedUv) { u = corner.s / 65536f + 0.5f; v = 0.5f - corner.t / 65536f; }
                        else { u = corner.s / texW; v = 1f - corner.t / texH; }
                        verts.Add(wp); norms.Add(wn); uvs.Add(new Vector2(u, v));
                    }
                    if (!ok) continue;
                    tris.Add(bi); tris.Add(bi + 2); tris.Add(bi + 1);
                }
            }
            var mesh = new Mesh { name = "AK47_world" };
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs);
            var keys = subTris.Keys.OrderBy(x => x).ToList();
            mesh.subMeshCount = Mathf.Max(1, keys.Count);
            var mats = new List<Material>();
            for (int i = 0; i < keys.Count; i++) { mesh.SetTriangles(subTris[keys[i]], i); mats.Add(GetMaterial(mdl, keys[i], key, "ak47")); }
            mesh.RecalculateBounds();
            EnsureFolder(assetDir + "/Meshes");
            string mp = assetDir + "/Meshes/AK47_world.asset";
            DeleteAsset(mp); AssetDatabase.CreateAsset(mesh, mp);

            var root = new GameObject("AK47");
            var kv = new GameObject("PV-AK47");
            kv.transform.SetParent(root.transform, false);
            kv.AddComponent<MeshFilter>().sharedMesh = mesh;
            kv.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
            SavePrefab(root, "Assets/Resources/dawn/weapons/ak47/Prefab/AK47.prefab");
            log.AppendLine($"  world AK47: tris={mesh.triangles.Length / 3}\n");
        }

        static void BuildArmsRigControllers(ref System.Text.StringBuilder log)
        {
            string mdlPath = Path.Combine(CsRoot, "cstrike", "models", "v_ak47.mdl").Replace('\\', '/');
            var mdl = MdlFile.Load(mdlPath);
            var rest = ComputeRest(mdl, true);
            // build a tiny temporary hierarchy so clips can be authored with valid paths, then discard clips? We reuse clip assets from AssaultRifle if present.
            string rifleAnimDir = ArtRoot + "/AssaultRifle/Animations";
            AnimationClip draw = AssetDatabase.LoadAssetAtPath<AnimationClip>(rifleAnimDir + "/AssaultRifle_Draw.anim");
            AnimationClip idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(rifleAnimDir + "/AssaultRifle_Idle.anim");
            AnimationClip fire = AssetDatabase.LoadAssetAtPath<AnimationClip>(rifleAnimDir + "/AssaultRifle_Fire.anim");
            AnimationClip reload = AssetDatabase.LoadAssetAtPath<AnimationClip>(rifleAnimDir + "/AssaultRifle_Reload.anim");
            if (draw == null || idle == null || fire == null || reload == null)
            {
                log.AppendLine("  armsrig skipped: rifle clips missing");
                return;
            }
            var states = new List<KeyValuePair<string, AnimationClip>>
            {
                new KeyValuePair<string, AnimationClip>("Draw", draw),
                new KeyValuePair<string, AnimationClip>("Idle", idle),
                new KeyValuePair<string, AnimationClip>("Walk", idle),
                new KeyValuePair<string, AnimationClip>("Fire", fire),
                new KeyValuePair<string, AnimationClip>("Reload", reload),
            };
            CreateController("Assets/Resources/dawn/weapons/armsrig/Melee-GEN.controller", states, "Idle", "Walk");
            CreateController("Assets/Resources/dawn/weapons/armsrig/Throw-GEN.controller", states, "Idle", "Walk");
            log.AppendLine("  arms rig controllers: Melee-GEN, Throw-GEN\n");
        }

        static void BuildKnifePrefab(ref System.Text.StringBuilder log)
        {
            // Knife prefab (v_knife) kept compatible with ResolveWeaponAsset(Melee)
            var spec = new ViewmodelSpec
            {
                key = "Knife",
                mdlPath = Path.Combine(CsRoot, "cstrike", "models", "v_knife.mdl").Replace('\\', '/'),
                prefabPath = "Assets/Resources/dawn/weapons/knife/Knife.prefab",
                gunRendererName = "Knife",
                controllerResPath = "Dawn/Weapons/Knife/Animations/Knife-GEN",
                addKnifeChild = false
            };
            var mdl = MdlFile.Load(spec.mdlPath);
            var rest = ComputeRest(mdl, true);
            SetLeftHandSuffixNames(mdl, out var renameMap, out var leftSet);
            int idleSeq = FirstIdleSeq(mdl);
            var root = new GameObject("Knife");
            var bspRig = new GameObject("BSP_rig");
            bspRig.transform.SetParent(root.transform, false);
            var bones = BuildViewmodelSkeleton(mdl, rest, bspRig.transform, renameMap, idleSeq, out var boneNames);
            string assetDir = ArtRoot + "/KnifePrefab";
            string meshDir = assetDir + "/Meshes";
            if (!MaterialCache.ContainsKey("KnifePrefab")) MaterialCache["KnifePrefab"] = new Dictionary<int, Material>();
            var handItems = new List<MeshItem>();
            var knifeItems = new List<MeshItem>();
            var part = mdl.Parts[0];
            var model = part.models[0];
            foreach (var inst in model.meshes)
            {
                string tname = mdl.Textures[Mathf.Clamp(inst.textureIndex, 0, mdl.Textures.Count - 1)].name.ToLowerInvariant();
                var item = new MeshItem { model = model, inst = inst };
                if (tname.Contains("knife")) knifeItems.Add(item); else handItems.Add(item);
            }
            Mesh handsMesh = BuildCombinedMesh(mdl, rest, true, handItems, "KnifePrefab_hands", meshDir, "KnifePrefab", "hands", out var hm);
            Mesh knifeMesh = BuildCombinedMesh(mdl, rest, true, knifeItems, "KnifePrefab_knife", meshDir, "KnifePrefab", "knife", out var km);
            AddSkinnedRenderer(bspRig.transform, "hands", handsMesh, hm, bones, bones.Length > 0 ? bones[0] : bspRig.transform);
            AddSkinnedRenderer(bspRig.transform, "Knife", knifeMesh, km, bones, bones.Length > 0 ? bones[0] : bspRig.transform);
            var clips = MakeWeaponClips(mdl, rest, bones, root.transform, assetDir + "/Animations", "KnifePrefab_");
            var states = new List<KeyValuePair<string, AnimationClip>>
            {
                new KeyValuePair<string, AnimationClip>("Draw", clips[0]),
                new KeyValuePair<string, AnimationClip>("Idle", clips[1]),
                new KeyValuePair<string, AnimationClip>("Walk", clips[2]),
                new KeyValuePair<string, AnimationClip>("Fire", clips[3]),
                new KeyValuePair<string, AnimationClip>("Reload", clips[4]),
            };
            AttachAnimator(root, "Assets/Resources/" + spec.controllerResPath + ".controller", states, "Idle", assetDir + "/Avatar", "Walk");
            SavePrefab(root, spec.prefabPath);
            log.AppendLine($"  knife prefab -> {spec.prefabPath}\n");
        }

        public static string BuildWeapons()
        {
            var log = new System.Text.StringBuilder();
            try
            {
                var specs = new[]
                {
                    new ViewmodelSpec { key = "AssaultRifle", mdlPath = Path.Combine(CsRoot, @"cstrike\models\v_ak47.mdl"), prefabPath = "Assets/Resources/dawn/weapons/assaultrifle/assault_rifle/Assault Rifle.prefab", gunRendererName = "Weapon Body", controllerResPath = "Dawn/Weapons/AssaultRifle/Animations/AssaultRifle-GEN", addKnifeChild = true },
                    new ViewmodelSpec { key = "Pistol", mdlPath = Path.Combine(CsRoot, @"cstrike\models\v_deagle.mdl"), prefabPath = "Assets/Resources/dawn/weapons/pistol/semi-automatic_pistol/Semi-Automatic Pistol.prefab", gunRendererName = "Pistol Body", controllerResPath = "Dawn/Weapons/Pistol/Animations/Pistol-GEN" },
                    new ViewmodelSpec { key = "SubmachineGun", mdlPath = Path.Combine(CsRoot, @"cstrike\models\v_mp5.mdl"), prefabPath = "Assets/Resources/dawn/weapons/submachinegun/submachine_gun_mobile/Submachine Gun Mobile.prefab", gunRendererName = "Weapon Body", controllerResPath = "Dawn/Weapons/SubmachineGun/Animations/SubmachineGun-GEN" },
                    new ViewmodelSpec { key = "CombatShotgun", mdlPath = Path.Combine(CsRoot, @"cstrike\models\v_m3.mdl"), prefabPath = "Assets/Resources/dawn/weapons/combatshotgun/combat_shotgun/Combat Shotgun.prefab", gunRendererName = "Shotgun Body", controllerResPath = "Dawn/Weapons/CombatShotgun/Animations/CombatShotgun-GEN" },
                    new ViewmodelSpec { key = "SniperRifle", mdlPath = Path.Combine(CsRoot, @"cstrike\models\v_awp.mdl"), prefabPath = "Assets/Resources/dawn/weapons/sniperrifle/sniper_rifle_mobile/Sniper Rifle Mobile.prefab", gunRendererName = "Rifle Body", controllerResPath = "Dawn/Weapons/SniperRifle/Animations/SniperRifle-GEN" },
                    new ViewmodelSpec { key = "MachineGun", mdlPath = Path.Combine(CsRoot, @"cstrike\models\v_m249.mdl"), prefabPath = "Assets/Resources/dawn/weapons/machinegun/general-purpose_machine_gun/General-Purpose Machine Gun.prefab", gunRendererName = "Weapon Body", controllerResPath = "Dawn/Weapons/MachineGun/Animations/MachineGun-GEN" },
                };
                foreach (var s in specs) BuildWeaponViewmodel(s, ref log);
                BuildKnifePrefab(ref log);
                BuildAk47WorldPrefab(ref log);
                BuildArmsRigControllers(ref log);
                AssetDatabase.SaveAssets();
                return "BuildWeapons OK\n" + log;
            }
            catch (Exception e)
            {
                return "BuildWeapons FAILED: " + e + "\n" + log;
            }
        }

        // ------------------------------------------------------------------ zombie builders

        public enum ZombieKind { Normal, Class, Mother, Hound }

        static void ZombieRenamer(MdlFile mdl, out Func<int, string> rename)
        {
            rename = i =>
            {
                string nm = mdl.Bones[i].name;
                string low = nm.ToLowerInvariant();
                if (low.Contains("l arm") || low.EndsWith("l_arm") || low.Contains("leftarm")) return "upperarm_l";
                if (low.Contains("r arm") || low.EndsWith("r_arm") || low.Contains("rightarm")) return "upperarm_r";
                if (low.Contains("l hand") || low.Contains("lefthand")) return "hand_l";
                if (low.Contains("r hand") || low.Contains("righthand")) return "hand_r";
                if (low.Contains("l arm1")) return "lowerarm_l";
                if (low.Contains("r arm1")) return "lowerarm_r";
                return nm;
            };
        }

        static void BuildZombiePrefab(string mdlPath, string prefabPath, string key, ZombieKind kind, ref System.Text.StringBuilder log)
        {
            var mdl = MdlFile.Load(mdlPath);
            var rest = ComputeRest(mdl, false);
            bool humanoid = kind != ZombieKind.Hound;

            Func<int, string> renamer = null;
            if (humanoid) ZombieRenamer(mdl, out renamer);
            var names = MakeUniqueNames(mdl, renamer);

            int idleSeq = FindSeq(mdl, "idle1", "idle_1", "idle");
            if (idleSeq < 0) idleSeq = 0;

            var root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
            int nb = mdl.Bones.Count;
            var initPos = new Vector3[nb]; var initRot = new Quaternion[nb];
            if (!DebugRestPose) ComputeFramePose(mdl, rest, idleSeq, 0, false, initPos, initRot); else { Array.Copy(rest.localPos, initPos, nb); Array.Copy(rest.localRot, initRot, nb); }
            var bones = BuildSkeleton(mdl, root.transform, initPos, initRot, names);

            string assetDir = ArtRoot + "/" + key;
            string meshDir = assetDir + "/Meshes";
            if (!MaterialCache.ContainsKey(key)) MaterialCache[key] = new Dictionary<int, Material>();

            var bodyItems = new List<MeshItem>();
            var handItems = new List<MeshItem>();
            foreach (var part in mdl.Parts)
            {
                if (part.models.Count == 0) continue;
                var model = part.models[0];
                foreach (var inst in model.meshes)
                {
                    var item = new MeshItem { model = model, inst = inst };
                    string tname = mdl.Textures.Count > 0 && inst.textureIndex >= 0 && inst.textureIndex < mdl.Textures.Count
                        ? mdl.Textures[inst.textureIndex].name.ToLowerInvariant() : "";
                    bool isHand = humanoid && (tname.Contains("arm") || tname.Contains("claw"));
                    if (isHand) handItems.Add(item); else bodyItems.Add(item);
                }
            }

            Mesh bodyMesh = BuildCombinedMesh(mdl, rest, false, bodyItems, key + "_body", meshDir, key, "body", out var bodyMats);
            AddSkinnedRenderer(root.transform, "z_body", bodyMesh, bodyMats, bones, bones.Length > 0 ? bones[0] : root.transform);
            if (handItems.Count > 0)
            {
                Mesh handsMesh = BuildCombinedMesh(mdl, rest, false, handItems, key + "_hands", meshDir, key, "hands", out var handMats);
                AddSkinnedRenderer(root.transform, "z_hands", handsMesh, handMats, bones, bones.Length > 0 ? bones[0] : root.transform);
            }

            // animation clips
            string animDir = assetDir + "/Animations";
            var states = new List<KeyValuePair<string, AnimationClip>>();
            if (!humanoid)
            {
                int run = FindSeq(mdl, "run");
                int atk = FindSeq(mdl, "attack");
                int die = FindSeq(mdl, "die1", "die");
                if (run < 0) run = idleSeq; if (atk < 0) atk = idleSeq; if (die < 0) die = idleSeq;
                states.Add(new KeyValuePair<string, AnimationClip>("Idle_1", CreateClip(mdl, rest, idleSeq, false, bones, root.transform, "Idle_1", animDir, true)));
                states.Add(new KeyValuePair<string, AnimationClip>("Run", CreateClip(mdl, rest, run, false, bones, root.transform, "Run", animDir, true)));
                states.Add(new KeyValuePair<string, AnimationClip>("Attack_1", CreateClip(mdl, rest, atk, false, bones, root.transform, "Attack_1", animDir, false)));
                states.Add(new KeyValuePair<string, AnimationClip>("death_1", CreateClip(mdl, rest, die, false, bones, root.transform, "death_1", animDir, false)));
                AttachAnimator(root, assetDir + "/" + key + ".controller", states, "Idle_1", assetDir + "/Avatar");
            }
            else if (kind == ZombieKind.Normal)
            {
                int walk = FindSeq(mdl, "walk");
                int atk = FindSeq(mdl, "attack1", "attack");
                int die = FindSeq(mdl, "dieheadshot", "diesimple", "die");
                if (walk < 0) walk = idleSeq; if (atk < 0) atk = idleSeq; if (die < 0) die = idleSeq;
                var idleClip = CreateClip(mdl, rest, idleSeq, false, bones, root.transform, "Idle 01", animDir, true);
                var walkClip = CreateClip(mdl, rest, walk, false, bones, root.transform, "Walk fwd 01", animDir, true);
                var walk2Clip = CreateClip(mdl, rest, walk, false, bones, root.transform, "Walk fwd 02", animDir, true);
                var atkClip = CreateClip(mdl, rest, atk, false, bones, root.transform, "Strike 01", animDir, false);
                var dieClip = CreateClip(mdl, rest, die, false, bones, root.transform, "Damage", animDir, false);
                states.Add(new KeyValuePair<string, AnimationClip>("Idle 01", idleClip));
                states.Add(new KeyValuePair<string, AnimationClip>("Walk fwd 01", walkClip));
                states.Add(new KeyValuePair<string, AnimationClip>("Walk fwd 02", walk2Clip));
                states.Add(new KeyValuePair<string, AnimationClip>("Strike 01", atkClip));
                states.Add(new KeyValuePair<string, AnimationClip>("Damage", dieClip));
                AttachAnimator(root, assetDir + "/" + key + ".controller", states, "Idle 01", assetDir + "/Avatar");
            }
            else if (kind == ZombieKind.Class)
            {
                int walk = FindSeq(mdl, "walk");
                int atk = FindSeq(mdl, "attack1", "attack");
                int die = FindSeq(mdl, "dieheadshot", "diesimple", "die");
                if (walk < 0) walk = idleSeq; if (atk < 0) atk = idleSeq; if (die < 0) die = idleSeq;
                states.Add(new KeyValuePair<string, AnimationClip>("Idle", CreateClip(mdl, rest, idleSeq, false, bones, root.transform, "Idle", animDir, true)));
                states.Add(new KeyValuePair<string, AnimationClip>("Walk", CreateClip(mdl, rest, walk, false, bones, root.transform, "Walk", animDir, true)));
                states.Add(new KeyValuePair<string, AnimationClip>("Attack", CreateClip(mdl, rest, atk, false, bones, root.transform, "Attack", animDir, false)));
                states.Add(new KeyValuePair<string, AnimationClip>("Death", CreateClip(mdl, rest, die, false, bones, root.transform, "Death", animDir, false)));
                AttachAnimator(root, assetDir + "/" + key + ".controller", states, "Idle", assetDir + "/Avatar");
            }
            else // Mother
            {
                int walk = FindSeq(mdl, "walk");
                int atk = FindSeq(mdl, "attack1", "attack");
                int flinch = FindSeq(mdl, "flinchsmall", "flinch");
                int die = FindSeq(mdl, "diesimple", "die");
                if (walk < 0) walk = idleSeq; if (atk < 0) atk = idleSeq; if (flinch < 0) flinch = idleSeq; if (die < 0) die = idleSeq;
                states.Add(new KeyValuePair<string, AnimationClip>("NecroZomb_Idle1_", CreateClip(mdl, rest, idleSeq, false, bones, root.transform, "NecroZomb_Idle1_", animDir, true)));
                states.Add(new KeyValuePair<string, AnimationClip>("NecroZomb_Run1", CreateClip(mdl, rest, walk, false, bones, root.transform, "NecroZomb_Run1", animDir, true)));
                states.Add(new KeyValuePair<string, AnimationClip>("NecroZomb_Hit1", CreateClip(mdl, rest, atk, false, bones, root.transform, "NecroZomb_Hit1", animDir, false)));
                states.Add(new KeyValuePair<string, AnimationClip>("NecroZomb_GetHit1", CreateClip(mdl, rest, flinch, false, bones, root.transform, "NecroZomb_GetHit1", animDir, false)));
                states.Add(new KeyValuePair<string, AnimationClip>("NecroZomb_Dead1", CreateClip(mdl, rest, die, false, bones, root.transform, "NecroZomb_Dead1", animDir, false)));
                AttachAnimator(root, assetDir + "/" + key + ".controller", states, "NecroZomb_Idle1_", assetDir + "/Avatar");
            }

            SavePrefab(root, prefabPath);
            log.AppendLine($"  zombie {key}: bones={nb} bodyTris={bodyMesh.triangles.Length / 3} handTris={(handItems.Count > 0 ? 1 : 0)} -> {prefabPath}\n");
        }

        public static string BuildZombies()
        {
            var log = new System.Text.StringBuilder();
            try
            {
                string zombiePath = Path.Combine(CsRoot, @"valve\models\zombie.mdl");
                string houndPath = Path.Combine(CsRoot, @"valve\models\houndeye.mdl");
                BuildZombiePrefab(zombiePath, "Assets/Resources/Zombies/Zombie_Man.prefab", "Zombie_Man", ZombieKind.Normal, ref log);
                BuildZombiePrefab(zombiePath, "Assets/Resources/Zombies/NecroZomb_Mother.prefab", "NecroZomb_Mother", ZombieKind.Mother, ref log);
                BuildZombiePrefab(zombiePath, "Assets/Resources/Zombies/ShadowBarbie.prefab", "ShadowBarbie", ZombieKind.Class, ref log);
                BuildZombiePrefab(zombiePath, "Assets/Resources/Zombies/Butcher.prefab", "Butcher", ZombieKind.Class, ref log);
                BuildZombiePrefab(zombiePath, "Assets/Resources/Zombies/Witch.prefab", "Witch", ZombieKind.Class, ref log);
                BuildZombiePrefab(houndPath, "Assets/Resources/Zombies/Zombie_Hound.prefab", "Zombie_Hound", ZombieKind.Hound, ref log);
                AssetDatabase.SaveAssets();
                return "BuildZombies OK\n" + log;
            }
            catch (Exception e)
            {
                return "BuildZombies FAILED: " + e + "\n" + log;
            }
        }

        // ------------------------------------------------------------------ person (merc) builder

        public static string BuildPerson()
        {
            var log = new System.Text.StringBuilder();
            try
            {
                string mdlPath = Path.Combine(CsRoot, @"cstrike_hd\models\player\urban\urban.mdl");
                if (!File.Exists(mdlPath)) mdlPath = Path.Combine(CsRoot, @"cstrike_hd\models\player\terror\terror.mdl");
                var mdl = MdlFile.Load(mdlPath);
                var rest = ComputeRest(mdl, false);
                var names = MakeUniqueNames(mdl, null);

                var root = new GameObject("Arch");
                var sceneRoot = new GameObject("Scene Root");
                sceneRoot.transform.SetParent(root.transform, false);
                sceneRoot.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

                int idleSeq = FindSeq(mdl, "idle1", "idle");
                int walkSeq = FindSeq(mdl, "walk", "run");
                int jumpSeq = FindSeq(mdl, "jump");
                int crouchIdleSeq = FindSeq(mdl, "crouch_idle", "crouchidle");
                int crouchWalkSeq = FindSeq(mdl, "crouchrun", "crouch_run");
                int shootSeq = FindSeq(mdl, "ref_shoot_ak47", "ref_shoot_rifle", "ref_shoot_carbine", "ref_shoot_mp5");
                int reloadSeq = FindSeq(mdl, "ref_reload_ak47", "ref_reload_rifle", "ref_reload_carbine", "ref_reload_mp5");
                int crouchShootSeq = FindSeq(mdl, "crouch_shoot_ak47", "crouch_shoot_rifle", "crouch_shoot_carbine");
                int crouchReloadSeq = FindSeq(mdl, "crouch_reload_ak47", "crouch_reload_rifle");
                if (idleSeq < 0) idleSeq = 0;
                if (walkSeq < 0) walkSeq = idleSeq;
                if (jumpSeq < 0) jumpSeq = idleSeq;
                if (crouchIdleSeq < 0) crouchIdleSeq = idleSeq;
                if (crouchWalkSeq < 0) crouchWalkSeq = crouchIdleSeq;
                if (shootSeq < 0) shootSeq = idleSeq;
                if (reloadSeq < 0) reloadSeq = idleSeq;
                if (crouchShootSeq < 0) crouchShootSeq = crouchIdleSeq;
                if (crouchReloadSeq < 0) crouchReloadSeq = crouchIdleSeq;
                const int StraightAimBlend = 4; // ref_* sequences carry 9 aim blends across -90..90 deg; 4 = centre

                var nb = mdl.Bones.Count;
                var initPos = new Vector3[nb]; var initRot = new Quaternion[nb];
                ComputeFramePose(mdl, rest, idleSeq, 0, false, initPos, initRot, true);
                var bones = BuildSkeleton(mdl, sceneRoot.transform, initPos, initRot, names);

                string key = "Arch";
                string assetDir = ArtRoot + "/" + key;
                string meshDir = assetDir + "/Meshes";
                if (!MaterialCache.ContainsKey(key)) MaterialCache[key] = new Dictionary<int, Material>();
                var items = new List<MeshItem>();
                foreach (var part in mdl.Parts)
                {
                    if (part.models.Count == 0) continue;
                    var model = part.models[0];
                    foreach (var inst in model.meshes) items.Add(new MeshItem { model = model, inst = inst });
                }
                Mesh mesh = BuildCombinedMesh(mdl, rest, false, items, key + "_body", meshDir, key, "body", out var mats);
                AddSkinnedRenderer(sceneRoot.transform, "body", mesh, mats, bones, bones.Length > 0 ? bones[0] : sceneRoot.transform);

                // rifle hand alias
                Transform rHand = null;
                for (int i = 0; i < names.Length; i++)
                    if (names[i].ToLowerInvariant().Contains("r hand") || names[i].ToLowerInvariant().Contains("r_hand") || names[i].ToLowerInvariant().Contains("righthand")) { rHand = bones[i]; break; }
                if (rHand != null)
                {
                    var alias = new GameObject("M-bone R Hand");
                    alias.transform.SetParent(rHand, false);
                }

                string animDir = assetDir + "/Animations";
                // Locomotion clips (walk/jump) leave the arms at the T-pose rest in the HD model, so their arm
                // bones always take the idle stance. ref_* clips only carry a valid upper body; their legs take
                // the base stance (standing idle or crouch idle) to keep the feet planted.
                var idleClip = CreateClip(mdl, rest, idleSeq, false, bones, root.transform, "Idle", animDir, true, true);
                var walkClip = CreateClip(mdl, rest, walkSeq, false, bones, root.transform, "Walk", animDir, true, true, idleSeq, 0, FallbackArms);
                var jumpClip = CreateClip(mdl, rest, jumpSeq, false, bones, root.transform, "Jump", animDir, false, true, idleSeq, 0, FallbackArms);
                var crouchIdleClip = CreateClip(mdl, rest, crouchIdleSeq, false, bones, root.transform, "CrouchIdle", animDir, true, true, idleSeq);
                var crouchWalkClip = CreateClip(mdl, rest, crouchWalkSeq, false, bones, root.transform, "CrouchWalk", animDir, true, true, crouchIdleSeq);
                const int RefBodyMask = FallbackLegs | FallbackRoot; // ref/crouch_* clips carry only a valid upper body
                var shootClip = CreateClip(mdl, rest, shootSeq, false, bones, root.transform, "Shoot", animDir, false, true, idleSeq, StraightAimBlend, RefBodyMask);
                var reloadClip = CreateClip(mdl, rest, reloadSeq, false, bones, root.transform, "Reload", animDir, false, true, idleSeq, 0, RefBodyMask);
                var crouchShootClip = CreateClip(mdl, rest, crouchShootSeq, false, bones, root.transform, "CrouchShoot", animDir, false, true, crouchIdleSeq, StraightAimBlend, RefBodyMask);
                var crouchReloadClip = CreateClip(mdl, rest, crouchReloadSeq, false, bones, root.transform, "CrouchReload", animDir, false, true, crouchIdleSeq, 0, RefBodyMask);
                var states = new List<KeyValuePair<string, AnimationClip>>
                {
                    new KeyValuePair<string, AnimationClip>("Idle", idleClip),
                    new KeyValuePair<string, AnimationClip>("Walk", walkClip),
                    new KeyValuePair<string, AnimationClip>("Jump", jumpClip),
                    new KeyValuePair<string, AnimationClip>("CrouchIdle", crouchIdleClip),
                    new KeyValuePair<string, AnimationClip>("CrouchWalk", crouchWalkClip),
                    new KeyValuePair<string, AnimationClip>("Shoot", shootClip),
                    new KeyValuePair<string, AnimationClip>("Reload", reloadClip),
                    new KeyValuePair<string, AnimationClip>("CrouchShoot", crouchShootClip),
                    new KeyValuePair<string, AnimationClip>("CrouchReload", crouchReloadClip),
                };
                AttachAnimator(root, "Assets/Resources/dawn/Characters/Person-Loco.controller", states, "Idle", assetDir + "/Avatar", "Walk");

                SavePrefab(root, "Assets/Resources/dawn/Characters/Arch.prefab");
                AssetDatabase.SaveAssets();
                log.AppendLine($"  person Arch: bones={nb} tris={mesh.triangles.Length / 3} -> Assets/Resources/dawn/Characters/Arch.prefab\n");
                return "BuildPerson OK\n" + log;
            }
            catch (Exception e)
            {
                return "BuildPerson FAILED: " + e + "\n" + log;
            }
        }

        public static string BuildAll()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(BuildZombies());
            sb.AppendLine(BuildPerson());
            sb.AppendLine(BuildWeapons());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return sb.ToString();
        }
    }
}






















