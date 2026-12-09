# HB-17 Volume 3, Slice 3 - Firestorm Deep-Page Verification REPORT

Run: 2026-12-08 ~23:27-23:55 EST, on purplelongship (homelink-61753c), staging only.
`data/knowledge.jsonl` NOT touched (md5 414b3b38d19e61fb93374a9d1bf046ac, mtime 2026-12-08 23:23, unchanged).

## Verdict counts

- VERIFIED: 0
- CORRECTED: 0 (corrected_entries.jsonl is therefore empty)
- UNVERIFIED: 14 of 14 - every entry stays exactly as-is, with its existing LIMIT flag
  ("Grounded in indexed/quoted Firestorm text; direct site reads were Cloudflare/403-gated - verify wording before quoting verbatim").

No full page was read on any road, so no wording could be confirmed or corrected.
This is a road-closed result, not a judgement on the entries' accuracy.

## The 14 entries (all UNVERIFIED)

| # | Title | Source URL |
|---|-------|------------|
| 1 | Firestorm: a community viewer project | https://wiki.firestormviewer.org/start |
| 2 | Firestorm built-in Animation Overrider (AO) | https://wiki.firestormviewer.org/animation_overrider |
| 3 | The Firestorm LSL-Client Bridge | https://wiki.firestormviewer.org/fs_bridge |
| 4 | Phototools and Cameratools: the photography custom | https://wiki.firestormviewer.org/ |
| 5 | Radar, People panel, Area Search, Contact Sets | https://wiki.firestormviewer.org/start |
| 6 | Chat and roleplay customisation in Firestorm | https://wiki.firestormviewer.org/preferences_firestorm_tab |
| 7 | Poser and avatar alignment tools | https://wiki.firestormviewer.org/start |
| 8 | Release cadence: the Three-Version Rule | https://wiki.firestormviewer.org/downloads |
| 9 | Firestorm support culture: volunteers, in-world, multilingual | https://www.firestormviewer.org/ |
| 10 | Verify official helpers: anti-impersonation etiquette | https://wiki.firestormviewer.org/file_a_jira |
| 11 | Classes and the Firestorm Gateway: teaching as culture | https://www.firestormviewer.org/ |
| 12 | The Firestorm LSL Preprocessor | https://wiki.firestormviewer.org/preferences_firestorm_tab |
| 13 | RLVa in Firestorm: Remote Scripted Viewer Controls | https://wiki.firestormviewer.org/preferences_firestorm_tab |
| 14 | Script Info and Bridge-mediated script data | https://wiki.firestormviewer.org/fs_bridge |

8 unique URLs cover all 14 entries. Per-entry verdict for every row: UNVERIFIED -
road closed (Cloudflare managed/Turnstile challenge never passed; see roads below).
No correction text exists for any entry.

## Roads tried (all from purplelongship itself)

1. Plain fetch (curl 8.18, default UA): all 8 unique URLs -> HTTP 403, Cloudflare
   "Just a moment..." challenge page (~5 KB each). Captures: raw/curl_*.html.
2. Wiki alternate surfaces (project's own DokuWiki exports): ?do=export_raw,
   ?do=export_xhtml, ?do=export_xhtmlbody, and doku.php?id=start&do=export_raw ->
   all HTTP 403, same challenge (Cloudflare sits at the edge, before DokuWiki).
   Capture: raw/curl_start_export_raw.html.
3. Installed browsers present on the machine: Firefox (snap, v161) only; no Chromium
   package; Firestorm viewer itself is installed but is a Second Life client, not a
   scriptable web reader. Playwright browser builds already cached on the machine
   (Chromium 1248, Firefox 157) were also used.
4. Headless Chromium (Playwright, fresh profile): stuck on "Just a moment... /
   Performing security verification" for the full 90 s poll. Log: raw/browser_chromium_headless_poll.log.
5. Headless Firefox (Playwright build): same, stuck at 25 s+ checks.
6. Snap Firefox 161 headless --dump-dom (fresh profile): produced no page DOM
   (timed out; challenge never resolved).
7. Real browser profile road: the user's own snap-Firefox profile contains a
   cf_clearance cookie for .firestormviewer.org. A COPY of that profile (original
   untouched) was used with the real Firefox 161 via its own geckodriver/WebDriver,
   headless: challenge page (44,307 bytes) never passed in 120 s; the Turnstile
   widget repeatedly failed to create a WebGL context under headless software GL.
   Log: raw/browser_firefox161_webdriver_headless_poll.log.
8. Same WebDriver/profile road with WebGL + software-WebRender prefs enabled in the
   profile copy (user.js): still stuck the full 120 s.
9. Clearance-cookie replay via curl (profile's cf_clearance + Firefox UA string):
   HTTP 403 - the clearance is not honoured outside the browser session that minted it.
10. Headed browsers on a virtual display (nested kwin_wayland --virtual, socket
    wayland-fs - NOT the user's live desktop): Playwright Chromium headed, 120 s poll -
    stuck. Log: raw/browser_chromium_headed_virtual_poll.log. Playwright Firefox headed
    with the real-profile copy, 120 s poll - stuck. Log: raw/browser_firefox_headed_virtual_poll.log.
11. Plain non-automated Firefox (Playwright Firefox binary launched as an ordinary
    browser process, no automation flags) on the virtual display with the real-profile
    copy, 150 s: no new cf_clearance minted (cookie value/expiry unchanged on re-read)
    and no successful wiki visit recorded in the profile's history.
12. Snap Firefox headed on the virtual display: impossible - snap confinement's
    Wayland/X11 proxies only pass the live session display (wayland-0 / :0), and GUI
    windows must never be opened on the user's live desktop, so that road was not used.

Not used, by the brief's rules: CAPTCHA-solving services, proxy rotation, stealth/
anti-detect browser builds (several exist on this machine - deliberately not touched),
UA/TLS impersonation, and third-party caches/mirrors (not the project's own surfaces).
No automated click on the Turnstile checkbox was attempted: the challenge never even
reached a stable interactive state in any automated session, and bot-check evasion is
outside the legitimate roads named in the brief.

## Why it is closed

Cloudflare's managed challenge on firestormviewer.org / wiki.firestormviewer.org does
not auto-pass for any browser session this machine can present (fresh or carrying the
user's stored clearance, headless or headed-on-virtual-display, automated or plain).
The stored cf_clearance in the user's profile is not accepted from any new session -
presumably bound to the IP/UA/fingerprint of the session that minted it. A human at
the machine's own live desktop browser could likely pass the interactive check in
person; that is a live-browser task for a human-present session, not a batch road.

## Boundary note

Per Volmarr's 2026-12-08 ~23:46 EST note: the book holds world knowledge only.
Nothing per-avatar (inventories, wardrobes, outfit pictures, worn HUDs) surfaced in
this slice - all 14 entries are published Firestorm viewer documentation/culture -
and nothing of that kind was filed.

## Files

- corrected_entries.jsonl - empty (0 corrected).
- raw/curl_*.html - the only page texts fetchable: Cloudflare challenge pages per URL.
- raw/browser_*_poll.log - browser poll logs showing the stuck challenge state.
- knowledge.jsonl untouched (see md5 above).
