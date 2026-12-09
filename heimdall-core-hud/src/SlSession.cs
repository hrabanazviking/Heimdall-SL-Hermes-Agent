using System.Text.Json.Nodes;
using LibreMetaverse;
using OpenMetaverse;
using OpenMetaverse.Assets;
using OpenMetaverse.StructuredData;

namespace Heimdall.Core;

/// <summary>
/// The real body: a headless LibreMetaverse 2.6.4 client wired onto
/// the §7.3 Core event names. Every signature used here was verified
/// by reflection against the pinned package on the build host
/// (2026-10-29) — GridClient's managers are fields, login is
/// <c>Network.LoginAsync(LoginParams)</c>, chat is
/// <c>Self.Chat(string, int, ChatType, bool)</c>, IM arrives on
/// <c>Self.IM</c>, and 2.6.4's appearance signal is
/// <c>Appearance.AppearanceSet</c> (there is no AppearanceChanged
/// event in this version; it is mapped onto the §7.3 name).
///
/// Honest scope for this slice: login/logout, local chat hear/send,
/// IM hear/send, group IM send, region change, friend online/offline,
/// appearance-set, object properties, teleport, sit/stand, a ~1 Hz
/// self-position feed, disconnect, and the RLV engine (RlvEngine:
/// OwnerSay @commands from her own objects, outfit control against
/// the #RLV shared folder, sit/stand/teleport offers, queries).
/// Locomotion rides LibreMetaverse autopilot (walk_to/follow/
/// stop_move); the legacy move_to name stays refused. voice_info
/// is a read-only capability probe (HB-4 gap 1) — no voice
/// session is opened here. NOT here: parcel tracking, avatar
/// appeared/left, voice media.
/// </summary>
public sealed class SlSession : ISlSession, IRlvWorld
{
    private readonly CoreConfig _config;
    private readonly GridClient _client = new();
    private readonly RlvEngine _rlv;
    private readonly Timer _positionTimer;

    // ---- Locomotion state (guarded by _moveLock) ----
    private readonly object _moveLock = new();
    private string _moveState = "idle"; // idle | walking | following
    private string? _followTarget;
    private CancellationTokenSource? _followCts;
    private volatile bool _walkStopRequested;

    // ---- RLV outfit cache (the rlv_outfits hang fix) ----
    private readonly object _rlvCacheLock = new();
    private List<string>? _rlvOutfitCache;
    private DateTime _rlvOutfitCacheAtUtc;
    private Task<List<string>>? _rlvRefreshTask;
    private static readonly TimeSpan RlvOutfitFetchBound = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan RlvOutfitCacheTtl = TimeSpan.FromSeconds(60);
    // ---- HB-13 pending script dialogs (packet + IPC threads) ----
    private readonly PendingDialogRegistry _dialogs = new();
    private Vector3 _lastPosition = Vector3.Zero;
    private bool _loggedIn;

    public event Action<JsonObject>? EventEmitted;

