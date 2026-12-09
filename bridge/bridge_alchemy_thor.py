#!/usr/bin/env python3
"""HB-10 STAGED bridge variant - NOT the live bridge.

bridge_alchemy.py's loop (event socket, feed server, typing pair,
coalescing) with THOR (thor.py) standing at the door, per Volmarr's
order of 2026-12-08 ~21:19 EST: the Alchemy may now converse with
avatars other than Arrow, and every non-Jarl speaker passes Thor
first - identity and trust tier from the ledger, injection defense,
and the HugrGate alignment gate against her values. Volmarr (Arrow)
is wholly exempt and runs the untouched HB-9 path.

Differences from bridge_alchemy.py:
  - classify() accepts local chat and IMs from ANY avatar (group IMs
    too, when the event carries a group uuid), and OwnerSay from
    objects (evaluated and logged as thor events, never answered -
    objects are not conversation partners; Yrsa-owned objects speaking
    RLV remain the Core RLV engine's domain).
  - Turns carry their speaker; coalescing merges only same-speaker,
    same-kind follow-ups.
  - answer() routes through ThorAlchemy.handle_speaker: Thor judges,
    declines are spoken through the fire, passes draft through the
    looms with the speaker framed honestly, Jarl turns are pure HB-9.
  - Replies go back to the speaker: local chat via say, IM via
    send_im to the speaker's uuid, group IM via the Core group_im
    command.
  - Every non-Jarl turn appends a 'thor' record to the feed (speaker,
    tier, attempts, alignment, gate), and every answered turn an
    'alchemy' record as before.
STAGED ONLY: do not start by hand. The main agent swaps it in with an
in-world announcement (stop the running bridge, start this via
run-thor.sh). The live bridge is never touched by this file.
Config: same env as bridge_alchemy.py (run-thor.sh mirrors
run-alchemy.sh).
"""
from __future__ import annotations
import json, os, sys, threading, time
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import bridge as B
import alchemy as A
import thor as T


class ThorFeedMirroredSpool(A.MindSpool):
    """As bridge_alchemy's: mind-requests also mirror into the feed."""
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


class ThorTurn(B.Turn):
    def __init__(self, kind, msg, feed_rec, uuid, name,
                 group_uuid=None, stamp=None):
        super().__init__(kind, msg, feed_rec)
        self.uuid = uuid
        self.name = name
        self.group_uuid = group_uuid
        # Core identity stamp, carried verbatim (Bundle 7 item 5).
        self.stamp = dict(stamp or {})
        self.speaker_kind = self.stamp.get("source_kind") or "avatar"


