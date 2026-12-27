# ReverseCompiler

Turns the machine code of a function compiled with Visual C++ 2012 for x64 (cl 17.00.61030) back into C++ that compiles to exactly the same bytes.

It does so by walking the compiler's own decisions backwards. The back end of the compiler (c2.dll) has been decompiled; every rule of the reader undoes one decision of one of its
routines. What the bytes leave open is tried out with the real compiler, which also has the last word on every result.

Test material is Fallout 4 (1.10.163) and eleven open-source projects built with the same compiler.

State on 2026-12-26: 89.6 % of the game's functions and 51.3 % of its code bytes come back exact (estimate from random samples, with search); 71.7 % of 8,000 random functions up to 900 bytes with the
first text already, without any search. Details and next steps: `docs/STATUS.md`.

## Progress by module

The compiler is first rebuilt forwards, module by module, and compared with the real one; the way back is built on that. Shares are by code size and count only routines that run for 417 known functions.
**Read** = every branch of the routine is written down. **Rebuilt** = the routine is part of the model in `compilers/msvc2012/model/`; this is an upper limit, single branches can still be missing. Modules 02 to 04 are now connected to the whole chain (`BytesFromStream`), from the front end's stream to finished bytes and unwind/exception tables.

<!-- modules: written by `bin/rc ccmap`, do not edit -->
| Module of the compiler | Read | Rebuilt |
|---|---|---|
| 01 Start-up, switches and tables | 0 % | 4 % |
| 02 Reading the front end's output | 92 % | 78 % |
| 03 Function set-up | 100 % | 71 % |
| 04 Inline expansion | 92 % | 85 % |
| 05 Alias sets and definitions | 99 % | 90 % |
| 06 Flow graph | 82 % | 90 % |
| 07 Optimizer, first part | 97 % | 94 % |
| 08 Optimizer on SSA form | 100 % | 89 % |
| 09 Vectorizer | 100 % | 90 % |
| 10 Optimizer, second part | 99 % | 93 % |
| 11 Loops | 100 % | 96 % |
| 12 Steps behind the optimizer | 96 % | 93 % |
| 13 Lowering to machine operations | 95 % | 91 % |
| 14 Early peepholes | 100 % | 96 % |
| 15 Register candidates | 100 % | 95 % |
| 16 Register allocator | 100 % | 88 % |
| 17 Flow behind the registers | 100 % | 95 % |
| 18 Stack frame, prologue, epilogue | 91 % | 94 % |
| 19 Late peepholes | 100 % | 97 % |
| 20 Clean-up and scheduler | 100 % | 92 % |
| 21 Encoding | 58 % | 59 % |
| 22 Object file, unwind and debug data | 12 % | 16 % |
| **02 to 21 together (code generation)** | 95 % | 88 % |
| Front end (c1xx.dll) | 0 % | 0 % |

| Test of the forward model | Right | Of | Share | Date |
|---|---|---|---|---|
| Known functions, from behind the inliner to the bytes | 417 | 417 | 100.0 % | 2026-12-26 |
| Files with 1,428 more functions, same way | 1428 | 1428 | 100.0 % | 2026-12-26 |
| Randomly generated functions, same way | 21129 | 21130 | 100.0 % | 2026-12-26 |
| Module 02 alone, known functions | 417 | 417 | 100.0 % | 2026-12-26 |
| Module 02 alone, the files with 1,428 more functions | 1428 | 1428 | 100.0 % | 2026-12-26 |
| Functions of the test program, same way | 2573 | 2573 | 100.0 % | 2026-12-26 |
| Probe functions for single branches, same way | 9119 | 9119 | 100.0 % | 2026-12-26 |
| Module 02 alone, functions of the test program | 2575 | 2575 | 100.0 % | 2026-12-26 |
| From the front end's stream to the bytes, known functions | 417 | 417 | 100.0 % | 2026-12-27 |
| From the front end's stream to the bytes, ref_j2 (480 functions) | 480 | 480 | 100.0 % | 2026-12-27 |
| From the front end's stream to the bytes, files with 1,428 more functions | 1428 | 1428 | 100.0 % | 2026-12-27 |
| From the front end's stream to the bytes, exception, inline, intrinsic and reader probes | 193 | 193 | 100.0 % | 2026-12-27 |
| From the front end's stream to the bytes, functions of the test program (more1) | 2574 | 2574 | 100.0 % | 2026-12-27 |
| From the front end's stream to the bytes, randomly generated functions (t13) | 21129 | 21130 | 100.0 % | 2026-12-27 |
<!-- end of modules -->

