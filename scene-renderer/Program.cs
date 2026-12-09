using System.Diagnostics;
using System.Text.Json;
using OpenMetaverse;

namespace Heimdall.SceneRenderer;

/// <summary>
/// HB-16 Phase-2 spike: a MOMENTARY scene renderer. Reads a scene snapshot
/// (JSON: camera + prims with full PrimData + per-face texture FILES),
/// meshes each prim through HouseMesher into LibreMetaverse FacetedMesh
/// geometry, rasterizes one frame on the CPU, writes one PNG, exits.
/// No login, no session, no resident process — the stepping stone that
/// proves the rendering pipeline the integrated hybrid viewer will host
/// in-process (see VIEWER_RENDER_STUDY.md).
/// Usage:
///   SceneRenderer render <snapshot.json> <out.png>
///   SceneRenderer fixture <snapshot.json>   (write the proof fixture)
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "fixture") { WriteFixture(args[1]); Console.WriteLine("{\"fixture\":\"" + args[1] + "\"}"); return 0; }
        if (args.Length < 3 || args[0] != "render") { Console.Error.WriteLine("usage: render <snapshot.json> <out.png> | fixture <snapshot.json>"); return 2; }
        var sw = Stopwatch.StartNew();
        var doc = JsonDocument.Parse(File.ReadAllText(args[1]));
        var root = doc.RootElement;
        var cam = root.GetProperty("camera");
        var eye = Vec(cam.GetProperty("position"));
        var target = Vec(cam.GetProperty("target"));
        float fov = cam.TryGetProperty("fov_deg", out var f) ? f.GetSingle() : 55f;
        int width = cam.TryGetProperty("width", out var wp) ? wp.GetInt32() : 640;
        int height = cam.TryGetProperty("height", out var hp) ? hp.GetInt32() : 480;
        var texCache = new Dictionary<string, TextureImage>();
        var tris = new List<Tri>();
        int primCount = 0;
        foreach (var spec in root.GetProperty("prims").EnumerateArray())
        {
            primCount++;
            var prim = BuildPrimitive(spec);
            var mesh = HouseMesher.GenerateFacetedMesh(prim);
            var faceSpecs = spec.TryGetProperty("faces", out var fs) ? fs : default;
            foreach (var face in mesh.Faces)
            {
                TextureImage? tex = null;
                if (faceSpecs.ValueKind == JsonValueKind.Object)
                {
                    JsonElement fspec;
                    if (!faceSpecs.TryGetProperty(face.ID.ToString(), out fspec) && !faceSpecs.TryGetProperty("default", out fspec)) fspec = default;
                    if (fspec.ValueKind == JsonValueKind.Object && fspec.TryGetProperty("texture_file", out var tf))
                    {
                        var path = tf.GetString()!;
                        if (!texCache.TryGetValue(path, out tex)) { tex = TextureLoader.Load(path); texCache[path] = tex; }
                    }
                }
                var tf2 = face.TextureFace;
                var color = tf2?.RGBA ?? new Color4(1, 1, 1, 1);
                for (int i = 0; i + 2 < face.Indices.Count; i += 3)
                {
                    var v0 = face.Vertices[face.Indices[i]]; var v1 = face.Vertices[face.Indices[i + 1]]; var v2 = face.Vertices[face.Indices[i + 2]];
                    tris.Add(new Tri
                    {
                        A = World(prim, v0.Position), B = World(prim, v1.Position), C = World(prim, v2.Position),
                        UvA = v0.TexCoord, UvB = v1.TexCoord, UvC = v2.TexCoord,
                        Color = color, Texture = tex,
                        RepeatU = tf2?.RepeatU ?? 1f, RepeatV = tf2?.RepeatV ?? 1f,
                        OffsetU = tf2?.OffsetU ?? 0f, OffsetV = tf2?.OffsetV ?? 0f,
                    });
                }
            }
        }
        var rgba = Rasterizer.Render(tris, eye, target, fov, width, height);
        PngWriter.Write(args[2], rgba, width, height);
        sw.Stop();
        Console.WriteLine(JsonSerializer.Serialize(new { output = args[2], width, height, prims = primCount, triangles = tris.Count, textures = texCache.Count, elapsed_ms = sw.ElapsedMilliseconds }));
        return 0;
    }

    static Vector3 Vec(JsonElement e) => new Vector3(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle());

    static Vector3 World(Primitive prim, Vector3 local)
    {
        // quaternion rotation by hand: v + 2*cross(q.xyz, cross(q.xyz, v) + w*v)
        var q = prim.Rotation; var v = local;
        var qv = new Vector3(q.X, q.Y, q.Z);
        var inner = Vector3.Cross(qv, v) + v * q.W;
        return v + Vector3.Cross(qv, inner) * 2f + prim.Position;
    }

    static Primitive BuildPrimitive(JsonElement spec)
    {
        var prim = new Primitive();
        prim.Position = Vec(spec.GetProperty("position"));
        prim.Scale = Vec(spec.GetProperty("scale"));
        if (spec.TryGetProperty("rotation", out var r)) prim.Rotation = new Quaternion(r[0].GetSingle(), r[1].GetSingle(), r[2].GetSingle(), r[3].GetSingle());
        var pd = prim.PrimData;
        pd.ProfileCurve = Enum.Parse<ProfileCurve>(spec.GetProperty("profile_curve").GetString()!);
        pd.PathCurve = Enum.Parse<PathCurve>(spec.GetProperty("path_curve").GetString()!);
        float Get(string name, float dflt) => spec.TryGetProperty(name, out var e) ? e.GetSingle() : dflt;
        pd.PathBegin = Get("path_begin", 0f); pd.PathEnd = Get("path_end", 1f);
        pd.ProfileBegin = Get("profile_begin", 0f); pd.ProfileEnd = Get("profile_end", 1f);
        pd.PathTaperX = Get("path_taper_x", 0f); pd.PathTaperY = Get("path_taper_y", 0f);
        pd.PathTwist = Get("path_twist", 0f); pd.PathTwistBegin = Get("path_twist_begin", 0f);
        pd.PathShearX = Get("path_shear_x", 0f); pd.PathShearY = Get("path_shear_y", 0f);
        pd.ProfileHollow = Get("profile_hollow", 0f);
        pd.PathScaleX = 1f; pd.PathScaleY = 1f; // taper is carried by PathBeginScale/PathEndScale via the taper fields
        prim.PrimData = pd;
        prim.Textures = new Primitive.TextureEntry(UUID.Zero);
        if (spec.TryGetProperty("faces", out var faces))
        {
            foreach (var fprop in faces.EnumerateObject())
            {
                var fv = fprop.Value;
                Primitive.TextureEntryFace face;
                if (fprop.Name == "default") face = prim.Textures.DefaultTexture;
                else face = prim.Textures.CreateFace(uint.Parse(fprop.Name));
                if (fv.TryGetProperty("color", out var c)) face.RGBA = new Color4(c[0].GetSingle(), c[1].GetSingle(), c[2].GetSingle(), c[3].GetSingle());
                if (fv.TryGetProperty("repeat", out var rp)) { face.RepeatU = rp[0].GetSingle(); face.RepeatV = rp[1].GetSingle(); }
                if (fv.TryGetProperty("offset", out var of)) { face.OffsetU = of[0].GetSingle(); face.OffsetV = of[1].GetSingle(); }
                if (fv.TryGetProperty("rotation", out var rt)) face.Rotation = rt.GetSingle();
            }
        }
        return prim;
    }

    static void WriteFixture(string outPath)
    {
        string tga = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".nuget/packages/libremetaverse/2.6.4/content/linden/character/lowerbody_color.tga");
        var snapshot = new
        {
            camera = new { position = new[] { 6.5f, -7.5f, 4.2f }, target = new[] { 0f, 0f, 0.6f }, fov_deg = 55f, width = 640, height = 480 },
            prims = new object[]
            {
                Prim("ground", new[]{0f,0f,-0.1f}, new[]{24f,24f,0.2f}, "Square", new { @default = Face(color: new[]{0.25f,0.5f,0.2f,1f}) }),
                Prim("red-box", new[]{1.5f,0.5f,0.6f}, new[]{1.2f,1.2f,1.2f}, "Square", new { @default = Face(color: new[]{0.8f,0.15f,0.1f,1f}) }),
                Prim("blue-cylinder", new[]{-1.6f,0.8f,0.8f}, new[]{1f,1f,1.6f}, "Circle", new { @default = Face(color: new[]{0.15f,0.3f,0.85f,1f}) }),
                Prim("gold-sphere", new[]{0.2f,-1.8f,0.9f}, new[]{1.8f,1.8f,1.8f}, "HalfCircle", new { @default = Face(color: new[]{0.9f,0.75f,0.2f,1f}) }),
                Prim("textured-crate", new[]{-0.6f,2.4f,0.55f}, new[]{1.1f,1.1f,1.1f}, "Square", new { @default = Face(tex: tga) }),
            }
        };
        File.WriteAllText(outPath, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
        object Prim(string name, float[] pos, float[] scale, string profile, object faces) => new
        {
            name, position = pos, scale, profile_curve = profile, path_curve = "Line",
            path_begin = 0f, path_end = 1f, profile_begin = 0f, profile_end = 1f, faces
        };
        object Face(float[]? color = null, string? tex = null) => tex != null
            ? (object)new { texture_file = tex }
            : new { color };
    }
}
