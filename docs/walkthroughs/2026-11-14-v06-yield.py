import json,glob,collections,sys
IN='/tmp/v06b/'
cards=json.load(open(IN+'card-map.json'))['cards']
tags={}
for f in glob.glob(IN+'tags-*.txt')+glob.glob(IN+'r1-*.txt'):
    for l in open(f):
        p=[x.strip() for x in l.split('|')]
        if len(p)>=2 and p[0].startswith('T'): tags[p[0]]=set(c.strip() for c in p[1].split(','))
tmpl=json.load(open(IN+'templates.json'))
occ={}
for t in (tmpl if isinstance(tmpl,list) else tmpl.get('templates',tmpl)):
    if isinstance(t,dict):
        i=t.get('id') or t.get('tid'); occ[i]=(t.get('own',0) or 0)+(t.get('precon',0) or 0)
BASEKW={'keyword:'+k for k in 'flying haste trample vigilance deathtouch lifelink first-strike first strike double-strike double strike menace reach indestructible hexproof shroud ward intimidate fear changeling islandwalk landwalk'.split()}
PARTS={'filter-type','filter-controller','filter-subtype','filter-stat','condition','restriction','duration-eot'}
B=PARTS|{'activated','cost-mana','cost-tap','cost-sacrifice','cost-discard','cost-life','mana-add','mana-choice','target','count-variable','draw','damage','destroy','exile','bounce','life-gain','life-loss','token-create','counters-p1p1','counters-other','pump-temporary','tap-untap','discard','tutor','graveyard-return','sacrifice-effect','look-at-top','mill','gain-control','copy','fight','prevent-damage','each-player','keyword:cycling'}|BASEKW
D=B|{'attach','keyword:equip','keyword-grant','pump-static','static','keyword:reconfigure','keyword:living-weapon'}
E=D|{'triggered-etb','triggered-attack','triggered-dies','triggered-damage','triggered-other','triggered-step','triggered-cast'}
C=E|{'replacement','land-extra'}
SL=[('A (parts only)',PARTS),('B',B),('B+D',D),('B+D+E',E),('B+D+E+C',C)]
unp={n:c for n,c in cards.items() if c['status']=='unparseable'}
print('unparseable cards',len(unp))
def covered(cs,S): return all(t in tags and tags[t]<=S for t in c['templates'])
res=[]
for name,S in SL:
    ok=[n for n,c in unp.items() if c['templates'] and all(t in tags and tags[t]<=S for t in c['templates'])]
    tc=sum(1 for t,g in tags.items() if g<=S)
    oc=sum(occ.get(t,0) for t,g in tags.items() if g<=S)
    own=[n for n in ok if any(d.startswith('own') for d in unp[n]['decks'])]
    print(f'{name}: cards {len(ok)} (own-deck {len(own)}), templates {tc}, occurrences {oc}')
# equipment-heavy own deck
decks=collections.Counter(d for c in unp.values() for d in c['decks'])
print(decks.most_common(8))
for name,S in SL:
    for dk in ['own:dain']:
        tot=[n for n,c in unp.items() if dk in c['decks']]
        ok=[n for n in tot if unp[n]['templates'] and all(t in tags and tags[t]<=S for t in unp[n]['templates'])]
        print(' ',name,dk,len(ok),'/',len(tot))
# near misses for B: cards missing exactly one concept
miss=collections.Counter()
for n,c in unp.items():
    need=set().union(*[tags.get(t,{'?'}) for t in c['templates']]) if c['templates'] else {'?'}
    m=need-C
    for x in m: miss[x]+=1
print('blockers beyond C (cards needing):',miss.most_common(12))
