"""Model of one object's layer-2 pass (setController), to find configurations that separate the ruled 613.8a-c procedure from
ablated variants. Entry: (sel, other, player, srcctl, src_is_o, ts, locked, lockedP). sel: 'each' | 'you'."""
import itertools, sys
def nxt(p, n): return (p + 1) % n
def applies(e, ctl, n):
    sel, other, player, sc, src_is_o, ts, locked, lp = e
    if locked: return True
    if other and src_is_o: return False
    return sel == 'each' or ctl == sc
def effect(e, n):
    sel, other, player, sc, src_is_o, ts, locked, lp = e
    return lp if locked else (sc if player == 'you' else nxt(sc, n))
def cand_ok(e, other_blind):
    sel, other, player, sc, src_is_o, ts, locked, lp = e
    return other_blind or locked or not (other and src_is_o)
def deps(rem, ctl, n):
    d = {}
    for e in rem:
        d[e] = set()
        for f in rem:
            if f is e: continue
            c2 = effect(f, n) if applies(f, ctl, n) else ctl
            if applies(e, ctl, n) != applies(e, c2, n): d[e].add(f)
    return d
def sccs(nodes, d):
    idx = {}; low = {}; st = []; on = set(); out = []; c = [0]
    def strong(v):
        idx[v] = low[v] = c[0]; c[0] += 1; st.append(v); on.add(v)
        for w in d[v]:
            if w not in idx: strong(w); low[v] = min(low[v], low[w])
            elif w in on: low[v] = min(low[v], idx[w])
        if low[v] == idx[v]:
            comp = set()
            while True:
                w = st.pop(); on.discard(w); comp.add(w)
                if w is v: break
            out.append(comp)
    for v in nodes:
        if v not in idx: strong(v)
    return out
def run(entries, c0, n, mode):
    """mode: 'ruled' | 'other_blind' | 'wholeset' | 'static' | 'structural'"""
    rem = [e for e in entries if cand_ok(e, mode == 'other_blind')]
    ctl = c0; applied = []
    if mode == 'static':
        d = deps(rem, ctl, n); order = []; left = list(rem)
        while left:
            free = [e for e in left if not (d[e] & set(left))]
            if not free:
                comps = [s for s in sccs(left, {e: d[e] & set(left) for e in left}) if len(s) > 1]
                ready = [s for s in comps if not any((d[x] & set(left)) - s for x in s)]
                free = [x for s in ready for x in s]
            pick = min(free, key=lambda e: e[5]); order.append(pick); left.remove(pick)
        for e in order:
            if applies(e, ctl, n): ctl = effect(e, n); applied.append(e[5])
        return ctl, tuple(applied)
    if mode == 'structural':  # Part B as written: reads/writes keys, whole-set timestamp fallback, re-check on running
        def reads(e): return (not e[6]) and e[0] == 'you'
        order = []; left = list(rem)
        dd = {e: {f for f in left if f is not e and reads(e)} for e in left}
        # Kahn
        indeg = {e: len(dd[e]) for e in left}; succ = {e: [x for x in left if e in dd[x]] for e in left}
        ready = sorted([e for e in left if indeg[e] == 0], key=lambda e: e[5])
        while ready:
            e = ready.pop(0); order.append(e)
            for k in succ[e]:
                indeg[k] -= 1
                if indeg[k] == 0: ready.append(k); ready.sort(key=lambda e: e[5])
        if len(order) != len(left): order = sorted(left, key=lambda e: e[5])
        for e in order:
            if applies(e, ctl, n): ctl = effect(e, n); applied.append(e[5])
        return ctl, tuple(applied)
    while rem:
        d = deps(rem, ctl, n)
        free = [e for e in rem if not d[e]]
        if not free:
            if mode == 'wholeset':
                for e in sorted(rem, key=lambda e: e[5]):
                    if applies(e, ctl, n): ctl = effect(e, n); applied.append(e[5])
                return ctl, tuple(applied)
            comps = [s for s in sccs(rem, d) if len(s) > 1]
            ready = [s for s in comps if not any(d[x] - s for x in s)]
            free = [x for s in ready for x in s]
        pick = min(free, key=lambda e: e[5]); rem.remove(pick)
        if applies(pick, ctl, n): ctl = effect(pick, n); applied.append(pick[5])
    return ctl, tuple(applied)
best = {}
for n in (2, 3):
    kinds = [(sel, oth, pl, sc, sio, lk, lp) for sel in ('each', 'you') for oth in (False, True) for pl in ('you', 'opponent') for sc in range(n)
             for sio in (False, True) for lk, lp in ((False, None),) if not (sio and not oth) or True]
    kinds += [('each', False, 'you', 0, False, True, p) for p in range(n)]
    for k in (2, 3):
        for combo in itertools.combinations_with_replacement(range(len(kinds)), k):
            ents = [kinds[i][:5] + (t + 1,) + kinds[i][5:] for t, i in enumerate(combo)]
            for perm in set(itertools.permutations(range(1, k + 1))):
                es = [e[:5] + (perm[j],) + e[6:] for j, e in enumerate(ents)]
                for c0 in range(n):
                    r = run(es, c0, n, 'ruled')
                    for m in ('other_blind', 'wholeset', 'static', 'structural'):
                        if m in best and len(best[m][0]) <= k: continue
                        x = run(es, c0, n, m)
                        if x[0] != r[0] or x[1] != r[1]:
                            best[m] = (es, c0, n, r, x)
for m in ('other_blind', 'wholeset', 'static', 'structural'):
    if m not in best: print(m, ": NO separating configuration (<= 3 entries, 2-3 players)"); continue
    es, c0, n, r, x = best[m]
    print(f"{m}: players={n} stored=P{c0} entries=" + "; ".join(f"ts{e[5]} {'LOCKED->P'+str(e[7]) if e[6] else e[0]+('/other' if e[1] else '')+' ->'+e[2]+' src=P'+str(e[3])+(' (src is o)' if e[4] else '')}" for e in es)
          + f" | ruled ctl=P{r[0]} applied={r[1]} | {m} ctl=P{x[0]} applied={x[1]} {'(OUTCOME differs)' if r[0]!=x[0] else '(applied set only)'}")
