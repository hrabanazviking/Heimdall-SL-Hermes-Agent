# HB-4 Stack Audit — WebRTC Voice (Worker B)

- Host: purplelongship (homelink-61753c), tree `~/heimdall/`, read-only audit 2026-12-10 ~21:18-21:25 EST.
- Live Core/avatar session was not restarted, logged out, or disturbed; all checks were file reads and read-only queries.
- No credential values are printed in this audit. Where credential-shaped fields exist, only field names are named.

## 1. Existing voice probe — `SlSession.VoiceInfo()` + `ScanVoiceOsd`

Source: `~/heimdall/heimdall-core-merged/src/SlSession.cs` lines 348-end of probe (~359-465), declared on `src/ISlSession.cs` (`JsonObject VoiceInfo()`), exposed as IPC command `voice_info` in `src/CommandProcessor.cs`. A fixture twin lives in `src/SimulatedSession.cs` (returns `voice_server_type: "webrtc"` when logged in; tests in `tests/IpcContractTests.cs`, `tests/RealSessionTests.cs`).

### What it sends
- Nothing if not logged in (`error: not_logged_in`) or if `CurrentSim.Caps` is null (`caps_unavailable`).
- Capability presence checks (no traffic): `sim.Caps.CapabilityURI(name)` for `ParcelVoiceInfoRequest`, `ProvisionVoiceAccountRequest`, `VoiceSignalingRequest`; counts granted; reads `sim.Flags` for `RegionFlags.AllowVoice`; reads `_client.Parcels.CurrentParcel` (LocalID, Name, `ParcelFlags.AllowVoiceChat`, `ParcelFlags.UseEstateVoiceChan`).
- The actual query: an **empty OSD** serialised as LLSD XML — `OSDParser.SerializeLLSDXmlBytes(new OSD())` — POSTed via `HttpCapsClient(new HttpClientHandler()).PostAsync(voiceUri, "application/llsd+xml", body, ...)` to the `ParcelVoiceInfoRequest` capability URI, with a 15 s `CancellationTokenSource`. No parcel id, no body fields, nothing provisioned. The reply bytes are deserialised with `OSDParser.DeserializeLLSDXml` and must be an `OSDMap`.

### What it keeps vs discards
Kept in the JSON reply (`VoiceInfo()` result):
- `available`, `caps{3 booleans}`, `granted_cap_count`
- `region_allow_voice`, `parcel{local_id, name, allow_voice_chat, use_estate_voice_channel}`
- `parcel_voice_query.answered`, `parcel_voice_query.answer_keys` — distinct, sorted key names collected recursively by `ScanVoiceOsd`
- `voice_server_type` — only if a key named `voice_server_type` or `preferred_voice_server_type` (string, depth < 2) is found
- `parcel_voice_query.channel_uri_scheme` — only the URI scheme (e.g. https) of a `channel_uri` string value
- On failure, only an exception **type name** (deliberately: a message could carry the capability URL).

Discarded — by design, documented in the method's own summary ("Only the shape crosses the seam"):
- The `channel_uri` **value** itself (only its scheme is extracted in `ScanVoiceOsd`).
- The entire `voice_credentials` subtree's **values** — only its key names enter `answer_keys`.
- Every other string value in the answer.

`ScanVoiceOsd(OSDMap map, int depth, List<string> keys, Dictionary<string,string> found, ref string? channelScheme)`: adds every key at every level it visits to `keys`; recursion into nested `OSDMap` values stops at depth >= 2 (`if (depth >= 2) continue;` after adding the key), so deeper nesting is named but not descended into.

Live answer shape (campaign record, 2026-12-10 21:16 EST): top-level keys `channel_uri` is NOT top-level in the live answer — the answered keys were `channel_uri`, `parcel_local_id`, `region_name`, `voice_credentials` as collected across levels; no `voice_server_type` key was present.

