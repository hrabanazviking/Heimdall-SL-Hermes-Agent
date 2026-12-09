using System.Text.Json.Nodes;
using OpenMetaverse;
using OpenMetaverse.Assets;

namespace Heimdall.Core;

/// <summary>One pending script dialog (HB-13), as shown to the avatar.</summary>
public sealed record PendingDialog(
    string ObjectName, string OwnerName, string OwnerUuid, string ObjectUuid,
    int Channel, string Message, IReadOnlyList<string> Buttons, DateTime ArrivedUtc)
{
    public JsonObject ToEventJson()
    {
        var buttons = new JsonArray();
        foreach (var b in Buttons) buttons.Add(b);
        return new JsonObject
        {
            ["object_name"] = ObjectName,
            ["owner_name"] = OwnerName,
            ["owner_uuid"] = OwnerUuid,
            ["object_uuid"] = ObjectUuid,
            ["channel"] = Channel,
            ["message"] = Message,
            ["buttons"] = buttons,
        };
    }
}

/// <summary>
/// Thread-safe pending-dialog registry. Touched from LibreMetaverse
/// packet threads (registration) and IPC command threads (lookup +
/// removal), so every access is locked.
/// </summary>
public sealed class PendingDialogRegistry
{
    private readonly object _lock = new();
    private readonly Dictionary<string, PendingDialog> _byKey = new();
    private static string Key(int channel, string objectUuid) => channel + "|" + objectUuid.ToLowerInvariant();

    public void Register(PendingDialog dialog)
    {
        lock (_lock) { _byKey[Key(dialog.Channel, dialog.ObjectUuid)] = dialog; }
    }

    /// <summary>Find by channel, narrowed by object UUID when given.
    /// With several dialogs on one channel the most recent wins.</summary>
    public PendingDialog? Find(int channel, string? objectUuid)
    {
        lock (_lock)
        {
            if (!string.IsNullOrEmpty(objectUuid))
                return _byKey.TryGetValue(Key(channel, objectUuid), out var exact) ? exact : null;
            PendingDialog? best = null;
            foreach (var d in _byKey.Values)
                if (d.Channel == channel && (best == null || d.ArrivedUtc > best.ArrivedUtc)) best = d;
            return best;
        }
    }

    public bool Remove(PendingDialog dialog)
    {
        lock (_lock) { return _byKey.Remove(Key(dialog.Channel, dialog.ObjectUuid)); }
    }

    public int Count { get { lock (_lock) { return _byKey.Count; } } }
}

/// <summary>One inventory item reduced to the folder_items projection.</summary>
public sealed record FolderItemInfo(string Name, string Uuid, string AssetUuid, string AssetType, string InventoryType)
{
    public JsonObject ToJson() => new()
    {
        ["name"] = Name,
        ["uuid"] = Uuid,
        ["asset_uuid"] = AssetUuid,
        ["asset_type"] = AssetType,
        ["inventory_type"] = InventoryType,
    };
}

/// <summary>
/// Notecard encode/decode through the pinned library's real
/// AssetNotecard road — used by the real session (downloaded asset
/// bytes), the simulated fixture (encoded in-process), and tests.
/// </summary>
public static class NotecardCodec
{
    public static byte[] Encode(string bodyText)
    {
        var card = new AssetNotecard { BodyText = bodyText, EmbeddedItems = new List<InventoryItem>() };
        card.Encode();
        return card.AssetData;
    }

    public static (string? bodyText, List<string> embeddedNames, string? error) Decode(string assetUuid, byte[] data)
    {
        try
        {
            if (!Guid.TryParse(assetUuid, out _)) return (null, new List<string>(), "invalid_uuid");
            var card = new AssetNotecard(new UUID(assetUuid), data);
            if (!card.Decode()) return (null, new List<string>(), "notecard_decode_failed");
            var names = new List<string>();
            if (card.EmbeddedItems != null)
                foreach (var item in card.EmbeddedItems) names.Add(item.Name);
            return (card.BodyText ?? "", names, null);
        }
        catch (Exception ex) { return (null, new List<string>(), "notecard_decode_failed: " + ex.GetType().Name); }
    }

    public static JsonObject BaseReply(bool simulated) => new()
    {
        ["body_text"] = null,
        ["embedded_items"] = new JsonArray(),
        ["item_name"] = null,
        ["asset_uuid"] = null,
        ["simulated"] = simulated,
        ["error"] = null,
    };

    public static JsonObject FillReply(JsonObject reply, string bodyText, List<string> embeddedNames)
    {
        reply["body_text"] = bodyText;
        var arr = new JsonArray();
        foreach (var n in embeddedNames) arr.Add(n);
        reply["embedded_items"] = arr;
        return reply;
    }
}
