using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

static class Program
{
    static byte[] data;
    static int I(byte[] d, int o) => BitConverter.ToInt32(d, o);
    static short S(byte[] d, int o) => BitConverter.ToInt16(d, o);
    static float F(byte[] d, int o) => BitConverter.ToSingle(d, o);

    static string CStr(byte[] d, int off, int max)
    {
        int end = off;
        while (end < off + max && d[end] != 0) end++;
        return Encoding.ASCII.GetString(d, off, end - off);
    }

    static void Main(string[] args)
    {
        if (args.Length == 0) { Console.WriteLine("usage"); return; }
        if (args[0] == "uv") { Uv(args); return; }
        if (args[0] == "blocks") { Blocks(args); return; }
        foreach (var p in args) Inspect(p);
    }

    static void Inspect(string path)
    {
        Console.WriteLine("=== " + path);
        if (!File.Exists(path)) { Console.WriteLine("NOT FOUND"); return; }
        var d = File.ReadAllBytes(path); data = d;
        Console.WriteLine($"size={d.Length} id={Encoding.ASCII.GetString(d, 0, 4)} v={I(d, 4)} name={CStr(d, 8, 64)}");
        Console.WriteLine($"bones={I(d, 140)} seqs={I(d, 164)} textures={I(d, 180)} skins={I(d, 192)}x{I(d, 192 + 4)} bodyparts={I(d, 204)}"); int nb=I(d,140),bo=I(d,144),ns=I(d,164),sq=I(d,168); for(int i=0;i<nb;i++) Console.Write(CStr(d,bo+i*112,32)+"|"); Console.WriteLine(); for(int i=0;i<ns;i++){ string lb=CStr(d,sq+i*176,32); if(lb.Length>0) Console.Write(lb+"|"); } Console.WriteLine();
    }

    static void Uv(string[] args)
    {
        var main = File.ReadAllBytes(args[1]);
        byte[] texData = null; int ntex = I(main, 180), to = I(main, 184);
        if (ntex == 0 && args.Length > 2)
        {
            texData = File.ReadAllBytes(args[2]); ntex = I(texData, 180); to = I(texData, 184);
        }
        int nb = I(main, 140), bo = I(main, 144); int nskinref = I(main, 192), shine = I(main, 200); if (texData != null) { shine = I(texData, 200); }
        int nbp = I(main, 204), bpo = I(main, 208);
        for (int i = 0; i < nbp; i++)
        {
            int o = bpo + i * 76; int nmodels = I(main, o + 64), mi = I(main, o + 72);
            for (int m = 0; m < nmodels; m++)
            {
                int mo = mi + m * 112; int nummesh = I(main, mo + 72), meshidx = I(main, mo + 76);
                Console.WriteLine($"  part{i} model{m} type={I(main, mo + 64)} meshes={nummesh}");
                for (int k = 0; k < nummesh; k++)
                {
                    int me = meshidx + k * 20; int ntri = I(main, me), ti = I(main, me + 4), sr = I(main, me + 8);
                    int tex = (texData != null ? S(texData, shine + sr * 2) : S(main, shine + sr * 2)); if (tex < 0 || tex >= ntex) tex = 0;
                    int tw = 1, th = 1;
                    if (texData != null) { tw = I(texData, to + tex * 80 + 68); th = I(texData, to + tex * 80 + 72); }
                    else { tw = I(main, to + tex * 80 + 68); th = I(main, to + tex * 80 + 72); }
                    int smin = 32767, smax = -32768, tmin = 32767, tmax = -32768;
                    for (int tr = 0; tr < ntri; tr++)
                    {
                        for (int v = 0; v < 3; v++)
                        {
                            int tv = ti + (tr * 3 + v) * 8; if (tv + 8 > main.Length) continue;
                            int sv = S(main, tv + 4), tvv = S(main, tv + 6);
                            smin = Math.Min(smin, sv); smax = Math.Max(smax, sv);
                            tmin = Math.Min(tmin, tvv); tmax = Math.Max(tmax, tvv);
                        }
                    }
                    if (true)
                        Console.WriteLine($"    mesh{k} tex{tex} {tw}x{th} s[{smin},{smax}] t[{tmin},{tmax}] tex={smax/(float)tw:F2}/{tmax/(float)th:F2} n256={smax/256f:F2}/{tmax/256f:F2} 16={smax/16f/tw:F2}/{tmax/16f/th:F2}");
                }
            }
        }
    }

    static void Blocks(string[] args)
    {
        var d = File.ReadAllBytes(args[1]); data = d;
        int nb = I(d, 140), bo = I(d, 144), ns = I(d, 164), sq = I(d, 168);
        var combos = new Dictionary<string, int>();
        for (int s = 0; s < ns; s++)
        {
            int so = sq + s * 176; string lbl = CStr(d, so, 32);
            int numframes = I(d, so + 56), anim = I(d, so + 124);
            if (anim <= 0 || numframes <= 0) continue;
            for (int b = 0; b < nb; b++)
                for (int ch = 0; ch < 6; ch++)
                {
                    int offv = BitConverter.ToUInt16(d, anim + b * 12 + ch * 2);
                    if (offv == 0) continue;
                    int p = anim + b * 12 + offv; int sum = 0; int guard = 0;
                    while (sum < numframes && guard++ < 200)
                    {
                        int va = d[p], tot = d[p + 1];
                        string key = va + "/" + (tot == numframes ? "N" : tot.ToString());
                        combos[key] = (combos.TryGetValue(key, out int c) ? c : 0) + 1;
                        if (va != tot && va > 1 && lbl.Length > 0 && s < 3)
                        {
                            var sb = new StringBuilder();
                            for (int k = 0; k < va && k < 20; k++) sb.Append(BitConverter.ToInt16(d, p + 2 + k * 2)).Append(',');
                            Console.WriteLine($"  seq{s} '{lbl}' frames={numframes} b{b} ch{ch}: valid={va} total={tot} vals={sb}");
                        }
                        p += 2 + va * 2; sum += tot;
                    }
                }
        }
        foreach (var kv in combos) Console.WriteLine($"combo {kv.Key} x{kv.Value}");
    }
}




