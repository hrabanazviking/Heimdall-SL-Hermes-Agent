# HB-17 coordinator research notes (the database lives on purplelongship at ~/heimdall/world-knowledge/; this notes file was moved here from VM staging 2026-12-08 per the placement law)

## Destination Guide road (verified by coordinator's own fetches from purplelongship, 2026-12-08)
- Guide home: https://secondlife.com/destinations — server-rendered HTML, HTTP 200, ~290 KB, no login.
- 120 category/subcategory paths linked from home (125 hrefs incl. howto variants; crawler excludes /destinations/howto*).
- Category pages list cards linking to /destination/<slug>; pagination via ?<hash>_page=N links embedded in each page (hash differs per page; crawler follows the page's own links).
- Detail pages (~560 KB): name in <title>Name | Second Life Destinations</title>; description in meta description; SLurl as maps.secondlife.com/secondlife/<Region>/<x>/<y>/<z>; maturity in <div class="dg-destination-rating hero">General|Moderate|Adult</div> (first regex attempt missed this; fixed and test-parsed "Moderate" on the 7th Gallery page before the detail crawl).
- Crawl incidents: two accidental double-crawls (a kill that missed, then a pkill that matched the operator shell's own command line) — resolved; exactly one crawler verified by pgrep before the final run.

## LSL index (coordinator's own harvest, repeated on-device by tools/harvest_lsl.py)
MediaWiki API at wiki.secondlife.com/w/api.php, list=categorymembers, cmtype=page:
- Category:LSL_Functions 526 · LSL_Events 44 · LSL_Constants 693 · LSL_Types 7 · LSL_Keywords 5 · LSL_Flow_Control 9 → 1,284 index entries (data/lsl_index.jsonl on purplelongship).
- Note: the wiki category web page reports "534 total" for Functions (worker 2) — that count includes non-page members; the API page-only enumeration (526) is what the DB stores, both figures recorded with provenance.
- API quirk: python urllib UA got 403 / browser UA got empty bodies from the VM; plain curl worked. On-device harvester uses curl. 

## SLua verdict (worker 2, Linden sources)
- "The other language" = Second Life Lua (SLua), based on Luau. Wiki page Lua_Alpha carries an Alpha warning AND states Beta began December 2025 on parts of the main grid. LSL coexists; LSL also compiles to the new VM ("LSL: 2025 VM").
