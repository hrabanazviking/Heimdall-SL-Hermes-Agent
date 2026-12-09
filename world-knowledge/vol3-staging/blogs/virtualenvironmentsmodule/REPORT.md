# HB-17 Volume 3, slice 9 - Virtual Environments module blog: REPORT

Date: 2026-12-08 (EST) - STAGING ONLY. Main data files NOT touched
(verified from disk after the run: data/knowledge.jsonl still 118 lines).
Output folder: vol3-staging/blogs/virtualenvironmentsmodule/
(entries.jsonl, triage.jsonl, REPORT.md, raw/ with posts_full.json,
posts_text.json, site_meta.json and vem_gate.py.)
Pictures referenced by URL only, never copied. No entries written to
locations data - field-trip places are knowledge entries, as instructed.

## Site map
- Site: https://virtualenvironmentsmodule.com/ - "Virtual Environments:
  Is one life enough?", the record of the Technological University Dublin
  module delivered in Second Life (John O'Connor, in-world Acuppa Tae),
  running continuously 2009-2026 on WordPress.com.
- Harvest road: WordPress.com REST v1.1 API
  (public-api.wordpress.com/rest/v1.1/sites/
  virtualenvironmentsmodule.wordpress.com) - the site's own /wp-json/
  route 404s; the v1.1 API reports found=319 posts.
- TOTAL POSTS: 319. All 319 examined (full text), 2009-2026.
  Posts by year: 2009:2, 2010:8, 2011:14, 2012:26, 2013:12, 2014:13,
  2015:22, 2016:29, 2017:27, 2018:13, 2019:27, 2020:26, 2021:21,
  2022:11, 2023:12, 2024:18, 2025:14, 2026:24.
- Categories (20): per-year Class summaries 2010-2026 (the bulk),
  Class resources (32 posts), News (43), Uncategorized (14).
  Category post_counts sum above 319 because posts carry 1-2 categories.
- Tags: 112 distinct. Top: class meeting 74, Group Project 55,
  Teamwork 52, Team Project 43, Student groups 41, Virtual
  Collaboration Projects 33, Community 28, online presence 27,
  Etiquette 23, identity 20, blog writing 19, Conventions 18,
  assessment 15, Marshall McLuhan 14, personal branding 13,
  Virtual Ability Island 10, building 9, digital citizenship 9,
  privacy 9, Sitearm Madonna 9.
- Pages (18, separate from posts): 1. About this website;
  2. Module description; 3. Class descriptions (syllabus);
  4. Autumn timetable 2026; 5. Digital badges; 6. Getting into
  Second Life; 7. Guest speakers; 8. VWEC Eduverse; 9. The Deep Dive
  podcast; plus per-topic class pages: Building in Second Life,
  Teamwork and Collaboration, From Hammer to Pixel, Where Ecosystems
  Crash, Metaliteracy..., Online Communities, Team Project Autumn
  2026, Identity with Intent, Walking away...?

## Gate and triage
- Pattern reused: tools/modemworld_gate.py - same HugrGate code loaded
  by the same paths, same consumer 'heimdall-world-knowledge', same
  declared-reflex pattern (vem-file / vem-skip replacing mw-file /
  mw-skip). The adapted gate is saved at raw/vem_gate.py.
- WHY ADAPTED: run unchanged, the Modem World gate filed only 139/319.
  Its features demand per-post proof of SL relevance (full phrase
  'Second Life', Modem World category names). This blog IS an SL course
  record: relevance is site-level, class summaries use the abbreviation
  'SL', and categories are '<year> Class summaries'. Rich posts scored
  0 unchanged (e.g. 'Where ecosystems crash', the Abyss Observatory
  field trip, 228 words, names no gate term). The VEM gate therefore
  adds site-context features to the same HugrGate pattern: a Class
  summaries / Class resources category, the standalone abbreviation
  SL, in-world place names (Virtual Ability Island, Abyss Observatory,
  Community Virtual Library, Digital Citizenship Outpost) as strong
  terms, and the module's taught-topic vocabulary. Every triage row
  carries BOTH verdicts: 'verdict'/'reason' (VEM gate) and
  'original_modemworld_gate_verdict'/'_reason' for audit.
- Examined: 319. Filed (verdict file): 250. Filtered (skip): 69 -
  no_durable_knowledge_thin_or_logistics 45 (short routine class
  check-ins, project-progress notes and one-line notices with no
  reusable knowledge); module_news_or_semester_admin 16 (semester
  start announcements, award/shortlist notices, video-only intro
  posts); empty_or_embed_only_post 8 (2024 posts whose API content
  is empty - embed/link-only). Pure admin/announcement posts are
  in the latter two classes, logged per post in triage.jsonl.
- Note: verdict 'file' means the post carries durable knowledge; the
  41 entries below consolidate 17 years of repeated annual classes
  (e.g. 12 Online Communities summaries, 11 From Hammer to Pixel,
  11 Teamwork) into single entries per topic rather than one entry
  per annual repetition.

## source_type judgement
- Posts (39 of 41 entries): community_described. This is a resident /
  educator blog - John O'Connor's own course record with guest
  contributors (Sitearm Madonna, Elfay Pinkdot, Gentle Heron visits
  reported, etc.) - never linden_official.
- Formal course pages (2 of 41 entries): open_web. The Module
  description page and the Building in Second Life page are the
  institution's published course material (learning outcomes, class
  preparation instructions), written as formal course publication
  rather than blog narrative; filed open_web and flagged in each
  entry's source_note.

## Entries filed: 41 (entries.jsonl)
- building: 11 - curriculum ladder (Builders Brewery beginners /
  intermediate + Merino master), prim-object-texture-link basics,
  scripted interactivity (click scripts, notecard givers), sandbox
  group-permission rule, 512x512 slide-screen presentation method,
  accessibility in building (Gentle Heron), Happy Hippo Building
  School, Builders Brewery, mixed-ability team building roles,
  building-criticism project method, importing 3D work.
  BUILDING-METHODS YIELD: 11 entries - the slice's priority haul.
  Cross-check: vol3-staging/building/house_entries.jsonl holds only
  building-foundations + avatar-assembly topics; no overlap.
- general: 17 - the module itself (open_web), course entry / avatar
  identity rule, blogging-as-assessment, cross-university Team
  Project, in-world presenting practice, the module's AI-use rule,
  VWEC Student Challenge, field trips as method, and 9 place entries:
  Abyss Observatory, Digital Citizenship Outpost, Community Virtual
  Library, Virtual Ability Island, Inspiration Island / Whole Brain
  Health, Virtual Dublin, TU Dublin / Cag in-world campus, Akron
  Island, Lauk's Nest (9 places; two share the Nov 2026 field-trip
  post as source). Place entries are knowledge entries only.
- culture: 13 - Identity with Intent, personal branding / digital
  footprints, Bruns' produser, copyright in virtual worlds,
  online communities and relationships, McLuhan / From Hammer to
  Pixel, Omelas utopia ethics, Warning! / Anthropocene, metaliteracy,
  time-zone friction, voice-fails-text-carries, teamwork practice,
  in-world class etiquette.
- Unique source URLs: 33. Overlap with data/knowledge.jsonl
  source_urls: 0 (checked programmatically). Schema on every entry:
  exactly {domain, topic, title, summary, source_url, source_type,
  source_note}.

## Coverage statement
Full archive examined: all 319 posts, all years 2009-2026, plus the
18 formal pages mapped (2 cited). No sampling was needed.
