using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace model;

/// <summary>The passes of BackToC.cs count a function as right when some text comes out. These three run the same passes and keep the text
/// (BACK_TEXT = folder), so that `rc backproof` can compile it with the real compiler and compare the bytes.</summary>
public static class BackProof {
    public static string file(string name) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(name)))[..16];
    internal static void keep(Mem m, Type pass) {
        if (Environment.GetEnvironmentVariable("BACK_TEXT") is not { Length: > 0 } to) return;
        string? of(string field) => pass.GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null) as string;
        string at = Path.Combine(to, file(m.text(m.u32(m.u32(m.func) + 4), 4000)));
        if (of("lastErr") is { } wrong) File.WriteAllText(at + ".err", wrong); else File.WriteAllText(at + ".cpp", of("lastCpp") ?? "");
    }
}

/// <summary>BytesToCBack with its text kept</summary>
public static class BytesToCText {
    public const long at = BytesToCBack.at;
    public const bool only = BytesToCBack.only;
    public static IEnumerable<string> check(Mem a, Mem b) => BytesToCBack.check(a, b);
    public static void run(Mem m) { BytesToCBack.run(m); BackProof.keep(m, typeof(BytesToCBack)); }
}

/// <summary>FullBackToC with its text kept</summary>
public static class FullToCText {
    public const long at = FullBackToC.at;
    public const string until = FullBackToC.until;
    public const bool chain = FullBackToC.chain, only = FullBackToC.only;
    public static IEnumerable<string> check(Mem a, Mem b) => FullBackToC.check(a, b);
    public static void run(Mem m) { FullBackToC.run(m); BackProof.keep(m, typeof(FullBackToC)); }
}

/// <summary>BackToC with its text kept</summary>
public static class ListToCText {
    public const long at = BackToC.at;
    public const string until = BackToC.until;
    public const bool chain = BackToC.chain, only = BackToC.only;
    public static IEnumerable<string> check(Mem a, Mem b) => BackToC.check(a, b);
    public static void run(Mem m) { BackToC.run(m); BackProof.keep(m, typeof(BackToC)); }
}
