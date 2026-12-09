# Creation Portal — Sitemap (crawled 2026-12-08, from purplelongship)

## Entry chain (all links followed from Linden pages, nothing guessed)
- `https://secondlife.com/?lang=en-US` (homepage) — nav links **Create** →
- `https://secondlife.com/create` — the Creation Portal landing page. Its own links lead to:
  - `https://create.secondlife.com/script/` and `https://create.secondlife.com/script/lsl-reference/` (Lua scripting resources / LSL)
  - `https://www.blender.org/download/` (Get Blender, 3D Content section)
  - Second Life University (Linden YouTube playlist linked from the page), Knowledge Base `https://community.secondlife.com/knowledgebase/english/`
  - VS Code Marketplace (Second Life extension search), `https://github.com/secondlife`
  - Community: Forums, Primfeed, Discord, Events, Creator Meetups, Builders Brewery destination; feedback via Canny
- `https://create.secondlife.com/` — root redirects (meta refresh) to `/script/`

## create.secondlife.com tree (Astro/Starlight, "Second Life Creation"; source: github.com/secondlife/create)
Full URL list: sitemap-0.xml — **3,152 URLs** (saved in raw/sitemap-0.xml).

| Section | URLs | Contents |
|---|---|---|
| /script/ | 1 | Getting Started with Scripting — choose Lua or LSL |
| /script/learn-lua/ | 5 | index, events/, from-lsl/, json/, timers/ — the built Learn Lua path |
| /script/lsl-reference/ | 1,572 | index + 518 functions + 43 events + 1,010 constants |
| /script/lua-reference/ | 1,570 | index + 518 functions + 41 events + 1,010 constants |
| /script/guides/ | 1 | Script Guides landing — under construction, topics planned only |
| /script/recipes/ | 1 | Script Recipes landing — categories published, recipes not yet written |
| /build/guides/example/ | 1 | Diataxis boilerplate placeholder, no SL content |
| /build/reference/example/ | 1 | Diataxis boilerplate placeholder, no SL content |
| /build/ | — | probed: HTTP 404 |

## NOT found on the Portal
- No mesh/Blender, texture/PBR, animation or building tutorials hosted on create.secondlife.com yet (build/ is placeholder only); /create links out to Blender, SL University and the KB for 3D content.
- docs.secondlife.com: not linked anywhere on the Portal (0 mentions in fetched pages); probed directly it did not resolve (curl HTTP 000) — dropped.
- wiki.secondlife.com: not linked from the Portal pages fetched.

## Access
No login wall or gating encountered: every page above fetched anonymously, HTTP 200.
