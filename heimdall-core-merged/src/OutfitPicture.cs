using System.IO.Compression;
using System.Text.Json.Nodes;
using OpenMetaverse;
using OpenMetaverse.Assets;
using OpenMetaverse.Imaging;

namespace Heimdall.Core;

/// <summary>One inventory item reduced to what picture selection needs.</summary>
public sealed record PictureCandidate(string Name, string ItemUuid, string AssetUuid, bool IsImage);

/// <summary>
/// HB-12: the outfit-picture pipeline shared by the real and
/// simulated sessions — candidate selection, JPEG2000 decode
/// (LibreMetaverse's AssetTexture.Decode, the CoreJ2K/OpenJPEG
/// road pinned with 2.6.4), PNG encode, and the on-disk save under
/// ~/heimdall/outfit-pictures/&lt;folder-slug&gt;.png.
///
/// Read-only by construction: nothing here wears, removes, gives,
/// or buys anything; it only reads an asset the avatar already owns
/// and writes one file per folder slug, so two different folders
/// can never overwrite each other's picture.
/// </summary>
public static class OutfitPictures
{
    /// <summary>Where pictures land; tests/smoke may redirect it.</summary>
    public static string OutputDir =>
        Environment.GetEnvironmentVariable("HEIMDALL_OUTFIT_PICTURE_DIR") is { Length: > 0 } dir
            ? dir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "heimdall", "outfit-pictures");

    /// <summary>Filesystem-safe per-folder slug: 'formal/gown' -&gt; 'formal-gown'.</summary>
    public static string Slug(string folder)
    {
        var chars = folder.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = string.Join("-", new string(chars)
            .Split('-', StringSplitOptions.RemoveEmptyEntries));
        return slug.Length == 0 ? "outfit" : slug;
    }

    /// <summary>
    /// Pick the picture item out of a folder's image candidates:
    /// a name carrying the folder's leaf name or a preview word
    /// ('picture'/'photo'/'preview') wins; a lone image wins by
    /// being the only candidate. Null when there is no image at all.
    /// </summary>
    public static PictureCandidate? PickPicture(IReadOnlyList<PictureCandidate> items, string folder)
    {
        var images = items.Where(i => i.IsImage).ToList();
        if (images.Count == 0) return null;
        if (images.Count == 1) return images[0];
        var leaf = folder.Split('/').Last();
        int Score(PictureCandidate c)
        {
            var n = c.Name.ToLowerInvariant();
            var s = 0;
            if (leaf.Length > 0 && n.Contains(leaf)) s += 4;
            if (n.Contains("picture")) s += 3;
            if (n.Contains("photo")) s += 3;
            if (n.Contains("preview")) s += 3;
            return s;
        }
        return images.OrderByDescending(Score).First();
    }

    /// <summary>
    /// Decode JPEG2000 asset bytes to a PNG. Returns false (with an
    /// honest error) when the pinned decoder cannot read the bytes —
    /// the caller then saves the raw .j2c instead of faking a picture.
    /// </summary>
    public static bool TryDecodeToPng(byte[] assetBytes, out byte[] png, out int width, out int height, out string? error)
    {
        png = Array.Empty<byte>(); width = 0; height = 0; error = null;
        try
        {
            var texture = new AssetTexture(UUID.Zero, assetBytes);
            if (!texture.Decode()) { error = "asset_texture_decode_failed"; return false; }
            var image = texture.Image;
            if (image == null || image.Red == null || image.Green == null || image.Blue == null)
            { error = "decoded_image_has_no_color_channels"; return false; }
            width = image.Width; height = image.Height;
            png = EncodePng(image);
            return true;
        }
        catch (Exception ex) { error = "decode_error: " + ex.GetType().Name; return false; }
    }

    /// <summary>
    /// Save one fetched picture asset and build the reply object.
    /// Decoded pictures land as &lt;slug&gt;.png; an undecodable asset
    /// lands raw as &lt;slug&gt;.j2c with the decode error stated —
    /// the bytes are real either way, never a fabricated image.
    /// </summary>
    public static JsonObject SaveAndReply(string folder, PictureCandidate pick, byte[] assetBytes, bool simulated)
    {
        var reply = BaseReply(folder, simulated);
        reply["item_name"] = pick.Name;
        reply["item_uuid"] = pick.ItemUuid;
        reply["asset_uuid"] = pick.AssetUuid;
        // Capture the output dir ONCE: OutputDir reads a process-wide
        // env var, and re-reading it mid-save can split the create
        // from the write when another session/test redirects it
        // (race found by the bundle-7 suite, 2026-12-09).
        var outDir = OutputDir;
        Directory.CreateDirectory(outDir);
        var slug = Slug(folder);
        if (TryDecodeToPng(assetBytes, out var png, out var w, out var h, out var decodeError))
        {
            var path = Path.Combine(outDir, slug + ".png");
            File.WriteAllBytes(path, png);
            reply["available"] = true;
            reply["saved_path"] = path;
            reply["size_bytes"] = png.Length;
            reply["format"] = "png";
            reply["width"] = w;
            reply["height"] = h;
        }
        else
        {
            var path = Path.Combine(outDir, slug + ".j2c");
            File.WriteAllBytes(path, assetBytes);
            reply["available"] = true;
            reply["saved_path"] = path;
            reply["size_bytes"] = assetBytes.Length;
            reply["format"] = "jpeg2000";
            reply["error"] = decodeError;
            reply["note"] = "asset fetched but the pinned JPEG2000 decoder could not decode it; raw asset bytes saved instead";
        }
        return reply;
    }

    /// <summary>The reply skeleton every outfit_picture answer starts from.</summary>
    public static JsonObject BaseReply(string folder, bool simulated) => new()
    {
        ["folder"] = folder,
        ["available"] = false,
        ["simulated"] = simulated,
        ["item_name"] = null,
        ["item_uuid"] = null,
        ["asset_uuid"] = null,
        ["saved_path"] = null,
        ["size_bytes"] = 0,
        ["format"] = null,
        ["error"] = null,
    };

    // ---- Minimal PNG writer over ManagedImage's channel planes ----
    // (BGRA-free, dependency-free: RGBA rows, filter 0, zlib stream.)

    private static byte[] EncodePng(ManagedImage image)
    {
        var w = image.Width; var h = image.Height;
        // A decoded image with no alpha channel carries a zero-length
        // Alpha array (not null) — treat only a full-length plane as real.
        var hasAlpha = image.Alpha != null && image.Alpha.Length == w * h;
        var raw = new byte[h * (1 + w * 4)];
        var p = 0;
        for (var y = 0; y < h; y++)
        {
            raw[p++] = 0;
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                raw[p++] = image.Red[i];
                raw[p++] = image.Green[i];
                raw[p++] = image.Blue[i];
                raw[p++] = hasAlpha ? image.Alpha[i] : (byte)255;
            }
        }
        byte[] idat;
        using (var ms = new MemoryStream())
        {
            using (var zlib = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                zlib.Write(raw, 0, raw.Length);
            idat = ms.ToArray();
        }
        using var outMs = new MemoryStream();
        outMs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        WriteBE32(ihdr, 0, w); WriteBE32(ihdr, 4, h);
        ihdr[8] = 8;  // bit depth
        ihdr[9] = 6;  // colour type RGBA
        WriteChunk(outMs, "IHDR", ihdr);
        WriteChunk(outMs, "IDAT", idat);
        WriteChunk(outMs, "IEND", Array.Empty<byte>());
        return outMs.ToArray();
    }

    private static void WriteBE32(byte[] buf, int offset, int value)
    {
        buf[offset] = (byte)(value >> 24); buf[offset + 1] = (byte)(value >> 16);
        buf[offset + 2] = (byte)(value >> 8); buf[offset + 3] = (byte)value;
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var len = new byte[4]; WriteBE32(len, 0, data.Length); stream.Write(len);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes); stream.Write(data);
        var crcInput = new byte[typeBytes.Length + data.Length];
        typeBytes.CopyTo(crcInput, 0); data.CopyTo(crcInput, typeBytes.Length);
        var crc = new byte[4]; WriteBE32(crc, 0, (int)Crc32(crcInput)); stream.Write(crc);
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        return crc ^ 0xFFFFFFFFu;
    }
}