class ThorBridge(B.Bridge):
    def __init__(self, feed: B.Feed):
        super().__init__(feed)
        spool = ThorFeedMirroredSpool(A.CFG["spool_file"], feed)
        pool = T.ThorPool(A.CFG["pool_file"])
        self.alchemy = T.ThorAlchemy(pool=pool, spool=spool)
        folded = self.alchemy.pool.seed_from_feed(
            A.CFG["dir"] / "events-feed.jsonl")
        B.log(f"thor bridge: pool seeded with {folded} records from the feed")

    # -- filtering: raw Core event -> ThorTurn or None --
    def classify(self, ev: dict):
        etype = ev.get("event")
        frm = ev.get("from", "")
        fuuid = ev.get("from_uuid", "")
        msg = (ev.get("msg") or "").strip()
        stamp = B.core_stamp(ev)
        ts = time.strftime("%Y-%m-%dT%H:%M:%S%z")
        if etype == "ChatReceived" and fuuid == B.YRSA_UUID:
            if msg and ev.get("type") == "Normal":
                self.feed.add({"kind": "chat", "direction": "out",
                               "from": frm, "from_uuid": fuuid, "msg": msg,
                               **stamp,
                               "channel": ev.get("channel", 0), "ts": ts})
            return None
        if etype == "ChatReceived" and ev.get("type") == "OwnerSay":
            # An object speaking: Thor evaluates and logs; never an
            # answer turn. (Yrsa-owned RLV gadgets are the Core's own
            # RLV engine's affair; strangers' objects get no purchase.)
            if msg:
                # Core stamp wins verbatim (even "unknown"); the
                # existing object classification is only the fallback
                # when the Core stamped nothing.
                sk = stamp.get("source_kind") or "object"
                d = self.alchemy.thor.evaluate(fuuid, frm, sk, msg)
                self.feed.add({"kind": "thor", "direction": "in",
                               "from": frm, "from_uuid": fuuid,
                               **stamp, "speaker_kind": sk, "msg": msg,
                               "tier": d["tier"], "attempts": d["attempts"],
                               "alignment": d["alignment"],
                               "gate": d["gate"], "answered": False,
                               "ts": ts})
                if d["attempts"]:
                    B.log(f"thor: object {frm!r} attempt(s) "
                          f"{d['attempts']} logged, not answered")
            return None
        if etype == "ChatReceived":
            if ev.get("type") != "Normal" or not msg:
                return None  # typing notices, empty
            if frm == B.RLV_NOISE_NAME and fuuid != B.ARROW_UUID:
                return None
            rec = self.feed.add({"kind": "chat", "direction": "in",
                                 "from": frm, "from_uuid": fuuid,
                                 **stamp,
                                 "speaker_kind": stamp.get("source_kind") or "avatar",
                                 "msg": msg,
                                 "channel": ev.get("channel", 0),
                                 "bridge_answered": False,
                                 "bridge_reply": None, "ts": ts})
            return ThorTurn("chat", msg, rec, fuuid, frm, stamp=stamp)
        if etype == "IMReceived":
            if not msg or not fuuid:
                return None
            rec = self.feed.add({"kind": "im", "direction": "in",
                                 "from": frm, "from_uuid": fuuid,
                                 **stamp,
                                 "speaker_kind": stamp.get("source_kind") or "avatar",
                                 "msg": msg, "bridge_answered": False,
                                 "bridge_reply": None, "ts": ts})
            return ThorTurn("im", msg, rec, fuuid, frm, stamp=stamp)
        if etype and (("Group" in etype and "IM" in etype) or etype == "GroupChatReceived"):
            guuid = ev.get("group_uuid") or ev.get("group") or ""
            if not msg or not fuuid or not guuid:
                return None
            rec = self.feed.add({"kind": "group_im", "direction": "in",
                                 "from": frm, "from_uuid": fuuid,
                                 **stamp,
                                 "speaker_kind": stamp.get("source_kind") or "avatar",
                                 "group_uuid": guuid, "msg": msg,
                                 "bridge_answered": False,
                                 "bridge_reply": None, "ts": ts})
            return ThorTurn("group_im", msg, rec, fuuid, frm,
                            group_uuid=guuid, stamp=stamp)
        return None

    # -- worker: coalesce only same speaker + kind --
    def run(self) -> None:
        while True:
            with self.cond:
                while not self.queue:
                    self.cond.wait()
                turn = self.queue.popleft()
            time.sleep(B.COALESCE_S)
            with self.cond:
                extra = [t for t in self.queue
                         if t.kind == turn.kind and t.uuid == turn.uuid]
                for t in extra:
                    self.queue.remove(t)
            turns = [turn] + extra
            merged = "\n".join(t.msg for t in turns)
            self.answer(turns[-1], merged, turns)

    def answer(self, turn, merged_msg, turns):
        kind = turn.kind
        if kind == "chat":
            self.typing_start()
        try:
            result = self.alchemy.handle_speaker(
                kind, merged_msg, turn.uuid, turn.name,
                speaker_kind=getattr(turn, "speaker_kind", "avatar"))
            reply = result["reply"]
            if not reply:
                raise RuntimeError("thor/alchemy produced no reply")
        except Exception as e:
            B.log(f"thor answer failed ({kind}): {e}")
            if kind == "chat":
                self.typing_stop()
            return
        d = result.get("thor") or {}
        try:
            self.feed._append({
                "id": turn.feed_rec["id"], "kind": "thor",
                **getattr(turn, "stamp", {}),
                "from": turn.name, "from_uuid": turn.uuid,
                "tier": d.get("tier"), "attempts": d.get("attempts"),
                "alignment": d.get("alignment"), "gate": d.get("gate"),
                "ts": time.strftime("%Y-%m-%dT%H:%M:%S%z")})
        except Exception as e:
            B.log(f"thor feed record failed: {e}")
        try:
            if kind == "chat":
                resp = B.say(reply, "normal")
            elif kind == "group_im":
                resp = B.core_cmd({"cmd": "group_im",
                                   "group_uuid": turn.group_uuid,
                                   "msg": reply})
            else:
                resp = B.send_im(turn.uuid, reply)
            if resp.get("status") != "ok":
                raise RuntimeError(f"core refused send: {resp}")
        except Exception as e:
            B.log(f"send failed ({kind}): {e}")
            if kind == "chat":
                self.typing_stop()
            return
        if kind == "chat":
            self.typing_stop()
        latency = time.time() - turn.t0
        for t in turns:
            self.feed.mark_answered(t.feed_rec["id"], reply, latency)
        try:
            self.feed._append({"id": turn.feed_rec["id"], "kind": "alchemy",
                               "route": result["route"],
                               "layer": result["layer"],
                               "burned": result["burned"],
                               "mind_req": result["mind_req"],
                               "ts": time.strftime("%Y-%m-%dT%H:%M:%S%z")})
        except Exception as e:
            B.log(f"alchemy feed record failed: {e}")
        B.log(f"answered ({kind}) for {turn.name} "
              f"tier={d.get('tier')} gate={d.get('gate')} "
              f"layer={result['layer']} in {latency:.1f}s: "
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
    bridge = ThorBridge(feed)
    B.start_feed_server(feed)
    B.log(f"feed serving on port {B.CFG['feed_port']} (thor bridge)")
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
