using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace DawnEditor
{
    public class MdlBone
    {
        public string name;
        public int parent;
        public float[] value = new float[6]; // pos xyz, rot xyz (radians)
        public float[] scale = new float[6];
    }

    public class MdlSeq
    {
        public string label;
        public float fps;
        public int flags;
        public int activity;
        public int numframes;
        public int numblends;
        public int animindex;
        public int seqgroup;
    }

    public class MdlTexture
    {
        public string name;
        public int flags;
        public int width;
        public int height;
        public int index;
    }

    public class MdlMesh
    {
        public int numtris;
        public int triindex;
        public int skinref;
        public int numnorms;
        public int normindex;
    }

    public class MdlCorner
    {
        public int vertex;
        public int normal;
        public float s;
        public float t;
    }

    public class MdlMeshInstance
    {
        public MdlMesh mesh;
        public int textureIndex;
        public List<MdlCorner> corners = new List<MdlCorner>();
        public List<int> triCorners = new List<int>(); // 3 corner indices per triangle
        public bool normalizedUv;
        public int stripCount;
        public int fanCount;
    }

    public class MdlModel
    {
        public string name;
        public int nummesh;
        public int meshindex;
        public int numverts;
        public int vertinfoindex;
        public int vertindex;
        public int numnorms;
        public int norminfoindex;
        public int normindex;
        public Vector3[] verts; // bone-local
        public byte[] vertBone;
        public Vector3[] norms; // bone-local
        public byte[] normBone;
        public List<MdlMeshInstance> meshes = new List<MdlMeshInstance>();
    }

    public class MdlPart
    {
        public string name;
        public List<MdlModel> models = new List<MdlModel>();
    }

    /// <summary>
    /// GoldSrc studio model (version 10) reader: geometry, palette textures, bones and compressed bone animation.
    /// Triangle data is stored as run-length strips/fans: short n followed by |n| 8-byte corners (vertex, normal, s, t).
    /// n > 0: triangle strip; n < 0: triangle fan; n == 0: end of mesh block.
    /// </summary>
    public class MdlFile
    {
        public string FilePath;
        public string FileName;
        public byte[] Data;
        public byte[] TexData; // same as Data unless textures live in the companion T model
        public List<MdlBone> Bones = new List<MdlBone>();
        public List<MdlSeq> Seqs = new List<MdlSeq>();
        public List<MdlTexture> Textures = new List<MdlTexture>();
        public int[] SkinFamily0 = new int[0];
        public int NumSkinRef;
        public List<MdlPart> Parts = new List<MdlPart>();

        static int I(byte[] b, int o) => BitConverter.ToInt32(b, o);
        static short S(byte[] b, int o) => BitConverter.ToInt16(b, o);
        static ushort US(byte[] b, int o) => BitConverter.ToUInt16(b, o);
        static float F(byte[] b, int o) => BitConverter.ToSingle(b, o);

        static string CStr(byte[] b, int o, int max)
        {
            int end = o;
            while (end < o + max && end < b.Length && b[end] != 0) end++;
            return Encoding.ASCII.GetString(b, o, end - o);
        }

        public static MdlFile Load(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException(path);
            var mdl = new MdlFile { FilePath = path, FileName = Path.GetFileName(path) };
            var d = File.ReadAllBytes(path);
            mdl.Data = d;
            if (d.Length < 244 || I(d, 0) != 0x54534449) throw new InvalidDataException("Not a GoldSrc MDL: " + path);

            // bones
            int nb = I(d, 140), bo = I(d, 144);
            for (int i = 0; i < nb; i++)
            {
                int o = bo + i * 112;
                var bone = new MdlBone { name = CStr(d, o, 32), parent = I(d, o + 32) };
                for (int k = 0; k < 6; k++) bone.value[k] = F(d, o + 64 + k * 4);
                for (int k = 0; k < 6; k++) bone.scale[k] = F(d, o + 88 + k * 4);
                mdl.Bones.Add(bone);
            }

            // sequences
            int ns = I(d, 164), sq = I(d, 168);
            for (int i = 0; i < ns; i++)
            {
                int o = sq + i * 176;
                mdl.Seqs.Add(new MdlSeq
                {
                    label = CStr(d, o, 32),
                    fps = F(d, o + 32),
                    flags = I(d, o + 36),
                    activity = I(d, o + 40),
                    numframes = I(d, o + 56),
                    numblends = I(d, o + 120),
                    animindex = I(d, o + 124),
                    seqgroup = I(d, o + 156)
                });
            }

            // textures: may live in companion T model
            byte[] texContainer = d;
            int ntex = I(d, 180), to = I(d, 184);
            if (ntex == 0)
            {
                string dir = Path.GetDirectoryName(path);
                string bas = Path.Combine(dir, Path.GetFileNameWithoutExtension(path));
                string[] cands = { bas + "T.mdl", bas + "t.mdl" };
                foreach (var c in cands)
                {
                    if (File.Exists(c))
                    {
                        byte[] tb = File.ReadAllBytes(c);
                        if (I(tb, 180) > 0)
                        {
                            texContainer = tb;
                            ntex = I(tb, 180);
                            to = I(tb, 184);
                            break;
                        }
                    }
                }
            }
            mdl.TexData = texContainer;
            for (int i = 0; i < ntex; i++)
            {
                int o = to + i * 80;
                mdl.Textures.Add(new MdlTexture
                {
                    name = CStr(texContainer, o, 64),
                    flags = I(texContainer, o + 64),
                    width = I(texContainer, o + 68),
                    height = I(texContainer, o + 72),
                    index = I(texContainer, o + 76)
                });
            }

            // skins (family 0)
            if (texContainer.Length >= 244)
            {
                mdl.NumSkinRef = I(texContainer, 192);
                int nfam = I(texContainer, 196), so = I(texContainer, 200);
                if (mdl.NumSkinRef > 0 && nfam > 0 && so > 0)
                {
                    mdl.SkinFamily0 = new int[mdl.NumSkinRef];
                    for (int i = 0; i < mdl.NumSkinRef; i++) mdl.SkinFamily0[i] = S(texContainer, so + i * 2);
                }
            }
            if (mdl.SkinFamily0.Length == 0 && mdl.Textures.Count > 0)
            {
                mdl.SkinFamily0 = new int[mdl.Textures.Count];
                for (int i = 0; i < mdl.SkinFamily0.Length; i++) mdl.SkinFamily0[i] = Math.Min(i, mdl.Textures.Count - 1);
            }

            // body parts
            int nbp = I(d, 204), bpo = I(d, 208);
            for (int i = 0; i < nbp; i++)
            {
                int o = bpo + i * 76;
                var part = new MdlPart { name = CStr(d, o, 64) };
                int nmodels = I(d, o + 64), mi = I(d, o + 72);
                for (int m = 0; m < nmodels; m++)
                {
                    int mo = mi + m * 112;
                    var model = new MdlModel
                    {
                        name = CStr(d, mo, 64),
                        nummesh = I(d, mo + 72), meshindex = I(d, mo + 76),
                        numverts = I(d, mo + 80), vertinfoindex = I(d, mo + 84), vertindex = I(d, mo + 88),
                        numnorms = I(d, mo + 92), norminfoindex = I(d, mo + 96), normindex = I(d, mo + 100)
                    };
                    if (model.numverts > 0)
                    {
                        model.verts = new Vector3[model.numverts];
                        model.vertBone = new byte[model.numverts];
                        for (int v = 0; v < model.numverts; v++)
                        {
                            int vo = model.vertindex + v * 12;
                            model.verts[v] = new Vector3(F(d, vo), F(d, vo + 4), F(d, vo + 8));
                            model.vertBone[v] = model.vertinfoindex + v < d.Length ? d[model.vertinfoindex + v] : (byte)0;
                        }
                    }
                    if (model.numnorms > 0)
                    {
                        model.norms = new Vector3[model.numnorms];
                        model.normBone = new byte[model.numnorms];
                        for (int v = 0; v < model.numnorms; v++)
                        {
                            int no = model.normindex + v * 12;
                            model.norms[v] = new Vector3(F(d, no), F(d, no + 4), F(d, no + 8));
                            model.normBone[v] = model.norminfoindex + v < d.Length ? d[model.norminfoindex + v] : (byte)0;
                        }
                    }
                    for (int k = 0; k < model.nummesh; k++)
                    {
                        int me = model.meshindex + k * 20;
                        var mesh = new MdlMesh
                        {
                            numtris = I(d, me),
                            triindex = I(d, me + 4),
                            skinref = I(d, me + 8),
                            numnorms = I(d, me + 12),
                            normindex = I(d, me + 16)
                        };
                        int tex = mesh.skinref >= 0 && mesh.skinref < mdl.SkinFamily0.Length ? mdl.SkinFamily0[mesh.skinref] : 0;
                        if (mdl.Textures.Count > 0) tex = Math.Max(0, Math.Min(mdl.Textures.Count - 1, tex));
                        var inst = new MdlMeshInstance { mesh = mesh, textureIndex = tex };
                        DecodeMeshBlock(d, mesh, model, inst);
                        model.meshes.Add(inst);
                    }
                    part.models.Add(model);
                }
                mdl.Parts.Add(part);
            }
            return mdl;
        }

        static void DecodeMeshBlock(byte[] d, MdlMesh mesh, MdlModel model, MdlMeshInstance inst)
        {
            int p = mesh.triindex;
            if (p <= 0 || p + 2 > d.Length) return;
            int guard = 0;
            while (p + 2 <= d.Length && guard++ < 4096)
            {
                short n = S(d, p);
                p += 2;
                if (n == 0) break;
                bool strip = n > 0;
                int cnt = Math.Abs((int)n);
                if (cnt < 3 || cnt > 4000 || p + cnt * 8 > d.Length) break;
                int baseCorner = inst.corners.Count;
                bool normalized = false;
                for (int i = 0; i < cnt; i++)
                {
                    int o = p + i * 8;
                    var c = new MdlCorner
                    {
                        vertex = S(d, o),
                        normal = S(d, o + 2),
                        s = S(d, o + 4),
                        t = S(d, o + 6)
                    };
                    if (Math.Abs(c.s) > 4096 || Math.Abs(c.t) > 4096) normalized = true;
                    inst.corners.Add(c);
                }
                p += cnt * 8;
                if (normalized) inst.normalizedUv = true;
                if (strip)
                {
                    inst.stripCount++;
                    for (int i = 0; i + 2 < cnt; i++)
                    {
                        if ((i & 1) == 0) { inst.triCorners.Add(baseCorner + i); inst.triCorners.Add(baseCorner + i + 1); inst.triCorners.Add(baseCorner + i + 2); }
                        else { inst.triCorners.Add(baseCorner + i + 1); inst.triCorners.Add(baseCorner + i); inst.triCorners.Add(baseCorner + i + 2); }
                    }
                }
                else
                {
                    inst.fanCount++;
                    for (int i = 1; i + 1 < cnt; i++)
                    {
                        inst.triCorners.Add(baseCorner);
                        inst.triCorners.Add(baseCorner + i);
                        inst.triCorners.Add(baseCorner + i + 1);
                    }
                }
            }
            // corner index sanitisation against model arrays is done by the importer
        }

        /// <summary>
        /// Reads one compressed animation channel value.
        /// Sequences with numblends > 1 store one 12-byte-per-bone offset table per blend
        /// (animindex + blend * numBones * 12); each table's offsets are relative to that table.
        /// </summary>
        public bool TryGetAnimatedValue(int seqIndex, int boneIndex, int channel, int frame, out float raw, int blend = 0)
        {
            raw = 0f;
            if (seqIndex < 0 || seqIndex >= Seqs.Count) return false;
            var seq = Seqs[seqIndex];
            if (seq.seqgroup != 0 || seq.animindex <= 0) return false;
            int blendIdx = seq.numblends > 1 ? Math.Max(0, Math.Min(seq.numblends - 1, blend)) : 0;
            int boneTable = seq.animindex + blendIdx * Bones.Count * 12 + boneIndex * 12;
            if (boneTable + 12 > Data.Length) return false;
            int off = US(Data, boneTable + channel * 2);
            if (off == 0) return false;
            int p = boneTable + off;
            int remaining = frame;
            int guard = 0;
            while (p + 2 <= Data.Length && guard++ < 4096)
            {
                int valid = Data[p];
                int total = Data[p + 1];
                if (total <= 0) return false;
                if (remaining < total)
                {
                    int idx = Math.Min(remaining, Math.Max(0, valid - 1));
                    int valPos = p + 2 + idx * 2;
                    if (valPos + 2 > Data.Length) return false;
                    raw = BitConverter.ToInt16(Data, valPos);
                    return true;
                }
                remaining -= total;
                p += 2 + valid * 2;
            }
            return false;
        }

        /// <summary>Decode palette texture into RGBA32 bytes (row 0 = top).</summary>
        public byte[] DecodeTextureRgba(int textureIndex)
        {
            var t = Textures[textureIndex];
            int w = t.width, h = t.height;
            var rgba = new byte[w * h * 4];
            byte[] buf = TexData;
            int baseIdx = t.index;
            int palIdx = baseIdx + w * h;
            if (baseIdx < 0 || palIdx + 768 > buf.Length)
            {
                for (int i = 0; i < w * h; i++) { rgba[i * 4] = 255; rgba[i * 4 + 1] = 0; rgba[i * 4 + 2] = 255; rgba[i * 4 + 3] = 255; }
                return rgba;
            }
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int src = buf[baseIdx + y * w + x];
                    int d = (y * w + x) * 4;
                    rgba[d] = buf[palIdx + src * 3];
                    rgba[d + 1] = buf[palIdx + src * 3 + 1];
                    rgba[d + 2] = buf[palIdx + src * 3 + 2];
                    rgba[d + 3] = 255;
                }
            }
            if ((t.flags & 0x0002) != 0 || (t.flags & 0x0001) != 0)
            {
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        if (buf[baseIdx + y * w + x] == 255) rgba[(y * w + x) * 4 + 3] = 0;
                    }
                }
            }
            return rgba;
        }
    }
}
