using System.Text.Json.Nodes;

namespace Heimdall.Core;

/// <summary>
/// The body behind the seam. Two implementations exist:
/// <see cref="SlSession"/> (the real LibreMetaverse client) and
/// <see cref="SimulatedSession"/> (an explicitly opted-in offline
/// fixture whose every event is stamped <c>simulated: true</c>).
/// Events are §7.3 wire objects: a JSON object whose <c>event</c> key
/// carries the Core event name (ChatReceived, IMReceived, …); the
/// Python Bifröst side normalises them onto the canonical seam names.
/// </summary>
public interface ISlSession : IDisposable
{
    /// <summary>Raised for every outbound §7.3 event.</summary>
    event Action<JsonObject>? EventEmitted;

    bool LoggedIn { get; }
    bool Simulated { get; }
    string? AgentName { get; }
    string? AgentUuid { get; }
    string? RegionName { get; }

    /// <summary>Attempt login with the process credentials.</summary>
    /// <returns>Null on success; otherwise the seam error string.</returns>
    string? Login();

    void Logout();
    string? SendChat(string message, int channel, string chatType);

    // ---------------- HB-13: HUD dialogs, folder items, notecards ----------------
    /// <summary>Answer a pending script dialog. Text-box dialogs are
    /// answered through this same call with buttonIndex 0 and the
    /// typed text as the label (LibreMetaverse 2.6.4 has no distinct
    /// text-box API; llTextBox arrives as the same ScriptDialog event).</summary>
    string? DialogReply(int channel, int buttonIndex, string buttonLabel, string objectUuid);
    /// <summary>Look up a pending dialog by channel (+ object UUID when given).</summary>
    PendingDialog? FindPendingDialog(int channel, string? objectUuid);
    /// <summary>List the items inside one #RLV folder (bounded, cached).</summary>
    JsonObject FolderItems(string folder);
    /// <summary>Read a notecard by {folder, item} or by {asset_uuid}.</summary>
    JsonObject NotecardText(string? folder, string? item, string? assetUuid);
    /// <summary>Raise a fixture dialog. Only the simulated session
    /// honours this; the real session returns "simulated_only".</summary>
    string? SimulateDialog(string objectName, string ownerName, string ownerUuid,
        string objectUuid, int channel, string message, IReadOnlyList<string> buttons);
    string? SendIM(string toUuid, string message);
    string? SendGroupIM(string groupUuid, string message);
    string? Teleport(string region, double x, double y, double z);
    string? Sit(string targetUuid);
    string? Stand();
    /// <summary>Wear a #RLV outfit folder on the avatar's own initiative.</summary>
    string? WearOutfit(string folder);
    /// <summary>Remove a #RLV outfit folder on the avatar's own initiative.</summary>
    string? UnwearOutfit(string folder);
    /// <summary>List the #RLV outfit folders (relative paths).</summary>
    JsonObject RlvOutfits();
    /// <summary>
    /// HB-12: fetch the preview picture inside a #RLV outfit folder,
    /// decode it and save it under ~/heimdall/outfit-pictures/.
    /// Read-only; the result object carries honest available/error
    /// fields when the folder has no picture or the fetch fails.
    /// </summary>
    JsonObject OutfitPicture(string folder);
    // ---------------- Bundle 7 ----------------
    /// <summary>Walk the FULL inventory from the root (bounded, cached).</summary>
    JsonObject InventoryWalk();
    /// <summary>Rez an inventory object, list its task inventory, clean up.</summary>
    JsonObject ObjectContents(string? folder, string? item, string? itemUuid);
    /// <summary>outfit_picture with a source: "folder" (any inventory
    /// folder path) or "object" (a texture inside an object's contents).</summary>
    JsonObject OutfitPictureFrom(string source, string folder, string? item, string? itemUuid);
    /// <summary>The avatar's own profile (both sections + full picks).</summary>
    JsonObject SelfProfile();
    /// <summary>The same profile read for a named avatar UUID.</summary>
    JsonObject ProfileRead(string avatarUuid);
    /// <summary>What the avatar currently wears (wearables + attachments).</summary>
    JsonObject WornState();
    /// <summary>RLV engine state: version, restrictions, worn outfits.</summary>
    JsonObject RlvStatus();
    JsonObject Status();

    /// <summary>
    /// Read-only voice probe (HB-4 gap 1): the current simulator's
    /// granted voice capabilities and the current parcel's voice
    /// answer (voice_server_type and flags only — never a channel
    /// URI, credentials, or any token value). Never provisions an
    /// account and never opens a voice session.
    /// </summary>
    JsonObject VoiceInfo();

    // ---------------- HB-4: WebRTC voice session ----------------
    /// <summary>Start the parcel voice session (spec gate +
    /// provision in VoiceSupport). Result is the shape-only voice
    /// status; raw channel material never crosses this seam.</summary>
    (string? failure, JsonObject result) VoiceStart();
    /// <summary>Stop the voice session (logout POST + peer close
    /// in the real session). Result is the voice status.</summary>
    JsonObject VoiceStop();
    /// <summary>Play an audio file into the voice peer as her
    /// microphone. The path is a local file on the Core host.</summary>
    (string? failure, JsonObject result) VoiceSay(string path);
    /// <summary>Shape-only voice state, folded into Status().</summary>
    JsonObject VoiceStatus();
    /// <summary>HB-4 Worker H: on-demand voice diagnostic snapshot
    /// (peer/ICE/data-channel states + real RTP counters from the
    /// live peer). Never folded into status polling.</summary>
    JsonObject VoiceDiag();

    /// <summary>
    /// Walk (or run) to a region-local position via autopilot.
    /// Blocks until arrival, a stop command, session loss, or the
    /// bounded timeout; the result object reports which happened.
    /// </summary>
    (string? failure, JsonObject result) WalkTo(double x, double y, double z, bool run, int timeoutSeconds);

    /// <summary>Follow a present avatar at a sensible distance until stopped.</summary>
    (string? failure, JsonObject result) Follow(string toUuid);

    /// <summary>Stop any walk/follow movement now. Safe when idle.</summary>
    JsonObject StopMove();

    /// <summary>HB-15: census of the place around her (objects,
    /// avatars, sit spots, vehicles, landmarks) + a top-down scene
    /// map PNG, optionally folded into the WYRD place store.</summary>
    JsonObject LookAround(double radiusM, bool updateStore);

    /// <summary>HB-15: turn her avatar to face a region-local point.</summary>
    (string? failure, JsonObject result) TurnTo(double x, double y);
}
