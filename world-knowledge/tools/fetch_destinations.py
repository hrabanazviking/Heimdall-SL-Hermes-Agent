#!/usr/bin/env python3
"""HB-17 Destination Guide fetcher (hand-run). Stdlib only.
Phase 1: enumerate every category page at secondlife.com/destinations and
walk pagination, persisting the slug set to data/destinations_enum.json.
Phase 2: fetch every /destination/<slug> detail page (4 polite workers,
retry x2 on failure) and write data/destinations_raw.jsonl."""
import json, re, sys, time, urllib.request, urllib.parse, html as ihtml
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
BASE = Path(__file__).resolve().parent.parent
RAW = BASE / 'data' / 'destinations_raw.jsonl'
ENUM = BASE / 'data' / 'destinations_enum.json'
LOG = BASE / 'data' / 'fetch.log'
UA = {'User-Agent': 'Mozilla/5.0 (X11; Linux x86_64) HeimdallWorldKnowledge/1.0 (personal research)'}
ROOT = 'https://secondlife.com'

def get(url):
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=45) as r:
        return r.read().decode('utf-8', 'replace')

def log(msg):
    line = time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime()) + ' ' + msg
    print(line, flush=True)
    with open(LOG, 'a') as f: f.write(line + '\n')

def enumerate_all():
    home = get(ROOT + '/destinations')
    cats = sorted(set(re.findall(r'href="(/destinations/[a-z0-9/_-]+)"', home)))
    cats = [c for c in cats if not c.startswith('/destinations/howto')]
    log(f'categories: {len(cats)}')
    seen = {}
    for cat in cats:
        url = ROOT + cat; page = 1
        while url:
            try: doc = get(url)
            except Exception as e:
                log(f'FETCH FAIL {url}: {e}'); break
            links = re.findall(r'href="(/destination/[a-z0-9][a-z0-9-]*)"', doc)
            for slug in links:
                seen.setdefault(slug, {'slug': slug, 'categories': set()})
                seen[slug]['categories'].add(cat.replace('/destinations/', ''))
            m = re.search(r'href="(\?[0-9a-f]+_page=' + str(page + 1) + r')"', doc)
            if m: url = ROOT + cat + m.group(1); page += 1; time.sleep(0.3)
            else: url = None
        time.sleep(0.3)
    out = {s: {'slug': s, 'categories': sorted(r['categories'])} for s, r in seen.items()}
    ENUM.write_text(json.dumps(out))
    log(f'enumeration done: {len(out)} destinations -> {ENUM}')
    return out

def fetch_detail(rec):
    slug = rec['slug']; url = ROOT + slug
    entry = {'slug': slug.replace('/destination/', ''), 'detail_url': url,
             'categories': rec['categories'], 'name': None, 'description': None,
             'slurl': None, 'region': None, 'coords': None, 'maturity': None,
             'fetch_error': None}
    doc = None
    for attempt in range(3):
        try: doc = get(url); break
        except Exception as e:
            entry['fetch_error'] = str(e); time.sleep(2 * (attempt + 1))
    if doc is None: return entry
    entry['fetch_error'] = None
    m = re.search(r'<meta[^>]+name="description"[^>]+content="([^"]*)"', doc) or re.search(r'<meta[^>]+content="([^"]*)"[^>]+name="description"', doc)
    if m: entry['description'] = ihtml.unescape(m.group(1)).strip() or None
    m = re.search(r'maps\.secondlife\.com/secondlife/([^"\' <]+)', doc)
    if m:
        entry['slurl'] = 'https://maps.secondlife.com/secondlife/' + m.group(1)
        parts = m.group(1).split('/')
        if len(parts) >= 4:
            entry['region'] = urllib.parse.unquote(parts[0]); entry['coords'] = parts[1:4]
    m = re.search(r'<title>(.*?)\s*\|\s*Second Life Destinations</title>', doc, re.S)
    if not m: m = re.search(r'<meta[^>]+property="og:title"[^>]+content="([^"]*)"', doc)
    if m: entry['name'] = ihtml.unescape(re.sub('<[^>]+>', '', m.group(1))).strip() or None
    m = re.search(r'dg-destination-rating[^>]*>\s*(General|Moderate|Adult)\s*<', doc) or re.search(r'(General|Moderate|Adult)\s*(?:Maturity|Rated|rating)', doc)
    if m: entry['maturity'] = m.group(1)
    return entry

def main():
    seen = enumerate_all()
    done = 0
    with open(RAW, 'w') as out, ThreadPoolExecutor(max_workers=4) as ex:
        for entry in ex.map(fetch_detail, sorted(seen.values(), key=lambda r: r['slug'])):
            out.write(json.dumps(entry) + '\n'); out.flush()
            done += 1
            if done % 200 == 0: log(f'details {done}/{len(seen)}')
    log(f'DONE: {done} detail records -> {RAW}')

if __name__ == '__main__':
    main()
