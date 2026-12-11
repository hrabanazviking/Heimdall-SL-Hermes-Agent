using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using LibreMetaverse;
using LibreMetaverse.Voice.WebRTC;
using Microsoft.Extensions.Logging;
using OpenMetaverse;
using OpenMetaverse.StructuredData;

namespace Heimdall.Core;

/// <summary>
/// HB-4 voice support module (the HudSupport pattern: standalone
/// support types the sessions delegate to).
///
/// SECRECY LAW for everything in this file: the parcel answer's
/// channel_uri and voice_credentials values, and the provision
/// answer's viewer_session, live ONLY in private fields of this
/// process (and inside the vendored VoiceSession). They are never
/// written to IPC output, events, logs, files, or test fixtures.
/// Everything that crosses a seam is shape-only, exactly like
/// SlSession.VoiceInfo: categorical values ("webrtc"/"absent"/
/// "other"), booleans, counts, and public identifiers (avatar
/// UUIDs from the voice roster are public in-world facts).
/// </summary>
public sealed class HeardAudioTap
{
    /// <summary>One spool segment: at most ~10 s of one speaker.</summary>
    public const int SegmentSamples = 48000 * 10;

    private readonly object _lock = new();
    private readonly List<short> _buffer = new();
    private string? _segmentSpeaker;
    private int _segmentRate = 48000;
    private DateTime _segmentStartUtc;

    public HeardAudioTap(string directory)
    {
        Directory = directory;
        EventsPath = Path.Combine(directory, "heard-events.jsonl");
    }

    public string Directory { get; }
    public string EventsPath { get; }
    public string? LastFile { get; private set; }
    public int SegmentsWritten { get; private set; }

    /// <summary>Feed decoded remote PCM (48 kHz mono) for a speaker.</summary>
    public void AddPcm(string? speakerUuid, short[] pcm, int sampleRate)
    {
        if (pcm.Length == 0) return;
        lock (_lock)
        {
            if (_buffer.Count == 0)
            {
                _segmentSpeaker = speakerUuid;
                _segmentRate = sampleRate;
                _segmentStartUtc = DateTime.UtcNow;
            }
            else if (speakerUuid != _segmentSpeaker || sampleRate != _segmentRate
                     || _buffer.Count + pcm.Length > SegmentSamples)
            {
                FlushLocked();
                _segmentSpeaker = speakerUuid;
                _segmentRate = sampleRate;
                _segmentStartUtc = DateTime.UtcNow;
            }
            _buffer.AddRange(pcm);
            if (_buffer.Count >= SegmentSamples) FlushLocked();
        }
    }

    /// <summary>
    /// A mixer speaking-state broadcast (spec §4.4): the server's VAD
    /// verdict for one participant. This is the closest
    /// machine-checkable proxy for the white voice dot — the dot is
    /// each observer's local render of exactly this data.
    /// </summary>
    public void AppendSpeaking(string speakerUuid, bool voiceActive, int? power)
    {
        var line = new JsonObject
        {
            ["ts"] = DateTime.UtcNow.ToString("o"),
            ["kind"] = "speaking",
            ["speaker_uuid"] = speakerUuid,
            ["v"] = voiceActive,
            ["p"] = power,
        };
        lock (_lock) { AppendEventLocked(line); }
    }

    public void Flush()
    {
        lock (_lock) { FlushLocked(); }
    }

    private void FlushLocked()
    {
        if (_buffer.Count == 0) return;
        System.IO.Directory.CreateDirectory(Directory);
        var stamp = _segmentStartUtc.ToString("yyyyMMdd-HHmmss-fff");
        var speakerTag = string.IsNullOrEmpty(_segmentSpeaker) ? "unknown" : _segmentSpeaker[..Math.Min(8, _segmentSpeaker.Length)];
        var name = $"heard-{stamp}-{speakerTag}.wav";
        var path = Path.Combine(Directory, name);
        WriteWav(path, _buffer, _segmentRate, channels: 1);
        LastFile = name;
        SegmentsWritten++;
        AppendEventLocked(new JsonObject
        {
            ["ts"] = _segmentStartUtc.ToString("o"),
            ["kind"] = "audio",
            ["file"] = name,
            ["speaker_uuid"] = _segmentSpeaker,
            ["sample_rate"] = _segmentRate,
            ["channels"] = 1,
            ["samples"] = _buffer.Count,
            ["duration_ms"] = _segmentRate > 0 ? _buffer.Count * 1000 / _segmentRate : 0,
        });
        _buffer.Clear();
        _segmentSpeaker = null;
    }