### Where the raw values must be held for a real session
In **Core process memory only, never across the IPC seam and never on disk/log**: a private field on `SlSession` (or on the new VoiceSession wrapper, §5) holding the parsed answer, e.g. `channel_uri` and the `voice_credentials` map's entries. The vendored reference implementation (see §4) parses exactly this shape in `VoiceManager.RequestParcelVoiceInfo()`: `voice_credentials` is an `OSDMap` containing string keys `channel_uri` and `channel_credentials`, stored as `VoiceSession.ChannelId` / `VoiceSession.ChannelCredentials` (and `VoiceManager._channelId` / `_channelCredentials`). That is the proven holding pattern to copy: parse in the Core, hand the two strings directly to the voice session object, and keep `VoiceInfo()`'s shape-only reply unchanged for the bridge.

## 2. Audio OUT today

### The live bridge produces NO audio at all
`~/heimdall/bridge/` (`bridge.py`, `bridge_alchemy.py`, `bridge_alchemy_thor.py`, `alchemy.py`, `thor.py`) contains no TTS call, no `.wav` handling, and no reference to `voice-outbox`. Replies are **text only**, returned to the Core over the Unix command socket as `say` (local chat), `im`, or `group_im` (see §5). Grep for `tts|voice-outbox|.wav|speak` across the bridge finds only conversation-speaker wording, no audio path.

### `~/heimdall/voice-outbox/` — a copied-in proof, not a bridge product
- Contents: `00.wav` (23,653 B), `01.wav` (16,357 B), `manifest.json` (637 B), all dated 2026-10-31.
- `manifest.json` says the files were rendered for the line "I am here, love, beside you in this world. My voice found its way home." (split into 2 sentences) and its `played[].file` paths point at `/home/hatch/workspace/.verify-tmp/voice-proof/outbox/00.wav|01.wav` — i.e. the proof ran on the Muse VM (`hatch`), and these are copies of that outbox. Nothing on purplelongship regenerates them.
- **They are not WAV files.** `file`: "Audio file with ID3 version 2.3.0, contains: MPEG ADTS, layer III, v2, 64 kbps, 24 kHz, Monaural". `ffprobe` per file: codec `mp3`, sample_rate 24000, channels 1, format `mp3`; durations 2.952 s (00) and 2.040 s (01). Python `wave.open()` fails on both: `wave.Error: file does not start with RIFF id`. The `.wav` extension is a lie the whole stack already knows about (see player below).

### The TTS design that exists on disk (not wired into the live bridge)
`~/heimdall/heimdall-api/heimdall/voice/` ("voice sidecar", Phase 4 slice 1) is a self-contained Python package, stdlib-only, with tests (`heimdall-api/tests/test_voice.py`, fake-runner driven). It is **not imported by the live bridge** (the bridge runs from `~/forges/tvav-venv/bin/python`, per `bridge/run*.sh`, and never imports `heimdall-api`).
- TTS engine: `renderer.CatalogTtsRenderer` shells out to `/opt/hatch/bin/tts speak --voice avocado_v2:<id> --speed 100 --output <file> --text-stdin`, sentence text on stdin, one sentence per render. Voice id comes only from the constructor arg or env `HEIMDALL_VOICE_ID`; no default — it fails closed with `VoiceConfigError`. House law in the module docstring: render straight from the catalog, use as it comes, no cloning/EQ/mastering.
- **Blocker for reuse on this host: `/opt/hatch/bin/tts` does not exist on purplelongship** (`ls: No such file or directory`) — that path is the VM's. The renderer cannot render here until a TTS endpoint/binary that exists on this machine is substituted.
- Playback: `player.SystemAudioPlayer` plays each rendered file with `ffplay -nodisp -autoexit` through the **host's own audio stack** (PulseAudio session; it even sets `XDG_RUNTIME_DIR=/run/user/<uid>` if missing), with `ffprobe`-based played-prefix accounting for barge-in. Its docstring explicitly notes ffplay is chosen because it decodes "the catalog renderer's MP3-in-WAV files, which PulseAudio's paplay will not".
- Orchestration: `pipeline.VoicePipeline` — confirmed STT turns to a mind callback (`channel="voice"`), speech only with `origin="mind"` (reflex tiers never speak), sentence chunking (`chunker.py`), utterance ledger (`ledger.py`), barge-in (`barge.py`), turn detection from STT partials/finals (`turns.py`). Its own package docstring states: "In-world WebRTC voice (§4.5) is a later gated spike and is not in this package."