### Why some modules are intentionally low

The forward model targets everything in `c2.dll` that determines a function's machine bytes and unwind/exception tables (modules **02 to 21**). The remaining low percentages are mostly infrastructure that does not affect emitted code:

- **01 Start-up, switches and tables (0% read, 4% rebuilt):** Over 280 KB of its 365 KB is just four one-time static table initializers (`Intrin_attrs`, `RegSymShared`, `cgintrin_data_init`, `Diff_arg_intrinsics`), plus CRT/DLL startup, command-line switch parsing (`MscProcessSwitches`), and global symbol-header loading. The forward model reads those static tables straight from `c2.dll`'s memory image instead of re-implementing startup code.
- **21 Encoding (58% read, 59% rebuilt):** The x64 instruction encoder itself is rebuilt and byte-exact. The remaining ~41% is mainly `.asm` listing generation (`LiListFunction`, `LiPrintInstr`, `MdPrintSpecial`, `MdPrintOpcode`, `namestring2`, `LiSetCurSource`) and COFF buffer attachment, which do not change the emitted bytes.
- **22 Object file, unwind and debug data (12% read, 16% rebuilt):** Only the per-function unwind and exception-table builders (`.pdata`/`.xdata`, C++ EH `FuncInfo`, SEH scope tables) are modeled. The remaining ~84% is whole-file COFF serialization, symbol/relocation emission, and debug records (`coff_symbol`, `coff_initrec`, `SymbolWrite`, `coff_end`, `CoffTerm`), which aren't needed to match a function's bytes and unwind tables.
- **Front end (`c1xx.dll`, 0%):** Sits upstream of `c2.dll`; the forward model starts from the IL stream that `c1xx.dll` passes to `c2.dll`.
- **Unreached branches inside 02–21:** The remaining ~12% not rebuilt across modules 02–21 is mainly cold or rarely-hit branches (e.g., `/Od`, `/GL` LTCG, uncommon intrinsics, or edge cases that never fired across the 26,222 tested functions).

## Start here

| You want to | Read |
|---|---|
| continue the work | `CLAUDE.md` (rules), `docs/STATUS.md` (state, next steps), `docs/METHOD.md` (how a rule is made) |
| understand the reader | `docs/ARCHITECTURE.md`, `docs/MODULES.md` |
| look up a command, a data structure or an opcode | `docs/REFERENCE.md` |
| avoid what already went wrong | `docs/PITFALLS.md` |
| know what the compiler does | `compilers/msvc2012/docs/README.md`, above all `compilers/msvc2012/docs/rc_passes.md` |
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

`bin/rc` alone lists all commands. A command is a module of `compilers/msvc2012/rc/` or a script of `compilers/msvc2012/scripts/` with the same name; the first lines of that file say what it does and which arguments it takes.

## Folders

| Folder | Content |
|---|---|
| `compilers/` | compiler-version-specific implementations; `compilers/msvc2012/` is the baseline (`cl 17.00.61030` x64): `model/` (forward model of `c2.dll`), `rc/` (reverse compiler and tools, with `rcpath` as the path hub), `scripts/` (analysis and verification scripts), `docs/` (pass docs and routine/test maps), `data/` (compiler tables) |
| `src/` | shared C# entry point and runtime: `Main.cs`, `Commands.cs`, `rc.csproj`, `base/` (shared utilities), `test/` (comparison with the Python reference) |
| `bin/` | the built program; not in the repository |
| `rc/`, `scripts/` | the older version in Python, from which `src/` was made (2026-12-24). Frozen: it is the reference for `src/test/`, new rules go into `compilers/` only |
| `docs/` | project-wide documentation (`STATUS.md`, `FORWARD.md`, `ARCHITECTURE.md`, `MODULES.md`, `history/`) |
| `data/` | target-binary tables and samples (`data/README.md`) |
| `agents/` | working copies for parallel work (`agents/README.md`) |
| `runs/` | results; every run writes a new file here |
| `local/` | private: compiler, decompiled compiler, game, debug files, known sources. Never publish |
| `archive/` | finished one-off scripts and probes that the notes name (`archive/README.md`) |
