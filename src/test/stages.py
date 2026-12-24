"""compares the reader of the C# program with the Python reference stage by stage on many functions
stages.py run OUT N SEED PROCS [MIN MAX] [axes=K]   Python: OUT.py.jsonl, a line per function {"a": address, "s": [[stage, hash], ..], "x": error}; list of the functions OUT.lst
stages.py tap [NAME ..]                             builds the C# program with calls of Lift.Tap behind every pass, from src/ and the files of the authors NAME: runs/port/ws/_tap/src
rc stages OUT PROCS                                 C#: OUT.cs.jsonl for the functions of OUT.lst (with the program of `tap`: also the passes)
stages.py cmp OUT                                   first stage that differs, counted, with examples
stages.py show ADDR STAGE[#n] [axis=value ..]       the full state of a stage in Python (rc stages show ..: in C#); stages.py diff ADDR STAGE[#n] ..: both, differing lines
stages.py one OUT PROCS [n=N] [texts=60] ..         whole reader (rcread.one) on the functions of OUT.lst, ends after texts= texts: OUT.one.py.jsonl
rc stages one OUT PROCS [n=N] [texts=60] ..         the same in C#: OUT.one.cs.jsonl;  stages.py cmpone OUT: compared
alts: every alternative of the first text and of three texts made from it (show .. alts#n full=1: with the texts); RC_ALTS=1: of the first text only, 0: none (large functions)
stages: fn0 (decoded function), fn (after the older reader), dec (older reader), the passes of rclow.Lift.__init__ in their order, rows, undo, text, start.  axes=K: also K random axis values"""
import collections, hashlib, json, os, random, re, subprocess, sys, zlib
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), *[".."] * (2 if os.path.exists(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "rc", "rclow.py")) else 6)))
sys.path[:0] = [os.path.join(ROOT, "rc"), os.path.join(ROOT, "scripts"), os.path.dirname(os.path.abspath(__file__))]
HOLD = ("h97", "h97a", "h97b", "h97c", "h97d", "h97e", "v42c", "v42d", "v42e")
DEEP = {"Ins", "Op", "Block"}
MARK = {"handler_rva", "ts", "targets", "args", "magic"}    # keys that show a dictionary with fixed keys (a class in C#): printed by name, without empty values
SKIP = {"dec", "fn", "ins", "B", "S", "order", "B0", "opts", "sem", "opt", "L"}


def P(x, deep=0):
    """a value as text, the same in both languages (src/test/stages.cs)"""
    if x is None:
        return "None"
    if isinstance(x, bool) or isinstance(x, int):
        return str(int(x))
    if isinstance(x, float):
        return repr(x)
    if isinstance(x, str):
        return "'" + x + "'"
    if isinstance(x, (bytes, bytearray)):
        return "b" + bytes(x).hex()
    if isinstance(x, (tuple, list, range)):
        return "[" + ", ".join(P(y, deep) for y in x) + "]"
    if isinstance(x, (set, frozenset)):
        return "{" + ", ".join(sorted(P(y, deep) for y in x)) + "}"
    if isinstance(x, dict):
        if MARK & x.keys():
            return "{" + ", ".join("%s: %s" % (k, P(v, deep + 1)) for k, v in sorted(x.items()) if not empty(v)) + "}"
        return "{" + ", ".join(P(k, deep) + ": " + P(v, deep) for k, v in x.items()) + "}"
    n = type(x).__name__
    if n in DEEP and deep < 6:
        return n + "(" + ", ".join("%s=%s" % (k, P(v, deep + 1)) for k, v in fields(x) if not empty(v)) + ")"
    if n == "Def":
        return "D%d:%s" % (x.id, P(x.loc))
    if n == "V":
        return "V%d:%s:%d%s" % (x.id, x.op, x.w, x.t)
    if n in ("N", "St", "Blk"):
        return n
    return "?"


def empty(v):
    return v is None or v is False or isinstance(v, (int, float)) and v == 0 or hasattr(v, "__len__") and len(v) == 0 or callable(v)


def fields(o):
    d = dict(getattr(o, "__dict__", {}))
    for c in type(o).__mro__:
        for s in getattr(c, "__slots__", ()):
            if hasattr(o, s):
                d[s] = getattr(o, s)
    return sorted(d.items())


def ser(n):
    if n is None:
        return "None"
    d = getattr(n, "d", None)
    return "(%s %s %s [%s]%s)" % (n.op, P(tuple(n.T)), P(n.x), " ".join(ser(c) for c in n.a), "" if d is None else " {" + ",".join(str(i) for i in sorted(q.id for q in d)) + "}")


