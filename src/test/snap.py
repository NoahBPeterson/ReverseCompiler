"""object graphs of the Python reference as JSON, and back: what the C# program is checked against (Snap.cs reads the same form).

value   null, true / false, integer (beyond 2**53: {"i": "123"}), {"f": "1.5"}, text, {"b": "hex"}, {"t": [..]} tuple ("any": 1 for rclow.Any),
        {"r": n} object n of the table, {"id": n} = id(object n), {"rx": pattern}, {"g": "image"}
table   ["l", [..]] list (a third element: attributes of a derived list), ["s", [..]] set, ["d", [[key, value]..]] dictionary, ["o", "module.Class", {field: value}]"""
import collections, importlib, os, re, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), os.environ.get("RC_CODE", "rc")))
BIG = 1 << 53
MODS = {f[:-3] for f in os.listdir(sys.path[0]) if f.endswith(".py")}


class No(Exception):
    """cannot be written down: a function, a generator, a module"""


class Enc:
    """numbers objects in the order they are met; the same Enc used again keeps the numbers"""
    def __init__(self, limit=None):
        self.ix, self.keep, self.limit, self.n = {}, [], limit, 0

    def val(self, o):
        t = type(o)
        if o is None or t is bool or t is str:
            return o
        if t is int:
            if 1 << 40 <= o < 1 << 47:
                self.ids.append(o)
                return {"id": o}
            return o if -BIG <= o <= BIG else {"i": str(o)}
        if t is float:
            return {"f": repr(o)}
        if t in (bytes, bytearray):
            return {"b": o.hex()}
        if t in (range, type({}.keys()), type({}.values())):
            return {"t": [self.val(x) for x in o]}
        if callable(o) and t.__name__ in ("function", "method", "builtin_function_or_method"):
            if self.inner:
                return {"fn": o.__name__}                     # held by an object: left out of the comparison
            raise No(t.__name__)
        if isinstance(o, tuple):
            r = {"t": [self.val(x) for x in o]}
            if t.__name__ == "Any":
                r["any"] = 1
            return r
        if t is re.Pattern:
            return {"rx": o.pattern}
        if t.__module__.startswith("pathlib"):
            return str(o)
        if t.__name__ == "Image" and t.__module__ == "rcpe":
            return {"g": "image"}
        k = self.ix.get(id(o))
        if k is None:
            if not isinstance(o, (list, dict, set, frozenset, collections.deque)) and t.__module__ not in MODS:
                raise No(t.__module__ + "." + t.__name__)
            k = self.ix[id(o)] = len(self.keep)
            self.keep.append(o)
            self.todo.append(k)
        elif k not in self.seen:
            self.seen.add(k)
            self.todo.append(k)
        return {"r": k}

    def many(self, vals):
        """{"T": {number: entry}, "v": [values]}"""
        self.todo, self.seen, self.ids, T, self.inner = collections.deque(), set(), [], {}, False
        V = [self.val(x) for x in vals]
        while self.todo:
            k = self.todo.popleft()
            self.seen.add(k)
            self.inner = isinstance(self.keep[k], object) and type(self.keep[k]).__module__ in MODS
            if k in T:
                continue
            T[k] = self.entry(self.keep[k])
            self.n += 1
            if self.limit and len(T) > self.limit:
                raise No("too large")
        if self.ids:
            num = {i: k for i, k in self.ix.items() if k in T}

            def fix(x):
                if isinstance(x, dict):
                    if "id" in x and x["id"] >= 1 << 40:
                        x = {"id": num[x["id"]]} if x["id"] in num else x["id"]
                        return x
                    return {a: fix(b) for a, b in x.items()}
                return [fix(b) for b in x] if isinstance(x, list) else x
            T, V = {k: fix(x) for k, x in T.items()}, fix(V)
        return {"T": T, "v": V}

    def entry(self, o):
        v, t = self.val, type(o)
        if isinstance(o, (list, collections.deque)):
            r = ["l", [v(x) for x in o]]
            if t.__module__ in MODS:
                r.append({a: v(b) for a, b in attrs(o).items()})
            return r
        if isinstance(o, dict):
            return ["d", [[v(a), v(b)] for a, b in list(o.items())]]
        if isinstance(o, (set, frozenset)):
            return ["s", [v(x) for x in o]] + ([{"frozen": 1}] if t is frozenset else [])
        return ["o", "%s.%s" % (t.__module__, t.__name__), {a: v(b) for a, b in attrs(o).items()}]


def attrs(o):
    r = {}
    for c in type(o).__mro__:
        s = c.__dict__.get("__slots__", ())
        for a in (s,) if isinstance(s, str) else s:
            if hasattr(o, a) and a not in r:
                r[a] = getattr(o, a)
    r.update(getattr(o, "__dict__", {}))
    return r


