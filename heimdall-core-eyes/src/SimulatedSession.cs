using System.Text.Json.Nodes;

namespace Heimdall.Core;

/// <summary>
/// Offline fixture session — the seam's test double, in-process.
///
/// Exists so the IPC contract, the command processor and the Python
/// side can be proven end-to-end with no grid, no account and no
/// credentials (the login spike stays blocked until Secure Vault
/// credentials exist). It is reachable ONLY through the explicit
/// <c>--simulated</c> flag / <c>HEIMDALL_SIMULATED=1</c>, and every
/// event it emits carries <c>"simulated": true</c> so nothing it says
/// can be mistaken for the real world downstream.
/// </summary>
public sealed class SimulatedSession : ISlSession, IRlvWorld
{
    private bool _loggedIn;
    private readonly RlvEngine _rlv;
    private double _posX = 128.0, _posY = 128.0, _posZ = 24.0;
    private string _moveState = "idle";
    private string? _followTarget;
    private double _headingDeg = 90.0;

    private static readonly string[] FixtureFolders = { "casual", "formal", "formal/gown" };

    public SimulatedSession()
    {
        _rlv = new RlvEngine(this, o => Emit(o["event"]?.GetValue<string>() ?? "RlvEvent", o));
    }

    public event Action<JsonObject>? EventEmitted;

    public bool LoggedIn => _loggedIn;
    public bool Simulated => true;
    public string? AgentName => _loggedIn ? "Simulated Agent" : null;
    public string? AgentUuid => _loggedIn ? "00000000-0000-0000-0000-0000000000a1" : null;
    public string? RegionName => _loggedIn ? "Simulated Region" : null;

    private void Emit(string name, JsonObject payload)
    {
        payload["event"] = name;
        payload["simulated"] = true;
        EventEmitted?.Invoke(payload);
    }

    public string? Login()
    {
        if (_loggedIn) return null;
        _loggedIn = true;
        Emit("LoginSuccess", new JsonObject { ["agent_name"] = AgentName });
        Emit("RegionChanged", new JsonObject
        {
            ["region_name"] = "Simulated Region",
            ["sim"] = "Simulated Region",
        });
        return null;
    }

    public void Logout()
    {
        if (!_loggedIn) return;
        _loggedIn = false;
        _moveState = "idle";
        _followTarget = null;
        Emit("Disconnected", new JsonObject { ["reason"] = "logout" });
    }

    public string? SendChat(string message, int channel, string chatType)
    {
        if (!_loggedIn) return "not_logged_in";
        // Typing signals are not conversation: accepted, no fixture reply.
        var lowered = chatType.ToLowerInvariant();
        if (lowered == "start_typing" || lowered == "stop_typing") return null;
        // The fixture answers once, from a clearly-named fixture
        // resident, so consumers can prove the hear path end-to-end.
        Emit("ChatReceived", new JsonObject
        {
            ["from"] = "Simulated Resident",
            ["from_uuid"] = "00000000-0000-0000-0000-0000000000b1",
            ["msg"] = "Simulated reply: I heard you.",
            ["channel"] = channel,
            ["type"] = "Normal",
            ["source_pos"] = new JsonArray(128.0, 128.0, 24.0),
        });
        return null;
    }

    public string? SendIM(string toUuid, string message) => _loggedIn ? null : "not_logged_in";

    public string? SendGroupIM(string groupUuid, string message) => _loggedIn ? null : "not_logged_in";

    public string? Teleport(string region, double x, double y, double z)
    {
        if (!_loggedIn) return "not_logged_in";
        _posX = x; _posY = y; _posZ = z;
        Emit("TeleportProgress", new JsonObject { ["stage"] = "Complete", ["region"] = region });
        Emit("RegionChanged", new JsonObject { ["region_name"] = region, ["sim"] = region });
        return null;
    }

    // ---------------- Voice probe fixture (parity) ----------------

