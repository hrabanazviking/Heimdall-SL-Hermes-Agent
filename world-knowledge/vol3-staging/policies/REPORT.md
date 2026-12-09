# HB-17 Volume 3, Slice 1 — REPORT

Harvest date: 2026-12-08 (EST) / 2026-12-09 (UTC). Staging only — `data/knowledge.jsonl` was NOT touched.

## Enumeration: the exact count

The incorporating list was read directly off the Second Life Terms and Conditions page
(https://secondlife.com/app/tos/tos.php, effective May 2, 2024), final section
"Related Policies": *"The following related policies are incorporated by reference in
and made part of this Second Life Policy…"* followed by exactly **17** named policies.

**The "seventeen" figure in the Volume 2 seed is therefore EXACT — no discrepancy.**
The 17, with the real URLs taken from the page's own links:

| # | Policy (as named on the T&C page) | URL |
|---|---|---|
| 1 | Linden Lab Terms of Service | https://www.lindenlab.com/tos |
| 2 | Linden Lab Privacy Policy | https://www.lindenlab.com/privacy |
| 3 | Intellectual Property Infringement Notification Policy | https://www.lindenlab.com/legal/intellectual-property-infringement-notification-policy |
| 4 | Community Standards | https://www.lindenlab.com/legal/community-standards |
| 5 | Content Guidelines | https://www.lindenlab.com/legal/content-guidelines |
| 6 | Second Life Maturity Ratings | https://community.secondlife.com/knowledgebase/english/maturity-ratings-r52/ |
| 7 | Second Life Trademark Guidelines | https://secondlife.com/corporate/trademark |
| 8 | Snapshot and Machinima Policy | https://wiki.secondlife.com/wiki/Linden_Lab_Official:Snapshot_and_machinima_policy |
| 9 | Second Life Fee Schedule | https://wiki.secondlife.com/wiki/Linden_Lab_Official:Usage_Fees_&_U.S._Dollar_Charges |
| 10 | Second Life Billing Policy | https://secondlife.com/corporate/billing |
| 11 | Second Life Marketplace Fee and Listing Policies | https://marketplace.secondlife.com/listing_guidelines |
| 12 | Second Life Mainland Policies | https://wiki.secondlife.com/wiki/Linden_Lab_Official:Mainland_policies |
| 13 | Gambling Policy | https://wiki.secondlife.com/wiki/Linden_Lab_Official:Policy_Regarding_Wagering_in_Second_Life |
| 14 | Skill Gaming Policy | https://wiki.secondlife.com/wiki/Linden_Lab_Official:Second_Life_Skill_Gaming_Policy |
| 15 | Banking Policy | https://wiki.secondlife.com/wiki/Linden_Lab_Official:New_Policy_Regarding_Inworld_Banks |
| 16 | Age Play Policy | https://wiki.secondlife.com/wiki/Linden_Lab_Official:Clarification_of_policy_disallowing_ageplay |
| 17 | Policy on Third-Party Viewers | https://secondlife.com/corporate/third-party-viewers |

Cross-check — the Linden Lab Terms of Service §12 (https://lindenlab.com/tos, effective
July 31, 2017) incorporates a shorter list of five: Privacy Policy, IP Infringement
Notification Policy, Community Standards, Content Guidelines, and the Second Life
Terms and Conditions themselves. Four of those five are also in the SL list above;
the fifth is the incorporating document. No additional incorporated policies were
found on either page beyond these.

## Fetch results — 17 fetched OK, 0 failed

All 17 policies were fetched and read in full; one entry per policy was written to
`entries.jsonl` (17 entries). Roads used per policy:

- **Fetched live, direct (8):** Linden ToS, Privacy Policy, IP Infringement Notification
  Policy, Community Standards, Content Guidelines, Trademark Guidelines, Billing Policy,
  Third-Party Viewer Policy. Raw text in `raw/` from the live pages.
- **Wiki policies (6) — Wayback Machine snapshots of the official pages:** Snapshot &
  Machinima (snapshot 2025-11-14), Mainland Policies (2025-12-14), Gambling/Wagering
  (2025-12-10), Skill Gaming (2026-02-08), Age Play (2026-01-22), Banking (2011-10-28).
  Reason for the detour: wiki.secondlife.com returns an Akamai "Access Denied" 403 to
  every scripted fetch from the laptop (page, `action=raw`, and API all tried).
  Mainland and Banking were additionally verified against live crawls read the same
  day; both match (Banking's live page is retitled "Policy regarding inworld banks").
- **Maturity Ratings (KB):** live KB page blocks scripted fetch (Cloudflare 403).
  Full text read from a live crawl dated 2026-11-17; archived copy (Wayback 2019-11-23)
  stored as the raw file.
- **Marketplace Fee and Listing Policies:** live page redirects scripted fetch into an
  OpenID login loop. Full text read from a live crawl dated 2026-11-19; archived copy
  (Wayback 2025-03-10) stored as the raw file.
- **Fee Schedule — fetched with a caveat (counts as OK, flagged):** the wiki URL the
  T&Cs link to now contains only a redirect stub to the Knowledge Base Billing article.
  The last full pre-redirect text (Wayback 2010-09-14; page last modified 2010-05-04)
  was harvested instead. Its charge *categories* are the incorporated schedule; its
  specific dollar figures are that 2010 version's and are flagged as such in the entry
  — they must not be read as current 2026 prices.

## Failures

None. No policy is recorded as failed, and no entry summarises a text that was not
actually read. Two fetch roads failed and were routed around (recorded above):
direct scripted fetch from wiki.secondlife.com (Akamai 403) and from the community
Knowledge Base (Cloudflare 403), plus the Marketplace OpenID redirect loop.

## Outputs

- `entries.jsonl` — 17 entries, schema {domain:"rules", topic, title, summary,
  source_url, source_type:"linden_official", source_note}; JSONL validated.
- `raw/<slug>.txt` — 17 raw texts (one per policy), each headed with its source URL
  and the road it was fetched by.
- This `REPORT.md`.