    private void AppendEventLocked(JsonObject line)
    {
        System.IO.Directory.CreateDirectory(Directory);
        File.AppendAllText(EventsPath, line.ToJsonString() + "\n", Encoding.UTF8);
    }

    /// <summary>Minimal RIFF/WAVE writer: PCM16, header + data.</summary>
    public static void WriteWav(string path, IReadOnlyList<short> samples, int sampleRate, int channels)
    {
        var dataBytes = samples.Count * 2;
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)channels);
        bw.Write(sampleRate);
        bw.Write(sampleRate * channels * 2);
        bw.Write((short)(channels * 2));
        bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        foreach (var s in samples) bw.Write(s);
    }
}

/// <summary>
/// A voice logger that says nothing. The vendored library's own
/// loggers can print SDP and session material at debug level; the
/// Core's secrecy law forbids that, so the voice stack runs silent
/// here. Failures surface through VoiceSupport state, shape-only.
/// </summary>
internal sealed class SilentVoiceLogger : IVoiceLogger
{
    public void Log(string message, LogLevel level, GridClient? client = null) { }
    public void Info(string message, GridClient? client = null) { }
    public void Warn(string message, GridClient? client = null) { }
    public void Debug(string message, GridClient? client = null) { }
    public void Error(string message, GridClient? client = null) { }
}

/// <summary>
/// The voice session wrapper. Real mode drives the vendored
/// LibreMetaverse.Voice.WebRTC VoiceSession (LOCAL session type,
/// per protocol spec §2.3/§3.2) over the session's existing
/// GridClient. Fixture mode (SimulatedSession) runs the same state
/// machine with no grid, no library and no audio devices.
///
/// voice_start order (spec §6): (1) SimulatorFeatures gate —
/// VoiceServerType "webrtc" or empty/absent selects WebRTC, any
/// other value selects NO voice module; (2) raw ParcelVoiceInfo
/// fetch inside this process — channel_uri emptiness decides
/// voice-allowed, channel_uri-as-UUID == RegionID decides estate
/// vs parcel, the parcel channel id is synthesised as
/// "&lt;RegionID&gt;-&lt;parcel_local_id&gt;"; (3) the WebRTC
/// session provisions and connects in the background; status
/// reports progress. Nothing in (2) ever leaves this class.
/// </summary>
public sealed class VoiceSupport
{
    private readonly GridClient? _client;
    private readonly bool _simulated;
    private readonly Action<string, JsonObject> _emit;
    private readonly object _lock = new();
    private readonly HashSet<string> _peers = new();

    private Sdl3Audio? _audio;
    private VoiceSession? _session;
    private string _state = "idle"; // idle | starting | connected | error
    private string? _lastError;
    private string? _lastSayPath;
    private string _voiceServerType = "absent"; // categorical: webrtc | absent | empty | other
    private string? _channelKind; // estate | parcel | null
    private string? _currentSpeaker;

    // Raw parcel-answer material. MEMORY ONLY — see the secrecy law
    // on HeardAudioTap's summary. Never logged, never returned.
    private string? _channelUri;
    private string? _channelCredentials;
    private string? _channelId;

