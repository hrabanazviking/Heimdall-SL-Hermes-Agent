# HB-17 Volume 3 — Modem World deeper sweep (slice 4): REPORT

Source: Modem World (modemworld.me, Inara Pey), RSS feed pages 11-30.
Gate: SAME HugrGate gate as vol. 2 — tools/modemworld_gate.py, consumer
'heimdall-world-knowledge', reflexes mw-file/mw-skip, v3 category-evidence
features unchanged. Harvester: tools/harvest_modemworld_vol3.py (vol. 2
record shapes verbatim). STAGING ONLY — main data files untouched
(verified from disk after the run: modemworld_knowledge.jsonl 184,
modemworld_triage.jsonl 200, location_reviews.jsonl 77, unchanged).
Pictures referenced by URL only, never copied.

## Coverage
- Feed pages covered: 11-30 (all 20 pages fetched, 20 posts each).
- Gross examined: 400 posts.
- DUPLICATES: 40 posts (feed pages 17-19 in this run; vol. 2 file indices
  21-60) were already examined/filed in vol. 2 — the WordPress RSS
  ?paged= ordering shifted between the vol. 2 run and this run, so one
  40-post block reappeared deeper in the feed. No duplicates within this
  run. The 40 were REMOVED from all three staging files below, so the
  staged files are merge-ready with zero overlap against vol. 2.
- Net-new examined: 360 posts (pages 11-16 and 19-30 in full, page 17
  partially, page 18 entirely duplicate).
- Date range covered (net-new): 2025-05-25 to 2026-07-17.
- Stopped at page 30 per the bounded pass plan. SL coverage had NOT
  thinned: 87.2% of net-new posts filed (vol. 2: 92%). Older pages
  remain rich; pages 31+ are a viable future slice.

## Counts (net-new, as staged)
- Examined: 360
- Filed (knowledge_new.jsonl): 314
  - domain general: 163
  - domain locations: 99
  - domain culture: 52
- Location reviews (location_reviews_new.jsonl): 99
  (98 of 99 carry at least one extracted SLurl; review-sourced,
  source_type community_described, reviewer Inara Pey (Modem World))
- Filtered out: 46
  - astronomy_space (Space Sunday series): 42
  - other_non_sl: 4
    - 'Looking at the Bellisseria Commercial Districts' (2026-03-26) —
      gate skip, score=2: thin feed description; arguably a gate miss
      (Bellisseria place post), verdict stands per the shared gate.
    - 'A short personal note and apology' (2026-01-12) — personal/blog
      meta post, correctly non-SL-content.
    - 'Firestorm 7.2.2 release overview' (2025-11-12) — gate skip,
      score=2; arguably a gate miss (viewer release), verdict stands.
    - 'The Grauland Cluster in Second Life' (2025-09-20) — gate skip,
      score=1 despite the SL title; thin description. Arguably a gate
      miss, verdict stands per the shared gate.
- Gross counts before dedupe: examined 400, filed 348, filtered 52
  (astronomy 48, other 4), location reviews 107.

## Files (this staging folder)
- knowledge_new.jsonl — 314 lines
- location_reviews_new.jsonl — 99 lines
- triage_new.jsonl — 360 lines (every net-new verdict + HugrGate reason;
  each row carries feed_page and filter_class)
- run.log — per-page harvest log
