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

    private static readonly string[] FixtureFolders = { "casual", "formal", "formal/gown" };

    // ---------------- HB-13 fixtures: dialogs, folder items, notecard ----------------
    private readonly PendingDialogRegistry _dialogs = new();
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

    private static byte[]? _fixtureJ2c;

    private static byte[] FixtureJ2c()
    {
        if (_fixtureJ2c != null) return _fixtureJ2c;
        var img = new ManagedImage(4, 4, ManagedImage.ImageChannels.Color);
        for (var i = 0; i < 16; i++)
        {
            img.Red[i] = (byte)(40 + i * 10);
            img.Green[i] = (byte)(120 + i * 5);
            img.Blue[i] = (byte)(200 - i * 8);
        }
        var texture = new AssetTexture(img);
        texture.Encode();
        _fixtureJ2c = texture.AssetData;
        return _fixtureJ2c;
    }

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
