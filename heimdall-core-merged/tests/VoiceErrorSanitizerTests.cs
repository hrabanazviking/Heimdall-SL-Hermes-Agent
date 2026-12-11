using Heimdall.Core;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>
/// HB-4 (Worker E): the voice error sanitizer. Voice exception
/// messages from the vendored cap-POST helper can embed capability
/// URIs (session secrets), long tokens, and raw response previews;
/// the sanitized form is the ONLY form allowed into the status
/// "error" field, IPC events, files, or the systemd journal.
/// </summary>
public sealed class VoiceErrorSanitizerTests
{
    [Fact]
    public void SanitizerStripsCapUrlTokenAndPreviewTail()
    {
        const string capUrl = "https://sim.example.test/cap/ProvisionVoiceAccountRequest/9f8e7d6c5b4a";
        const string token = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"; // 36 chars
        const string previewTail = "Response preview: <llsd>secret-response-body</llsd>";
        var message = $"HTTP 500 when POSTing to {capUrl}: token={token}. {previewTail}";
        var clean = VoiceSupport.SanitizeVoiceErrorMessage(message);
        Assert.DoesNotContain(capUrl, clean);
        Assert.DoesNotContain("https://", clean);
        Assert.DoesNotContain("sim.example.test", clean);
        Assert.DoesNotContain(token, clean);
        Assert.DoesNotContain("Response preview", clean);
        Assert.DoesNotContain("secret-response-body", clean);
        Assert.Contains("[cap]", clean);
        Assert.Contains("[redacted]", clean);
        Assert.True(clean.Length <= 300, $"sanitized length {clean.Length} exceeds 300");
        // The harmless diagnostic head survives.
        Assert.Contains("HTTP 500 when POSTing to", clean);
    }
}