def lift(L):
    o = []
    for i in getattr(L, "order", ()):
        b = L.B[i]
        o.append("B%s succ=%s pred=%s term=%s next=%s" % (i, P(b.succ), P(b.pred), P(b.term), P(b.next)))
        for s in b.S:
            o.append("  %s %s k=%s x=%s alt=%s | %s" % (s.kind, ser(s.d) if type(s.d).__name__ == "N" else P(s.d), P(s.k), P(s.x), P(s.alt), ser(s.e)))
    for k, v in fields(L):
        if k not in SKIP and not empty(v):
            o.append("%s = %s" % (k, P(v)))
    return "\n".join(o)


def plain(o):
    return "\n".join("%s = %s" % (k, P(v)) for k, v in fields(o) if k not in SKIP and not empty(v))


def fn(f):
    return "\n".join(P(b) for b in f.blocks) + "\n" + "\n".join(P(i) for i in f.ins) + "\n" + plain(f)


def fun(F):
    """an instruction list (rclow.Rows, rcun)"""
    def rec(r):
        return "{" + ", ".join("%s: %s" % (k, P(v) if k not in ("src", "dst") else "[" + ", ".join(map(rec, v)) + "]") for k, v in sorted(r.items()) if v is not None) + "}"
    return "\n".join([rec(r) for r in F["rows"]] + ["%s %s" % (k, rec(v)) for k, v in F["syms"].items()] + ["%s = %s" % (k, P(v)) for k, v in sorted(F.items()) if k not in ("rows", "syms", "formals") and not empty(v)] + [rec(r) for r in F.get("formals") or []])


def stages(addr, opts, put, size=0):
    """calls put(stage, text) for every stage of one function"""
    import copy
    import rclow, rcdec, rcsem, rcun, rcfn, rcread
    rclow.Def._n = 0
    rcsem.V._n = 0
    rclow.Lift.RESULT.clear()                             # lifts of called functions happen in every run, not only when no function before asked for them
    code, on = rclow.Lift.__init__.__code__, [True]

    def prof(f, ev, _a):
        if ev == "return" and on[0] and f.f_back is not None and f.f_back.f_code is code and not f.f_code.co_name.startswith("<") and "self" in f.f_back.f_locals and f.f_code.co_name != "__init__":
            on[0] = False
            sys.setprofile(None)
            try:
                put(f.f_code.co_name, lift(f.f_back.f_locals["self"]))
            finally:
                on[0] = True
                sys.setprofile(prof)
    put("fn0", fn(rcfn.Fn(int(addr, 16), size or rcdec._kit_size(addr))))
    D = rcdec.Dec(addr, {"join": 1, "xleft": opts.get("xleft", "")})
    put("fn", fn(D.fn))
    put("dec", plain(D))
    sys.setprofile(prof)
    try:
        L = rclow.Lift(addr, dict(opts), D)
    finally:
        sys.setprofile(None)
    R = rclow.Rows(L)
    put("rows", fun(R.F))
    F = copy.deepcopy(R.F)
    rcun.undo(F)
    put("undo", fun(F))
    put("text", rclow.text(addr, dict(opts), L))


def tapped(s):
    """the text of rclow.cs with a call of Tap behind every method that the constructor of Lift calls"""
    import inspect
    import rclow
    names = set(re.findall(r"self\.(\w+)\(", inspect.getsource(rclow.Lift.__init__))) - {"__init__", "leave", "atobj"}      # the last two are called inside generators
    i = re.search(r"^        public Lift\(", s, re.M).start()
    if "NotImplemented" in s[i:s.index("\n", i)]:
        print("the constructor of Lift is not written yet: no passes")
        return s
    j = re.compile(r"^        }\s*$", re.M).search(s, i).end()
    b, o, k, n = s[i:j], [], 0, 0
    for m in re.finditer(r"(?<![\w.])(this\.|rcpoint\.(?=choose\())?(%s|(?<=rcpoint\.)choose)\(" % "|".join(sorted(names)), b):
        if m.start() < k or re.search(r"//[^\n]*$", b[:m.start()]):
            continue
        e, d = m.end(), 1
        while d:
            d += {"(": 1, ")": -1}.get(b[e], 0)
            e += 1
        call, before = b[m.start():e], b[:m.start()].rstrip()
        o.append(b[k:m.start()])
        if b[e] == ";" and (before.endswith((";", "{", "}", ")", "else")) or before.split("\n")[-1].strip().startswith("//")):
            o.append('{ try { %s; } finally { Tap("%s"); } }' % (call, m.group(2)))
            e += 1
        else:
            o.append('Tap("%s", () => %s)' % (m.group(2), call))
        k, n = e, n + 1
    print(n, "passes with a tap; not found:", " ".join(sorted(x for x in names if 'Tap("%s"' % x not in "".join(o))))
    return s[:i] + "".join(o) + b[k:] + "\n        public static Action<string, rclow.Lift>? tap;\n        void Tap(string n) => tap?.Invoke(n, this);\n        T Tap<T>(string n, Func<T> f) { try { return f(); } finally { tap?.Invoke(n, this); } }" + s[j:]


