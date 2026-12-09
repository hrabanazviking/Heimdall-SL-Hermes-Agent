#!/usr/bin/env python3
"""HB-17 vol3 slice2: crawl the /subcategory/ URL space.
The site links bubbles as href=/subcategory/<sub> on /destinations/<parent>
pages; inline JS rewrites them to /destinations/<parent>/<sub> (direct
/subcategory/* fetches 404). We follow the site's own links only: harvest
bubbles from home + every category page, map via the linking page's parent
segment (exactly the site's JS rule), crawl each canonical subcategory page
incl. pagination, collect /destination/<slug> links, diff vs stored+enum,
fetch full detail records for genuinely new slugs (same parser/fields as
tools/fetch_destinations.py + tools/build_locations.py)."""
import json, re, sys, time, urllib.request, urllib.parse, html as ihtml
from pathlib import Path
BASE = Path(__file__).resolve().parent.parent.parent  # world-knowledge/
STAGE = BASE/'vol3-staging'/'destinations'
ROOT='https://secondlife.com'
UA={'User-Agent':'Mozilla/5.0 (X11; Linux x86_64) HeimdallWorldKnowledge/1.0 (personal research)','Accept-Encoding':'identity'}
def log(m):
    print(time.strftime('%Y-%m-%dT%H:%M:%SZ',time.gmtime()), m, flush=True)
def get(url, tries=4):
    last=None
    for a in range(tries):
        try:
            req=urllib.request.Request(url, headers=UA)
            with urllib.request.urlopen(req, timeout=45) as r:
                return r.read().decode('utf-8','replace')
        except Exception as e:
            last=e; time.sleep(2*(a+1))
    raise last
def page_links(doc):
    return re.findall(r'href="(/destination/[a-z0-9][a-z0-9-]*)"', doc)
def bubbles(doc):
    return sorted(set(re.findall(r'href="(/subcategory/[a-z0-9][a-z0-9-]*)"', doc)))
def next_page(doc, catpath, page):
    m=re.search(r'href="(\?[0-9a-f]+_page='+str(page+1)+r')"', doc)
    return ROOT+catpath+m.group(1) if m else None
def crawl_listing(path, slug_sink, bubble_sink):
    """Crawl one listing path incl pagination. Returns pages fetched."""
    url=ROOT+path; page=1; n=0
    while url:
        try: doc=get(url)
        except Exception as e:
            log(f'FETCH FAIL {url}: {e}'); break
        n+=1
        for s in page_links(doc): slug_sink.setdefault(s, set()).add(path)
        for b in bubbles(doc): bubble_sink.setdefault(b, set()).add(path)
        url=next_page(doc, path, page); page+=1
        time.sleep(0.4)
    return n
