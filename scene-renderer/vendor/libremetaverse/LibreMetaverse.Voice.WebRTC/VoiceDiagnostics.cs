using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LitJson;

namespace LibreMetaverse.Voice.WebRTC
{
    // HB-4 Worker F (provision-failure diagnostics): two private-layer
    // capture writers. Both write ONLY non-secret material to fixed
    // files under ~/heimdall/voice/ (outside any worktree; never to be
    // committed). The error capture holds cap NAME + status + response
    // body only (no URL, no request data, no SDP, no headers). The
    // offer-structure capture holds structural facts only (no full SDP,
    // no fingerprint/ufrag/pwd values, no candidate lines, no IPs).
    public static class VoiceDiagnostics
    {
        public static string DefaultErrorPath => Path.Combine(HomeDir(), "heimdall", "voice", "last-voice-error.txt");
        public static string DefaultOfferPath => Path.Combine(HomeDir(), "heimdall", "voice", "last-offer-structure.txt");
        public static string DefaultSlDataShapesPath => Path.Combine(HomeDir(), "heimdall", "voice", "last-sldata-shapes.txt");

        // HB-4 Worker H: SLData raw-SHAPE tap. One line per inbound SLData
        // text message: timestamp + top-level keys with VALUE TYPES only,
        // expanding one nesting level for object values. Keys that parse
        // as UUIDs are replaced by "self" (== the agent's own id) or
        // "other" -- no UUID, no payload text, no numbers except the
        // type word "int" itself ever reaches the file. This settles
        // whether mixer batches keep arriving after join, and for whom.
        public static string BuildSlDataShape(string msg, string? selfUuid)
        {
            var ts = DateTime.UtcNow.ToString("o");
            JsonData? root = null;
            try { root = JsonMapper.ToObject(msg ?? string.Empty); } catch { }
            if (root == null || !root.IsObject) return ts + " <non-object>";
            var sb = new StringBuilder();
            sb.Append(ts).Append(' ');
            AppendShape(sb, root, selfUuid, 0);
            return sb.ToString();
        }

        private static string TypeName(JsonData v)
        {
            if (v == null) return "null";
            if (v.IsBoolean) return "bool";
            if (v.IsInt || v.IsLong) return "int";
            if (v.IsDouble) return "double";
            if (v.IsString) return "string";
            if (v.IsArray) return "array";
            if (v.IsObject) return "object";
            return "unknown";
        }

        private static string KeyLabel(string key, string? selfUuid)
        {
            // UUID-shaped keys are participant ids: label, never print.
            bool isUuid = Guid.TryParse(key, out _);
            if (!isUuid) return key;
            return string.Equals(key, selfUuid, StringComparison.OrdinalIgnoreCase) ? "self" : "other";
        }

        private static void AppendShape(StringBuilder sb, JsonData obj, string? selfUuid, int depth)
        {
            sb.Append('{');
            bool first = true;
            var dict = (System.Collections.IDictionary)obj;
            foreach (System.Collections.DictionaryEntry e in dict)
            {
                if (!first) sb.Append(',');
                first = false;
                var key = e.Key as string ?? string.Empty;
                sb.Append(KeyLabel(key, selfUuid)).Append(':');
                var val = obj[key];
                if (val != null && val.IsObject && depth == 0)
                    AppendShape(sb, val, selfUuid, depth + 1);
                else
                    sb.Append(TypeName(val));
            }
            sb.Append('}');
        }

