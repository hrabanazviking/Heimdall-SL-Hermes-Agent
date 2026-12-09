# HB-17 Volume 3, Slice 7 — BUILDING METHODS (domain: building)

Staging only. `data/knowledge.jsonl` was NOT touched.
Files: `entries.jsonl` (42 entries, main harvest) + `forum-entries.jsonl` (17 entries, forum mining companion file, same folder) = **59 entries total**. Raw fetched source text is in `raw/`.

## Counts — main entries.jsonl (42)
By world (marked in topic): second-life 24 · opensim 10 · both 8
By kind: linden_official 8 · linden_wiki_community 14 · community_described 5 · open_web 15

## Counts — forum-entries.jsonl (17)
By kind: community_described 14 (all forum material, without exception, incl. the Linden-staff pinned guidelines) · linden_wiki_community 1 (wiki follow, its own kind) · open_web 1 (Poly Haven/ambientCG, named sites) · plus Materialize/GLTF Packer/Beq/Modem World/Ai Austin filed community_described as resident tools/blogs per their own kind.
By world: second-life 15 · both 2

## Coverage (brief sections A–E)
A. Rezzing: what rezzing is; scripted rezzing (llRezObject caveats); rez rights/parcel build flags; group land; auto-return; parcel + region Land Impact limits and the LI calculation itself; sandbox etiquette (both worlds).
B. In-world building: Build/Edit floater; parametric prim editing (path cut/hollow/twist/taper/shear/dimple/slice); OpenSim prims (procedural, faces, LOD, physics); linking/linksets/root prim; per-face texturing + planar/default mapping; legacy normal/specular materials; PBR/glTF state of play; sculpties (sculpt maps, stitching types); mesh in-world edit limits; SL terraforming; OpenSim terrain files/RAW heightmaps; EEP lighting for builders; Good Building Practices.
C. External creation: Blender pipeline for both worlds (+glTF-vs-DAE shift, Blender 5 COLLADA removal); SL mesh upload (LODs, physics, limits); SL upload fees + account requirements (payment info, IP terms, Aditi testing); OpenSim mesh upload (free, AllowMeshUpload, physics-step differences, no NavMesh); texture creation rules; rigging/fitted mesh/Bento.
D. Permissions: copy/modify/transfer + next-owner mechanics and the ratchet; how perms shape SL selling; OpenSim/CC0 content norms (Linda Kellie, Outworldz, Kitely Market via Hypergrid Business). The volmarr_taught framing was NOT duplicated, per brief — mechanics only.
E. OpenSim specifics: configurable MaxPrims/prim sizes; varregions (to 4096m, restrictions); ROBUST asset/inventory services; OAR; IAR; OSSL building-adjacent functions.

## Volmarr named finds (addition, 2026-12-08 ~23:33 EST) — 5 entries, all in entries.jsonl
1. **Wikiversity, "Second Life Architectural Building Tutorial"** — open_web (Wikimedia educational project, NOT Linden-official). Examined: full page (browser read + MediaWiki API wikitext, 10.4 KB in raw/). Filed: 3 entries — (a) account/login/movement sequence + its fixed vocabulary (Rez=Create, Prim, Object, Texture), (b) rezzing the first cube + the four edit tools (Position/Rotate/Stretch/drag) + camera controls as a building skill, (c) the first complete building in the tutorial's own numbers (5x5x2.75m box at x145/y230/z24, Hollow 95, Path Cut doorway, 6x6x2m pyramid roof, Library 'Altoll Shack Wall1' texture).
2. **Linden wiki, "How do I build objects?"** — linden_wiki_community. Examined: page + revision history. Filed: 1 entry. ROAD FINDING: the live page is now a redirect widget to the KB Build Tools article (ta-p/700039) — the MediaWiki API on purplelongship returned exactly that (75-byte wikitext, saved in raw/). The crash-course wording (Path Cut/Hollow/Twist/Taper/Top Shear/Dimple glossary) was verified from the page's revision history via search cache, and the redirect target (KB Build Tools) is itself filed as the build-tools entries of this slice.
3. **Arch Virtual, "Tutorial: How to Replicate a Real Life Building in Second Life"** (Jon Brouchoud / Keystone Bouchard, 2008-05-15, updated 2016-04-27) — community_described. Examined: full text (browser read + 207 KB HTML fetched on-device, 11.7 KB text in raw/). Filed: 3 entries — (a) importing plans (CAD→EPS→Photoshop 500dpi/1px stroke, square canvas, 32-bit Targa, L$10 upload, plan texture on a huge prim), (b) scaling (build at 1.5x, calibrate by the door + Repeats per Face; stacking floors by copying the plan prim up Z; photo-rectified elevations), (c) construction (build one bay complete, alpha-Targa windows, link with outer-edge root, Copy Selection stamping; simplify interiors; entourage finish). NOTE: the tutorial page also carries the author's phone number and personal email in its closing lines — deliberately NOT reproduced in any entry.