class Dec:
    """the objects again"""
    def __init__(self):
        self.o = {}

    def many(self, g):
        T = {int(k): x for k, x in g["T"].items()}
        self.T, self.todo = T, collections.deque()
        V = [self.val(x) for x in g["v"]]
        late = []
        while self.todo or late:
            k = self.todo.popleft() if self.todo else late.pop()
            e, o = T[k], self.o[k]
            if e[0] == "l":
                o.extend(self.val(x) for x in e[1])
                for a, b in (e[2] if len(e) > 2 else {}).items():
                    setattr(o, a, self.val(b))
            elif e[0] == "d":
                L = [(self.val(a), self.val(b)) for a, b in e[1]]
                for a, b in L:
                    o[a] = b
            elif e[0] == "s":
                if isinstance(o, set):
                    for x in e[1]:
                        o.add(self.val(x))
            else:
                for a, b in e[2].items():
                    setattr(o, a, self.val(b))
        return V

    def val(self, x):
        if not isinstance(x, dict):
            return x
        if "r" in x or "id" in x:
            k = x.get("r", x.get("id"))
            if "id" in x and k >= 1 << 40:
                return k
            if k not in self.o:
                e = self.T[k]
                if e[0] == "o" or len(e) > 2 and e[0] == "l":
                    c = self.cls(e[1] if e[0] == "o" else self.derived(e))
                    self.o[k] = c.__new__(c)
                elif e[0] == "s" and len(e) > 2:
                    self.o[k] = frozenset(self.val(y) for y in e[1])
                else:
                    self.o[k] = {"l": list, "d": dict, "s": set}[e[0]]()
                self.todo.append(k)
            return self.o[k] if "r" in x else id(self.o[k])
        if "i" in x:
            return int(x["i"])
        if "f" in x:
            return float(x["f"])
        if "b" in x:
            return bytes.fromhex(x["b"])
        if "t" in x:
            t = tuple(self.val(y) for y in x["t"])
            if "any" in x:
                import rclow
                t = rclow.Any(t)
            return t
        if "fn" in x:
            return None
        if "rx" in x:
            return re.compile(x["rx"])
        if "g" in x:
            import rcpe
            return rcpe.image()
        raise ValueError(x)

    def derived(self, e):
        return "rccmp.IL" if "tables" in e[2] else "rcalt.Tree"

    def cls(self, q):
        m, c = q.rsplit(".", 1)
        if m == "rcbatch" and c == "X":
            return type("X", (), {})
        return getattr(importlib.import_module(m), c)


def same(a, b):
    """are two graphs {"T", "v"} the same: [] or the first differing path.  Numbers of the objects need not agree, but one stands for one"""
    A, B = ({int(k): x for k, x in g["T"].items()} for g in (a, b))
    ab, ba, todo = {}, {}, [(x, y, "%d" % i) for i, (x, y) in enumerate(zip(a["v"], b["v"]))]
    if len(a["v"]) != len(b["v"]):
        return "number of values"
    while todo:
        x, y, p = todo.pop()
        if isinstance(x, dict) and isinstance(y, dict) and set(x) == set(y):
            k = next(iter(x))
            if k == "t":
                if len(x["t"]) != len(y["t"]):
                    return p + ": length of the tuple"
                todo += [(q, r, "%s.%d" % (p, i)) for i, (q, r) in enumerate(zip(x["t"], y["t"]))]
            elif k in ("r", "id"):
                i, j = x[k], y[k]
                if k == "id" and (i >= 1 << 40 or j >= 1 << 40):
                    continue
                if ab.setdefault(i, j) != j or ba.setdefault(j, i) != i:
                    return p + ": another object"
                if (p0 := A.pop(i, None)) is None:
                    continue
                q0 = B[j]
                if p0[0] != q0[0]:
                    return p + ": %s / %s" % (p0[0], q0[0])
                if p0[0] == "o":
                    if p0[1] != q0[1] or set(p0[2]) != set(q0[2]):
                        return p + ": class or fields"
                    todo += [(p0[2][f], q0[2][f], p + "." + f) for f in p0[2]]
                elif len(p0[1]) != len(q0[1]):
                    return p + ": %d / %d elements" % (len(p0[1]), len(q0[1]))
                elif p0[0] == "s":
                    if not any(isinstance(z, dict) for z in p0[1]) and set(p0[1]) != set(q0[1]):
                        return p + ": set"
                elif p0[0] == "d":
                    todo += [(u, v, "%s[%d]" % (p, i)) for i, (m, n) in enumerate(zip(p0[1], q0[1])) for u, v in zip(m, n)]
                else:
                    todo += [(m, n, "%s[%d]" % (p, i)) for i, (m, n) in enumerate(zip(p0[1], q0[1]))]
            elif x != y:
                return "%s: %s / %s" % (p, str(x)[:80], str(y)[:80])
        elif x != y or type(x) is not type(y):
            return "%s: %s / %s" % (p, str(x)[:80], str(y)[:80])
    return ""
