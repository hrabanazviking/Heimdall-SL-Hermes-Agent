using System.Text.Json.Nodes;
using Heimdall.Core;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>
/// The REAL session, offline: no env credentials, no grid contact.
/// Status must report not_logged_in with real version facts, login
/// must fail closed WITHOUT any network login attempt (this test
/// passing at all, with no credentials configured, is the proof —
/// the login path returns before touching the network), chat-say
/// must return the contract error, and unknown commands fail closed.
/// The grid login/stand/hear/send exit test stays BLOCKED (Phase 1,
/// Secure Vault credentials unavailable) and is NOT exercised here.
/// </summary>
public sealed class RealSessionTests : IDisposable
{
    private readonly SlSession _session;
    private readonly CommandProcessor _processor;

    public RealSessionTests()
    {
        var config = new CoreConfig(
            CommandSocket: "/tmp/unused-cmd.sock",
            EventSocket: "/tmp/unused-cmd.sock.events",
            LoginUri: "https://login.agni.lindenlab.com/cgi-bin/login.cgi",
            FirstName: null, LastName: null, Password: null,
            StartLocation: "last",
            Simulated: false);
        _session = new SlSession(config);
        _processor = new CommandProcessor(_session);
    }

    public void Dispose() => _session.Dispose();

    private JsonObject Handle(string cmd, params (string, JsonNode?)[] extra)
    {
        var wire = new JsonObject { ["id"] = "t", ["cmd"] = cmd };
        foreach (var (k, v) in extra) wire[k] = v;
        return _processor.Handle(wire);
    }

    [Fact]
    public void StatusReportsNotLoggedInWithRealVersions()
    {
        foreach (var name in new[] { "status", "get_status", "ping" })
        {
            var reply = Handle(name);
            Assert.Equal("ok", reply["status"]!.GetValue<string>());
            var result = reply["result"]!;
            Assert.Equal("not_logged_in", result["state"]!.GetValue<string>());
            Assert.False(result["logged_in"]!.GetValue<bool>());
            Assert.False(result["simulated"]!.GetValue<bool>());
            Assert.False(string.IsNullOrEmpty(result["dotnet_runtime"]!.GetValue<string>()));
            Assert.False(string.IsNullOrEmpty(result["libremetaverse_version"]!.GetValue<string>()));
        }
    }

    [Fact]
    public void LoginWithoutEnvCredentialsFailsClosed()
    {
        var reply = Handle("login");
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("credentials_unavailable", reply["error"]!.GetValue<string>());
        Assert.False(_session.LoggedIn);
    }

    [Fact]
    public void SayBeforeLoginReturnsNotLoggedIn()
    {
        foreach (var name in new[] { "say", "chat" })
        {
            var reply = Handle(name, ("msg", "hello"), ("channel", 0));
            Assert.Equal("error", reply["status"]!.GetValue<string>());
            Assert.Equal("not_logged_in", reply["error"]!.GetValue<string>());
        }
    }

    [Fact]
    public void UnknownCommandFailsClosed()
    {
        var reply = Handle("definitely_not_a_command");
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("unknown_command", reply["error"]!.GetValue<string>());
    }

    [Fact]
    public void LogoutWhenNotLoggedInIsOkAndStaysLoggedOut()
    {
        var reply = Handle("logout");
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.False(_session.LoggedIn);
    }
    [Fact]
    public void VoiceInfoBeforeLoginIsHonestAndOffline()
    {
        var reply = Handle("voice_info");
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        var result = reply["result"]!;
        Assert.False(result["available"]!.GetValue<bool>());
        Assert.Equal("not_logged_in", result["error"]!.GetValue<string>());
        Assert.Null(result["voice_server_type"]);
    }

    [Fact]
    public void VoiceStartBeforeLoginIsHonestAndOffline()
    {
        // HB-4: the real session refuses voice_start before login
        // without touching the grid, and voice state is shape-only.
        var reply = Handle("voice_start");
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("not_logged_in", reply["error"]!.GetValue<string>());
        var status = Handle("status");
        var voice = status["result"]!["voice"]!;
        Assert.False(voice["active"]!.GetValue<bool>());
        Assert.False(voice["simulated"]!.GetValue<bool>());
        Assert.Null(voice["channel_uri"]);
        Assert.Null(voice["voice_credentials"]);
        Assert.Null(voice["viewer_session"]);
    }

    [Fact]
    public void VoiceStopWhenIdleIsOk()
    {
        var reply = Handle("voice_stop");
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.False(reply["result"]!["active"]!.GetValue<bool>());
    }

    [Fact]
    public void WalkToBeforeLoginReturnsNotLoggedIn()
    {
        var reply = Handle("walk_to", ("x", 10.0), ("y", 10.0), ("z", 25.0));
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("not_logged_in", reply["error"]!.GetValue<string>());
    }

    [Fact]
    public void StopMoveWhenIdleIsOk()
    {
        var reply = Handle("stop_move");
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.False(reply["result"]!["stopped"]!.GetValue<bool>());
    }

    [Fact]
    public void RlvOutfitsAnswersPromptlyOffline()
    {
        // The hang fix: even with no login and no inventory, the
        // command must answer inside the bound, from the cache
        // path, instead of blocking on the inventory walk.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var reply = Handle("rlv_outfits");
        watch.Stop();
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.NotNull(reply["result"]!["folders"]);
        Assert.False(string.IsNullOrEmpty(reply["result"]!["source"]!.GetValue<string>()));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5),
            "rlv_outfits took " + watch.Elapsed);
    }

}
