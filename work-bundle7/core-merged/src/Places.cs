using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace Heimdall.Core;

/// <summary>One raw census object, reduced to what the pinned
/// LibreMetaverse 2.6.4 surface actually exposes: name/description
/// arrive only via Primitive.Properties (ObjectProperties: Name,
/// Description, SitName, TouchName) and only when the simulator has
/// sent properties; scale/position/click-action sit on Primitive
/// itself. There is NO sit-target offset vector anywhere in
/// ObjectProperties — sit evidence is exactly: ClickAction==Sit on
/// the prim, or a non-empty Properties.SitName.</summary>
public sealed record CensusObjectRaw(string Name, string Uuid, double X, double Y, double Z,
    double ScaleX, double ScaleY, double ScaleZ, string? SitName, bool ClickSit, string? Description);

public sealed record CensusAvatarRaw(string Name, string Uuid, double X, double Y, double Z);

/// <summary>One object as the store remembers it (diff unit).</summary>
public sealed record StoredObject(string Uuid, string Name, double X, double Y, double Z, string Kind);

public sealed class CensusSnapshot
{
    public required string Region;
    public string? ParcelName;
    public required List<StoredObject> Objects;
    public required JsonArray Landmarks;
    public required JsonArray SitSpots;
    public required JsonArray Vehicles;
    public required JsonArray Walkable;
    public int ObjectCount, AvatarCount;
}

/// <summary>
/// HB-15 census shaping, shared by the real and simulated sessions
/// so parity is structural, not promised. Vehicle classification is
/// HEURISTIC (name/description conveyance terms + sit evidence +
/// scale) and is labelled as such in every reply: confidence is
/// "named" (term in the object's own name), "likely" (term only in
/// its description AND the object is sittable), or "possible"
/// (term only in its description, not sittable). No vehicle flag,
/// vehicle type, or seat-count field exists in the pinned library.
/// </summary>
public static class PlaceCensus
{
    public const int ObjectCap = 500;
    public const string LandmarkRule =
        "named object whose horizontal footprint (scale_x * scale_y) is at least 4 m^2";

    private static readonly string[] VehicleTerms =
    {
        "car", "boat", "sailboat", "ship", "spaceship", "plane", "airplane", "aircraft",
        "rocket", "speeder", "carriage", "wagon", "cart", "train", "bus", "truck",
        "motorcycle", "bike", "bicycle", "helicopter", "submarine", "canoe", "kayak",
        "raft", "yacht", "shuttle", "tram", "sled", "chariot", "van", "jeep", "taxi",
        "ferry", "airship", "blimp", "scooter", "trike", "atv", "camper", "hovercraft",
        "rowboat", "motorboat", "starship", "fighter", "bomber", "glider", "zeppelin",
    };

    private static HashSet<string> Words(string? text) =>
        string.IsNullOrEmpty(text)
            ? new HashSet<string>()
            : new HashSet<string>(text.ToLowerInvariant()
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(w => new string(w.Where(char.IsLetterOrDigit).ToArray()))
                .Where(w => w.Length > 0));

    public static (bool isVehicle, string confidence, string basis) ClassifyVehicle(CensusObjectRaw o, bool sittable)
    {
        var nameHit = VehicleTerms.FirstOrDefault(t => Words(o.Name).Contains(t));
        var descHit = VehicleTerms.FirstOrDefault(t => Words(o.Description).Contains(t));
        if (nameHit != null)
            return (true, "named", $"name contains vehicle term '{nameHit}'" + (sittable ? "; sittable (vehicle seats)" : ""));
        if (descHit != null && sittable)
            return (true, "likely", $"description contains vehicle term '{descHit}'; sittable (vehicle seats)");
        if (descHit != null)
            return (true, "possible", $"description contains vehicle term '{descHit}'");
        return (false, "", "");
    }

    public static bool IsSittable(CensusObjectRaw o) =>
        o.ClickSit || !string.IsNullOrWhiteSpace(o.SitName);

    public static double BearingDeg(double dx, double dy)
    {
        var d = Math.Atan2(dy, dx) * 180.0 / Math.PI;
        return Math.Round((d + 360.0) % 360.0, 1);
    }

