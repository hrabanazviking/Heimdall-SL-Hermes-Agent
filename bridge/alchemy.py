#!/usr/bin/env python3
"""HB-9 — the Alchemy: HugrGate routing + filter + merge for the Heimdall bridge.

Volmarr's design, stated in-world 2026-12-07 21:42-21:52 EST:
  - HugrGate directs the traffic: technical and logical questions and
    statements that lack any adult context are routed UP to the Muse
    mind layer; play, touch, feeling and adult strands stay with the
    local reflex model (the uncensored E4B heretic).
  - A single response may be WOVEN from both layers: both looms draft,
    both drafts pass through the Alchemy, and only the refined single
    response is spoken. One cloth, one voice, no seams.
  - The Alchemy's filter burns off, from the local model's strands:
    (a) rejections / prickles / scolding, (b) confusion and
    low-understanding output. Clarity is a gate, not a hope.
  - Beneath both looms, ONE shared short-term memory pool: every turn
    from either layer lands in the same pool, and both layers draw
    their context from it. Never two disconnected conversations.

Judgment is HugrGate's own code, not ad-hoc branching in this module:
  - HugrGateTriage (tviheimr.connectors.triage, the decision server's
    engine) judges each event: kind 'technical' is declared URGENT and
    escalates to the generative mind; kinds 'play'/'banter' are
    answered by the declared reflex. The hosted decision server sits
    behind this same interface (its module docstring says so); the
    resident server binds purpleraider loopback only, so the bridge
    uses the local triage library, exactly the designed pattern.
  - HG-T4 ReflexRegistry (hugrgate.reflex_api) holds the DECLARED
    routing reflexes and returns deterministic fire/no-fire + basis
    for every judgment. Both verdicts are recorded per turn.

The mind layer is asynchronous by design: a mind-routed turn writes a
request to the mind spool (mind-spool.jsonl) carrying the shared-pool
context; the mind (the main agent, woken by the heimdall-watch hook)
appends its draft to the same spool. If no draft arrives within
ALCHEMY_MIND_WAIT_S, the Alchemy degrades honestly to the filtered
reflex draft alone and records the timeout - it never stays silent
and never pretends the mind answered.

Config from environment only (Household Law 7 - no addresses in code):
  HEIMDALL_BRIDGE_OLLAMA_URL / HEIMDALL_BRIDGE_MODEL  (as bridge.py)
  HEIMDALL_BRIDGE_DIR          (default ~/heimdall/bridge)
  ALCHEMY_POOL_FILE            (default <dir>/shared-pool.jsonl)
  ALCHEMY_SPOOL_FILE           (default <dir>/mind-spool.jsonl)
  ALCHEMY_FEED_FILE            (default <dir>/alchemy-feed.jsonl)
  ALCHEMY_MIND_WAIT_S          (default 25)
  ALCHEMY_TRIAGE_PY            (default ~/forges/tviheimr-campaign/src/tviheimr/connectors/triage.py)
  ALCHEMY_REFLEX_PY            (default ~/forges/hugrgate-readiness/hugrgate/reflex_api.py)
Plain library + classes. No service form. Importing this module does
not touch the running bridge; bridge_alchemy.py is the staged variant
that wires it into the answer path.
"""
from __future__ import annotations

import importlib.util
import json
import os
import re
import time
from pathlib import Path

_HOME = Path.home()
_DIR = Path(os.environ.get("HEIMDALL_BRIDGE_DIR", str(_HOME / "heimdall" / "bridge")))
CFG = {
    "dir": _DIR,
    "pool_file": Path(os.environ.get("ALCHEMY_POOL_FILE", str(_DIR / "shared-pool.jsonl"))),
    "spool_file": Path(os.environ.get("ALCHEMY_SPOOL_FILE", str(_DIR / "mind-spool.jsonl"))),
    "feed_file": Path(os.environ.get("ALCHEMY_FEED_FILE", str(_DIR / "alchemy-feed.jsonl"))),
    "mind_wait_s": float(os.environ.get("ALCHEMY_MIND_WAIT_S", "25")),
    "triage_py": Path(os.environ.get("ALCHEMY_TRIAGE_PY", str(_HOME / "forges" / "tviheimr-campaign" / "src" / "tviheimr" / "connectors" / "triage.py"))),
    "reflex_py": Path(os.environ.get("ALCHEMY_REFLEX_PY", str(_HOME / "forges" / "hugrgate-readiness" / "hugrgate" / "reflex_api.py"))),
}
MAX_REPLY_CHARS = 280
HISTORY_CAP = 24


