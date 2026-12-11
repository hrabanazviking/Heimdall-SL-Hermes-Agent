# HB-4 Audio Plumbing — Worker D (ears + voice supply)

- Host: purplelongship (homelink-61753c), 2026-12-10 ~21:22-21:27 EST. Live Core/avatar session, bridge processes and services untouched; all work is new files under `~/heimdall/voice/` plus read-only inventory. Machine: up 6d16h+, ~32 GiB MemAvailable, 16 cores, GPU NVIDIA GeForce RTX 2060 Max-Q present (CPU int8 path proven; GPU not needed).

## Job 1 — EARS (STT): BUILT AND PROVEN

### Inventory (existing whisper assets)
- **Usable model already on disk:** Hugging Face hub cache `~/.cache/huggingface/hub/models--Systran--faster-whisper-base` is COMPLETE — `model.bin` resolves to a 139 MB blob (`~/.cache/huggingface/hub/blobs/0c/0c4d8d814973160f53608ff0aa1618a90abbce9ed632bbc54930475ba82ce973`), plus config.json/tokenizer.json/vocabulary.txt. Also cached: faster-whisper-tiny model.bin complete (73 MB blob); small/medium entries are stubs only (12K, no model). faster-distil-whisper-small.en, faster-whisper-large-v3-turbo entries also exist in the hub cache (not verified complete, not needed).
- **No STT engine was installed** in any Heimdall/bridge venv (confirms audit §3): no faster-whisper/ctranslate2 in system Python, `~/heimdall/venv`, or the bridge tvav-venv.
- Near-misses (not used): openai-whisper 20250625 + torch 2.10.0+cu128 ARE installed in other projects' venvs (`~/ai/ingest/.venv/bin/whisper`, `~/ai/ai-playground/.venv`) — foreign project environments, not a Heimdall dependency. MAX-pipeline `whisper` architecture folders under Aesir pixi envs are model code, not a ready STT service. No ggml*.bin files and no whisper.cpp binary/build anywhere in the home tree.
- Decision: dedicated venv + faster-whisper, reusing the already-cached `base` model (no model download needed).

### Installed
- Venv: `~/heimdall/voice/stt-venv` (Python 3.14.4, created with `python3 -m venv`; `~/heimdall/venv` and tvav-venv untouched). No Docker, no sudo, no service.
- Packages: faster-whisper 1.2.1, ctranslate2 4.9.2, tokenizers 0.23.3, onnxruntime 1.32.0, av 19.0.2 (present but bypassed, see bug), numpy 2.5.5, huggingface-hub 2.7.0.
- Model: `base` (Systran/faster-whisper-base, from local HF cache), device `cpu`, compute `int8`.

### Bug found and fixed
faster-whisper 1.2.1 calls `av.open(..., metadata_errors="ignore")`, which PyAV >=15 removed — first proof run failed with `TypeError: open() got an unexpected keyword argument 'metadata_errors'`. Pinning av==14.2.0 is impossible on Python 3.14 (no wheel, source build fails). Fix in the wrapper: decode audio with system ffmpeg (8.0.1) to 16 kHz mono float32 and pass a numpy array to `model.transcribe()`, bypassing PyAV entirely. This also handles the MP3-in-.wav outbox files transparently.

### Proof (real, end-to-end)
Command: `~/heimdall/voice/stt-venv/bin/python ~/heimdall/voice/stt_transcribe.py ~/heimdall/voice-outbox/00.wav`
- `00.wav` (24 kHz mono MP3, 2.952 s): transcript **"I am here, love, beside you in this world."** — exact match to `voice-outbox/manifest.json` sentence 0. Language `en`, one segment 0.0-2.8 s. Wall time 2.29 s including model load.
- `01.wav` (2.040 s): transcript **"My voice found its way home."** — exact match to manifest sentence 1. Wall time 2.29 s.

### CLI contract — `~/heimdall/voice/stt_transcribe.py`
- Call: `~/heimdall/voice/stt-venv/bin/python ~/heimdall/voice/stt_transcribe.py <audio-file> [--model <name>]`
- Stdout: one JSON object `{"text": str, "language": str, "duration_s": float, "segments": [{"start": float, "end": float, "text": str}]}`. Exit 0 on success; usage JSON + exit 2 with no argument.
- Env overrides: `HB4_STT_MODEL` (default `base`), `HB4_STT_DEVICE` (default `cpu`), `HB4_STT_COMPUTE` (default `int8`).
- Accepts any ffmpeg-decodable file (WAV, MP3-in-.wav, Opus, etc.). Heard speech will arrive as WAV segments in `~/heimdall/voice/heard/` (directory created) with a JSONL event naming the speaker UUID; this wrapper takes only the audio path — speaker stamping is the bridge's job (Thor law: identity is UUID, never name).

