"""nettrace.py FILE.nettrace [top=40] [under=NAME] [from=NAME]: where a .NET program spends its time (samples of the managed stacks, 1 per ms and thread)
record (bash): DOTNET_EnableEventPipe=1 DOTNET_EventPipeOutputPath=FILE.nettrace DOTNET_EventPipeConfig=Microsoft-DotNETCore-SampleProfiler:0:5,Microsoft-Windows-DotNETRuntime:0x18:5 program ..
from=NAME: only samples with NAME in the stack; under=NAME: the methods called directly by NAME, with what they cost altogether"""
import bisect, collections, struct, sys
o = dict(x.split("=", 1) for x in sys.argv[2:] if "=" in x)
d = open(sys.argv[1], "rb").read()
p = 8 + 4 + struct.unpack_from("<i", d, 8)[0]
def var(b, i):
    r = s = 0
    while True:
        c = b[i]; i += 1; r |= (c & 127) << s; s += 7
        if c < 128: return r, i
def u16(b, i):
    j = i
    while b[j:j + 2] != b"\0\0": j += 2
    return b[i:j].decode("utf-16le", "replace"), j + 2
META, STACK, S, M = {}, {}, collections.Counter(), []
def events(b):
    h, fl = struct.unpack_from("<hh", b, 0); i = h; mid = sid = size = 0
    while i < len(b):
        f = b[i]; i += 1
        if f & 1: mid, i = var(b, i)
        if f & 2: _, i = var(b, i); _, i = var(b, i); _, i = var(b, i)
        if f & 4: _, i = var(b, i)
        if f & 8: sid, i = var(b, i)
        _, i = var(b, i)
        if f & 16: i += 16
        if f & 32: i += 16
        if f & 128: size, i = var(b, i)
        yield mid, sid, b[i:i + size]; i += size
SAMPLES = []
while p < len(d) and d[p] == 5:
    p += 1; assert d[p] == 5; p += 2; _, _, n = struct.unpack_from("<iii", d, p); p += 12; name = d[p:p + n].decode(); p += n; assert d[p] == 6; p += 1
    if name == "Trace": p += 48
    else:
        n = struct.unpack_from("<i", d, p)[0]; p += 4; p += -p % 4; b = d[p:p + n]; p += n
        if name == "MetadataBlock":
            for _, _, x in events(b):
                k = struct.unpack_from("<i", x, 0)[0]; pr, i = u16(x, 4); META[k] = (pr, struct.unpack_from("<i", x, i)[0])
        elif name == "StackBlock":
            first, cnt = struct.unpack_from("<ii", b, 0); i = 8
            for k in range(cnt):
                z = struct.unpack_from("<i", b, i)[0]; i += 4; STACK[first + k] = struct.unpack_from("<%dQ" % (z // 8), b, i); i += z
        elif name == "EventBlock":
            for mid, sid, x in events(b):
                pr, ev = META.get(mid, ("", 0))
                if pr.endswith("SampleProfiler"): SAMPLES.append((sid, struct.unpack_from("<i", x, 0)[0] if len(x) >= 4 else 0))
                elif ev in (143, 144) and "Runtime" in pr:
                    st, z = struct.unpack_from("<QI", x, 16); ns, i = u16(x, 36); nm, i = u16(x, i); M.append((st, z, ns + "." + nm))
        elif name == "SPBlock": pass
        # stack ids start again after a sequence point: what was sampled before is worked out first
        if name == "SPBlock" or p + 1 >= len(d) or d[p + 1] != 5:
            for sid, ty in SAMPLES: S[(STACK.get(sid, ()), ty)] += 1
            SAMPLES.clear(); STACK.clear()
    assert d[p] == 6, (name, p); p += 1
M.sort(); A = [m[0] for m in M]
def nam(ip):
    i = bisect.bisect_right(A, ip) - 1
    if i >= 0 and ip < M[i][0] + M[i][1]:
        t = M[i][2]
        for a, b in (("`1", ""), ("`2", ""), ("`3", ""), ("System.Collections.Generic.", ""), ("System.", "")): t = t.replace(a, b)
        return t
    return "?"
own, tot, under, n = collections.Counter(), collections.Counter(), collections.Counter(), 0
for (st, ty), k in S.items():
    N = [nam(ip) for ip in st]
    if not N or ("from" in o and not any(o["from"] in x for x in N)) : continue
    n += k; own[N[0] + (" (native)" if ty == 1 else "")] += k
    for x in set(N): tot[x] += k
    if "under" in o:
        for i in range(1, len(N)):
            if o["under"] in N[i]: under[N[i - 1]] += k; break
print("%d samples (%d stacks), %d methods" % (n, len(S), len(M)))
if "raw" in o:
    for (st, ty), k in S.most_common(12): print(k, ty, [nam(ip)[-40:] for ip in st][:9])
T = int(o.get("top", 40))
if "under" in o:
    print("--- under", o["under"])
    for x, k in under.most_common(T): print("%5.1f %%  %s" % (100 * k / n, x[:150]))
else:
    print("--- own time")
    for x, k in own.most_common(T): print("%5.1f %%  %s" % (100 * k / n, x[:150]))
    print("--- with what they call")
    for x, k in tot.most_common(T + 40): print("%5.1f %%  %s" % (100 * k / n, x[:150]))