def tap(*names):
    import ws
    d = os.path.join(ws.WS, "_tap", "src")
    os.makedirs(d, exist_ok=True)
    have, new = ws.files(d), ws.files(ws.MAIN)
    for n in names:
        new.update({f: os.path.join(ws.WS, n, "src", f) for f in ws.owned(n) if os.path.exists(os.path.join(ws.WS, n, "src", f))})
    for f in have:
        if f not in new:
            os.remove(have[f])
    for f, p in new.items():
        b = ws.data(p)
        if f == "rc/rclow.cs":
            b = tapped(b.decode("utf-8")).encode("utf-8")
        q = os.path.join(d, f)
        if not os.path.exists(q) or ws.data(q) != b:
            ws.put(b, q)
    print("builds" if ws.build(d) else "does not build")


def h12(t):
    return hashlib.md5(t.encode()).hexdigest()[:12]


def alts(text, put, full=False):
    """stage alts: every alternative of the first text with the hash of the text it makes; then the same for three of these texts (those with the smallest hashes)"""
    import rcread

    def one(s):
        A = []
        for kind, name, f in rcread.alternatives(s):
            try:
                o = f(s)
                t = None if o is None else o.text()
            except Exception as e:
                o, t = None, type(e).__name__ + ("" if isinstance(e, LookupError) else ": %s" % e)       # the words of an index error are each language's own
            A.append((kind, name, "-" if t is None else h12(t), o, t))
        put("alts", "\n".join("%s | %s | %s" % a[:3] + ("\n" + a[4] if full and a[4] else "") for a in A))
        return [a[3] for a in sorted((a for a in A if a[3] is not None), key=lambda a: a[2])[:3]]
    if os.environ.get("RC_ALTS") == "0":
        return
    for o in one(rcread.Src(text))[:3 if os.environ.get("RC_ALTS") != "1" else 0]:
        one(o)


def job(a):
    addr, optl, size = a
    import rcread
    out = []
    for opts in optl:
        S = []
        r = {"a": addr, "o": opts, "s": S}
        try:
            stages(addr, opts, lambda n, t: S.append([n, hashlib.md5(t.encode()).hexdigest()[:12]]), size)
            if not opts:
                t = rcread.start(addr)
                S.append(["start", h12(t or "")])
                if t:
                    alts(t, lambda n, x: S.append([n, h12(x)]))
        except Exception as e:
            r["x"] = "%s: %s" % (type(e).__name__, str(e)[:200])
        out.append(json.dumps(r))
    return out


def functions(lo, hi):
    """(address, size) of all functions of lo to hi bytes, without the samples that are kept apart"""
    hold = set()
    for h in HOLD:
        p = os.path.join(ROOT, "data", "samples", "sample_%s.txt" % h)
        if os.path.exists(p):
            hold |= {int(x, 16) for x in open(p).read().split() if x.startswith("0x")}
    F = json.load(open(os.path.join(ROOT, "local", "f4check", "function_index.json"), encoding="utf-8"))["functions"]
    return [(a, n) for a, n in ((int(f["address"], 16), f["size"]) for f in F) if lo <= n <= hi and a not in hold]


def whole(a):
    """the whole reader on one function, without what depends on the clock"""
    import rcread
    r = rcread.one(a)
    r.pop("sec", None)
    r.pop("tb", None)
    return json.dumps(r)


def pick(n, seed, lo, hi, k):
    import rclow
    A = functions(lo, hi)
    R = random.Random(seed)
    R.shuffle(A)
    out = []
    for a, size in A[:n]:
        O = [{}]
        for _ in range(k):
            x, v = R.choice(rclow.AXES)
            y = R.choice(v)
            if y:
                O.append({x: y})
        out.append((hex(a), O, size))
    return out


def opts_of(a):
    return dict(x.split("=", 1) for x in a if "=" in x)