    public SlSession(CoreConfig config)
    {
        _config = config;
        _rlv = new RlvEngine(this, o => Emit(o["event"]?.GetValue<string>() ?? "RlvEvent", o));
        WireEvents();
        _positionTimer = new Timer(_ => PublishPosition(), null,
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    public bool LoggedIn => _loggedIn;
    public bool Simulated => false;
    public string? AgentName => _loggedIn ? _client.Self.Name : null;
    public string? AgentUuid => _loggedIn ? _client.Network.LoginResponseData?.AgentID.ToString() : null;
    public string? RegionName => _loggedIn ? _client.Network.CurrentSim?.Name : null;

    private void Emit(string name, JsonObject payload)
    {
        payload["event"] = name;
        EventEmitted?.Invoke(payload);
    }

    private static JsonArray Pos(Vector3 v) => new((double)v.X, (double)v.Y, (double)v.Z);

    private void WireEvents()
    {
        _client.Self.ChatFromSimulator += (_, e) =>
        {
            Emit("ChatReceived", new JsonObject
            {
                ["from"] = e.FromName,
                ["from_uuid"] = e.SourceID.ToString(),
                ["msg"] = e.Message,
                ["channel"] = 0, // ChatEventArgs carries no channel; simulator chat is channel 0
                ["type"] = e.Type.ToString(),
                ["source_pos"] = Pos(e.Position),
            });
            // RLV speaks through OwnerSay from objects the avatar
            // herself owns (her worn gear and HUDs). OwnerSay from
            // anyone else's objects is chat, never commands.
            if (e.Type == ChatType.OwnerSay && _loggedIn &&
                e.OwnerID == _client.Self.AgentID)
                _rlv.HandleOwnerSay(e.SourceID.ToString(), e.Message);
        };

        _client.Self.IM += (_, e) =>
        {
            // 2.6.4 has no MessageFromGroup dialog: group IMs arrive
            // as MessageFromAgent (or a group session dialog) with
            // the GroupIM flag set — route on the flag.
            if (e.IM.Dialog != InstantMessageDialog.MessageFromAgent &&
                e.IM.Dialog != InstantMessageDialog.SessionGroupStart &&
                e.IM.Dialog != InstantMessageDialog.SessionSend)
                return; // typing notices, offers, etc. are later-slice concerns
            Emit(e.IM.GroupIM ? "GroupChatReceived" : "IMReceived", new JsonObject
            {
                ["from"] = e.IM.FromAgentName,
                ["from_uuid"] = e.IM.FromAgentID.ToString(),
                ["msg"] = e.IM.Message,
                ["timestamp"] = e.IM.Timestamp.ToString("o"),
            });
        };

        _client.Network.SimChanged += (_, _) =>
        {
            var sim = _client.Network.CurrentSim;
            if (sim != null)
                Emit("RegionChanged", new JsonObject
                {
                    ["region_name"] = sim.Name,
                    ["sim"] = sim.Name,
                });
        };

        _client.Network.Disconnected += (_, e) =>
        {
            _loggedIn = false;
            Emit("Disconnected", new JsonObject
            {
                ["reason"] = string.IsNullOrEmpty(e.Message) ? e.Reason.ToString() : e.Message,
            });
        };

        _client.Friends.FriendOnline += (_, e) => Emit("FriendOnline", new JsonObject
        {
            ["name"] = e.Friend.Name,
            ["uuid"] = e.Friend.UUID.ToString(),
        });

        _client.Friends.FriendOffline += (_, e) => Emit("FriendOffline", new JsonObject
        {
            ["name"] = e.Friend.Name,
            ["uuid"] = e.Friend.UUID.ToString(),
        });

        _client.Appearance.AppearanceSet += (_, _) => Emit("AppearanceChanged", new JsonObject
        {
            ["items_worn"] = new JsonArray(),
            ["items_removed"] = new JsonArray(),
            ["detail"] = "appearance_set (2.6.4 signal; item diff not tracked in this slice)",
        });

        _client.Objects.ObjectProperties += (_, e) => Emit("ObjectInfo", new JsonObject
        {
            ["uuid"] = e.Properties.ObjectID.ToString(),
            ["name"] = e.Properties.Name,
            ["desc"] = e.Properties.Description,
            ["owner"] = e.Properties.OwnerID.ToString(),
        });

        _client.Self.ScriptDialog += (_, e) =>
        {
            var ownerName = ((e.FirstName ?? "") + " " + (e.LastName ?? "")).Trim();
            var dialog = new PendingDialog(
                e.ObjectName ?? "", ownerName, e.OwnerID.ToString(), e.ObjectID.ToString(),
                e.Channel, e.Message ?? "", new List<string>(e.ButtonLabels ?? new List<string>()),
                DateTime.UtcNow);
            _dialogs.Register(dialog);
            Emit("ScriptDialogReceived", dialog.ToEventJson());
        };

        _client.Self.TeleportProgress += (_, e) => Emit("TeleportProgress", new JsonObject
        {
            ["stage"] = e.Status.ToString(),
            ["region"] = e.Message,
        });
    }

    private void PublishPosition()
    {
        if (!_loggedIn) return;
        var pos = _client.Self.SimPosition;
        if (Vector3.Distance(pos, _lastPosition) < 0.1f) return;
        _lastPosition = pos;
        Emit("SelfPositionUpdated", new JsonObject
        {
            ["pos"] = Pos(pos),
            ["region"] = RegionName,
        });
    }

    public string? Login()
    {
        if (_loggedIn) return null;
        if (!_config.HasCredentials) return "credentials_unavailable";
        // DIAG: LibreMetaverse 2.6.4 masks every login failure behind
        // LoginMessage "Canceled" for LoginAsync callers (its
        // UpdateLoginStatus cancels the result task on Failed, and the
        // await then overwrites the real message). The LoginProgress
        // event still carries the true status/message/fail-key, so
        // capture it and surface it in the seam's LoginFailed payload.
        // The FIRST Failed progress message is the true one: the
        // library fires a second Failed("Canceled") from LoginAsync's
        // own catch, so later failures never overwrite it here.
        var loginProgress = new System.Collections.Generic.List<string>();
        string? lastFailure = null;
        EventHandler<LoginProgressEventArgs> onLoginProgress = (_, e) =>
        {
            lock (loginProgress)
            {
                loginProgress.Add(e.Status + ": " + e.Message + " [key=" + e.FailReason + "]");
                if (e.Status == LoginStatus.Failed && lastFailure == null) lastFailure = e.Message;
            }
        };
        _client.Network.LoginProgress += onLoginProgress;
        string Progress() => loginProgress.Count == 0 ? "(none)" : string.Join(" -> ", loginProgress);
        var parms = new LoginParams(_client, _config.FirstName!, _config.LastName!,
            _config.Password!, "Heimdall", "0.1.0", _config.LoginUri)
        {
            Start = _config.StartLocation,
        };
        // 2.6.4's synchronous Login wrapper is obsolete (CS0618);
        // the async-first API is the corpus-documented road (§5 of
        // the LibreMetaverse deep dive), driven synchronously here
        // because the seam's command loop is synchronous, with a
        // bounded 30 s token so a hung login cannot wedge the Core.
        bool loggedIn;
        using (var loginTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
        {
            try
            {
                loggedIn = _client.Network.LoginAsync(parms, loginTimeout.Token)
                    .GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _client.Network.LoginProgress -= onLoginProgress;
                var detail = (lastFailure ?? ex.Message) + " | progress: " + Progress();
                Emit("LoginFailed", new JsonObject { ["reason"] = detail });
                return "login_failed: " + detail;
            }
        }
        _client.Network.LoginProgress -= onLoginProgress;
        if (!loggedIn)
        {
            var why = (lastFailure ?? _client.Network.LoginMessage) + " | key: " + _client.Network.LoginErrorKey + " | progress: " + Progress();
            Emit("LoginFailed", new JsonObject { ["reason"] = why });
            return "login_failed: " + why;
        }
        _loggedIn = true;
        _lastPosition = _client.Self.SimPosition;
        Emit("LoginSuccess", new JsonObject { ["agent_name"] = AgentName });
        var sim = _client.Network.CurrentSim;
        if (sim != null)
            Emit("RegionChanged", new JsonObject
            {
                ["region_name"] = sim.Name,
                ["sim"] = sim.Name,
            });
        return null;
    }

    public void Logout()
    {
        if (!_loggedIn) return;
        StopMovementInternal();
        _loggedIn = false;
        _rlv.OnLogout();
        _client.Network.Logout();
    }

    public string? SendChat(string message, int channel, string chatType)
    {
        if (!_loggedIn) return "not_logged_in";
        var type = chatType.ToLowerInvariant() switch
        {
            "whisper" => ChatType.Whisper,
            "shout" => ChatType.Shout,
            "start_typing" => ChatType.StartTyping,
            "stop_typing" => ChatType.StopTyping,
            _ => ChatType.Normal,
        };
        _client.Self.Chat(message, channel, type, true);
        return null;
    }

    public string? SendIM(string toUuid, string message)
    {
        if (!_loggedIn) return "not_logged_in";
        if (!TryUuid(toUuid, out var uuid)) return "invalid_uuid";
        _client.Self.InstantMessage(uuid, message);
        return null;
    }

    public string? SendGroupIM(string groupUuid, string message)
    {
        if (!_loggedIn) return "not_logged_in";
        if (!TryUuid(groupUuid, out var uuid)) return "invalid_uuid";
        _client.Self.InstantMessageGroup(uuid, message);
        return null;
    }

    public string? Teleport(string region, double x, double y, double z)
    {
        if (!_loggedIn) return "not_logged_in";
        var ok = _client.Self.Teleport(region,
            new Vector3((float)x, (float)y, (float)z));
        return ok ? null : "teleport_failed: " + _client.Self.TeleportMessage;
    }

    public string? Sit(string targetUuid)
    {
        if (!_loggedIn) return "not_logged_in";
        if (!TryUuid(targetUuid, out var uuid)) return "invalid_uuid";
        _client.Self.RequestSit(uuid, Vector3.Zero);
        return null;
    }

    public string? Stand()
    {
        if (!_loggedIn) return "not_logged_in";
        _client.Self.Stand();
        return null;
    }

    // ---------------- Voice probe (HB-4 gap 1) ----------------

    /// <summary>
    /// Read-only: reports which voice capabilities the current
    /// simulator granted and asks ParcelVoiceInfoRequest for the
    /// current parcel's voice answer. Only the shape crosses the
    /// seam — field names, the voice_server_type value, parcel
    /// flags, and the channel URI's scheme. The channel URI itself
    /// and any credential-shaped value are never read into the
    /// reply. Nothing is provisioned; no voice session is opened.
    /// </summary>
    public JsonObject VoiceInfo()
    {
        var info = new JsonObject
        {
            ["available"] = false,
            ["voice_server_type"] = null,
            ["caps"] = new JsonObject(),
            ["granted_cap_count"] = 0,
            ["parcel"] = null,
            ["region_allow_voice"] = null,
            ["parcel_voice_query"] = new JsonObject { ["answered"] = false },
        };
        if (!_loggedIn) { info["error"] = "not_logged_in"; return info; }
        var sim = _client.Network.CurrentSim;
        if (sim?.Caps == null) { info["error"] = "caps_unavailable"; return info; }

        string[] voiceCaps = { "ParcelVoiceInfoRequest", "ProvisionVoiceAccountRequest", "VoiceSignalingRequest" };
        var caps = new JsonObject();
        var granted = 0;
        foreach (var name in voiceCaps)
        {
            var has = false;
            try { has = sim.Caps.CapabilityURI(name) != null; } catch { }
            caps[name] = has;
            if (has) granted++;
        }
        info["caps"] = caps;
        info["granted_cap_count"] = granted;
        info["available"] = true;
        try { info["region_allow_voice"] = sim.Flags.HasFlag(RegionFlags.AllowVoice); } catch { }

        Parcel? parcel = null;
        try { parcel = _client.Parcels.CurrentParcel; } catch { }
        if (parcel != null)
        {
            info["parcel"] = new JsonObject
            {
                ["local_id"] = parcel.LocalID,
                ["name"] = parcel.Name,
                ["allow_voice_chat"] = parcel.Flags.HasFlag(ParcelFlags.AllowVoiceChat),
                ["use_estate_voice_channel"] = parcel.Flags.HasFlag(ParcelFlags.UseEstateVoiceChan),
            };
        }

        var query = (JsonObject)info["parcel_voice_query"]!;
        Uri? voiceUri = null;
        try { voiceUri = sim.Caps.CapabilityURI("ParcelVoiceInfoRequest"); } catch { }
        if (voiceUri == null) { query["error"] = "cap_not_granted"; return info; }
        try
        {
            // An empty LLSD body is the documented probe shape for
            // this capability. The POST is read-only: it asks the
            // simulator about the parcel, it provisions nothing.
            var http = new HttpCapsClient(new HttpClientHandler());
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var body = OSDParser.SerializeLLSDXmlBytes(new OSD());
            var (_, bytes) = http.PostAsync(voiceUri, "application/llsd+xml", body,
                cts.Token, null, null).GetAwaiter().GetResult();
            OSD? answer = bytes is { Length: > 0 } ? OSDParser.DeserializeLLSDXml(bytes) : null;
            if (answer != null && answer.Type == OSDType.Map)
            {
                query["answered"] = true;
                var keys = new List<string>();
                var found = new Dictionary<string, string>();
                string? channelScheme = null;
                ScanVoiceOsd((OSDMap)answer, 0, keys, found, ref channelScheme);
                query["answer_keys"] = new JsonArray(keys.Distinct().OrderBy(k => k).Select(k => (JsonNode)k).ToArray());
                if (found.TryGetValue("voice_server_type", out var vst)) info["voice_server_type"] = vst;
                if (channelScheme != null) query["channel_uri_scheme"] = channelScheme;
            }
            else query["error"] = "no_answer_from_simulator";
        }
        catch (Exception ex)
        {
            // Type name only: an exception message could carry
            // the capability URL, which is credential-shaped.
            query["error"] = ex.GetType().Name;
        }
        return info;
    }

    private static void ScanVoiceOsd(OSDMap map, int depth, List<string> keys,
        Dictionary<string, string> found, ref string? channelScheme)
    {
        foreach (var key in map.Keys)
        {
            var value = map[key];
            keys.Add(key);
            if (depth >= 2) continue;
            if ((key == "voice_server_type" || key == "preferred_voice_server_type")
                && value.Type == OSDType.String)
                found["voice_server_type"] = value.AsString();
            else if (key == "channel_uri" && value.Type == OSDType.String
                     && Uri.TryCreate(value.AsString(), UriKind.Absolute, out var uri))
                channelScheme = uri.Scheme;
            else if (value.Type == OSDType.Map)
                ScanVoiceOsd((OSDMap)value, depth + 1, keys, found, ref channelScheme);
        }
    }

    // ---------------- Locomotion ----------------

    public (string? failure, JsonObject result) WalkTo(double x, double y, double z, bool run, int timeoutSeconds)
    {
        if (!_loggedIn) return ("not_logged_in", new JsonObject());
        if (x < 0 || x > 256 || y < 0 || y > 256 || z < 0 || z > 500)
            return ("target_out_of_region", new JsonObject());
        CancelFollow();
        if (_rlv.Sitting) Stand();
        lock (_moveLock) { _moveState = "walking"; _walkStopRequested = false; }
        var started = DateTime.UtcNow;
        try
        {
            _client.Self.Movement.AlwaysRun = run;
            _client.Self.AutoPilotLocal((int)Math.Round(x), (int)Math.Round(y), (float)z);
            var deadline = started.AddSeconds(timeoutSeconds);
            while (DateTime.UtcNow < deadline)
            {
                if (!_loggedIn) { StopMovementInternal(); return ("session_lost", MoveResult(false, false, x, y, z, started)); }
                if (_walkStopRequested) { StopMovementInternal(); return (null, MoveResult(false, false, x, y, z, started, stopped: true)); }
                var pos = _client.Self.SimPosition;
                var dx = pos.X - x; var dy = pos.Y - y;
                if (Math.Sqrt(dx * dx + dy * dy) <= 1.6)
                {
                    try { _client.Self.AutoPilotCancel(); } catch { }
                    lock (_moveLock) { _moveState = "idle"; }
                    return (null, MoveResult(true, false, x, y, z, started));
                }
                Thread.Sleep(250);
            }
            try { _client.Self.AutoPilotCancel(); } catch { }
            lock (_moveLock) { _moveState = "idle"; }
            return (null, MoveResult(false, true, x, y, z, started));
        }
        catch (Exception ex)
        {
            lock (_moveLock) { _moveState = "idle"; }
            return ("movement_error: " + ex.GetType().Name, new JsonObject());
        }
        finally
        {
            try { _client.Self.Movement.AlwaysRun = false; } catch { }
        }
    }

    private JsonObject MoveResult(bool arrived, bool timedOut, double x, double y, double z,
        DateTime started, bool stopped = false)
    {
        var result = new JsonObject
        {
            ["arrived"] = arrived,
            ["timed_out"] = timedOut,
            ["stopped"] = stopped,
            ["target"] = new JsonArray(x, y, z),
            ["elapsed_s"] = Math.Round((DateTime.UtcNow - started).TotalSeconds, 2),
            ["movement_state"] = _moveState,
        };
        try { result["position"] = Pos(_client.Self.SimPosition); } catch { }
        return result;
    }

    public (string? failure, JsonObject result) Follow(string toUuid)
    {
        if (!_loggedIn) return ("not_logged_in", new JsonObject());
        if (!TryUuid(toUuid, out var target)) return ("invalid_uuid", new JsonObject());
        var sim = _client.Network.CurrentSim;
        var avatar = sim?.ObjectsAvatars.Values.FirstOrDefault(a => a.ID == target);
        if (avatar == null) return ("target_not_present", new JsonObject());
        CancelFollow();
        var cts = new CancellationTokenSource();
        lock (_moveLock) { _followCts = cts; _followTarget = toUuid; _moveState = "following"; }
        Task.Run(() => FollowLoop(target, cts.Token));
        return (null, new JsonObject
        {
            ["following"] = true,
            ["target"] = toUuid,
            ["movement_state"] = "following",
            ["position"] = Pos(_client.Self.SimPosition),
        });
    }

    private void FollowLoop(UUID target, CancellationToken token)
    {
        var misses = 0;
        try { _client.Self.Movement.AlwaysRun = false; } catch { }
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (!_loggedIn) break;
                var sim = _client.Network.CurrentSim;
                var avatar = sim?.ObjectsAvatars.Values.FirstOrDefault(a => a.ID == target);
                if (avatar == null)
                {
                    if (++misses >= 4)
                    {
                        Emit("MovementStopped", new JsonObject { ["reason"] = "target_lost", ["target"] = target.ToString() });
                        break;
                    }
                }
                else
                {
                    misses = 0;
                    var pos = _client.Self.SimPosition;
                    var tp = avatar.Position;
                    var dx = pos.X - tp.X; var dy = pos.Y - tp.Y;
                    if (Math.Sqrt(dx * dx + dy * dy) > 3.5)
                        _client.Self.AutoPilotLocal((int)Math.Round(tp.X), (int)Math.Round(tp.Y), tp.Z);
                    else
                        try { _client.Self.AutoPilotCancel(); } catch { }
                }
            }
            catch { /* the follow loop must never take the session down */ }
            if (token.WaitHandle.WaitOne(750)) break;
        }
        lock (_moveLock)
        {
            if (_followTarget != null && TryUuid(_followTarget, out var ft) && ft == target)
            {
                _moveState = "idle";
                _followTarget = null;
            }
        }
        try { _client.Self.AutoPilotCancel(); } catch { }
    }

    public JsonObject StopMove()
    {
        var was = _moveState != "idle";
        StopMovementInternal();
        var result = new JsonObject
        {
            ["stopped"] = was,
            ["movement_state"] = "idle",
        };
        if (_loggedIn)
        {
            try { result["position"] = Pos(_client.Self.SimPosition); } catch { }
        }
        return result;
    }

    private void StopMovementInternal()
    {
        _walkStopRequested = true;
        CancelFollow();
        lock (_moveLock) { _moveState = "idle"; _followTarget = null; }
        if (_loggedIn)
        {
            try { _client.Self.AutoPilotCancel(); } catch { }
            try { _client.Self.Movement.AlwaysRun = false; } catch { }
        }
    }

    private void CancelFollow()
    {
        CancellationTokenSource? cts;
        lock (_moveLock) { cts = _followCts; _followCts = null; }
        try { cts?.Cancel(); } catch { }
    }

    public JsonObject Status() => new()
    {
        ["state"] = _loggedIn ? "logged_in" : "not_logged_in",
        ["logged_in"] = _loggedIn,
        ["simulated"] = false,
        ["agent_name"] = AgentName,
        ["agent_uuid"] = AgentUuid,
        ["region"] = RegionName,
        ["position"] = _loggedIn ? Pos(_client.Self.SimPosition) : null,
        ["movement_state"] = _moveState,
        ["follow_target"] = _followTarget,
        ["core_version"] = CoreInfo.CoreVersion,
        ["dotnet_runtime"] = CoreInfo.DotNetRuntime,
        ["libremetaverse_version"] = CoreInfo.LibreMetaverseVersion,
    };

    // ---------------- HB-13: HUD dialogs, folder items, notecards ----------------

    public PendingDialog? FindPendingDialog(int channel, string? objectUuid) =>
        _dialogs.Find(channel, objectUuid);

    public string? DialogReply(int channel, int buttonIndex, string buttonLabel, string objectUuid)
    {
        if (!_loggedIn) return "not_logged_in";
        if (!TryUuid(objectUuid, out var uuid)) return "invalid_uuid";
        // Text-box answers ride this same call: buttonIndex 0, label = typed text.
        _client.Self.ReplyToScriptDialog(channel, buttonIndex, buttonLabel, uuid);
        var pending = _dialogs.Find(channel, objectUuid);
        if (pending != null) _dialogs.Remove(pending);
        return null;
    }

    public string? SimulateDialog(string objectName, string ownerName, string ownerUuid,
        string objectUuid, int channel, string message, IReadOnlyList<string> buttons) => "simulated_only";

    private static readonly TimeSpan FolderItemsBound = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan FolderItemsCacheTtl = TimeSpan.FromSeconds(60);
    private readonly object _folderItemsLock = new();
    private readonly Dictionary<string, (DateTime AtUtc, List<FolderItemInfo> Items)> _folderItemsCache = new();

    public JsonObject FolderItems(string folder)
    {
        var reply = new JsonObject { ["folder"] = folder, ["items"] = new JsonArray(), ["simulated"] = false, ["source"] = "live", ["error"] = null };
        if (!_loggedIn) { reply["error"] = "not_logged_in"; return reply; }
        if (string.IsNullOrWhiteSpace(folder)) { reply["error"] = "folder_required"; return reply; }
        lock (_folderItemsLock)
        {
            if (_folderItemsCache.TryGetValue(folder, out var hit) && DateTime.UtcNow - hit.AtUtc < FolderItemsCacheTtl)
            {
                FillFolderItems(reply, hit.Items); reply["source"] = "cache"; return reply;
            }
        }
        try
        {
            var task = Task.Run(() => FetchFolderItems(folder));
            if (!task.Wait(FolderItemsBound))
            {
                lock (_folderItemsLock)
                {
                    if (_folderItemsCache.TryGetValue(folder, out var stale)) { FillFolderItems(reply, stale.Items); reply["source"] = "cache_stale"; }
                    else reply["source"] = "cache_pending";
                }
                reply["note"] = "inventory fetch did not complete within the answer bound";
                return reply;
            }
            var (items, error) = task.Result;
            if (error != null) { reply["error"] = error; return reply; }
            lock (_folderItemsLock) { _folderItemsCache[folder] = (DateTime.UtcNow, items!); }
            FillFolderItems(reply, items!);
            return reply;
        }
        catch (Exception ex) { reply["error"] = "inventory_error: " + ex.GetType().Name; return reply; }
    }

    private static void FillFolderItems(JsonObject reply, List<FolderItemInfo> items)
    {
        var arr = new JsonArray();
        foreach (var i in items) arr.Add(i.ToJson());
        reply["items"] = arr;
    }

    private (List<FolderItemInfo>? items, string? error) FetchFolderItems(string folder)
    {
        var map = RlvFolderMap();
        if (map == null || !map.TryGetValue(folder, out var folderId)) return (null, "rlv_folder_not_found");
        var items = new List<FolderItemInfo>();
        foreach (var b in FetchContents(folderId, false, true))
            if (b is InventoryItem item)
                items.Add(new FolderItemInfo(item.Name, item.UUID.ToString(), item.AssetUUID.ToString(),
                    item.AssetType.ToString(), item.InventoryType.ToString()));
        return (items, null);
    }

    private static readonly TimeSpan NotecardFetchBound = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan NotecardDownloadBound = TimeSpan.FromSeconds(15);

    public JsonObject NotecardText(string? folder, string? item, string? assetUuid)
    {
        var reply = NotecardCodec.BaseReply(simulated: false);
        if (!_loggedIn) { reply["error"] = "not_logged_in"; return reply; }
        try
        {
            var task = Task.Run(() => FetchNotecard(folder, item, assetUuid));
            if (!task.Wait(NotecardFetchBound))
            {
                reply["error"] = "notecard_fetch_timed_out";
                reply["note"] = "inventory/asset fetch did not complete within the answer bound";
                return reply;
            }
            return task.Result;
        }
        catch (Exception ex) { reply["error"] = "inventory_error: " + ex.GetType().Name; return reply; }
    }

    private JsonObject FetchNotecard(string? folder, string? item, string? assetUuid)
    {
        var reply = NotecardCodec.BaseReply(simulated: false);
        string? itemName = item;
        var assetIdText = assetUuid;
        if (string.IsNullOrEmpty(assetIdText))
        {
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(item))
            { reply["error"] = "folder_and_item_or_asset_uuid_required"; return reply; }
            var map = RlvFolderMap();
            if (map == null || !map.TryGetValue(folder, out var folderId))
            { reply["error"] = "rlv_folder_not_found"; return reply; }
            InventoryItem? found = null;
            foreach (var b in FetchContents(folderId, false, true))
                if (b is InventoryItem it && it.Name.Equals(item, StringComparison.OrdinalIgnoreCase)) { found = it; break; }
            if (found == null) { reply["error"] = "item_not_found"; return reply; }
            if (found.AssetType != AssetType.Notecard && found.InventoryType != InventoryType.Notecard)
            { reply["error"] = "not_a_notecard"; reply["item_name"] = found.Name; return reply; }
            assetIdText = found.AssetUUID.ToString();
            itemName = found.Name;
        }
        if (!TryUuid(assetIdText!, out var assetId)) { reply["error"] = "invalid_uuid"; return reply; }
        reply["asset_uuid"] = assetIdText; reply["item_name"] = itemName;
        byte[]? data = null; string? downloadError = null;
        using var arrived = new ManualResetEventSlim(false);
        _client.Assets.RequestAsset(assetId, AssetType.Notecard, true, (transfer, asset) =>
        {
            if (asset?.AssetData is { Length: > 0 } bytes) data = bytes;
            else downloadError = "asset_download_failed";
            arrived.Set();
        });
        if (!arrived.Wait(NotecardDownloadBound) && data == null) downloadError ??= "asset_download_timed_out";
        if (data == null) { reply["error"] = downloadError ?? "asset_download_failed"; return reply; }
        var (body, embedded, decodeError) = NotecardCodec.Decode(assetIdText!, data);
        if (decodeError != null) { reply["error"] = decodeError; return reply; }
        return NotecardCodec.FillReply(reply, body!, embedded);
    }

