"""systest.py DB.sqlite ROWS.json: number and sum of the rows of every table, read by Python; then `rc systest DB.sqlite ROWS.json`"""
import hashlib
import json
import sqlite3
import sys

c = sqlite3.connect("file:%s?mode=ro" % sys.argv[1].replace("\\", "/"), uri=True)
sha = lambda s: hashlib.sha1(s.encode("utf-8")).hexdigest()
D = {}
for (t,) in c.execute("SELECT name FROM sqlite_master WHERE type='table' ORDER BY name").fetchall():
    k, h, a = 0, [], ""
    for r in c.execute("SELECT * FROM %s ORDER BY rowid" % t):
        k += 1
        h.append(repr(r))
        if k % 1000 == 0:
            a = sha(a + sha("".join(h)))
            h = []
    D[t] = [k, sha(a + sha("".join(h)))]
json.dump(D, open(sys.argv[2], "w", encoding="utf-8"))
print(D)
