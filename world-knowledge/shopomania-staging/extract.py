import json, re, collections
posts=json.load(open('posts_text.json'))
raw=json.load(open('posts_all.json'))
# SLurls in raw html
urls=collections.Counter()
for p in raw:
    for u in re.findall(r'href="(https?://(?:maps\.)?secondlife\.com[^"]+|http://slurl\.com[^"]+)"', p['content']):
        urls[u]+=1
print('SLURL-ish links:', sum(urls.values()), 'distinct', len(urls))
for u,n in urls.most_common(8): print(' ', n, u[:110])
# event windows: (Name ... month d - month d)
months='january|february|march|april|may|june|july|august|september|october|november|december|jan|feb|mar|apr|jun|jul|aug|sep|sept|oct|nov|dec'
ev=collections.defaultdict(list)
pat=re.compile(r'\(([^()]{2,60}?)\s+(?:event\s+)?((?:'+months+r')\s*\d{1,2}\s*[\-\u2013]\s*(?:'+months+r')?\s*\d{1,2}(?:\s*,?\s*20\d\d)?)\)', re.I)
for p in posts:
    for name,win in pat.findall(p['text']):
        name=name.strip(' .')
        ev[name].append((p['date'][:10], win.strip()))
print('\n=== EVENTS with dated windows ===')
for name,lst in sorted(ev.items(), key=lambda kv:-len(kv[1])):
    wins=sorted(set(w for _,w in lst))
    print(f'{name}: {len(lst)} mentions, {len(wins)} distinct windows, posts {lst[-1][0]}..{lst[0][0]}')
    for w in wins[:6]: print('    ', w)
json.dump({k:v for k,v in ev.items()}, open('events_raw.json','w'))
