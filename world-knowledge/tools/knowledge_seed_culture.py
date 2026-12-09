#!/usr/bin/env python3
"""HB-17 culture seed (volume 1): APPENDS culture entries to knowledge.jsonl.
Every entry traceable to a source fetched in the HB-17 sweep. Run AFTER
knowledge_seed.py. (Worker-3 forum-mined entries are appended separately
when their research return is folded in.)"""
import json
from pathlib import Path
BASE = Path(__file__).resolve().parent.parent
OUT = BASE/'data'/'knowledge.jsonl'
E=[]
def add(topic,title,summary,url,stype):
    E.append({'domain':'culture','topic':topic,'title':title,'summary':summary,'source_url':url,'source_type':stype})
CS='https://secondlife.com/corporate/cs.php'
add('community-standards','The Community Standards and the Big Six (official floor)',
 'Linden Lab Community Standards goals, in its own words: treat each other with respect and without harassment, adhere to local standards as indicated by simulator ratings, and refrain from hate activity which slurs a real-world individual or community. Six behaviours - the Big Six - result in suspension or, with repeated violations, expulsion, and they apply everywhere: in-world, the forums, and the website. (1) Intolerance: derogatory or demeaning language or images about another Resident race, ethnicity, gender, religion, or sexual orientation are never allowed. (2) Harassment: offensively coarse, intimidating or threatening communication/behaviour, unwelcome sexual advances, or conduct likely to cause annoyance or alarm. (3) Assault: shooting, pushing or shoving another Resident in a Safe area, or scripted objects that singularly or persistently target a Resident so as to prevent their enjoyment of Second Life. (4) Disclosure: sharing another Resident real-world personal information (gender, religion, age, marital status, race, sexual preference, real-world location) beyond what they publish on their own First Life profile page violates their privacy. (5) Adult Regions, Groups, and Listings: adult content and promotion belong only in Adult-rated contexts. (6) Disturbing the Peace. Note: the wiki duplicate of the Standards is an older copy (one variant lists Indecency in place of the Adult Regions item) and itself points to the canonical page on secondlife.com - the canonical page governs.',
 CS,'linden_official')
ET='https://wiki.secondlife.com/wiki/Etiquette'
add('etiquette','SLetiquette: guidelines, not rules',
 'SLetiquette is the community name for Second Life etiquette: manners and customs for a happier Second Life. The wiki page is explicit that these are not strict rules or policy but social guidelines, combining Torley Linden observations (distilled from thousands of hours in-world, offered as opinion, not gospel) with Resident-written guides. Stored here as community-described practice on a Linden-hosted page.',
 ET,'linden_wiki_community')
add('etiquette','Read profiles carefully before IMing',
 'Many Residents work in Second Life and may be unable to reply to IMs; profiles often state the preferred contact route (e.g. email, or a named support contact). Respecting how someone wishes to be contacted usually gets faster service and saves trouble. The same applies to Lindens: do not send random IMs to Lindens seeking help - their profiles clarify what they do, and account-specific issues belong in the Support Portal.',
 ET,'linden_wiki_community')
add('etiquette','Do not teleport unannounced',
 'Unless you have a mutual understanding: do not send an unsolicited teleport offer without explaining why (the offer lets you state a reason - use it), and do not teleport to someone without permission first - they may be in a private, intimate or awkward situation, or concentrating on a task. Friends can be granted or denied map-tracking via the Communicate window Friends tab.',
 ET,'linden_wiki_community')
add('etiquette','Silence is not rejection',
 'If someone does not reply, do not assume dislike: they may be away from keyboard in first life, buried in other chat and IMs, not speak your language, or simply be shy. Be patient, or find someone else to chat with. Anyone may mute you for any reason, even a frivolous one - it is their choice - after which they will not see your chat.',
 ET,'linden_wiki_community')
add('etiquette','Group IM manners',
 'Be familiar with a group rules before using group IM. Most groups allow only on-topic conversation; some welcome random group chat. Spamming a group is almost always bad form, and breaking group rules may get you ejected.',
 ET,'linden_wiki_community')
add('etiquette','Be interested in others',
 'Showing earnest interest is one of the simplest ways to be likable. If you see something you like - a brilliantly designed house, an intricate outfit - let the creator know; if you bought it and enjoy it, a personal note encourages them to create more. Do not be a moocher expecting freebies in return. All great friendships start as strangers.',
 ET,'linden_wiki_community')
with open(OUT,'a') as f:
    for e in E: f.write(json.dumps(e)+'\n')
print('culture entries appended:', len(E))
