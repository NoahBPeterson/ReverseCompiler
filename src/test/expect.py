"""expected results of recorded calls: runs every case of record.py again in Python from its written state, looks for lines nobody reached with changed
states, and keeps the cases that matter.
expect.py RAW OUT PROCS [secs=6] [keep=24] [only=mod,mod.func ..]   ->  OUT/<function>.gz (its cases), OUT/<module>.json (lines not reached)

case: {"f": function, "g": counters, "a": arguments before, "on": 1 when the last one is the Src for a function that returns a function,
       "r": {"T": objects that changed or are new, "v": arguments and result}, or "x": "Type: text" of the exception, "m": 1 for a changed state}"""
import collections, copy, ctypes, glob, gzip, inspect, itertools, json, multiprocessing, os, random, sys, threading, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import snap
import record
NOMUT = set("rccl rcbatch rctruth rcbench rcreg rcncol rcord rctrace pdbfull devcalls rcbase rcsub rcsched".split())
NOMUTF = set("rcread.start rcread.L0_flags rcread.lifted rcread.one rcread.subs rcread.search rcread.focus rcread.directed rcread.made rcread.hot rclow.Lift.__init__ rcdec.Dec.__init__ rcdtor.body rcobj.raised rclow.cpp rclow.text rclow.axes".split())


class TooLong(Exception):
    pass


def lines_of(code):
    s = {n for _a, _b, n in code.co_lines() if n is not None}
    for c in code.co_consts:
        if hasattr(c, "co_lines"):
            s |= lines_of(c)
    return s


def codes(code):
    r = {code}
    for c in code.co_consts:
        if hasattr(c, "co_lines"):
            r |= codes(c)
    return r


def find(q):
    import importlib
    p = q.split(".")
    o = importlib.import_module(p[0])
    for x in p[1:]:
        o = getattr(o, x)
    return o


class Dog:
    """stops a call that takes too long"""
    def __init__(self):
        self.end, self.tid = None, threading.get_ident()
        threading.Thread(target=self.run, daemon=True).start()

    def run(self):
        while True:
            time.sleep(0.05)
            e = self.end
            if e and time.time() > e:
                self.end = None
                ctypes.pythonapi.PyThreadState_SetAsyncExc(ctypes.c_ulong(self.tid), ctypes.py_object(TooLong))


DOG = None


def run(case, fn, C, hit, secs):
    """the case with its result, or None when it cannot be used"""
    for q, n in case.get("g", {}).items():
        m, c, a = q.split(".")
        K = getattr(sys.modules[m], c)
        setattr(K, a, itertools.count(n) if isinstance(getattr(K, a), itertools.count) else n)
    D = snap.Dec()
    V = D.many(case["a"])
    on = V.pop() if case.get("on") else None
    E = snap.Enc(20000)
    for k, o in D.o.items():
        E.ix[id(o)] = k
    top = max(D.o, default=-1) + 1
    E.keep = [D.o.get(k) for k in range(top)]

    def loc(f, ev, _a):
        if ev == "line":
            hit.add(f.f_lineno)
        return loc

    def glob_(f, ev, _a):
        return loc(f, "line", None) if f.f_code in C else None
    P, x, r = list(inspect.signature(fn).parameters.values()), None, None
    a, k = [], {}
    for p, v in zip(P, V):
        if p.kind == p.VAR_POSITIONAL:
            a += v
        elif p.kind == p.VAR_KEYWORD:
            k.update(v)
        elif p.kind == p.KEYWORD_ONLY:
            k[p.name] = v
        else:
            a.append(v)
    DOG.end = time.time() + secs
    try:
        sys.settrace(glob_)
        try:
            r = fn(*a, **k)
            if callable(r) and not inspect.isclass(r):
                if on is None:
                    return None
                r = r(on)
        finally:
            sys.settrace(None)
        DOG.end = None
    except TooLong:
        return None
    except RecursionError:
        return None
    except Exception as e:
        x = "%s: %s" % (type(e).__name__, str(e)[:300])
    finally:
        DOG.end = None
    o = dict(case)
    o.pop("r", 0), o.pop("x", 0)
    if x is not None:
        o["x"] = x
        return o
    try:
        g = E.many(V + ([on] if case.get("on") else []) + [r])
    except snap.No as e:
        return None
    B = case["a"]["T"]
    g["T"] = {str(k): v for k, v in g["T"].items()}
    g = json.loads(json.dumps(g))
    g["T"] = {k: v for k, v in g["T"].items() if B.get(k) != v}
    o["r"] = g
    return o