    public JsonObject VoiceInfo() => new()
    {
        ["available"] = _loggedIn,
        ["simulated"] = true,
        ["error"] = _loggedIn ? null : "not_logged_in",
        ["voice_server_type"] = _loggedIn ? "webrtc" : null,
        ["caps"] = new JsonObject
        {
            ["ParcelVoiceInfoRequest"] = _loggedIn,
            ["ProvisionVoiceAccountRequest"] = _loggedIn,
            ["VoiceSignalingRequest"] = _loggedIn,
        },
        ["granted_cap_count"] = _loggedIn ? 3 : 0,
        ["parcel"] = _loggedIn ? new JsonObject
        {
            ["local_id"] = 1,
            ["name"] = "Fixture Parcel",
            ["allow_voice_chat"] = true,
            ["use_estate_voice_channel"] = false,
        } : null,
        ["region_allow_voice"] = _loggedIn,
        ["parcel_voice_query"] = new JsonObject
        {
            ["answered"] = _loggedIn,
            ["note"] = "fixture answer; not a grid reading",
        },
        ["note"] = "fixture answer; not a grid reading",
    };

    // ---------------- Locomotion fixture (parity) ----------------

    private JsonArray FixturePos() => new(_posX, _posY, _posZ);

    public (string? failure, JsonObject result) WalkTo(double x, double y, double z, bool run, int timeoutSeconds)
    {
        if (!_loggedIn) return ("not_logged_in", new JsonObject());
        if (x < 0 || x > 256 || y < 0 || y > 256 || z < 0 || z > 500)
            return ("target_out_of_region", new JsonObject());
        // The fixture covers the ground instantly; the result shape
        // is the real session's, stamped simulated by Status/VoiceInfo
        // parity and by the session's simulated flag.
        _followTarget = null;
        _posX = x; _posY = y; _posZ = z;
        _moveState = "idle";
        Emit("SelfPositionUpdated", new JsonObject { ["pos"] = FixturePos(), ["region"] = RegionName });
        return (null, new JsonObject
        {
            ["arrived"] = true,
            ["timed_out"] = false,
            ["stopped"] = false,
            ["target"] = new JsonArray(x, y, z),
            ["position"] = FixturePos(),
            ["movement_state"] = _moveState,
        });
    }

    public (string? failure, JsonObject result) Follow(string toUuid)
    {
        if (!_loggedIn) return ("not_logged_in", new JsonObject());
        if (!Guid.TryParse(toUuid, out _)) return ("invalid_uuid", new JsonObject());
        _followTarget = toUuid;
        _moveState = "following";
        return (null, new JsonObject
        {
            ["following"] = true,
            ["target"] = toUuid,
            ["movement_state"] = _moveState,
            ["position"] = FixturePos(),
        });
    }

    public JsonObject StopMove()
    {
        var was = _moveState != "idle";
        _moveState = "idle";
        _followTarget = null;
        return new JsonObject
        {
            ["stopped"] = was,
            ["movement_state"] = _moveState,
            ["position"] = _loggedIn ? FixturePos() : null,
        };
    }


    // ---------------- Eyes fixture (HB-15 parity) ----------------
    // Fixture census: a plain sittable bench (sit spot, NOT a
    // vehicle), a sittable sailboat (a vehicle with seats), a big
    // landmark tower, a small campfire, and one fixture avatar.
    // A test/smoke may replace the whole census by pointing
    // HEIMDALL_SIM_CENSUS_FILE at a JSON file of the shape
    // {"objects":[{name,uuid,x,y,z,sx,sy,sz,sit,sit_name,desc}],
    //  "avatars":[{name,uuid,x,y,z}]} — read fresh on every
    // look_around so a changed fixture proves the store diff.

    private static List<CensusObjectRaw> FixtureObjects()
    {
        var file = Environment.GetEnvironmentVariable("HEIMDALL_SIM_CENSUS_FILE");
        if (!string.IsNullOrEmpty(file) && File.Exists(file))
        {
            var root = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            var list = new List<CensusObjectRaw>();
            foreach (var n in root["objects"]!.AsArray())
                list.Add(new CensusObjectRaw(
                    n!["name"]?.GetValue<string>() ?? "", n["uuid"]!.GetValue<string>(),
                    n["x"]!.GetValue<double>(), n["y"]!.GetValue<double>(), n["z"]!.GetValue<double>(),
                    n["sx"]?.GetValue<double>() ?? 1, n["sy"]?.GetValue<double>() ?? 1, n["sz"]?.GetValue<double>() ?? 1,
                    n["sit_name"]?.GetValue<string>(), n["sit"]?.GetValue<bool>() ?? false,
                    n["desc"]?.GetValue<string>()));
            return list;
        }
        return new List<CensusObjectRaw>
        {
            new("Wooden Bench", "00000000-0000-0000-0000-0000000000e1", 132, 128, 24, 2, 0.6, 0.5, "sit", true, "A plain wooden bench to sit on."),
            new("Sailboat Windward", "00000000-0000-0000-0000-0000000000e2", 110, 140, 24, 6, 2, 3, "sit", true, "A small sailboat with bench seats."),
            new("Old Stone Tower", "00000000-0000-0000-0000-0000000000e3", 150, 160, 26, 8, 8, 20, null, false, "A tall stone tower."),
            new("Campfire", "00000000-0000-0000-0000-0000000000e4", 125, 122, 24, 1, 1, 0.5, null, false, "A crackling campfire."),
        };
    }

