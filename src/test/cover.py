"""cover.py: which lines of the Python version a comparison with the C# program reaches, so that the others can be read a second time.

    cover.py first OUT PROCS N SEED               the lines the first texts of N functions reach (what `first` does, with the real compiler)
    cover.py stages OUT PROCS SET [n=N] [save=1]  those the work of `stages.py run` reaches; save: writes SET.py.jsonl too (for a list made by `options` or by hand)
    cover.py options SET N SEED K [MIN MAX]       a list for this: N functions, each lifted with K random settings of the lifter's options (MIN MAX: size in bytes)
    cover.py one OUT PROCS SET [n=N] [texts=N]    those of `stages.py one`
    cover.py left DIR OUT.. [cases=DIR]           what is left: per module the lines neither these runs nor the recorded cases reached -> DIR/<module>.txt, all.json
OUT, SET: files without their ending, as for stages.py"""
import json
import os
import sys
from concurrent.futures import ProcessPoolExecutor
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
RC = os.path.normcase(os.path.join(ROOT, "rc")) + os.sep
sys.path[:0] = [os.path.join(ROOT, "rc"), os.path.join(ROOT, "scripts"), os.path.join(ROOT, "src", "test")]
SEEN, FRESH = {}, {}


class Code:
    """what is known of one function's code: lines reached, how many it has, calls in a row without a new one"""
    __slots__ = ("s", "need", "quiet", "had", "loc")

    def __init__(self, c):
        self.s, self.quiet, self.had = set(), 0, 0
        self.need = len({n for _, _, n in c.co_lines() if n})
        s = self.s

        def loc(f, ev, a):
            if ev == "line":
                s.add(f.f_lineno)
            return loc
        self.loc = loc


def trace(f, ev, a):
    c = f.f_code
    k = SEEN.get(c)
    if k is None:
        k = SEEN[c] = Code(c) if os.path.normcase(c.co_filename).startswith(RC) else False
    if k is False or len(k.s) >= k.need:
        return None
    if len(k.s) == k.had:
        k.quiet += 1
        if k.quiet > 400 and k.quiet % 41:                    # nothing new for 400 calls: look at every 41st only
            return None
    else:
        k.quiet, k.had = 0, len(k.s)
    k.s.add(f.f_lineno)
    return k.loc


def work(a):
    """one piece of work under the tracer -> {module: [lines]} reached for the first time in this process"""
    kind, x = a
    import first
    import rcread
    import stages
    f = {"first": first.f, "stages": stages.job, "one": stages.whole}[kind]
    assert rcread
    sys.settrace(trace)
    r = None
    try:
        r = f(x)
    except Exception as e:
        print(type(e).__name__, str(e)[:100], file=sys.stderr)
    finally:
        sys.settrace(None)
    o = {}
    for c, k in SEEN.items():
        if k and (new := k.s - FRESH.setdefault(c, set())):
            FRESH[c] |= new
            o.setdefault(os.path.basename(c.co_filename)[:-3], set()).update(new)
    return {m: sorted(s) for m, s in o.items()}, r if kind == "stages" else None


def options():
    """the option names of the lifter, as docs/ARCHITECTURE.md lists them"""
    T = open(os.path.join(ROOT, "docs", "ARCHITECTURE.md"), encoding="utf-8").read().split("## Options and axes")[1].split("Rules without a switch")[0]
    return " ".join(ln for ln in T.split("\n") if ln.startswith("    ")).split()


def lines(m):
    """{line: name of the function} of everything a module can execute inside functions"""
    p = os.path.join(ROOT, "rc", m + ".py")
    R = {}

    def go(c, name):
        for k in c.co_consts:
            if hasattr(k, "co_lines"):
                n = name + "." + k.co_name if not k.co_name.startswith("<") else name
                for _, _, ln in k.co_lines():
                    if ln and ln != k.co_firstlineno:
                        R[ln] = n
                go(k, n)
    go(compile(open(p, encoding="utf-8").read(), p, "exec"), m)
    return R


def main():
    a = [x for x in sys.argv[1:] if "=" not in x]
    o = dict(x.split("=", 1) for x in sys.argv[1:] if "=" in x)
    if a[0] == "left":
        reached, cases = {}, json.load(open(os.path.join(o.get("cases", "runs/port/cases/a"), "cover.json")))
        for p in a[2:]:
            for m, s in json.load(open(p + ".cover.json")).items():
                reached.setdefault(m, set()).update(s)
        os.makedirs(a[1], exist_ok=True)
        tot, alln, allu = {}, 0, 0
        for m in sorted(reached):
            L = lines(m)
            by = {}
            for ln, f in L.items():
                by.setdefault(f, []).append(ln)
            src = open(os.path.join(ROOT, "rc", m + ".py"), encoding="utf-8").read().split("\n")
            T, nu = [], 0
            for f, ls in by.items():
                c = cases.get(m, {}).get(f)
                miss = [ln for ln in sorted(ls) if ln not in reached[m] and (c is None or ln in c["miss"])]
                if miss:
                    nu += len(miss)
                    T.append("%s: %d of %d lines not reached" % (f, len(miss), len(ls)) + "".join("\n%6d %s" % (ln, src[ln - 1]) for ln in miss))
            open(os.path.join(a[1], m + ".txt"), "w", encoding="utf-8", newline="\n").write("\n".join(T) + "\n")
            tot[m] = (nu, len(L))
            alln, allu = alln + len(L), allu + nu
        json.dump(tot, open(os.path.join(a[1], "all.json"), "w"))
        for m, (u, n) in sorted(tot.items(), key=lambda x: -x[1][0]):
            print("%-10s %5d of %5d lines not reached" % (m, u, n))
        print("all        %5d of %5d" % (allu, alln))
        return
    import random

    def pick(n, seed, lo=24, hi=900):
        import stages
        A = stages.functions(lo, hi)                          # without the samples that are kept apart
        random.Random(seed).shuffle(A)
        return A[:n]
    if a[0] == "options":
        K, G = options(), random.Random(int(a[3]) + 1)
        L = []
        for va, z in pick(int(a[2]), int(a[3]), *map(int, a[5:7])):
            S = [dict((k, G.choice("0001")) for k in G.sample(K, G.choice((1, 1, 2, 3)))) for _ in range(int(a[4]))]
            L.append([hex(va), S, z])
        json.dump(L, open(a[1] + ".lst", "w"))
        print(len(L), "functions,", len(K), "options")
        return
    if a[0] == "first":
        A = pick(int(a[3]), int(a[4]))
        X = [A[i:i + 40] for i in range(0, len(A), 40)]
    else:
        X = json.load(open(a[3] + ".lst"))[:int(o.pop("n", 1 << 30))]
        if a[0] == "one":
            q = dict({"texts": "60", "secs": "100000"}, **o)
            X = [(x[0], q) for x in X]
    R, out = {}, []
    with ProcessPoolExecutor(int(a[2])) as ex:
        for i, (d, r) in enumerate(ex.map(work, [(a[0], x) for x in X], chunksize=1)):
            out.extend(r or [])
            for m, s in d.items():
                R.setdefault(m, set()).update(s)
            if i % 50 == 49:
                print(i + 1, "of", len(X), sum(map(len, R.values())), "lines", flush=True)
    json.dump({m: sorted(s) for m, s in R.items()}, open(a[1] + ".cover.json", "w"))
    if a[0] == "stages" and "save" in o:
        open(a[3] + ".py.jsonl", "w", newline="\n").write("".join(x + "\n" for x in out))
    print(len(X), "pieces of work,", sum(map(len, R.values())), "lines reached")


if __name__ == "__main__":
    main()
