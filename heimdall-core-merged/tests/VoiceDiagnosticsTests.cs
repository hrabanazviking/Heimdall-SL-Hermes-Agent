using LibreMetaverse.Voice.WebRTC;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>HB-4 Worker F: diagnostic capture writers must never leak secrets.</summary>
public sealed class VoiceDiagnosticsTests
{
    private const string FakeIp = "192.0.2.55";
    private const string FakeFingerprint = "AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99";
    private const string FakeUfrag = "fakeufragvalue123";
    private const string FakePwd = "fakepwdvalue1234567890abcdef";

    private static string SyntheticSdp() => string.Join("\r\n", new[]
    {
        "v=0",
        "o=- 1 2 IN IP4 127.0.0.1",
        "s=-",
        "t=0 0",
        "a=group:BUNDLE 0 1",
        "a=ice-ufrag:" + FakeUfrag,
        "a=ice-pwd:" + FakePwd,
        "a=fingerprint:sha-256 " + FakeFingerprint,
        "a=setup:actpass",
        "m=audio 9 UDP/TLS/RTP/SAVPF 111",
        "c=IN IP4 0.0.0.0",
        "a=rtpmap:111 opus/48000/2",
        "a=fmtp:111 minptime=10;useinbandfec=1;stereo=1;sprop-stereo=1;maxplaybackrate=48000;sprop-maxplaybackrate=48000;sprop-maxcapturerate=48000",
        "a=candidate:1 1 udp 2130706431 " + FakeIp + " 50000 typ host generation 0",
        "a=candidate:2 1 udp 1694498815 " + FakeIp + " 50001 typ srflx raddr " + FakeIp + " rport 50001 generation 0",
        "m=application 9 DTLS/SCTP 5000",
        "c=IN IP4 0.0.0.0",
        "a=sctp-port:5000",
        "a=max-message-size:262144",
        "a=dcmap:0 SLData",
    });

    [Fact]
    public void OfferStructureContainsNoSecrets()
    {
        var outText = VoiceDiagnostics.BuildOfferStructure(SyntheticSdp());
        Assert.DoesNotContain(FakeIp, outText);
        Assert.DoesNotContain(FakeFingerprint, outText);
        Assert.DoesNotContain(FakeUfrag, outText);
        Assert.DoesNotContain(FakePwd, outText);
        Assert.DoesNotContain("a=candidate:", outText);
        Assert.Contains("m=audio 9 UDP/TLS/RTP/SAVPF 111", outText);
        Assert.Contains("m=application 9 DTLS/SCTP 5000", outText);
        Assert.Contains("group_bundle: true", outText);
        Assert.Contains("fingerprint_present: true", outText);
        Assert.Contains("setup: actpass", outText);
        Assert.Contains("ice_ufrag_present: true", outText);
        Assert.Contains("ice_pwd_present: true", outText);
        Assert.Contains("host=1", outText);
        Assert.Contains("srflx=1", outText);
        Assert.Contains("relay=0", outText);
        Assert.Contains("a=rtpmap:111 opus/48000/2", outText);
        Assert.Contains("sprop-maxcapturerate=48000", outText);
        Assert.Contains("application_proto: DTLS/SCTP", outText);
        Assert.Contains("application_sctp_port_present: true", outText);
        Assert.Contains("application_max_message_size_present: true", outText);
        Assert.Contains("application_dcmap_sldata: true", outText);
    }

    [Fact]
    public void ErrorCaptureTruncatesBodyAndNamesOnlyCap()
    {
        var body = new string('x', 5000);
        var text = VoiceDiagnostics.BuildErrorCapture("ProvisionVoiceAccountRequest", 472, "", body);
        Assert.Contains("cap: ProvisionVoiceAccountRequest", text);
        Assert.Contains("status: 472", text);
        Assert.DoesNotContain("http", text.ToLowerInvariant());
        // header lines plus exactly 4096 body chars
        Assert.True(text.Length <= 4096 + 200, $"capture length {text.Length} too long");
        var path = Path.Combine(Path.GetTempPath(), "hb4-voice-error-test.txt");
        try
        {
            VoiceDiagnostics.WriteErrorCapture("ProvisionVoiceAccountRequest", 472, "", body, path);
            var written = File.ReadAllText(path);
            Assert.Contains("status: 472", written);
            if (OperatingSystem.IsLinux())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
        finally { try { File.Delete(path); } catch { } }
    }
}
