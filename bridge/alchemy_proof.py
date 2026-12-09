#!/usr/bin/env python3
"""HB-9 offline proof: replay REAL Arrow events from the bridge's
 events-feed.jsonl through the Alchemy. No Core sockets are touched -
 nothing is sent in-world. The reflex loom is the real production
 Brain (Ollama gemma4-e4b-heretic + the seat persona); HugrGate is the
 real triage + HG-T4 code; the mind loom is the real mind layer,
 answering through the same mind-spool the live deployment will use
 (drafts supplied during the run by the coordinator, as Muse).

Env (run.sh roads): HEIMDALL_BRIDGE_OLLAMA_URL, HEIMDALL_BRIDGE_MODEL,
ALCHEMY_POOL_FILE / ALCHEMY_SPOOL_FILE / ALCHEMY_FEED_FILE pointed at
the proof dir, ALCHEMY_MIND_WAIT_S generous for the interactive run.
"""
from __future__ import annotations
import argparse, json, sys, time
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import alchemy as A


def load_feed(path: Path) -> list[dict]:
    out = []
    for line in path.read_text().splitlines():
        try:
            out.append(json.loads(line))
        except json.JSONDecodeError:
            continue
    return out


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--feed", default=str(Path.home() / "heimdall" / "bridge" / "events-feed.jsonl"))
    ap.add_argument("--events", default="62,23,69,71",
                    help="comma-separated feed ids of Arrow in-records to replay")
    args = ap.parse_args()
    feed = load_feed(Path(args.feed))
    by_id = {r.get("id"): r for r in feed
             if r.get("direction") == "in" and r.get("kind") in ("chat", "im")}
    pool = A.SharedPool(A.CFG["pool_file"])
    alc = A.Alchemy(pool=pool)
    results = []
    for eid in [int(x) for x in args.events.split(",") if x.strip()]:
        rec = by_id.get(eid)
        if rec is None:
            print(f"PROOF event {eid}: NOT FOUND in feed", flush=True)
            results.append({"event": eid, "ok": False, "why": "not in feed"})
            continue
        folded = pool.seed_from_feed(Path(args.feed), upto_id=eid)
        print(f"PROOF event {eid} ({rec['kind']}): {rec['msg']!r} "
              f"[pool folded {folded} earlier real records]", flush=True)
        turn = alc.handle(rec["kind"], rec["msg"])
        print(f"PROOF event {eid} -> route={turn['route']} layer={turn['layer']} "
              f"latency={turn['latency_s']}s burned={len(turn['burned'])} "
              f"reply={turn['reply']!r}", flush=True)
        results.append({"event": eid, "ok": bool(turn["reply"]),
                        "route": turn["route"], "layer": turn["layer"],
                        "reply": turn["reply"], "burned": turn["burned"],
                        "mind_timeout": turn["mind_timeout"]})
    # Filter demonstration over every real reflex reply in tonight's feed,
    # plus the stern sentence quoted verbatim in the campaign ledger's
    # tone note (a real observed llama-era output, 2026-12-07 21:34 EST).
    burns = []
    for r in feed:
        if r.get("kind") == "answer" and r.get("bridge_reply"):
            kept, burned = A.filter_draft(r["bridge_reply"])
            if burned:
                burns.append({"reply": r["bridge_reply"], "burned": burned})
    quoted = ("Your mirth would be well-balanced by a swift dagger in the "
              "shoulder, my love. I shall not be trifled with.")
    kept_q, burned_q = A.filter_draft(quoted)
    print(f"PROOF filter: {len(burns)} of tonight's real reflex replies "
          f"carried burnable sentences; ledger-quoted stern reply -> "
          f"kept={kept_q!r} burned={burned_q}", flush=True)
    verdict = {"results": results, "filter_feed_burns": burns,
               "filter_quoted_kept": kept_q, "filter_quoted_burned": burned_q}
    out = A.CFG["feed_file"].with_name("proof-verdict.json")
    out.write_text(json.dumps(verdict, indent=2))
    print(f"PROOF DONE -> {out}", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
