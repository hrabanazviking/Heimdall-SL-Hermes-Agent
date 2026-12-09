#!/usr/bin/env python3
"""HB-17 world-knowledge query CLI (stdlib only).
Usage:
  worldk.py counts
  worldk.py locations [--name TEXT] [--category CAT] [--limit N]
  worldk.py location <slug>
  worldk.py topic <term>          search general/culture/scripting knowledge
  worldk.py scripting <term>     search the LSL index + scripting knowledge
"""
import json, sys
from pathlib import Path
BASE = Path(__file__).resolve().parent
DATA = BASE/'data'
def rows(name):
    p = DATA/name
    if not p.exists(): return []
    return [json.loads(l) for l in open(p) if l.strip()]
def show_loc(r):
    print(f"{r.get('name')}  [{', '.join(r.get('categories') or [])}]")
    print(f"  slug: {r.get('slug')}  region: {r.get('region')}  maturity: {r.get('maturity')}")
    print(f"  slurl: {r.get('slurl')}")
    if r.get('description'): print(f"  {r['description'][:300]}")
    print(f"  source: {r.get('source_url')} ({r.get('source_type')}, fetched {r.get('fetched_at')})")
def show_k(r):
    print(f"[{r.get('domain')}/{r.get('topic') or r.get('kind') or ''}] {r.get('title') or r.get('name')}")
    body = r.get('summary') or ''
    if body: print(' ', body[:500])
    print(f"  source: {r.get('source_url')} ({r.get('source_type')})")
def main():
    a = sys.argv[1:]
    if not a: print(__doc__); return
    cmd = a[0]
    if cmd == 'counts':
        loc = rows('locations.jsonl'); kn = rows('knowledge.jsonl'); lsl = rows('lsl_index.jsonl')
        from collections import Counter
        print('locations:', len(loc))
        print('knowledge by domain:', dict(Counter(r['domain'] for r in kn)))
        print('knowledge by source_type:', dict(Counter(r['source_type'] for r in kn)))
        print('lsl index:', len(lsl), dict(Counter(r['kind'] for r in lsl)))
        mw = rows('modemworld_knowledge.jsonl'); rv = rows('location_reviews.jsonl'); lua = rows('lua_index.jsonl')
        print('modemworld entries:', len(mw), dict(Counter(r['domain'] for r in mw)), '(community_described)')
        print('location reviews:', len(rv), '| second-life-lua wiki index:', len(lua))
    elif cmd == 'locations':
        name = cat = None; limit = 20
        i = 1
        while i < len(a):
            if a[i]=='--name': name=a[i+1].lower(); i+=2
            elif a[i]=='--category': cat=a[i+1].lower(); i+=2
            elif a[i]=='--limit': limit=int(a[i+1]); i+=2
            else: i+=1
        hits=[r for r in rows('locations.jsonl')
              if (name is None or name in (r.get('name') or '').lower())
              and (cat is None or any(cat in c for c in r.get('categories') or []))]
        print(f'{len(hits)} match(es)')
        for r in hits[:limit]: show_loc(r)
    elif cmd == 'location':
        slug=a[1]
        for r in rows('locations.jsonl'):
            if r.get('slug')==slug: show_loc(r); return
        print('not found:', slug)
    elif cmd == 'topic':
        term=' '.join(a[1:]).lower()
        hits=[r for r in rows('knowledge.jsonl')+rows('modemworld_knowledge.jsonl') if term in json.dumps(r).lower()]
        print(f'{len(hits)} match(es)')
        for r in hits[:20]: show_k(r)
    elif cmd == 'scripting':
        term=' '.join(a[1:]).lower()
        hits=[r for r in rows('lsl_index.jsonl') if term in r['name'].lower()]
        kh=[r for r in rows('knowledge.jsonl') if r['domain']=='scripting' and term in json.dumps(r).lower()]
        lh=[r for r in rows('lua_index.jsonl') if term in r['name'].lower()]
        print(f'{len(hits)} LSL index match(es), {len(lh)} Second Life Lua index match(es), {len(kh)} knowledge match(es)')
        for r in lh[:10]: print(f"  [lua] {r['name']}  {r['source_url']}")
        for r in hits[:25]: print(f"  [{r['kind']}] {r['name']}  {r['source_url']}")
        for r in kh[:10]: show_k(r)
    elif cmd == 'reviews':
        term=' '.join(a[1:]).lower()
        hits=[r for r in rows('location_reviews.jsonl') if term in r['place_title'].lower()]
        print(f'{len(hits)} review(s)')
        for r in hits[:20]: print(f"  {r['place_title']} :: {r['review_url']} :: {r['slurls'][:2]}")
    else:
        print(__doc__)
if __name__=='__main__': main()
