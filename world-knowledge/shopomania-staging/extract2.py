import json, re, collections
posts=json.load(open('posts_text.json'))
# exclusivity + happenings language
for kw in ['exclusive','early access','VIP','opening','party','gift','giveaway']:
    hits=[p for p in posts if kw.lower() in p['text'].lower()]
    print(kw, '->', len(hits), 'posts')
for p in posts:
    for m in re.finditer(r'[^\n]{0,80}exclusive[^\n]{0,60}', p['text'], re.I):
        print('EXCL:', p['date'][:10], m.group(0).strip()[:140])
