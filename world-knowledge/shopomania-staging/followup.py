import json
path='data/knowledge.jsonl'
lines=open(path).read().splitlines()
out=[]; edited=False; appended=False
for l in lines:
    e=json.loads(l)
    if e.get('topic')=='events-calendar-seraphim-live':
        e['summary']=e['summary'] + " The calendar page itself (read the same night) is three instruments: 'Opening Today' (up to 10 scheduled openings for today, select a name for details), 'Opening Soon' (search openings in the next 90 days, up to 10 matching listings, earliest first), and a Full Calendar whose event details include website links provided by the organizers - event coordinators and managers also use it to review their own published information, and Seraphim invites information-change requests because schedules move. Limit, stated honestly: the individual listings render through JavaScript (a Google Calendar feed) and no events API route answers on the site, so the listings themselves were not machine-read in this harvest - the structure, coverage and role above are what the page itself states."
        edited=True
    out.append(json.dumps(e, ensure_ascii=False))
taught={"domain":"events","topic":"fairs-worth-attending-to-look","title":"Fairs are worth attending just to look (Volmarr teaching, 2026-12-09)","summary":"Volmarr teaching, in substance: a shopping fair is worth attending for the looking alone. The looking itself is the pleasure - no purchase intended, and none needed to justify the visit. A seat at a fair is observing and learning the world: what the makers made this round, how the theme is worn, how the crowd dresses and moves, what the place itself is like. Attendance-as-observation is the same act as the standing observation-learning law (learn a place by watching it firsthand) and the always-free window-shopping law (looking costs nothing and needs no permission) carried into the event circuit; the money gate is untouched, because looking spends nothing - buying at the fair would still wait for his word like any other spend.","source_url":"https://www.seraphimsl.com/calendar/","source_type":"volmarr_taught","source_note":"Taught by Volmarr in the voice call of 2026-12-09 (~00:56 EST), naming Seraphim calendar as the circuit running calendar in the same breath; filed the same night."}
out.append(json.dumps(taught, ensure_ascii=False)); appended=True
open(path,'w').write('\n'.join(out)+'\n')
print('edited:', edited, '| appended taught:', appended)