    public VoiceSupport(GridClient? client, bool simulated, Action<string, JsonObject> emit)
    {
        _client = client;
        _simulated = simulated;
        _emit = emit;
        var heardDir = Environment.GetEnvironmentVariable("HEIMDALL_VOICE_HEARD_DIR");
        if (string.IsNullOrEmpty(heardDir))
            heardDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "heimdall", "voice", "heard");
        Tap = new HeardAudioTap(heardDir);
    }

    public HeardAudioTap Tap { get; }
    public bool Active { get { lock (_lock) { return _session != null || (_simulated && _state == "connected"); } } }

    /// <summary>
    /// Sanitizes an exception message for the status "error" field
    /// and the systemd journal (Console.WriteLine). The vendored
    /// voice stack's cap-POST errors can embed capability URIs
    /// (which are session secrets), long tokens, and raw response
    /// previews; none of that may reach IPC output, files, or logs.
    /// Steps, in order: (a) cut everything from "Response preview:"
    /// onward; (b) replace any http:// or https:// URL with "[cap]";
    /// (c) replace any run of 20+ alphanumeric/-_ characters with
    /// "[redacted]"; (d) cap the result at 300 chars.
    /// </summary>
    public static string SanitizeVoiceErrorMessage(string? message)
    {
        if (string.IsNullOrEmpty(message)) return string.Empty;
        var s = message;
        var cut = s.IndexOf("Response preview:", StringComparison.Ordinal);
        if (cut >= 0) s = s[..cut];
        s = Regex.Replace(s, @"https?://\S+", "[cap]");
        s = Regex.Replace(s, @"[A-Za-z0-9\-_]{20,}", "[redacted]");
        s = s.Trim();
        if (s.Length > 300) s = s[..300];
        return s;
    }

    /// <summary>Type name + sanitized message, for _lastError / IPC / journal.</summary>
    private static string DescribeVoiceError(Exception ex)
    {
        var msg = SanitizeVoiceErrorMessage(ex.Message);
        return string.IsNullOrEmpty(msg) ? ex.GetType().Name : ex.GetType().Name + ": " + msg;
    }

    public (string? failure, JsonObject result) Start()
    {
        if (_simulated)
        {
            lock (_lock)
            {
                _state = "connected";
                _voiceServerType = "webrtc";
                _channelKind = "parcel";
                _lastError = null;
            }
            return (null, StatusJson());
        }
        if (_client == null || !_client.Network.Connected) return ("not_logged_in", StatusJson());
        lock (_lock) { if (_session != null) return (null, StatusJson()); }

        var sim = _client.Network.CurrentSim;
        if (sim?.Caps == null) return ("caps_unavailable", StatusJson());

        // ---- Gate (spec §1.2): SimulatorFeatures.VoiceServerType ----
        string? rawType = null;
        try { rawType = sim.Features?.Get("VoiceServerType")?.AsString(); } catch { }
        var category = rawType == null ? "absent" : rawType.Length == 0 ? "empty" : rawType == "webrtc" ? "webrtc" : "other";
        lock (_lock) { _voiceServerType = category; }
        if (category == "other")
        {
            lock (_lock) { _lastError = "voice_server_type_unsupported"; }
            return ("voice_server_type_unsupported", StatusJson());
        }

        // ---- Raw parcel voice answer (spec §2): values stay here ----
        var fetchError = FetchParcelVoiceInfoRaw(sim);
        if (fetchError != null) return (fetchError, StatusJson());
        if (string.IsNullOrEmpty(_channelUri))
        {
            lock (_lock) { _lastError = "voice_not_available_on_parcel"; }
            return ("voice_not_available_on_parcel", StatusJson());
        }

        // ---- Build the WebRTC session (LOCAL, spec §2.3) ----
        try
        {
            var logger = new SilentVoiceLogger();
            var audio = new Sdl3Audio(logger);
            var session = new VoiceSession(audio, VoiceSession.ESessionType.LOCAL, _client, logger);
            // Deliberately NOT setting session.ChannelId /
            // ChannelCredentials: for a spatial (LOCAL) session the
            // viewer never forwards channel material (spec §2.2 —
            // "we don't really have credentials for a spatial
            // channel"), and the vendored SendCloseSessionRequest
            // would otherwise add channel+credentials to the logout
            // POST, diverging from Linden's exact logout body. The
            // synthesised channel id stays in _channelId (this
            // class's bookkeeping only).
            WireSession(session, audio);
            lock (_lock)
            {
                _audio = audio;
                _session = session;
                _state = "starting";
                _lastError = null;
            }
            _ = Task.Run(async () =>
            {
                try
                {
                    await session.StartAsync().ConfigureAwait(false);
                    var ok = await session.RequestProvision().ConfigureAwait(false);
                    if (!ok)
                    {
                        lock (_lock) { _state = "error"; _lastError = "provision_failed"; }
                        _emit("VoiceError", new JsonObject { ["error"] = "provision_failed" });
                    }
                }
                catch (Exception ex)
                {
                    // Sanitized message only: the raw message could
                    // carry cap URLs / tokens / response previews.
                    var described = DescribeVoiceError(ex);
                    Console.WriteLine($"[voice] start failed: {described}");
                    lock (_lock) { _state = "error"; _lastError = described; }
                    _emit("VoiceError", new JsonObject { ["error"] = described });
                }
            });
        }
        catch (Exception ex)
        {
            var described = DescribeVoiceError(ex);
            Console.WriteLine($"[voice] start failed: {described}");
            lock (_lock) { _state = "error"; _lastError = described; }
            return (described, StatusJson());
        }
        return (null, StatusJson());
    }

    /// <summary>
    /// The ParcelVoiceInfoRequest POST, raw — the same empty-LLSD
    /// probe VoiceInfo makes, but this path KEEPS the values, in
    /// this object's private fields only (spec §2.1/§2.2). Returns
    /// a seam error string or null.
    /// </summary>
    private string? FetchParcelVoiceInfoRaw(Simulator sim)
    {
        Uri? voiceUri = null;
        try { voiceUri = sim.Caps.CapabilityURI("ParcelVoiceInfoRequest"); } catch { }
        if (voiceUri == null) return "cap_not_granted";
        try
        {
            var http = new HttpCapsClient(new HttpClientHandler());
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var body = OSDParser.SerializeLLSDXmlBytes(new OSD());
            var (_, bytes) = http.PostAsync(voiceUri, "application/llsd+xml", body,
                cts.Token, null, null).GetAwaiter().GetResult();
            if (bytes is not { Length: > 0 }) return "no_answer_from_simulator";
            var answer = OSDParser.DeserializeLLSDXml(bytes);
            if (answer is not OSDMap map) return "no_answer_from_simulator";

            string? channelUri = null;
            string? credentials = null;
            if (map.TryGetValue("voice_credentials", out var credOsd) && credOsd is OSDMap credMap)
            {
                if (credMap.TryGetValue("channel_uri", out var cu)) channelUri = cu.AsString();
                if (credMap.TryGetValue("channel_credentials", out var cc)) credentials = cc.AsString();
            }
            if (channelUri == null && map.TryGetValue("channel_uri", out var topCu))
                channelUri = topCu.AsString();
            var parcelLocalId = map.TryGetValue("parcel_local_id", out var pl) ? pl.AsInteger() : -1;

            _channelUri = channelUri;
            _channelCredentials = credentials;
            // Estate iff channel_uri parses as the region's own UUID
            // (spec §2.2); otherwise a parcel session whose channel id
            // is synthesised (spec §2.3). The live parcel's LocalID is
            // preferred over the answer's copy when they disagree.
            var isEstate = channelUri != null && UUID.TryParse(channelUri, out var cuUuid) && cuUuid == sim.ID;
            lock (_lock) { _channelKind = isEstate ? "estate" : "parcel"; }
            if (isEstate) _channelId = "Estate";
            else
            {
                var localId = parcelLocalId;
                try { var p = _client!.Parcels.CurrentParcel; if (p != null) localId = p.LocalID; } catch { }
                _channelId = sim.ID + "-" + localId;
            }
            return null;
        }
        catch (Exception ex)
        {
            var described = DescribeVoiceError(ex);
            Console.WriteLine($"[voice] parcel voice fetch failed: {described}");
            return described;
        }
    }

    private void WireSession(VoiceSession session, Sdl3Audio audio)
    {
        session.OnPeerJoined += id =>
        {
            lock (_lock) { _peers.Add(id.ToString()); }
            _emit("VoicePeerJoined", new JsonObject { ["peer_uuid"] = id.ToString() });
        };
        session.OnPeerLeft += id =>
        {
            lock (_lock) { _peers.Remove(id.ToString()); }
            _emit("VoicePeerLeft", new JsonObject { ["peer_uuid"] = id.ToString() });
        };
        session.OnPeerAudioUpdated += (id, state) =>
        {
            // Mixer VAD broadcast (spec §4.4): record every verdict to
            // the heard JSONL and surface it as an event. The vendored
            // PeerManager reads "v" into VoiceActive and "p" into
            // Power, independently (Worker H fix: "V" is the server
            // version string, not voice activity). EMISSION CHOICE
            // (Worker H): NO de-duplication and NO change-gating here
            // or in PeerManager -- PeerManager invokes this handler
            // once per participant per mixer batch (~100 ms), and
            // every invocation appends a heard-events line, including
            // power-only changes (null -> int). A missing line during
            // a say window therefore means no batch arrived (see the
            // SLData shape tap), not a swallowed update. Note spec
            // S4.5: the mixer broadcasts a speaker's VAD to OTHER
            // clients; self-observation may legitimately never show
            // v:true for our own UUID.
            Tap.AppendSpeaking(id.ToString(), state.VoiceActive ?? false, state.Power);
            if (state.VoiceActive == true) lock (_lock) { _currentSpeaker = id.ToString(); }
            _emit("VoicePeerSpeaking", new JsonObject
            {
                ["peer_uuid"] = id.ToString(),
                ["v"] = state.VoiceActive ?? false,
                ["p"] = state.Power,
            });
        };
        session.OnPeerConnectionReady += () =>
        {
            lock (_lock) { _state = "connected"; }
            _emit("VoiceConnectionReady", new JsonObject { ["channel_kind"] = _channelKind });
        };
        session.OnPeerConnectionClosed += () =>
        {
            lock (_lock) { if (_state == "connected") _state = "idle"; }
            _emit("VoiceConnectionClosed", new JsonObject());
        };
        // The PCM tap: remote participants' decoded audio spools to
        // WAV segments (the STT feed) in addition to the SDL sink.
        // SSRCs are not avatar UUIDs, so attribution uses the most
        // recent VAD-active speaker from the roster broadcasts.
        audio.OnRemoteAudioPcm += (_, pcm, rate) =>
        {
            string? speaker;
            lock (_lock) { speaker = _currentSpeaker; }
            Tap.AddPcm(speaker, pcm, rate);
        };
    }

    public JsonObject Stop()
    {
        VoiceSession? session;
        Sdl3Audio? audio;
        lock (_lock)
        {
            session = _session;
            audio = _audio;
            _session = null;
            _audio = null;
            _state = "idle";
            _peers.Clear();
            _currentSpeaker = null;
            _channelUri = null;
            _channelCredentials = null;
            _channelId = null;
            _channelKind = null;
        }
        Tap.Flush();
        if (session != null)
        {
            // CloseSession sends the spec §5.2 logout POST
            // ({logout:true, viewer_session, voice_server_type}) and
            // closes the PeerConnection; fire-and-forget so the IPC
            // reply never waits on the simulator.
            _ = Task.Run(async () =>
            {
                try { await session.CloseSession().ConfigureAwait(false); } catch { }
                try { session.Dispose(); } catch { }
                try { audio?.Dispose(); } catch { }
            });
        }
        else
        {
            try { audio?.Dispose(); } catch { }
        }
        return StatusJson();
    }

    public (string? failure, JsonObject result) Say(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return ("path_required", StatusJson());
        if (!Active) return ("voice_not_started", StatusJson());
        if (!File.Exists(path)) return ("audio_file_not_found", StatusJson());
        lock (_lock) { _lastSayPath = path; }
        if (_simulated)
        {
            _emit("VoiceSay", new JsonObject { ["path"] = path });
            return (null, StatusJson());
        }
        Sdl3Audio? audio;
        lock (_lock) { audio = _audio; }
        if (audio == null) return ("voice_not_started", StatusJson());
        try
        {
            // Sdl3Audio.StartFilePlayback decodes a TRUE WAV file
            // (RIFF, 16-bit PCM — verified in the vendored source)
            // and emits encoded Opus samples onto the peer
            // connection: the file becomes her microphone. The old
            // voice-outbox MP3-in-WAV renders will NOT play through
            // this path; TTS must render real WAV (worker D's leg).
            audio.StartFilePlayback(path);
        }
        catch (Exception ex)
        {
            var described = DescribeVoiceError(ex);
            Console.WriteLine($"[voice] say failed: {described}");
            return (described, StatusJson());
        }
        return (null, StatusJson());
    }

    /// <summary>
    /// HB-4 Worker H: voice_diag snapshot. On-demand only (never in
    /// status polling): peer/ICE/data-channel states plus REAL RTP
    /// counters from the live peer's RTCP session (SIPSorcery
    /// 8.0.23 exposes no GetStats; these are the counters its sender
    /// reports are built from), the SendAudio seam counters, and the
    /// file-playback frame counter. Counters are null when there is
    /// no live peer/audio stream -- never placeholders. Shape-only:
    /// no SDP, no session handle, no credentials.
    /// </summary>
    public JsonObject DiagJson()
    {
        VoiceSession? session; Sdl3Audio? audio; string state; string? lastSay;
        lock (_lock) { session = _session; audio = _audio; state = _state; lastSay = _lastSayPath; }
        var o = new JsonObject
        {
            ["state"] = state,
            ["simulated"] = _simulated,
            ["pc_state"] = null,
            ["ice_state"] = null,
            ["data_channel_state"] = null,
            ["data_channel_label"] = null,
            ["rtp_out_packets"] = null,
            ["rtp_out_bytes"] = null,
            ["rtp_in_packets"] = null,
            ["rtp_in_bytes"] = null,
            ["send_audio_calls"] = null,
            ["send_audio_bytes"] = null,
            ["file_playback_frames_sent"] = audio?.FilePlaybackFramesSent,
            ["file_playback_active"] = audio?.FilePlaybackActive ?? false,
            ["recording_active"] = audio?.RecordingActive ?? false,
            ["playback_active"] = audio?.PlaybackActive ?? false,
            ["mic_muted"] = audio != null ? audio.MicMute : (bool?)null,
            ["last_say_path"] = lastSay,
        };
        if (session != null)
        {
            var d = session.GetVoiceDiag();
            o["pc_state"] = d.PcState;
            o["ice_state"] = d.IceState;
            o["data_channel_state"] = d.DcState;
            o["data_channel_label"] = d.DcLabel;
            o["rtp_out_packets"] = d.RtpOutPackets;
            o["rtp_out_bytes"] = d.RtpOutBytes;
            o["rtp_in_packets"] = d.RtpInPackets;
            o["rtp_in_bytes"] = d.RtpInBytes;
            o["send_audio_calls"] = d.SendAudioCalls;
            o["send_audio_bytes"] = d.SendAudioBytes;
        }
        return o;
    }

    /// <summary>Shape-only voice state for status/IPC. See the
    /// secrecy law: no channel URI, no credentials, no session
    /// handle, no SDP — ever.</summary>
    public JsonObject StatusJson()
    {
        lock (_lock)
        {
            var peers = new JsonArray();
            foreach (var p in _peers) peers.Add(p);
            return new JsonObject
            {
                ["active"] = _session != null || (_simulated && _state == "connected"),
                ["state"] = _state,
                ["connected"] = _session?.Connected ?? (_simulated && _state == "connected"),
                ["simulated"] = _simulated,
                ["voice_server_type"] = _voiceServerType,
                ["channel_kind"] = _channelKind,
                ["peers"] = peers,
                ["peer_count"] = _peers.Count,
                ["heard_dir"] = Tap.Directory,
                ["heard_last_file"] = Tap.LastFile,
                ["heard_segments"] = Tap.SegmentsWritten,
                ["last_say_path"] = _lastSayPath,
                ["error"] = _lastError,
            };
        }
    }
}
