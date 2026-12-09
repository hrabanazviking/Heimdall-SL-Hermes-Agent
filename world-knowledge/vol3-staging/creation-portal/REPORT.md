# HB-17 Volume 3, slice 6 — The Creation Portal: REPORT

Date: 2026-12-08 (EST). Host: purplelongship, ~/heimdall/world-knowledge/. STAGING ONLY — data/knowledge.jsonl untouched.

## Entry URLs found
- Portal landing: https://secondlife.com/create (linked as "Create" from the secondlife.com homepage)
- Portal docs site: https://create.secondlife.com/ → redirects to https://create.secondlife.com/script/

## Pages fetched (18 fetches, all HTTP 200 unless noted; raw HTML + extracted text in raw/, fetch-meta.json alongside)
secondlife.com homepage; secondlife.com/create; create.secondlife.com/ (redirect stub); /script/; /script/guides/; /script/recipes/; /script/learn-lua/ + events/ + from-lsl/ + json/ + timers/; /script/lsl-reference/ index; /script/lua-reference/ index; sample function pages lsl-reference/functions/llsay/ and lua-reference/functions/llsay/; /build/guides/example/; /build/reference/example/; sitemap-0.xml (3,152 URLs, counted by section). Probes: /build/ → 404; docs.secondlife.com → did not resolve (HTTP 000), and is not linked from the Portal — dropped.

## Entries written: 16 (entries.jsonl, knowledge.jsonl schema)
1 structural entry for secondlife.com/create, 1 for the create.secondlife.com docs site, then per-area entries: scripting landing/Lua-vs-LSL, Learn Lua overview, LLEvents, From LSL to Lua, lljson, LLTimers, LSL Reference (1,572 URLs), Lua Reference (1,570 URLs), Guides+Recipes (under construction), Build section (placeholder only), 3D content (glTF/PBR/Blender/SLU/KB as linked), creator economy (90/10, LindeX), creator community channels (source_type community_described), scripting tooling (VS Code, GitHub). All others source_type linden_official. No wiki-hosted Portal content was found, so no linden_wiki_community entries were needed.

## Gated / login-walled
Nothing. All Portal and docs pages were fetched anonymously. Caveat stated plainly: the site is a self-declared Work in Progress — Guides and Recipes are landing pages only, the Build tree is Diataxis boilerplate, several Learn Lua topics are HELP WANTED, and Lua reference example sections are placeholder text where the LSL twins are complete.
