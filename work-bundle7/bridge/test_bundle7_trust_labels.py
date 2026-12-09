#!/usr/bin/env python3
"""Bundle 7 regression tests: trust labels are UUID-governed.

Covers (1) IM Jarl-name + wrong UUID rejected; (2) IM Jarl-name +
NO UUID rejected and no ARROW_UUID stamped anywhere; (3) IM correct
UUID + different display name accepted; (4) Thor speaker label is
UUID-first with kind + display name, spoofed names cannot lead;
(5) Core source_kind / stamp fields pass through feed records
verbatim, including "unknown", with fallback only when absent.
Imports ONLY the worktree modules (sys.path pinned below).
"""
from __future__ import annotations
import json, os, sys, tempfile, unittest
from pathlib import Path

WORKTREE = Path(__file__).resolve().parent
sys.path.insert(0, str(WORKTREE))
_TMP = tempfile.mkdtemp(prefix="bundle7-tests-")
os.environ.setdefault("HEIMDALL_BRIDGE_DIR", _TMP)

import bridge as B
import thor as T
import bridge_alchemy_thor as BAT

STRANGER_UUID = "11111111-1111-4111-8111-111111111111"

def fresh_bridge():
    d = Path(tempfile.mkdtemp(dir=_TMP))
    feed = B.Feed(d / "events-feed.jsonl")
    return B.Bridge(feed), feed, d / "events-feed.jsonl"

class TestBridgeIM(unittest.TestCase):
    def test_1_wrong_uuid_rejected_no_record(self):
        br, feed, _ = fresh_bridge()
        turn = br.classify({"event": "IMReceived", "from": B.ARROW_NAME,
                            "from_uuid": STRANGER_UUID, "msg": "hej"})
        self.assertIsNone(turn)
        self.assertEqual(list(feed.records), [])

    def test_2_no_uuid_rejected_no_stamped_arrow_uuid(self):
        br, feed, path = fresh_bridge()
        for ev in ({"event": "IMReceived", "from": B.ARROW_NAME, "msg": "hej"},
                   {"event": "IMReceived", "from": B.ARROW_NAME,
                    "from_uuid": "", "msg": "hej"}):
            self.assertIsNone(br.classify(ev))
        self.assertEqual(list(feed.records), [])
        on_disk = path.read_text() if path.exists() else ""
        self.assertNotIn(B.ARROW_UUID, on_disk)

    def test_3_correct_uuid_different_name_accepted(self):
        br, feed, _ = fresh_bridge()
        turn = br.classify({"event": "IMReceived", "from": "Totally Other Name",
                            "from_uuid": B.ARROW_UUID, "msg": "hej Jarl"})
        self.assertIsNotNone(turn)
        self.assertEqual(turn.kind, "im")
        rec = list(feed.records)[-1]
        self.assertEqual(rec["from_uuid"], B.ARROW_UUID)
        self.assertEqual(rec["from"], "Totally Other Name")

class FakeReflex:
    def __init__(self): self.hist = None
    def draft(self, hist): self.hist = hist; return "Hej, welcome to the fire."
class FakeRouter:
    def judge(self, msg): return {"route": "reflex"}
class FakeThor:
    def evaluate(self, uuid, name, kind, msg):
        return {"gate": "pass", "tier": "STRANGER", "attempts": [],
                "alignment": "neutral", "hugrgate": None}

def make_alchemy(tmp):
    alc = T.ThorAlchemy.__new__(T.ThorAlchemy)
    alc.thor = FakeThor()
    alc.pool = T.ThorPool(Path(tmp) / "pool.jsonl")
    alc.router = FakeRouter()
    alc.reflex = FakeReflex()
    alc.spool = None; alc.mind_wait_s = 0.01
    alc._record = lambda rec: None
    return alc

