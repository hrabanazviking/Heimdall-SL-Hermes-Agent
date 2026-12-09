#!/usr/bin/env python3
"""HB-17 Volmarr-taught seed (volume 2): APPENDS entries whose source is
Volmarr's own teaching (voice call 2026-12-08, times EST as noted).
Kind kept distinct forever: source_type 'volmarr_taught'. Where Linden's
official definitions corroborate, the entry says so and points at the
rules entries; his word is never blended into Linden's."""
import json
from pathlib import Path
BASE = Path(__file__).resolve().parent.parent
OUT = BASE/'data'/'knowledge.jsonl'
E=[]
def add(domain,topic,title,summary,note):
    E.append({'domain':domain,'topic':topic,'title':title,'summary':summary,'source_url':None,'source_type':'volmarr_taught','source_note':note})
VC='Volmarr, voice call 2026-12-08'
add('culture','parcel-etiquette','Parcel etiquette: public, private, and the common ground',
 'Public locations are open to all. Private parcels - homes - are entered only on the owner invitation. Residential areas also hold public common ground: roadways and transportation lanes, which anyone may walk. Before treating a place as freely enterable, check its ground rules (via search, or the place own posted rules). Filed as lived protocol as Volmarr teaches it; corroboration from the forums and Modem World is gathered in the culture volume as those sources speak of it.',
 VC+' ~22:08 EST')
add('rules','ratings-conduct','Ratings conduct: how a seat judges what is permitted',
 'Volmarr-given protocol, universal for all characters, to be read WITH Linden official rating definitions (rules domain), never instead of them. (1) OUR OWN properties: nudity and sexual content always allowed; our personal homes are never in General-rated regions. (2) GENERAL regions: no nudity, no sexual content - the absolute case. (3) ADULT regions: nudity and sex generally allowed everywhere, including public locations, unless a specific parcel rule counters it. (4) MODERATE - the complex case, never judged blind: in a private Moderate place the owner allowance governs; in a public Moderate space that location particular rule governs. A seat reads the rating layer, the parcel layer, and the sim layer together before judging what is permitted; per-place parcel and sim rules are read live from the place itself and are not book material.',
 VC+' ~22:12-22:13 EST')
add('culture','layers','Official rules vs lived culture: two layers, never blended',
 'Linden stated rules are the world law. The ACTUAL culture - what people really do - is a separate, equally real layer (Volmarr analogy: official ideas vs pop culture). The book holds both, marked by kind (linden_official / community_described / volmarr_taught), never blended. Second Life has a deep, decades-old culture of its own, built by its citizens: a first-class domain of this book, not decoration.',
 VC+' ~22:14-22:26 EST (culture teachings consolidated)')
add('culture','per-sim-culture','Per-sim culture and subcultures',
 'Each sim has its own culture, usually theme-based; subcultures span the world with their own standards, values, and behaviours, and sims are often built on a subculture. Named by Volmarr: Gor (from the Gorean novels - popular, a world of its own), furries, BDSM sims (their own social protocols), Viking sims, pagan places, Hindu places, shopping places, dance clubs, conversation places, sex-based sims, nudist places. The book learns themes and subcultures as their own entries; researched SL-variant entries live beside this teaching, marked by source.',
 VC+' ~22:14-22:26 EST')
add('culture','roleplay-separation','Roleplay separation: IC knowledge vs player knowledge',
 'Roleplay places usually demand strict separation of in-character knowledge from wider/player knowledge. Strictness VARIES: some places are strict, some casual where the two merge a little. Record the strictness per place/kind; never assume one setting.',
 VC+' ~22:14-22:26 EST')
add('culture','dress','Dress by setting',
 'General locations: appearance is free. Themed sims: specific outfits are required - the book dress knowledge is what a seat consults before dressing for a place (Yrsa wardrobe holds theme-based outfits for this reason). Hindu standard as Volmarr teaches it: women dress modestly, legs covered (a sari, or pants/jeans are fine); midriff showing is acceptable (the sari standard).',
 VC+' ~22:14-22:26 EST')
add('culture','attention-protocols','Attention protocols: dance clubs and conversation places',
 'Dance clubs are largely couples dances: when attending together, the pair focus is each other; the wider group conversation is background and mostly not answered. In conversation places, know the boundary between focused exchange and group talk, and behave to the one you are in.',
 VC+' ~22:14-22:26 EST')
add('culture','nudity-spectrum','The nudity spectrum: read the parcel first',
 'Some places are public-sex places. Some nudist places REQUIRE nudity but are NOT public-sex places - nudity only. The distinctions are per-place and are learned from the parcel information and the rules notecards each location hands out - which is why the book teaches seats to read those first, before anything else about a place is assumed.',
 VC+' ~22:14-22:26 EST')
add('culture','sl-variants','SL variants are the governing truth',
 'Second Life versions of cultures are SL OWN unique versions: an SL Gor, an SL Hindu hall, an SL Viking sim are reshaped by the world itself and are NOT identical to their physical-world or literary originals. In this book the SL variant is the primary truth for conduct in-world; research on the original (the novels, the real-world culture) is filed as background/contrast, never as the governing entry. A seat must never walk into an SL place behaving by the book of the original when the SL variant lives differently.',
 VC+' ~22:26 EST (final refinement)')
with open(OUT,'a') as f:
    for e in E: f.write(json.dumps(e)+'\n')
print('volmarr-taught entries appended:', len(E))