def _load(name: str, path: Path):
    import sys as _sys
    spec = importlib.util.spec_from_file_location(name, str(path))
    mod = importlib.util.module_from_spec(spec)
    _sys.modules[name] = mod  # dataclasses et al. resolve cls.__module__ here
    spec.loader.exec_module(mod)
    return mod


_triage_mod = _load("hugrgate_triage", CFG["triage_py"])
_reflex_mod = _load("hugrgate_reflex_api", CFG["reflex_py"])

# ---------------- Feature extraction (declared, deterministic) ----------------
# Volmarr's rule, in his words: route up "the more technical and logical
# questions and statements that lack any adult context". Adult context
# present => the local model leads (adult strands come from the local
# model). Play markers with no technical term => reflexes. A bare
# question with no play/adult markers is a logical question => mind.

STRONG_TECH = {
    "model", "context", "prompt", "status", "projects", "project",
    "server", "code", "coding", "pathfinding", "research", "integrate",
    "integration", "route", "routing", "technical", "logical",
    "responding", "ongoing", "current state", "max context", "second life",
    "ugla", "samverk", "tviheimr", "heimdall", "borgbase", "ollama",
    "llama", "gemma", "hugr", "webrtc", "voice", "walk", "walking",
    "skills", "skill", "settings", "config", "version", "update",
}
PLAY_MARKERS = {
    "tickle", "tickles", "poke", "pokes", "kiss", "snuggle", "snuggles",
    "giggle", "giggles", "hahaha", "haha", "tease", "teasing", "cuddle",
    "hug", "hugs", "poke you", "naughty", "nauughty", "silly", "cutie",
}
ADULT_MARKERS = {
    "vagina", "clit", "cock", "dick", "pussy", "fuck", "nipple",
    "breast", "squeeze", "finger up", "slit", "thrust", "cum",
    "naked", "nude", "sex", "erect", "wet",
}
QUESTION_STARTS = ("what", "how", "why", "which", "when", "where", "who",
                   "is it", "are you", "do you", "does it", "can you", "could you")


def features(msg: str) -> dict:
    low = " " + msg.lower().strip() + " "
    def has(words):
        return sorted(w for w in words if (" " + w + " ") in low or (" " + w) in low)
    tech = has(STRONG_TECH)
    play = has(PLAY_MARKERS)
    adult = has(ADULT_MARKERS)
    question = msg.strip().endswith("?") or low.strip().startswith(QUESTION_STARTS)
    technical = bool(tech or (question and not play)) and not adult
    return {"technical": technical, "adult": bool(adult), "play": bool(play),
            "question": bool(question), "tech_terms": tech,
            "play_terms": play, "adult_terms": adult,
            "emote": msg.strip().startswith("/me")}


# ---------------- Router: HugrGate judges ----------------

class Router:
    """Routing judgment by HugrGate's own engines (triage + HG-T4 registry)."""
    def __init__(self):
        self.triage = _triage_mod.HugrGateTriage(
            urgent_kinds={"technical"},
            reflexes={"play": "reflex-lead", "banter": "reflex-lead"})
        reg = _reflex_mod.ReflexRegistry(consumer="heimdall-alchemy")
        reg.register("route-to-mind", "route_to_mind",
                     {"source": "arrow", "kind": "sl-chat",
                      "where": {"technical": True, "adult": False}})
        reg.register("reflex-leads", "reflex_leads",
                     {"source": "arrow", "kind": "sl-chat",
                      "where": {"technical": False}})
        reg.register("adult-stays-local", "reflex_leads",
                     {"source": "arrow", "kind": "sl-chat",
                      "where": {"adult": True}})
        self.registry = reg

    def judge(self, msg: str) -> dict:
        f = features(msg)
        if f["technical"]:
            kind = "technical"
        elif f["adult"] or f["play"]:
            kind = "play"
        else:
            kind = "banter"
        d = self.triage.judge({"kind": kind, "severity": "routine"})
        v = self.registry.judge_one({"source": "arrow", "kind": "sl-chat",
                                     "payload": f})
        route = "mind" if d.escalate else "reflex"
        return {"route": route, "kind": kind, "features": f,
                "triage": {"verdict": d.verdict.value, "escalate": d.escalate,
                           "rule": d.rule, "reason": d.reason},
                "reflex_fires": v["fires"],
                "reflex_basis": [x["basis"] for x in v["verdicts"] if x["fire"]]}