    // ---------------- RLV: ISlSession surface ----------------

    public string? WearOutfit(string folder)
    {
        if (!_loggedIn) return "not_logged_in";
        var failure = _rlv.Wear("wear_outfit", folder);
        if (failure == null) InvalidateRlvOutfitCache();
        return failure;
    }

    public string? UnwearOutfit(string folder)
    {
        if (!_loggedIn) return "not_logged_in";
        var failure = _rlv.Unwear("unwear_outfit", folder);
        if (failure == null) InvalidateRlvOutfitCache();
        return failure;
    }

    public JsonObject RlvOutfits()
    {
        // Hang fix (found live 2026-12-08 02:52 EST): the inventory
        // walk behind ListOutfitPaths fetches every #RLV folder
        // with a 20 s bound EACH, so on the live session this
        // command never answered while status replied instantly.
        // The socket now answers from a cache: fresh cache replies
        // at once; a cold cache gets one short bounded wait while
        // the fetch finishes in the background, and the reply says
        // plainly when it is showing a partial/stale list.
        Task<List<string>> refresh;
        lock (_rlvCacheLock)
        {
            if (_rlvOutfitCache != null
                && DateTime.UtcNow - _rlvOutfitCacheAtUtc < RlvOutfitCacheTtl)
                return RlvOutfitReply(_rlvOutfitCache, "cache", null);
            refresh = EnsureRlvRefreshLocked();
        }
        var completed = false;
        try { completed = refresh.Wait(RlvOutfitFetchBound); }
        catch { completed = false; }
        if (completed && refresh.Status == TaskStatus.RanToCompletion)
            return RlvOutfitReply(refresh.Result, "live", null);
        List<string> folders;
        lock (_rlvCacheLock) { folders = _rlvOutfitCache ?? new List<string>(); }
        return RlvOutfitReply(folders, folders.Count > 0 ? "cache_stale" : "cache_pending",
            "inventory fetch did not complete within the answer bound; this is the last cached list and the fetch continues in the background");
    }

