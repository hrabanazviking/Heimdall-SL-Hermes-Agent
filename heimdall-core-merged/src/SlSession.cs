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
    // HB-4: WebRTC voice (VoiceSupport wraps the vendored
    // LibreMetaverse.Voice.WebRTC session over this same GridClient).
    private readonly VoiceSupport _voice;
    private Vector3 _lastPosition = Vector3.Zero;
    private bool _loggedIn;

    public event Action<JsonObject>? EventEmitted;

    public SlSession(CoreConfig config)
    {
        _config = config;
        _rlv = new RlvEngine(this, o => Emit(o["event"]?.GetValue<string>() ?? "RlvEvent", o));
        _voice = new VoiceSupport(_client, simulated: false, Emit);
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
            var chatPayload = new JsonObject
            {
                ["from"] = e.FromName,
                ["from_uuid"] = e.SourceID.ToString(),
                ["msg"] = e.Message,
                ["channel"] = 0, // ChatEventArgs carries no channel; simulator chat is channel 0
                ["type"] = e.Type.ToString(),
                ["source_pos"] = Pos(e.Position),
            };
            // Bundle 7 kind stamps: classification derives from the
            // simulator's own SourceType report (verified by
            // reflection on 2.6.4: ChatEventArgs.SourceType is
            // ChatSourceType System/Agent/Object, plus OwnerID).
            EventKinds.Stamp(chatPayload, EventKinds.ClassifyChat(
                e.SourceType.ToString(), e.SourceID.ToString(), e.OwnerID.ToString(),
                _loggedIn ? _client.Self.AgentID.ToString() : ""),
                e.SourceID.ToString(), e.FromName);
            Emit("ChatReceived", chatPayload);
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
            var imPayload = new JsonObject
            {
                ["from"] = e.IM.FromAgentName,
                ["from_uuid"] = e.IM.FromAgentID.ToString(),
                ["msg"] = e.IM.Message,
                ["timestamp"] = e.IM.Timestamp.ToString("o"),
            };
            EventKinds.Stamp(imPayload, EventKinds.ClassifyIM(
                e.IM.FromAgentID.ToString(),
                _loggedIn ? _client.Self.AgentID.ToString() : ""),
                e.IM.FromAgentID.ToString(), e.IM.FromAgentName);
            Emit(e.IM.GroupIM ? "GroupChatReceived" : "IMReceived", imPayload);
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
        try { _voice.Stop(); } catch { }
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

    // ---------------- HB-4: WebRTC voice session ----------------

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
        ["voice"] = _voice.StatusJson(),
        ["core_version"] = CoreInfo.CoreVersion,
        ["dotnet_runtime"] = CoreInfo.DotNetRuntime,
        ["libremetaverse_version"] = CoreInfo.LibreMetaverseVersion,
    };


    // ---------------- Eyes (HB-15) ----------------
    // Census from the in-memory simulator stores only — no network
    // fetch, so the command cannot hang on the grid. Names and
    // descriptions exist only where Primitive.Properties has been
    // received; absent properties read as an empty name, honestly.

    private double HeadingDeg()
    {
        try
        {
            _client.Self.SimRotation.GetEulerAngles(out _, out _, out var yaw);
            return PlaceCensus.BearingDeg(Math.Cos(yaw), Math.Sin(yaw));
        }
        catch { return 0; }
    }

    public JsonObject LookAround(double radiusM, bool updateStore)
    {
        if (!_loggedIn) return Eyes.NotLoggedIn(simulated: false);
        var sim = _client.Network.CurrentSim;
        if (sim == null) { var r = Eyes.NotLoggedIn(false); r["error"] = "no_current_simulator"; return r; }
        var self = _client.Self.SimPosition;
        var objects = new List<CensusObjectRaw>();
        foreach (var prim in sim.ObjectsPrimitives.Values)
        {
            var props = prim.Properties;
            objects.Add(new CensusObjectRaw(
                props?.Name ?? "", prim.ID.ToString(),
                prim.Position.X, prim.Position.Y, prim.Position.Z,
                prim.Scale.X, prim.Scale.Y, prim.Scale.Z,
                props?.SitName, prim.ClickAction == ClickAction.Sit,
                props?.Description));
        }
        var avatars = new List<CensusAvatarRaw>();
        foreach (var av in sim.ObjectsAvatars.Values)
        {
            if (av.ID == _client.Self.AgentID) continue;
            avatars.Add(new CensusAvatarRaw(av.Name ?? "", av.ID.ToString(), av.Position.X, av.Position.Y, av.Position.Z));
        }
        string? parcelName = null, parcelDesc = null;
        try { var parcel = _client.Parcels.CurrentParcel; if (parcel != null) { parcelName = parcel.Name; parcelDesc = parcel.Desc; } } catch { }
        var snap = PlaceCensus.Build(sim.Name, parcelName, parcelDesc,
            self.X, self.Y, self.Z, HeadingDeg(), radiusM, objects, avatars,
            simulated: false, out var reply);
        return Eyes.Complete(snap, reply, updateStore);
    }

    public (string? failure, JsonObject result) TurnTo(double x, double y)
    {
        if (!_loggedIn) return ("not_logged_in", new JsonObject());
        try
        {
            var self = _client.Self.SimPosition;
            // AgentMovement.TurnToward(Vector3, bool) is the pinned
            // library's clean facing path: it sets body/head
            // rotation toward the target and sends the update.
            _client.Self.Movement.TurnToward(new Vector3((float)x, (float)y, self.Z), true);
            var heading = PlaceCensus.BearingDeg(x - self.X, y - self.Y);
            return (null, new JsonObject
            {
                ["turned"] = true,
                ["target"] = new JsonArray(x, y),
                ["heading_deg"] = heading,
                ["position"] = Pos(self),
            });
        }
        catch (Exception ex) { return ("movement_error: " + ex.GetType().Name, new JsonObject()); }
    }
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
                // An empty walk is a failed fetch, not a wardrobe:
                // never stamp it fresh, so the next call retries
                // instead of serving the empty list for the TTL.
                if (paths.Count > 0)
                {
                    _rlvOutfitCache = paths;
                    _rlvOutfitCacheAtUtc = DateTime.UtcNow;
                }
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
        // Bundle-7 live fix 3 (2026-12-09): a single flaky caps POST
        // ("Failed to fetch inventory descendants: An error occurred
        // while sending the request") THREW out of this method and
        // silently killed whole background traversals -- the full-map
        // BFS died on its first bad folder and every outfit_picture
        // call then timed out forever while folder_items (which
        // catches at its own level) stayed healthy. A failed folder
        // fetch is an empty folder for this call; the caches retry
        // later. Never throw.
        try
        {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        // Item fetches must also ask for categories, filter locally:
        // proven live 2026-12-08 (diagnostic build), an items-only
        // request returns NOTHING from this grid (dress1: 0), while
        // the both-kinds request for the same folder seconds later
        // returns its items (dress1: 2) — the reply's items are
        // gated on the folders flag. Folder-only walks keep the
        // fast folders-only request (a both-kinds walk resolves
        // every link in every folder and takes minutes).
        var list = _client.Inventory.FolderContentsAsync(folder, InvOwnerId, folders || items, items,
            InventorySortOrder.ByName, cts.Token, true).GetAwaiter().GetResult();
        if (list == null) return new List<InventoryBase>();
        return list.Where(b => (folders && b is InventoryFolder) ||
                                (items && b is InventoryItem)).ToList();
        }
        catch { return new List<InventoryBase>(); }
    }

    /// <summary>#RLV-relative folder path ('' = the #RLV root) to folder UUID.</summary>
    private Dictionary<string, UUID>? RlvFolderMap()
    {
        var root = InvRootId;
        if (root == UUID.Zero) return null;
        var rlvRoot = UUID.Zero;
        // The root reply can come back empty in the unsettled window
        // right after login (observed live 2026-12-08); retry briefly
        // before concluding there is no #RLV tree.
        for (var attempt = 0; attempt < 3 && rlvRoot == UUID.Zero; attempt++)
        {
            if (attempt > 0) Thread.Sleep(2000);
            foreach (var b in FetchContents(root, true, false))
                if (b is InventoryFolder f && f.Name == "#RLV") { rlvRoot = f.UUID; break; }
        }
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

    // ---------------- Bundle 7: walk, object contents, profiles, worn ----------------
    // APIs verified by reflection against the pinned LibreMetaverse
    // 2.6.4 assembly on the build host (2026-12-09):
    //  - AvatarManager.RequestAvatarProperties(UUID) +
    //    AvatarPropertiesReply (Avatar.AvatarProperties fields:
    //    AboutText, FirstLifeText, FirstLifeImage, Partner,
    //    ProfileImage, ProfileURL, BornOn); RequestAvatarPicks(UUID)
    //    + AvatarPicksReply (Dictionary<UUID,string>); RequestPickInfo
    //    (UUID,UUID) + PickInfoReply (ProfilePick: Name, Desc,
    //    SnapshotID, SimName, PosGlobal).
    //  - InventoryManager.RequestRezFromInventory(Simulator,
    //    Quaternion, Vector3, InventoryItem) -> UUID;
    //    GetTaskInventory(UUID, uint, TimeSpan) -> List<InventoryBase>;
    //    RequestDeRezToInventory(uint, DeRezDestination, UUID, UUID).
    //  - AppearanceManager.GetWearables() -> IEnumerable<WearableData>
    //    (ItemID, WearableType); GetAttachments() ->
    //    IEnumerable<InventoryItem>; GetAttachmentsByAttachmentPoint().

    private readonly object _walkLock = new();
    private WalkFolder? _walkCache;
    private DateTime _walkCacheAtUtc;
    private Task<WalkFolder?>? _walkRefreshTask;
    private static readonly TimeSpan WalkAnswerBound = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan WalkCacheTtl = TimeSpan.FromSeconds(60);

    public JsonObject InventoryWalk()
    {
        if (!_loggedIn) return WalkFolder.Reply(null, false, "live", "not_logged_in", null);
        Task<WalkFolder?> refresh;
        lock (_walkLock)
        {
            if (_walkCache != null && DateTime.UtcNow - _walkCacheAtUtc < WalkCacheTtl)
                return WalkFolder.Reply(_walkCache, false, "cache", null, null);
            if (_walkRefreshTask is not { IsCompleted: false })
                _walkRefreshTask = Task.Run(() =>
                {
                    try
                    {
                        var tree = FetchWalkTree();
                        lock (_walkLock) { _walkCache = tree; _walkCacheAtUtc = DateTime.UtcNow; }
                        return (WalkFolder?)tree;
                    }
                    catch { return null; }
                });
            refresh = _walkRefreshTask;
        }
        var done = false;
        try { done = refresh.Wait(WalkAnswerBound); } catch { done = false; }
        if (done && refresh.Result != null)
            return WalkFolder.Reply(refresh.Result, false, "live", null, null);
        WalkFolder? stale;
        lock (_walkLock) { stale = _walkCache; }
        return WalkFolder.Reply(stale, false, stale != null ? "cache_stale" : "cache_pending", null,
            "inventory walk did not complete within the answer bound; the fetch continues in the background");
    }

    private WalkFolder FetchWalkTree()
    {
        var rootId = InvRootId;
        var root = new WalkFolder { Name = "", Path = "", Uuid = rootId.ToString() };
        var queue = new Queue<WalkFolder>();
        queue.Enqueue(root);
        var guard = 0;
        while (queue.Count > 0 && guard++ < 600)
        {
            var cur = queue.Dequeue();
            if (!TryUuid(cur.Uuid, out var curId)) continue;
            foreach (var b in FetchContents(curId, true, true))
            {
                if (b is InventoryFolder f)
                {
                    var child = new WalkFolder
                    {
                        Name = f.Name,
                        Path = cur.Path.Length == 0 ? f.Name : cur.Path + "/" + f.Name,
                        Uuid = f.UUID.ToString(),
                    };
                    cur.Children.Add(child);
                    queue.Enqueue(child);
                }
                else if (b is InventoryItem item)
                {
                    cur.Items.Add(new WalkItem
                    {
                        Name = item.Name, ItemUuid = item.UUID.ToString(),
                        AssetUuid = item.AssetUUID.ToString(),
                        AssetType = item.AssetType.ToString(),
                        InventoryType = item.InventoryType.ToString(),
                    });
                }
            }
        }
        return root;
    }

    private readonly object _fullMapLock = new();
    private Dictionary<string, UUID>? _fullMapCache;
    private DateTime _fullMapCacheAtUtc;
    private static readonly TimeSpan FullMapCacheTtl = TimeSpan.FromMinutes(5);

    private Task<Dictionary<string, UUID>>? _fullMapTask;

    private Dictionary<string, UUID> FullFolderMap()
    {
        // Bundle-7 live fix 4 (2026-12-09): single-flight build.
        // Without it, every bounded call that timed out left its own
        // private rebuild running and the next call started ANOTHER
        // instead of joining the in-flight one, so the cache never
        // landed (proven live: three outfit_picture calls in a row
        // timed out while their background fetches each re-walked
        // 1,877 folders). One build, shared by all callers; the
        // command-level bounded wait still applies, and the shared
        // build continues in the background for the next call --
        // the EnsureRlvRefreshLocked pattern.
        Task<Dictionary<string, UUID>> build;
        lock (_fullMapLock)
        {
            if (_fullMapCache != null && DateTime.UtcNow - _fullMapCacheAtUtc < FullMapCacheTtl)
                return _fullMapCache;
            if (_fullMapTask is { IsCompleted: false } running) build = running;
            else build = _fullMapTask = Task.Run(BuildFullFolderMap);
        }
        try { return build.GetAwaiter().GetResult(); }
        catch { return new Dictionary<string, UUID>(StringComparer.OrdinalIgnoreCase); }
    }

    private Dictionary<string, UUID> BuildFullFolderMap()
    {
        // Bundle-7 live fix 5 (2026-12-09): built from the walk tree
        // (both-kinds FetchContents), not a folders-only BFS. Proven
        // live twice over: this grid's folders-only replies omit
        // real folders from the map (Photo Album resolved via the
        // walk census in the same session where the folders-only
        // build answered folder_not_found) -- the same grid quirk
        // family as the bundle-3 finding that item replies are gated
        // on the folders flag. The walk tree carries every folder
        // listed as a child of a visited parent, which covers the
        // root level and all working folders; the deepest unvisited
        // branches are the walk census's known truncation, noted in
        // the campaign record.
        var tree = FetchWalkTree();
        var flat = new List<WalkFolder>();
        tree.Flatten(flat);
        var map = new Dictionary<string, UUID>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in flat) if (TryUuid(f.Uuid, out var id)) map[f.Path] = id;
        if (map.Count > 1)
            lock (_fullMapLock) { _fullMapCache = map; _fullMapCacheAtUtc = DateTime.UtcNow; }
        return map;
    }

    private bool ResolveAnyFolder(string folder, out UUID folderId)
    {
        folderId = UUID.Zero;
        var map = FullFolderMap();
        if (map.TryGetValue(folder, out folderId)) return true;
        var rlv = RlvFolderMap();
        if (rlv != null)
        {
            var rel = folder.StartsWith("#RLV/", StringComparison.Ordinal) ? folder[5..]
                : folder == "#RLV" ? "" : folder;
            if (rlv.TryGetValue(rel, out folderId)) return true;
        }
        return false;
    }

    private InventoryItem? ResolveObjectItem(string? folder, string? item, string? itemUuid)
    {
        if (!string.IsNullOrEmpty(itemUuid))
        {
            if (!TryUuid(itemUuid, out var id)) return null;
            try { return _client.Inventory.FetchItem(id, InvOwnerId, TimeSpan.FromSeconds(5)); }
            catch { return null; }
        }
        if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(item)) return null;
        if (!ResolveAnyFolder(folder, out var folderId)) return null;
        foreach (var b in FetchContents(folderId, false, true))
            if (b is InventoryItem it && it.Name.Equals(item, StringComparison.OrdinalIgnoreCase)) return it;
        return null;
    }

    private static JsonObject ObjectContentsSkeleton(bool simulated) => new()
    {
        ["object_name"] = null, ["object_item_uuid"] = null, ["object_asset_uuid"] = null,
        ["contents"] = new JsonArray(), ["content_count"] = 0,
        ["simulated"] = simulated, ["source"] = simulated ? "fixture" : "live",
        ["rezzed"] = false, ["cleaned_up"] = false, ["error"] = null,
    };

    public JsonObject ObjectContents(string? folder, string? item, string? itemUuid)
    {
        var reply = ObjectContentsSkeleton(false);
        if (!_loggedIn) { reply["error"] = "not_logged_in"; return reply; }
        try
        {
            var task = Task.Run(() => FetchObjectContents(folder, item, itemUuid));
            if (!task.Wait(TimeSpan.FromSeconds(60)))
            {
                reply["error"] = "object_contents_timed_out";
                reply["note"] = "rez/task-inventory fetch did not complete within the answer bound";
                return reply;
            }
            return task.Result;
        }
        catch (Exception ex) { reply["error"] = "inventory_error: " + ex.GetType().Name; return reply; }
    }

    private JsonObject FetchObjectContents(string? folder, string? item, string? itemUuid)
    {
        var reply = ObjectContentsSkeleton(false);
        var target = ResolveObjectItem(folder, item, itemUuid);
        if (target == null) { reply["error"] = "item_not_found"; return reply; }
        reply["object_name"] = target.Name;
        reply["object_item_uuid"] = target.UUID.ToString();
        reply["object_asset_uuid"] = target.AssetUUID.ToString();
        if (target.AssetType != AssetType.Object && target.InventoryType != InventoryType.Object)
        { reply["error"] = "not_an_object"; return reply; }
        var contents = RezAndListContents(target, reply, out var contentsError);
        if (contents == null) { reply["error"] = contentsError; return reply; }
        var arr = new JsonArray();
        foreach (var c in contents) arr.Add(c.ToJson());
        reply["contents"] = arr;
        reply["content_count"] = contents.Count;
        return reply;
    }

    // Rez a copy of the inventory object next to the avatar, list its
    // task inventory, then derez the copy to the trash folder. The
    // inventory original is never touched. Returns null + error on
    // failure; rezzed/cleaned_up are recorded on the reply either way.
    private List<WalkItem>? RezAndListContents(InventoryItem target, JsonObject reply, out string? error)
    {
        error = null;
        var sim = _client.Network.CurrentSim;
        if (sim == null) { error = "no_current_simulator"; return null; }
        var before = new HashSet<UUID>();
        try { foreach (var prim in sim.ObjectsPrimitives.Values) before.Add(prim.ID); } catch { }
        var rezPos = _client.Self.SimPosition + new Vector3(2f, 0f, 0f);
        _client.Inventory.RequestRezFromInventory(sim, Quaternion.Identity, rezPos, target);
        Primitive? rezzed = null;
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline && rezzed == null)
        {
            try
            {
                foreach (var prim in sim.ObjectsPrimitives.Values)
                {
                    if (before.Contains(prim.ID)) continue;
                    if (prim.OwnerID != _client.Self.AgentID) continue;
                    rezzed = prim; break;
                }
            }
            catch { }
            if (rezzed == null) Thread.Sleep(500);
        }
        if (rezzed == null) { error = "rez_timed_out"; return null; }
        reply["rezzed"] = true;
        reply["rezzed_object_uuid"] = rezzed.ID.ToString();
        List<WalkItem>? result = null;
        try
        {
            var bases = _client.Inventory.GetTaskInventory(rezzed.ID, rezzed.LocalID, TimeSpan.FromSeconds(15));
            result = new List<WalkItem>();
            if (bases != null)
                foreach (var b in bases)
                {
                    if (b is InventoryItem ci)
                        result.Add(new WalkItem { Name = ci.Name, ItemUuid = ci.UUID.ToString(), AssetUuid = ci.AssetUUID.ToString(), AssetType = ci.AssetType.ToString(), InventoryType = ci.InventoryType.ToString() });
                    else if (b is InventoryFolder cf)
                        result.Add(new WalkItem { Name = cf.Name, ItemUuid = cf.UUID.ToString(), AssetUuid = UUID.Zero.ToString(), AssetType = "Folder", InventoryType = "Folder" });
                }
        }
        catch (Exception ex) { error = "task_inventory_error: " + ex.GetType().Name; }
        try
        {
            var trash = _client.Inventory.FindFolderForType(FolderType.Trash);
            if (trash != UUID.Zero)
                _client.Inventory.RequestDeRezToInventory(rezzed.LocalID, DeRezDestination.TrashFolder, trash, UUID.Random());
            else
                _client.Inventory.RequestDeRezToInventory(rezzed.LocalID);
            reply["cleaned_up"] = true;
        }
        catch { reply["note"] = "derez of the rezzed copy did not confirm; the copy is temporary in-world only, the inventory original is untouched"; }
        return result;
    }

    public JsonObject OutfitPictureFrom(string source, string folder, string? item, string? itemUuid)
    {
        var label = source == "object" ? (item ?? folder) : folder;
        var reply = OutfitPictures.BaseReply(label, simulated: false);
        if (!_loggedIn) { reply["error"] = "not_logged_in"; return reply; }
        if (source != "folder" && source != "object") { reply["error"] = "unknown_picture_source"; return reply; }
        try
        {
            var task = Task.Run(() => source == "folder"
                ? FetchPictureFromFolder(folder, item)
                : FetchPictureFromObject(folder, item, itemUuid));
            if (!task.Wait(PictureFetchBound))
            {
                reply["error"] = "picture_fetch_timed_out";
                reply["note"] = "inventory/asset fetch did not complete within the answer bound";
                return reply;
            }
            return task.Result;
        }
        catch (Exception ex) { reply["error"] = "inventory_error: " + ex.GetType().Name; return reply; }
    }

    private JsonObject FetchPictureFromFolder(string folder, string? item)
    {
        var reply = OutfitPictures.BaseReply(folder, simulated: false);
        if (!ResolveAnyFolder(folder, out var folderId)) { reply["error"] = "folder_not_found"; return reply; }
        var items = new List<InventoryItem>();
        foreach (var b in FetchContents(folderId, false, true))
            if (b is InventoryItem it) items.Add(it);
        return DownloadPickedPicture(folder, items, item, reply);
    }

    private JsonObject FetchPictureFromObject(string folder, string? item, string? itemUuid)
    {
        var target = ResolveObjectItem(folder.Length > 0 ? folder : null, item, itemUuid);
        var label = target?.Name ?? item ?? folder;
        var reply = OutfitPictures.BaseReply(label, simulated: false);
        if (target == null) { reply["error"] = "item_not_found"; return reply; }
        var contents = RezAndListContents(target, reply, out var contentsError);
        if (contents == null) { reply["error"] = contentsError; return reply; }
        var candidates = contents.Select(c => new PictureCandidate(c.Name, c.ItemUuid, c.AssetUuid,
            c.AssetType == "Texture" || c.InventoryType == "Texture" || c.InventoryType == "Snapshot")).ToList();
        var pick = OutfitPictures.PickPicture(candidates, target.Name);
        if (pick == null) { reply["error"] = "no_picture_in_object"; return reply; }
        var bytes = DownloadTexture(pick, reply, out var dlError);
        if (bytes == null) { reply["error"] = dlError; return reply; }
        var saved = OutfitPictures.SaveAndReply(target.Name, pick, bytes, simulated: false);
        saved["source"] = "object";
        saved["source_object"] = target.Name;
        saved["source_object_item_uuid"] = target.UUID.ToString();
        return saved;
    }

    private JsonObject DownloadPickedPicture(string folder, List<InventoryItem> items, string? itemName, JsonObject reply)
    {
        var candidates = items.Select(i => new PictureCandidate(
            i.Name, i.UUID.ToString(), i.AssetUUID.ToString(),
            i.AssetType == AssetType.Texture || i.InventoryType == InventoryType.Texture
                || i.InventoryType == InventoryType.Snapshot)).ToList();
        PictureCandidate? pick;
        if (!string.IsNullOrEmpty(itemName))
            pick = candidates.FirstOrDefault(c => c.IsImage && c.Name.Equals(itemName, StringComparison.OrdinalIgnoreCase));
        else
            pick = OutfitPictures.PickPicture(candidates, folder);
        if (pick == null)
        {
            reply["error"] = "no_picture_in_folder";
            reply["note"] = $"folder holds {items.Count} item(s), none a texture/snapshot";
            return reply;
        }
        var bytes = DownloadTexture(pick, reply, out var dlError);
        if (bytes == null) { reply["error"] = dlError; return reply; }
        return OutfitPictures.SaveAndReply(folder, pick, bytes, simulated: false);
    }

    private byte[]? DownloadTexture(PictureCandidate pick, JsonObject reply, out string? error)
    {
        error = null;
        if (!TryUuid(pick.AssetUuid, out var assetId)) { error = "invalid_asset_uuid"; return null; }
        byte[]? assetBytes = null;
        string? downloadError = null;
        using var arrived = new ManualResetEventSlim(false);
        _client.Assets.RequestImage(assetId, (state, texture) =>
        {
            if (state == TextureRequestState.Finished && texture?.AssetData is { Length: > 0 } data)
                assetBytes = data;
            else if (state is TextureRequestState.Timeout or TextureRequestState.Aborted or TextureRequestState.NotFound)
                downloadError = "asset_download_" + state.ToString().ToLowerInvariant();
            if (assetBytes != null || downloadError != null) arrived.Set();
        });
        if (!arrived.Wait(PictureDownloadBound) && assetBytes == null)
            downloadError ??= "asset_download_timed_out";
        if (assetBytes == null)
        {
            reply["item_name"] = pick.Name; reply["item_uuid"] = pick.ItemUuid; reply["asset_uuid"] = pick.AssetUuid;
            error = downloadError ?? "asset_download_failed";
            return null;
        }
        return assetBytes;
    }

    public JsonObject SelfProfile()
    {
        if (!_loggedIn) return ProfileReply.Error(AgentUuid ?? "", false, "not_logged_in");
        return ProfileRead(AgentUuid!);
    }

    public JsonObject ProfileRead(string avatarUuid)
    {
        if (!_loggedIn) return ProfileReply.Error(avatarUuid, false, "not_logged_in");
        if (!TryUuid(avatarUuid, out var id)) return ProfileReply.Error(avatarUuid, false, "invalid_uuid");
        try
        {
            var task = Task.Run(() => FetchProfile(id));
            if (!task.Wait(TimeSpan.FromSeconds(25)))
                return ProfileReply.Error(avatarUuid, false, "profile_query_timed_out");
            return task.Result;
        }
        catch (Exception ex) { return ProfileReply.Error(avatarUuid, false, "profile_error: " + ex.GetType().Name); }
    }

    private JsonObject FetchProfile(UUID id)
    {
        Avatar.AvatarProperties? props = null;
        Dictionary<UUID, string>? pickNames = null;
        var pickInfos = new Dictionary<UUID, ProfilePick>();
        using var propsArrived = new ManualResetEventSlim(false);
        using var picksArrived = new ManualResetEventSlim(false);
        EventHandler<AvatarPropertiesReplyEventArgs> onProps = (_, e) =>
        { if (e.AvatarID == id) { props = e.Properties; propsArrived.Set(); } };
        EventHandler<AvatarPicksReplyEventArgs> onPicks = (_, e) =>
        { if (e.AvatarID == id) { pickNames = e.Picks; picksArrived.Set(); } };
        EventHandler<PickInfoReplyEventArgs> onPickInfo = (_, e) =>
        { lock (pickInfos) { pickInfos[e.PickID] = e.Pick; } };
        _client.Avatars.AvatarPropertiesReply += onProps;
        _client.Avatars.AvatarPicksReply += onPicks;
        _client.Avatars.PickInfoReply += onPickInfo;
        try
        {
            _client.Avatars.RequestAvatarProperties(id);
            _client.Avatars.RequestAvatarPicks(id);
            if (!propsArrived.Wait(TimeSpan.FromSeconds(12)) || props == null)
                return ProfileReply.Error(id.ToString(), false, "profile_query_timed_out");
            var picks = new List<PickInfo>();
            string? note = null;
            if (picksArrived.Wait(TimeSpan.FromSeconds(5)) && pickNames != null)
            {
                foreach (var pickId in pickNames.Keys) _client.Avatars.RequestPickInfo(id, pickId);
                var deadline = DateTime.UtcNow.AddSeconds(8);
                while (DateTime.UtcNow < deadline)
                {
                    lock (pickInfos) { if (pickInfos.Count >= pickNames.Count) break; }
                    Thread.Sleep(200);
                }
                foreach (var (pickId, name) in pickNames)
                {
                    ProfilePick info = default;
                    bool hasInfo;
                    lock (pickInfos) { hasInfo = pickInfos.TryGetValue(pickId, out info); }
                    if (!hasInfo) { note = "some pick details did not arrive within the bound; those picks carry their names only"; picks.Add(new PickInfo(pickId.ToString(), name, "", UUID.Zero.ToString(), null, null)); continue; }
                    var p = info;
                    var location = string.IsNullOrEmpty(p.SimName) ? null
                        : $"{p.SimName} ({p.PosGlobal.X:0}, {p.PosGlobal.Y:0}, {p.PosGlobal.Z:0})";
                    picks.Add(new PickInfo(pickId.ToString(), string.IsNullOrEmpty(p.Name) ? name : p.Name,
                        p.Desc ?? "", p.SnapshotID.ToString(), location,
                        string.IsNullOrEmpty(p.SimName) ? null : p.SimName));
                }
            }
            else note = "picks list did not arrive within the bound";
            var pr = props.Value;
            return ProfileReply.Build(id.ToString(), pr.AboutText, pr.FirstLifeText,
                pr.ProfileImage == UUID.Zero ? null : pr.ProfileImage.ToString(),
                pr.FirstLifeImage == UUID.Zero ? null : pr.FirstLifeImage.ToString(),
                string.IsNullOrEmpty(pr.ProfileURL) ? null : pr.ProfileURL,
                pr.Partner == UUID.Zero ? null : pr.Partner.ToString(),
                string.IsNullOrEmpty(pr.BornOn) ? null : pr.BornOn,
                picks, false, "live", null, note);
        }
        finally
        {
            _client.Avatars.AvatarPropertiesReply -= onProps;
            _client.Avatars.AvatarPicksReply -= onPicks;
            _client.Avatars.PickInfoReply -= onPickInfo;
        }
    }

    public JsonObject WornState()
    {
        if (!_loggedIn) return WornReply.Build(null, "live", false, Array.Empty<WornEntry>(), "not_logged_in");
        var entries = new List<WornEntry>();
        try
        {
            var seenWearables = new HashSet<string>();
            foreach (var wd in _client.Appearance.GetWearables())
            {
                // 2.6.4's GetWearables enumerates each wearable twice
                // on the live grid (observed 2026-12-09: every tattoo
                // listed x2); dedupe on item + type.
                if (!seenWearables.Add(wd.ItemID + "|" + wd.WearableType)) continue;
                string? name = null;
                try { name = _client.Inventory.FetchItem(wd.ItemID, InvOwnerId, TimeSpan.FromSeconds(5))?.Name; } catch { }
                entries.Add(new WornEntry(name ?? wd.ItemID.ToString(), wd.ItemID.ToString(),
                    "wearable", wd.WearableType.ToString(), null, null));
            }
            var pointByItem = new Dictionary<UUID, string>();
            try
            {
                var byPoint = _client.Appearance.GetAttachmentsByAttachmentPoint();
                foreach (var kv in byPoint)
                    foreach (var item in kv.Value) pointByItem[item.UUID] = kv.Key.ToString();
            }
            catch { }
            foreach (var item in _client.Appearance.GetAttachments())
            {
                pointByItem.TryGetValue(item.UUID, out var point);
                entries.Add(new WornEntry(item.Name, item.UUID.ToString(), "attachment", null, point, null));
            }
        }
        catch (Exception ex)
        {
            return WornReply.Build(AgentName, "live", false, entries, "appearance_error: " + ex.GetType().Name);
        }
        return WornReply.Build(AgentName,
            "live appearance via Appearance.GetWearables/GetAttachments", false, entries, null);
    }

    public void Dispose()
    {
        try { _voice.Stop(); } catch { }
        try { CancelFollow(); } catch { }
        _positionTimer.Dispose();
        if (_loggedIn) Logout();
        _client.Dispose();
    }
}
