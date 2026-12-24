"""calls of the Python reference with the state of their arguments, for the C# replay.
record.py OUT SEED PROCS first=N axes=N one=N eh=N [k=12] [objects=2500] [texts=40]: random functions of the test binary; first: first text; axes: all options of the lifter;
one: the whole search; eh: functions with exception handling.  Writes OUT.<part>, one gzip member per case: {"f", "a", "g", "on"?}, and OUT.<part>.ix: function, offset, length"""
import gzip, inspect, json, multiprocessing, os, random, sys, threading, time, traceback, zlib, itertools
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import snap
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
READER = """rcpe rccoff rcfn rceh rcsig rccmp devcalls pdbfull rcbase rcbench rctruth rccl rcbatch rcsem rcdec rcemit rcflow rclow rcvar rcszo rcframe rckeep rcpoint rcstack rcun rcil0
 rcil2c rcmem rctype rcwhole rcagg rcalt rcloop rccall rcways rcscope rcobj rcdtor rcjoin rcread rcsched rcsub rcord rcreg rcncol""".split()
HOLD = ("h97", "h97a", "h97b", "h97c", "h97d", "h97e", "v42c", "v42d", "v42e")
COUNTERS = (("rclow", "Def", "_n"), ("rcsem", "V", "_n"))


class Store:
    def __init__(self, k, size):
        self.k, self.size, self.c, self.got, self.off, self.no = k, size, {}, {}, False, {}

    def slot(self, q):
        """is this call written down: the 1st, 2nd, 4th, 8th .. of a function, k of them at most"""
        n = self.c[q] = self.c.get(q, 0) + 1
        return not self.off and not n & n - 1 and len(self.got.setdefault(q, [])) < self.k


ST = None


def counters():
    o = {}
    for m, c, a in COUNTERS:
        x = getattr(getattr(sys.modules.get(m), c, None), a, None)
        if isinstance(x, itertools.count):
            x = x.__reduce__()[1][0]
        if isinstance(x, int):
            o["%s.%s.%s" % (m, c, a)] = x
    return o


def wrap(q, fn):
    S = [None]

    def w(*a, **k):
        if ST.slot(q):
            ST.off = True
            try:
                S[0] = S[0] or inspect.signature(fn)
                b = S[0].bind(*a, **k)
                b.apply_defaults()
                v = list(b.arguments.values())
                on = sys._getframe(1).f_locals.get("s")
                case = {"f": q, "g": counters()}
                if type(on).__name__ == "Src":
                    v.append(on)
                    case["on"] = 1
                case["a"] = snap.Enc(ST.size).many(v)
                ST.got[q].append(zlib.compress(json.dumps(case, separators=(",", ":")).encode(), 1))
            except snap.No as e:
                ST.no[q] = str(e)
            except RecursionError:
                ST.no[q] = "recursion"
            finally:
                ST.off = False
        return fn(*a, **k)
    w.__name__, w.__doc__, w.__wrapped__, w.__defaults__ = fn.__name__, fn.__doc__, fn, None
    return w


def patch(mods):
    import importlib
    M, new = [], {}
    for m in mods:
        try:
            M.append(importlib.import_module(m))
        except Exception as e:
            print("not imported:", m, e)
    for m in M:
        for n, f in list(vars(m).items()):
            if inspect.isfunction(f) and f.__module__ == m.__name__ and not inspect.isgeneratorfunction(f) and f.__name__ == n:
                new[f] = wrap("%s.%s" % (m.__name__, n), f)
            elif inspect.isclass(f) and f.__module__ == m.__name__:
                for a, g in list(vars(f).items()):
                    if inspect.isfunction(g) and not inspect.isgeneratorfunction(g) and a not in ("__repr__", "__eq__", "__hash__", "__getattr__") and \
                            "%s.%s" % (m.__name__, n) not in ("rclow.N", "rclow.St", "rclow.Def", "rcsem.V"):
                        setattr(f, a, wrap("%s.%s.%s" % (m.__name__, n, a), g))
    for m in list(sys.modules.values()):
        for n, f in list(getattr(m, "__dict__", {}).items()):
            if inspect.isfunction(f) and f in new and getattr(m, "__name__", "") in snap.MODS:
                setattr(m, n, new[f])


def job(kind, a, size, o):
    import rclow, rcread
    if kind == "first":
        rcread.start(a)
        rcread.L0_flags(a)
    elif kind == "axes":
        rcread.lifted(a)
    elif kind == "one":
        rcread.one((a, {"texts": str(o.get("texts", 40)), "secs": "3000"}))
    elif kind == "eh":
        import rcobj
        t = rcread.start(a)
        t = t[0] if isinstance(t, tuple) else t
        rcobj.raised(t, int(a, 16))


def work(part, jobs, o, out, seed):
    global ST
    sys.setrecursionlimit(40000)
    ST = Store(int(o.get("k", 12)), int(o.get("objects", 2500)))
    patch(READER if o.get("mods") is None else o["mods"].split(","))
    t0, bad = time.time(), 0
    for n, (kind, a, size) in enumerate(jobs):
        ST.off = False
        try:
            job(kind, a, size, o)
        except Exception as e:
            bad += 1
            if type(e).__name__ not in ("Unsupported", "Fail"):
                print(part, a, kind, type(e).__name__, str(e)[:100], flush=True)
    with open("%s.%d" % (out, part), "wb") as f, open("%s.%d.ix" % (out, part), "w") as x:
        for q in sorted(ST.got):
            for z in ST.got[q]:
                b = gzip.compress(zlib.decompress(z), 5)
                x.write("%s %d %d\n" % (q, f.tell(), len(b)))
                f.write(b)
    json.dump({"calls": ST.c, "no": ST.no}, open("%s.%d.json" % (out, part), "w"))
    print("part", part, "jobs", len(jobs), "without result", bad, "functions", len(ST.got), "%.0f s" % (time.time() - t0), flush=True)


def main():
    out, seed, procs = sys.argv[1], int(sys.argv[2]), int(sys.argv[3])
    o = dict(x.split("=", 1) for x in sys.argv[4:])
    hold = set()
    for h in HOLD:
        p = os.path.join(ROOT, "data", "samples", "sample_%s.txt" % h)
        if os.path.exists(p):
            hold |= {int(x, 16) for x in open(p).read().split() if x.startswith("0x")}
    F = json.load(open(os.path.join(ROOT, "local", "f4check", "function_index.json"), encoding="utf-8"))["functions"]
    F = [(int(f["address"], 16), f["size"]) for f in F]
    F = [f for f in F if 24 <= f[1] <= 900 and f[0] not in hold]
    R = random.Random(seed)
    R.shuffle(F)
    jobs, at = [], 0
    for kind in ("one", "axes", "first"):
        n = int(o.get(kind, 0))
        jobs += [(kind, hex(a), s) for a, s in F[at:at + n]]
        at += n
    if int(o.get("eh", 0)):
        import rceh
        n = 0
        for a, s in F[at:]:
            if rceh.info(a):
                jobs.append(("eh", hex(a), s))
                n += 1
                if n == int(o["eh"]):
                    break
    P = [multiprocessing.Process(target=go, args=(i, jobs[i::procs], o, out, seed)) for i in range(procs)]
    for p in P:
        p.start()
    for p in P:
        p.join()


def go(*a):
    threading.stack_size((1 << 28) - 1)
    t = threading.Thread(target=work, args=a)
    t.start()
    t.join()


if __name__ == "__main__":
    main()
