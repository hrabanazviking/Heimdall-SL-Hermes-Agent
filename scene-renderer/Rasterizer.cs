using OpenMetaverse;
using OpenMetaverse.Assets;

namespace Heimdall.SceneRenderer;

/// <summary>A decoded RGBA texture, row 0 = TOP of image. Sample with (1-v).</summary>
public sealed class TextureImage
{
    public required byte[] Rgba;
    public required int Width;
    public required int Height;
    public (float r, float g, float b) Sample(float u, float v)
    {
        u -= MathF.Floor(u); v -= MathF.Floor(v);
        int x = Math.Min(Width - 1, (int)(u * Width));
        int y = Math.Min(Height - 1, (int)((1f - v) * Height));
        int i = (y * Width + x) * 4;
        return (Rgba[i] / 255f, Rgba[i + 1] / 255f, Rgba[i + 2] / 255f);
    }
}

public static class TextureLoader
{
    public static TextureImage Load(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".tga" => LoadTga(bytes),
            ".j2c" or ".jp2" or ".jpc" => LoadJ2c(bytes),
            ".bmp" => LoadBmp(bytes),
            _ => throw new NotSupportedException("texture format not in spike subset: " + ext),
        };
    }

    static TextureImage LoadTga(byte[] b)
    {
        int idLen = b[0]; int cmapType = b[1]; int type = b[2];
        if (cmapType != 0 || (type != 2 && type != 10)) throw new NotSupportedException("TGA type " + type);
        int w = b[12] | (b[13] << 8), h = b[14] | (b[15] << 8);
        int bpp = b[16]; bool topOrigin = (b[17] & 0x20) != 0;
        if (bpp != 24 && bpp != 32) throw new NotSupportedException("TGA bpp " + bpp);
        int px = bpp / 8; var rgba = new byte[w * h * 4];
        int src = 18 + idLen; int dst = 0;
        void PutPixel()
        {
            rgba[dst] = b[src + 2]; rgba[dst + 1] = b[src + 1]; rgba[dst + 2] = b[src];
            rgba[dst + 3] = px == 4 ? b[src + 3] : (byte)255; src += px; dst += 4;
        }
        if (type == 2) { for (int i = 0; i < w * h; i++) PutPixel(); }
        else
        {
            int count = w * h;
            while (count > 0)
            {
                int hdr = b[src++]; int n = (hdr & 0x7F) + 1;
                if ((hdr & 0x80) != 0) { int s0 = src; for (int i = 0; i < n; i++) { src = s0; PutPixel(); } src = s0 + px; count -= n; }
                else { for (int i = 0; i < n; i++) PutPixel(); count -= n; }
            }
        }
        if (!topOrigin)
        {
            var flipped = new byte[rgba.Length];
            for (int y = 0; y < h; y++) Array.Copy(rgba, y * w * 4, flipped, (h - 1 - y) * w * 4, w * 4);
            rgba = flipped;
        }
        return new TextureImage { Rgba = rgba, Width = w, Height = h };
    }

    static TextureImage LoadJ2c(byte[] bytes)
    {
        // HB-12's proven road: AssetTexture.Decode() (CoreJ2K) -> ManagedImage planes.
        var tex = new AssetTexture(UUID.Zero, bytes);
        if (!tex.Decode()) throw new InvalidDataException("AssetTexture.Decode failed");
        var img = tex.Image; int w = img.Width, h = img.Height;
        var rgba = new byte[w * h * 4];
        bool hasAlpha = img.Alpha != null && img.Alpha.Length == w * h;
        for (int i = 0; i < w * h; i++)
        {
            rgba[i * 4] = img.Red[i]; rgba[i * 4 + 1] = img.Green[i]; rgba[i * 4 + 2] = img.Blue[i];
            rgba[i * 4 + 3] = hasAlpha ? img.Alpha[i] : (byte)255;
        }
        return new TextureImage { Rgba = rgba, Width = w, Height = h };
    }

    static TextureImage LoadBmp(byte[] b)
    {
        if (b[0] != 'B' || b[1] != 'M') throw new InvalidDataException("not BMP");
        int off = BitConverter.ToInt32(b, 10);
        int w = BitConverter.ToInt32(b, 18), h = BitConverter.ToInt32(b, 22);
        int bpp = BitConverter.ToInt16(b, 28);
        if (bpp != 24 && bpp != 32) throw new NotSupportedException("BMP bpp " + bpp);
        bool topDown = h < 0; h = Math.Abs(h); int px = bpp / 8;
        int stride = (w * px + 3) & ~3;
        var rgba = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            int srcRow = topDown ? y : h - 1 - y;
            for (int x = 0; x < w; x++)
            {
                int s = off + srcRow * stride + x * px, d = (y * w + x) * 4;
                rgba[d] = b[s + 2]; rgba[d + 1] = b[s + 1]; rgba[d + 2] = b[s];
                rgba[d + 3] = px == 4 ? b[s + 3] : (byte)255;
            }
        }
        return new TextureImage { Rgba = rgba, Width = w, Height = h };
    }
}