# ---------------- Shared short-term memory pool ----------------

class SharedPool:
    """ONE pool beneath both looms. Entries: {ts, speaker, layer, kind, text}.
    speaker: 'arrow' | 'yrsa'. layer: 'reflex' | 'mind' | 'woven' | '-'
    (the layer that produced a yrsa entry; '-' for arrow's own words)."""
    def __init__(self, path: Path):
        self.path = path
        self.entries: list[dict] = []
        if path.exists():
            for line in path.read_text().splitlines():
                try:
                    self.entries.append(json.loads(line))
                except json.JSONDecodeError:
                    continue

    def append(self, speaker: str, layer: str, kind: str, text: str) -> dict:
        rec = {"ts": time.strftime("%Y-%m-%dT%H:%M:%S%z"), "speaker": speaker,
               "layer": layer, "kind": kind, "text": text}
        self.entries.append(rec)
        try:
            with open(self.path, "a") as f:
                f.write(json.dumps(rec) + "\n")
        except OSError:
            pass
        return rec

    def seed_from_feed(self, feed_path: Path, upto_id: int | None = None) -> int:
        """Rebuild pool state from the bridge's events-feed.jsonl: Arrow's
        in-records, the bridge's answer records (reflex layer), and Yrsa's
        out-records spoken by the main agent (mind layer). With upto_id,
        only records with id < upto_id are folded in (proof replay uses
        this so each replayed turn sees the conversation as it then was)."""
        n = 0
        seen = {(e["ts"], e["text"]) for e in self.entries}
        for line in Path(feed_path).read_text().splitlines():
            try:
                r = json.loads(line)
            except json.JSONDecodeError:
                continue
            rid = r.get("id")
            if upto_id is not None and isinstance(rid, int) and rid >= upto_id:
                continue
            cand = None
            if r.get("kind") in ("chat", "im") and r.get("direction") == "in":
                cand = ("arrow", "-", r["kind"], r.get("msg", ""))
            elif r.get("kind") == "answer" and r.get("bridge_reply"):
                cand = ("yrsa", "reflex", "chat", r["bridge_reply"])
            elif r.get("kind") in ("chat", "im") and r.get("direction") == "out":
                cand = ("yrsa", "mind", r["kind"], r.get("msg", ""))
            if cand and cand[3] and (r.get("ts", ""), cand[3]) not in seen:
                self.append(*cand)
                seen.add((r.get("ts", ""), cand[3]))
                n += 1
        return n

    def history(self, cap: int = HISTORY_CAP) -> list:
        """Brain-format history: [(role, text)] - arrow is 'partner'."""
        out = [("partner" if e["speaker"] == "arrow" else "yrsa", e["text"])
               for e in self.entries if e["text"]]
        return out[-cap:]

    def context_lines(self, n: int = 8) -> list[str]:
        lines = []
        for e in self.entries[-n:]:
            who = "Arrow" if e["speaker"] == "arrow" else f"Yrsa ({e['layer']})"
            lines.append(f"{who}: {e['text']}")
        return lines


# ---------------- Mind spool (the mind layer's desk) ----------------

class MindSpool:
    """mind-spool.jsonl: the Alchemy appends 'mind-request' records; the
    mind layer appends 'mind-draft' records with the same req_id."""
    def __init__(self, path: Path):
        self.path = path
        self._req = 0
        if path.exists():
            for line in path.read_text().splitlines():
                try:
                    r = json.loads(line)
                except json.JSONDecodeError:
                    continue
                if r.get("kind") == "mind-request":
                    self._req = max(self._req, int(r.get("req_id", 0)))

    def _append(self, rec: dict) -> None:
        with open(self.path, "a") as f:
            f.write(json.dumps(rec) + "\n")

    def request(self, chat_kind: str, msg: str, context: list[str]) -> int:
        self._req += 1
        self._append({"kind": "mind-request", "req_id": self._req,
                      "ts": time.strftime("%Y-%m-%dT%H:%M:%S%z"),
                      "chat_kind": chat_kind, "msg": msg, "context": context})
        return self._req

    def wait_draft(self, req_id: int, timeout: float) -> str | None:
        deadline = time.time() + timeout
        while time.time() < deadline:
            if self.path.exists():
                for line in self.path.read_text().splitlines():
                    try:
                        r = json.loads(line)
                    except json.JSONDecodeError:
                        continue
                    if r.get("kind") == "mind-draft" and r.get("req_id") == req_id:
                        return str(r.get("draft", "")).strip() or None
            time.sleep(0.5)
        return None

