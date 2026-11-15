# Slice B yield with B's real node list (ruling 50fa442 ask 1/2): B1 as shipped (0.3.1), B2 as planned, then D1, D2.
# Usage: python3 -I 2026-11-14-slice-b-yield.py <dir with card-map.json, tags-*.txt, r1-*.txt>
# Same rule as 2026-11-14-v06-yield.py: an unparseable card is unlocked when every template's tags are inside the set.
# Tags are coarse (bulk-AI): e.g. cost-sacrifice also covers sacrificing other permanents, which B1 does not ship, so each
# number is still an upper bound for that concept set; effects B1's activated abilities lack (destroy, tokens, ...) are
# left OUT of the B sets here, so a card needing them waits for a later set.
import json, glob, sys, collections
IN = sys.argv[1].rstrip('/') + '/'
cards = json.load(open(IN + 'card-map.json'))['cards']
tags = {}
for f in glob.glob(IN + 'tags-*.txt') + glob.glob(IN + 'r1-*.txt'):
    for l in open(f):
        p = [x.strip() for x in l.split('|')]
        if len(p) >= 2 and p[0].startswith('T'): tags[p[0]] = set(c.strip() for c in p[1].split(','))
BASEKW = {'keyword:' + k for k in 'flying haste trample vigilance deathtouch lifelink first-strike double-strike menace reach indestructible hexproof shroud ward'.split()}
PARTS = {'filter-type', 'filter-controller', 'filter-subtype', 'filter-stat', 'condition', 'restriction'}
B1 = PARTS | BASEKW | {'activated', 'cost-mana', 'cost-tap', 'cost-sacrifice', 'cost-discard', 'cost-life', 'target', 'draw', 'damage',
                       'life-gain', 'life-loss', 'counters-p1p1', 'each-player', 'keyword:cycling'}
B2 = B1 | {'mana-add', 'mana-choice', 'pump-temporary', 'keyword-grant', 'gain-control', 'duration-eot'}
D1 = B2 | {'static', 'pump-static'}
D2 = D1 | {'attach', 'keyword:equip', 'keyword:reconfigure', 'keyword:living-weapon'}
unp = {n: c for n, c in cards.items() if c['status'] == 'unparseable'}
def unlocked(S, deck=None):
    return [n for n, c in unp.items() if c['templates'] and all(t in tags and tags[t] <= S for t in c['templates'])
            and (deck is None or deck in c['decks'])]
dain = [n for n, c in unp.items() if 'own:dain' in c['decks']]
print(f'unparseable {len(unp)}; own:dain unparseable {len(dain)}')
for name, S in [('B1 (as shipped)', B1), ('B1+B2', B2), ('B+D1', D1), ('B+D1+D2', D2)]:
    ok = unlocked(S)
    own = [n for n in ok if any(d.startswith('own') for d in unp[n]['decks'])]
    print(f'{name}: cards {len(ok)} (own-deck {len(own)}, own:dain {len(unlocked(S, "own:dain"))})')
