using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;

/// <summary>calls the ported functions with the recorded arguments of the Python reference and compares results and states (src/test/record.py, expect.py)
/// rc replay DIR [module | module.func | module.Class.func | func#n ..] [-v] [-p processes] [-q]
/// a line per function: cases right / all, of these with changed states; the first differences.  -v: arguments, expected and own result of the case.  -q: only functions with differences.
/// not ported: the function or one it needs throws NotImplementedException; not loadable: a state the types of C# do not allow (counts only for changed states as no fault)</summary>
public static class replay {
    const BindingFlags ALL = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    sealed class Sum { public int ok, bad, mut, mok, todo, load, mload; public string where = ""; public List<string> text = []; }

    static (MethodBase?, string) Find(string q, int n) {
        var p = q.Split('.'); var t = Snap.Class(string.Join('.', p[..^1])); if (t is null) return (null, "no class " + string.Join('.', p[..^1]));
        if (p[^1] == "__init__") { var c = t.GetConstructors(ALL).Where(c => !c.IsStatic).OrderBy(c => Math.Abs(c.GetParameters().Length - n)).FirstOrDefault(); return (c, c is null ? "no constructor" : ""); }
        var L = new List<MethodInfo>(); for (var c = t; c is not null && L.Count == 0; c = c.BaseType) L.AddRange(c.GetMethods(ALL).Where(m => m.Name == p[^1] && !m.IsGenericMethodDefinition));
        if (L.Count == 0 && t.GetProperty(p[^1], ALL)?.GetMethod is MethodInfo g) return (g, "");
        return L.Count == 0 ? (null, "no such function") : (L.OrderBy(m => Math.Abs(m.GetParameters().Length + (m.IsStatic || t.IsAbstract ? 0 : 1) - n)).First(), "");
    }