    public static CensusSnapshot Build(string region, string? parcelName, string? parcelDesc,
        double selfX, double selfY, double selfZ, double headingDeg, double radius,
        IReadOnlyList<CensusObjectRaw> objects, IReadOnlyList<CensusAvatarRaw> avatars,
        bool simulated, out JsonObject reply)
    {
        double Dist(double x, double y) => Math.Sqrt((x - selfX) * (x - selfX) + (y - selfY) * (y - selfY));
        var inRange = objects.Select(o => (o, d: Dist(o.X, o.Y)))
            .Where(t => t.d <= radius).OrderBy(t => t.d).ToList();
        var totalSeen = inRange.Count;
        var truncated = totalSeen > ObjectCap;
        var kept = inRange.Take(ObjectCap).ToList();

        var objsArr = new JsonArray(); var sitsArr = new JsonArray(); var vehArr = new JsonArray();
        var landArr = new JsonArray(); var walkArr = new JsonArray();
        var stored = new List<StoredObject>();
        foreach (var (o, d) in kept)
        {
            var sittable = IsSittable(o);
            var (isVeh, conf, basis) = ClassifyVehicle(o, sittable);
            var pos = new JsonArray(Math.Round(o.X, 2), Math.Round(o.Y, 2), Math.Round(o.Z, 2));
            objsArr.Add(new JsonObject
            {
                ["name"] = o.Name, ["uuid"] = o.Uuid, ["position"] = pos,
                ["distance_m"] = Math.Round(d, 2),
                ["scale"] = new JsonArray(Math.Round(o.ScaleX, 2), Math.Round(o.ScaleY, 2), Math.Round(o.ScaleZ, 2)),
            });
            var kind = isVeh ? "vehicle" : sittable ? "sit_spot" : "object";
            if (sittable)
            {
                var sit = new JsonObject
                {
                    ["name"] = o.Name, ["uuid"] = o.Uuid, ["position"] = pos.DeepClone(),
                    ["distance_m"] = Math.Round(d, 2),
                    ["sit_name"] = o.SitName,
                    ["is_vehicle_seat"] = isVeh,
                };
                sitsArr.Add(sit);
            }
            if (isVeh)
            {
                vehArr.Add(new JsonObject
                {
                    ["name"] = o.Name, ["uuid"] = o.Uuid, ["position"] = pos.DeepClone(),
                    ["distance_m"] = Math.Round(d, 2), ["basis"] = basis, ["confidence"] = conf,
                    ["has_seats"] = sittable,
                    ["seat_info"] = sittable ? (o.SitName ?? "click_action_sit") : null,
                });
            }
            var isLandmark = !string.IsNullOrWhiteSpace(o.Name) && o.ScaleX * o.ScaleY >= 4.0;
            if (isLandmark)
            {
                landArr.Add(new JsonObject
                {
                    ["name"] = o.Name, ["uuid"] = o.Uuid, ["position"] = pos.DeepClone(),
                    ["distance_m"] = Math.Round(d, 2),
                });
                walkArr.Add(new JsonObject { ["name"] = o.Name, ["position"] = pos.DeepClone(), ["kind"] = "landmark" });
            }
            if (sittable)
                walkArr.Add(new JsonObject { ["name"] = o.Name, ["position"] = pos.DeepClone(), ["kind"] = isVeh ? "vehicle" : "sit_spot" });
            stored.Add(new StoredObject(o.Uuid, o.Name, o.X, o.Y, o.Z, kind));
        }
        var avsArr = new JsonArray();
        foreach (var a in avatars.Select(a => (a, d: Dist(a.X, a.Y))).Where(t => t.d <= radius).OrderBy(t => t.d))
            avsArr.Add(new JsonObject
            {
                ["name"] = a.a.Name, ["uuid"] = a.a.Uuid,
                ["position"] = new JsonArray(Math.Round(a.a.X, 2), Math.Round(a.a.Y, 2), Math.Round(a.a.Z, 2)),
                ["distance_m"] = Math.Round(a.d, 2),
            });

        reply = new JsonObject
        {
            ["available"] = true,
            ["simulated"] = simulated,
            ["region"] = region,
            ["parcel"] = parcelName == null ? null : new JsonObject { ["name"] = parcelName, ["description"] = parcelDesc },
            ["position"] = new JsonArray(Math.Round(selfX, 2), Math.Round(selfY, 2), Math.Round(selfZ, 2)),
            ["heading_deg"] = headingDeg,
            ["heading_convention"] = "degrees, 0 = east (+X), 90 = north (+Y), counter-clockwise",
            ["radius_m"] = radius,
            ["objects"] = objsArr,
            ["avatars"] = avsArr,
            ["sit_candidates"] = sitsArr,
            ["sit_data_available"] = true,
            ["sit_data_note"] = "sit evidence = Primitive.ClickAction==Sit or Properties.SitName; the pinned library exposes no sit-target offset vector",
            ["vehicles"] = vehArr,
            ["vehicle_classification"] = "heuristic: name/description conveyance terms + sit evidence; confidence named|likely|possible; no vehicle flag exists in the pinned library",
            ["landmarks"] = landArr,
            ["landmark_rule"] = LandmarkRule,
            ["walkable_destinations"] = walkArr,
            ["total_objects_seen"] = totalSeen,
            ["truncated"] = truncated,
            ["object_cap"] = ObjectCap,
        };
        return new CensusSnapshot
        {
            Region = region, ParcelName = parcelName, Objects = stored,
            Landmarks = landArr, SitSpots = sitsArr, Vehicles = vehArr, Walkable = walkArr,
            ObjectCount = kept.Count, AvatarCount = avsArr.Count,
        };
    }
}

