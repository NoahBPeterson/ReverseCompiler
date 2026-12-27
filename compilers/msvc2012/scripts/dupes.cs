using System.Reflection;
namespace scripts;

/// <summary>dupes [all]: names that stand for two things in this program and that the compiler lets pass: a script with the name of a module (`rc NAME` finds only the module),
/// functions of one class with the same name and the same number of parameters; all: also members that hide a function of Py inside their class</summary>
public static class dupes {
    public static void main(Lst<string> argv) {
        const BindingFlags ALL = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var A = typeof(dupes).Assembly; var PY = typeof(Py).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => !m.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute))).Select(m => m.Name).ToSet();
        foreach (var t in sorted(A.GetTypes().Where(t => t.Namespace is null or "scripts" && !t.Name.Contains('<')), t => t.FullName!)) {
            var top = t; while (top.DeclaringType is not null) top = top.DeclaringType;
            if (top.Name[0] is < 'a' or > 'z' || top.Name is "re" or "difflib" or "capstone" || t.FullName!.Contains('<') || typeof(Delegate).IsAssignableFrom(t)) continue;       // src/base
            string name = t.FullName!.Replace('+', '.');
            if (t.Namespace == "scripts" && t.DeclaringType is null && A.GetType(t.Name) is not null) print(name, "twice: a module has this name");
            var M = t.GetMethods(ALL).Where(m => !m.IsSpecialName && !m.Name.Contains('<')).ToLst();
            var d = new Counter<(string, long)>(M.Where(m => m.Name is not ("Equals" or "PrintMembers")).Select(m => (m.Name, (long)m.GetParameters().Length))).Items.Where(q => q.v > 1).Select(q => q.k.Item1).ToLst();
            if (d.Count > 0) print(name, "twice:", once(d));
            var S = once(M.Where(m => !m.IsVirtual).Select(m => m.Name).Concat(t.GetFields(ALL).Select(f => f.Name)).Concat(t.GetProperties(ALL).Select(p => p.Name))).Where(PY.Has).ToLst();
            if (S.Count > 0 && argv.Contains("all")) print(name, "hides a function of Py:", S);
        }
    }
}
