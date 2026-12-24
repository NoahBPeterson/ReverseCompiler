# ReverseCompiler

Turns the machine code of a function compiled with Visual C++ 2012 for x64 (cl 17.00.61030) back into C++ that compiles to exactly the same bytes.

It does so by walking the compiler's own decisions backwards. The back end of the compiler (c2.dll) has been decompiled; every rule of the reader undoes one decision of one of its
routines. What the bytes leave open is tried out with the real compiler, which also has the last word on every result.

Test material is Fallout 4 (1.10.163) and eleven open-source projects built with the same compiler.

State on 2026-12-24: 87.6 % of the game's functions and 47.1 % of its code bytes come back exact (estimate from random samples, run of 2026-12-23); 68.5 % of 8,000 random functions up to
900 bytes with the first text already, without any search. Details and next steps: `docs/STATUS.md`.

## Start here

| You want to | Read |
|---|---|
| continue the work | `CLAUDE.md` (rules), `docs/STATUS.md` (state, next steps), `docs/METHOD.md` (how a rule is made) |
| understand the reader | `docs/ARCHITECTURE.md`, `docs/MODULES.md` |
| look up a command, a data structure or an opcode | `docs/REFERENCE.md` |
| avoid what already went wrong | `docs/PITFALLS.md` |
| know what the compiler does | `docs/compiler/README.md`, above all `docs/compiler/rc_passes.md` |
| take the method to another game | `docs/PORTING.md` |
| see how it came about | `docs/history/README.md` |
| set up the reminders of a longer session | `docs/REMINDERS.md` |
| publish something | `docs/PUBLISHING.md` |

## Build and try it

    dotnet publish src

builds the program into `bin/` (about 10 seconds; again after every change of the code). Needed: Windows x64, the .NET 10 SDK, and the private folder `local/` (`local/README.md` says what is in it and
where it comes from; the disassembler `capstone.dll` lies there too).

    bin/rc rcread show 0x142107c80

prints the C++ found for one function and the number of instructions that differ (0 = exact). Any function start address of the game works.

    bin/rc first 300 31 try1

lifts 300 random functions without search and prints the share of exact ones by size (results in `runs/low/try1.json`).

`bin/rc` alone lists all commands. A command is a module of `src/rc/` or a script of `src/scripts/` with the same name; the first lines of that file say what it does and which arguments it takes.

## Folders

| Folder | Content |
|---|---|
| `src/` | the program, C#: `rc/` the reader and all tools around it, one flat folder of modules (`rcpath` is the only place that knows where things lie), `scripts/` measuring and looking, `base/` the library both use, `test/` the comparison with the Python version |
| `bin/` | the built program; not in the repository |
| `rc/`, `scripts/` | the older version in Python, from which `src/` was made (2026-12-24). Frozen: it is the reference for `src/test/`, new rules go into `src/` only |
| `docs/` | documentation; `docs/compiler/` what is known about the compiler, `docs/history/` logs and older notes |
| `data/` | small tables the reader loads, and the samples (`data/README.md`) |
| `agents/` | working copies for parallel work (`agents/README.md`) |
| `runs/` | results; every run writes a new file here |
| `local/` | private: compiler, decompiled compiler, game, debug files, known sources. Never publish |
| `archive/` | finished one-off scripts and probes that the notes name (`archive/README.md`) |
