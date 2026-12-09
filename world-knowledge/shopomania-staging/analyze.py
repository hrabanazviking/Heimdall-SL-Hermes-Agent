import json, re, html, collections
posts=json.load(open('posts_all.json'))
def text(h):
    h=re.sub(r'<br\s*/?>','\n',h); h=re.sub(r'</p>','\n',h); h=re.sub(r'<[^>]+>','',h)
    return html.unescape(h)
sample=[p for p in posts if p['slug']=='look-576'][0]
print('=== SAMPLE look-576 raw text ===')
print(text(sample['content'])[:1800])
print('=== posts per year ===')
c=collections.Counter(p['date'][:4] for p in posts)
print(sorted(c.items()))
looks=[p for p in posts if re.match(r'look-\d+$', p['slug'])]
nums=sorted(int(p['slug'].split('-')[1]) for p in looks)
print('look posts:', len(looks), 'min', nums[0], 'max', nums[-1])
json.dump([{'date':p['date'],'slug':p['slug'],'title':p['title'],'text':text(p['content'])} for p in posts], open('posts_text.json','w'))