# ---------------- The Alchemy's fire: filter ----------------
# Declared burn patterns. A sentence matching a rejection pattern or a
# confusion pattern is burned (removed, and the burn is recorded - never
# silent). Persona breaks (claiming to be an AI / language model) burn
# too. A draft whose words loop (same trigram 3+ times) is confusion as
# a whole and burns entire.

REJECTION_RES = [
    r"\bi shall not\b", r"\bi will not\b", r"\bi won'?t\b",
    r"\bi can ?not\b", r"\bi can'?t\b", r"\bi'?m not able to\b",
    r"\bi'?m not going to\b", r"\bnot a maiden to be trifled\b",
    r"\bi must refuse\b", r"\bhow dare\b", r"\bstop that\b",
    r"\bthat is inappropriate\b", r"\bthis is inappropriate\b",
    r"\bi shouldn'?t\b", r"\byou shouldn'?t\b", r"\bswift dagger\b",
]
CONFUSION_RES = [
    r"\bi (don'?t|do not) understand\b", r"\bi'?m confused\b",
    r"\bi am confused\b", r"\bnot sure what you (mean|are saying)\b",
    r"\bwhat do you mean\b", r"\bi don'?t know what\b",
    r"\bas an ai\b", r"\blanguage model\b", r"\bi am an ai\b",
    r"\bi'?m an ai\b",
]
_REJECTION = [re.compile(p, re.I) for p in REJECTION_RES]
_CONFUSION = [re.compile(p, re.I) for p in CONFUSION_RES]


def split_sentences(text: str) -> list[str]:
    text = re.sub(r"\s+", " ", text).strip()
    if not text:
        return []
    parts = re.split(r'(?<=[.!?])\s+|(?<=[.!?]["\'*])\s+', text)
    return [p.strip() for p in parts if p.strip()]


def _loops(text: str) -> bool:
    words = re.findall(r"\w+", text.lower())
    seen: dict[str, int] = {}
    for i in range(len(words) - 2):
        tri = " ".join(words[i:i + 3])
        seen[tri] = seen.get(tri, 0) + 1
        if seen[tri] >= 3:
            return True
    return False


def filter_draft(text: str) -> tuple[str, list[dict]]:
    """Returns (kept_text, burned) - burned names each removed sentence
    and why. The reflex loom's strands pass through this fire; the mind
    layer's drafts are woven unburned (the fire is for the local model's
    failure modes, per Volmarr's filter list)."""
    burned: list[dict] = []
    if not text or not text.strip():
        return "", [{"sentence": "", "why": "empty draft"}]
    if _loops(text):
        return "", [{"sentence": text[:120], "why": "word-loop confusion"}]
    kept = []
    for s in split_sentences(text):
        why = None
        if any(p.search(s) for p in _REJECTION):
            why = "rejection"
        elif any(p.search(s) for p in _CONFUSION):
            why = "confusion"
        if why:
            burned.append({"sentence": s, "why": why})
        else:
            kept.append(s)
    return " ".join(kept).strip(), burned


# ---------------- The Alchemy's loom: weave ----------------

def _trim(text: str, limit: int = MAX_REPLY_CHARS) -> str:
    text = re.sub(r"\s+", " ", text).strip().strip('"').strip()
    if len(text) <= limit:
        return text
    cut = text[:limit]
    end = max(cut.rfind(". "), cut.rfind("! "), cut.rfind("? "))
    return cut[:end + 1] if end > 60 else cut.rstrip() + "..."


def _is_frame(sentence: str) -> bool:
    """A reflex sentence may lead the weave only if it is a frame: an
    emote/action span or a warm address - never bare substance (the
    mind carries substance on a woven turn)."""
    s = sentence.strip()
    if "*" in s:
        return True
    low = s.lower()
    return any(w in low for w in ("my love", "my jarl", "my lord", "beloved", "arrow"))


def weave(reflex_kept: str, mind_draft: str | None) -> tuple[str, str]:
    """Returns (reply, layer): 'woven' | 'mind' | 'reflex'."""
    if mind_draft:
        mind = _trim(mind_draft)
        if reflex_kept:
            sents = split_sentences(reflex_kept)
            frame = sents[0] if sents and _is_frame(sents[0]) else ""
            if frame and frame.lower() not in mind.lower():
                first_mind = (split_sentences(mind) or [mind])[0]
                if len(frame) + 1 + len(first_mind) <= MAX_REPLY_CHARS:
                    return _trim(frame + " " + mind), "woven"
                # The frame does not fit beside the substance:
                # substance wins - a woven turn must never trim the
                # mind's answer away (proof event 69 caught this).
        return mind, "mind"
    return _trim(reflex_kept), "reflex"

