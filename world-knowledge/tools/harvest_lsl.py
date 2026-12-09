#!/usr/bin/env python3
"""HB-17 LSL index harvester (hand-run). Enumerates the LSL Portal's own
MediaWiki categories on wiki.secondlife.com and writes data/lsl_index.jsonl:
one entry per function/event/constant/type/keyword/flow-control page."""
import json, subprocess, time, urllib.parse
from pathlib import Path
BASE = Path(__file__).resolve().parent.parent
OUT = BASE / 'data' / 'lsl_index.jsonl'
API = 'https://wiki.secondlife.com/w/api.php'
CATS = {'LSL_Functions':'function','LSL_Events':'event','LSL_Constants':'constant',
        'LSL_Types':'type','LSL_Keywords':'keyword','LSL_Flow_Control':'flow_control'}
def api(params):
    url = API + '?' + urllib.parse.urlencode(params)
    out = subprocess.run(['curl','-s','--max-time','60',url], capture_output=True, text=True)
    return json.loads(out.stdout)
def members(cat):
    out=[]; cont=None
    while True:
        q={'action':'query','list':'categorymembers','cmtitle':'Category:'+cat,'cmlimit':'500','cmtype':'page','format':'json'}
        if cont: q['cmcontinue']=cont
        d=api(q)
        out += [m['title'] for m in d['query']['categorymembers']]
        cont=d.get('continue',{}).get('cmcontinue')
        if not cont: break
        time.sleep(0.3)
    return out
def main():
    n=0
    with open(OUT,'w') as f:
        for cat,kind in CATS.items():
            for title in members(cat):
                slug = urllib.parse.quote(title.replace(' ','_'))
                f.write(json.dumps({'domain':'scripting','language':'LSL','kind':kind,
                    'name':title,'source_url':f'https://wiki.secondlife.com/wiki/{slug}',
                    'source_type':'linden_wiki_community','category':cat})+'\n')
                n+=1
            print(cat,'done', flush=True)
    print('total', n)
if __name__=='__main__': main()