    private static JsonObject RlvOutfitReply(List<string> folders, string source, string? note)
    {
        var reply = new JsonObject
        {
            ["folders"] = new JsonArray(folders.Select(p => (JsonNode)p).ToArray()),
            ["source"] = source,
        };
        if (note != null) reply["note"] = note;
        return reply;
    }

    private Task<List<string>> EnsureRlvRefreshLocked()
    {
        if (_rlvRefreshTask is { IsCompleted: false } running) return running;
        var task = Task.Run(() =>
        {
            var paths = ListOutfitPaths();
            lock (_rlvCacheLock)
            {
                _rlvOutfitCache = paths;
                _rlvOutfitCacheAtUtc = DateTime.UtcNow;
            }
            return paths;
        });
        _rlvRefreshTask = task;
        return task;
    }

    private void InvalidateRlvOutfitCache()
    {
        lock (_rlvCacheLock) { _rlvOutfitCache = null; }
    }

    public JsonObject RlvStatus() => _rlv.Status();

    // ---------------- Outfit picture (HB-12) ----------------

    private static readonly TimeSpan PictureFetchBound = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PictureDownloadBound = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Look at what an outfit looks like: find the picture item in
    /// one #RLV folder (reusing the same folder map rlv_outfits
    /// builds), download its texture asset, decode the JPEG2000 and
    /// save a PNG under ~/heimdall/outfit-pictures/. Read-only —
    /// nothing is worn, removed, given, or bought. The whole fetch
    /// runs behind one bounded wait (the bundle-2 cache lesson):
    /// the command always answers, with an honest note when the
    /// bound is hit instead of a hang.
    /// </summary>
    public JsonObject OutfitPicture(string folder)
    {
        var reply = OutfitPictures.BaseReply(folder, simulated: false);
        if (!_loggedIn) { reply["error"] = "not_logged_in"; return reply; }
        if (string.IsNullOrWhiteSpace(folder)) { reply["error"] = "folder_required"; return reply; }
        try
        {
            var task = Task.Run(() => FetchOutfitPicture(folder));
            if (!task.Wait(PictureFetchBound))
            {
                reply["error"] = "picture_fetch_timed_out";
                reply["note"] = "inventory/asset fetch did not complete within the answer bound";
                return reply;
            }
            return task.Result;
        }
        catch (Exception ex)
        {
            reply["error"] = "inventory_error: " + ex.GetType().Name;
            return reply;
        }
    }

