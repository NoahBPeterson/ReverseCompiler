"""working copies of the C# program for several authors at once: everybody has an own copy of src/, owns some files and puts them into the main src/ when the whole program builds with them
ws.py new NAME FILE ..    copy src/ to runs/port/ws/NAME/src; NAME owns the files (names under src/rc/ without a folder, else paths below src/)
ws.py own NAME FILE ..    more files for NAME
ws.py take NAME           fetch the files of the others (and the base library, the tools) from the main src/
ws.py build NAME [n]      build the copy, print the first n (40) errors
ws.py give NAME           put NAME's files into the main src/ if the main program builds with them; the versions before are kept in runs/port/ws/_old/
ws.py main                build the main src/ (program: src/bin/Release/net10.0/rc.exe)
ws.py say NAME|all TEXT   a note for an author; every command of that author prints the notes not seen yet
the program of a copy: runs/port/ws/NAME/src/bin/Release/net10.0/rc.exe"""
import os, re, shutil, subprocess, sys, time
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
MAIN, WS = os.path.join(ROOT, "src"), os.path.join(ROOT, "runs", "port", "ws")


def files(d):
    r = {}
    for a, ds, fs in os.walk(d):
        ds[:] = [x for x in ds if x not in ("bin", "obj", "__pycache__")]
        for f in fs:
            if f.endswith((".cs", ".csproj", ".py", ".json", ".props")):
                p = os.path.join(a, f)
                r[os.path.relpath(p, d).replace("\\", "/")] = p
    return r


def data(p):
    with open(p, "rb") as f:
        return f.read()


def put(b, p):
    os.makedirs(os.path.dirname(p), exist_ok=True)
    for _ in range(50):
        try:
            with open(p + ".new", "wb") as f:
                f.write(b)
            os.replace(p + ".new", p)
            return
        except PermissionError:
            time.sleep(0.1)
    raise PermissionError(p)


def owned(name):
    return set(open(os.path.join(WS, name, "own.txt")).read().split())


def full(f):
    return f if "/" in f else "rc/" + f


def build(d, n=40):
    empty = os.path.join(WS, "_empty")
    os.makedirs(empty, exist_ok=True)
    e = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", MSBUILDDISABLENODEREUSE="1")
    r = subprocess.run(["dotnet", "build", "-c", "Release", "-p:RestoreSources=" + empty.replace("\\", "/"), "-v", "q", "-nologo", "-clp:NoSummary"], cwd=d, capture_output=True, text=True, encoding="utf-8", errors="replace", env=e)
    L = list(dict.fromkeys(re.sub(r"\s*\[[^\]]*csproj\]\s*$", "", x.strip()).replace(d + os.sep, "").replace(d.replace("\\", "/") + "/", "") for x in (r.stdout + r.stderr).split("\n") if re.search(r"(error|warning) \w+:|error :", x)))
    E = [x for x in L if "error" in x]
    W = [x for x in L if "error" not in x]
    for x in E[:n]:
        print(x[:400])
    if len(E) > n:
        print("..", len(E), "errors")
    if not E and r.returncode:
        print((r.stdout + r.stderr)[-1500:])
    if not E:
        for x in W[:n]:
            print(x[:300])
        if len(W) > n:
            print("..", len(W), "warnings")
    return r.returncode == 0


class Lock:
    def __enter__(self):
        self.p = os.path.join(WS, "_lock")
        t = time.time()
        while True:
            try:
                os.mkdir(self.p)
                return self
            except FileExistsError:
                try:
                    if time.time() - os.path.getmtime(self.p) > 300:
                        os.rmdir(self.p)
                        continue
                except OSError:
                    pass
                if time.time() - t > 900:
                    raise SystemExit("the lock is not free: " + self.p)
                time.sleep(0.5)

    def __exit__(self, *_):
        os.rmdir(self.p)


