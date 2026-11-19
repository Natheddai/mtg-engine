"""Layer-4 model for one object (types + a subtype marker), controller fixed per entry source. Entry:
(sel, other, op, srcctl, src_is_o, ts). sel: each | you (both require Creature); op: addC | remC | addSub."""
import itertools, sys
sys.setrecursionlimit(10000)
def applies(e, st, ctl):
    sel, other, op, sc, sio, ts = e
    if other and sio: return False
    return 'C' in st[0] and (sel == 'each' or ctl == sc)
def eff(e, st):
    t, s = st; op = e[2]
    if op == 'addC': return (t | {'C'}, s)
    if op == 'remC': return (t - {'C'}, s)
    return (t, s | {'F'})
def deps(rem, st, ctl):
    d = {}
    for e in rem:
        d[e] = set()
        for f in rem:
            if f is e: continue
            st2 = eff(f, st) if applies(f, st, ctl) else st
            if applies(e, st, ctl) != applies(e, st2, ctl): d[e].add(f)
    return d
def sccs(nodes, d):
    idx, low, stk, on, out, c = {}, {}, [], set(), [], [0]
    def strong(v):
        idx[v] = low[v] = c[0]; c[0] += 1; stk.append(v); on.add(v)
        for w in d[v]:
            if w not in idx: strong(w); low[v] = min(low[v], low[w])
            elif w in on: low[v] = min(low[v], idx[w])
        if low[v] == idx[v]:
            comp = set()
            while True:
                w = stk.pop(); on.discard(w); comp.add(w)
                if w is v: break
            out.append(comp)
    for v in nodes:
        if v not in idx: strong(v)
    return out
def pick_free(rem, d):
    free = [e for e in rem if not d[e]]
    if free: return free
    comps = [s for s in sccs(rem, d) if len(s) > 1]
    ready = [s for s in comps if not any(d[x] - s for x in s)]
    return [x for s in ready for x in s]
def run(entries, ctl, mode):
    rem = [e for e in entries if mode == 'other_blind' or not (e[1] and e[4])]
    st = (frozenset({'C'}), frozenset()); applied = []
    def go(e):
        nonlocal st
        if applies(e, st, ctl): st = eff(e, st); applied.append(e[5])
    if mode in ('structural', 'structural_otherblind'):
        if mode == 'structural_otherblind': rem = list(entries)
        reads = lambda e: True; writes = lambda e: e[2] in ('addC', 'remC')
        left = list(rem); dd = {e: {f for f in left if f is not e and writes(f) and reads(e)} for e in left}
        indeg = {e: len(dd[e]) for e in left}; order = []
        ready = sorted([e for e in left if indeg[e] == 0], key=lambda e: e[5])
        while ready:
            e = ready.pop(0); order.append(e)
            for k in left:
                if e in dd[k]:
                    indeg[k] -= 1
                    if indeg[k] == 0: ready.append(k); ready.sort(key=lambda e: e[5])
        if len(order) != len(left): order = sorted(left, key=lambda e: e[5])
        for e in order: go(e)
        return st, tuple(applied)
    if mode == 'static':
        d = deps(rem, st, ctl); left = list(rem); order = []
        while left:
            dl = {e: d[e] & set(left) for e in left}
            p = min(pick_free(left, dl), key=lambda e: e[5]); order.append(p); left.remove(p)
        for e in order: go(e)
        return st, tuple(applied)
    while rem:
        d = deps(rem, st, ctl)
        if mode == 'wholeset' and not any(not d[e] for e in rem):
            for e in sorted(rem, key=lambda e: e[5]): go(e)
            return st, tuple(applied)
        p = min(pick_free(rem, d), key=lambda e: e[5]); rem.remove(p); go(p)
    return st, tuple(applied)
modes = ('other_blind', 'wholeset', 'static', 'structural', 'structural_otherblind')
res = {m: [None, None] for m in modes}   # [applied-only example, outcome example]
kinds = [(sel, oth, op, sc, sio) for sel in ('each', 'you') for oth, sio in ((False, False), (True, True), (True, False)) for op in ('addC', 'remC', 'addSub') for sc in (0, 1)]
for k in (2, 3, 4):
    if all(res[m][1] for m in modes): break
    for combo in itertools.combinations_with_replacement(range(len(kinds)), k):
        base = [kinds[i] for i in combo]
        for perm in set(itertools.permutations(range(1, k + 1))):
            es = [b + (perm[j],) for j, b in enumerate(base)]
            r = run(es, 0, 'ruled')
            for m in modes:
                if res[m][1]: continue
                x = run(es, 0, m)
                if x != r:
                    slot = 1 if x[0] != r[0] else 0
                    if res[m][slot] is None: res[m][slot] = (es, r, x)
def show(es, r, x):
    f = lambda st: "types=" + ("[Creature]" if 'C' in st[0] else "[]") + (" +Forest" if 'F' in st[1] else "")
    return "; ".join(f"ts{e[5]} {e[0]}{'/other' if e[1] else ''}{' (src is o)' if e[4] else ''} {e[2]} src=P{e[3]}" for e in es) + f" | ruled {f(r[0])} applied={r[1]} | ablated {f(x[0])} applied={x[1]}"
for m in modes:
    a, o = res[m]
    print(f"{m}: OUTCOME: " + (show(*o) if o else "none found (<=4 entries)")); print(f"{' '*len(m)}  applied-only: " + (show(*a) if a else "none"))