    private JsonObject FetchOutfitPicture(string folder)
    {
        var reply = OutfitPictures.BaseReply(folder, simulated: false);
        var map = RlvFolderMap();
        if (map == null || !map.TryGetValue(folder, out var folderId))
        { reply["error"] = "rlv_folder_not_found"; return reply; }
        var items = new List<InventoryItem>();
        foreach (var b in FetchContents(folderId, false, true))
            if (b is InventoryItem item) items.Add(item);
        var candidates = items.Select(i => new PictureCandidate(
            i.Name, i.UUID.ToString(), i.AssetUUID.ToString(),
            i.AssetType == AssetType.Texture
                || i.InventoryType == InventoryType.Texture
                || i.InventoryType == InventoryType.Snapshot)).ToList();
        var pick = OutfitPictures.PickPicture(candidates, folder);
        if (pick == null)
        {
            reply["error"] = "no_picture_in_folder";
            reply["note"] = $"folder holds {items.Count} item(s), none a texture/snapshot";
            return reply;
        }
        if (!TryUuid(pick.AssetUuid, out var assetId))
        { reply["error"] = "invalid_asset_uuid"; return reply; }
        byte[]? assetBytes = null;
        string? downloadError = null;
        using var arrived = new ManualResetEventSlim(false);
        _client.Assets.RequestImage(assetId, (state, texture) =>
        {
            if (state == TextureRequestState.Finished && texture?.AssetData is { Length: > 0 } data)
                assetBytes = data;
            else if (state is TextureRequestState.Timeout or TextureRequestState.Aborted
                     or TextureRequestState.NotFound)
                downloadError = "asset_download_" + state.ToString().ToLowerInvariant();
            if (assetBytes != null || downloadError != null) arrived.Set();
        });
        if (!arrived.Wait(PictureDownloadBound) && assetBytes == null)
            downloadError ??= "asset_download_timed_out";
        if (assetBytes == null)
        {
            reply["item_name"] = pick.Name;
            reply["item_uuid"] = pick.ItemUuid;
            reply["asset_uuid"] = pick.AssetUuid;
            reply["error"] = downloadError ?? "asset_download_failed";
            return reply;
        }
        return OutfitPictures.SaveAndReply(folder, pick, assetBytes, simulated: false);
    }

