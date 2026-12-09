import json, urllib.request
base='https://public-api.wordpress.com/rest/v1.1/sites/slshopomania.wordpress.com/posts?number=100&fields=date,slug,title,URL,content&offset='
all=[]
off=0
while True:
    req=urllib.request.Request(base+str(off), headers={'User-Agent':'Mozilla/5.0'})
    d=json.load(urllib.request.urlopen(req, timeout=60))
    posts=d.get('posts',[])
    all.extend(posts)
    print('offset',off,'got',len(posts),'found',d.get('found'))
    if len(posts)<100: break
    off+=100
json.dump(all, open('posts_all.json','w'))
print('TOTAL', len(all))
print('newest', all[0]['date'], all[0]['slug'])
print('oldest', all[-1]['date'], all[-1]['slug'])