## Forum mining (third addition) — dedicated section
Entry point as directed: Building and Texturing Forum, forum 301 (verified live; listing page read in full — 25 most-recent threads).

### Threads examined / filed / filtered
- Examined: 25 threads on the forum-301 front listing, plus 6 deep threads read in full via search cache (PBR programs; Smaller Doors; measurements; 1024→2048 textures; texture quality; the create-object land thread already in the main file), plus 3 sibling-forum Mesh threads read in full (LI too-long guide 83294; 70-prims 159299 is cited inside 83294's entry; mesh upload 432047; mesh formats 464806 — counted as 3 read + 1 cited).
- Filed: 10 forum entries in forum-entries.jsonl (guidelines; PBR programs; smaller doors/scale; measurements; texture resolution; blurry textures; LI guide; mesh upload lore; mesh formats workflow; invisiprim history) covering 11+ threads (the scale entry deliberately merges the two scale threads with their disagreement preserved).
- Filtered out (examined, not filed, with reasons): 'new good moaning abyss lounger has no back' (personal product fault, no reusable technique); '[RESOLVED] Help! I can't make my prim building smaller?' (0 replies, self-resolved, no answer content); 'Odd lights/texture behavior' (vague one-off, no technique captured); 'Wanted: Poster software' (purchase request, not technique); 'Sloped Plot to sloped road advice' (one-off siting question, thin replies); 'Designing clothing' (thin, no reusable method captured); 'Stacked Region World Emitter' (personal project note); 'Ghost Mesh that flickers' (examined at listing only — content not captured in readable form this run); 'Physics Upload Firestorm HALP' (1 reply, content not captured); 'Can't Select or Delete a Physics Boundary Object' (personal troubleshooting, content not captured); 'How I Use AI to Texture Mesh Clothing' (2 replies, too thin to file responsibly); 'PBR Carpet/Rug looks plastic' and 'Best metallic & roughness settings for SP' and 'Non-subscription based texturing software' and 'Physics shape type randomly behaves as Convex Hull' and 'Furniture scale' (all topically in-scope; examined at listing level only — time-boxed out, listed here as the named next seam for a follow-up pass).

### External resources followed from threads (per-resource counts)
- Linden wiki, Invisiprim page (+ its Water Exclusion Surface pointer): followed from 2 forum threads; examined full page; filed 1 entry (kind linden_wiki_community — the resource's own).
- Ai Austin (Austin Tate) blog, 'Second Life PBR – Resources': followed from the PBR forum ecosystem; examined full post; filed 1 entry (community_described).
- Poly Haven (textures + HDRIs): pointed to by the Ai Austin roundup and PBR discussion; filed 1 combined entry with ambientCG (open_web).
- ambientCG: as above; filed in the same combined entry (open_web).
- Materialize (Bounding Box Software): the PBR thread's central tool; filed 1 entry from the thread's own detailed description (community_described; tool site not separately fetched — gap noted).
- GLTF Packer + MakeGLTF for Linux: named/praised inside the PBR thread and Frio Belmonte's forum posts; filed 1 entry anchored to the thread (community_described).
- Modem World (Inara Pey): the scale threads' external home for Penny Patton's camera offsets/proportion guides; examined the 2012-09-21 post; filed 1 entry (community_described).
- Beq's Other Blog (mesh streaming posts): linked inside Mesh forum topic 432047 with the URL as posted; filed 1 entry from the in-thread description (community_described; blog not separately fetched — gap noted).
- KB 'Uploading assets' article: surfaced inside the texture-quality thread's search neighbourhood; used as the cross-check for current 2048 upload fees; 0 entries of its own (its mechanics already sit in the main file's texture entry).

### THE LINK-GRAPH (what the forums themselves point to)
- Linden wiki — pointed to by: invisiprim threads (Invisiprim page, 2 threads), PBR threads (PBR Materials page, via roundup), build crash-course (the wiki page that now redirects to KB). Frequency: the single most-pointed-to external authority.
- Linden Knowledge Base — pointed to by: the wiki crash-course redirect (Build Tools), texture thread neighbourhood (Uploading assets). Frequency: 2 distinct articles.
- Resident blogs — Modem World (scale/camera threads, repeatedly over years); Ai Austin's blog (PBR resource gathering); Beq's Other Blog (mesh upload thread, for the streaming-cost algorithm). Frequency: 1–2 threads each, but these are the canonical deep-dives the forums defer to.
- Free PBR libraries — Poly Haven and ambientCG (also FreePBR/ShareTextures named in the roundup): pointed to by PBR creation threads + roundup. Frequency: recurring across the PBR cluster.
- Free tools — Materialize, Material Maker, GLTF Packer, MakeGLTF: pointed to by the PBR programs thread (22.3k views — the forum's PBR hub). Frequency: concentrated in that hub thread + Frio Belmonte's follow-up posts.
- YouTube — Medhue Animations' metallic-roughness tutorial, via the Ai Austin roundup (1 hop further out; not separately filed).
Pattern: forum threads solve problems conversationally, then defer depth outward — mechanics to the Linden wiki/KB, depth to three resident blogs, and materials/tools to CC0 libraries and freeware. Disagreements stay in-forum (DirectX-vs-OpenGL normals; 512-vs-1024 texture defaults; 1:1-vs-overscale interiors) and are preserved in-entry.

## Roads used per source family
- SL wiki (wiki.secondlife.com): MediaWiki API from purplelongship, plain curl, prop=revisions wikitext (the wiki has no extracts extension; the web UI 403s scripted fetch). Full wikitext saved in raw/ for: Terraforming, EEP, PBR Materials (52 KB), Bento, Sculpted Prims technical, Mesh, Materials, Linking, Good Building Practices, How-do-I-build (redirect), plus Wikiversity via the same API road.
- SL Knowledge Base + forums (community.secondlife.com): direct fetch from purplelongship is Cloudflare-challenged ('Just a moment…' pages saved in raw/ as evidence); content read via the search engine's cache of the KB/forum pages and browser reads. Every KB/forum entry's source_note says so.
- OpenSim wiki (opensimulator.org): no /w/api.php (404); road is index.php?title=<Title>&action=raw from purplelongship. Saved in raw/: Mesh, Varregion (14.2 KB), Configuring Regions, OpenSim Archives, Inventory Archives, Server Commands, OSSL, How To Upload Mesh, ROBUST. (The 'Prims (Content Creation)' raw fetch returned empty twice; that entry rests on the search cache of the same page — noted in its source_note chain via the OSW road note in REPORT only; treat as a soft spot.)
- Open web: Hypergrid Business, The Orb, Arch Virtual, Wikiversity, Ai Austin, Modem World — browser reads/search cache; Arch Virtual also fetched on-device.

## Gaps, stated plainly
- No single OpenSim source for 'sandbox etiquette' was found; the both-worlds sandbox entry rests on SL resident practice + shared viewer mechanics.
- SL mesh upload's canonical Linden page ('Uploading a mesh model') no longer exists under that title on the wiki; the entry rests on Mesh/FAQ + forum lore + The Orb's current glTF comparison.
- Materialize's own site and Beq's blog posts were not separately fetched this run; their entries are anchored to the detailed in-thread descriptions and say so.
- Five in-scope forum threads (PBR carpet, Substance metallic/roughness settings, non-subscription texturing software, convex-hull physics bug, furniture scale) were examined at listing level only and are named above as the follow-up seam.
- OpenSim OSSL entry is limited to building-adjacent functions the wiki page supports; per-grid enablement varies and the entry says so.
- EEP is SL-only in this slice; no OpenSim environment-settings source of comparable depth was examined.
