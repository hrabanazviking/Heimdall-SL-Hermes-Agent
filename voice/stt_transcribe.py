#!/usr/bin/env python3
"""HB-4 STT wrapper: transcribe one audio file, print JSON to stdout.
Usage: stt-venv/bin/python stt_transcribe.py <audio-file> [--model base]
Output: {"text": str, "language": str, "duration_s": float, "segments": [{"start": float, "end": float, "text": str}]}
Env overrides: HB4_STT_MODEL (default base), HB4_STT_DEVICE (default cpu), HB4_STT_COMPUTE (default int8).
Audio is decoded with system ffmpeg to 16kHz mono float32 and passed as a numpy array,
which avoids the PyAV version incompatibility in faster-whisper 1.2.1 (av>=15 removed metadata_errors).
Heard speech arrives as WAV segments in ~/heimdall/voice/heard/; speaker UUID stamping is the bridge's job.
"""
import json, os, subprocess, sys
import numpy as np
from faster_whisper import WhisperModel
def decode(path):
    p = subprocess.run(["ffmpeg","-v","error","-i",path,"-f","f32le","-ac","1","-ar","16000","-"], capture_output=True)
    if p.returncode != 0:
        raise RuntimeError("ffmpeg decode failed: " + p.stderr.decode(errors="replace")[:500])
    return np.frombuffer(p.stdout, dtype=np.float32)
def main():
    if len(sys.argv) < 2:
        print(json.dumps({"error": "usage: stt_transcribe.py <audio-file>"})); return 2
    path = sys.argv[1]
    model_name = os.environ.get("HB4_STT_MODEL", "base")
    if "--model" in sys.argv:
        model_name = sys.argv[sys.argv.index("--model")+1]
    model = WhisperModel(model_name, device=os.environ.get("HB4_STT_DEVICE", "cpu"), compute_type=os.environ.get("HB4_STT_COMPUTE", "int8"))
    segments, info = model.transcribe(decode(path))
    segs = [{"start": round(s.start,3), "end": round(s.end,3), "text": s.text.strip()} for s in segments]
    print(json.dumps({"text": " ".join(s["text"] for s in segs).strip(), "language": info.language, "duration_s": round(float(info.duration),3), "segments": segs}, ensure_ascii=False))
    return 0
if __name__ == "__main__":
    sys.exit(main())
