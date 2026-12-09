using System.Text.Json.Nodes;

namespace Heimdall.Core;

// Bundle 7 shared shapes: inventory-walk tree, profile/worn reply
// builders, and the feed kind classifier. Used by both sessions so
// the real and simulated answers carry identical field names.

/// <summary>One inventory item in a walk / object-contents census.</summary>
public sealed class WalkItem
{
    public string Name = "";
    public string ItemUuid = "";
    public string AssetUuid = "";
    public string AssetType = "";
    public string InventoryType = "";
    public JsonObject ToJson() => new()
    {
        ["name"] = Name,
        ["item_uuid"] = ItemUuid,
        ["asset_uuid"] = AssetUuid,
        ["asset_type"] = AssetType,
        ["inventory_type"] = InventoryType,
    };
}

/// <summary>One folder of the full inventory walk.</summary>
public sealed class WalkFolder
{
    public string Name = "";
    public string Path = "";
    public string Uuid = "";
    public List<WalkItem> Items { get; } = new();
    public List<WalkFolder> Children { get; } = new();

    public JsonObject ToTreeJson()
    {
        var items = new JsonArray();
        foreach (var i in Items) items.Add(i.ToJson());
        var children = new JsonArray();
        foreach (var c in Children) children.Add(c.ToTreeJson());
        return new JsonObject
        {
            ["name"] = Name,
            ["path"] = Path,
            ["uuid"] = Uuid,
            ["item_count"] = Items.Count,
            ["items"] = items,
            ["children"] = children,
        };
    }

    public void Flatten(List<WalkFolder> into)
    {
        into.Add(this);
        foreach (var c in Children) c.Flatten(into);
    }

    public int TotalItems()
    {
        var n = Items.Count;
        foreach (var c in Children) n += c.TotalItems();
        return n;
    }

    public static JsonObject Reply(WalkFolder? root, bool simulated, string source, string? error, string? note)
    {
        var flat = new List<WalkFolder>();
        root?.Flatten(flat);
        var folders = new JsonArray();
        foreach (var f in flat)
        {
            var items = new JsonArray();
            foreach (var i in f.Items) items.Add(i.ToJson());
            folders.Add(new JsonObject
            {
                ["path"] = f.Path,
                ["uuid"] = f.Uuid,
                ["item_count"] = f.Items.Count,
                ["items"] = items,
            });
        }
        var reply = new JsonObject
        {
            ["root_uuid"] = root?.Uuid,
            ["folders"] = folders,
            ["tree"] = root?.ToTreeJson(),
            ["folder_count"] = flat.Count,
            ["item_count"] = root?.TotalItems() ?? 0,
            ["simulated"] = simulated,
            ["source"] = source,
            ["error"] = error,
        };
        if (note != null) reply["note"] = note;
        return reply;
    }
}

/// <summary>One profile pick, reduced to the seam's fields.</summary>
public sealed record PickInfo(string PickUuid, string Name, string Description,
    string SnapshotUuid, string? Location, string? SimName)
{
    public JsonObject ToJson() => new()
    {
        ["pick_uuid"] = PickUuid,
        ["name"] = Name,
        ["description"] = Description,
        ["snapshot_uuid"] = SnapshotUuid,
        ["location"] = Location,
        ["sim_name"] = SimName,
    };
}

public static class ProfileReply
{
    public static JsonObject Build(string avatarUuid, string? aboutText, string? firstLifeText,
        string? profileImageUuid, string? firstLifeImageUuid, string? profileUrl,
        string? partnerUuid, string? bornOn, IReadOnlyList<PickInfo> picks,
        bool simulated, string source, string? error, string? note = null)
    {
        var arr = new JsonArray();
        foreach (var p in picks) arr.Add(p.ToJson());
        var reply = new JsonObject
        {
            ["avatar_uuid"] = avatarUuid,
            ["about_text"] = aboutText,
            ["first_life_text"] = firstLifeText,
            ["profile_image_uuid"] = profileImageUuid,
            ["first_life_image_uuid"] = firstLifeImageUuid,
            ["profile_url"] = profileUrl,
            ["partner_uuid"] = partnerUuid,
            ["born_on"] = bornOn,
            ["picks"] = arr,
            ["pick_count"] = picks.Count,
            ["simulated"] = simulated,
            ["source"] = source,
            ["error"] = error,
        };
        if (note != null) reply["note"] = note;
        return reply;
    }

