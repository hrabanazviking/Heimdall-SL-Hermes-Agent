using System.Text.Json.Nodes;

namespace Heimdall.Core;

/// <summary>
/// The world as the RLV engine needs it. Implemented by the real
/// session (LibreMetaverse inventory + appearance) and by the
/// simulated session (fixture tree), so one engine serves both and
/// the parser/state logic is unit-testable without a grid.
/// All paths are relative to the #RLV shared folder root.
/// </summary>
public interface IRlvWorld
{
    /// <summary>Speak on an arbitrary chat channel (RLV replies).</summary>
    void ChatOnChannel(string message, int channel);
    /// <summary>Wear every wearable/attachment under a #RLV folder.</summary>
    string? WearFolder(string path);
    /// <summary>Remove every wearable/attachment worn from a folder.</summary>
    string? UnwearFolder(string path);
    /// <summary>All folder paths under #RLV, recursive, '/'-joined.</summary>
    List<string> ListOutfitPaths();
    /// <summary>Subfolder names directly under a #RLV path ('' = root).</summary>
    List<string> FolderChildren(string path);
    /// <summary>#RLV-relative folder path an item (name or UUID) is worn from, or null.</summary>
    string? WornItemFolder(string itemRef);
    void SitOn(string targetUuid);
    void StandUp();
    void TeleportOffer(string region, double x, double y, double z);
}

/// <summary>
/// RestrainedLove (RLV) engine, slice 1. Listens to OwnerSay chat
/// carrying @commands, answers the @versionnew handshake so the
/// avatar registers as RLV-capable, and implements the widely-used
/// core set: outfit wear/remove (@addoutfit/@remoutfit and the
/// attach-folder forms @addattach/@remattach), sit/stand
/// (@sit/@unsit/@stand), teleport offers (@tpto), and the query
/// family (@getoutfit, @getinv, @getpath, @findfolder, @version*).
/// Restrictions are registered generically (@x=add/rem) and enforced
/// on the actions this engine performs. Anything not implemented is
/// logged and emitted as an RlvEvent, never silently swallowed.
///
/// Safety shape: the engine can only ever act on the avatar's own
/// body and inventory. There is no code path here to L$ transfers,
/// inventory gives, or any other resident's state.
/// </summary>
public sealed class RlvEngine
{
    public const string VersionString = "RestrainedLove viewer v2.9.0";
    public const string VersionNumber = "2090000";

    private readonly IRlvWorld _world;
    private readonly Action<JsonObject> _emit;
    private readonly Dictionary<string, HashSet<string>> _restrictions = new();
    private readonly HashSet<string> _wornFolders = new();
    private bool _sitting;

    public RlvEngine(IRlvWorld world, Action<JsonObject> emit)
    {
        _world = world;
        _emit = emit;
    }

    public IReadOnlyCollection<string> WornFolders => _wornFolders;
    public bool Sitting => _sitting;

    public JsonObject Status() => new()
    {
        ["engine"] = "rlv",
        ["version"] = VersionString,
        ["active"] = new JsonArray(_restrictions.Keys.OrderBy(k => k).Select(k => (JsonNode)k).ToArray()),
        ["worn_outfits"] = new JsonArray(_wornFolders.OrderBy(k => k).Select(k => (JsonNode)k).ToArray()),
        ["sitting"] = _sitting,
    };

    private void Log(string detail, string command, bool supported)
    {
        _emit(new JsonObject
        {
            ["event"] = "RlvEvent",
            ["detail"] = detail,
            ["command"] = command,
            ["supported"] = supported,
        });
    }

    private bool Restricted(string name) => _restrictions.ContainsKey(name);

    /// <summary>Feed one OwnerSay message. Returns true if it carried RLV.</summary>
    public bool HandleOwnerSay(string sourceUuid, string message)
    {
        if (string.IsNullOrWhiteSpace(message) || !message.TrimStart().StartsWith('@'))
            return false;
        foreach (var raw in message.Split('@'))
        {
            var segment = raw.Trim();
            if (segment.Length == 0) continue;
            HandleOne(sourceUuid, segment);
        }
        return true;
    }

    private void HandleOne(string source, string segment)
    {
        var eq = segment.LastIndexOf('=');
        if (eq <= 0)
        {
            Log("malformed RLV command (no verb)", segment, false);
            return;
        }
        var left = segment[..eq];
        var verb = segment[(eq + 1)..].Trim().ToLowerInvariant();
        var colon = left.IndexOf(':');
        var name = (colon < 0 ? left : left[..colon]).Trim().ToLowerInvariant();
        var param = colon < 0 ? "" : left[(colon + 1)..];

        // Query family: the verb is a reply channel number.
        if (int.TryParse(verb, out var channel) && channel > 0)
        {
            HandleQuery(source, segment, name, param, channel);
            return;
        }

        switch (verb)
        {
            case "force":
                HandleForce(source, segment, name, param);
                break;
            case "add":
            case "y":
                AddRestriction(source, segment, name);
                break;
            case "rem":
            case "n":
                RemoveRestriction(source, name);
                break;
            case "clear":
                ClearRestrictions(param);
                Log("restrictions cleared", segment, true);
                break;
            default:
                Log($"unsupported RLV verb '{verb}'", segment, false);
                break;
        }
    }

