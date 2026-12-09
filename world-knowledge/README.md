# Heimdall World Knowledge (HB-17)

A UNIVERSAL Second Life knowledge database, shared by every character who
uses Heimdall. Separate from the per-character hoards (HB-14): what lives
here is world knowledge, not one character's experience of it.

Built 2026-12-08 (Volmarr's orders, voice call ~21:50-21:51 EST, source
refinement ~21:52 EST). Every entry traces to a real fetched source; the
source URL and source type are stored on every record. No mock data.

## Source marking (strict)

- `linden_official` - secondlife.com, the Knowledge Base, Linden support.
- `linden_wiki_community` - wiki.secondlife.com: Linden-owned and hosted,
  community-edited. Linden-hosted is not Linden-certified; the LSL Portal
  itself says it is a community effort.
- `community_described` - Linden's forums (community.secondlife.com) and
  other resident voice. Forum material is ALWAYS community-described,
  even when the poster is Linden staff (noted in the entry when so).
- `open_web` - non-Linden web sources, named per entry.

## Layout

- `data/locations.jsonl` - Destination Guide locations (domain: locations)
- `data/knowledge.jsonl` - general, scripting and culture knowledge entries
- `data/lsl_index.jsonl` - the LSL function/event/constant index
- `data/locations_changes.jsonl` - refresher diff log (append-only)
- `tools/fetch_destinations.py` - Destination Guide crawler (hand-run)
- `tools/build_locations.py` - raw crawl -> locations.jsonl
- `tools/refresh_locations.py` - re-fetch + diff (+ --apply to store)
- `tools/harvest_lsl.py` - LSL index harvester (MediaWiki API)
- `tools/knowledge_seed.py` - volume-1 knowledge entries (general+scripting)
- `worldk.py` - query CLI (stdlib python): counts / locations / location /
  topic / scripting

## The Destination Guide road (locations)

Linden Lab publishes the Destination Guide at https://secondlife.com/destinations
(server-rendered HTML, no login). 120 category/subcategory pages are linked
from the guide home. Each category page lists destination cards linking to
/destination/<slug> detail pages and paginates via ?<hash>_page=N links
embedded in the page (the crawler follows the page's own links, it does not
construct them). Each detail page carries the place name (title tag), a
description (meta description), a SLurl of the form
maps.secondlife.com/secondlife/<Region>/<x>/<y>/<z> (region + coordinates
are parsed from it), and maturity wording where present. The crawler
walks every category and every page, then fetches every detail page.
Polite rate: ~0.4 s between fetches plus page latency.

## Refresh (occasionally looking for changes)

HAND-RUN ONLY. No timer or service exists for this tree, and none may be
created without Volmarr's explicit word for that specific one.

    python3 tools/refresh_locations.py           # diff only, stored set kept
    python3 tools/refresh_locations.py --apply   # diff, then store the fresh set

Every run appends its diff (added / removed / changed slugs with field
old->new) to data/locations_changes.jsonl.

## Honest gaps (volume 1)

- Locations coverage and field completeness are stated in the HB-17 record
  in CAMPAIGN_STATE.md with the crawl's own counts; fields a detail page
  does not carry are stored as null, never invented.
- SLua: Linden's wiki page carries an Alpha warning and a Beta (Dec 2025)
  statement at once; both are recorded. No Linden source for a general-
  availability date was found in this sweep.
- A planned unified docs.secondlife.com and an lsl_definitions.yaml were
  found in Linden staff forum posts (community-described channel) - roads
  mapped for later volumes, not yet harvested.

## Volume 1 counts (verified from disk, 2026-12-08)

- Locations: 2,764 records — field completeness 2,764/2,764 on name,
  description, SLurl, region, maturity; zero fetch errors.
  Maturity: Moderate 1,744 · Adult 639 · General 381.
- Knowledge: 26 entries — general 13, scripting 6, culture 7.
  By source type: linden_official 9, linden_wiki_community 14,
  community_described 2, open_web 1.
