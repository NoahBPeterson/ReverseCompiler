/// <summary>Known sources that stand in whole files with headers of their own (test answers, never read by the reader): local/truth/full.tsv, one function per line: address, size, file, flags with the folders of the headers, decorated name.</summary>
public static partial class rctruth {
    public sealed record Whole(string file, Lst<string> flags, string name);
    static Dictionary<string, Whole>? _whole;
    /// <summary>the file a function's source stands in, or nothing</summary>
    public static Whole? whole(string addr) {
        if (_whole is null) {
            var W = new Dictionary<string, Whole>(); string p = rcpath.in_project("local/truth/full.tsv");
            if (System.IO.File.Exists(p)) foreach (string l in System.IO.File.ReadLines(p)) { var w = l.Split('\t'); if (w.Length == 5) W[w[0]] = new(w[2], new(w[3].Split(' ', StringSplitOptions.RemoveEmptyEntries)), w[4]); }
            _whole = W;
        }
        return _whole.GetValueOrDefault(_norm(addr));
    }
}