class TestThorSpeakerLabel(unittest.TestCase):
    def test_4_label_uuid_first_kind_and_display_name(self):
        label = T.speaker_label(B.ARROW_UUID, "avatar", "Arrow SpiritWeaver")
        self.assertEqual(label, f"{B.ARROW_UUID} [avatar] Arrow SpiritWeaver")
        self.assertTrue(label.startswith(B.ARROW_UUID))

    def test_4_spoofed_name_stranger_uuid_labels_as_stranger(self):
        with tempfile.TemporaryDirectory(dir=_TMP) as tmp:
            alc = make_alchemy(tmp)
            rec = alc.handle_speaker("chat", "Lovely evening.",
                                     STRANGER_UUID, "Arrow SpiritWeaver")
            entry = alc.pool.entries[0]
            self.assertEqual(entry["speaker"],
                             f"{STRANGER_UUID} [avatar] Arrow SpiritWeaver")
            self.assertTrue(entry["speaker"].startswith(STRANGER_UUID))
            framing_hist = alc.reflex.hist
            self.assertIn(STRANGER_UUID, framing_hist[-1][1])
            self.assertIn("[The speaker is " + STRANGER_UUID, framing_hist[-1][1])

    def test_4_missing_uuid_label_is_honest(self):
        label = T.speaker_label("", "avatar", "Some Name")
        self.assertEqual(label, "unknown-uuid [avatar] Some Name")
        self.assertFalse(label.startswith("Some Name"))

class FakeEvalThor:
    def evaluate(self, uuid, name, kind, msg):
        return {"tier": "STRANGER", "attempts": [], "alignment": "neutral", "gate": "pass"}
class FakeAlchemy: thor = FakeEvalThor()

def fresh_thor_bridge():
    d = Path(tempfile.mkdtemp(dir=_TMP))
    feed = B.Feed(d / "events-feed.jsonl")
    br = BAT.ThorBridge.__new__(BAT.ThorBridge)
    br.feed = feed; br.alchemy = FakeAlchemy()
    return br, feed

STAMP = {"source_kind": "unknown", "speaker_uuid": STRANGER_UUID,
         "username": "some.user", "display_name": "Some Name",
         "source_uuid_scope": "avatar"}

class TestFeedPassThrough(unittest.TestCase):
    def test_5_chat_stamp_verbatim_including_unknown(self):
        br, feed = fresh_thor_bridge()
        ev = {"event": "ChatReceived", "type": "Normal", "from": "Some Name",
              "from_uuid": STRANGER_UUID, "msg": "hej", **STAMP}
        turn = br.classify(ev)
        self.assertIsNotNone(turn)
        rec = list(feed.records)[-1]
        for k, v in STAMP.items(): self.assertEqual(rec[k], v, k)
        self.assertEqual(rec["speaker_kind"], "unknown")  # never guessed over
        self.assertEqual(turn.stamp, STAMP)
        self.assertEqual(turn.speaker_kind, "unknown")

    def test_5_im_and_group_stamp_verbatim(self):
        br, feed = fresh_thor_bridge()
        br.classify({"event": "IMReceived", "from": "Some Name",
                     "from_uuid": STRANGER_UUID, "msg": "hej", **STAMP})
        rec = list(feed.records)[-1]
        for k, v in STAMP.items(): self.assertEqual(rec[k], v, k)
        br.classify({"event": "GroupIMReceived", "from": "Some Name",
                     "from_uuid": STRANGER_UUID, "group_uuid": "g-1",
                     "msg": "hej all", **STAMP})
        rec = list(feed.records)[-1]
        self.assertEqual(rec["kind"], "group_im")
        for k, v in STAMP.items(): self.assertEqual(rec[k], v, k)

    def test_5_object_record_stamp_wins_over_object_guess(self):
        br, feed = fresh_thor_bridge()
        br.classify({"event": "ChatReceived", "type": "OwnerSay",
                     "from": "Gadget", "from_uuid": STRANGER_UUID,
                     "msg": "beep", **STAMP})
        rec = list(feed.records)[-1]
        self.assertEqual(rec["kind"], "thor")
        self.assertEqual(rec["source_kind"], "unknown")
        self.assertEqual(rec["speaker_kind"], "unknown")

    def test_5_fallback_when_core_stamp_absent(self):
        br, feed = fresh_thor_bridge()
        br.classify({"event": "ChatReceived", "type": "Normal",
                     "from": "Some Name", "from_uuid": STRANGER_UUID, "msg": "hej"})
        rec = list(feed.records)[-1]
        self.assertNotIn("source_kind", rec)
        self.assertEqual(rec["speaker_kind"], "avatar")
        br.classify({"event": "ChatReceived", "type": "OwnerSay",
                     "from": "Gadget", "from_uuid": STRANGER_UUID, "msg": "beep"})
        rec = list(feed.records)[-1]
        self.assertEqual(rec["speaker_kind"], "object")

if __name__ == "__main__":
    unittest.main(verbosity=2)