    // ---------------- RLV: IRlvWorld (real grid) ----------------

    public void ChatOnChannel(string message, int channel) =>
        _client.Self.Chat(message, channel, ChatType.Normal, true);

    public void SitOn(string targetUuid)
    {
        if (TryUuid(targetUuid, out var uuid)) _client.Self.RequestSit(uuid, Vector3.Zero);
    }

    public void StandUp() => _client.Self.Stand();

    public void TeleportOffer(string region, double x, double y, double z) =>
        _client.Self.Teleport(region, new Vector3((float)x, (float)y, (float)z));

    private UUID InvRootId => _client.Network.LoginResponseData?.InventoryRoot ?? UUID.Zero;
    private UUID InvOwnerId => _client.Network.LoginResponseData?.AgentID ?? UUID.Zero;

    private List<InventoryBase> FetchContents(UUID folder, bool folders, bool items)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var list = _client.Inventory.FolderContentsAsync(folder, InvOwnerId, folders, items,
            InventorySortOrder.ByName, cts.Token, true).GetAwaiter().GetResult();
        return list ?? new List<InventoryBase>();
    }

    /// <summary>#RLV-relative folder path ('' = the #RLV root) to folder UUID.</summary>
    private Dictionary<string, UUID>? RlvFolderMap()
    {
        var root = InvRootId;
        if (root == UUID.Zero) return null;
        var rlvRoot = UUID.Zero;
        foreach (var b in FetchContents(root, true, false))
            if (b is InventoryFolder f && f.Name == "#RLV") { rlvRoot = f.UUID; break; }
        if (rlvRoot == UUID.Zero) return null;
        var map = new Dictionary<string, UUID> { [""] = rlvRoot };
        var queue = new Queue<string>();
        queue.Enqueue("");
        while (queue.Count > 0)
        {
            var path = queue.Dequeue();
            foreach (var b in FetchContents(map[path], true, false))
            {
                if (b is not InventoryFolder f) continue;
                var child = path.Length == 0 ? f.Name : path + "/" + f.Name;
                map[child] = f.UUID;
                queue.Enqueue(child);
            }
        }
        return map;
    }

    private List<InventoryItem> CollectItems(Dictionary<string, UUID> map, string path)
    {
        var items = new List<InventoryItem>();
        foreach (var (p, id) in map)
        {
            var under = path.Length == 0 || p == path ||
                        p.StartsWith(path + "/", StringComparison.Ordinal);
            if (!under) continue;
            // RLV dot-folders hold configuration, never worn items.
            if (p.Split('/').Any(seg => seg.StartsWith('.'))) continue;
            foreach (var b in FetchContents(id, false, true))
                if (b is InventoryItem item) items.Add(item);
        }
        return items;
    }

    private static (List<InventoryItem> wearables, List<InventoryItem> attach) SplitItems(List<InventoryItem> items)
    {
        var wearables = items.Where(i => i.InventoryType == InventoryType.Wearable).ToList();
        var attach = items.Where(i => i.InventoryType == InventoryType.Attachment ||
                                       i.InventoryType == InventoryType.Object).ToList();
        return (wearables, attach);
    }

    public string? WearFolder(string path)
    {
        if (!_loggedIn) return "not_logged_in";
        try
        {
            var map = RlvFolderMap();
            if (map == null || !map.ContainsKey(path)) return "rlv_folder_not_found";
            var (wearables, attach) = SplitItems(CollectItems(map, path));
            if (wearables.Count == 0 && attach.Count == 0) return "folder_has_no_wearables";
            if (wearables.Count > 0) _client.Appearance.AddToOutfit(wearables, false);
            if (attach.Count > 0) _client.Appearance.AddAttachments(attach, false, false);
            _client.Appearance.SendOutfitToCurrentSimulator();
            return null;
        }
        catch (Exception ex) { return "inventory_error: " + ex.Message; }
    }

    public string? UnwearFolder(string path)
    {
        if (!_loggedIn) return "not_logged_in";
        try
        {
            var map = RlvFolderMap();
            if (map == null || !map.ContainsKey(path)) return "rlv_folder_not_found";
            var (wearables, attach) = SplitItems(CollectItems(map, path));
            if (wearables.Count > 0) _client.Appearance.RemoveFromOutfit(wearables);
            foreach (var a in attach)
                if (_client.Appearance.isItemAttached(a)) _client.Appearance.Detach(a);
            _client.Appearance.SendOutfitToCurrentSimulator();
            return null;
        }
        catch (Exception ex) { return "inventory_error: " + ex.Message; }
    }

    public List<string> ListOutfitPaths()
    {
        try
        {
            var map = RlvFolderMap();
            if (map == null) return new List<string>();
            return map.Keys.Where(k => k.Length > 0).OrderBy(k => k).ToList();
        }
        catch { return new List<string>(); }
    }

    public List<string> FolderChildren(string path)
    {
        try
        {
            var map = RlvFolderMap();
            if (map == null || !map.ContainsKey(path)) return new List<string>();
            return map.Keys
                .Where(k => k.Length > 0 &&
                    (path.Length == 0 ? !k.Contains('/') :
                        k.StartsWith(path + "/") && !k[(path.Length + 1)..].Contains('/')))
                .Select(k => k.Split('/').Last())
                .OrderBy(n => n).ToList();
        }
        catch { return new List<string>(); }
    }

    public string? WornItemFolder(string itemRef)
    {
        try
        {
            var worn = new List<InventoryItem>();
            foreach (var wd in _client.Appearance.GetWearables())
            {
                var item = _client.Inventory.FetchItem(wd.ItemID, InvOwnerId, TimeSpan.FromSeconds(5));
                if (item != null) worn.Add(item);
            }
            worn.AddRange(_client.Appearance.GetAttachments());
            var hit = worn.FirstOrDefault(i =>
                i.UUID.ToString().Equals(itemRef, StringComparison.OrdinalIgnoreCase) ||
                i.Name.Equals(itemRef, StringComparison.OrdinalIgnoreCase));
            if (hit == null) return null;
            var map = RlvFolderMap();
            if (map == null) return null;
            foreach (var (p, id) in map)
                if (id == hit.ParentUUID) return p;
            return null;
        }
        catch { return null; }
    }

    private static bool TryUuid(string text, out UUID uuid)
    {
        try { uuid = new UUID(text); return true; }
        catch { uuid = UUID.Zero; return false; }
    }

    public void Dispose()
    {
        try { CancelFollow(); } catch { }
        _positionTimer.Dispose();
        if (_loggedIn) Logout();
        _client.Dispose();
    }
}
