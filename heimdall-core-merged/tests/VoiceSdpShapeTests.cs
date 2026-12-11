using LibreMetaverse.Voice.WebRTC;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>HB-4 Worker G: ProcessLocalSdp must emit the Linden offer shape
/// (single Opus payload) and the extended audit must report per-section
/// facts without leaking ssrc/msid values.</summary>
public sealed class VoiceSdpShapeTests
{
    private const string LindenFmtp = "a=fmtp:111 minptime=10;useinbandfec=1;stereo=1;sprop-stereo=1;maxplaybackrate=48000;sprop-maxplaybackrate=48000;sprop-maxcapturerate=48000";

    // Synthetic SIPSorcery-style six-codec offer, shaped like the real one
    // captured in voice/last-offer-structure.txt (fake values only).
    private static string SixCodecOffer() => string.Join("\r\n", new[]
    {
        "v=0",
        "o=- 4611733055431691336 2 IN IP4 127.0.0.1",
        "s=-",
        "t=0 0",
        "a=group:BUNDLE 0 1",
        "a=ice-options:trickle",
        "m=audio 9 UDP/TLS/RTP/SAVP 111 0 8 9 18 101",
        "c=IN IP4 0.0.0.0",
        "a=rtcp:9 IN IP4 0.0.0.0",
        "a=ice-ufrag:fakeufrag",
        "a=ice-pwd:fakepwdvalue1234567890ab",
        "a=fingerprint:sha-256 AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99",
        "a=setup:actpass",
        "a=mid:0",
        "a=sendrecv",
        "a=rtcp-mux",
        "a=rtpmap:111 opus/48000/2",
        "a=fmtp:111 minptime=10;useinbandfec=1",
        "a=rtcp-fb:111 transport-cc",
        "a=rtpmap:0 PCMU/8000",
        "a=rtpmap:8 PCMA/8000",
        "a=rtpmap:9 G722/8000",
        "a=rtpmap:18 G729/8000",
        "a=fmtp:18 annexb=no",
        "a=rtpmap:101 telephone-event/8000",
        "a=fmtp:101 0-16",
        "a=rtcp-fb:101 nack",
        "a=ssrc:4242424242 cname:fakeCnameValue",
        "a=ssrc:4242424242 msid:fakeStreamId fakeTrackId",
        "a=candidate:1 1 udp 2130706431 192.0.2.55 50000 typ host generation 0",
        "a=end-of-candidates",
        "m=application 9 UDP/DTLS/SCTP webrtc-datachannel",
        "c=IN IP4 0.0.0.0",
        "a=ice-ufrag:fakeufrag",
        "a=ice-pwd:fakepwdvalue1234567890ab",
        "a=fingerprint:sha-256 AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99",
        "a=setup:actpass",
        "a=mid:1",
        "a=sctp-port:5000",
        "a=max-message-size:262144",
    });

    [Fact]
    public void ProcessedOfferCarriesSingleOpusPayload()
    {
        var outSdp = VoiceSession.ProcessLocalSdp(SixCodecOffer());
        Assert.Contains("m=audio 9 UDP/TLS/RTP/SAVP 111\r\n", outSdp);
        Assert.DoesNotContain("PCMU", outSdp);
        Assert.DoesNotContain("PCMA", outSdp);
        Assert.DoesNotContain("G722", outSdp);
        Assert.DoesNotContain("G729", outSdp);
        Assert.DoesNotContain("telephone-event", outSdp);
        Assert.DoesNotContain("a=rtpmap:0 ", outSdp);
        Assert.DoesNotContain("a=rtpmap:8 ", outSdp);
        Assert.DoesNotContain("a=rtpmap:9 ", outSdp);
        Assert.DoesNotContain("a=rtpmap:18 ", outSdp);
        Assert.DoesNotContain("a=rtpmap:101 ", outSdp);
        Assert.DoesNotContain("a=fmtp:18", outSdp);
        Assert.DoesNotContain("a=fmtp:101", outSdp);
        Assert.DoesNotContain("a=rtcp-fb:101", outSdp);
    }

    [Fact]
    public void ProcessedOfferKeepsExactOpusFmtpAndRtpmap()
    {
        var outSdp = VoiceSession.ProcessLocalSdp(SixCodecOffer());
        Assert.Contains("a=rtpmap:111 opus/48000/2", outSdp);
        Assert.Contains(LindenFmtp, outSdp);
        // opus rtcp-fb survives; ssrc/msid/mid/rtcp-mux untouched (llwebrtc passes them through)
        Assert.Contains("a=rtcp-fb:111 transport-cc", outSdp);
        Assert.Contains("a=ssrc:4242424242 cname:fakeCnameValue", outSdp);
        Assert.Contains("a=ssrc:4242424242 msid:fakeStreamId fakeTrackId", outSdp);
        Assert.Contains("a=mid:0", outSdp);
        Assert.Contains("a=rtcp-mux", outSdp);
        Assert.Contains("a=sendrecv", outSdp);
    }

    [Fact]
    public void ProcessedOfferLeavesApplicationSectionUntouched()
    {
        var input = SixCodecOffer();
        var outSdp = VoiceSession.ProcessLocalSdp(input);
        var inApp = input.Substring(input.IndexOf("m=application", StringComparison.Ordinal));
        var outApp = outSdp.Substring(outSdp.IndexOf("m=application", StringComparison.Ordinal));
        Assert.Equal(inApp, outApp);
        Assert.Contains("a=sctp-port:5000", outSdp);
        Assert.Contains("a=max-message-size:262144", outSdp);
    }

    [Fact]
    public void OfferStructureReportsPerSectionFactsWithoutValues()
    {
        var outText = VoiceDiagnostics.BuildOfferStructure(SixCodecOffer());
        Assert.Contains("section_facts:", outText);
        Assert.Contains("section 0 (audio): mid=0 ssrc_present=true msid_present=true rtcp_mux_present=true direction=sendrecv setup=actpass ice_options_present=false end_of_candidates_present=true", outText);
        Assert.Contains("section 1 (application): mid=1 ssrc_present=false msid_present=false rtcp_mux_present=false direction=(absent) setup=actpass ice_options_present=false end_of_candidates_present=false", outText);
        // ssrc / msid / cname VALUES must never appear in the audit
        Assert.DoesNotContain("4242424242", outText);
        Assert.DoesNotContain("fakeCnameValue", outText);
        Assert.DoesNotContain("fakeStreamId", outText);
        Assert.DoesNotContain("fakeTrackId", outText);
    }
}
