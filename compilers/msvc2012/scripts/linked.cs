namespace scripts;

/// <summary>linked FOLDER|@LIST OUT [JOBS]: compile every text FOLDER/0xADDR.cpp (with a list: the first text, written to runs/low/tx_OUT) of a program function and put its object at an address of its own: sections with all relocations filled in, symbols of the program at
/// their addresses there.  runs/low/OUT.jsonl: {addr, at, secs: [[address, hex, flags]], ret} per line, for a comparison of what the two machine codes do (not of what they look like)</summary>
public static class linked {
    const long BASE = 0x160000000, STRANGE = 0x170000000;      // near enough to the program for 4-byte distances

    public static object? f(Val q) {
        var (a, path) = ((string)q[0]!, (string)q[1]!); long va = int64(a, 16); string t0; if (path.StartsWith("@")) { try { t0 = first.text0(a); } catch (Exception e) { return new Tup(a, errname(e)); } System.IO.File.WriteAllText($"{path[1..]}/{a}.cpp", t0); } else t0 = read(path); string src = rcname.expand(rcobj.raised(t0, va));
        var r = rccl.compile_text(src, [.. rcread.L0_flags(a)[0].Where(x => x != "/w"), "/w"], want_obj: true); if (r.rc != 0 || r.obj is null) return new Tup(a, "does not compile");
        var o = new rccoff.Obj(r.obj); if (rccl.pick(r.funcs, "rt_fn") is not { } nm || o.func(nm) is not { } at) return new Tup(a, "no function");
        long home(rccoff.Sec s) => BASE + s.index * 0x100000; var strange = new Dictionary<string, long>(); var S = new Lst<object?>();
        foreach (var s in o.secs) {
            if (s.name.StartsWith(".debug") || s.name.StartsWith(".drectve") || s.data.Count == 0) continue; var d = Convert.FromHexString(s.data.Hex());
            foreach (var (off, sym, typ) in s.relocs) {
                var y = o.syms[sym]; long t = y.sec > 0 && !y.name.StartsWith("??_7") ? home(o.secs[y.sec - 1]) + y.value : rccmp._sym_addr(y) ?? (strange.TryGetValue(y.name, out long z) ? z : strange[y.name] = STRANGE + strange.Count * 0x1000);
                if (typ == 1) BitConverter.TryWriteBytes(d.AsSpan((int)off), BitConverter.ToInt64(d, (int)off) + t); else if (typ == 3) BitConverter.TryWriteBytes(d.AsSpan((int)off), (int)(BitConverter.ToInt32(d, (int)off) + t - 0x140000000));
                else if (typ is >= 4 and <= 9) BitConverter.TryWriteBytes(d.AsSpan((int)off), (int)(BitConverter.ToInt32(d, (int)off) + t - (home(s) + off + 4 + (typ - 4)))); else if (typ == 11 && rcpe.image().section_start(t) is long b) BitConverter.TryWriteBytes(d.AsSpan((int)off), (int)(BitConverter.ToInt32(d, (int)off) + t - b));
            }
            S.Add(new Tup(home(s), Convert.ToHexString(d), s.flags));
        }
        return new Tup(a, home(at.Item1) + at.Item2, Val.Of(S), Val.Of(new Lst<object?>(strange.Select(k => (object?)new Tup(k.Key, k.Value)))));
    }
    public static void main(Lst<string> argv) {
        Lst<object?> J;
        if (argv[0].StartsWith("@")) {
            string to = rcpath.in_project($"runs/low/tx_{argv[1]}"); System.IO.Directory.CreateDirectory(to); J = new(System.IO.File.ReadAllLines(argv[0][1..]).Select(x => x.Trim()).Where(x => x != "").Select(x => (object?)new Tup(x, "@" + to)));
        }
        else J = new(System.IO.Directory.GetFiles(rcpath.in_project(argv[0]), "0x*.cpp").OrderBy(x => x).Select(x => (object?)new Tup(System.IO.Path.GetFileNameWithoutExtension(x), x)));
        var Q = Pool.map("scripts.linked.f", J, argv.Count > 2 ? int64(argv[2]) : 4).ToLst(); Json.dump(Q, rcpath.in_project($"runs/low/{argv[1]}.json")); print($"{Q.Count} texts");
    }
}
