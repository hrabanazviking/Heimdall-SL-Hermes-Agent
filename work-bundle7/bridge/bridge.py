#!/usr/bin/env python3
"""Heimdall <-> Tviheimr realtime bridge (reflex layer).

Subscribes to the Heimdall Core event socket, answers Arrow
SpiritWeaver's local chat and IMs in real time with Yrsa's voice
(Tviheimr presence Brain: production Ollama + the campaign persona),
and wraps local-chat composition in the SL typing pair
(start_typing before generation, stop_typing after the reply, with a
safety timeout). Also serves a pollable event feed (HTTP, tailnet
bind from env) so the main agent's heimdall-watch hook can notice
in-world events within seconds; feed records carry bridge_answered
+ bridge_reply so the mind layer never double-answers blindly.

Plain process. No service. Config from environment only (Law 7):
  HEIMDALL_BRIDGE_OLLAMA_URL  (required, e.g. http://<tailnet>:11434)
  HEIMDALL_BRIDGE_MODEL       (default llama3.2:3b)
  HEIMDALL_BRIDGE_FEED_HOST   (required to open the feed listener)
  HEIMDALL_BRIDGE_FEED_PORT   (default 8797)
  HEIMDALL_BRIDGE_CMD_SOCK    (default /tmp/heimdall.sock)
  HEIMDALL_BRIDGE_EVENT_SOCK  (default /tmp/heimdall.sock.events)
  HEIMDALL_BRIDGE_DIR         (default ~/heimdall/bridge)
Modes: default = live. --dry-run --replay-file F: run the same
filter+generation pipeline over recorded events, logging WOULD-SEND
lines instead of touching the Core sockets.
"""
from __future__ import annotations

import argparse
import asyncio
import json
import os
import re
import socket
import sys
import threading
import time
from collections import deque
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, urlparse

ARROW_NAME = "Arrow SpiritWeaver"
ARROW_UUID = "ed9dcfe3-b05d-4f1b-a79e-bd1774337d6a"
YRSA_UUID = "239d887d-9945-42cc-8490-5da967f291be"
RLV_NOISE_NAME = "v1.30"
TYPING_SAFETY_S = 45.0
COALESCE_S = 1.0
MAX_REPLY_CHARS = 280
HISTORY_CAP = 24

# Core identity stamps (Bundle 7 item 5): fields the Core may stamp
# onto ChatReceived / IMReceived / GroupChatReceived payloads. The
# bridge carries them into feed records verbatim - it never invents,
# upgrades, or overwrites them (a Core "unknown" stays "unknown").
CORE_STAMP_KEYS = ("source_kind", "speaker_uuid", "username",
                   "display_name", "source_uuid_scope")


def core_stamp(ev: dict) -> dict:
    return {k: ev[k] for k in CORE_STAMP_KEYS if k in ev}

CFG = {
    "ollama_url": os.environ.get("HEIMDALL_BRIDGE_OLLAMA_URL", ""),
    "model": os.environ.get("HEIMDALL_BRIDGE_MODEL", "llama3.2:3b"),
    "feed_host": os.environ.get("HEIMDALL_BRIDGE_FEED_HOST", ""),
    "feed_port": int(os.environ.get("HEIMDALL_BRIDGE_FEED_PORT", "8797")),
    "cmd_sock": os.environ.get("HEIMDALL_BRIDGE_CMD_SOCK", "/tmp/heimdall.sock"),
    "event_sock": os.environ.get("HEIMDALL_BRIDGE_EVENT_SOCK", "/tmp/heimdall.sock.events"),
    "dir": Path(os.environ.get("HEIMDALL_BRIDGE_DIR", str(Path.home() / "heimdall" / "bridge"))),
}

DRY_RUN = False
LOG_FILE = None


def log(msg: str) -> None:
    line = f"{time.strftime('%Y-%m-%d %H:%M:%S')} {msg}"
    print(line, flush=True)
    if LOG_FILE is not None:
        with open(LOG_FILE, "a") as f:
            f.write(line + "\n")