        public static void AppendSlDataShape(string msg, string? selfUuid, string? path = null)
        {
            var p = path ?? DefaultSlDataShapesPath;
            var dir = Path.GetDirectoryName(p);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.AppendAllText(p, BuildSlDataShape(msg, selfUuid) + "\n");
            try { File.SetUnixFileMode(p, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
        }

        // Overwritten per session: a new voice session starts a fresh tap file.
        public static void ResetSlDataShapes(string? path = null)
        {
            WritePrivate(path ?? DefaultSlDataShapesPath, string.Empty);
        }
        private static string HomeDir() => Environment.GetEnvironmentVariable("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        public static string BuildErrorCapture(string capName, int statusCode, string? statusText, string? body)
        {
            var b = body ?? string.Empty;
            if (b.Length > 4096) b = b.Substring(0, 4096);
            var sb = new StringBuilder();
            sb.Append("cap: ").Append(capName).Append('\n');
            sb.Append("status: ").Append(statusCode).Append('\n');
            sb.Append("status_text: ").Append(statusText ?? string.Empty).Append('\n');
            sb.Append("body:\n");
            sb.Append(b);
            if (!b.EndsWith("\n")) sb.Append('\n');
            return sb.ToString();
        }

        public static void WriteErrorCapture(string capName, int statusCode, string? statusText, string? body, string? path = null)
        {
            WritePrivate(path ?? DefaultErrorPath, BuildErrorCapture(capName, statusCode, statusText, body));
        }

        // HB-4 Worker G: extended with per-section facts (a=ssrc / a=msid
        // presence, a=mid value, a=rtcp-mux presence, direction word,
        // per-section a=setup, a=ice-options presence, a=end-of-candidates
        // presence). Facts only: no ssrc/msid values are ever emitted --
        // mid numbers and direction words are the only values, per spec.
        public static string BuildOfferStructure(string sdp)
        {
            var lines = (sdp ?? string.Empty).Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            var mLines = new List<string>();
            var audioRtpmap = new List<string>();
            string? opusPayload = null;
            string? opusFmtp = null;
            bool bundle = false;
            bool fingerprint = false;
            string? setup = null;
            bool ufrag = false;
            bool pwd = false;
            var sections = new List<(string Media, Dictionary<string,int> Counts)>();
            var facts = new List<SectionFacts>();
            string? appProto = null;
            bool appSctpPort = false;
            bool appMaxMsg = false;
            bool appDcmapSLData = false;
            int cur = -1;
            string curKind = string.Empty;
            SectionFacts? curFacts = null;
            foreach (var raw in lines)
            {
                var line = raw.TrimEnd('\r');
                if (line.StartsWith("m="))
                {
                    mLines.Add(line);
                    var parts = line.Substring(2).Split(' ');
                    curKind = parts.Length > 0 ? parts[0] : string.Empty;
                    sections.Add((curKind, new Dictionary<string,int>()));
                    curFacts = new SectionFacts();
                    facts.Add(curFacts);
                    cur = sections.Count - 1;
                    if (curKind == "application" && parts.Length >= 3) appProto = parts[2];
                    continue;
                }
                if (line.StartsWith("a=group:BUNDLE")) bundle = true;
                if (line.StartsWith("a=fingerprint:")) fingerprint = true;
                if (line.StartsWith("a=setup:"))
                {
                    var v = line.Substring("a=setup:".Length).Trim();
                    if (setup == null) setup = v;
                    if (curFacts != null && curFacts.Setup == null) curFacts.Setup = v;
                }
                if (line.StartsWith("a=ice-ufrag:")) ufrag = true;
                if (line.StartsWith("a=ice-pwd:")) pwd = true;
                if (curFacts != null)
                {
                    if (line.StartsWith("a=ssrc:")) curFacts.Ssrc = true;
                    if (line.StartsWith("a=msid:") || (line.StartsWith("a=ssrc:") && line.Contains(" msid:"))) curFacts.Msid = true;
                    if (line.StartsWith("a=mid:")) curFacts.Mid = line.Substring("a=mid:".Length).Trim();
                    if (line.StartsWith("a=rtcp-mux")) curFacts.RtcpMux = true;
                    if (line.StartsWith("a=ice-options:")) curFacts.IceOptions = true;
                    if (line.StartsWith("a=end-of-candidates")) curFacts.EndOfCandidates = true;
                    if (line == "a=sendrecv" || line == "a=sendonly" || line == "a=recvonly" || line == "a=inactive")
                        curFacts.Direction = line.Substring(2);
                }
                if (line.StartsWith("a=candidate:") && cur >= 0)
                {
                    var t = "other";
                    var idx = line.IndexOf(" typ ", StringComparison.Ordinal);
                    if (idx >= 0)
                    {
                        var rest = line.Substring(idx + 5).Split(' ')[0];
                        if (rest == "host" || rest == "srflx" || rest == "relay" || rest == "prflx") t = rest;
                    }
                    var d = sections[cur].Counts;
                    d[t] = d.TryGetValue(t, out var c) ? c + 1 : 1;
                }
                if (curKind == "audio" && line.StartsWith("a=rtpmap:"))
                {
                    audioRtpmap.Add(line);
                    if (line.Contains("opus/"))
                    {
                        var sp = line.IndexOf(' ');
                        if (sp > "a=rtpmap:".Length) opusPayload = line.Substring("a=rtpmap:".Length, sp - "a=rtpmap:".Length);
                    }
                }
                if (curKind == "audio" && opusPayload != null && line.StartsWith($"a=fmtp:{opusPayload} ")) opusFmtp = line;
                if (curKind == "application")
                {
                    if (line.StartsWith("a=sctp-port:")) appSctpPort = true;
                    if (line.StartsWith("a=max-message-size:")) appMaxMsg = true;
                    if (line.StartsWith("a=dcmap:") && line.Contains("SLData")) appDcmapSLData = true;
                }
            }
            var sb = new StringBuilder();
            sb.Append("m_lines:\n");
            foreach (var m in mLines) sb.Append(m).Append('\n');
            sb.Append("group_bundle: ").Append(bundle ? "true" : "false").Append('\n');
            sb.Append("fingerprint_present: ").Append(fingerprint ? "true" : "false").Append('\n');
            sb.Append("setup: ").Append(setup ?? "(absent)").Append('\n');
            sb.Append("ice_ufrag_present: ").Append(ufrag ? "true" : "false").Append('\n');
            sb.Append("ice_pwd_present: ").Append(pwd ? "true" : "false").Append('\n');
            sb.Append("candidate_counts_by_section:\n");
            for (int i = 0; i < sections.Count; i++)
            {
                var (media, counts) = sections[i];
                int Get(string k) => counts.TryGetValue(k, out var v) ? v : 0;
                int total = 0; foreach (var kv in counts) total += kv.Value;
                sb.Append($"section {i} ({media}): host={Get("host")} srflx={Get("srflx")} relay={Get("relay")} prflx={Get("prflx")} other={Get("other")} total={total}\n");
            }
            sb.Append("section_facts:\n");
            for (int i = 0; i < facts.Count; i++)
            {
                var f = facts[i];
                sb.Append($"section {i} ({sections[i].Media}): mid={f.Mid ?? "(absent)"} ssrc_present={B(f.Ssrc)} msid_present={B(f.Msid)} rtcp_mux_present={B(f.RtcpMux)} direction={f.Direction ?? "(absent)"} setup={f.Setup ?? "(absent)"} ice_options_present={B(f.IceOptions)} end_of_candidates_present={B(f.EndOfCandidates)}\n");
            }
            sb.Append("audio_rtpmap:\n");
            foreach (var r in audioRtpmap) sb.Append(r).Append('\n');
            sb.Append("opus_fmtp: ").Append(opusFmtp ?? "(absent)").Append('\n');
            sb.Append("application_proto: ").Append(appProto ?? "(absent)").Append('\n');
            sb.Append("application_sctp_port_present: ").Append(appSctpPort ? "true" : "false").Append('\n');
            sb.Append("application_max_message_size_present: ").Append(appMaxMsg ? "true" : "false").Append('\n');
            sb.Append("application_dcmap_sldata: ").Append(appDcmapSLData ? "true" : "false").Append('\n');
            return sb.ToString();
        }

        private sealed class SectionFacts
        {
            public bool Ssrc; public bool Msid; public string? Mid; public bool RtcpMux;
            public string? Direction; public string? Setup; public bool IceOptions; public bool EndOfCandidates;
        }

        private static string B(bool v) => v ? "true" : "false";

        public static void WriteOfferStructure(string sdp, string? path = null)
        {
            WritePrivate(path ?? DefaultOfferPath, BuildOfferStructure(sdp));
        }

        private static void WritePrivate(string path, string content)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, content);
            try { File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
        }
    }
}
