# The program (C#, .NET 10)

One program, `bin/rc.exe`; `bin/rc NAME arguments` runs the module or script NAME.

| Folder | Content |
|---|---|
| `base/` | the library everything is written with (`Py`, `Lst`, `Dict`, `Set`, `Val`, `Obj`, `Rx`, `Bytes`, `Fmt`, `Json`, `Pool`, `capstone` ..) |
| `test/` | comparison with the Python version in `rc/` and `scripts/` of the project folder |
| `../compilers/msvc2012/model/` | forward model of `c2.dll 17.00.61030` |
| `../compilers/msvc2012/rc/` | the MSVC 2012 reader and the tools around it: one static class per module, `docs/MODULES.md` lists them. Big modules are split over several files of the same `partial` class (`rclow.cs`, `rclow.b.cs`, ..); `*.types.cs` hold classes that several modules share |
| `../compilers/msvc2012/scripts/` | measuring and looking for MSVC 2012, namespace `scripts`, one class per command |

    dotnet publish src          builds bin/rc.exe with native code (about 10 seconds)
    dotnet build src            only checks that everything compiles
    bin/rc help                 all commands with the beginning of their description; `bin/rc NAME --help` prints the whole description of one

The program finds the project folder by itself: it is the first folder above the program that holds `README.md` and `local/` (or `RC_ROOT`). `RC_RUNS` names another folder for results, `RC_PROCS` the number of
processes of a heavy run (2 without it).

## Adding something

- A command is a static class with `public static void main(Lst<string> argv)`; it is found by its name, nothing has to be registered. The `<summary>` of the class says what it does and which arguments it takes; `bin/rc modlist`
  makes `docs/MODULES.md` from the first sentence.
- Work over several processes: `Pool.map("rcfoo.job", items, n)`. The job is a static method with one parameter of type `Val`; argument and result travel as JSON.
- A rule of the reader names the compiler routine it inverts, with its address, in a remark above the code and in `compilers/msvc2012/docs/rc_passes.md` (`docs/METHOD.md`).
- The remarks `// module.py:LINE` above functions name the place in the Python version the function was made from. New functions have none.

## Conventions

The code was carried over function by function from Python, and it keeps Python's meaning where results depend on it. The library does that; .NET's own functions often differ in the corner cases.

- **Numbers.** `long` everywhere, no `int` variables. Arithmetic is checked: an overflow throws, also a cast to a narrower type (`unchecked((sbyte)x)`, `x & 0xFF`). Values of the program under study are `Int` (128 bits), `mask(64)` is 2^64 - 1.
  `shl`, `shr` work for every count; `fdiv`, `mod` round down for negative numbers.
- **Truth.** `on(x)`: neither null nor 0 nor empty. An optional number that is 0 is not missing: ask `x is not null` when that is meant.
- **Parts of texts and lists.** `Cut(from, to)` clips like a Python slice, negative places count from the end; `s.At(i)` is null outside, `L[-1]` is the last element.
- **Order.** `Dict` and `Set` keep the order of insertion, also after removals. `sorted`, `min`, `max`, `MostCommon` leave ties in their order. Texts are ordered by code: `sorted`, `cmp`, `lt`; never `string.Compare`, never `OrderBy` on texts
  without `StringComparer.Ordinal`. A result must never depend on the order of a .NET hash table.
- **Identity.** Nodes `N` and statements `St` are compared by identity, lists and dictionaries by content; `new Id(x)` is a key by identity. Lists such as `L.use` and `L.dfn` share their objects with the blocks.
- **Changing while walking** throws. Take a copy (`new(L)`, `L.Copy()`), or walk by index.
- **Patterns.** `static readonly Rx X = re.compile(@"..")`; `X.match(s)` at the start, `X.search(s)` anywhere, `X.Is(s)` and `X.Has(s)` when only yes or no matters. `m[1]` can be null, `m.g(1)` never is.
- **Texts of numbers.** `F("%d %-8s %.1f", ..)`, `repr(x)`, `str(x)`. No `$"{x}"` for floating point.
- **Exceptions are part of the logic**: `Unsupported` (the lifter cannot read the code), `Fail`, `KeyError`, `IndexError`, `ValueError`. `Lst`, `Dict` and `int64` throw them.
- **Values of open type** (JSON, options): `Val`; `v[0]`, `v["key"]`, `(long)v`, `(string)v`, `v.IsNone`, `v.As<Lst<Val>>()`. Large tables that only a few entries are needed of: `Big`.
- Lines up to about 200 characters, `/// <summary>` for what a function does, remarks for why.

Traps: a member called `F` hides the formatter (`Fmt.F`); a local named `max`, `set`, `str` hides the function; `Lst.Contains`, but `Dict.Has` and `Set.Has`; the default value of a tuple is not null.

## Checking against the Python version

The Python version is frozen. As long as a function has not been changed on purpose, both have to give the same. What the tools compare lies under `runs/port/` and stays private.

| Command | Compares |
|---|---|
| `bin/rc basetest`, `bin/rc bigtest` | the library against generated Python results (`src/test/expect.py` makes them) |
| `python src/test/systest.py DB.sqlite ROWS.json`, then `bin/rc systest DB.sqlite ROWS.json` | starting programs, time limits, workers, files, database |
| `python src/test/record.py ..`, then `bin/rc replay runs/port/cases/a [MODULE[.function[#n]]] [-q] [-p N]` | recorded calls: arguments, results and what a call changed in its arguments |
| `python src/test/stages.py tap`, then `rc stages SET N`, `python src/test/stages.py cmp SET` | the state of the lifter after every pass, the first text, every alternative of it |
| `rc stages one SET N texts=60`, `python src/test/stages.py cmpone SET` | whole reader runs, with a limit by number of texts instead of time |

`python src/test/stages.py diff ADDR PASS` shows the first difference of one function. `RC_ALTS=1` compares the alternatives of the first text only, `RC_ALTS=0` none (large functions).
A reference made by Python stays valid only as long as no rule is changed on purpose: after a change of the reader these comparisons show what the change reaches, no longer errors of the port.