WEIGHT = {"rclow.N": 6, "rclow.St": 6, "rclow.Def": 3, "rclow.Blk": 4, "rcread.Src": 8, "rcsem.V": 1, "rcfn.Ins": 1, "rcfn.Op": 1}


class Mut:
    """changes a state: values are exchanged for others seen in the same place"""
    def __init__(self, cases, R):
        self.R, self.pool = R, collections.defaultdict(set)
        for c in cases:
            for e in c["a"]["T"].values():
                self.look(e)
            for i, v in enumerate(c["a"]["v"]):
                self.see("arg%d" % i, v)
        self.pool = {k: sorted(v) for k, v in self.pool.items()}

    def see(self, k, v):
        if not isinstance(v, dict) or not {"r", "id"} & set(v):
            s = json.dumps(v)
            if '"r"' not in s and len(s) < 300 and len(self.pool[k]) < 400:
                self.pool[k].add(s)

    def look(self, e):
        if e[0] == "o":
            for f, v in e[2].items():
                self.see(e[1] + "." + f, v)
        elif e[0] == "l":
            for v in e[1]:
                self.see("list", v)
        elif e[0] == "d":
            for k, v in e[1]:
                self.see("key", k)
                self.see("value", v)

    def value(self, k, v):
        R = self.R
        if isinstance(v, bool):
            return not v
        L = self.pool.get(k)
        if L and R.random() < 0.6:
            for _ in range(8):
                w = json.loads(R.choice(L))
                if (type(w) is type(v) or w is None) and w != v:
                    return w
        if isinstance(v, int):
            return R.choice((v + 1, v - 1, 0, 1, -v, v * 2, v + 8, v - 8, v ^ 1))
        if isinstance(v, str) and v:
            return self.text(v)
        if isinstance(v, dict):
            if "f" in v:
                return {"f": R.choice(("0.0", "1.0", "-1.0", "0.5", "2.0", repr(-float(v["f"]))))}
            if "t" in v and v["t"]:
                w = copy.deepcopy(v)
                i = R.randrange(len(w["t"]))
                w["t"][i] = self.value(k + ".%d" % i, w["t"][i])
                return w
        return v

    def text(self, s):
        import re
        R, T = self.R, re.findall(r"\w+|\s+|.", s)
        for _ in range(R.choice((1, 1, 2, 3))):
            if not T:
                break
            i, h = R.randrange(len(T)), R.random()
            if h < 0.3 and re.match(r"\w", T[i]):
                W = [x for x in T if re.match(r"\w", x)] + ["0", "1", "v1", "v2", "a1", "u4", "s4", "u8", "f4", "8", "16"]
                T[i] = R.choice(W)
            elif h < 0.5:
                del T[i]
            elif h < 0.65:
                T.insert(i, T[R.randrange(len(T))])
            elif h < 0.8 and T[i].isdigit():
                T[i] = str(R.choice((0, 1, 2, 4, 8, 12, 16, int(T[i]) + 1, max(0, int(T[i]) - 1))))
            else:
                T[i] = R.choice((" + ", " - ", "*", "&", "|", " == ", " != ", " < ", " ? ", " : ", "(", ")", ";", "{", "}", "0", " = ", "!", "~", ">> ", "<< "))
        return "".join(T)

    def one(self, c):
        R, c = self.R, copy.deepcopy(c)
        T, K = c["a"]["T"], list(c["a"]["T"])
        for _ in range(R.choice((1, 1, 1, 2, 2, 3, 5))):
            if not K or R.random() < 0.2:
                i = R.randrange(len(c["a"]["v"])) if c["a"]["v"] else None
                if i is not None:
                    c["a"]["v"][i] = self.value("arg%d" % i, c["a"]["v"][i])
                continue
            S = [R.choice(K) for _ in range(6)] + K[:3]
            k = R.choices(S, [WEIGHT.get(T[x][1], 1) if T[x][0] == "o" else 2 for x in S])[0]
            e = T[k]
            if e[0] == "o" and e[2]:
                f = R.choice(list(e[2]))
                v = e[2][f]
                e[2][f] = self.value(e[1] + "." + f, v)
            elif e[0] == "l" and e[1]:
                i, h = R.randrange(len(e[1])), R.random()
                if h < 0.3:
                    del e[1][i]
                elif h < 0.45:
                    e[1].insert(R.randrange(len(e[1]) + 1), e[1][i])
                elif h < 0.6:
                    j = R.randrange(len(e[1]))
                    e[1][i], e[1][j] = e[1][j], e[1][i]
                else:
                    e[1][i] = self.value("list", e[1][i])
            elif e[0] == "d" and e[1]:
                i = R.randrange(len(e[1]))
                if R.random() < 0.4:
                    del e[1][i]
                else:
                    e[1][i][1] = self.value("value", e[1][i][1])
            elif e[0] == "s" and e[1]:
                i = R.randrange(len(e[1]))
                if R.random() < 0.6:
                    del e[1][i]
                else:
                    w = self.value("list", e[1][i])
                    if w not in e[1]:
                        e[1][i] = w
        c["m"] = 1
        return c


