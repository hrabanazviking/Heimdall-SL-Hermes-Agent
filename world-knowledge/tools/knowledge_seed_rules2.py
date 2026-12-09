#!/usr/bin/env python3
"""HB-17 rules seed (volume 2): APPENDS the Linden legal stack as returned
by the secondlife.com research crew (fetched in full from lindenlab.com /
community.secondlife.com KB, 2026-12-08) plus the culture crew official
floor. Canonical legal documents live on lindenlab.com, not secondlife.com
paths - that structural fact is itself recorded in the entries."""
import json
from pathlib import Path
BASE = Path(__file__).resolve().parent.parent
OUT = BASE/'data'/'knowledge.jsonl'
E=[]
def add(topic,title,summary,url,note=None):
    e={'domain':'rules','topic':topic,'title':title,'summary':summary,'source_url':url,'source_type':'linden_official'}
    if note: e['source_note']=note
    E.append(e)
add('terms-of-service','Linden Lab Terms of Service (master agreement)',
 'The master agreement (https://lindenlab.com/tos, effective July 31, 2017 as stamped). Users retain IP in their User Content but grant Linden a perpetual royalty-free Service Content License; public posting also grants other users a User Content License and a Snapshot & Machinima License. Purchases are final and non-refundable; accounts are non-transferable without Linden consent; either party may terminate at any time and on termination all licences and content access are lost. Disputes: 60-day written dialogue, then binding individual arbitration - no class actions; California law, San Francisco venue. Section 12 incorporates by reference: Privacy Policy, IP Infringement Notification Policy, Community Standards, Content Guidelines, and the Second Life Terms and Conditions.',
 'https://lindenlab.com/tos')
add('terms-of-service','Second Life Terms and Conditions (the SL product policy)',
 'The document that actually governs in-world (effective May 2, 2024). Age gates: 18+ may use any public area per Content Guidelines and Maturity Ratings; 16-17 General areas only; 19+ for Skill Gaming areas; gambling (games of chance requiring a licence) is always prohibited. Linden Dollars are virtual tokens - a limited licence, not currency, not redeemable for money from Linden Lab; L$ may be bought or sold ONLY on the LindeX (off-LindeX trading is a violation). Virtual Land is likewise a limited transferable licence, not real property. Stored Value accounts are issued by Tilia Inc. under its own terms; cash-out is at Tilia sole discretion with a Process Credit Fee, funds are not FDIC-insured. Conduct additions: no traffic-inflation robots, no games of chance, no virtual banks, no adult content except as Maturity Ratings allow, and sexual age play material is grounds for immediate termination. Seventeen related policies are incorporated by reference (Mainland Policies, Fee Schedule, Billing, Skill Gaming, Banking, Age Play, Third-Party Viewers, Trademark, Snapshot/Machinima, and more) - inventoried here by title; their individual texts are a volume-3 harvest.',
 'https://secondlife.com/app/tos/tos.php')
add('content-guidelines','Linden Content Guidelines: the prohibited floor',
 'Effective July 31, 2017. All content must be rated under these guidelines (or as Adult under the Maturity Ratings in SL); a bundle takes the most restrictive applicable rating. NEVER permitted under any circumstances (Adult content as permitted in SL excepted): illegality (piracy, criminal activity, terrorism, obscenity, child pornography, gambling, illegal drug use); infringing content; cruel or hateful content inciting hatred or harm; intensely violent or graphic content primarily intended to shock; sexually explicit content; content intended to evade these limits. Linden may remove or re-rate content and restrict accounts at its sole discretion.',
 'https://lindenlab.com/legal/content-guidelines')
add('maturity','Maturity ratings: Linden canonical definitions (Knowledge Base)',
 'The canonical KB statement (community.secondlife.com Knowledge Base, Linden-published). Ratings designate the content and behaviour allowed in a region and affect search. GENERAL: a region may not advertise or make available content or activity that is sexually explicit, violent, or depicts nudity; sex-oriented objects such as sex beds or poseballs may not be located or sold there; the test is comfort saying/doing it in front of a grandmother or a grade-school class; accessible to all accounts including under-18s. MODERATE: accommodates most non-adult activity - dance clubs, bars, stores, galleries, music venues, beaches - so long as there is no publicly promoted adult activity or content and no adult search tags; burlesque can be Moderate if sexual conduct is not promoted; accessible to all accounts over 18 by default. ADULT: regions hosting, displaying or publicly promoting sexually explicit content, intensely violent content (death, torture, dismemberment), photo-realistic nudity, or illicit-drug content must be Adult; adult parcels belong on Zindra or on private regions designated Adult; access requires 18+ and opting in via Preferences. Region owners are responsible for the designation; Linden monitors and may re-designate.',
 'https://community.secondlife.com/knowledgebase/english/maturity-ratings-r52/',
 'Canonical KB copy; the wiki Linden Lab Official maturity page is the same doctrine (some wiki Official pages now gate anonymous reading).')
