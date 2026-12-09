import importlib.util, os, re, sys
from pathlib import Path
_HOME=Path.home()
TRIAGE_PY=Path(os.environ.get('ALCHEMY_TRIAGE_PY', str(_HOME/'forges/tviheimr-campaign/src/tviheimr/connectors/triage.py')))
REFLEX_PY=Path(os.environ.get('ALCHEMY_REFLEX_PY', str(_HOME/'forges/hugrgate-readiness/hugrgate/reflex_api.py')))
def _load(n,p):
 spec=importlib.util.spec_from_file_location(n,str(p)); m=importlib.util.module_from_spec(spec); sys.modules[n]=m; spec.loader.exec_module(m); return m
_t=_load('hg_triage_vem',TRIAGE_PY); _r=_load('hg_reflex_vem',REFLEX_PY)
STRONG=['second life','secondlife','linden lab','slurl','in-world','inworld','virtual ability island','abyss observatory','community virtual library','digital citizenship outpost']
PLAT=['avatar','prim','mesh','teleport','region','viewer','building','build','script','texture','campus','virtual world','virtual environment','metaverse','online presence','digital footprint']
TOPIC=['identity','privacy','copyright','branding','community','communities','relationships','etiquette','conventions','teamwork','collaboration','content creation','produser','metaliteracy','digital citizenship','accessibility','disability','persona','presentation','communication','writing','blogging','assessment','copyright']
def hits(low,terms): return sorted({t for t in terms if re.search(r'\b'+re.escape(t)+r'\b',low)})
def features(text,meta=None):
 meta=meta or {}; low=' '+(text or '').lower()+' '; title=' '+(meta.get('title','') or '').lower()+' '
 cats=meta.get('categories',[]) or []; tags=meta.get('tags',[]) or []
 catlow=' '.join(cats).lower(); taglow=' '.join(tags).lower()
 strong=hits(low+title,STRONG); plat=hits(low+title,PLAT); topic=hits(low+title+taglow,TOPIC)
 sl_abbr=bool(re.search(r'\bsl\b',low+title))
 class_cat=any('class summaries' in c.lower() or 'class resources' in c.lower() for c in cats)
 wc=len((text or '').split())
 score=2*len(strong)+len(plat)+len(topic)+(3 if sl_abbr else 0)+(3 if class_cat else 0)
 useful=bool(wc>=100 and (strong or sl_abbr or class_cat or len(plat)>=2 or len(topic)>=2))
 return {'useful':useful,'relevance_score':score,'strong_hits':len(strong),'platform_hits':len(plat),'topic_hits':len(topic),'sl_abbr':sl_abbr,'class_category':class_cat,'word_count':wc,'strong_terms':strong,'platform_terms':plat,'topic_terms':topic}
class VEMGate:
 def __init__(self):
  self.triage=_t.HugrGateTriage(urgent_kinds={'knowledge'},noise_kinds={'irrelevant'},reflexes={'knowledge':'vem-file','irrelevant':'vem-skip'})
  reg=_r.ReflexRegistry(consumer='heimdall-world-knowledge')
  reg.register('vem-file','vem_file',{'source':'virtualenvironmentsmodule','kind':'blog-post','where':{'useful':True}})
  reg.register('vem-skip','vem_skip',{'source':'virtualenvironmentsmodule','kind':'blog-post','where':{'useful':False}})
  self.registry=reg
 def judge(self,text,meta=None):
  f=features(text,meta); kind='knowledge' if f['useful'] else 'irrelevant'
  d=self.triage.judge({'kind':kind,'severity':'routine'}); v=self.registry.judge_one({'source':'virtualenvironmentsmodule','kind':'blog-post','payload':f}); fires=v['fires']
  if d.escalate and 'vem_file' in fires: verdict='file'
  elif d.verdict.value=='noise' and 'vem_skip' in fires: verdict='skip'
  elif 'vem_file' in fires: verdict='file'
  else: verdict='skip'
  reason=f"{verdict}: HugrGate triage={d.verdict.value}/{d.rule} ({d.reason}); reflex_fires={fires}; score={f['relevance_score']} strong={f['strong_hits']} platform={f['platform_hits']} topic={f['topic_hits']} sl_abbr={f['sl_abbr']} class_cat={f['class_category']} words={f['word_count']}"
  return {'verdict':verdict,'reason':reason,'features':f}
