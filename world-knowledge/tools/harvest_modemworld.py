#!/usr/bin/env python3
"""HB-17 Modem World harvester (hand-run). Walks modemworld.me's RSS feed
(pages 1..N), runs every post through the HugrGate gate
(tools/modemworld_gate.py), logs EVERY verdict to
data/modemworld_triage.jsonl, and files the Second Life posts:
  - knowledge entries -> data/modemworld_knowledge.jsonl
  - destination/exploration posts -> also data/location_reviews.jsonl
    (review-sourced, SLurls extracted from the post page, pictures
    referenced by URL, never copied)
Non-SL posts never enter the book. Source: community_described
(Inara Pey, resident expert voice)."""
import json, re, sys, time, urllib.request, html as ihtml
import xml.etree.ElementTree as ET
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from modemworld_gate import ModemWorldGate
BASE = Path(__file__).resolve().parent.parent
UA = {'User-Agent': 'Mozilla/5.0 (X11; Linux x86_64) HeimdallWorldKnowledge/1.0 (personal research)'}
PAGES = int(sys.argv[1]) if len(sys.argv) > 1 else 10
def get(url):
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=45) as r: return r.read().decode('utf-8', 'replace')
def strip(t):
    t = re.sub(r'<[^>]+>', ' ', t or '')
    return re.sub(r'\s+', ' ', ihtml.unescape(t)).strip()
def domain_for(cats, title):
    c = ' '.join(cats).lower() + ' ' + title.lower()
    if 'exploring' in c or 'destination' in c: return 'locations'
    if 'art in second life' in c or 'culture' in c or 'people' in c: return 'culture'
    return 'general'
def main():
    gate = ModemWorldGate()
    triage_log = open(BASE/'data'/'modemworld_triage.jsonl', 'w')
    know = open(BASE/'data'/'modemworld_knowledge.jsonl', 'w')
    reviews = open(BASE/'data'/'location_reviews.jsonl', 'w')
    examined = filed = skipped = rev = 0
    for p in range(1, PAGES + 1):
        try: feed = get(f'https://modemworld.me/feed/?paged={p}')
        except Exception as e:
            print(f'feed page {p} FAILED: {e}', flush=True); continue
        items = re.findall(r'<item>(.*?)</item>', feed, re.S)
        for it in items:
            title = strip(re.search(r'<title>(?:<!\[CDATA\[)?(.*?)(?:\]\]>)?</title>', it, re.S).group(1)) if '<title>' in it else ''
            link = strip(re.search(r'<link>(.*?)</link>', it, re.S).group(1)) if '<link>' in it else ''
            date = strip(re.search(r'<pubDate>(.*?)</pubDate>', it, re.S).group(1)) if '<pubDate>' in it else ''
            cats = [strip(x) for x in re.findall(r'<category>(?:<!\[CDATA\[)?(.*?)(?:\]\]>)?</category>', it, re.S)]
            desc = strip(re.search(r'<description>(?:<!\[CDATA\[)?(.*?)(?:\]\]>)?</description>', it, re.S).group(1)) if '<description>' in it else ''
            examined += 1
            v = gate.judge(title + '. ' + desc, {'title': title, 'categories': cats})
            triage_log.write(json.dumps({'title': title, 'url': link, 'date': date, 'categories': cats, 'verdict': v['verdict'], 'reason': v['reason']}) + '\n'); triage_log.flush()
            if v['verdict'] != 'file':
                skipped += 1; continue
            filed += 1
            dom = domain_for(cats, title)
            entry = {'domain': dom, 'topic': 'modemworld', 'title': title, 'summary': desc[:600],
                     'source_url': link, 'source_type': 'community_described', 'source_name': 'Modem World (Inara Pey)',
                     'date': date, 'categories': cats, 'gate_reason': v['reason']}
            if dom == 'locations':
                try:
                    page = get(link)
                    slurls = sorted(set(re.findall(r'(?:secondlife://[^"\' <]+|maps\.secondlife\.com/secondlife/[^"\' <]+)', page)))
                    imgs = sorted(set(re.findall(r'<img[^>]+src="(https://modemworld\.me/wp-content/uploads/[^"]+)"', page)))[:3]
                    body = strip(page)
                    entry['slurls'] = slurls; entry['picture_refs'] = imgs
                    reviews.write(json.dumps({'place_title': title, 'review_url': link, 'reviewer': 'Inara Pey (Modem World)',
                        'date': date, 'slurls': slurls, 'excerpt': desc[:600], 'picture_refs': imgs,
                        'source_type': 'community_described', 'review_sourced': True}) + '\n'); reviews.flush()
                    rev += 1
                except Exception as e:
                    entry['page_fetch_error'] = str(e)
                time.sleep(0.3)
            know.write(json.dumps(entry) + '\n'); know.flush()
        print(f'page {p}: examined={examined} filed={filed} skipped={skipped} reviews={rev}', flush=True)
        time.sleep(0.4)
    for f in (triage_log, know, reviews): f.close()
    print(f'DONE examined={examined} filed={filed} filtered_out={skipped} location_reviews={rev}')
if __name__ == '__main__': main()
