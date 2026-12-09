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