def take(name, quiet=False):
    d, own = os.path.join(WS, name, "src"), owned(name)
    have, main, ch = files(d), files(MAIN), []
    for f, p in main.items():
        if f not in own and (f not in have or data(have[f]) != data(p)):
            put(data(p), os.path.join(d, f))
            ch.append(f)
    for f in have:
        if f not in main and f not in own:
            os.remove(have[f])
            ch.append("-" + f)
    if not quiet:
        print("new from the main program:", " ".join(ch) or "nothing")


def notes(name):
    """prints the notes for name that were not printed yet"""
    p, q = os.path.join(WS, "notes.txt"), os.path.join(WS, name, "seen.txt")
    if not os.path.exists(p) or not os.path.isdir(os.path.dirname(q)):
        return
    L = open(p, encoding="utf-8").read().split("\n\n")
    n = int(open(q).read()) if os.path.exists(q) else 0
    for x in L[n:]:
        w, _, t = x.partition("\n")
        if w.split(" ")[-1] in ("all", name) and t:
            print("NOTE (%s)\n%s\n" % (w, t.strip()))
    open(q, "w").write(str(len(L) - (not L[-1].strip())))


def main():
    a = sys.argv[1:]
    if not a:
        return print(__doc__)
    os.makedirs(WS, exist_ok=True)
    c, name = a[0], a[1] if len(a) > 1 else ""
    if c == "say":
        with Lock(), open(os.path.join(WS, "notes.txt"), "a", encoding="utf-8", newline="\n") as f:
            f.write("%s for %s\n%s\n\n" % (time.strftime("%H:%M"), name, re.sub(r"\n\s*\n", "\n", " ".join(a[2:]).strip())))
        return
    if name:
        notes(name)
    if c == "new":
        d = os.path.join(WS, name)
        if os.path.exists(d):
            return print("there is one already:", d, "owns", " ".join(sorted(owned(name))))
        os.makedirs(d)
        open(os.path.join(d, "own.txt"), "w").write("\n".join(full(f) for f in a[2:]) + "\n")
        with Lock():
            for f, p in files(MAIN).items():
                put(data(p), os.path.join(d, "src", f))
        print("copy:", os.path.join(d, "src"), "owns", " ".join(sorted(owned(name))))
    elif c == "own":
        open(os.path.join(WS, name, "own.txt"), "a").write("\n".join(full(f) for f in a[2:]) + "\n")
    elif c == "take":
        with Lock():
            take(name)
    elif c == "build":
        t = time.time()
        print("builds" if build(os.path.join(WS, name, "src"), int(a[2]) if len(a) > 2 else 40) else "does not build", "(%.0f s)" % (time.time() - t))
    elif c == "give":
        d, st = os.path.join(WS, name, "src"), os.path.join(WS, "_stage")
        with Lock():
            main_, own = files(MAIN), owned(name)
            new = {f: data(os.path.join(d, f)) for f in own if os.path.exists(os.path.join(d, f)) and (f not in main_ or data(main_[f]) != data(os.path.join(d, f)))}
            if not new:
                return print("nothing new")
            have = files(st) if os.path.exists(st) else {}
            for f, p in main_.items():
                b = new.get(f) or data(p)
                if f not in have or data(have[f]) != b:
                    put(b, os.path.join(st, f))
            for f in new:
                if f not in main_:
                    put(new[f], os.path.join(st, f))
            for f in have:
                if f not in main_ and f not in new:
                    os.remove(have[f])
            if not build(st):
                return print("NOT given: the main program does not build with your files (`take` first when others have changed something; keep what others call as it is, or add an overload)")
            k = time.strftime("%m%d_%H%M%S")
            for f, b in new.items():
                if f in main_:
                    put(data(main_[f]), os.path.join(WS, "_old", k + "_" + name, f))
                put(b, os.path.join(MAIN, f))
            open(os.path.join(WS, "log.txt"), "a").write("%s %s gave %s\n" % (time.strftime("%H:%M:%S"), name, " ".join(sorted(new))))
        print("given:", " ".join(sorted(new)))
    elif c == "main":
        with Lock():
            print("builds" if build(MAIN) else "does not build")
    else:
        print(__doc__)


if __name__ == "__main__":
    main()