/// <summary>
/// The scene picture this road can truly make: a headless
/// LibreMetaverse client cannot photograph the rendered 3D scene,
/// so look_around renders a top-down census map instead — her
/// position centred, north up and marked, objects as labelled
/// dots, avatars as distinct labelled markers, vehicles in their
/// own colour, scale rings for the radius. Pure C#: a hand-rolled
/// PNG encoder + a tiny 3x5 bitmap font, no new dependencies.
/// Files are timestamped and never overwritten (Law 9).
/// </summary>
public static class SceneMap
{
    public const int Size = 1024;

    public static string Save(CensusSnapshot snap, JsonObject census, string dir)
    {
        Directory.CreateDirectory(dir);
        var stamp = DateTime.UtcNow.ToString("yyyyMMddTHHmmssZ");
        var path = Path.Combine(dir, $"scene-{stamp}.png");
        for (var i = 1; File.Exists(path); i++)
            path = Path.Combine(dir, $"scene-{stamp}-{i}.png");
        File.WriteAllBytes(path, Render(census));
        return path;
    }

    public static byte[] Render(JsonObject census)
    {
        var px = new byte[Size * Size * 4];
        void Set(int x, int y, byte r, byte g, byte b)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            var i = (y * Size + x) * 4;
            px[i] = r; px[i + 1] = g; px[i + 2] = b; px[i + 3] = 255;
        }
        for (var i = 0; i < Size * Size; i++) { px[i * 4] = 22; px[i * 4 + 1] = 25; px[i * 4 + 2] = 33; px[i * 4 + 3] = 255; }
        var self = census["position"]!.AsArray();
        var sx = self[0]!.GetValue<double>(); var sy = self[1]!.GetValue<double>();
        var radius = census["radius_m"]!.GetValue<double>();
        var scale = (Size / 2.0 - 30) / radius;
        (int px, int py) Map(double x, double y) =>
            ((int)Math.Round(Size / 2.0 + (x - sx) * scale), (int)Math.Round(Size / 2.0 - (y - sy) * scale));
        void Disc(int cx, int cy, int rad, byte r, byte g, byte b)
        { for (var dy = -rad; dy <= rad; dy++) for (var dx = -rad; dx <= rad; dx++) if (dx * dx + dy * dy <= rad * rad) Set(cx + dx, cy + dy, r, g, b); }
        void Ring(int rad, byte r, byte g, byte b)
        { for (var a = 0; a < 720; a++) { var t = a * Math.PI / 360.0; Set(Size / 2 + (int)Math.Round(Math.Cos(t) * rad), Size / 2 + (int)Math.Round(Math.Sin(t) * rad), r, g, b); } }
        Ring((int)(radius * scale), 90, 98, 115); Ring((int)(radius * scale / 2), 55, 60, 72);
        // North: up, marked with an arrow line and the letter N.
        for (var y = 26; y < 74; y++) { Set(Size / 2, y, 230, 230, 230); Set(Size / 2 - 1, y, 230, 230, 230); }
        DrawText(Set, Size / 2 - 6, 8, "N", 255, 255, 255);
        void Label(int x, int y, string text, byte r, byte g, byte b) =>
            DrawText(Set, x + 9, y - 5, text.Length > 14 ? text[..14] : text, r, g, b);
        var vehUuids = new HashSet<string>(census["vehicles"]!.AsArray().Select(v => v!["uuid"]!.GetValue<string>()));
        foreach (var n in census["objects"]!.AsArray())
        {
            var p = n!["position"]!.AsArray();
            var (cx, cy) = Map(p[0]!.GetValue<double>(), p[1]!.GetValue<double>());
            var isVeh = vehUuids.Contains(n["uuid"]!.GetValue<string>());
            if (isVeh) Disc(cx, cy, 6, 200, 90, 220); else Disc(cx, cy, 4, 90, 180, 230);
            Label(cx, cy, n["name"]!.GetValue<string>() ?? "", 200, 210, 220);
        }
        foreach (var n in census["avatars"]!.AsArray())
        {
            var p = n!["position"]!.AsArray();
            var (cx, cy) = Map(p[0]!.GetValue<double>(), p[1]!.GetValue<double>());
            for (var d = -6; d <= 6; d++) { Set(cx + d, cy, 250, 170, 60); Set(cx, cy + d, 250, 170, 60); }
            Disc(cx, cy, 3, 250, 170, 60);
            Label(cx, cy, n["name"]!.GetValue<string>() ?? "", 250, 200, 130);
        }
        // Herself: a green cross at the centre.
        for (var d = -10; d <= 10; d++) { Set(Size / 2 + d, Size / 2, 90, 230, 120); Set(Size / 2, Size / 2 + d, 90, 230, 120); }
        Disc(Size / 2, Size / 2, 4, 90, 230, 120);
        DrawText(Set, 10, Size - 18, ("RADIUS " + radius.ToString("0") + "M").ToUpperInvariant(), 160, 170, 185);
        return EncodePng(px, Size, Size);
    }

    private static byte[] EncodePng(byte[] rgba, int w, int h)
    {
        var raw = new byte[h * (1 + w * 4)];
        for (var y = 0; y < h; y++) { raw[y * (1 + w * 4)] = 0; Array.Copy(rgba, y * w * 4, raw, y * (1 + w * 4) + 1, w * 4); }
        byte[] idat;
        using (var ms = new MemoryStream())
        { using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw, 0, raw.Length); idat = ms.ToArray(); }
        using var outMs = new MemoryStream();
        outMs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        WriteBE32(ihdr, 0, w); WriteBE32(ihdr, 4, h); ihdr[8] = 8; ihdr[9] = 6;
        WriteChunk(outMs, "IHDR", ihdr); WriteChunk(outMs, "IDAT", idat); WriteChunk(outMs, "IEND", Array.Empty<byte>());
        return outMs.ToArray();
    }

    private static void WriteBE32(byte[] buf, int off, int v)
    { buf[off] = (byte)(v >> 24); buf[off + 1] = (byte)(v >> 16); buf[off + 2] = (byte)(v >> 8); buf[off + 3] = (byte)v; }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; WriteBE32(len, 0, data.Length); s.Write(len);
        var tb = Encoding.ASCII.GetBytes(type); s.Write(tb); s.Write(data);
        var inp = new byte[tb.Length + data.Length]; tb.CopyTo(inp, 0); data.CopyTo(inp, tb.Length);
        var crc = new byte[4]; WriteBE32(crc, 0, (int)Crc32(inp)); s.Write(crc);
    }

    private static uint Crc32(byte[] data)
    { var crc = 0xFFFFFFFFu; foreach (var b in data) { crc ^= b; for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1; } return crc ^ 0xFFFFFFFFu; }

    // ---- tiny 3x5 bitmap font (uppercase letters, digits, few marks) ----
    private static readonly Dictionary<char, string[]> Font = new()
    {
        ['A'] = new[] { "010", "101", "111", "101", "101" }, ['B'] = new[] { "110", "101", "110", "101", "110" },
        ['C'] = new[] { "011", "100", "100", "100", "011" }, ['D'] = new[] { "110", "101", "101", "101", "110" },
        ['E'] = new[] { "111", "100", "110", "100", "111" }, ['F'] = new[] { "111", "100", "110", "100", "100" },
        ['G'] = new[] { "011", "100", "101", "101", "011" }, ['H'] = new[] { "101", "101", "111", "101", "101" },
        ['I'] = new[] { "111", "010", "010", "010", "111" }, ['J'] = new[] { "001", "001", "001", "101", "010" },
        ['K'] = new[] { "101", "100", "110", "101", "101" }, ['L'] = new[] { "100", "100", "100", "100", "111" },
        ['M'] = new[] { "101", "111", "101", "101", "101" }, ['N'] = new[] { "101", "111", "111", "101", "101" },
        ['O'] = new[] { "010", "101", "101", "101", "010" }, ['P'] = new[] { "110", "101", "110", "100", "100" },
        ['Q'] = new[] { "010", "101", "101", "010", "001" }, ['R'] = new[] { "110", "101", "110", "101", "101" },
        ['S'] = new[] { "011", "100", "010", "001", "110" }, ['T'] = new[] { "111", "010", "010", "010", "010" },
        ['U'] = new[] { "101", "101", "101", "101", "111" }, ['V'] = new[] { "101", "101", "101", "101", "010" },
        ['W'] = new[] { "101", "101", "101", "111", "101" }, ['X'] = new[] { "101", "101", "010", "101", "101" },
        ['Y'] = new[] { "101", "101", "010", "010", "010" }, ['Z'] = new[] { "111", "001", "010", "100", "111" },
        ['0'] = new[] { "111", "101", "101", "101", "111" }, ['1'] = new[] { "010", "010", "010", "010", "010" },
        ['2'] = new[] { "110", "001", "010", "100", "111" }, ['3'] = new[] { "110", "001", "010", "001", "110" },
        ['4'] = new[] { "101", "101", "111", "001", "001" }, ['5'] = new[] { "111", "100", "110", "001", "110" },
        ['6'] = new[] { "011", "100", "110", "101", "010" }, ['7'] = new[] { "111", "001", "010", "010", "010" },
        ['8'] = new[] { "010", "101", "010", "101", "010" }, ['9'] = new[] { "010", "101", "011", "001", "110" },
        ['-'] = new[] { "000", "000", "111", "000", "000" }, ['.'] = new[] { "000", "000", "000", "000", "010" },
        [' '] = new[] { "000", "000", "000", "000", "000" }, ['\''] = new[] { "010", "010", "000", "000", "000" },
    };

    private static void DrawText(Action<int, int, byte, byte, byte> set, int x, int y, string text, byte r, byte g, byte b)
    {
        var cx = x;
        foreach (var raw in text.ToUpperInvariant())
        {
            var ch = Font.TryGetValue(raw, out var gl) ? gl : Font[' '];
            for (var row = 0; row < 5; row++)
                for (var col = 0; col < 3; col++)
                    if (ch[row][col] == '1')
                        for (var dy = 0; dy < 2; dy++) for (var dx = 0; dx < 2; dx++)
                            set(cx + col * 2 + dx, y + row * 2 + dy, r, g, b);
            cx += 8;
        }
    }
}

