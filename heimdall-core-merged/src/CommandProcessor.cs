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
            case "voice_start":
            {
                var vs = _session.VoiceStart();
                failure = vs.failure;
                result = vs.result;
                break;
            }
            case "voice_diag":
                failure = null;
                result = _session.VoiceDiag();
                break;
            case "voice_stop":
                failure = null;
                result = _session.VoiceStop();
                break;
            case "voice_say":
            {
                var path = Str(wire, "path");
                if (path.Length == 0) path = Str(wire, "file");
                var vy = _session.VoiceSay(path);
                failure = vy.failure;
                result = vy.result;
                break;
            }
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
                if (wire.ContainsKey("source"))
                    result = _session.OutfitPictureFrom(Str(wire, "source"), Str(wire, "folder"),
                        wire.ContainsKey("item") ? Str(wire, "item") : null,
                        wire.ContainsKey("item_uuid") ? Str(wire, "item_uuid") : null);
                else
                    result = _session.OutfitPicture(Str(wire, "folder"));
                break;
            case "inventory_walk":
                failure = null;
                result = _session.InventoryWalk();
                break;
            case "object_contents":
                failure = null;
                result = _session.ObjectContents(
                    wire.ContainsKey("folder") ? Str(wire, "folder") : null,
                    wire.ContainsKey("item") ? Str(wire, "item") : null,
                    wire.ContainsKey("item_uuid") ? Str(wire, "item_uuid") : null);
                break;
            case "self_profile":
                failure = null;
                result = _session.SelfProfile();
                break;
            case "profile_read":
                failure = null;
                result = _session.ProfileRead(
                    wire.ContainsKey("uuid") ? Str(wire, "uuid") : Str(wire, "avatar_uuid"));
                break;
            case "worn_state":
                failure = null;
                result = _session.WornState();
                break;
            case "dialog_reply":
            {
                // HB-13: answer a pending script dialog. Resolution:
                // pending dialog by channel (+ object_uuid if given);
                // button_index wins if given, else button_text resolves
                // to the matching label's index (exact match). A text-box
                // answer is button_text with no matching label requirement
                // ONLY when the dialog has no buttons; with buttons, an
                // unmatched text is an honest error. No pending dialog
                // is an honest error — never a fabricated send.
                var channel = Int(wire, "channel", 0);
                var objectUuid = Str(wire, "object_uuid");
                var pendingDlg = _session.FindPendingDialog(channel,
                    objectUuid.Length > 0 ? objectUuid : null);
                if (pendingDlg == null)
                {
                    failure = "no_pending_dialog";
                    result = new JsonObject { ["replied"] = false };
                    break;
                }
                int buttonIndex; string buttonLabel;
                if (wire["button_index"] is JsonValue biv && biv.TryGetValue<int>(out var bi))
                {
                    buttonIndex = bi;
                    buttonLabel = Str(wire, "button_text");
                    if (buttonLabel.Length == 0 && bi >= 0 && bi < pendingDlg.Buttons.Count)
                        buttonLabel = pendingDlg.Buttons[bi];
                }
                else if (wire.ContainsKey("button_text"))
                {
                    var text = Str(wire, "button_text");
                    var idx = -1;
                    for (var i = 0; i < pendingDlg.Buttons.Count; i++)
                        if (pendingDlg.Buttons[i] == text) { idx = i; break; }
                    if (idx >= 0) { buttonIndex = idx; buttonLabel = text; }
                    else if (pendingDlg.Buttons.Count == 0)
                    {
                        // Text-box dialog: typed text is the label, index 0.
                        buttonIndex = 0; buttonLabel = text;
                    }
                    else { failure = "button_text_not_found"; result = new JsonObject { ["replied"] = false }; break; }
                }
                else { failure = "button_index_or_text_required"; result = new JsonObject { ["replied"] = false }; break; }
                failure = _session.DialogReply(channel, buttonIndex, buttonLabel, pendingDlg.ObjectUuid);
                result = new JsonObject
                {
                    ["replied"] = failure == null,
                    ["channel"] = channel,
                    ["button_index"] = buttonIndex,
                    ["button_label"] = buttonLabel,
                    ["object_uuid"] = pendingDlg.ObjectUuid,
                };
                break;
            }
            case "folder_items":
                failure = null;
                result = _session.FolderItems(Str(wire, "folder"));
                if (result["error"] is JsonValue fe && fe.TryGetValue<string>(out var ferr) && ferr == "not_logged_in")
                    failure = ferr;
                break;
            case "notecard_text":
                failure = null;
                result = _session.NotecardText(
                    wire.ContainsKey("folder") ? Str(wire, "folder") : null,
                    wire.ContainsKey("item") ? Str(wire, "item") : null,
                    wire.ContainsKey("asset_uuid") ? Str(wire, "asset_uuid") : null);
                if (result["error"] is JsonValue ne && ne.TryGetValue<string>(out var nerr) && nerr == "not_logged_in")
                    failure = nerr;
                break;
            case "simulate_dialog":
            {
                var buttons = new List<string>();
                if (wire["buttons"] is JsonArray barr)
                    foreach (var b in barr) if (b is JsonValue bv && bv.TryGetValue<string>(out var bs)) buttons.Add(bs);
                failure = _session.SimulateDialog(
                    Str(wire, "object_name", "Fixture HUD"), Str(wire, "owner_name", "Fixture Owner"),
                    Str(wire, "owner_uuid", "00000000-0000-0000-0000-0000000000f1"),
                    Str(wire, "object_uuid", "00000000-0000-0000-0000-0000000000f2"),
                    Int(wire, "channel", -1234), Str(wire, "message", "Fixture dialog"), buttons);
                result = new JsonObject { ["raised"] = failure == null };
                break;
            }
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