def main():
    stored={}
    for line in open(BASE/'data'/'locations.jsonl'):
        r=json.loads(line); stored[r['slug']]=r
    enum=json.loads(open(BASE/'data'/'destinations_enum.json').read())
    enum_slugs={k.replace('/destination/','') for k in enum}
    stored_slugs=set(stored)
    log(f'stored={len(stored_slugs)} enum={len(enum_slugs)}')
    # Phase A: harvest bubbles from home + all seed category pages (page 1..n crawl also collects their slugs, but the census target is subcategory pages; category crawl here is only to discover bubbles, incl. bubbles on paginated pages)
    home=get(ROOT+'/destinations'); time.sleep(0.4)
    cats=sorted(set(re.findall(r'href="(/destinations/[a-z0-9/_-]+)"', home)))
    cats=[c for c in cats if not c.startswith('/destinations/howto')]
    log(f'seed categories from home: {len(cats)}')
    bubble_map={}  # /subcategory/x -> set of parent listing paths linking it
    cat_slugs={}
    for b in bubbles(home): bubble_map.setdefault(b,set()).add('/destinations')
    for cat in cats:
        crawl_listing(cat, cat_slugs, bubble_map)
    log(f'bubbles discovered: {len(bubble_map)}')
    # Map bubbles to canonical URLs using the site's JS rule: parent = last segment of linking page path.
    # Linking page /destinations/<parent> or /destinations/<parent>/<sub...> -> parent is last segment.
    canon={}  # canonical path -> {'bubble': b, 'linked_from': [...]}
    for b, parents in bubble_map.items():
        sub=b.replace('/subcategory/','')
        for p in parents:
            parent=p.rstrip('/').split('/')[-1]
            if p=='/destinations': continue  # home has no parent segment; bubbles there are rewritten vs. their category context elsewhere
            cp=f'/destinations/{parent}/{sub}'
            canon.setdefault(cp, {'bubble':b,'linked_from':set()})['linked_from'].add(p)
    log(f'canonical subcategory paths: {len(canon)}')
    # Phase B: crawl every canonical subcategory page incl pagination; iterate if new bubbles appear (nested)
    sub_slugs={}  # slug path -> set of subcategory paths
    crawled={}; queue=sorted(canon)
    seen_paths=set()
    while queue:
        path=queue.pop(0)
        if path in seen_paths: continue
        seen_paths.add(path)
        before=len(sub_slugs)
        pages=crawl_listing(path, sub_slugs, bubble_map)
        crawled[path]=pages
        # check for newly discovered bubbles from this page
        for b, parents in list(bubble_map.items()):
            sub=b.replace('/subcategory/','')
            for p in parents:
                if p==path:
                    parent=p.rstrip('/').split('/')[-1]
                    cp=f'/destinations/{parent}/{sub}'
                    if cp not in canon:
                        canon[cp]={'bubble':b,'linked_from':{p}}; queue.append(cp)
        log(f'crawled {path}: pages={pages} slugs_total={len(sub_slugs)}')
    census={
      'subcategory_bubbles_found': sorted(bubble_map),
      'bubble_linked_from': {b: sorted(ps) for b,ps in sorted(bubble_map.items())},
      'canonical_subcategory_pages': {p: {'bubble': canon[p]['bubble'], 'linked_from': sorted(canon[p]['linked_from']), 'pages_crawled': crawled.get(p,0)} for p in sorted(canon)},
      'pages_crawled_total': sum(crawled.values()),
      'slugs_by_subcategory_page': {p: sorted(s.replace('/destination/','') for s,srcs in sub_slugs.items() if p in srcs) for p in sorted(canon)},
      'all_slugs_via_subcategory': sorted(s.replace('/destination/','') for s in sub_slugs),
    }
    (STAGE/'subcategory_slugs.json').write_text(json.dumps(census, indent=1))
    all_sub={s.replace('/destination/','') for s in sub_slugs}
    new_slugs=sorted(all_sub - stored_slugs - enum_slugs)
    known=sorted(all_sub & stored_slugs)
    log(f'subcategory slugs total={len(all_sub)} already_stored={len(known)} new_vs_stored_and_enum={len(new_slugs)}')
    print('NEW_SLUGS:'+json.dumps(new_slugs), flush=True)
    # Phase C: fetch details for new slugs, same fields as build_locations.py
    sys.path.insert(0, str(BASE/'tools'))
    import fetch_destinations as fd
    now=time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime())
    with open(STAGE/'new_locations.jsonl','w') as out:
        for slug in new_slugs:
            cats_for=sorted({c.replace('/destinations/','') for c in sub_slugs.get('/destination/'+slug,set())})
            rec={'slug':'/destination/'+slug,'categories':cats_for}
            e=fd.fetch_detail(rec)
            out.write(json.dumps({'domain':'locations','name':e['name'],'slug':e['slug'],'slurl':e['slurl'],'region':e['region'],'coords':e['coords'],'categories':e['categories'],'description':e['description'],'maturity':e['maturity'],'source_url':e['detail_url'],'source_type':'linden_official','fetched_at':now,'fetch_error':e['fetch_error']})+'\n')
            out.flush(); log(f'detail {slug}: name={e["name"]!r} err={e["fetch_error"]}')
            time.sleep(0.4)
    log('DONE')
if __name__=='__main__': main()
