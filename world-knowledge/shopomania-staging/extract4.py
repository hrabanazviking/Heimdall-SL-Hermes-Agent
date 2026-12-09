import json, re, collections, urllib.parse
raw=json.load(open('posts_all.json'))
regions=collections.Counter()
for p in raw:
    for u in re.findall(r'href="https?://maps\.secondlife\.com/secondlife/([^"/]+)/', p['content']):
        regions[urllib.parse.unquote(u)]+=1
print('=== top SLurl regions ===')
for r,n in regions.most_common(25): print(f'{n:4d} | {r}')
posts=json.load(open('posts_text.json'))
for probe in ['Guapa','Heaux','MUDSKIN','RAMA','DOUX','Stealthic','KUNI','MICHAN','LeLUTKA','GENUS']:
    hits=[p for p in posts if probe.lower() in p['text'].lower()]
    print(probe,'posts:',len(hits))
gifts=[p for p in posts if re.search(r'gift', p['text'], re.I)]
print('gift posts:', len(gifts))
for p in gifts[:6]:
    for line in p['text'].split('\n'):
        if 'gift' in line.lower(): print('  ', p['date'][:10], line.strip()[:120])
