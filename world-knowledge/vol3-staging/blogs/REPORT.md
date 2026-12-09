# HB-17 Volume 3, slice 8 (ADDITION) — Resident blogs sweep: REPORT

Staging only. Nothing in `data/` was touched. Every candidate below was run
through the HugrGate gate pattern reused from `tools/modemworld_gate.py`
(consumer `heimdall-world-knowledge`, reflexes mw-file/mw-skip over the same
deterministic SL-relevance features), then through a manual knowledge filter:
pure promotion, personal diary with no reusable knowledge, event listings
with no durable content, and non-SL/other-world material filter out, with the
reason logged in each blog's `triage.jsonl`. Pictures were referenced by URL
only; none were copied. Entries cross-checked against `data/knowledge.jsonl`
(118 entries) and all vol-3 staging folders to avoid duplicates.

## Census — confirmed

| Blog | Slug | Status verified from the blog itself |
|---|---|---|
| Daniel Voyager | daniel-voyager | LIVE. Resident since Oct 2006, blogging since Dec 2007 (his SL Wiki page); WordPress feed current to 30 Nov 2026. Grid statistics + concurrency series. |
| Second Life Newser | sl-newser | LIVE, daily. Resident newspaper founded 2010 by ex-Second Life Newspaper staff (Bixyl Shuftan, Gemma Cleanslate); feed current to 8 Dec 2026. |
| Prim Perfect | prim-perfect | LIVE. primperfect.net posting Oct 2026. Magazine 2007-2015 (first SL home-and-garden magazine, Saffia Widdershins, resident since 2007); blog/site continues. Its current feed carries Designing Worlds posts (same production). |
| Designing Worlds | designing-worlds | LIVE. Prim Perfect Productions TV show blog; feed current to Oct 2026 (autumn 2026 season). Counted separately from Prim Perfect, feed shared - triage rows note this. |
| New World Notes | new-world-notes | LIVE, relocated. Began 2003 (Hamlet Linden, embedded journalist); Typepad original (nwn.blogs.com) returns 403 after Typepad shutdown; continues at wagnerjamesau.com + Patreon, feed current to Dec 2026. Archive caveat filed as an entry. |
| Ryan Schultz | ryan-schultz | LIVE. Resident librarian-blogger, multi-world scope; feed current to Nov 2026. Only SL-specific posts filed; other-world posts filtered. |
| Seraphim (SeraphimSL) | seraphim | LIVE, daily. Resident-run shopping-event coverage; about page live. Individual posts are promotion and were filtered; the institution + Linden SeraPlus partnership filed. Book already had a Seraphim calendar entry; this adds method + partnership, no duplicate. |
| Honour's Post Menopausal View | honours-post | DORMANT archive. Last post Aug 2017 (author moved across Canada); long-standing resident travel/place writing before that. One archive place-history entry filed. |
| Jo Yardley | jo-yardley | DORMANT archive. Last post Aug 2021 (the gacha ban). Resident blogger (1920s-Berlin/time-travel community voice per blog tagline). Two archive history entries filed. |
| Ciaran Laval | ciaran-laval | DORMANT archive. sl.governormarley.com; deep 2010s archive of Linden policy/fee commentary, sporadic later. One archive economy-history entry filed. |
| Strawberry Singh | strawberry-singh | CLOSED archive. Resident since May 2007, blogging since Dec 2007 (SL Wiki); site timed out from the harvest machine and its home page now shows a thank-you note (web cache, Jan 2025). Tutorial tradition filed from her verified interview/Wiki record. |

## Census — dropped

| Candidate | Why dropped |
|---|---|
| VirtualVerse One | Bot wall on every page ("Making sure you're not a bot!") from the harvest machine, and it is a forum, not a resident blog. Content could not be verified from the source itself. |
| The Gazette / Avastar (blog.machinimatrix.org) | Dead as a blog: the domain now redirects to deliveries.avalab.org, the Avalab product/deliveries site for its Blender tools. Commercial product site, not a resident blog. (Avastar building knowledge itself is already covered via the vol-3 building staging.) |
| Inara Pey / Modem World | Already covered in vols 2-3 - out of scope for this addition by the brief. |

## Per-source counts (from triage.jsonl on disk)

| Blog | Examined | Filed (entries) | Filtered (skip) |
|---|---:|---:|---:|
| daniel-voyager | 5 | 3 | 2 |
| sl-newser | 22 | 5 | 17 |
| prim-perfect | 11 | 1 | 10 |
| designing-worlds | 11 | 2 | 10 |
| new-world-notes | 11 | 3 | 8 |
| ryan-schultz | 10 | 1* | 8 |
| jo-yardley | 10 | 2 | 8 |
| honours-post | 3 | 1 | 2 |
| seraphim | 16 | 1 | 15 |
| ciaran-laval | 2 | 1 | 1 |
| strawberry-singh | 2 | 1 | 1 |
| **Total** | **103** | **21** | **82** |

\* Ryan Schultz: 2 triage-file verdicts (Boellstorff review + interview) were
filed as one combined entry, so entries (1) differ from triage files (2).
Designing Worlds: 2 entries from 2 triage-file verdicts (show origin +
Raglan ArtWalk revisit). Prim Perfect / Designing Worlds share one RSS feed;
the same 10 feed posts were triaged in both folders - examined counts are
per-folder, so the sweep total double-counts those 10 by design of the brief
(both blogs were named separately).

Filtered reasons, by kind (all logged per-post in triage.jsonl): shopping/event
promotion (all 15 Seraphim feed posts; Newser club/event announcements),
event listings with no durable content (Newser announcements, Christmas Expo
notices), personal diary (Honour's "Life Changes", Ryan Schultz personal
posts), non-SL other-world material (most current New World Notes - VRChat,
Rec Room, other MMOs; Ryan Schultz Altspace/ENGAGE/Meta posts), dated
destination highlights superseded by Modem World/Destination Guide volumes
(Ciaran Laval), and seasonal/dated place posts (Honour's Apple Fall post).

## Disagreements preserved

- New World Notes continuity: Au presents the post-Typepad move as continuity;
  Ryan Schultz documents the surviving archive reaching back only to April
  2020. Both positions are in the NWN entry.
- Seraphim: resident perception of Seraphim as a pure promotion channel vs
  Linden Lab treating it as a premier shopping destination and formal creator
  partner (SeraPlus) - the entry files the institution, not the promotion.

## Files

Per blog: `vol3-staging/blogs/<slug>/entries.jsonl` + `triage.jsonl`.
Total filed: **21 entries** (schema-validated against the book's entry schema;
source_type community_described except New World Notes study reports and
Seraphim, filed open_web as named publications; never linden_official).
Note: `vol3-staging/blogs/virtualenvironmentsmodule/` predates this slice
(another worker's folder) and was left untouched.
