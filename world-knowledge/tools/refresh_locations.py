#!/usr/bin/env python3
"""HB-17 locations refresher (HAND-RUN only — never schedule without Volmarr's word).
Re-runs the Destination Guide fetch into a temp file, diffs against the stored
locations.jsonl, appends the diff to data/locations_changes.jsonl, and (only
with --apply) replaces the stored set with the fresh one."""
import json, subprocess, sys, time
from pathlib import Path
BASE = Path(__file__).resolve().parent.parent
TOOLS = BASE/'tools'
def load(p):
    d={}
    if Path(p).exists():
        for line in open(p):
            r=json.loads(line); d[r['slug']]=r
    return d
def main():
    apply = '--apply' in sys.argv
    tmp = BASE/'data'/'destinations_raw.jsonl'
    bak = BASE/'data'/'destinations_prev.jsonl'
    if tmp.exists(): tmp.rename(bak)
    subprocess.run([sys.executable, str(TOOLS/'fetch_destinations.py')], check=True)
    fresh_raw = load(tmp)
    # normalise fresh raw to location shape for key comparison
    stored = load(BASE/'data'/'locations.jsonl')
    fresh = {}
    for slug, r in fresh_raw.items():
        fresh[slug] = r
    added = sorted(set(fresh)-set(stored)); removed = sorted(set(stored)-set(fresh))
    changed = []
    for slug in sorted(set(fresh)&set(stored)):
        s=stored[slug]; f=fresh[slug]
        diffs={}
        for k in ('name','description','slurl','region','maturity'):
            if s.get(k)!=f.get(k): diffs[k]={'old':s.get(k),'new':f.get(k)}
        if sorted(s.get('categories',[]))!=sorted(f.get('categories',[])):
            diffs['categories']={'old':s.get('categories'),'new':f.get('categories')}
        if diffs: changed.append({'slug':slug,'diffs':diffs})
    entry={'ts':time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime()),
           'stored_count':len(stored),'fresh_count':len(fresh),
           'added':added,'removed':removed,'changed':changed}
    with open(BASE/'data'/'locations_changes.jsonl','a') as f: f.write(json.dumps(entry)+'\n')
    print(f"stored={len(stored)} fresh={len(fresh)} added={len(added)} removed={len(removed)} changed={len(changed)}")
    for s in added: print('  +', s)
    for s in removed: print('  -', s)
    for c in changed: print('  ~', c['slug'], ','.join(c['diffs'].keys()))
    if apply:
        subprocess.run([sys.executable, str(TOOLS/'build_locations.py')], check=True)
        if not a.quiet: print('stored set updated (--apply)')
    else:
        if bak.exists(): bak.rename(tmp)  # restore pre-refresh raw
        print('stored set NOT updated (no --apply); diff recorded in data/locations_changes.jsonl')
if __name__=='__main__': main()