    private static List<CensusAvatarRaw> FixtureAvatars()
    {
        var file = Environment.GetEnvironmentVariable("HEIMDALL_SIM_CENSUS_FILE");
        if (!string.IsNullOrEmpty(file) && File.Exists(file))
        {
            var root = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            var list = new List<CensusAvatarRaw>();
            if (root["avatars"] is JsonArray avs)
                foreach (var n in avs)
                    list.Add(new CensusAvatarRaw(n!["name"]?.GetValue<string>() ?? "", n["uuid"]!.GetValue<string>(),
                        n["x"]!.GetValue<double>(), n["y"]!.GetValue<double>(), n["z"]!.GetValue<double>()));
            return list;
        }
        return new List<CensusAvatarRaw> { new("Fixture Friend", "00000000-0000-0000-0000-0000000000f1", 135, 135, 24) };
    }

    public JsonObject LookAround(double radiusM, bool updateStore)
    {
        if (!_loggedIn) return Eyes.NotLoggedIn(simulated: true);
        var snap = PlaceCensus.Build("Simulated Region", "Fixture Parcel", "fixture parcel",
            _posX, _posY, _posZ, _headingDeg, radiusM, FixtureObjects(), FixtureAvatars(),
            simulated: true, out var reply);
        return Eyes.Complete(snap, reply, updateStore);
    }

    public (string? failure, JsonObject result) TurnTo(double x, double y)
    {
        if (!_loggedIn) return ("not_logged_in", new JsonObject());
        _headingDeg = PlaceCensus.BearingDeg(x - _posX, y - _posY);
        return (null, new JsonObject
        {
            ["turned"] = true,
            ["target"] = new JsonArray(x, y),
            ["heading_deg"] = _headingDeg,
            ["position"] = FixturePos(),
        });
    }

    // ---------------- RLV fixture (parity with the real session) ----------------

    public string? WearOutfit(string folder) =>
        _loggedIn ? _rlv.Wear("wear_outfit", folder) : "not_logged_in";

    public string? UnwearOutfit(string folder) =>
        _loggedIn ? _rlv.Unwear("unwear_outfit", folder) : "not_logged_in";

    public JsonObject RlvOutfits() => new()
    {
        ["folders"] = new JsonArray(_rlv.ListOutfits().Select(p => (JsonNode)p).ToArray()),
        ["source"] = "fixture",
    };

    public JsonObject RlvStatus() => _rlv.Status();

    // ---------------- Outfit picture fixture (HB-12 parity) ----------------
    // The fixture folders carry REAL JPEG2000 bytes, encoded at first
    // use through the same AssetTexture road the grid path decodes,
    // so the simulated answer exercises the genuine decode+save
    // pipeline — only the inventory and the asset fetch are fixture.

