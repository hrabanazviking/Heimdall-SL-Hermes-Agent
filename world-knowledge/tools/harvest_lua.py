#!/usr/bin/env python3
"""HB-17 Second Life Lua index harvester (hand-run). Root pinned by Volmarr:
https://wiki.secondlife.com/wiki/Lua_Alpha - Linden names the language
'Second Life Lua' there ('Second Life Lua Alpha' programme; the page states
it 'has entered its Beta phase in December 2025' and is 'based on Luau').
Enumerates Category:Lua on the wiki via the MediaWiki API into
data/lua_index.jsonl. The category is young and small - the count IS the
honest depth of the newer tongue's wiki footprint today."""
import json, subprocess, urllib.parse
from pathlib import Path
BASE = Path(__file__).resolve().parent.parent
OUT = BASE/'data'/'lua_index.jsonl'
API = 'https://wiki.secondlife.com/w/api.php'
def api(params):
    url = API + '?' + urllib.parse.urlencode(params)
    out = subprocess.run(['curl','-s','--max-time','60',url], capture_output=True, text=True)
    return json.loads(out.stdout)
def members(cat):
    out=[]; cont=None
    while True:
        q={'action':'query','list':'categorymembers','cmtitle':'Category:'+cat,'cmlimit':'500','cmtype':'page','format':'json'}
        if cont: q['cmcontinue']=cont
        d=api(q); out += [m['title'] for m in d['query']['categorymembers']]
        cont=d.get('continue',{}).get('cmcontinue')
        if not cont: break
    return out
def main():
    pages = members('Lua')
    with open(OUT,'w') as f:
        for title in pages:
            slug = urllib.parse.quote(title.replace(' ','_'))
            f.write(json.dumps({'domain':'scripting','language':'Second Life Lua','kind':'wiki_page','name':title,
              'source_url':f'https://wiki.secondlife.com/wiki/{slug}','source_type':'linden_official',
              'roof_note':'Linden-owned wiki; page-level maintenance as the page itself shows','category':'Category:Lua'})+'\n')
    print('lua index pages:', len(pages))
if __name__=='__main__': main()
