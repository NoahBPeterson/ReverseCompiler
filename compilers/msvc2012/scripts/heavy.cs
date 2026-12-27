namespace scripts;

/// <summary>heavy.turn(): waits until no other heavy run is going on; the lock is freed when this process ends</summary>
public static class heavy {
    static readonly Lst<FileStream> _H = [];
    public static void turn(string note = "") {
        if (_H.Count > 0) return;
        Directory.CreateDirectory(rcpath.in_project("agents"));
        // the same byte of the same file the Python scripts lock: runs of both take turns
        var f = new FileStream(rcpath.in_project("agents/heavy.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
        double t0 = time(); bool said = false;
        while (true)
            try { f.Lock(0, 1); break; }
            catch (IOException) {
                if (!said) { warn("waiting for another heavy run to end .."); said = true; }
                Thread.Sleep(3000);
            }
        _H.Add(f);
        if (said) warn(F("my turn after %.0f s", time() - t0));
    }
}