    // A real 4x4 JPEG2000 codestream (the same red/green/blue
    // gradient the values below name), generated once offline with
    // Pillow/OpenJPEG and embedded because AssetTexture.Encode
    // needs the SkiaSharp native library, which this Linux host
    // does not carry for SkiaSharp 3.x — while AssetTexture.Decode
    // (CoreJ2K, pure managed) is proven working on it. The bytes
    // are a genuine picture asset, decoded by the genuine road.
    private static readonly byte[] FixtureJ2cBytes = Convert.FromBase64String(
        "AAAADGpQICANCocKAAAAFGZ0eXBqcDIgAAAAAGpwMiAAAAAtanAyaAAAABZpaGRyAAAABAAAAAQAAwcHAAAAAAAPY29scgEAAAAAABAAAADdanAyY/9P/1EALwAAAAAABAAAAAQAAAAAAAAAAAAAAAQAAAAEAAAAAAAAAAAAAwcBAQcBAQcBAf9SAAwAAAABAAIEBAAB/1wACkBASEhQSEhQ/2QAJQABQ3JlYXRlZCBieSBPcGVuSlBFRyB2ZXJzaW9uIDIuNS40/5AACgAAAAAAXwAB/5PD5wIJw+cCAsPnBAF/wfOBj7QIAwMfwPkAw+oCAAMDH8HzgY+0DAYG/3/A+QHD6gQADP9fCzxjP8B8IcHzgwAM/38LPGLA+QFD6gMADgoMGD//2Q==");

    private static byte[] FixtureJ2c() => FixtureJ2cBytes;

    private static readonly Dictionary<string, PictureCandidate> FixturePictures = new()
    {
        ["casual"] = new("casual preview", "00000000-0000-0000-0000-0000000000c1",
            "00000000-0000-0000-0000-0000000000d1", true),
        ["formal/gown"] = new("gown picture", "00000000-0000-0000-0000-0000000000c2",
            "00000000-0000-0000-0000-0000000000d2", true),
    };

    public JsonObject OutfitPicture(string folder)
    {
        var reply = OutfitPictures.BaseReply(folder, simulated: true);
        if (!_loggedIn) { reply["error"] = "not_logged_in"; return reply; }
        if (!FixtureFolders.Contains(folder)) { reply["error"] = "rlv_folder_not_found"; return reply; }
        // 'formal' is the no-picture fixture: it holds wearables only.
        if (!FixturePictures.TryGetValue(folder, out var pick))
        {
            reply["error"] = "no_picture_in_folder";
            reply["note"] = "fixture folder holds no texture/snapshot item";
            return reply;
        }
        return OutfitPictures.SaveAndReply(folder, pick, FixtureJ2c(), simulated: true);
    }

    public void ChatOnChannel(string message, int channel) =>
        Emit("ChatReceived", new JsonObject
        {
            ["from"] = AgentName ?? "Simulated Agent",
            ["from_uuid"] = AgentUuid ?? "00000000-0000-0000-0000-0000000000a1",
            ["msg"] = message,
            ["channel"] = channel,
            ["type"] = "Normal",
            ["source_pos"] = new JsonArray(128.0, 128.0, 24.0),
        });

    public string? WearFolder(string path) =>
        FixtureFolders.Contains(path) ? null : "rlv_folder_not_found";

    public string? UnwearFolder(string path) =>
        FixtureFolders.Contains(path) ? null : "rlv_folder_not_found";

    public List<string> ListOutfitPaths() => FixtureFolders.OrderBy(p => p).ToList();

    public List<string> FolderChildren(string path) =>
        FixtureFolders
            .Where(p => path.Length == 0 ? !p.Contains('/') :
                        p.StartsWith(path + "/") && !p[(path.Length + 1)..].Contains('/'))
            .Select(p => p.Split('/').Last())
            .OrderBy(n => n).ToList();

    public string? WornItemFolder(string itemRef) => null;

    public void SitOn(string targetUuid) { }
    public void StandUp() { }
    public void TeleportOffer(string region, double x, double y, double z) { }

    public string? Sit(string targetUuid) => _loggedIn ? null : "not_logged_in";

    public string? Stand() => _loggedIn ? null : "not_logged_in";

    public JsonObject Status() => new()
    {
        ["state"] = _loggedIn ? "logged_in" : "not_logged_in",
        ["logged_in"] = _loggedIn,
        ["simulated"] = true,
        ["core_version"] = CoreInfo.CoreVersion,
        ["dotnet_runtime"] = CoreInfo.DotNetRuntime,
        ["libremetaverse_version"] = CoreInfo.LibreMetaverseVersion,
        ["agent_name"] = AgentName,
        ["agent_uuid"] = AgentUuid,
        ["region"] = RegionName,
        ["position"] = _loggedIn ? FixturePos() : null,
        ["movement_state"] = _moveState,
        ["follow_target"] = _followTarget,
    };

    public void Dispose() { }
}