def function(q, cases, secs, keep, R):
    fn = find(q)
    fn = getattr(fn, "__wrapped__", fn)
    if isinstance(fn, property) or not hasattr(fn, "__code__"):
        return [], [], []
    C, every = codes(fn.__code__), lines_of(fn.__code__) - {fn.__code__.co_firstlineno}
    done, out, rest, t0 = set(), [], [], time.time()
    R.shuffle(cases)
    slow = 0
    for c in cases:
        if time.time() - t0 > secs * 2 and out:
            break
        hit, t = set(), time.time()
        o = run(c, fn, C, hit, 60)
        slow = max(slow, time.time() - t)
        if o is None:
            continue
        if hit - done:
            done |= hit
            out.append(o)
        else:
            rest.append(o)
    rest.sort(key=lambda c: len(json.dumps(c["a"])))
    n = max(0, keep - len(out))
    out += rest[:n // 2] + R.sample(rest[n // 2:], min(len(rest[n // 2:]), n - n // 2))
    plain = len(out)
    if out and q.split(".")[0] not in NOMUT and q not in NOMUTF and slow < 0.7:
        M, t0, some, base = Mut(out, R), time.time(), 0, sorted(out, key=lambda c: len(json.dumps(c["a"])))[:max(6, len(out) * 2 // 3)]
        while time.time() - t0 < secs and len(out) < keep * 4:
            try:
                m = M.one(R.choice(base if R.random() < 0.8 or len(out) == plain else out[plain:]))
                hit = set()
                o = run(m, fn, C, hit, 1.0)
            except Exception:
                continue
            if o is None:
                continue
            if hit - done and hit:
                done |= hit
                out.append(o)
            elif some < keep and ("r" in o or R.random() < 0.15) and R.random() < 0.3:
                some += 1
                out.append(o)
    return out, sorted(every - done), sorted(every)


def work(part, Q, raw, out, o):
    global DOG
    sys.setrecursionlimit(20000)
    DOG = Dog()
    import importlib
    for m in record.READER:
        try:
            importlib.import_module(m)
        except Exception as e:
            print("not imported", m, e)
    sys.stdout.flush()
    keep, secs, R = int(o.get("keep", 24)), float(o.get("secs", 6)), random.Random(part)
    with gzip.open(os.path.join(out, "part%d.gz" % part), "wb", 5) as f:
        while True:
            try:
                q, P = Q.get_nowait()
            except Exception:
                break
            cases = []
            for p, a in P:
                with open(p, "rb") as h:
                    for at, n in a:
                        h.seek(at)
                        cases.append(json.loads(gzip.decompress(h.read(n))))
            try:
                L, miss, every = function(q, cases, secs, keep, R)
            except Exception as e:
                import traceback
                print(q, type(e).__name__, str(e)[:200], traceback.format_exc()[-300:], flush=True)
                L, miss, every = [], [], []
            for c in L:
                f.write(json.dumps(c, separators=(",", ":")).encode() + b"\n")
            f.write(json.dumps({"cover": q, "miss": miss, "lines": len(every), "n": len(L), "cand": len(cases)}).encode() + b"\n")


def go(*a):
    threading.stack_size((1 << 28) - 1)
    t = threading.Thread(target=work, args=a)
    t.start()
    t.join()


def index(raw):
    """function -> [(file, [(offset, length)])]; the raw files hold one gzip member per case"""
    X = collections.defaultdict(lambda: collections.defaultdict(list))
    for p in glob.glob(raw + ".*.ix"):
        for ln in open(p):
            q, at, n = ln.split()
            X[q][p[:-3]].append((int(at), int(n)))
    return X


def main():
    raw, out, procs = sys.argv[1], sys.argv[2], int(sys.argv[3])
    o = dict(x.split("=", 1) for x in sys.argv[4:])
    os.makedirs(out, exist_ok=True)
    X = index(raw)
    only = o.get("only", "").split(",") if o.get("only") else None
    Q, n = multiprocessing.Queue(), 0
    for q in sorted(X, key=lambda q: -sum(n for L in X[q].values() for _a, n in L)):
        if only is None or q in only or q.split(".")[0] in only or any(q.startswith(z + ".") for z in only):
            Q.put((q, list(X[q].items())))
            n += 1
    print(n, "functions", flush=True)
    t0 = time.time()
    P = [multiprocessing.Process(target=go, args=(i, Q, raw, out, o)) for i in range(procs)]
    for p in P:
        p.start()
    for p in P:
        p.join()
    W, cov = {}, collections.defaultdict(dict)
    for i in range(procs):
        p = os.path.join(out, "part%d.gz" % i)
        for ln in gzip.open(p, "rb"):
            if ln.startswith(b'{"cover"'):
                c = json.loads(ln)
                cov[c["cover"].split(".")[0]][c.pop("cover")] = c
            else:
                m = json.loads(ln[:200].split(b',')[0] + b"}")["f"]
                if m not in W:
                    W[m] = []
                W[m].append(ln)
        for m, L in W.items():                                # the cases of a function stand in one part
            with gzip.open(os.path.join(out, m + ".gz"), "wb", 6) as f:
                f.writelines(L)
        W.clear()
        os.remove(p)
    tot = [0, 0, 0]
    for m, c in sorted(cov.items()):
        json.dump(c, open(os.path.join(out, m + ".json"), "w"), indent=0)
        a, b, n = sum(len(x["miss"]) for x in c.values()), sum(x["lines"] for x in c.values()), sum(x["n"] for x in c.values())
        tot = [tot[0] + a, tot[1] + b, tot[2] + n]
        print("%-10s %4d functions %6d cases, %5d of %5d lines reached" % (m, len(c), n, b - a, b))
    print("all: %d cases, %d of %d lines, %.0f s" % (tot[2], tot[1] - tot[0], tot[1], time.time() - t0))


if __name__ == "__main__":
    main()