public static class PngWriter
{
    // Dependency-free PNG (RGBA8, filter 0) — same house pattern as HB-12's OutfitPicture encoder.
    public static void Write(string path, byte[] rgba, int w, int h)
    {
        using var fs = File.Create(path);
        fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(w)).CopyTo(ihdr, 0);
        BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(h)).CopyTo(ihdr, 4);
        ihdr[8] = 8; ihdr[9] = 6;
        Chunk(fs, "IHDR", ihdr);
        using var ms = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(ms, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[w * 4 + 1];
            for (int y = 0; y < h; y++)
            {
                row[0] = 0;
                Array.Copy(rgba, y * w * 4, row, 1, w * 4);
                z.Write(row, 0, row.Length);
            }
        }
        Chunk(fs, "IDAT", ms.ToArray());
        Chunk(fs, "IEND", Array.Empty<byte>());
    }
    static void Chunk(Stream s, string type, byte[] data)
    {
        var len = BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(data.Length));
        s.Write(len); var tb = System.Text.Encoding.ASCII.GetBytes(type); s.Write(tb);
        s.Write(data);
        var crcData = new byte[tb.Length + data.Length]; tb.CopyTo(crcData, 0); data.CopyTo(crcData, tb.Length);
        s.Write(BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder((int)Crc32(crcData))));
    }
    static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return crc ^ 0xFFFFFFFF;
    }
}

/// <summary>One world-space triangle ready for rasterization.</summary>
public struct Tri
{
    public Vector3 A, B, C;
    public Vector2 UvA, UvB, UvC;
    public Color4 Color;
    public TextureImage? Texture;
    public float RepeatU, RepeatV, OffsetU, OffsetV;
}

public static class Rasterizer
{
    static readonly Vector3 Sun = Vector3.Normalize(new Vector3(0.45f, 0.55f, 0.75f)); // direction TO the sun (SL: +Z up)
    const float Near = 0.1f;

    struct Vtx { public float X, Y, Z; public float U, V; } // view-space position + uv