    static T? Timed<T>(Func<T> f, int ms, out bool hang) {
        T? r = default; Exception? x = null; var t = new Thread(() => { try { r = f(); } catch (Exception e) { x = e; } }, 1 << 28) { IsBackground = true };
        t.Start(); hang = !t.Join(ms); if (x is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(x).Throw(); return r;
    }

    static string At(Exception e) => string.Join(" < ", new StackTrace(e, true).GetFrames().Where(f => f.GetFileName() is not null).Take(4).Select(f => $"{f.GetMethod()?.Name} {Path.GetFileName(f.GetFileName())}:{f.GetFileLineNumber()}"));
    static string Cut(string s, int n) => s.Length > n ? s[..n] + " .." : s;
    static string Rep(object? o) { try { return Py.repr(o is Val v ? v.Obj : o); } catch (Exception e) { return "(" + e.GetType().Name + " in repr)"; } }

    static void One(JsonElement c, int no, MethodBase m, Sum S, bool talk) {
        bool mut = c.TryGetProperty("m", out _); if (mut) S.mut++;
        var a = c.GetProperty("a"); var T = Snap.Table(a.GetProperty("T")); var L = new Snap.Loader(T); var P = m.GetParameters(); bool stat = m.IsStatic || m is ConstructorInfo;
        var V = a.GetProperty("v").EnumerateArray().ToArray(); object?[] args = new object?[P.Length]; object? self = null, on = null; int n = V.Length - (c.TryGetProperty("on", out _) ? 1 : 0), at = 0;
        void Say(string kind, string s) {
            if (S.text.Count < (talk ? 400 : 3)) S.text.Add($"   #{no}{(mut ? " (changed state)" : "")} {kind}: {s}");
            if (talk) { S.text.Add("      self " + Cut(Rep(self), 3000)); foreach (var (z, i) in args.Select((z, i) => (z, i))) S.text.Add($"      {P[i].Name} = {Cut(Rep(z), 3000)}"); }
        }
        try {
            if (c.TryGetProperty("g", out var g)) foreach (var q in g.EnumerateObject()) { var z = q.Name.Split('.'); if (Snap.Class(z[0] + "." + z[1])?.GetField(z[2], ALL) is { IsStatic: true } fi) fi.SetValue(null, q.Value.GetInt64()); }
            if (!stat || m is ConstructorInfo) { if (!stat) self = L.Make(Snap.Class(string.Join('.', c.GetProperty("f").GetString()!.Split('.')[..^1]))!, V[0], "self"); at = 1; }
            for (int i = 0; i < P.Length; i++) {
                if (at >= n) { args[i] = P[i].HasDefaultValue ? P[i].DefaultValue : P[i].ParameterType.IsArray ? Array.CreateInstance(P[i].ParameterType.GetElementType()!, 0) : throw new Snap.LoadError($"{P.Length} parameters, Python gives {n - (stat ? 0 : 1)} values"); continue; }
                args[i] = L.Make(P[i].ParameterType, V[at++], P[i].Name!, P[i].GetCustomAttribute<AsAttribute>()?.types);
            }
            if (c.TryGetProperty("on", out _)) on = L.Make(typeof(rcread.Src), V[^1], "s");
            L.Finish();
            if (m is ConstructorInfo) { var before = V[0].GetProperty("r").GetInt32(); L.O.Remove(before); }
        }
        catch (Exception e) when (e is not NotImplementedException) {
            var r0 = e is TargetInvocationException { InnerException: not null } ? e.InnerException! : e;
            if (r0 is NotImplementedException) { S.todo++; S.where = At(r0); return; }
            if (mut) { S.mload++; return; }
            S.load++; string why = r0 is Snap.LoadError ? r0.Message : r0.GetType().Name + " " + r0.Message + " " + At(r0);
            if (S.text.Count < 6 && !S.text.Any(z => z.EndsWith(why))) S.text.Add($"   #{no} not loadable: {why}"); return;
        }
        object? res = null; Exception? x = null; bool hang = false;
        try { res = Timed(() => { try { object? r = m is ConstructorInfo k ? k.Invoke(args) : m.Invoke(self, args); if (r is Delegate f && on is not null) r = f.DynamicInvoke(on); if (r is System.Collections.IEnumerator or System.Collections.IEnumerable and not (string or ICount or Tup)) r = new Lst<object?>(((System.Collections.IEnumerable)r).Cast<object?>()); return r; } catch (TargetInvocationException e) when (e.InnerException is not null) { throw e.InnerException; } }, 20000, out hang); }
        catch (Exception e) { x = e; }
        if (x is NotImplementedException) { S.todo++; S.where = At(x); return; }
        string? want = c.TryGetProperty("x", out var w) ? w.GetString() : null;
        if (hang) { S.bad++; Say("no end", "still running after 20 s"); return; }
        if (want is not null) {
            string kind = want.Split(':')[0]; bool own = kind is "Unsupported" or "Fail" or "Again" or "SystemExit";
            if (x is null) { S.bad++; Say("no error", $"Python raises {want}, C# returns {Cut(Rep(res), 300)}"); }
            else if (own && (x.GetType().Name != kind || x.Message != want[(kind.Length + 2)..]) || !own && x.GetType().Name is "Unsupported" or "Fail" or "Again") { S.bad++; Say("another error", $"Python {want}, C# {x.GetType().Name}: {x.Message} at {At(x)}"); }
            else { S.ok++; if (mut) S.mok++; }
            return;
        }
        if (x is not null) { S.bad++; Say("error", $"{x.GetType().Name}: {x.Message} at {At(x)}"); return; }
        var A = Snap.Table(c.GetProperty("r").GetProperty("T"), T); var E = c.GetProperty("r").GetProperty("v").EnumerateArray().ToArray(); var C = new Snap.Same(A, L.O);
        at = 0;
        if (m is ConstructorInfo) { C.Go(E[at++], res, "self"); }
        else if (!stat) C.Go(E[at++], self, "self");
        for (int i = 0; i < P.Length && at < n; i++) C.Go(E[at++], args[i], P[i].Name!);
        // (a bool of C# cannot be None: where Python returns None or False, only the truth counts)
        if (m is not ConstructorInfo && !(m is MethodInfo { ReturnType: var rt } && E[^1].ValueKind == JsonValueKind.Null && (rt == typeof(void) || rt == typeof(bool) && res is false))) C.Go(E[^1], res, "result");
        if (C.diff.Count == 0) { S.ok++; if (mut) S.mok++; if (C.soft.Count > 0 && S.text.Count < 2 && !talk) S.text.Add($"   #{no} note: {string.Join("; ", C.soft.Take(3))}"); if (talk) Say("right", "result " + Cut(Rep(res), 3000)); return; }
        S.bad++; Say("differs", string.Join("\n        ", C.diff.Take(talk ? 12 : 4)));
        if (talk) { S.text.Add("      result " + Cut(Rep(res), 3000)); S.text.Add("      Python " + Cut(C.Text(E[^1], 9), 3000)); }
    }

    /// <summary>[file, number of the case or -1, talk] -> [function, ok, bad, changed, changed ok, not ported, not loadable, changed not loadable, text, where]</summary>
    static object? Job(Val q) {
        string file = (string)q[0]; long only = (long)q[1]; bool talk = (bool)q[2]; string f = Path.GetFileNameWithoutExtension(file); var S = new Sum(); int no = 0; MethodBase? m = null; string why = "";
        using var r = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress));
        while (r.ReadLine() is string l) {
            if (only >= 0 && no != only) { no++; continue; }
            using var d = JsonDocument.Parse(l, new JsonDocumentOptions { MaxDepth = 512 }); var c = d.RootElement;
            int n = c.GetProperty("a").GetProperty("v").GetArrayLength() - (c.TryGetProperty("on", out _) ? 1 : 0);
            if (m is null) { (m, why) = Find(f, n); if (m is null) break; }
            try { One(c, no, m, S, talk); } catch (Exception e) { S.bad++; if (S.text.Count < 3) S.text.Add($"   #{no} the replay fails: {e.GetType().Name} {e.Message} {At(e)}"); }
            no++;
        }
        return new Tup(f, S.ok, S.bad, S.mut, S.mok, S.todo, S.load, S.mload, m is null ? "   " + why : string.Join("\n", S.text), S.where);
    }

    public static void main(Lst<string> argv) {
        bool talk = argv.Contains("-v"), quiet = argv.Contains("-q"); long procs = 1; var N = new List<string>();
        for (int i = 1; i < argv.Count; i++) { if (argv[i] == "-p") procs = long.Parse(argv[++i]); else if (!argv[i].StartsWith('-')) N.Add(argv[i]); }
        long only = -1; if (N.Count == 1 && N[0].Contains('#')) { only = long.Parse(N[0].Split('#')[1]); N[0] = N[0].Split('#')[0]; talk = true; }
        var F = Directory.GetFiles(argv[0], "*.gz").Where(p => { string f = Path.GetFileNameWithoutExtension(p); return N.Count == 0 || N.Any(n => f == n || f.StartsWith(n + ".") || f.EndsWith("." + n)); }).Order(StringComparer.Ordinal).ToList();
        if (F.Count == 0) { print("no cases for", string.Join(" ", N)); return; }
        var Q = F.Select(p => (object?)new Tup(p, only, talk)); long[] t = new long[9];
        foreach (var v in procs > 1 ? Pool.map("replay.Job", Q, procs) : Q.Select(q => Val.Of(Job(Val.Of(q))))) {
            long ok = (long)v[1], bad = (long)v[2], mut = (long)v[3], mok = (long)v[4], todo = (long)v[5], load = (long)v[6], ml = (long)v[7]; string text = (string)v[8], where = (string)v[9]; bool none = ok + bad + todo + load + ml == 0;
            string st = none ? "NONE" : bad > 0 ? "BAD " : load > 0 ? "LOAD" : todo > 0 && ok == 0 ? "todo" : todo > 0 ? "part" : "ok  ";
            t[0] += ok; t[1] += bad; t[2] += todo; t[3] += load; t[4]++; if (st == "ok  ") t[5]++; if (st is "todo" or "part") t[6]++; if (st is "BAD " or "LOAD" or "NONE") t[7]++; t[8] += mok;
            if (quiet && st is "ok  " or "todo") { if (st == "todo" && !quiet) print($"{st} {(string)v[0],-34} {where}"); if (quiet) continue; }
            if (st == "todo") { print($"{st} {(string)v[0],-34} not ported: {where}"); continue; }
            print($"{st} {(string)v[0],-34} {ok}/{ok + bad + todo + load} right{(mut > 0 ? $", with changed states {mok}/{mut - ml}" : "")}{(todo > 0 ? $", {todo} need a function not ported: {where}" : "")}{(load > 0 ? $", {load} not loadable" : "")}{(ml > 0 ? $", {ml} changed states C# cannot hold" : "")}");
            if (text != "") print(text);
        }
        print($"functions {t[4]}: right {t[5]}, with differences {t[7]}, not ported {t[6]}; cases right {t[0]} (changed states {t[8]}), wrong {t[1]}, not loadable {t[3]}, not ported {t[2]}");
    }
}
