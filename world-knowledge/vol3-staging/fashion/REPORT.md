# HB-17 Volume 3, slice 11 (ADDITION) — FASHION domain: REPORT

Staging only. Nothing in `data/` was touched. Domain `fashion` throughout;
entry schema identical to the book. Every examined post was run through the
HugrGate gate pattern reused from `tools/modemworld_gate.py` (consumer
`heimdall-world-knowledge`, reflexes mw-file/mw-skip over the same
deterministic SL-relevance features), then through a manual fashion filter:
pure promotion / product showcases with no reusable craft or system knowledge
filter out, reason logged per post in each blog's `triage.jsonl`. Pictures
referenced by URL only; none copied. Cross-checked against
`data/knowledge.jsonl` (118 entries) and all vol3-staging (incl.
avatar-craft, which owns body/head merchant internals — this slice files
styling/photography/system only; Strawberry Singh's tutorial tradition,
already filed in blogs/strawberry-singh, is NOT duplicated — this slice
builds past it to the wider fashion blogosphere).

## Gate behaviour on fashion material (stated plainly)
The ModemWorld gate's features reward place/destination vocabulary; fashion
and photography posts score low on it, so gate-file counts are small even
for excellent blogs (CAZIMI and It's Only Fashion: 0 gate-files in feed).
Verdicts were therefore two-stage, exactly as in the blogs slice: gate
verdict + manual knowledge filter, both logged. One manual OVERRIDE is
preserved: CAZIMI's 2019 photo guide (gate skip, filed — see its triage row
and the entry's source_note). DeuxLooks had the highest gate-file rate
(17/20) because its credits are dense with SL platform terms.

## Census — confirmed (12)
| Blog | Slug | Verified |
|---|---|---|
| JuicyBomb (Gogo) | juicybomb | LIVE (blogging since 2007). Feed captcha-walled from the harvest machine (sgcaptcha interstitial saved in raw/); content verified via search cache. |
| It's Only Fashion (Cajsa Lilliehook, founded 2008 with Gidge Uriza) | itsonlyfashion | LIVE feed fetched Dec 2026. |
| iHeartSL | iheartsl | LIVE feed. Launched 2008, longest-running SL fashion/community feed (its own claim, repeated by FeedSpot + Linden wiki). Aggregator, not a single-author blog — filed as system. |
| Chic at Phil's Place (Chic Aeon) | chic-at-phils | LIVE feed. Since 2008, 6000+ posts. |
| Fabulously Free in SL | fabfree | LIVE feed. Since 2007, free/under-L$75 finds. |
| DeuxLooks | deuxlooks | LIVE feed. Curated/selective fashion & beauty. |
| The Glamour Sauce (Kess Crystal) | glamour-sauce | LIVE feed (since 2015). Feed posts all gate+filter-skipped as showcases; census-confirmed, 0 entries — its knowledge is the showcase form already filed via IOF/DeuxLooks. |
| Sasy Scarborough (SasyPants) | sasy-scarborough | LIVE feed. Tutorial tradition back to the 2011 alpha tutorial. |
| Kultivate Magazine (formerly Windlight Magazine, 2015) | kultivate | LIVE feed. Named publication → open_web for its institution entry; its photography columns filed community_described as resident teaching. |
| CAZIMI (designer blog) | cazimi | LIVE feed. One deep photo guide filed (manual override). |
| Second Life Syndicate | sl-syndicate | LIVE feed. Event/sales calendar infrastructure — filed as system, not as a personal blog. |
| Seraphim | seraphim | Already censused in blogs slice; re-triaged here (15 feed posts, all promotion, all filtered) and used only for the gallery-method system entry, cross-referenced, not duplicated. |

## Census — dropped (4)
| Candidate | Why dropped |
|---|---|
| Mesh Body Addicts | Dead as a blog: feed URL returns an HTML redirect page, not RSS (raw/ evidence). Its body-review remit is also avatar-craft's, not this slice's. |
| Fashion Feed of SL / Virtual Fashion Feed | Historical aggregators named on the 2011 Linden wiki Discover page; no live feed verified this harvest — superseded by iHeartSL. |
| Wretch Blog | Pure store blog (creator's own full-perm mesh products) — dropped per brief's pure-store rule. |
| Strawberry Singh | Not dropped — already filed in blogs slice; excluded here to avoid duplication, per brief. |

## Per-blog counts (from triage.jsonl on disk)
| Blog | Examined | Gate+filter filed (triage) | Filtered |
|---|---:|---:|---:|
| juicybomb (search cache) | 4 | 2 | 2 |
| itsonlyfashion | 10 | 0 | 10 |
| iheartsl | 20 | 5 | 15 |
| chic-at-phils | 25 | 1 | 24 |
| fabfree | 25 | 4 | 21 |
| deuxlooks | 20 | 17 | 3 |
| glamour-sauce | 10 | 0 | 10 |
| sasy-scarborough | 10 | 4 | 6 |
| kultivate | 25 | 1 | 24 |
| cazimi | 11 (10 feed + 1 override) | 1 | 10 |
| sl-syndicate | 10 | 1 | 9 |
| seraphim | 15 | 0 | 15 |
| meshbodyaddicts | 1 | 0 | 1 |
| **Total** | **186** | **36** | **150** |
Triage-file ≠ entries: entries are curated knowledge units, often synthesised
from a blog's examined body of work (or a specific post read in full via
search cache) rather than one-per-post. Filtered reasons, by kind: product/
event promotion (all Seraphim, most iHeartSL syndication, Glamour Sauce),
showcase posts with no reusable craft, and gate-skips on photo/fashion
vocabulary (logged per post).

## Entries filed: 25 (entries.jsonl, schema-validated, no title dup vs main book)
- **Styling (8):** stylecards; proportion & shape; alpha & layering; BOM uniqueness; assembling a look (dated 2015 worked example); budget/free styling; mixing sources + demo warning; DeuxLooks curation.
- **Photography (8):** Phototools Camera; zoom/distortion; 3-point prim lighting; depth of field; WindLight copying & credit (dated, EEP succession stated); cropping/composition (Cajsa); poses & shooting animation; Kultivate institution.
- **System (8):** iHeartSL feed; monthly event cycle; weekend sales; event galleries method; review-copy protocol (2011, dated); becoming a blogger (2017); Hair Fair charity anchor; how trends move (hive mind).
- **Dated trend (1):** weekend-sale price-creep debate, filed strictly as 2023 sentiment.

## Dated-trend handling (TIME-STAMP LAW)
Every trend/price/date entry carries its WHEN in summary and source_note:
event dates and sale price bands are the Dec 2026 listings (recheck warning
included), the price-creep debate is labelled 2023, the WindLight-copying and
review-copy entries are labelled 2016/2011 with their modern successors
(EEP; Enquirer 2017) stated, and the 2015 styling/photography worked example
is filed as a dated example of a durable method. Durable craft (Phototools,
DoF, cropping, proportion, stylecards, BOM stacking) is filed as durable.
No old post's fashion is presented as today's.

## Files
`vol3-staging/fashion/entries.jsonl` (25) · per-blog `triage.jsonl` in
`vol3-staging/fashion/<slug>/` · raw feeds in `vol3-staging/fashion/raw/`.