/// <summary>
/// WYRD familiarity store: plain files, no service. One folder per
/// place under the places root, place.json inside it. The change
/// log is append-only; diffing is by object uuid across ALL census
/// objects (vehicles included — a vehicle arriving or leaving is a
/// change like any other), with moved = position delta over 0.5 m.
/// </summary>
public static class PlaceStore
{
    public static string PlacesRoot =>
        Environment.GetEnvironmentVariable("HEIMDALL_PLACES_DIR") is { Length: > 0 } dir
            ? dir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "heimdall", "places");

    public static string Slug(string region) => OutfitPictures.Slug(region);
    public static string PlaceDir(string region) => Path.Combine(PlacesRoot, Slug(region));
    public static string PlaceFile(string region) => Path.Combine(PlaceDir(region), "place.json");

    public static (string path, JsonObject change) Update(CensusSnapshot snap, JsonObject census)
    {
        var dir = PlaceDir(snap.Region);
        Directory.CreateDirectory(dir);
        var path = PlaceFile(snap.Region);
        var now = DateTime.UtcNow.ToString("o");
        JsonObject root;
        List<StoredObject> old = new();
        var changes = new JsonArray();
        string firstSeen = now; var visitCount = 0;
        if (File.Exists(path))
        {
            root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            firstSeen = root["first_seen"]?.GetValue<string>() ?? now;
            visitCount = root["visit_count"]?.GetValue<int>() ?? 0;
            if (root["changes"] is JsonArray ca) changes = (JsonArray)ca.DeepClone();
            if (root["objects"] is JsonArray oa)
                foreach (var n in oa)
                {
                    var p = n!["position"]!.AsArray();
                    old.Add(new StoredObject(n["uuid"]!.GetValue<string>(), n["name"]?.GetValue<string>() ?? "",
                        p[0]!.GetValue<double>(), p[1]!.GetValue<double>(), p[2]!.GetValue<double>(),
                        n["kind"]?.GetValue<string>() ?? "object"));
                }
        }
        var oldByUuid = old.ToDictionary(o => o.Uuid);
        var newByUuid = snap.Objects.ToDictionary(o => o.Uuid);
        var added = snap.Objects.Where(o => !oldByUuid.ContainsKey(o.Uuid)).ToList();
        var vanished = old.Where(o => !newByUuid.ContainsKey(o.Uuid)).ToList();
        var moved = new List<(StoredObject o, StoredObject n)>();
        foreach (var n in snap.Objects)
            if (oldByUuid.TryGetValue(n.Uuid, out var o))
            {
                var dx = n.X - o.X; var dy = n.Y - o.Y; var dz = n.Z - o.Z;
                if (Math.Sqrt(dx * dx + dy * dy + dz * dz) > 0.5) moved.Add((o, n));
            }
        JsonArray Names(List<StoredObject> l) => new(l.Select(o => (JsonNode)new JsonObject
        { ["uuid"] = o.Uuid, ["name"] = o.Name, ["kind"] = o.Kind }).ToArray());
        var change = new JsonObject
        {
            ["at"] = now,
            ["type"] = visitCount == 0 ? "initial_survey" : "update",
            ["new_objects"] = Names(added),
            ["vanished_objects"] = Names(vanished),
            ["moved_objects"] = new JsonArray(moved.Select(m => (JsonNode)new JsonObject
            {
                ["uuid"] = m.n.Uuid, ["name"] = m.n.Name, ["kind"] = m.n.Kind,
                ["from"] = new JsonArray(m.o.X, m.o.Y, m.o.Z), ["to"] = new JsonArray(m.n.X, m.n.Y, m.n.Z),
            }).ToArray()),
        };
        changes.Add(change);
        root = new JsonObject
        {
            ["region"] = snap.Region,
            ["parcel"] = snap.ParcelName,
            ["first_seen"] = firstSeen,
            ["last_visited"] = now,
            ["visit_count"] = visitCount + 1,
            ["census_summary"] = new JsonObject
            {
                ["objects"] = snap.ObjectCount, ["avatars"] = snap.AvatarCount,
                ["landmarks"] = snap.Landmarks.Count, ["sit_spots"] = snap.SitSpots.Count,
                ["vehicles"] = snap.Vehicles.Count,
            },
            ["objects"] = new JsonArray(snap.Objects.Select(o => (JsonNode)new JsonObject
            {
                ["uuid"] = o.Uuid, ["name"] = o.Name, ["kind"] = o.Kind,
                ["position"] = new JsonArray(o.X, o.Y, o.Z),
            }).ToArray()),
            ["landmarks"] = snap.Landmarks.DeepClone(),
            ["sit_spots"] = snap.SitSpots.DeepClone(),
            ["vehicles"] = snap.Vehicles.DeepClone(),
            ["walkable_destinations"] = snap.Walkable.DeepClone(),
            ["changes"] = changes,
        };
        File.WriteAllText(path, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        return (path, change);
    }
}