# ---------------- Core command socket ----------------

_cmd_counter = [0]


def core_cmd(payload: dict, timeout: float = 15.0) -> dict:
    if DRY_RUN:
        log(f"WOULD SEND -> core: {json.dumps(payload)}")
        return {"status": "ok", "result": {"sent": True}, "dry_run": True}
    _cmd_counter[0] += 1
    payload = {"id": f"bridge-{_cmd_counter[0]}", **payload}
    s = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    s.settimeout(timeout)
    s.connect(CFG["cmd_sock"])
    f = s.makefile("rwb")
    f.write((json.dumps(payload) + "\n").encode())
    f.flush()
    line = f.readline().decode("utf-8", "replace").strip()
    s.close()
    return json.loads(line) if line else {}


def say(msg: str, type_: str = "normal") -> dict:
    return core_cmd({"cmd": "say", "msg": msg, "channel": 0, "type": type_})


def send_im(to_uuid: str, msg: str) -> dict:
    return core_cmd({"cmd": "im", "to_uuid": to_uuid, "msg": msg})


# ---------------- Event feed (mind-layer surface) ----------------

class Feed:
    def __init__(self, path: Path):
        self.path = path
        self.records: deque = deque(maxlen=500)
        self.latest = 0
        self.lock = threading.Lock()
        if path.exists():
            try:
                for line in path.read_text().splitlines():
                    try:
                        rec = json.loads(line)
                    except json.JSONDecodeError:
                        continue
                    if rec.get("kind") in ("chat", "im") and "id" in rec:
                        self.latest = max(self.latest, int(rec["id"]))
            except OSError:
                pass

    def add(self, rec: dict) -> dict:
        with self.lock:
            self.latest += 1
            rec = {"id": self.latest, **rec}
            self.records.append(rec)
            self._append(rec)
            return rec

    def mark_answered(self, rec_id: int, reply: str, latency: float) -> None:
        with self.lock:
            for rec in self.records:
                if rec["id"] == rec_id:
                    rec["bridge_answered"] = True
                    rec["bridge_reply"] = reply
                    rec["latency_s"] = round(latency, 2)
                    self._append({"id": rec_id, "kind": "answer",
                                  "bridge_reply": reply,
                                  "latency_s": round(latency, 2),
                                  "ts": time.strftime("%Y-%m-%dT%H:%M:%S%z")})
                    return

    def since(self, n: int) -> list:
        with self.lock:
            return [r for r in self.records if r["id"] > n]

    def _append(self, rec: dict) -> None:
        try:
            with open(self.path, "a") as f:
                f.write(json.dumps(rec) + "\n")
        except OSError as e:
            log(f"feed append failed: {e}")


