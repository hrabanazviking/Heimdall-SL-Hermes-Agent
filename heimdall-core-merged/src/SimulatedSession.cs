using System.Text.Json.Nodes;
using OpenMetaverse.Assets;
using OpenMetaverse.Imaging;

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

    // ---------------- HB-13 fixtures: dialogs, folder items, notecard ----------------
    private readonly PendingDialogRegistry _dialogs = new();
    // HB-4 fixture voice: same VoiceSupport state machine, no grid.
    private readonly VoiceSupport _voice;
    /// <summary>Replies recorded by the fixture DialogReply, for tests.</summary>
    public List<(int Channel, int ButtonIndex, string ButtonLabel, string ObjectUuid)> DialogReplies { get; } = new();

    public const string FixtureNotecardName = "HUD Manual";
    public const string FixtureNotecardText = "Fixture HUD manual. Press ON to enable, OFF to disable. Channel -1234 listens for commands.";
    public const string FixtureNotecardAssetUuid = "00000000-0000-0000-0000-0000000000e1";

    private static readonly Dictionary<string, List<FolderItemInfo>> FixtureItems = new()
    {
        ["casual"] = new()
        {
            new("casual preview", "00000000-0000-0000-0000-0000000000c1", "00000000-0000-0000-0000-0000000000d1", "Texture", "Texture"),
            new("Casual HUD", "00000000-0000-0000-0000-0000000000c3", "00000000-0000-0000-0000-0000000000d3", "Object", "Object"),
            new(FixtureNotecardName, "00000000-0000-0000-0000-0000000000c4", FixtureNotecardAssetUuid, "Notecard", "Notecard"),
        },
        ["formal"] = new()
        {
            new("Formal HUD", "00000000-0000-0000-0000-0000000000c5", "00000000-0000-0000-0000-0000000000d5", "Object", "Object"),
        },
        ["formal/gown"] = new()
        {
            new("gown picture", "00000000-0000-0000-0000-0000000000c2", "00000000-0000-0000-0000-0000000000d2", "Texture", "Texture"),
        },
    };

    public SimulatedSession()
    {
        _rlv = new RlvEngine(this, o => Emit(o["event"]?.GetValue<string>() ?? "RlvEvent", o));
        _voice = new VoiceSupport(null, simulated: true, (n, p) => Emit(n, p));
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
        _voice.Stop();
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
        var heard = new JsonObject
        {
            ["from"] = "Simulated Resident",
            ["from_uuid"] = "00000000-0000-0000-0000-0000000000b1",
            ["msg"] = "Simulated reply: I heard you.",
            ["channel"] = channel,
            ["type"] = "Normal",
            ["source_pos"] = new JsonArray(128.0, 128.0, 24.0),
        };
        EventKinds.Stamp(heard, EventKinds.ClassifyChat("Agent",
            "00000000-0000-0000-0000-0000000000b1", "", AgentUuid ?? ""),
            "00000000-0000-0000-0000-0000000000b1", "Simulated Resident");
        Emit("ChatReceived", heard);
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

    // ---------------- HB-13: HUD dialogs, folder items, notecards (fixture parity) ----------------

    public string? SimulateDialog(string objectName, string ownerName, string ownerUuid,
        string objectUuid, int channel, string message, IReadOnlyList<string> buttons)
    {
        if (!_loggedIn) return "not_logged_in";
        var dialog = new PendingDialog(objectName, ownerName, ownerUuid, objectUuid, channel, message,
            new List<string>(buttons), DateTime.UtcNow);
        _dialogs.Register(dialog);
        Emit("ScriptDialogReceived", dialog.ToEventJson());
        return null;
    }

    public PendingDialog? FindPendingDialog(int channel, string? objectUuid) => _dialogs.Find(channel, objectUuid);

    public string? DialogReply(int channel, int buttonIndex, string buttonLabel, string objectUuid)
    {
        if (!_loggedIn) return "not_logged_in";
        if (!Guid.TryParse(objectUuid, out _)) return "invalid_uuid";
        // Text-box answers ride this same call: buttonIndex 0, label = typed text.
        DialogReplies.Add((channel, buttonIndex, buttonLabel, objectUuid));
        var pending = _dialogs.Find(channel, objectUuid);
        if (pending != null) _dialogs.Remove(pending);
        Emit("DialogReplied", new JsonObject
        {
            ["channel"] = channel, ["button_index"] = buttonIndex,
            ["button_label"] = buttonLabel, ["object_uuid"] = objectUuid,
        });
        return null;
    }

    public JsonObject FolderItems(string folder)
    {
        var reply = new JsonObject { ["folder"] = folder, ["items"] = new JsonArray(), ["simulated"] = true, ["source"] = "fixture", ["error"] = null };
        if (!_loggedIn) { reply["error"] = "not_logged_in"; return reply; }
        if (!FixtureFolders.Contains(folder)) { reply["error"] = "rlv_folder_not_found"; return reply; }
        var arr = new JsonArray();
        if (FixtureItems.TryGetValue(folder, out var items))
            foreach (var i in items) arr.Add(i.ToJson());
        reply["items"] = arr;
        return reply;
    }

    public JsonObject NotecardText(string? folder, string? item, string? assetUuid)
    {
        var reply = NotecardCodec.BaseReply(simulated: true);
        if (!_loggedIn) { reply["error"] = "not_logged_in"; return reply; }
        FolderItemInfo? found = null; string? foundFolder = null;
        if (!string.IsNullOrEmpty(assetUuid))
        {
            foreach (var (f, items) in FixtureItems)
                foreach (var i in items) if (i.AssetUuid == assetUuid) { found = i; foundFolder = f; break; }
            if (found == null) { reply["error"] = "item_not_found"; return reply; }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(item))
            { reply["error"] = "folder_and_item_or_asset_uuid_required"; return reply; }
            if (!FixtureFolders.Contains(folder)) { reply["error"] = "rlv_folder_not_found"; return reply; }
            if (FixtureItems.TryGetValue(folder, out var items))
                found = items.FirstOrDefault(i => i.Name.Equals(item, StringComparison.OrdinalIgnoreCase));
            if (found == null) { reply["error"] = "item_not_found"; return reply; }
            foundFolder = folder;
        }
        if (found.InventoryType != "Notecard" && found.AssetType != "Notecard")
        { reply["error"] = "not_a_notecard"; reply["item_name"] = found.Name; return reply; }
        reply["asset_uuid"] = found.AssetUuid; reply["item_name"] = found.Name;
        // The fixture bytes are a REAL encoded notecard asset, so the
        // answer round-trips through the pinned AssetNotecard decoder.
        var bytes = NotecardCodec.Encode(FixtureNotecardText);
        var (body, embedded, decodeError) = NotecardCodec.Decode(found.AssetUuid, bytes);
        if (decodeError != null) { reply["error"] = decodeError; return reply; }
        return NotecardCodec.FillReply(reply, body!, embedded);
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

    // ---------------- HB-4 voice fixture (parity) ----------------

    public (string? failure, JsonObject result) VoiceStart()
    {
        if (!_loggedIn) return ("not_logged_in", _voice.StatusJson());
        return _voice.Start();
    }

    public JsonObject VoiceStop() => _voice.Stop();

    public (string? failure, JsonObject result) VoiceSay(string path)
    {
        if (!_loggedIn) return ("not_logged_in", _voice.StatusJson());
        return _voice.Say(path);
    }

    public JsonObject VoiceStatus() => _voice.StatusJson();

    public JsonObject VoiceDiag() => _voice.DiagJson();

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

    public void ChatOnChannel(string message, int channel)
    {
        var own = new JsonObject
        {
            ["from"] = AgentName ?? "Simulated Agent",
            ["from_uuid"] = AgentUuid ?? "00000000-0000-0000-0000-0000000000a1",
            ["msg"] = message,
            ["channel"] = channel,
            ["type"] = "Normal",
            ["source_pos"] = new JsonArray(128.0, 128.0, 24.0),
        };
        EventKinds.Stamp(own, EventKinds.ClassifyChat("Agent",
            own["from_uuid"]!.GetValue<string>(), "", own["from_uuid"]!.GetValue<string>()),
            own["from_uuid"]!.GetValue<string>(), own["from"]!.GetValue<string>());
        Emit("ChatReceived", own);
    }

    // ---------------- Bundle 7 event fixtures ----------------
    // Drive the kind classifier end-to-end: object chat from her own
    // object (object_worn) vs someone else's (object_world), a system
    // line, and an incoming IM (avatar).

    public void SimulateObjectChat(string objectName, string objectUuid, string ownerUuid, string message)
    {
        var payload = new JsonObject
        {
            ["from"] = objectName,
            ["from_uuid"] = objectUuid,
            ["msg"] = message,
            ["channel"] = 0,
            ["type"] = "Normal",
            ["source_pos"] = new JsonArray(128.0, 128.0, 24.0),
        };
        EventKinds.Stamp(payload, EventKinds.ClassifyChat("Object", objectUuid, ownerUuid, AgentUuid ?? ""),
            objectUuid, objectName);
        Emit("ChatReceived", payload);
    }

    public void SimulateSystemChat(string message)
    {
        var payload = new JsonObject
        {
            ["from"] = "Second Life",
            ["from_uuid"] = "00000000-0000-0000-0000-000000000000",
            ["msg"] = message,
            ["channel"] = 0,
            ["type"] = "Normal",
            ["source_pos"] = new JsonArray(128.0, 128.0, 24.0),
        };
        EventKinds.Stamp(payload, EventKinds.ClassifyChat("System",
            "00000000-0000-0000-0000-000000000000", "", AgentUuid ?? ""),
            "00000000-0000-0000-0000-000000000000", "Second Life");
        Emit("ChatReceived", payload);
    }

    public void SimulateIncomingIM(string fromName, string fromUuid, string message)
    {
        var payload = new JsonObject
        {
            ["from"] = fromName,
            ["from_uuid"] = fromUuid,
            ["msg"] = message,
            ["timestamp"] = DateTime.UtcNow.ToString("o"),
        };
        EventKinds.Stamp(payload, EventKinds.ClassifyIM(fromUuid, AgentUuid ?? ""), fromUuid, fromName);
        Emit("IMReceived", payload);
    }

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
        ["voice"] = _voice.StatusJson(),
    };

    // ---------------- Bundle 7 fixtures: walk, objects, profiles, worn ----------------
    public const string AlbumTextureItemUuid = "10000000-0000-0000-0000-000000000011";
    public const string AlbumTextureAssetUuid = "10000000-0000-0000-0000-000000000021";
    public const string PictureBoxItemUuid = "10000000-0000-0000-0000-000000000012";
    public const string BoxTextureItemUuid = "10000000-0000-0000-0000-000000000013";
    public const string BoxTextureAssetUuid = "10000000-0000-0000-0000-000000000023";
    public const string ResidentUuid = "00000000-0000-0000-0000-0000000000b1";

    private static WalkItem WI(string n, string i, string a, string at, string it) =>
        new() { Name = n, ItemUuid = i, AssetUuid = a, AssetType = at, InventoryType = it };

    private static WalkFolder FixtureWalkTree()
    {
        var root = new WalkFolder { Name = "", Path = "", Uuid = "10000000-0000-0000-0000-000000000001" };
        var rlv = new WalkFolder { Name = "#RLV", Path = "#RLV", Uuid = "10000000-0000-0000-0000-000000000002" };
        WalkFolder RlvChild(string rel, string uuid)
        {
            var f = new WalkFolder { Name = rel.Split('/').Last(), Path = "#RLV/" + rel, Uuid = uuid };
            if (FixtureItems.TryGetValue(rel, out var items))
                foreach (var i in items) f.Items.Add(WI(i.Name, i.Uuid, i.AssetUuid, i.AssetType, i.InventoryType));
            return f;
        }
        var casual = RlvChild("casual", "10000000-0000-0000-0000-000000000003");
        var formal = RlvChild("formal", "10000000-0000-0000-0000-000000000004");
        var gown = RlvChild("formal/gown", "10000000-0000-0000-0000-000000000005");
        formal.Children.Add(gown);
        rlv.Children.Add(casual); rlv.Children.Add(formal);
        var album = new WalkFolder { Name = "Photo Album", Path = "Photo Album", Uuid = "10000000-0000-0000-0000-000000000006" };
        album.Items.Add(WI("album photo", AlbumTextureItemUuid, AlbumTextureAssetUuid, "Texture", "Texture"));
        album.Items.Add(WI("Picture Box", PictureBoxItemUuid, "10000000-0000-0000-0000-000000000022", "Object", "Object"));
        root.Children.Add(rlv); root.Children.Add(album);
        return root;
    }

    private static List<WalkItem> FixtureObjectContents() => new()
    {
        WI("box texture", BoxTextureItemUuid, BoxTextureAssetUuid, "Texture", "Texture"),
        WI("box note", "10000000-0000-0000-0000-000000000014", "10000000-0000-0000-0000-000000000024", "Notecard", "Notecard"),
    };

    private static (WalkFolder folder, WalkItem item)? FindFixtureItem(string? folder, string? item, string? itemUuid)
    {
        var flat = new List<WalkFolder>();
        FixtureWalkTree().Flatten(flat);
        foreach (var f in flat)
            foreach (var i in f.Items)
            {
                if (!string.IsNullOrEmpty(itemUuid) && i.ItemUuid == itemUuid) return (f, i);
                if (!string.IsNullOrEmpty(item) && i.Name.Equals(item, StringComparison.OrdinalIgnoreCase)
                    && (string.IsNullOrEmpty(folder) || f.Path.Equals(folder, StringComparison.OrdinalIgnoreCase)
                        || ("#RLV/" + folder).Equals(f.Path, StringComparison.OrdinalIgnoreCase)))
                    return (f, i);
            }
        return null;
    }

    public JsonObject InventoryWalk()
    {
        if (!_loggedIn) return WalkFolder.Reply(null, true, "fixture", "not_logged_in", null);
        return WalkFolder.Reply(FixtureWalkTree(), true, "fixture", null, null);
    }

    public JsonObject ObjectContents(string? folder, string? item, string? itemUuid)
    {
        var reply = new JsonObject
        {
            ["object_name"] = null, ["object_item_uuid"] = null, ["object_asset_uuid"] = null,
            ["contents"] = new JsonArray(), ["simulated"] = true, ["source"] = "fixture",
            ["rezzed"] = false, ["cleaned_up"] = true, ["error"] = null,
            ["note"] = "fixture: no in-world copy exists to rez; the inventory original is untouched",
        };
        if (!_loggedIn) { reply["error"] = "not_logged_in"; return reply; }
        var found = FindFixtureItem(folder, item, itemUuid);
        if (found == null) { reply["error"] = "item_not_found"; return reply; }
        var it = found.Value.item;
        if (it.InventoryType != "Object" && it.AssetType != "Object") { reply["error"] = "not_an_object"; reply["object_name"] = it.Name; return reply; }
        reply["object_name"] = it.Name; reply["object_item_uuid"] = it.ItemUuid; reply["object_asset_uuid"] = it.AssetUuid;
        var arr = new JsonArray();
        foreach (var c in FixtureObjectContents()) arr.Add(c.ToJson());
        reply["contents"] = arr;
        reply["content_count"] = FixtureObjectContents().Count;
        return reply;
    }

    public JsonObject OutfitPictureFrom(string source, string folder, string? item, string? itemUuid)
    {
        if (source == "folder")
        {
            if (!_loggedIn) { var r = OutfitPictures.BaseReply(folder, true); r["error"] = "not_logged_in"; return r; }
            var rel = folder.StartsWith("#RLV/", StringComparison.Ordinal) ? folder[5..] : folder;
            if (FixtureFolders.Contains(rel)) return OutfitPicture(rel);
            if (folder.Equals("Photo Album", StringComparison.OrdinalIgnoreCase))
            {
                var pick = new PictureCandidate("album photo", AlbumTextureItemUuid, AlbumTextureAssetUuid, true);
                return OutfitPictures.SaveAndReply(folder, pick, FixtureAssets.J2c(), simulated: true);
            }
            var miss = OutfitPictures.BaseReply(folder, true); miss["error"] = "folder_not_found"; return miss;
        }
        if (source == "object")
        {
            var label = item ?? "Picture Box";
            var reply = OutfitPictures.BaseReply(label, true);
            if (!_loggedIn) { reply["error"] = "not_logged_in"; return reply; }
            var found = FindFixtureItem(folder.Length > 0 ? folder : null, item, itemUuid)
                        ?? FindFixtureItem(null, "Picture Box", null);
            if (found == null || (found.Value.item.InventoryType != "Object" && found.Value.item.AssetType != "Object"))
            { reply["error"] = "item_not_found"; return reply; }
            var tex = FixtureObjectContents().FirstOrDefault(c => c.AssetType == "Texture");
            if (tex == null) { reply["error"] = "no_picture_in_object"; return reply; }
            var pick = new PictureCandidate(tex.Name, tex.ItemUuid, tex.AssetUuid, true);
            var saved = OutfitPictures.SaveAndReply(found.Value.item.Name, pick, FixtureAssets.J2c(), simulated: true);
            saved["source"] = "object";
            saved["source_object"] = found.Value.item.Name;
            saved["source_object_item_uuid"] = found.Value.item.ItemUuid;
            return saved;
        }
        var bad = OutfitPictures.BaseReply(folder, true); bad["error"] = "unknown_picture_source"; return bad;
    }

    private static JsonObject FixtureProfile(string uuid)
    {
        if (uuid == "00000000-0000-0000-0000-0000000000a1")
            return ProfileReply.Build(uuid,
                "Fixture second-life about text.", "Fixture first-life text.",
                "10000000-0000-0000-0000-000000000041", "10000000-0000-0000-0000-000000000042",
                "https://world.secondlife.com/resident/00000000-0000-0000-0000-0000000000a1",
                "20000000-0000-0000-0000-000000000001", "Fixture born date",
                new List<PickInfo>
                {
                    new("10000000-0000-0000-0000-000000000051", "Fixture Home", "A quiet fixture parcel.",
                        "10000000-0000-0000-0000-000000000061", "Simulated Region (128, 128, 24)", "Simulated Region"),
                    new("10000000-0000-0000-0000-000000000052", "Fixture Gallery", "Pictures on fixture walls.",
                        "10000000-0000-0000-0000-000000000062", "Simulated Region (140, 150, 24)", "Simulated Region"),
                }, true, "fixture", null);
        if (uuid == ResidentUuid)
            return ProfileReply.Build(uuid,
                "Fixture resident about.", "Fixture resident first life.",
                "10000000-0000-0000-0000-000000000044", null, null, null, null,
                new List<PickInfo>
                {
                    new("10000000-0000-0000-0000-000000000053", "Resident Corner", "The resident fixture pick.",
                        "10000000-0000-0000-0000-000000000063", "Simulated Region (100, 100, 24)", "Simulated Region"),
                }, true, "fixture", null);
        return ProfileReply.Error(uuid, true, "profile_not_found");
    }

    public JsonObject SelfProfile()
    {
        if (!_loggedIn) return ProfileReply.Error(AgentUuid ?? "", true, "not_logged_in");
        return FixtureProfile(AgentUuid!);
    }

    public JsonObject ProfileRead(string avatarUuid)
    {
        if (!_loggedIn) return ProfileReply.Error(avatarUuid, true, "not_logged_in");
        if (!Guid.TryParse(avatarUuid, out _)) return ProfileReply.Error(avatarUuid, true, "invalid_uuid");
        return FixtureProfile(avatarUuid);
    }

    public JsonObject WornState()
    {
        if (!_loggedIn) return WornReply.Build(null, "fixture", true, Array.Empty<WornEntry>(), "not_logged_in");
        return WornReply.Build(AgentName, "fixture", true, new List<WornEntry>
        {
            new("Fixture Shirt", "10000000-0000-0000-0000-000000000031", "wearable", "Shirt", null, "#RLV/casual"),
            new("Fixture Pants", "10000000-0000-0000-0000-000000000032", "wearable", "Pants", null, "#RLV/casual"),
            new("Fixture HUD", "10000000-0000-0000-0000-000000000033", "attachment", null, "HUD Top Left", null),
        }, null);
    }

    public void Dispose() { }
}
