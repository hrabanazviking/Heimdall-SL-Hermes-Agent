using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Heimdall.Core;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>
/// The §7.2 IPC contract proven over real Unix sockets against the
/// simulated session — the mirror image of the Python side's FakeCore
/// tests, so both halves of the seam are pinned to the same wire.
/// </summary>
public sealed class IpcContractTests : IDisposable
{
    private readonly string _cmdPath;
    private readonly string _evtPath;
    private readonly IpcServer _server;

    public IpcContractTests()
    {
        var basePath = Path.Combine(Path.GetTempPath(), "hcore-" + Guid.NewGuid().ToString("N")[..8]);
        _cmdPath = basePath + ".sock";
        _evtPath = basePath + ".sock.events";
        var session = new SimulatedSession();
        _server = new IpcServer(_cmdPath, _evtPath, new CommandProcessor(session));
        // The same wiring Program.cs performs: session events are
        // broadcast onto the event socket.
        session.EventEmitted += _server.Broadcast;
        _server.Start();
    }

    public void Dispose() => _server.Dispose();

    private JsonObject SendCommand(JsonObject command)
    {
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Connect(new UnixDomainSocketEndPoint(_cmdPath));
        socket.ReceiveTimeout = 10000;
        using var stream = new NetworkStream(socket, ownsSocket: true);
        using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        using var reader = new StreamReader(stream, Encoding.UTF8);
        writer.WriteLine(command.ToJsonString());
        var reply = reader.ReadLine();
        Assert.NotNull(reply);
        return JsonNode.Parse(reply!)!.AsObject();
    }