- LSL index: 1,284 entries — functions 526, events 44, constants 693,
  types 7, keywords 5, flow control 9 (MediaWiki API enumeration;
  the wiki category page's "534 total" for Functions includes
  non-page members).
- Known enumeration gap: /destinations/fashion/clothing failed once
  with IncompleteRead during the final crawl; its listings largely
  appear under sibling categories too (places average 2.09 categories).
  The refresher re-walks it on every run.
- Volume 2 roads: forum-mined culture material from the HB-17 research
  crews; KB Private Regions / Linden Homes / Quickstart in full;
  LSL Constants already indexed (693) - function signature harvest is
  the next depth step; SLua guide/transpiler and docs.secondlife.com
  status checks.

---

## Volume 2 additions (2026-12-08, Volmarr refinements)

### BOUNDARY RULE — durable knowledge only (Volmarr, ~22:05 EST)
This book holds DURABLE knowledge only. Explicitly OUT, never filed here:
(1) in-world SEARCH results — frequently changing, session-scoped only;
(2) avatar PROFILES of people encountered — session awareness only.
Destination Guide locations stay IN (the durable official register);
search-found places stay OUT unless they arrive through a durable source.

### PLACEMENT LAW (Volmarr, ~22:30 EST)
ALL Heimdall work and data live on purplelongship under ~/heimdall/ —
this book, the per-character databases, everything. Never on the VM.
The coordinator's volume-1 research notes were staged on the VM; they
were moved here (notes/ROADS_AND_COUNTS.md byte-exact; notes/
lsl_categories.json regenerated from data/lsl_index.jsonl, its own
source) and the VM staging copies removed, 2026-12-08.

### Source hierarchy as pinned by Volmarr
- secondlife.com and lindenlab.com = Linden-official, top of the hierarchy.
  The canonical legal stack lives on lindenlab.com (/tos,
  /legal/community-standards, /legal/content-guidelines); the KB lives on
  community.secondlife.com (Linden-published = linden_official; resident
  forum posts there = community_described, always).
