# HB-17 Volume 3, Slice 2 — Destination Guide: /subcategory/ crawl & the 28-place gap

Run: 2026-12-09 04:27–04:59 UTC on purplelongship. Crawler: `crawl_subcategories.py` (this staging dir), polite rate 0.4 s + up to 4 retries per page. MemAvailable before launch: 34.6 GB (31.6 GB mid-run) — no resource pressure. Boundary note (Volmarr 2026-12-08 23:46 EST): nothing per-avatar surfaced in this slice; place data only.

## How the /subcategory/ space actually works (verified live)
- Category pages link subcategory bubbles as `href="/subcategory/<sub>"` (class `dg2-subcat-bubble`).
- Fetching `https://secondlife.com/subcategory/<sub>` directly returns **HTTP 404** (verified for `galleries` and `clothing`).
- Each category page carries inline JS that rewrites the bubbles in the browser: `this.href = this.href.replace('subcategory', 'destinations/' + subHelp)` where `subHelp` is the last path segment of the current page. So on `/destinations/art`, `/subcategory/galleries` becomes the canonical **`/destinations/art/galleries`**.
- This crawl followed the site's own links only: bubbles were harvested from the Guide home page and every category listing page (incl. pagination), mapped through the site's own JS rule, and each canonical page was crawled incl. its pagination.

## Numbers
- Subcategory bubbles discovered: **69** unique `/subcategory/<sub>` links.
- Canonical subcategory pages crawled: **69** (`/destinations/<parent>/<sub>`), **73 pages** total incl. pagination (65 pages single-page, 4 with 2 pages: adult/clubs, fashion/clothing, home/furnishings, music/djs). Zero fetch failures in this crawl (retries absorbed them).
- Destination slugs found via subcategory pages: **1,922** unique.
- Already in the stored 2,764: **1,922 (100%)**. Already in the original category enumeration (`data/destinations_enum.json`, 2,764): **1,922 (100%)**.
- **Genuinely new places: 0.** New slug list: *(empty)* — `new_locations.jsonl` is an empty file, correctly.
- Cross-check: the 69 canonical subcategory paths are exactly the subcategory subset of the 120 listing paths the original crawler already seeds from the Guide home page (120 = 51 top-level + 69 subcategories). The subcategory space was therefore never actually outside the original enumeration: the home page links every subcategory by its canonical `/destinations/<parent>/<sub>` URL, and only the *bubble href form* (`/subcategory/...`) was uncrawled — a link-form alias, not a separate listing space.

## Refresher diff-only verdict
A diff-only refresher run (`python3 tools/refresh_locations.py`, NO `--apply`) was already in flight when this slice started (launched 04:23 UTC by the coordinator's road, output `data/refresh2.out`, copied to `refresh_diffonly.out` in this staging dir); a second concurrent run was deliberately NOT started, as two refreshers share `data/destinations_raw.jsonl`/`destinations_enum.json` and would corrupt each other. Its verdict, captured verbatim:

- **stored=2764 fresh=2764 added=0 removed=0 changed=253** (all 253 changes are `categories`-field diffs; entry saved as `refresh_diff_entry.json` in this staging dir).
- The fresh enumeration file is byte-identical to the stored one (md5 `1b377c8425ad321afd0a6906b71d2a33` before and after) — same 2,764 slugs.
- That run itself suffered a transient loss: `FETCH FAIL https://secondlife.com/destinations/art?<hash>_page=2: IncompleteRead` at 04:23:46 UTC — and still totalled exactly 2,764, because art page-2 places are also listed via subcategory/other category pages.
- Data protection: before the run completed, `data/locations.jsonl`, `data/locations_changes.jsonl`, `data/destinations_prev.jsonl`, `data/destinations_enum.json` and `data/fetch.log` were backed up to `/tmp/hb17-refresh-backup/`; after the verdict was captured, all were restored and hash-verified (locations.jsonl untouched throughout, md5 `d470a7ad9869c3c647c8d84b4d1ceb53`; changes file back to its original 1 entry; prev restored, md5 `8e987ffa6aaf90b25ea87b9fc7f6d684` — identical to the post-run raw file, so no record content was lost). **No `--apply` was run; the stored set is exactly as the coordinator left it.**

## Explanation of the 28-place gap (2,792 cross-crawl vs 2,764 stored)
- **Explained by subcategory-only linkage: 0 of 28.** Proven, not assumed: the full subcategory census (this slice) yields 1,922 slugs, every one already stored, and every canonical subcategory page was already in the original 120-path enumeration.
- **Transient page losses in the build pass: the strongest documented mechanism.** `data/fetch.log` records `IncompleteRead` failures in three separate enumeration passes — `/destinations/fashion/clothing` (02:59 UTC run), `/destinations/learning` (03:37 UTC run), `/destinations/art` page 2 (04:23 UTC run) — and the README records "two known transient page losses in the build pass". The original enumerator *breaks out of a category on first fetch failure*, discarding that page and all its later pages; any place listed only on a lost page is silently dropped. Tonight's runs show the same failure mode recurring — and being masked when the lost page's places are covered by other categories (art page 2 lost, total unchanged). A build-pass loss on a page carrying uniquely-listed places is fully consistent with a shortfall of this size (one listing page carries ~30–90 places).
- **Crawl timing / listing churn: contributing, evidenced.** Successive refresher diffs against the same stored set report 248 changed (earlier run) vs 253 changed (this run) — the Guide's category assignments churn between crawls, and the home page currently features seasonal/event destinations (e.g. multiple Christmas listings). The independent 2,792 count was taken at a different moment, via additional official surfaces (per README: the viewer-floater context and Second Life Search's `destinations` collection cross-check); slugs visible there or in a different crawl window need not coincide with any single category-enumeration snapshot.
- **Cannot be named individually:** the cross-crawl's 2,792-slug list is not on disk anywhere under `~/heimdall/world-knowledge/` (searched; only the count survives, in README.md), so no honest per-slug attribution of the 28 is possible from available records. What is proven is the negative: none of the 28 hides in the subcategory space, and the stored set is stable at exactly 2,764 across three independent enumerations tonight (stored build, this slice's seed enumeration, and the refresher's fresh enumeration — all 2,764, added=0/removed=0).

## Staging artifacts (this directory)
- `subcategory_slugs.json` — full census: bubbles, linking parents, canonical pages, pages crawled per page, slugs per subcategory page, all 1,922 slugs.
- `new_locations.jsonl` — empty (0 genuinely new places).
- `crawl_subcategories.py`, `crawl.log` — the crawler and its run log.
- `refresh_diffonly.out`, `refresh_diff_entry.json` — the refresher's diff-only output and its diff entry (copies; the coordinator applies centrally).