/// <summary>Shared look_around tail: render + save the scene map,
/// and (when asked) fold the census into the WYRD place store.</summary>
public static class Eyes
{
    public static JsonObject Complete(CensusSnapshot snap, JsonObject reply, bool updateStore)
    {
        var dir = PlaceStore.PlaceDir(snap.Region);
        var pngPath = SceneMap.Save(snap, reply, dir);
        reply["scene_picture"] = new JsonObject
        {
            ["path"] = pngPath,
            ["size_bytes"] = new FileInfo(pngPath).Length,
            ["width"] = SceneMap.Size,
            ["height"] = SceneMap.Size,
            ["note"] = "top-down census map; a headless LibreMetaverse client cannot photograph the rendered 3D scene",
        };
        if (updateStore)
        {
            var (storePath, change) = PlaceStore.Update(snap, reply);
            reply["place_store"] = new JsonObject { ["path"] = storePath, ["updated"] = true, ["change"] = change.DeepClone() };
        }
        else reply["place_store"] = new JsonObject { ["path"] = PlaceStore.PlaceFile(snap.Region), ["updated"] = false };
        return reply;
    }

    public static JsonObject NotLoggedIn(bool simulated) => new()
    {
        ["available"] = false, ["simulated"] = simulated, ["error"] = "not_logged_in",
        ["objects"] = new JsonArray(), ["avatars"] = new JsonArray(),
        ["sit_candidates"] = new JsonArray(), ["vehicles"] = new JsonArray(),
        ["landmarks"] = new JsonArray(), ["walkable_destinations"] = new JsonArray(),
        ["sit_data_available"] = false, ["scene_picture"] = null, ["place_store"] = null,
    };
}
