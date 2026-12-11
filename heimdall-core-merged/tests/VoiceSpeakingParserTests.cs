using LitJson;
using LibreMetaverse.Voice.WebRTC;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>HB-4 Worker H: mixer speaking-state parser + SLData shape tap.</summary>
public sealed class VoiceSpeakingParserTests
{
    [Fact]
    public void BatchEntryWithBothVoiceAndPowerYieldsBoth()
    {
        var root = JsonMapper.ToObject("{\"239d887d-9945-42cc-8490-5da967f291be\":{\"v\":true,\"p\":87}}");
        var entry = root["239d887d-9945-42cc-8490-5da967f291be"];
        var state = PeerManager.ParsePeerAudioState(entry);
        Assert.True(state.VoiceActive);
        Assert.Equal(87, state.Power);
    }

    [Fact]
    public void ServerVersionKeyDoesNotBlockVoiceOrPower()
    {
        // Spec S4.4: "V" is the voice-server version string on the self
        // entry; it must not shadow the real "v"/"p" verdict.
        var root = JsonMapper.ToObject("{\"239d887d-9945-42cc-8490-5da967f291be\":{\"V\":\"1.2.3\",\"v\":true,\"p\":87}}");
        var state = PeerManager.ParsePeerAudioState(root["239d887d-9945-42cc-8490-5da967f291be"]);
        Assert.True(state.VoiceActive);
        Assert.Equal(87, state.Power);
    }

    [Fact]
    public void VersionOnlyEntryYieldsNoSpeakingVerdict()
    {
        var root = JsonMapper.ToObject("{\"239d887d-9945-42cc-8490-5da967f291be\":{\"V\":\"1.2.3\",\"j\":{\"p\":true}}}");
        var state = PeerManager.ParsePeerAudioState(root["239d887d-9945-42cc-8490-5da967f291be"]);
        Assert.Null(state.VoiceActive);
        Assert.Null(state.Power);
    }

    [Fact]
    public void SlDataShapeTapLabelsSelfAndOtherAndTypesOnly()
    {
        const string self = "239d887d-9945-42cc-8490-5da967f291be";
        const string other = "11111111-2222-3333-4444-555555555555";
        var msg = "{\"" + self + "\":{\"v\":true,\"p\":87},\"" + other + "\":{\"v\":false,\"p\":null}}";
        var line = VoiceDiagnostics.BuildSlDataShape(msg, self);
        Assert.DoesNotContain(self, line);
        Assert.DoesNotContain(other, line);
        Assert.Contains("self:{v:bool,p:int}", line);
        Assert.Contains("other:{v:bool,p:null}", line);
        Assert.DoesNotContain("87", line);
    }
}