    public static JsonObject Error(string avatarUuid, bool simulated, string error) =>
        Build(avatarUuid, null, null, null, null, null, null, null,
            Array.Empty<PickInfo>(), simulated, simulated ? "fixture" : "live", error);
}

/// <summary>One worn entry (wearable or attachment) for worn_state.</summary>
public sealed record WornEntry(string Name, string? ItemUuid, string Kind,
    string? WearableType, string? AttachPoint, string? Folder)
{
    public JsonObject ToJson() => new()
    {
        ["name"] = Name,
        ["item_uuid"] = ItemUuid,
        ["folder"] = Folder,
        ["kind"] = Kind,
        ["wearable_type"] = WearableType,
        ["attach_point"] = AttachPoint,
    };
}

public static class WornReply
{
    // Shape follows the store's worn.json: avatar / as_of / source /
    // worn[] with name + item_uuid + folder per entry.
    public static JsonObject Build(string? avatar, string source, bool simulated,
        IReadOnlyList<WornEntry> worn, string? error)
    {
        var arr = new JsonArray();
        foreach (var w in worn) arr.Add(w.ToJson());
        return new JsonObject
        {
            ["avatar"] = avatar,
            ["as_of"] = DateTimeOffset.Now.ToString("o"),
            ["source"] = source,
            ["simulated"] = simulated,
            ["worn"] = arr,
            ["worn_count"] = worn.Count,
            ["error"] = error,
        };
    }
}

/// <summary>
/// Feed kind-stamping (bundle 7 item 5). Classification derives from
/// the simulator's own report, never from the message text: chat
/// SourceType System/Agent/Object, with self and own-object checks
/// against the avatar's own AgentID. Object source UUIDs rotate per
/// session, so object payloads are stamped source_uuid_scope
/// "session": the UUID names an utterance, not a durable identity.
/// </summary>
public static class EventKinds
{
    public static string ClassifyChat(string sourceType, string sourceId, string ownerId, string selfId)
    {
        var hasSelf = !string.IsNullOrEmpty(selfId)
            && selfId != "00000000-0000-0000-0000-000000000000";
        if (sourceType == "System") return "system";
        if (sourceType == "Agent")
            return hasSelf && string.Equals(sourceId, selfId, StringComparison.OrdinalIgnoreCase)
                ? "self" : "avatar";
        if (sourceType == "Object")
            return hasSelf && string.Equals(ownerId, selfId, StringComparison.OrdinalIgnoreCase)
                ? "object_worn" : "object_world";
        return "unknown";
    }

    public static string ClassifyIM(string fromId, string selfId)
    {
        var hasSelf = !string.IsNullOrEmpty(selfId)
            && selfId != "00000000-0000-0000-0000-000000000000";
        return hasSelf && string.Equals(fromId, selfId, StringComparison.OrdinalIgnoreCase)
            ? "self" : "avatar";
    }

    public static void Stamp(JsonObject payload, string kind, string speakerUuid, string name)
    {
        payload["source_kind"] = kind;
        payload["speaker_uuid"] = speakerUuid;
        // The feed historically carried one name field; username and
        // display_name are both populated from it, distinctly named,
        // never invented separately.
        payload["username"] = name;
        payload["display_name"] = name;
        if (kind == "object_worn" || kind == "object_world")
            payload["source_uuid_scope"] = "session";
    }
}

/// <summary>The real 4x4 JPEG2000 codestream the HB-12 tests use,
/// shared by the bundle-7 fixtures (album texture + object texture).</summary>
public static class FixtureAssets
{
    public const string J2cBase64 =
        "AAAADGpQICANCocKAAAAFGZ0eXBqcDIgAAAAAGpwMiAAAAAtanAyaAAAABZpaGRyAAAABAAAAAQAAwcHAAAAAAAPY29scgEAAAAAABAAAADdanAyY/9P/1EALwAAAAAABAAAAAQAAAAAAAAAAAAAAAQAAAAEAAAAAAAAAAAAAwcBAQcBAQcBAf9SAAwAAAABAAIEBAAB/1wACkBASEhQSEhQ/2QAJQABQ3JlYXRlZCBieSBPcGVuSlBFRyB2ZXJzaW9uIDIuNS40/5AACgAAAAAAXwAB/5PD5wIJw+cCAsPnBAF/wfOBj7QIAwMfwPkAw+oCAAMDH8HzgY+0DAYG/3/A+QHD6gQADP9fCzxjP8B8IcHzgwAM/38LPGLA+QFD6gMADgoMGD//2Q==";
    public static byte[] J2c() => Convert.FromBase64String(J2cBase64);
}