    private void HandleQuery(string source, string segment, string name, string param, int channel)
    {
        switch (name)
        {
            case "versionnew":
            case "version":
                _world.ChatOnChannel(VersionString, channel);
                Log("handshake answered", segment, true);
                break;
            case "versionnum":
                _world.ChatOnChannel(VersionNumber, channel);
                Log("version number answered", segment, true);
                break;
            case "getoutfit":
                // v1 answers with every RLV-worn folder's leaf name;
                // a layer parameter is accepted and noted, not yet
                // used to filter (recorded in the campaign ledger).
                var names = _wornFolders
                    .Select(p => p.Split('/').Last())
                    .OrderBy(n => n);
                _world.ChatOnChannel(string.Join(",", names), channel);
                Log("getoutfit answered", segment, true);
                break;
            case "getinv":
                _world.ChatOnChannel(string.Join(",", _world.FolderChildren(param)), channel);
                Log("getinv answered", segment, true);
                break;
            case "getpath":
                _world.ChatOnChannel(_world.WornItemFolder(param) ?? "", channel);
                Log("getpath answered", segment, true);
                break;
            case "findfolder":
                var terms = param.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var hit = _world.ListOutfitPaths()
                    .FirstOrDefault(p => terms.All(t => p.Contains(t, StringComparison.OrdinalIgnoreCase)));
                _world.ChatOnChannel(hit ?? "", channel);
                Log("findfolder answered", segment, true);
                break;
            case "getstatus":
                _world.ChatOnChannel(string.Join(",", _restrictions.Keys.OrderBy(k => k)), channel);
                Log("getstatus answered", segment, true);
                break;
            default:
                Log($"unsupported RLV query '{name}'", segment, false);
                break;
        }
    }

    private void HandleForce(string source, string segment, string name, string param)
    {
        switch (name)
        {
            case "addoutfit":
            case "addattach":
                if (param.Length == 0) { Log("outfit force with no folder path", segment, false); break; }
                Wear(segment, param);
                break;
            case "remoutfit":
            case "remattach":
                if (param.Length == 0) { Log("outfit remove with no folder path", segment, false); break; }
                Unwear(segment, param);
                break;
            case "sit":
                if (Restricted("sit")) { Log("sit refused: @sit restriction active", segment, true); break; }
                if (!Guid.TryParse(param, out _)) { Log("malformed sit target (not a UUID)", segment, false); break; }
                _world.SitOn(param);
                _sitting = true;
                Log("sat on object", segment, true);
                break;
            case "unsit":
            case "stand":
                if (Restricted("unsit")) { Log("unsit refused: @unsit restriction active", segment, true); break; }
                _world.StandUp();
                _sitting = false;
                Log("stood up", segment, true);
                break;
            case "tpto":
                if (Restricted("tploc") || Restricted("tpto")) { Log("tpto refused: teleport restriction active", segment, true); break; }
                var parts = param.Split('/');
                if (parts.Length == 4 &&
                    double.TryParse(parts[1], out var x) &&
                    double.TryParse(parts[2], out var y) &&
                    double.TryParse(parts[3], out var z))
                {
                    _world.TeleportOffer(parts[0], x, y, z);
                    Log("teleport offer accepted", segment, true);
                }
                else Log("malformed tpto target", segment, false);
                break;
            case "clear":
                ClearRestrictions(param);
                Log("restrictions cleared", segment, true);
                break;
            default:
                Log($"unsupported RLV force command '{name}'", segment, false);
                break;
        }
    }

    private void AddRestriction(string source, string segment, string name)
    {
        if (!_restrictions.TryGetValue(name, out var set))
            _restrictions[name] = set = new HashSet<string>();
        set.Add(source);
        Log($"restriction added: {name}", segment, true);
    }

    private void RemoveRestriction(string source, string name)
    {
        if (_restrictions.TryGetValue(name, out var set))
        {
            set.Remove(source);
            if (set.Count == 0) _restrictions.Remove(name);
        }
        Log($"restriction removed: {name}", $"{name}=rem", true);
    }

    private void ClearRestrictions(string pattern)
    {
        if (string.IsNullOrEmpty(pattern)) { _restrictions.Clear(); return; }
        foreach (var key in _restrictions.Keys.Where(k => k.Contains(pattern)).ToList())
            _restrictions.Remove(key);
    }

    // -- Self-control surface (socket commands ride these) --

    public string? Wear(string segmentForLog, string path)
    {
        var err = _world.WearFolder(path);
        if (err == null) _wornFolders.Add(path);
        Log(err == null ? $"wore outfit folder '{path}'" : $"wear failed for '{path}': {err}",
            segmentForLog, err == null);
        return err;
    }

    public string? Unwear(string segmentForLog, string path)
    {
        var err = _world.UnwearFolder(path);
        if (err == null) _wornFolders.Remove(path);
        Log(err == null ? $"removed outfit folder '{path}'" : $"unwear failed for '{path}': {err}",
            segmentForLog, err == null);
        return err;
    }

    public List<string> ListOutfits() => _world.ListOutfitPaths();

    /// <summary>Relog: transient restrictions die with the session.</summary>
    public void OnLogout()
    {
        _restrictions.Clear();
        _sitting = false;
    }
}