- wiki.secondlife.com = Linden's roof, pinned first-class by Volmarr;
  entries are Linden-official, noting where a page is resident-maintained
  (volume 1's finer 'linden_wiki_community' tag is preserved in its
  records and means exactly that: Linden's roof, community-edited page).
- community forums, Modem World, Firestorm publications = community_described.
- Volmarr's own teaching = volmarr_taught, never blended with the above.

### New in volume 2
- RULES domain (11 entries): the full Linden legal stack (ToS, SL Terms &
  Conditions, Content Guidelines, canonical Maturity KB, privacy rights,
  abuse procedure, Marketplace fee/listing policies, current Premium
  chart, Creation Portal note) + the Adult Content FAQ.
- Volmarr-taught (9 entries): parcel etiquette, ratings conduct,
  official-vs-lived layers, per-sim culture, roleplay separation, dress
  by setting, attention protocols, the nudity spectrum, SL-variant primacy.
- Culture deepened (+48 entries): SLetiquette (marked non-policy
  guidance), forum-consensus etiquette, land mechanics with DISAGREEMENTS
  preserved (orb warning times by jurisdiction, camming, script-lag),
  RP community convergence, commerce etiquette, and the subculture
  volume (Gor x3 variants, furry, BDSM, Viking x3, pagan, Hindu +
  background-only contrast, shopping, dance, conversation, sex geography,
  nudist distinction, IC/OOC strict-casual spectrum).
- Modem World (modemworld.me, Inara Pey) through the HugrGate gate
  (tools/modemworld_gate.py — the same real HugrGate pattern as HB-14,
  consumer 'heimdall-world-knowledge'): 200 posts examined (feed pages
  1-10), 184 filed, 16 filtered out — the filtered 16 are exactly her
  'Space Sunday' astronomy series. Every verdict logged with its reason
  in data/modemworld_triage.jsonl. data/modemworld_knowledge.jsonl (184),
  data/location_reviews.jsonl (77 review-sourced destination entries,
  74 with SLurls extracted; pictures referenced by URL, never copied).
  Gate calibration history is honest: v1/v2 thresholds false-skipped her
  SL meeting summaries; v3 counts category evidence and passes audit
  both ways (no SL-looking skips, all astro skips correct).
- Firestorm publications (14 entries, community_described): the viewer
  most residents use — AO, Bridge, Phototools, preprocessor, RLVa,
  support culture. LIMIT: firestormviewer.org is Cloudflare-gated and
  its wiki returned 403 to the research fetcher; entries are grounded
  in indexed/quoted Firestorm text, flagged in each entry; deep-page
  verification is a named follow-up. HB-16 flags passed to the record:
  the preprocessor is described as Boost::Wave-based (component
  fslslpreproc); Bridge LSL script versioning; Omnifilter/CmdLine docs.
- Second Life Lua (data/lua_index.jsonl, 4 wiki pages): Linden names the
  language 'Second Life Lua' on the pinned Lua_Alpha page — the Alpha
  programme page states it has entered its Beta phase in December 2025
  and is based on Luau. LSL Portal and Lua_Alpha stand as the two pinned
  roots, both languages with full standing.
- Locations cross-check (locations crew): the viewer floater loads these
  same pages with ?ctx=viewer (byte-identical HTML; the distinction is
  client-side chrome-hiding); the in-viewer subset is hand-picked and
  rotating per Linden's KB — no separate feed exists. A second official
  road, Second Life Search (search.secondlife.com, collection
  'destinations'), cross-checks places and gives Location as plain text.
  An independent crew crawl counted 2,792 unique slugs vs this book's
  2,764 stored — a 28-place gap, unexplained but bounded (crawl timing
  and two known transient page losses in the build pass are the
  candidates); the stored set was NOT silently overwritten; the
  refresher reconciles over time. Known gap: the /subcategory/<slug>
  URL space is uncrawled; any place linked only from a subcategory
  bubble would be missed by both counts.

### Refresher — cron-ready contract
Single entry point, no prompts, idempotent, quiet on no-change runs:
  python3 tools/refresh_locations.py --apply --quiet
Exit codes: 0 success (changed or not), 2 fetch failure, 3 stored data
missing/corrupt. Full diffs go to data/locations_changes.jsonl; --verbose
prints every change. NO schedule was created by HB-17 — the recurring
schedule is set by the main agent under Volmarr's word alone.

## Volume 3 additions (2026-12-08/09, Volmarr order ~23:25 EST)

Merged centrally from `vol3-staging/` (per-slice REPORT.md files and MERGE_LOG.md live there). Verified counts after merge (worldk.py): locations 2,764 (unchanged — see reconciliation below) · knowledge.jsonl 424 (was 118; +307 appended, 1 superseded) · Modem World knowledge 498 (was 184) · location reviews 176 (was 77) · LSL index 1,284 · Second Life Lua index 4.

- **Policies:** all 17 incorporated Linden policies harvested full-text (8 direct, 6 wiki Official via Wayback, Maturity KB + Marketplace via crawls/Wayback); raw texts in staging. The vol-2 title-level ToS summary row was superseded by the full-text harvest entry. Caveat: Fee Schedule figures are the 2010 Wayback text — categories current, prices not.
- **Destinations reconciliation:** the /subcategory/ space is a link alias, not a separate listing space (direct fetches 404; canonical form is /destinations/<parent>/<sub>). All 69 canonical subcategory pages crawled: 1,922 slugs, 100% already stored, 0 new. The 28-place gap (2,792 cross-crawl vs 2,764 stored) is explained by transient page losses in enumeration passes (fetch.log IncompleteRead records) plus crawl timing/churn; the 2,792 slug list survives nowhere on disk, so the 28 cannot be named. Stored set proven stable at 2,764 across three independent enumerations.
- **Firestorm:** deep-page verification attempted on ten legitimate roads from this machine — all stopped at Cloudflare Turnstile. Verdict 0 verified / 0 corrected / 14 UNVERIFIED; entries keep their LIMIT flags. Only a human at the live-desktop browser can likely pass; recorded as a human-present task, not a batch road.
- **Firestorm verification follow-up (2026-12-09):** completed by live read on Volmarr's own desktop browser (his word, 2026-12-09) - 10 entries verified, 4 corrected and verified (Bridge Move-To claim removed; Three-Version blocking rule updated to the current no-block/support-refusal policy; Jira entry re-scoped and retitled; RLVa enable path corrected to the Extras tab), 0 still unreachable. All 14 LIMIT flags cleared; full record in vol3-staging/firestorm/VERIFICATION_2026-12-09.md; backup data/knowledge.jsonl.bak-firestorm-verify-2026-12-09.
- **Modem World deeper:** feed pages 11-30; 360 net-new examined, 314 filed, 46 filtered (42 astronomy), 99 location reviews; a 40-post duplicate block vs vol. 2 was caught and removed. Pages 31+ remain viable (SL coverage had not thinned).
- **Culture:** +41 entries from 41 new sources; BDSM broadened from 1 community to 4 named ones. Plus the roleplay-forms cluster filed the same night: forms taxonomy (strict/para/casual/soulplay), quality-by-form, community etiquette standards, names custom.
- **Creation Portal:** crawled (18 pages, sitemap 3,152 URLs mapped); 16 entries. No mesh/Blender/texture docs are hosted there; docs.secondlife.com does not resolve and is not linked — dropped.
- **Building Methods (new domain, 73 building entries total):** 59 research entries (SL 24 / OpenSim 10 / both 8 in the main file, +17 forum-mined) + 3 house-materials teachings. Forum harvest entry point: Building and Texturing Forum (301); link-graph in the slice REPORT.
- **Avatar Craft (new domain, 65 entries):** the layered stack (shape/body/head/skin/AO), LeLutka/Maitreya/Legacy named-merchant studies (incl. the Lara Mesh Body Help hub), AO layer research, 9 preserved disagreements, and Volmarr's own appearance-preference guides filed as volmarr_taught with his body ordering (Legacy 1st, Maitreya 2nd, old Lara over LaraX).
- **Fashion (new domain, 27 entries):** 12-blog census, 186 posts examined; trends time-stamped per source.
- **Resident blogs (new source class):** 21 entries across 11 blogs + Volmarr's hand-picked TU Dublin module blog studied in full: 319 posts examined, 41 entries.
- **OpenGrid:** 9 entries — Volmarr's teachings (5) + verified Hypergrid (travel), Gloebit (currency) and Kitely Market (delivery). Gorean-grid-specific customs remain a NAMED FUTURE HARVEST, to be gathered when a seat actually visits; nothing invented.
- **Boundary (Volmarr ~23:46 EST):** the book holds world knowledge only; per-avatar material encountered was routed out (vol3-staging/PER_AVATAR_ROUTED.md).
- **General additions:** communication-kinds (system/avatar/object) and UUID-anchored identity entries.

## Marketplace study (2026-12-09)

- **22 entries filed:** 9 linden_official mechanics (overview, search, listing anatomy, delivery, redelivery, reviews, fees, selling, navigation craft) + 3 community_described practice entries (demos, Marketplace-vs-in-world, shopper cautions) in commerce; 10 brand-landscape entries (brands-*) across commerce and avatar-craft, all community_described, attributed and time-stamped, disagreements preserved (Blueberry fashion-house argument, Not Found skins, ACS vehicle scripts, REIGN's 2015 crown vs KC Couture's 2026 listing volume).
- **Navigation guide:** notes/MARKETPLACE_GUIDE.md. Counts after filing: knowledge 446 (commerce 24, avatar-craft 68), locations 2,764. Pre-filing backup: data/knowledge.jsonl.bak-marketplace-2026-12-09.
- **House law recorded in the guide:** L$ is real money - seats browse freely; every purchase is Jarl-gated.
