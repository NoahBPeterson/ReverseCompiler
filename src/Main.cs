// rc COMMAND args..: every module and script that had a command line in Python is a command here (rc rcread X = rc rcread X); rc help lists them, rc COMMAND --help describes one.
public static class Program {
    public static int Main(string[] a) {
        int code = 0;
        // Python's recursion needs more stack than the 1.5 MB of the first thread
        var t = new Thread(() => {
            try {
                if (a.Length > 0 && a[0] == "worker") { Pool.Work(); return; }
                if (a.Length > 0 && a[0] is "help" or "--help" or "-h") { Console.WriteLine(Commands.List()); return; }
                if (a.Length == 0 || Commands.Find(a[0]) is not Action<Lst<string>> f) { warn("usage: rc COMMAND args..\ncommands: " + string.Join(" ", Commands.All())); code = 2; return; }
                if (a.Length > 1 && a[1] is "--help" or "-h") { Console.WriteLine(Commands.Doc(a[0])); return; }
                f(new Lst<string>(a.Skip(1)));
            }
            catch (SystemExit e) { if (e.text is string s) warn(s); code = e.text is null ? e.code : 1; }
            catch (Exception e) { flush(); warn($"{e.StackTrace}\n{errname(e)}: {e.Message}"); code = 1; }
            finally { flush(); }
        }, 1 << 28);
        t.Start(); t.Join();
        return code;
    }
}
