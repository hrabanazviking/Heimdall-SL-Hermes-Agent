#!/usr/bin/env python3
"""HB-9 STAGED bridge variant - NOT the live bridge.

bridge.py's proven loop (event socket, feed server, typing pair,
coalescing) with the answer path routed through the Alchemy
(alchemy.py): HugrGate judges, both looms draft, the fire filters,
the loom weaves, one voice speaks. The shared pool replaces the
per-kind history lists as the conversation's memory.

STAGED ONLY: do not start this by hand. The main agent swaps it in
with an in-world announcement to Volmarr (stop bridge.py, start this
via run-alchemy.sh), because the swap restarts the reflex layer.

Live-mode wiring notes (verified against bridge.py/feed consumers):
  - Mind-requests are mirrored into the bridge feed (kind
    'mind-request', with pool context) so the heimdall-watch hook
    wakes the main agent DURING the mind wait; the mind answers by
    appending a 'mind-draft' record to mind-spool.jsonl (alchemy.py
    --respond REQ_ID --draft '...'). ALCHEMY_MIND_WAIT_S should be
    generous live (run-alchemy.sh sets 90).
  - Each answered turn also appends a kind 'alchemy' record to the
    feed carrying route/layer/burned, so the mind layer sees what the
    reflex loom did and never double-answers blindly.
  - Known integration nit for swap time: bridge.Feed's restart scan
    counts only chat/im ids when seeding `latest`; alchemy/mind
    records added via Feed.add can reuse an id after a restart.
    Harmless for the hook's since-cursor (it re-surfaces at worst),
    but the integrator should extend the scan to the new kinds.
Config: same env as bridge.py (run-alchemy.sh mirrors run.sh).
"""
from __future__ import annotations
import json, os, sys, threading, time
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import bridge as B
import alchemy as A


class FeedMirroredSpool(A.MindSpool):
    """Mind spool that also mirrors requests into the bridge feed."""
    def __init__(self, path: Path, feed: B.Feed):
        super().__init__(path)
        self._feed = feed

    def request(self, chat_kind: str, msg: str, context: list[str]) -> int:
        req_id = super().request(chat_kind, msg, context)
        try:
            self._feed.add({"kind": "mind-request", "req_id": req_id,
                            "chat_kind": chat_kind, "msg": msg,
                            "context": context,
                            "ts": time.strftime("%Y-%m-%dT%H:%M:%S%z")})
        except Exception as e:
            B.log(f"mind-request mirror failed: {e}")
        return req_id


class AlchemyBridge(B.Bridge):
    def __init__(self, feed: B.Feed):
        super().__init__(feed)
        spool = FeedMirroredSpool(A.CFG["spool_file"], feed)
        self.alchemy = A.Alchemy(spool=spool)
        # Seed the shared pool from tonight's real feed so the woven
        # conversation continues the same conversation, not a new one.
        folded = self.alchemy.pool.seed_from_feed(A.CFG["dir"] / "events-feed.jsonl")
        B.log(f"alchemy bridge: pool seeded with {folded} records from the feed")

    def answer(self, turn, merged_msg, turns):
        kind = turn.kind
        hist = self.history[kind]
        hist.append(("partner", merged_msg))
        del hist[:-B.HISTORY_CAP]
        if kind == "chat":
            self.typing_start()
        try:
            result = self.alchemy.handle(kind, merged_msg)
            reply = result["reply"]
            if not reply:
                raise RuntimeError("alchemy produced no reply (both looms empty)")
        except Exception as e:
            B.log(f"alchemy failed ({kind}): {e}")
            if kind == "chat":
                self.typing_stop()
            return
        try:
            if kind == "chat":
                resp = B.say(reply, "normal")
            else:
                resp = B.send_im(B.ARROW_UUID, reply)
            if resp.get("status") != "ok":
                raise RuntimeError(f"core refused send: {resp}")
        except Exception as e:
            B.log(f"send failed ({kind}): {e}")
            if kind == "chat":
                self.typing_stop()
            return
        if kind == "chat":
            self.typing_stop()
        hist.append(("yrsa", reply))
        latency = time.time() - turn.t0
        for t in turns:
            self.feed.mark_answered(t.feed_rec["id"], reply, latency)
        try:
            self.feed._append({"id": turn.feed_rec["id"], "kind": "alchemy",
                               "route": result["route"], "layer": result["layer"],
                               "burned": result["burned"],
                               "mind_req": result["mind_req"],
                               "ts": time.strftime("%Y-%m-%dT%H:%M:%S%z")})
        except Exception as e:
            B.log(f"alchemy feed record failed: {e}")
        B.log(f"answered ({kind}) via alchemy layer={result['layer']} "
              f"route={result['route']} in {latency:.1f}s: "
              f"{merged_msg[:60]!r} -> {reply[:60]!r}")


def main() -> int:
    B.LOG_FILE = B.CFG["dir"] / "bridge.log"
    if not B.CFG["ollama_url"]:
        B.log("HEIMDALL_BRIDGE_OLLAMA_URL is required")
        return 2
    if not B.CFG["feed_host"]:
        B.log("HEIMDALL_BRIDGE_FEED_HOST is required")
        return 2
    feed = B.Feed(B.CFG["dir"] / "events-feed.jsonl")
    bridge = AlchemyBridge(feed)
    B.start_feed_server(feed)
    B.log(f"feed serving on port {B.CFG['feed_port']} (alchemy bridge)")
    threading.Thread(target=bridge.run, daemon=True).start()
    for line in B.event_lines_live():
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
