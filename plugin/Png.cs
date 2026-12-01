using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;

namespace HoofprintHorseFair;

/// <summary>Small PNG reader (8-bit RGB/RGBA, not interlaced), so we don't depend on Unity's
/// ImageConversion, which this game's build may have stripped. Returns RGBA rows bottom-up, as Unity wants them.</summary>
static class Png
{
    public static (int w, int h, byte[] rgba) Load(string path) => Decode(File.ReadAllBytes(path), path);

    // decoding a big picture takes a noticeable moment: it runs on a worker thread (plain C# only, no Unity calls there),
    // one picture after the other, so several big pictures don't sit in memory at once next to other mods' textures
    static Task tail = Task.CompletedTask;
    static readonly object gate = new();

    public static Task<(int w, int h, byte[] rgba)> LoadAsync(string path)
    {
        lock (gate)
        {
            var t = tail.ContinueWith(_ => Load(path), TaskScheduler.Default);
            tail = t;
            return t;
        }
    }

    /// <summary>Main thread only: the decoded pixels as a texture (not readable, so its pixels live only on the GPU).</summary>
    public static Texture2D ToTexture(int w, int h, byte[] rgba, string name)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(rgba, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { tex.LoadRawTextureDataImpl(pin.AddrOfPinnedObject(), (ulong)rgba.Length); }
        finally { pin.Free(); }
        tex.Apply(false, true);
        tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
        tex.name = name;
        return tex;
    }

    /// <summary>Frees a texture/sprite we made (DontUnloadUnusedAsset keeps them alive until destroyed).</summary>
    public static void Free(Sprite s, Texture2D t)
    {
        if (s != null) UnityEngine.Object.Destroy(s);
        if (t != null) UnityEngine.Object.Destroy(t);
    }

    public static (int w, int h, byte[] rgba) Decode(byte[] b, string path = "image")
    {
        if (b.Length < 8 || b[0] != 0x89 || b[1] != (byte)'P') throw new InvalidDataException("not a PNG: " + path);
        int w = 0, h = 0, type = 0;
        var idat = new MemoryStream();
        int p = 8;
        while (p + 8 <= b.Length)
        {
            int len = (b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3];
            string t = System.Text.Encoding.ASCII.GetString(b, p + 4, 4);
            int d = p + 8;
            if (t == "IHDR")
            {
                w = BE(b, d); h = BE(b, d + 4);
                if (b[d + 8] != 8) throw new InvalidDataException("only 8-bit PNG: " + path);
                type = b[d + 9];
                if (b[d + 12] != 0) throw new InvalidDataException("interlaced PNG: " + path);
                if (type != 2 && type != 6) throw new InvalidDataException("PNG must be RGB or RGBA: " + path);
            }
            else if (t == "IDAT") idat.Write(b, d, len);
            else if (t == "IEND") break;
            p = d + len + 4;
        }
        int bpp = type == 6 ? 4 : 3, stride = w * bpp;
        var raw = new byte[(stride + 1) * h];
        idat.Position = 0;
        using (var z = new ZLibStream(idat, CompressionMode.Decompress))
        {
            int got = 0, n;
            while (got < raw.Length && (n = z.Read(raw, got, raw.Length - got)) > 0) got += n;
        }
        var cur = new byte[stride];
        var prev = new byte[stride];
        var outp = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            int f = raw[y * (stride + 1)];
            Buffer.BlockCopy(raw, y * (stride + 1) + 1, cur, 0, stride);
            for (int i = 0; i < stride; i++)
            {
                int a = i >= bpp ? cur[i - bpp] : 0, up = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
                cur[i] = f switch
                {
                    1 => (byte)(cur[i] + a),
                    2 => (byte)(cur[i] + up),
                    3 => (byte)(cur[i] + ((a + up) >> 1)),
                    4 => (byte)(cur[i] + Paeth(a, up, c)),
                    _ => cur[i],
                };
            }
            int row = (h - 1 - y) * w * 4;       // flip: Unity textures start at the bottom
            for (int x = 0; x < w; x++)
            {
                outp[row + x * 4] = cur[x * bpp];
                outp[row + x * 4 + 1] = cur[x * bpp + 1];
                outp[row + x * 4 + 2] = cur[x * bpp + 2];
                outp[row + x * 4 + 3] = bpp == 4 ? cur[x * bpp + 3] : (byte)255;
            }
            (prev, cur) = (cur, prev);
        }
        return (w, h, outp);
    }

    static int BE(byte[] b, int i) => (b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3];

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
