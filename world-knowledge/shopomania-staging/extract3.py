import json, re, collections
posts=json.load(open('posts_text.json'))
ev=json.load(open('events_raw.json'))
rows=[]
for name,lst in ev.items():
    wins=sorted(set(w for _,w in lst))
    rows.append((len(lst), name, lst[-1][0], lst[0][0], wins[0] if wins else ''))
for n,name,a,b,w in sorted(rows, reverse=True):
    print(f'{n:4d} | {name[:38]:38s} | {a}..{b} | e.g. {w}')
print('\n=== MAKERS (credit lines: Category | Maker - ...) ===')
mk=collections.Counter(); mkcat=collections.defaultdict(collections.Counter)
for p in posts:
    for line in p['text'].split('\n'):
        m=re.match(r'\s*([^|]{2,40})\|\s*([^\u2013\-\(]{2,45}?)\s*[\u2013\-]', line)
        if m:
            cat=maker=m.group(1).strip(); mkname=m.group(2).strip()
            mk[mkname]+=1; mkcat[mkname][cat]+=1
for name,n in mk.most_common(45):
    print(f'{n:4d} | {name[:34]:34s} | {dict(mkcat[name].most_common(3))}')
print('\n=== party contexts ===')
for p in posts:
    for m in re.finditer(r'[^\n]{0,60}party[^\n]{0,40}', p['text'], re.I):
        print(p['date'][:10], m.group(0).strip()[:110])