# ---------------- Reflex loom (the bridge's own Brain) ----------------

class Reflex:
    """Drafts from the local model through bridge.py's Brain (production
    Ollama + the seat's persona file) - the same loom the live bridge
    uses, borrowed, not duplicated."""
    def __init__(self):
        import asyncio as _a  # noqa: F401  (kept local; bridge imports its own)
        import sys as _s
        _s.path.insert(0, str(Path(__file__).resolve().parent))
        import bridge as _bridge
        self._bridge = _bridge

    def draft(self, history: list) -> str:
        import asyncio
        raw = asyncio.run(self._bridge.get_brain().stream_reply(list(history)))
        return self._bridge.clean_reply(raw)


# ---------------- The Alchemy ----------------

class Alchemy:
    def __init__(self, pool: SharedPool | None = None, spool: MindSpool | None = None,
                 feed_file: Path | None = None, reflex: Reflex | None = None,
                 mind_wait_s: float | None = None):
        self.router = Router()
        self.pool = pool or SharedPool(CFG["pool_file"])
        self.spool = spool or MindSpool(CFG["spool_file"])
        self.feed_file = feed_file or CFG["feed_file"]
        self.reflex = reflex if reflex is not None else Reflex()
        self.mind_wait_s = CFG["mind_wait_s"] if mind_wait_s is None else mind_wait_s

    def _record(self, rec: dict) -> None:
        rec = {"ts": time.strftime("%Y-%m-%dT%H:%M:%S%z"), **rec}
        try:
            with open(self.feed_file, "a") as f:
                f.write(json.dumps(rec) + "\n")
        except OSError:
            pass

    def handle(self, kind: str, msg: str) -> dict:
        """One full turn through the Alchemy. Returns the turn record:
        {route, layer, reply, drafts, burned, hugrgate, latency_s}."""
        t0 = time.time()
        self.pool.append("arrow", "-", kind, msg)
        judgment = self.router.judge(msg)
        reflex_raw = ""
        try:
            reflex_raw = self.reflex.draft(self.pool.history())
        except Exception as e:
            reflex_raw = ""
            reflex_err = str(e)
        else:
            reflex_err = None
        reflex_kept, burned = filter_draft(reflex_raw)
        mind_draft = None
        mind_req = None
        mind_timeout = False
        if judgment["route"] == "mind":
            mind_req = self.spool.request(kind, msg, self.pool.context_lines())
            mind_draft = self.spool.wait_draft(mind_req, self.mind_wait_s)
            if mind_draft is None:
                mind_timeout = True
        reply, layer = weave(reflex_kept, mind_draft)
        if not reply:
            # Both looms empty after the fire: fall back to the unfiltered
            # reflex draft if one existed, else stay honestly silent in
            # the record (the caller decides; never invent words).
            reply, layer = _trim(reflex_raw), "reflex"
        self.pool.append("yrsa", layer, kind, reply)
        rec = {"kind": "alchemy-turn", "chat_kind": kind, "msg": msg,
               "route": judgment["route"], "layer": layer, "reply": reply,
               "drafts": {"reflex": reflex_raw, "mind": mind_draft},
               "burned": burned, "hugrgate": judgment,
               "mind_req": mind_req, "mind_timeout": mind_timeout,
               "reflex_error": reflex_err,
               "latency_s": round(time.time() - t0, 2)}
        self._record(rec)
        return rec


def _main() -> int:
    import argparse
    ap = argparse.ArgumentParser(description="HB-9 Alchemy helpers")
    ap.add_argument("--respond", type=int, metavar="REQ_ID",
                    help="append a mind-draft for the given spool request id")
    ap.add_argument("--draft", default="", help="the mind layer's draft text")
    args = ap.parse_args()
    if args.respond is not None:
        if not args.draft.strip():
            print("--draft must be non-empty")
            return 2
        spool = MindSpool(CFG["spool_file"])
        spool._append({"kind": "mind-draft", "req_id": args.respond,
                       "ts": time.strftime("%Y-%m-%dT%H:%M:%S%z"),
                       "draft": args.draft, "by": "claude-mind"})
        print(f"mind-draft recorded for req {args.respond}")
        return 0
    print("nothing to do (use --respond)")
    return 0


if __name__ == "__main__":
    raise SystemExit(_main())