    public static byte[] Render(List<Tri> tris, Vector3 eye, Vector3 target, float fovDeg, int w, int h)
    {
        var fb = new byte[w * h * 4];
        var zb = new float[w * h];
        for (int y = 0; y < h; y++)
        {
            float t = (float)y / Math.Max(1, h - 1); // y=0 top: sky zenith -> horizon
            float r = 0.16f + 0.45f * t, g = 0.28f + 0.47f * t, b = 0.45f + 0.38f * t;
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                fb[i] = (byte)(r * 255); fb[i + 1] = (byte)(g * 255); fb[i + 2] = (byte)(b * 255); fb[i + 3] = 255;
                zb[y * w + x] = float.MaxValue;
            }
        }
        var fwd = Vector3.Normalize(target - eye);
        var right = Vector3.Normalize(Vector3.Cross(fwd, new Vector3(0, 0, 1)));
        var up = Vector3.Cross(right, fwd);
        float tanF = MathF.Tan(fovDeg * MathF.PI / 360f);
        float aspect = (float)w / h;
        Vtx View(Vector3 p, Vector2 uv)
        {
            var d = p - eye;
            return new Vtx { X = Vector3.Dot(d, right), Y = Vector3.Dot(d, up), Z = Vector3.Dot(d, fwd), U = uv.X, V = uv.Y };
        }
        foreach (var tri in tris)
        {
            var n = Vector3.Cross(tri.B - tri.A, tri.C - tri.A);
            if (n.Length() < 1e-9f) continue;
            n = Vector3.Normalize(n);
            float shade = 0.35f + 0.65f * MathF.Abs(Vector3.Dot(n, Sun));
            // Clip the triangle against the near plane in view space (Sutherland-Hodgman).
            var poly = new List<Vtx> { View(tri.A, tri.UvA), View(tri.B, tri.UvB), View(tri.C, tri.UvC) };
            var clipped = new List<Vtx>();
            for (int i = 0; i < poly.Count; i++)
            {
                var cur = poly[i]; var prev = poly[(i + poly.Count - 1) % poly.Count];
                bool curIn = cur.Z >= Near, prevIn = prev.Z >= Near;
                if (curIn != prevIn)
                {
                    float t = (Near - prev.Z) / (cur.Z - prev.Z);
                    clipped.Add(new Vtx { X = prev.X + (cur.X - prev.X) * t, Y = prev.Y + (cur.Y - prev.Y) * t, Z = Near, U = prev.U + (cur.U - prev.U) * t, V = prev.V + (cur.V - prev.V) * t });
                }
                if (curIn) clipped.Add(cur);
            }
            if (clipped.Count < 3) continue;
            for (int k = 1; k + 1 < clipped.Count; k++)
                RasterTri(fb, zb, w, h, clipped[0], clipped[k], clipped[k + 1], tri, shade, tanF, aspect);
        }
        return fb;
    }

    static void RasterTri(byte[] fb, float[] zb, int w, int h, Vtx va, Vtx vb, Vtx vc, Tri tri, float shade, float tanF, float aspect)
    {
        (float sx, float sy) Proj(Vtx v) => ((v.X / (v.Z * tanF * aspect) * 0.5f + 0.5f) * w, (0.5f - v.Y / (v.Z * tanF) * 0.5f) * h);
        var (ax, ay) = Proj(va); var (bx, by) = Proj(vb); var (cx, cy) = Proj(vc);
        float az = va.Z, bz = vb.Z, cz = vc.Z;
        float minX = MathF.Max(0, MathF.Min(ax, MathF.Min(bx, cx))), maxX = MathF.Min(w - 1, MathF.Max(ax, MathF.Max(bx, cx)));
        float minY = MathF.Max(0, MathF.Min(ay, MathF.Min(by, cy))), maxY = MathF.Min(h - 1, MathF.Max(ay, MathF.Max(by, cy)));
        float area = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy);
        if (MathF.Abs(area) < 1e-6f) return;
        for (int y = (int)minY; y <= (int)maxY; y++)
        for (int x = (int)minX; x <= (int)maxX; x++)
        {
            float px = x + 0.5f, py = y + 0.5f;
            float w0 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / area;
            float w1 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / area;
            float w2 = 1f - w0 - w1;
            if (w0 < 0 || w1 < 0 || w2 < 0) continue;
            float iz = w0 / az + w1 / bz + w2 / cz;
            float depth = 1f / iz;
            int idx = y * w + x;
            if (depth >= zb[idx]) continue;
            float u = (w0 * va.U / az + w1 * vb.U / bz + w2 * vc.U / cz) * depth;
            float v = (w0 * va.V / az + w1 * vb.V / bz + w2 * vc.V / cz) * depth;
            u = u * tri.RepeatU + tri.OffsetU; v = v * tri.RepeatV + tri.OffsetV;
            float r = tri.Color.R, g = tri.Color.G, b = tri.Color.B;
            if (tri.Texture != null)
            {
                var (tr, tg, tb) = tri.Texture.Sample(u, v);
                r *= tr; g *= tg; b *= tb;
            }
            zb[idx] = depth;
            int i = idx * 4;
            fb[i] = (byte)Math.Clamp(r * shade * 255, 0, 255);
            fb[i + 1] = (byte)Math.Clamp(g * shade * 255, 0, 255);
            fb[i + 2] = (byte)Math.Clamp(b * shade * 255, 0, 255);
            fb[i + 3] = 255;
        }
    }
}
