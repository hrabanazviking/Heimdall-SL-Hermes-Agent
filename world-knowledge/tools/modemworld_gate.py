#!/usr/bin/env python3
"""HB-17 Modem World gate: is this post Second Life material for the book?
The SAME real HugrGate pattern proven in HB-14 (~/heimdall/knowledge/
knowledge_triage.py is the house reference): the same HugrGate code the
Alchemy loads, loaded by the same paths; declared reflexes over
deterministic features; the verdict is HugrGate's outputs only.
Consumer: 'heimdall-world-knowledge'. Reflexes: mw-file / mw-skip."""
from __future__ import annotations
import importlib.util, os, re
from pathlib import Path
_HOME=Path.home()
TRIAGE_PY=Path(os.environ.get('ALCHEMY_TRIAGE_PY', str(_HOME/'forges/tviheimr-campaign/src/tviheimr/connectors/triage.py')))
REFLEX_PY=Path(os.environ.get('ALCHEMY_REFLEX_PY', str(_HOME/'forges/hugrgate-readiness/hugrgate/reflex_api.py')))
def _load(name,path):
    import sys as _s
    spec=importlib.util.spec_from_file_location(name,str(path)); mod=importlib.util.module_from_spec(spec); _s.modules[name]=mod; spec.loader.exec_module(mod); return mod
_triage_mod=_load('hugrgate_triage_mw',TRIAGE_PY)
_reflex_mod=_load('hugrgate_reflex_api_mw',REFLEX_PY)
SL_STRONG=['second life','secondlife','linden lab','linden dollar','linden dollars','slurl','destination guide','in-world','inworld']
SL_PLATFORM=['viewer','region','simulator','grid','avatar','prim','mesh','lsl','slua','luau','marketplace','firestorm','user group','sug','ccug','tpvd','office hour','meeting summary','viewer release','linden homes','bellisseria','rollout','mainland','estate','parcel','tier','scripting','texture','alpha channel','linden home']
SL_PLACES=['exploring','destination','exhibition','gallery','installation','museum','club','roleplay','role-play','store opening','event']
OTHER_WORLD=['opensim','open simulator','osgrid','kitely','sansar','vrchat','roblox','minecraft','elite dangerous','star citizen','kerbal','spacex','nasa','astronomy','telescope','mars rover','iss ','space station']
def _hits(low,terms):
    return sorted({t for t in terms if re.search(r'\b'+re.escape(t)+r'\b',low)})
SL_CATEGORIES=['second life','user group','viewer','simulator','exploring','destination','linden','sl ']
def features(text,meta=None):
    meta=meta or {}
    low=' '+(text or '').lower()+' '; m=' '+str(meta.get('title','')).lower()+' '+' '.join(meta.get('categories',[])).lower()+' '
    strong=_hits(low+m,SL_STRONG); plat=_hits(low+m,SL_PLATFORM); places=_hits(low+m,SL_PLACES); other=_hits(low+m,OTHER_WORLD)
    cats=[' '+c.lower()+' ' for c in meta.get('categories',[])]
    cat_hits=sum(1 for c in cats if any(k in c for k in SL_CATEGORIES))
    score=2*len(strong)+len(plat)+len(places)-2*len(other)
    useful=bool((len(strong)>=1 and score>=2) or score>=5 or (cat_hits>=2 and len(other)==0))
    tags=[]
    if strong: tags.append('sl-named')
    if places: tags.append('places')
    if other: tags.append('other-world-signals')
    return {'useful':useful,'relevance_score':score,'strong_hits':len(strong),'platform_hits':len(plat),'place_hits':len(places),'other_hits':len(other),'category_hits':cat_hits,'strong_terms':strong,'platform_terms':plat,'place_terms':places,'other_terms':other,'tags':sorted(set(tags))}
class ModemWorldGate:
    def __init__(self):
        self.triage=_triage_mod.HugrGateTriage(urgent_kinds={'knowledge'},noise_kinds={'irrelevant'},reflexes={'knowledge':'mw-file','irrelevant':'mw-skip'})
        reg=_reflex_mod.ReflexRegistry(consumer='heimdall-world-knowledge')
        reg.register('mw-file','mw_file',{'source':'modemworld','kind':'blog-post','where':{'useful':True}})
        reg.register('mw-skip','mw_skip',{'source':'modemworld','kind':'blog-post','where':{'useful':False}})
        self.registry=reg
    def judge(self,text,meta=None):
        f=features(text,meta); kind='knowledge' if f['useful'] else 'irrelevant'
        d=self.triage.judge({'kind':kind,'severity':'routine'})
        v=self.registry.judge_one({'source':'modemworld','kind':'blog-post','payload':f})
        fires=v['fires']
        if d.escalate and 'mw_file' in fires: verdict='file'
        elif d.verdict.value=='noise' and 'mw_skip' in fires: verdict='skip'
        elif 'mw_file' in fires: verdict='file'
        else: verdict='skip'
        reason=f"{verdict}: HugrGate triage={d.verdict.value}/{d.rule} ({d.reason}); reflex_fires={fires}; score={f['relevance_score']} strong={f['strong_hits']} platform={f['platform_hits']} places={f['place_hits']} other={f['other_hits']} categories={f['category_hits']}"
        return {'verdict':verdict,'reason':reason,'features':f,'triage':{'verdict':d.verdict.value,'escalate':d.escalate,'rule':d.rule}}