def main():
    a = sys.argv[1:]
    o = opts_of(a)
    if a[0] == "run":
        from concurrent.futures import ProcessPoolExecutor
        b = [x for x in a[2:] if "=" not in x]
        lo, hi = (int(b[3]), int(b[4])) if len(b) > 4 else (24, 900)
        X = pick(int(b[0]), int(b[1]), lo, hi, int(o.get("axes", 0)))
        json.dump(X, open(a[1] + ".lst", "w"))
        with ProcessPoolExecutor(int(b[2])) as ex, open(a[1] + ".py.jsonl", "w", newline="\n") as f:
            for L in ex.map(job, X, chunksize=4):
                for x in L:
                    f.write(x + "\n")
        print(len(X), "functions")
    elif a[0] == "cmp":
        A, B = [[json.loads(x) for x in open(a[1] + e)] for e in (".py.jsonl", ".cs.jsonl")]
        B = {(x["a"], json.dumps(x["o"], sort_keys=True)): x for x in B}
        C, ex, only, same, miss = collections.Counter(), collections.defaultdict(list), collections.Counter(), 0, 0
        for x in A:
            y = B.get((x["a"], json.dumps(x["o"], sort_keys=True)))
            if y is None:
                miss += 1
                continue
            S, T, i, bad = x["s"], y["s"], 0, None
            for n, h in T:                                    # the C# stages in the order of Python's
                j = next((j for j in range(i, len(S)) if S[j][0] == n), None)
                if j is None:
                    bad = n + " (not in Python)"
                    break
                only.update(q[0] for q in S[i:j])
                i = j + 1
                if S[j][1] != h:
                    bad = n
                    break
            if bad is None and x.get("x") != y.get("x"):
                bad = "error: Python %s, C# %s" % (x.get("x"), y.get("x"))
            if bad is None and i < len(S) and not x.get("x"):
                bad = "C# ends before " + S[i][0]
            if bad:
                C[bad] += 1
                ex[bad].append((x["a"], x["o"], sum(q[0] == bad for q in S[:i])))
            else:
                same += 1
        print("%d lifts: %d the same in every stage, %d differ, %d missing in C#" % (len(A), same, sum(C.values()), miss))
        if only:
            print("stages C# passed over: " + " ".join("%s %d" % q for q in only.most_common()))
        for n, c in C.most_common(40):
            print("%5d  %-24s %s" % (c, n[:200], "  ".join("%s%s#%d" % (z, "".join(" %s=%s" % kv for kv in q.items()), m) for z, q, m in ex[n][:4])))
    elif a[0] == "one":
        from concurrent.futures import ProcessPoolExecutor
        X = json.load(open(a[1] + ".lst"))[:int(o.pop("n", 1 << 30))]
        o = dict({"texts": "60", "secs": "100000"}, **o)
        with ProcessPoolExecutor(int(a[2])) as ex, open(a[1] + ".one.py.jsonl", "w", newline="\n") as f:
            for x in ex.map(whole, [(x[0], o) for x in X]):
                f.write(x + "\n")
                f.flush()
        print(len(X), "functions")
    elif a[0] == "cmpone":
        A, B = [{x["addr"]: x for x in map(json.loads, open(a[1] + e, encoding="utf-8"))} for e in (".one.py.jsonl", ".one.cs.jsonl")]
        D, same = [], 0
        for k, x in A.items():
            y = B.get(k)
            if y is None:
                continue
            d = [q for q in sorted(set(x) | set(y)) if x.get(q) != y.get(q)]
            same += not d
            if d:
                D.append((k, d, x.get("rows"), y.get("rows"), x.get("bug") or x.get("err"), y.get("bug") or y.get("err")))
        n = len(A.keys() & B.keys())
        print("%d functions: %d the same, %d differ; exact in Python %d, in C# %d" % (n, same, len(D), sum(A[k].get("rows") == 0 for k in A if k in B), sum(B[k].get("rows") == 0 for k in B if k in A)))
        for x in D[:int(o.get("show", 30))]:
            print("  %s  differ in %s; rows %s / %s; %s / %s" % (x[0], " ".join(x[1]), x[2], x[3], str(x[4])[-160:], str(x[5])[-160:]))
    elif a[0] == "tap":
        tap(*a[1:])
    elif a[0] in ("show", "diff"):
        n, _, k = a[2].partition("#")
        k, got = int(k or 1), []

        class Done(Exception):
            pass

        def put(s, t):
            if s == n:
                got.append(t)
                if len(got) >= k:
                    raise Done
        full, width = o.pop("full", None) is not None, o.pop("width", 600)
        try:
            if n in ("start", "alts"):
                import rcread
                t = rcread.start(a[1])
                put("start", t)
                if t:
                    alts(t, put, full)
            else:
                stages(a[1], o, put)
        except Done:
            pass
        except Exception as e:
            got.append("%s: %s" % (type(e).__name__, e))
        t = got[-1] if got else ""
        if a[0] == "show":
            return print(t)
        exe = os.environ.get("RC_EXE") or os.path.join(ROOT, "runs", "port", "ws", "_tap", "src", "bin", "Release", "net10.0", "rc.exe")
        import rcdec
        u = subprocess.run([exe, "stages", "show", "size=%s" % rcdec._kit_size(a[1])] + a[1:], capture_output=True, text=True, encoding="utf-8").stdout.replace("\r\n", "\n").rstrip("\n")
        import difflib
        L = list(difflib.unified_diff(t.split("\n"), u.split("\n"), "Python", "C#", n=1, lineterm=""))
        print("\n".join(x[:int(width)] for x in L[:80]) or "the same")


if __name__ == "__main__":
    main()
