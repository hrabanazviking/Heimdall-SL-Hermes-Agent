#!/usr/bin/env python3
"""HB-17 Vol3 slice4: Modem World deeper sweep pages 11-30, STAGING ONLY.
Same gate (tools/modemworld_gate.py, consumer heimdall-world-knowledge), same record shapes as vol2 harvest_modemworld.py. Outputs only to vol3-staging/modemworld/."""
import json, re, sys, time, urllib.request, html as ihtml
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from modemworld_gate import ModemWorldGate
BASE = Path(__file__).resolve().parent.parent
OUT = BASE/'vol3-staging'/'modemworld'
OUT.mkdir(parents=True, exist_ok=True)
UA = {'User-Agent': 'Mozilla/5.0 (X11; Linux x86_64) HeimdallWorldKnowledge/1.0 (personal research)'}
START = int(sys.argv[1]) if len(sys.argv)>1 else 11
END = int(sys.argv[2]) if len(sys.argv)>2 else 30
def get(url):
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=45) as r: return r.read().decode('utf-8','replace')
def strip(t):
    t = re.sub(r'<[^>]+>', ' ', t or '')
    return re.sub(r'\s+', ' ', ihtml.unescape(t)).strip()
def domain_for(cats, title):
    c = ' '.join(cats).lower() + ' ' + title.lower()
    if 'exploring' in c or 'destination' in c: return 'locations'
    if 'art in second life' in c or 'culture' in c or 'people' in c: return 'culture'
    return 'general'
def filter_class(title, cats):
    blob = (title+' '+' '.join(cats)).lower()
    if 'space sunday' in blob or 'astronomy' in blob or 'spaceflight' in blob: return 'astronomy_space (Space Sunday series)'
    return 'other_non_sl'
def main():
    gate = ModemWorldGate()
    triage_log = open(OUT/'triage_new.jsonl','w')
    know = open(OUT/'knowledge_new.jsonl','w')
    reviews = open(OUT/'location_reviews_new.jsonl','w')
    examined=filed=skipped=rev=0
    filt={}
    dates=[]
    for p in range(START, END+1):
        try: feed = get(f'https://modemworld.me/feed/?paged={p}')
        except Exception as e:
            print(f'feed page {p} FAILED: {e}', flush=True); continue
        items = re.findall(r'<item>(.*?)</item>', feed, re.S)
        if not items:
            print(f'page {p}: NO ITEMS, stopping', flush=True); break
        for it in items:
            title = strip(re.search(r'<title>(?:<!\[CDATA\[)?(.*?)(?:\]\]>)?</title>', it, re.S).group(1)) if '<title>' in it else ''
            link = strip(re.search(r'<link>(.*?)</link>', it, re.S).group(1)) if '<link>' in it else ''
            date = strip(re.search(r'<pubDate>(.*?)</pubDate>', it, re.S).group(1)) if '<pubDate>' in it else ''
            cats = [strip(x) for x in re.findall(r'<category>(?:<!\[CDATA\[)?(.*?)(?:\]\]>)?</category>', it, re.S)]
            desc = strip(re.search(r'<description>(?:<!\[CDATA\[)?(.*?)(?:\]\]>)?</description>', it, re.S).group(1)) if '<description>' in it else ''
            examined+=1; dates.append(date)
            v = gate.judge(title+'. '+desc, {'title':title,'categories':cats})
            fc = None if v['verdict']=='file' else filter_class(title,cats)
            if fc: filt[fc]=filt.get(fc,0)+1
            triage_log.write(json.dumps({'title':title,'url':link,'date':date,'categories':cats,'verdict':v['verdict'],'reason':v['reason'],'filter_class':fc,'feed_page':p})+'\n'); triage_log.flush()
            if v['verdict']!='file':
                skipped+=1; continue
            filed+=1
            dom = domain_for(cats,title)
            entry = {'domain':dom,'topic':'modemworld','title':title,'summary':desc[:600],'source_url':link,'source_type':'community_described','source_name':'Modem World (Inara Pey)','date':date,'categories':cats,'gate_reason':v['reason']}
            if dom=='locations':
                try:
                    page = get(link)
                    slurls = sorted(set(re.findall(r'(?:secondlife://[^"\' <]+|maps\.secondlife\.com/secondlife/[^"\' <]+)', page)))
                    imgs = sorted(set(re.findall(r'<img[^>]+src="(https://modemworld\.me/wp-content/uploads/[^"]+)"', page)))[:3]
                    entry['slurls']=slurls; entry['picture_refs']=imgs
                    reviews.write(json.dumps({'place_title':title,'review_url':link,'reviewer':'Inara Pey (Modem World)','date':date,'slurls':slurls,'excerpt':desc[:600],'picture_refs':imgs,'source_type':'community_described','review_sourced':True})+'\n'); reviews.flush()
                    rev+=1
                except Exception as e:
                    entry['page_fetch_error']=str(e)
                time.sleep(0.3)
            know.write(json.dumps(entry)+'\n'); know.flush()
        print(f'page {p}: examined={examined} filed={filed} skipped={skipped} reviews={rev} filt={filt}', flush=True)
        time.sleep(0.4)
    for f in (triage_log,know,reviews): f.close()
    print(f'DONE examined={examined} filed={filed} filtered_out={skipped} location_reviews={rev} filt={filt}')
    print('DATES first=',dates[0] if dates else None,' last=',dates[-1] if dates else None)
if __name__=='__main__': main()