add('privacy','Residents privacy rights: the three disclosure violations',
 'Three activities violate the ToS and can bring warning, ban or suspension: (1) disclosing personal information about another Resident, (2) remote monitoring of conversations, (3) disclosing private Second Life conversations. Sharing or posting a conversation in-world or in the SL forums without consent of all involved is a violation; remote monitoring (text or voice) without knowledge and consent of all parties is a violation - if recording is necessary, post a clearly visible sign at the recording location. A scripted object may log chat only with consent. Screenshots or video taken without permission where Residents reasonably expect privacy might violate disclosure rules or constitute harassment: get explicit permission from anyone you photograph or record.',
 'https://wiki.secondlife.com/wiki/Linden_Lab_Official:Residents%27_privacy_rights')
add('harassment','Abuse reports and harassment handling (Linden procedure)',
 'File via Help > Report Abuse; the viewer snapshots your camera view; include screenshot and object information where relevant, a brief precise one-line summary, and full details. Linden reviews and may warn, suspend or permanently terminate. For voice abuse, the official practical remedy is muting or blocking voice (Nearby Voice window, or People tab > Block Voice). If a region is being griefed, a parcel owner or private-region owner/estate manager may also freeze, eject and/or ban the person causing the problem.',
 'https://lindenlab.freshdesk.com/support/solutions/articles/31000152917-my-region-is-being-griefed-')
add('marketplace-policies','Marketplace Fee and Listing Policies',
 'Linden takes a 10 percent sales commission on the listed price, rounded to the nearest L$. Enhanced Listing fees are published (Homepage L$2,599/1,529/799 for 30/15/7 days; Category Landing L$899/539/359; Checkout Receipt L$2,159/1,349/719), auto-renewing. USD pricing: Linden sets the USD price, generally 10-15 percent above the LindeX-equivalent L$ cost, plus a $0.30 per-checkout Purchasing Fee; merchants are always paid in L$ net of commission. Listing Guidelines require accurate category and description and bar keyword/item spam, real-world goods, and references to other e-commerce sites. Branded, celebrity or copyright-replica items may be listed only by the rights owner or an authorised agent - inspired-by comparisons are also barred.',
 'https://marketplace.secondlife.com/listing_guidelines')
add('premium','Premium membership: the current secondlife.com chart',
 'Current plan chart as published on secondlife.com/premium (newer than the vol.1 KB tier entry): weekly stipend L$150 (Plus) / L$300 (Premium) / L$650 (Premium Plus); sign-up bonus L$1,000 / L$3,000 after 45 consecutive days; complimentary Mainland tier 512 / 1,024 / 2,048 sqm; groups 50 / 55 / 80 / 150; stored IMs 30 / 40 / 120 / 240; name change $49.99 / $49.99 / $34.99 / $14.99; group creation L$100 (L$10 for Premium Plus); uploads L$10, 2K textures L$50 (L$40 Premium), all upload fees free for Premium Plus; event creation L$50 / L$50 / L$10 / free; Live Chat 7 days a week, concierge phone for Premium Plus; a Linden Home requires 18+. Resident-forum figures circulating for these values are older - this page governs.',
 'https://secondlife.com/premium')
add('creation-portal','Creation Portal and Lua on secondlife.com (scripting surface)',
 'The secondlife.com homepage now pitches creating with modern tools - build interactive experiences, script with Lua - through a growing Creation Portal, Linden current creator learning path. Recorded as a scripting-adjacent surface identified in volume 2; the Portal itself is a named follow-up harvest, not yet crawled.',
 'https://secondlife.com/?lang=en-US')
with open(OUT,'a') as f:
    for e in E: f.write(json.dumps(e)+'\n')
print('rules/economy entries appended:', len(E))