## Job 2 — VOICE SUPPLY (TTS): WORKING LOCAL FALLBACK (Piper) + prime road documented

### Inventory on this host (before install)
- piper-tts: ABSENT. `/usr/bin/piper` exists but is the GTK gaming-device configurator (dpkg `piper 0.8-1build1`), NOT Piper TTS — a false positive.
- espeak-ng: no binary (`/usr/bin/espeak*` absent); only `espeak-ng-data` + `libespeak-ng1` packages and the speech-dispatcher module are installed.
- festival: ABSENT. kokoro: ABSENT (no binary, no package in any checked venv).
- spd-say: PRESENT (`/usr/bin/spd-say`, speech-dispatcher 0.12.1) with only the `espeak-ng` output module — robotic fallback of last resort, not used for the proof.
- Python TTS in other venvs: `chatterbox-tts 0.1.7` in `~/runmal-chatterbox-venv` and HF-cache models for Chatterbox, XTTS-v2 and CosyVoice3 exist — foreign project environments, not wired for Heimdall and not used.
- Catalog renderer `/opt/hatch/bin/tts`: ABSENT on this host (VM-side only, confirms audit §2). ffmpeg/ffplay/ffprobe 8.0.1 present.

### Installed and proven
- Venv: `~/heimdall/voice/tts-venv` with piper-tts 1.9.0 (+ onnxruntime 1.32.0). Voice: `en_US-lessac-medium` (61 MB .onnx + .json) downloaded to `~/heimdall/voice/piper-voices/` via `python -m piper.download_voices`. No sudo, no Docker, no service.
- Render: `echo 'Hello Arrow, this is Yrsa speaking in voice at last.' | ~/heimdall/voice/tts-venv/bin/python -m piper -m ~/heimdall/voice/piper-voices/en_US-lessac-medium.onnx -f ~/heimdall/voice/tts-proof.wav` (note: `-m` must be the .onnx PATH; `-d` is output-dir, not data-dir).
- Proof file: `~/heimdall/voice/tts-proof.wav` — real RIFF WAV, PCM s16le, 22050 Hz mono, 3.17 s, 137 KB (ffprobe-verified).
- **Round-trip proof:** Job 1 STT on tts-proof.wav returned **"Hello Arrow, this is Elsa speaking in voice at last."** — every word recovered except the name `Yrsa`, heard as `Elsa` (an unfamiliar proper name rendered phonetically by the lessac voice; the sentence, greeting and meaning are intact). Wall 2.51 s.
- Verdict: Piper is an honest, working LOCAL fallback for intelligibility testing and pipeline proofs. It is NOT Yrsa's voice — quality/identity are Volmarr's gate, and the prime road below remains the production voice.

### Prime road (production voice contract, from audit §2)
Alchemy's spoken text is rendered on the Muse VM by the main agent's catalog TTS (`/opt/hatch/bin/tts speak --voice avocado_v2:<id> --speed 100 --output <file> --text-stdin`, one sentence per render, voice id from the renderer config/env, used as it comes — no cloning/EQ/mastering) and shipped as a file into `~/heimdall/voice-outbox/` for the Core's `voice_say`. Contract: one file per sentence/utterance, named sequentially (`00.wav`, `01.wav`, ... as in the existing proof + `manifest.json` with line, per-file text, bytes and sha256); format is 24 kHz mono MP3 carrying a `.wav` extension (the proven catalog output — the peer's Sdl3Audio/ffmpeg path decodes it; a raw-WAV-only consumer would not). The bridge hands the Core the file path via `voice_say`; it never renders on purplelongship for production speech.

## Files created
- `~/heimdall/voice/stt-venv/`, `~/heimdall/voice/tts-venv/`, `~/heimdall/voice/piper-voices/` (voice model), `~/heimdall/voice/stt_transcribe.py`, `~/heimdall/voice/tts-proof.wav`, `~/heimdall/voice/heard/` (empty, for bridge spool), this file. Nothing else on the host was modified; no services created.