    private StreamReader OpenEventStream()
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Connect(new UnixDomainSocketEndPoint(_evtPath));
        // A missed event must fail the test, never hang it.
        socket.ReceiveTimeout = 10000;
        var reader = new StreamReader(new NetworkStream(socket, ownsSocket: true), Encoding.UTF8);
        // Let the server's accept loop register this reader before
        // anything is broadcast — registration is asynchronous.
        Thread.Sleep(300);
        return reader;
    }

    [Fact]
    public void LoginThenChatRoundTripsAndEventsFlow()
    {
        using var events = OpenEventStream();

        var login = SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "login" });
        Assert.Equal("ok", login["status"]!.GetValue<string>());

        // LoginSuccess + RegionChanged were broadcast on the event socket.
        var first = JsonNode.Parse(events.ReadLine()!)!.AsObject();
        Assert.Equal("LoginSuccess", first["event"]!.GetValue<string>());
        Assert.True(first["simulated"]!.GetValue<bool>());

        var chat = SendCommand(new JsonObject
        {
            ["id"] = "2", ["cmd"] = "chat", ["msg"] = "Hello!", ["channel"] = 0,
        });
        Assert.Equal("ok", chat["status"]!.GetValue<string>());
        Assert.True(chat["result"]!["sent"]!.GetValue<bool>());

        // Drain RegionChanged, then the simulated hear-back arrives.
        string? heard = null;
        for (var i = 0; i < 3 && heard == null; i++)
        {
            var line = JsonNode.Parse(events.ReadLine()!)!.AsObject();
            if (line["event"]!.GetValue<string>() == "ChatReceived")
                heard = line["msg"]!.GetValue<string>();
        }
        Assert.Equal("Simulated reply: I heard you.", heard);
    }

    [Fact]
    public void StatusReportsTheSimulatedSession()
    {
        SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "login" });
        var status = SendCommand(new JsonObject { ["id"] = "2", ["cmd"] = "get_status" });
        Assert.Equal("ok", status["status"]!.GetValue<string>());
        Assert.True(status["result"]!["logged_in"]!.GetValue<bool>());
        Assert.True(status["result"]!["simulated"]!.GetValue<bool>());
        Assert.Equal("Simulated Region", status["result"]!["region"]!.GetValue<string>());
    }

    [Fact]
    public void ChatBeforeLoginIsAnErrorNotASilence()
    {
        var chat = SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "chat", ["msg"] = "hi" });
        Assert.Equal("error", chat["status"]!.GetValue<string>());
        Assert.Equal("not_logged_in", chat["error"]!.GetValue<string>());
    }

    [Fact]
    public void PasswordOverIpcIsRefused()
    {
        var reply = SendCommand(new JsonObject
        {
            ["id"] = "1", ["cmd"] = "login", ["password"] = "never-this-way",
        });
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("password_not_accepted_over_ipc", reply["error"]!.GetValue<string>());
    }

    [Fact]
    public void MoveToIsHonestlyNotImplemented()
    {
        var reply = SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "move_to" });
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("not_implemented_in_minimal_client", reply["error"]!.GetValue<string>());
    }

    [Fact]
    public void RlvStatusReportsTheAttachedEngine()
    {
        // The RLV slice landed: rlv_status now reports the real
        // engine (this test previously pinned the honest stub).
        var reply = SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "rlv_status" });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.Equal("rlv", reply["result"]!["engine"]!.GetValue<string>());
        Assert.StartsWith("RestrainedLove viewer v",
            reply["result"]!["version"]!.GetValue<string>());
    }

    [Fact]
    public void RlvOutfitsListsTheFixtureTree()
    {
        var reply = SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "rlv_outfits" });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        var folders = reply["result"]!["folders"]!.AsArray()
            .Select(n => n!.GetValue<string>()).ToList();
        Assert.Contains("casual", folders);
        Assert.Contains("formal/gown", folders);
    }

    [Fact]
    public void UnknownCommandIsAnError()
    {
        var reply = SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "dance" });
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("unknown_command", reply["error"]!.GetValue<string>());
    }
    [Fact]
    public void VoiceInfoFixtureAnswersWithSimulatedStamp()
    {
        SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "login" });
        var reply = SendCommand(new JsonObject { ["id"] = "2", ["cmd"] = "voice_info" });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        var result = reply["result"]!;
        Assert.True(result["available"]!.GetValue<bool>());
        Assert.True(result["simulated"]!.GetValue<bool>());
        Assert.Equal("webrtc", result["voice_server_type"]!.GetValue<string>());
        Assert.True(result["caps"]!["ParcelVoiceInfoRequest"]!.GetValue<bool>());
        Assert.True(result["caps"]!["ProvisionVoiceAccountRequest"]!.GetValue<bool>());
        Assert.True(result["caps"]!["VoiceSignalingRequest"]!.GetValue<bool>());
        Assert.True(result["parcel"]!["allow_voice_chat"]!.GetValue<bool>());
        Assert.True(result["region_allow_voice"]!.GetValue<bool>());
    }

    [Fact]
    public void VoiceInfoBeforeLoginIsHonest()
    {
        var reply = SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "voice_info" });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.False(reply["result"]!["available"]!.GetValue<bool>());
        Assert.Equal("not_logged_in", reply["result"]!["error"]!.GetValue<string>());
    }

    [Fact]
    public void WalkToMovesAndStatusReportsTheNewPosition()
    {
        SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "login" });
        var walk = SendCommand(new JsonObject
        {
            ["id"] = "2", ["cmd"] = "walk_to", ["x"] = 140.0, ["y"] = 150.0, ["z"] = 24.0,
        });
        Assert.Equal("ok", walk["status"]!.GetValue<string>());
        Assert.True(walk["result"]!["arrived"]!.GetValue<bool>());
        Assert.False(walk["result"]!["timed_out"]!.GetValue<bool>());
        var status = SendCommand(new JsonObject { ["id"] = "3", ["cmd"] = "status" });
        var pos = status["result"]!["position"]!.AsArray();
        Assert.Equal(140.0, pos[0]!.GetValue<double>());
        Assert.Equal(150.0, pos[1]!.GetValue<double>());
        Assert.Equal("idle", status["result"]!["movement_state"]!.GetValue<string>());
    }

    [Fact]
    public void WalkToBeforeLoginIsAnError()
    {
        var reply = SendCommand(new JsonObject
        {
            ["id"] = "1", ["cmd"] = "walk_to", ["x"] = 10.0, ["y"] = 10.0, ["z"] = 25.0,
        });
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("not_logged_in", reply["error"]!.GetValue<string>());
    }

    [Fact]
    public void FollowThenStopMoveRoundTrips()
    {
        SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "login" });
        var follow = SendCommand(new JsonObject
        {
            ["id"] = "2", ["cmd"] = "follow",
            ["to_uuid"] = "00000000-0000-0000-0000-0000000000b1",
        });
        Assert.Equal("ok", follow["status"]!.GetValue<string>());
        Assert.True(follow["result"]!["following"]!.GetValue<bool>());
        var status = SendCommand(new JsonObject { ["id"] = "3", ["cmd"] = "status" });
        Assert.Equal("following", status["result"]!["movement_state"]!.GetValue<string>());
        var stop = SendCommand(new JsonObject { ["id"] = "4", ["cmd"] = "stop_move" });
        Assert.Equal("ok", stop["status"]!.GetValue<string>());
        Assert.True(stop["result"]!["stopped"]!.GetValue<bool>());
        var after = SendCommand(new JsonObject { ["id"] = "5", ["cmd"] = "status" });
        Assert.Equal("idle", after["result"]!["movement_state"]!.GetValue<string>());
    }

    // ---------------- HB-4: voice commands (fixture parity) ----------------

    [Fact]
    public void VoiceStartStopRoundTripsAndStatusCarriesVoice()
    {
        SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "login" });
        var start = SendCommand(new JsonObject { ["id"] = "2", ["cmd"] = "voice_start" });
        Assert.Equal("ok", start["status"]!.GetValue<string>());
        Assert.True(start["result"]!["active"]!.GetValue<bool>());
        Assert.Equal("connected", start["result"]!["state"]!.GetValue<string>());
        Assert.True(start["result"]!["simulated"]!.GetValue<bool>());
        // Shape-only: the fixture status must never carry credential-shaped keys.
        Assert.Null(start["result"]!["channel_uri"]);
        Assert.Null(start["result"]!["voice_credentials"]);
        Assert.Null(start["result"]!["viewer_session"]);
        var status = SendCommand(new JsonObject { ["id"] = "3", ["cmd"] = "status" });
        Assert.True(status["result"]!["voice"]!["active"]!.GetValue<bool>());
        var stop = SendCommand(new JsonObject { ["id"] = "4", ["cmd"] = "voice_stop" });
        Assert.Equal("ok", stop["status"]!.GetValue<string>());
        Assert.False(stop["result"]!["active"]!.GetValue<bool>());
        Assert.Equal("idle", stop["result"]!["state"]!.GetValue<string>());
    }

    [Fact]
    public void VoiceSayPlaysAnExistingFileAndRefusesMissingOnes()
    {
        SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "login" });
        var notStarted = SendCommand(new JsonObject
        {
            ["id"] = "2", ["cmd"] = "voice_say", ["path"] = "/tmp/whatever.wav",
        });
        Assert.Equal("error", notStarted["status"]!.GetValue<string>());
        Assert.Equal("voice_not_started", notStarted["error"]!.GetValue<string>());
        SendCommand(new JsonObject { ["id"] = "3", ["cmd"] = "voice_start" });
        var missing = SendCommand(new JsonObject
        {
            ["id"] = "4", ["cmd"] = "voice_say", ["path"] = "/tmp/hb4-no-such-file.wav",
        });
        Assert.Equal("error", missing["status"]!.GetValue<string>());
        Assert.Equal("audio_file_not_found", missing["error"]!.GetValue<string>());
        var fixture = Path.Combine(Path.GetTempPath(), "hb4-voice-say-fixture.wav");
        File.WriteAllBytes(fixture, new byte[] { 0x52, 0x49, 0x46, 0x46 });
        try
        {
            var say = SendCommand(new JsonObject
            {
                ["id"] = "5", ["cmd"] = "voice_say", ["path"] = fixture,
            });
            Assert.Equal("ok", say["status"]!.GetValue<string>());
            Assert.Equal(fixture, say["result"]!["last_say_path"]!.GetValue<string>());
        }
        finally { File.Delete(fixture); }
    }

    [Fact]
    public void VoiceDiagAnswersWithShapeOnlyCounters()
    {
        SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "login" });
        SendCommand(new JsonObject { ["id"] = "2", ["cmd"] = "voice_start" });
        var diag = SendCommand(new JsonObject { ["id"] = "3", ["cmd"] = "voice_diag" });
        Assert.Equal("ok", diag["status"]!.GetValue<string>());
        var r = diag["result"]!;
        Assert.Equal("connected", r["state"]!.GetValue<string>());
        Assert.True(r["simulated"]!.GetValue<bool>());
        // No live peer in fixture mode: states/counters are honest nulls,
        // never placeholders, and no secret-shaped keys cross the seam.
        Assert.Null(r["pc_state"]);
        Assert.Null(r["rtp_out_packets"]);
        Assert.Null(r["channel_uri"]);
        Assert.Null(r["viewer_session"]);
    }

    [Fact]
    public void VoiceCommandsBeforeLoginAreErrors()
    {
        var start = SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "voice_start" });
        Assert.Equal("error", start["status"]!.GetValue<string>());
        Assert.Equal("not_logged_in", start["error"]!.GetValue<string>());
        var say = SendCommand(new JsonObject
        {
            ["id"] = "2", ["cmd"] = "voice_say", ["path"] = "/tmp/x.wav",
        });
        Assert.Equal("error", say["status"]!.GetValue<string>());
        Assert.Equal("not_logged_in", say["error"]!.GetValue<string>());
    }

    [Fact]
    public void HeardAudioTapWritesWavAndSpeakingEvents()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hb4-heard-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var tap = new HeardAudioTap(dir);
            tap.AddPcm("00000000-0000-0000-0000-0000000000b1", new short[4800], 48000);
            tap.AppendSpeaking("00000000-0000-0000-0000-0000000000b1", true, 96);
            tap.Flush();
            Assert.NotNull(tap.LastFile);
            var wav = Path.Combine(dir, tap.LastFile!);
            Assert.True(File.Exists(wav));
            // 44-byte RIFF header + 4800 samples * 2 bytes.
            Assert.Equal(44 + 4800 * 2, new FileInfo(wav).Length);
            var lines = File.ReadAllLines(tap.EventsPath);
            Assert.Equal(2, lines.Length);
            var speaking = JsonNode.Parse(lines[0])!.AsObject();
            Assert.Equal("speaking", speaking["kind"]!.GetValue<string>());
            Assert.True(speaking["v"]!.GetValue<bool>());
            Assert.Equal(96, speaking["p"]!.GetValue<int>());
            var audio = JsonNode.Parse(lines[1])!.AsObject();
            Assert.Equal("audio", audio["kind"]!.GetValue<string>());
            Assert.Equal(tap.LastFile, audio["file"]!.GetValue<string>());
            Assert.Equal(4800, audio["samples"]!.GetValue<int>());
        }
        finally
        {
            if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void FollowWithABadUuidIsAnError()
    {
        SendCommand(new JsonObject { ["id"] = "1", ["cmd"] = "login" });
        var reply = SendCommand(new JsonObject
        {
            ["id"] = "2", ["cmd"] = "follow", ["to_uuid"] = "not-a-uuid",
        });
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("invalid_uuid", reply["error"]!.GetValue<string>());
    }

}