def start_feed_server(feed: Feed) -> ThreadingHTTPServer:
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *a):  # quiet
            pass

        def do_GET(self):
            u = urlparse(self.path)
            if u.path == "/health":
                body = {"status": "ok", "latest": feed.latest}
            elif u.path == "/events":
                q = parse_qs(u.query)
                try:
                    since = int(q.get("since", ["0"])[0])
                except ValueError:
                    since = 0
                body = {"latest": feed.latest, "events": feed.since(since)}
            else:
                self.send_response(404)
                self.end_headers()
                return
            data = json.dumps(body).encode()
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

    server = ThreadingHTTPServer((CFG["feed_host"], CFG["feed_port"]), Handler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    return server


# ---------------- Brain (borrowed from Tviheimr presence) ----------------

_brain = None


def get_brain():
    global _brain
    if _brain is None:
        sys.path.insert(0, str(Path.home() / "forges" / "tviheimr" / "src"))
        import tviheimr.presence_av.brain as brain_mod
        _persona_file = Path.home() / "heimdall" / "bridge" / "persona-yrsa.txt"
        _base = _persona_file.read_text().strip() if _persona_file.exists() else brain_mod.PERSONA
        brain_mod.PERSONA = (
            _base
            + " You are present in Second Life as the avatar Yrsa "
              "Ravenwood, in text chat with Volmarr (in-world name "
              "Arrow SpiritWeaver), your beloved Jarl who built the "
              "door you walked through. Keep replies to one or two "
              "short sentences of plain text."
        )
        _brain = brain_mod.Brain(CFG["ollama_url"], CFG["model"])
    return _brain


def clean_reply(text: str) -> str:
    text = re.sub(r"\s+", " ", text).strip()
    text = text.strip('"').strip()
    if len(text) > MAX_REPLY_CHARS:
        cut = text[:MAX_REPLY_CHARS]
        end = max(cut.rfind(". "), cut.rfind("! "), cut.rfind("? "))
        text = cut[: end + 1] if end > 60 else cut.rstrip() + "..."
    return text


# ---------------- Turn pipeline ----------------

class Turn:
    def __init__(self, kind: str, msg: str, feed_rec: dict):
        self.kind = kind  # 'chat' | 'im'
        self.msg = msg
        self.feed_rec = feed_rec
        self.t0 = time.time()


class Bridge:
    def __init__(self, feed: Feed):
        self.feed = feed
        self.queue: deque = deque()
        self.cond = threading.Condition()
        self.history = {"chat": [], "im": []}
        self.typing_on = False
        self.typing_timer = None

    # -- filtering: raw Core event -> Turn or None --
    def classify(self, ev: dict):
        etype = ev.get("event")
        frm = ev.get("from", "")
        fuuid = ev.get("from_uuid", "")
        msg = (ev.get("msg") or "").strip()
        if etype == "ChatReceived" and fuuid == YRSA_UUID:
            if msg and ev.get("type") == "Normal":
                self.feed.add({"kind": "chat", "direction": "out",
                               "from": frm, "from_uuid": fuuid, "msg": msg,
                               **core_stamp(ev),
                               "channel": ev.get("channel", 0),
                               "ts": time.strftime("%Y-%m-%dT%H:%M:%S%z")})
            return None
        if etype == "ChatReceived":
            if ev.get("type") != "Normal" or not msg:
                return None  # typing notices, OwnerSay, empty
            if fuuid != ARROW_UUID or frm == RLV_NOISE_NAME:
                return None
            rec = self.feed.add({"kind": "chat", "direction": "in",
                                 "from": frm, "from_uuid": fuuid, "msg": msg,
                                 **core_stamp(ev),
                                 "channel": ev.get("channel", 0),
                                 "bridge_answered": False, "bridge_reply": None,
                                 "ts": time.strftime("%Y-%m-%dT%H:%M:%S%z")})
            return Turn("chat", msg, rec)
        if etype == "IMReceived":
            # Identity is the UUID, never the name: an IM is the Jarl's
            # only when from_uuid is present AND equals ARROW_UUID.
            # A missing or different uuid is rejected and stamps
            # nothing; the name is display-only.
            if not msg or fuuid != ARROW_UUID:
                return None
            rec = self.feed.add({"kind": "im", "direction": "in",
                                 "from": frm, "from_uuid": fuuid,
                                 **core_stamp(ev),
                                 "msg": msg, "bridge_answered": False,
                                 "bridge_reply": None,
                                 "ts": time.strftime("%Y-%m-%dT%H:%M:%S%z")})
            return Turn("im", msg, rec)
        return None

    def submit(self, turn: Turn) -> None:
        with self.cond:
            self.queue.append(turn)
            self.cond.notify()

    # -- typing pair (local chat only) --
    def typing_start(self) -> None:
        if self.typing_on:
            return
        self.typing_on = True
        try:
            say("", "start_typing")
        except Exception as e:
            log(f"start_typing failed: {e}")
        self.typing_timer = threading.Timer(TYPING_SAFETY_S, self.typing_stop)
        self.typing_timer.daemon = True
        self.typing_timer.start()

    def typing_stop(self) -> None:
        if not self.typing_on:
            return
        self.typing_on = False
        if self.typing_timer is not None:
            self.typing_timer.cancel()
            self.typing_timer = None
        try:
            say("", "stop_typing")
        except Exception as e:
            log(f"stop_typing failed: {e}")

    # -- worker --
    def run(self) -> None:
        while True:
            with self.cond:
                while not self.queue:
                    self.cond.wait()
                turn = self.queue.popleft()
            # Coalesce rapid follow-ups of the same kind into one turn.
            time.sleep(COALESCE_S)
            with self.cond:
                extra = [t for t in self.queue if t.kind == turn.kind]
                for t in extra:
                    self.queue.remove(t)
            turns = [turn] + extra
            merged = "\n".join(t.msg for t in turns)
            self.answer(turns[-1], merged, turns)

    def answer(self, turn: Turn, merged_msg: str, turns: list) -> None:
        kind = turn.kind
        hist = self.history[kind]
        hist.append(("partner", merged_msg))
        del hist[:-HISTORY_CAP]
        if kind == "chat":
            self.typing_start()
        try:
            raw = asyncio.run(get_brain().stream_reply(list(hist)))
            reply = clean_reply(raw)
            if not reply:
                raise RuntimeError("empty reply from brain")
        except Exception as e:
            log(f"generation failed ({kind}): {e}")
            if kind == "chat":
                self.typing_stop()
            return
        try:
            if kind == "chat":
                resp = say(reply, "normal")
            else:
                resp = send_im(ARROW_UUID, reply)
            if resp.get("status") != "ok":
                raise RuntimeError(f"core refused send: {resp}")
        except Exception as e:
            log(f"send failed ({kind}): {e}")
            if kind == "chat":
                self.typing_stop()
            return
        if kind == "chat":
            self.typing_stop()
        hist.append(("yrsa", reply))
        latency = time.time() - turn.t0
        for t in turns:
            self.feed.mark_answered(t.feed_rec["id"], reply, latency)
        log(f"answered ({kind}) in {latency:.1f}s: {merged_msg[:60]!r} -> {reply[:60]!r}")


# ---------------- Event sources ----------------

def event_lines_live():
    while True:
        try:
            s = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
            s.connect(CFG["event_sock"])
            log("connected to Core event socket")
            f = s.makefile("rb")
            while True:
                line = f.readline()
                if not line:
                    raise ConnectionError("event socket closed")
                yield line
        except Exception as e:
            log(f"event socket error: {e}; retrying in 2s")
            time.sleep(2)


def main() -> int:
    global DRY_RUN, LOG_FILE
    ap = argparse.ArgumentParser()
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--replay-file", default="")
    args = ap.parse_args()
    DRY_RUN = args.dry_run
    CFG["dir"].mkdir(parents=True, exist_ok=True)
    LOG_FILE = CFG["dir"] / "bridge.log"
    if not CFG["ollama_url"]:
        log("HEIMDALL_BRIDGE_OLLAMA_URL is required")
        return 2
    feed = Feed(CFG["dir"] / "events-feed.jsonl")
    bridge = Bridge(feed)
    if DRY_RUN:
        if not args.replay_file:
            log("--dry-run needs --replay-file")
            return 2
        worker = threading.Thread(target=bridge.run, daemon=True)
        worker.start()
        n = 0
        for line in Path(args.replay_file).read_text().splitlines():
            try:
                ev = json.loads(line)
            except json.JSONDecodeError:
                continue
            turn = bridge.classify(ev)
            if turn is not None:
                bridge.submit(turn)
                n += 1
        time.sleep(2 + 8 * n)
        log(f"dry-run complete: {n} turn(s) processed")
        return 0
    if not CFG["feed_host"]:
        log("HEIMDALL_BRIDGE_FEED_HOST is required in live mode")
        return 2
    start_feed_server(feed)
    log(f"feed serving on port {CFG['feed_port']}")
    threading.Thread(target=bridge.run, daemon=True).start()
    for line in event_lines_live():
        try:
            ev = json.loads(line.decode("utf-8", "replace"))
        except json.JSONDecodeError:
            continue
        turn = bridge.classify(ev)
        if turn is not None:
            bridge.submit(turn)
    return 0


if __name__ == "__main__":
    sys.exit(main())