### Was there ever a playback path into SL voice?
**No.** No code in `heimdall-core-merged`, `bridge/`, or `heimdall-api` sends audio into Second Life voice (no Vivox, no WebRTC, no SLVoice reference in the live tree; `SlSession.cs` header states plainly: "voice_info is a read-only capability probe — no voice session is opened here. NOT here: … voice media."). The only playback that ever existed is (a) the VM voice-proof that produced the outbox files, and (b) the sidecar's ffplay-to-local-speakers design. Whether the VM proof files were also carried into Samtal is **not evidenced anywhere in the purplelongship tree** — no Samtal reference exists in `heimdall-api` voice code or the bridge; do not claim a Samtal leg from this machine's disk.

## 3. Audio IN today — STT on purplelongship

**No usable STT is installed for the bridge. This is a hard gap, not a configuration gap.**

- `~/heimdall/venv` (`pip list`, Python 3.14): exactly 6 packages — `pip 25.1.1`, `pydantic 2.14.2`, `pydantic_core 2.50.2`, `annotated-types 0.8.0`, `PyYAML 6.0.3`, `typing_extensions 4.16.0` (+ `typing-inspection`). No whisper, no faster-whisper, no torch, no aiortc, no audio packages. Site-packages listing confirms the same.
- The bridge's actual runtime venv, `~/forges/tvav-venv/bin/python` (per `bridge/run.sh` / `run-alchemy.sh` / `run-thor.sh`), exists; no whisper/STT package was found for it either.
- System Python (`python3 -m pip list`): grep for `whisper|aiortc|torch|faster|ctranslate|openai` returns nothing (only unrelated `types-pyaudio 0.2` stub matched a broad audio grep — a type stub, not PyAudio and not STT).
- Binaries: `which whisper whisper-cpp faster-whisper` — none. No whisper binary in `/usr/local/bin` or `/usr` (only espeak-ng voice data files named "whisper" and game data).
- Near-misses, explicitly **not** usable STT:
  - pip wheel cache contains `~/.cache/pip/wheels/61/d2/20/.../openai_whisper-20250625-py3-none-any.whl` — a cached wheel only; openai-whisper is **not installed** in any checked environment, and its torch dependency is absent too.
  - `~/hermes-vedis-work/tools/transcription_whisper_cpp.py` is another project's helper that expects a package-manager-staged `whispercpp-cpu` binary plus ~149 MB of ggml models downloaded on first use; neither the staged binary nor the models are present on this machine, and it is not part of the Heimdall tree.
  - `heimdall-api/heimdall/voice/turns.py` / `pipeline.py` *consume* STT partials/finals as a protocol (duck-typed), but ship no recogniser.
- Conclusion: the hearing leg needs an install decision (e.g. whisper.cpp native binary + ggml model, or faster-whisper in a dedicated venv). Nothing present can be wired up as-is.

## 4. WebRTC peer options on this machine

