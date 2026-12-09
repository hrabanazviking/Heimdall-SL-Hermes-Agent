using System.Text.Json.Nodes;

namespace Heimdall.Core;

/// <summary>
/// The §7.2 command side: one JSON object in, one response object out
/// (<c>{"id", "status": "ok"|"error", "result"|"error"}</c>).
///
/// One refusal is structural, not policy: a command carrying a
/// password is rejected (credentials reach the Core only through the
/// operator-provisioned process environment). The legacy
/// <c>move_to</c> name stays refused — walking lives under
/// <c>walk_to</c>/<c>follow</c>/<c>stop_move</c> (the locomotion
/// slice), and teleport remains the instant relocation path.
/// Which commands may be *spoken* at all, the daily cap, the kill
/// switch and the reflex-tier rules are enforced on the Python side
/// by the safety governor before a command ever reaches this socket.
/// </summary>
public sealed class CommandProcessor
{
    private readonly ISlSession _session;
    private string _mode = "attended";

    public CommandProcessor(ISlSession session) => _session = session;

    public JsonObject Handle(JsonObject wire)
    {
        var id = wire["id"]?.GetValue<string>() ?? "";
        var cmd = wire["cmd"]?.GetValue<string>() ?? "";

        if (wire.ContainsKey("password"))
            return Error(id, cmd, "password_not_accepted_over_ipc");

        string? failure;
        JsonObject result;
        switch (cmd)
        {
            case "login":
                failure = _session.Login();
                result = new JsonObject { ["logged_in"] = _session.LoggedIn };
                break;
            case "logout":
                _session.Logout();
                failure = null;
                result = new JsonObject { ["logged_in"] = false };
                break;
            case "say":
            case "chat":
                failure = _session.SendChat(
                    Str(wire, "msg"), Int(wire, "channel", 0), Str(wire, "type", "normal"));
                result = new JsonObject { ["sent"] = failure == null };
                break;
            case "im":
                failure = _session.SendIM(Str(wire, "to_uuid"), Str(wire, "msg"));
                result = new JsonObject { ["sent"] = failure == null };
                break;
            case "group_im":
                failure = _session.SendGroupIM(Str(wire, "group_uuid"), Str(wire, "msg"));
                result = new JsonObject { ["sent"] = failure == null };
                break;
            case "teleport":
                failure = _session.Teleport(
                    Str(wire, "region"), Dbl(wire, "x", 128), Dbl(wire, "y", 128), Dbl(wire, "z", 25));
                result = new JsonObject { ["teleported"] = failure == null };
                break;
            case "sit":
                failure = _session.Sit(Str(wire, "target_uuid"));
                result = new JsonObject { ["sitting"] = failure == null };
                break;
            case "stand":
                failure = _session.Stand();
                result = new JsonObject { ["standing"] = failure == null };
                break;
            case "move_to":
                return Error(id, cmd, "not_implemented_in_minimal_client");
            case "walk_to":
            {
                var timeout = Math.Clamp(Int(wire, "timeout_s", 60), 5, 120);
                var wr = _session.WalkTo(
                    Dbl(wire, "x", 128), Dbl(wire, "y", 128), Dbl(wire, "z", 25),
                    Bool(wire, "run", false), timeout);
                failure = wr.failure;
                result = wr.result;
                break;
            }
            case "follow":
            {
                var fr = _session.Follow(Str(wire, "to_uuid"));
                failure = fr.failure;
                result = fr.result;
                break;
            }
            case "stop_move":
                failure = null;
                result = _session.StopMove();
                break;
            case "look_around":
                failure = null;
                result = _session.LookAround(
                    Math.Clamp(Dbl(wire, "radius_m", 64), 8, 256),
                    Bool(wire, "update_store", true));
                break;
            case "turn_to":
            {
                var tr = _session.TurnTo(Dbl(wire, "x", 128), Dbl(wire, "y", 128));
                failure = tr.failure;
                result = tr.result;
                break;
            }
            case "voice_info":
                failure = null;
                result = _session.VoiceInfo();
                break;
            case "ping":
            case "status":
            case "get_status":
                failure = null;
                result = _session.Status();
                result["mode"] = _mode;
                break;
            case "set_mode":
                _mode = Str(wire, "mode", _mode);
                failure = null;
                result = new JsonObject
                {
                    ["mode"] = _mode,
                    ["enforced_by"] = "bifrost_governor",
                };
                break;
            case "wear_outfit":
                failure = _session.WearOutfit(Str(wire, "folder"));
                result = new JsonObject { ["worn"] = failure == null, ["folder"] = Str(wire, "folder") };
                break;
            case "unwear_outfit":
                failure = _session.UnwearOutfit(Str(wire, "folder"));
                result = new JsonObject { ["removed"] = failure == null, ["folder"] = Str(wire, "folder") };
                break;
            case "rlv_outfits":
                failure = null;
                result = _session.RlvOutfits();
                break;
            case "outfit_picture":
                failure = null;
                result = _session.OutfitPicture(Str(wire, "folder"));
                break;
            case "rlv_status":
                failure = null;
                result = _session.RlvStatus();
                break;
            default:
                return Error(id, cmd, "unknown_command");
        }

        return failure == null
            ? new JsonObject { ["id"] = id, ["cmd"] = cmd, ["status"] = "ok", ["result"] = result }
            : Error(id, cmd, failure);
    }

    private static JsonObject Error(string id, string cmd, string error) => new()
    {
        ["id"] = id,
        ["cmd"] = cmd,
        ["status"] = "error",
        ["error"] = error,
    };

    private static string Str(JsonObject o, string key, string fallback = "") =>
        o[key]?.GetValue<string>() ?? fallback;

    private static int Int(JsonObject o, string key, int fallback) =>
        o[key] is JsonValue v && v.TryGetValue<int>(out var i) ? i : fallback;

    private static double Dbl(JsonObject o, string key, double fallback) =>
        o[key] is JsonValue v && v.TryGetValue<double>(out var d) ? d : fallback;

    private static bool Bool(JsonObject o, string key, bool fallback) =>
        o[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : fallback;
}
