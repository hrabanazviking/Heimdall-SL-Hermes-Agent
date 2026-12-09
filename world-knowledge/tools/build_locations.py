#!/usr/bin/env python3
"""HB-17: build data/locations.jsonl from data/destinations_raw.jsonl."""
import json, sys, time
from pathlib import Path
BASE = Path(__file__).resolve().parent.parent
raw = BASE/'data'/'destinations_raw.jsonl'; out = BASE/'data'/'locations.jsonl'
now = time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime())
n=0
with open(raw) as f, open(out,'w') as o:
    for line in f:
        r=json.loads(line)
        o.write(json.dumps({'domain':'locations','name':r['name'],'slug':r['slug'],
          'slurl':r['slurl'],'region':r['region'],'coords':r['coords'],
          'categories':r['categories'],'description':r['description'],
          'maturity':r['maturity'],'source_url':r['detail_url'],
          'source_type':'linden_official','fetched_at':now,'fetch_error':r['fetch_error']})+'\n')
        n+=1
print('locations built:', n)