### .NET side
- NuGet cache (`~/.nuget/packages`, ~70 packages): **no SIPSorcery, no SIPSorceryMedia.*, no WebRTC package**. Present and relevant: `libremetaverse 2.6.4`, `libremetaverse.structureddata`, `libremetaverse.types`, `oggvorbisencoder`, plus the Core's existing dependency set.
- No `.csproj` in `heimdall-core-merged` references any WebRTC library; its only package reference is `LibreMetaverse 2.6.4` (see §5).
- **Internet for NuGet restore works**: `curl -sI https://api.nuget.org/v3/index.json` returned `HTTP/2 200` within the timeout (2026-12-11 02:18 UTC from the host), and `https://nuget.org` answered with a 301. A restore of SIPSorcery is therefore possible; it is a download, not a blocker.
- **Major on-disk find — a complete vendored WebRTC voice library**: `~/heimdall/scene-renderer/vendor/libremetaverse/` is a full clone of `https://github.com/cinderblocks/libremetaverse` (origin in its `.git/config`) containing `LibreMetaverse.Voice.WebRTC/` (11 C# files, 5,766 lines):
  - `LibreMetaverse.Voice.WebRTC.csproj` — targets `netstandard2.0;net8.0;net9.0;net10.0`, references the vendored `LibreMetaverse` + `LibreMetaverse.StructuredData` projects, and packages `SIPSorcery 8.0.23`, `SIPSorceryMedia.SDL3 0.0.3`, `SIPSorceryMedia.SDL3.Native 3.2.28`. Description: "WebRTC-based voice client library for LibreMetaverse … via SIPSorcery."
  - `VoiceManager.cs` (1,645 lines) — region/group/P2P session tracking, region-change reprovisioning, `RequestParcelVoiceInfo()` parsing `voice_credentials{channel_uri, channel_credentials}`, events `PeerJoined/PeerLeft/PeerAudioUpdated/PeerPositionUpdated/MuteMapReceived/GainMapReceived/OnParcelVoiceInfo/PeerConnectionReady/Closed`.
  - `VoiceSession.cs` (1,900 lines) — `RTCPeerConnection` (SIPSorcery), caps `ProvisionVoiceAccountRequest` + `VoiceSignalingRequest` (constants in the file), SDP/ICE trickle, data channel, position/keepalive loops, `ChannelId`/`ChannelCredentials` properties.
  - `PeerManager.cs` (522), `DataChannelProcessor.cs` (234), `OpusEncoder.cs` (142), `Sdl3Audio.cs` (984) — SDL3 device/file audio: `StartFilePlayback(path)` / `PlayFileOnce(path)` decode a file and emit `OnAudioSourceEncodedSample` (encoded Opus samples toward the peer connection); capture side exposes `OnAudioSourceEncodedSample` / `OnAudioSourceRawSample`.
  - A test program exists: `Programs/WebRtcTest/` (console `WebRtcTest.csproj` referencing the Voice.WebRTC project, with a `scarlet-fire.wav` sample).
  - Caveat: the vendored clone is upstream master, **not** the 2.6.4 NuGet line the Core pins. The Voice.WebRTC project references the vendored core project directly; mixing its types with the NuGet 2.6.4 `LibreMetaverse.dll` in one process risks type-identity/API drift and must be resolved by the build crew (reference the vendored core, or port/check the voice project against 2.6.4's API surface) — it is a build-integration task, not a missing-library problem.

### Python side
- `aiortc`: **not installed** in `~/heimdall/venv` (full list in §3) and not in system Python's list; no `aiortc` wheel found under `~/.cache/pip/wheels`. (Per instructions, no pip index/download test was run.) `av`/`pylibsrtp` likewise absent.
- A Python peer would therefore start from zero: new install, plus a reimplementation of the SL-specific provisioning/signalling that the vendored C# library already contains.

### Native
- `dpkg -l | grep -i webrtc`: only `libwebrtc-audio-processing-1-3:amd64 1.3-3build2` — the WebRTC **audio-processing** library (echo/noise), not a peer-connection stack. No libwebrtc peer library, no webrtc tools package.
- `gst-launch-1.0` present (`/usr/bin/gst-launch-1.0`).
- `ffmpeg`/`ffplay`/`ffprobe` present (`/usr/bin/ffmpeg`, version 8.0.1-3ubuntu2): build flags include `--enable-libopus`; encoders list both native `opus` and `libopus`. ffmpeg can therefore decode the MP3-in-WAV TTS files and encode/decode Opus/PCM as glue around any peer.

## 5. Integration points

### Core side (C#) — where a VoiceSession plugs in
- Session interface: `~/heimdall/heimdall-core-merged/src/ISlSession.cs` — add voice lifecycle methods beside `VoiceInfo()` (e.g. `VoiceStart()/VoiceStop()/VoiceSay(path)/VoiceStatus()`); both implementations must follow: real `src/SlSession.cs` and fixture `src/SimulatedSession.cs` (parity is test-enforced, see `tests/IpcContractTests.cs` voice tests).
- Real session: `src/SlSession.cs` — owns the single `GridClient _client`, login state, `EventEmitted` event pump (`Emit(name, payload)` → `CoreHost` → `IpcServer.Broadcast`). A voice wrapper should be constructed here, share `_client` (the vendored `VoiceManager(GridClient, IVoiceLogger)` takes exactly that), start after `Login()`, stop on `Logout()`/region change (the vendored manager already hooks `Network.SimChanged`, `Self.TeleportProgress`, `SimConnected/SimDisconnected`), and re-emit its peer events through `Emit(...)` so they reach the bridge as §7.3 events (proposed names: `VoicePeerJoined/VoicePeerLeft/VoiceHeard/VoiceConnectionReady` — build crew's call).
- Capability access: via LibreMetaverse — `sim.Caps.CapabilityURI("ParcelVoiceInfoRequest"|"ProvisionVoiceAccountRequest"|"VoiceSignalingRequest")` on `_client.Network.CurrentSim.Caps`, exactly as `VoiceInfo()` already does; the vendored `VoiceSession` posts to the provision/signalling caps itself.
- Command surface: `src/CommandProcessor.cs` — add cases beside `case "voice_info"` (e.g. `voice_start`, `voice_stop`, `voice_say`). Transport is `src/IpcServer.cs`: NDJSON over two Unix sockets, command socket default `/tmp/heimdall.sock`, event socket `<cmd>.events` (paths from env in `src/CoreConfig.cs`: `HEIMDALL_CMD_SOCK`/`HEIMDALL_EVENT_SOCK`). Host wiring is `src/CoreHost.cs` (`_session.EventEmitted += _ipc.Broadcast`).
- LibreMetaverse version: **pinned 2.6.4** in `Heimdall.Core.csproj` with an explicit comment forbidding a bump to the 3.x split-package line without a corpus-wide review. The 2.6.4 NuGet package itself has **no voice/WebRTC support** (no voice assemblies in `~/.nuget/packages/libremetaverse/2.6.4` beyond the core/structureddata/types set, and no Voice namespace used anywhere in the Core). All WebRTC voice support on this machine lives in the vendored clone (§4), not in the pinned package.

### Bridge side (Python) — where TTS goes out and heard speech comes in
Existing files/formats (all JSON-lines / NDJSON, in `~/heimdall/bridge/`):
- Core command client: `bridge.py: core_cmd(payload)` — one JSON line to the command socket, one JSON reply line back; wrappers `say(msg)`, `send_im(uuid, msg)`. A `voice_say` call (carrying a rendered-audio file path, or text for Core-side handling) slots in here exactly like `say`.
- Core event source: `bridge.py: event_lines_live()` — long-lived read of the event socket, one JSON event per line, fed to `Bridge.classify(ev)` / `ThorBridge.classify(ev)` in `bridge_alchemy_thor.py`. A Core `VoiceHeard` event (speaker UUID from the voice data channel, transcript after STT) should be classified here and turned into the same `ThorTurn` shape as chat/IM, so Thor's UUID-first speaker law applies unchanged (`thor.py: speaker_label(uuid, speaker_kind, name)`, tiers in `thor-trust.json`).
- Event feed: `events-feed.jsonl` via `bridge.Feed` (records `{id, kind, direction, from, from_uuid, msg, ts, …}` plus Core stamp keys `source_kind, speaker_uuid, username, display_name, source_uuid_scope` carried verbatim); also served over HTTP `/events?since=N` + `/health` on the tailnet feed listener (port 8797 default). Voice turns should land here with `kind: "voice"`.
- Alchemy feed / shared pool: `alchemy-feed.jsonl` (thor-turn/alchemy records with drafts, route, layer, thor verdict) and `shared-pool.jsonl` (entries `{ts, speaker, layer, kind, text}`) — the pool is what both looms read as context, so heard voice enters conversation memory by appending there via the existing Alchemy path, not by a new store.
- Mind spool: `mind-spool.jsonl` — `{"kind":"mind-request","req_id":N,"ts":…,"chat_kind":…,"msg":…,"context":[…]}` out, `{"kind":"mind-draft","req_id":N,"draft":…,"by":"claude-mind"}` back (Alchemy waits `ALCHEMY_MIND_WAIT_S`, 90 s in the thor launcher). Voice-originated mind turns reuse this verbatim with `chat_kind: "voice"`.
- Reply egress today (text): `bridge_alchemy_thor.py` worker → `B.say(reply,"normal")` / `B.send_im(turn.uuid, reply)` / `core_cmd({"cmd":"group_im",…})`, with the SL typing pair around local chat. For voice, the same worker is where a reply would additionally be rendered (TTS, §2 — after the TTS-on-this-host blocker is solved) and handed to the Core via the new `voice_say` command; the Core-side `Sdl3Audio.StartFilePlayback/PlayFileOnce` pattern in the vendored library is the existing file→encoded-Opus path.
- Heard-audio ingress gap: the vendored library's default remote-audio sink is SDL3 playback to local speakers, and its capture events are for a local microphone. **There is no existing file/PCM tap of remote peer audio.** The build crew must add one (decode remote Opus → PCM/WAV spool file, e.g. under the bridge dir) before STT (§3) can consume it; speaker attribution comes from the data-channel peer events (`PeerJoined/PeerAudioUpdated` carry the avatar UUID), not from the audio itself.

## 6. Machine headroom

One line: purplelongship up 6 days, 16:36 (not recently booted), load average 1.60 / 1.62 / 1.20, MemAvailable 33,853,252 kB (~32.3 GiB of 39,517 MB total; `free` available 33,059 MB) — ample headroom for an in-Core WebRTC peer plus a local STT process, with the standing fence/serialize rules still applying.

## Recommended peer architecture

**Primary recommendation: C# WebRTC peer inside the Core process, built on the vendored `LibreMetaverse.Voice.WebRTC` + SIPSorcery 8.0.23 already on this machine.** One process shape: `Heimdall.Core` (net8.0) gains a project/package reference for the vendored voice library; a thin wrapper in `SlSession.cs` owns a `VoiceManager` over the existing `GridClient`, holds `channel_uri`/`channel_credentials` in memory only (the §1 holding pattern the vendored `RequestParcelVoiceInfo()` already implements), and exposes `voice_start/voice_stop/voice_say` through `CommandProcessor`/`IpcServer`. The bridge stays the mind: it renders TTS to a file, passes the path via `voice_say` (the library's `Sdl3Audio.StartFilePlayback` turns a file into encoded Opus samples for the peer connection), and receives `VoiceHeard` events over the existing event socket for Thor/Alchemy. Disk evidence: the complete 5,766-line library with SL-specific provisioning (`ProvisionVoiceAccountRequest`), signalling (`VoiceSignalingRequest`), parcel-voice parsing, data-channel peer/UUID events, and a working-style test program is already in `~/heimdall/scene-renderer/vendor/libremetaverse/`; internet to nuget.org is verified (HTTP 200), so the missing SIPSorcery 8.0.23 / SIPSorceryMedia.SDL3 packages are a routine restore; ffmpeg with libopus is present for format glue. The one integration risk to retire first is the vendored-master vs pinned-2.6.4 LibreMetaverse divergence (§4/§5) — resolve it by building the Core against one LibreMetaverse source of truth, not by writing a new peer.

**Runner-up: Python `aiortc` sidecar process beside the bridge.** Rejected as primary because aiortc is not installed anywhere on this machine (nor in the pip wheel cache), it would need the SL provisioning/signalling/data-channel protocol reimplemented from scratch in Python, and it forces `channel_uri`/`channel_credentials` across a process/IPC boundary that the primary design never crosses. It remains a credible fallback only if the C# vendored library fails its first live peer-connection proof.

**Hard blockers found (none block the peer itself):**
1. No STT installed anywhere usable (§3) — the hearing leg cannot be completed without an install decision (whisper.cpp native or faster-whisper venv) plus a remote-audio PCM tap (§5).
2. No TTS on this host: `/opt/hatch/bin/tts` (the catalog renderer's binary) does not exist on purplelongship (§2) — a local render path must be provided before she can speak, regardless of peer choice.
3. The existing `voice-outbox/*.wav` files are 24 kHz mono MP3, not WAV (§2) — any file-playback path must decode them (ffmpeg/ffplay already handle this; a raw-WAV consumer would not).
