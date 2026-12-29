using System.Reflection;
using System.Text.RegularExpressions;

/// <summary>the commands of the program: every static class with a method `main(Lst&lt;string> argv)` or `main()` is one, under the name of the class; the scripts are in the namespace `scripts`</summary>
public static class Commands {
    const BindingFlags S = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
    static MethodInfo? Entry(Type? t) => t is { IsAbstract: true, IsSealed: true, DeclaringType: null } ? t.GetMethod("main", S, [typeof(Lst<string>)]) ?? t.GetMethod("main", S, []) : null;
    public static Action<Lst<string>>? Find(string name) {
        if ((Entry(typeof(Commands).Assembly.GetType(name)) ?? Entry(typeof(Commands).Assembly.GetType("scripts." + name))) is not MethodInfo m) return null;
        return a => { try { m.Invoke(null, m.GetParameters().Length == 0 ? [] : [a]); } catch (TargetInvocationException e) when (e.InnerException is not null) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw(); } };
    }
    /// <summary>what a command does and which arguments it takes: its text DOC, else the summary above its class in the source files next to the program</summary>
    public static string Doc(string name) {
        var asm = typeof(Commands).Assembly;
        if ((asm.GetType(name) ?? asm.GetType("scripts." + name))?.GetField("DOC", S | BindingFlags.NonPublic)?.GetRawConstantValue() is string d) return d.Trim('\r', '\n');
        foreach (var root in new[] { AppContext.BaseDirectory + "../src", AppContext.BaseDirectory + "../../..", rcpath.ROOT + "/src", rcpath.in_compiler("").TrimEnd('/', '\\') })
            foreach (var sub in new[] { "scripts", "rc", "test" }) {
                string p = $"{root}/{sub}/{name}.cs";
                if (!File.Exists(p)) continue;
                var m = Regex.Match(File.ReadAllText(p), $@"((?:^///.*\n)+)(?:^\[.*\]\r?\n)*^(?:public|internal) static [\w ]*class {name}\b", RegexOptions.Multiline);
                if (m.Success) return System.Net.WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(m.Groups[1].Value, @"^/// ?", "", RegexOptions.Multiline), @"</?summary>", "")).Trim('\r', '\n');
            }
        return name + ": no description";
    }
    /// <summary>every command with the beginning of its description</summary>
    public static string List() => string.Join("\n", All().Select(n => {
        string t = Regex.Replace(Regex.Replace(Doc(n), @"\s+", " ").Trim(), $@"^{n}(?:\.py)?(?:: | - )", "");
        return $"{n,-12} {(t.Length <= 150 ? t : t[..(t.LastIndexOf(' ', 146))] + " ..")}";
    }));
    public static IEnumerable<string> All() => typeof(Commands).Assembly.GetTypes().Where(t => Entry(t) is not null).Select(t => t.Name).Order(StringComparer.Ordinal);
}
