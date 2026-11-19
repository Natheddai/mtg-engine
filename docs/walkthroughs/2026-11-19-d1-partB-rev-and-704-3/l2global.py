"""Per-object vs battlefield-wide 613.8a dependency, layer 2, two objects (o, x). Entry: (sel, other_src(None|'o'|'x'), player, srcctl, ts).
sel: each | you. Locked entries omitted (they read nothing)."""
import itertools
def nxt(p, n): return (p + 1) % n
def app(e, obj, ctl):
    sel, osrc, pl, sc, ts = e
    if osrc == obj: return False
    return sel == 'each' or ctl == sc
def eff(e, n): return e[3] if e[2] == 'you' else nxt(e[3], n)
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
def choose(rem, d):
    free = [e for e in rem if not d[e]]
    if not free:
        comps = [s for s in sccs(rem, d) if len(s) > 1]
        free = [x for s in comps if not any(d[y] - s for y in s) for x in s]
    return min(free, key=lambda e: e[4])
def per_object(es, obj, c0, n):
    rem = list(es); R = c0
    while rem:
        d = {e: {f for f in rem if f is not e and app(e, obj, R) != app(e, obj, eff(f, n) if app(f, obj, R) else R)} for e in rem}
        p = choose(rem, d); rem.remove(p)
        if app(p, obj, R): R = eff(p, n)
    return R
def global_(es, c0s, n):
    rem = list(es); R = dict(c0s)
    def after(f): return {x: (eff(f, n) if app(f, x, R[x]) else R[x]) for x in R}
    while rem:
        d = {e: {f for f in rem if f is not e and any(app(e, x, R[x]) != app(e, x, after(f)[x]) for x in R)} for e in rem}
        p = choose(rem, d); rem.remove(p); R = after(p)
    return R
found = 0
for n in (2, 3):
    kinds = [(sel, osrc, pl, sc) for sel in ('each', 'you') for osrc in (None, 'o', 'x') for pl in ('you', 'opponent') for sc in range(n)]
    for k in (2, 3):
        for combo in itertools.combinations_with_replacement(range(len(kinds)), k):
            for perm in set(itertools.permutations(range(1, k + 1))):
                es = [kinds[i] + (perm[j],) for j, i in enumerate(combo)]
                for co in range(n):
                    for cx in range(n):
                        g = global_(es, {'o': co, 'x': cx}, n)
                        po, px = per_object(es, 'o', co, n), per_object(es, 'x', cx, n)
                        if (po, px) != (g['o'], g['x']):
                            found += 1
                            if found <= 3:
                                print(f"DIVERGES players={n} stored o=P{co} x=P{cx}: " + "; ".join(f"ts{e[4]} {e[0]}{'/other(src '+e[1]+')' if e[1] else ''} ->{e[2]} src=P{e[3]}" for e in es)
                                      + f" | per-object o=P{po} x=P{px} | battlefield-wide o=P{g['o']} x=P{g['x']}")
print("divergent configurations:", found)
