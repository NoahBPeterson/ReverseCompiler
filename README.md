# ReverseCompiler

Turns the machine code of a function compiled with Visual C++ 2012 for x64 (cl 17.00.61030) back into C++ that compiles to exactly the same bytes.

It does so by walking the compiler's own decisions backwards. The back end of the compiler (c2.dll) has been decompiled; every rule of the reader undoes one decision of one of its
routines. What the bytes leave open is tried out with the real compiler, which also has the last word on every result.

Test material is Fallout 4 (1.10.163) and eleven open-source projects built with the same compiler.

Current reverse-reader performance: 90.2 % of the game's functions and 55.2 % of its code bytes come back exact (estimate from random samples, with search); 72.3 % of 8,000 random functions up to 900 bytes with the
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

| Test of the forward model | Right | Of | Share |
|---|---|---|---|
| From the front end's stream to the bytes, known functions (`t42c..f`) | 417 | 417 | 100.0 % |
| From the front end's stream to the bytes, `ref_j2` (`j1.lst`) | 480 | 480 | 100.0 % |
| From the front end's stream to the bytes, extra files (`j2.lst`) | 1428 | 1428 | 100.0 % |
| From the front end's stream to the bytes, exception/SEH/inline/intrinsic/reader probes | 193 | 193 | 100.0 % |
| From the front end's stream to the bytes, test program (`more1.lst`) | 2574 | 2574 | 100.0 % |
| From the front end's stream to the bytes, randomly generated (`t13.lst`) | 21129 | 21130 | 100.0 % |
| Single-branch probes, behind the inliner to the bytes (`BytesFromFront`) | 9119 | 9119 | 100.0 % |
<!-- end of modules -->

## Backward model (back-to-front)

Tests of single passes: each backward step runs inside a copy of the compiler's memory that still holds its own symbols, on `t42c..f` (417 known functions). The reader does not use them, and from the raw bytes alone they do not give a single exact function yet. The rates of the reverse compiler itself are in the next section. Details: `docs/BACKWARD.md`.

| Backward pass / chain (last to first) | Right | Of | Share |
|---|---:|---:|---:|
| Raw bytes → post-Encode `Mem` (`DecodeBack`, byte-exact) | 417 | 417 | 100.0 % |
| `dop2_EncodeAndRelated` (`EncodeBack`) | 414 | 417 | 99.3 % |
| `LoFinalRunAtEnd` (`LoFinalRunAtEndBack`) | 417 | 417 | 100.0 % |
| `Schedule` (`ScheduleBack`) | 399 | 414 | 96.4 % |
| `dop2_PreEncode` (`PreEncodeBack`, `MscClean` + `Schedule` + `LoFinalRunAtEnd`) | 393 | 417 | 94.2 % |
| Tail chain behind frame (`TailBehindFrameBack`, steps 4–7) | 357 | 417 | 85.6 % |
| `dop2_CodegenUpdate` (`FrameBack`, stack frame / prologue / epilogue) | 417 | 417 | 100.0 % |
| Chained frame → bytes (`FrameToBytesBack`, steps 3–8, pass-inverse in memory) | 271 | 417 | 65.0 % |
| Chained regalloc → bytes (`RegToBytesBack`, steps 2–8, pass-inverse in memory) | 261 | 417 | 62.6 % |
| Chained post-lower → bytes (`PostLowerToBytesBack`, steps 1–8, pass-inverse in memory) | 261 | 417 | 62.6 % |
| Full 9-pass backend chain (`CodegenToBytesBack`, steps 0–8, pass-inverse in memory) | 216 | 417 | 51.8 % |
| `dop2_GlobalRegAlloc` (`RegistersBack`) | 404 | 417 | 96.9 % |
| `Peeps` (`PeepsBack`) | 417 | 417 | 100.0 % |
| `dop2_PostLowerPreRegAllocGlobalOpts` (`PostLowerBack`) | 416 | 417 | 99.8 % |
| `dop2_Codegen` (`CodegenBack`, lowering) | 417 | 417 | 100.0 % |
| `ChainToLower` (`ChainToLowerBack`, pre-lower opts) | 386 | 417 | 92.6 % |
| `GlobalOptimize` (`GlobalOptimizeBack`) | 255 | 417 | 61.2 % |
| Recovered IR → C++ compiled byte-exact (`BackToC` + `cl`, control from true first list 351/423) | 227 | 423 | 53.7 % |
| Post-Encode → C++ compiled byte-exact (`FullBackToC` + `cl`; 403/417 print text) | 6 | 423 | 1.4 % |
| Raw x86-64 bytes → C++ compiled byte-exact (`BytesToCBack` + `cl`; 396/417 print text) | 0 | 423 | 0.0 % |

### Reverse reader by byte band (Fallout 4, `g41a–j`)

The results on Fallout 4 use the game's debug file: the record of the function and the prototypes of the functions it calls. Without it the first text is exact for 1,083 of 1,500 random functions of 24 to 900 bytes instead of 1,086, and for 98 of 800 of 400 to 2,000 bytes with and without it (29 December 2026). The compiler's flags per source file come from it in both cases.

Powers-of-two size bands up to `> 32K` bytes (`rc rcbench table --pow2`), measured on 28 December 2026 on random functions: `g41a–e` up to 900 bytes, `g41f–j` above (84 functions, among them all 10 above 16 KB). Up to 4 KB the reader searches 12 seconds per starting text, at most 5 minutes per function (for six functions of 2–4 KB only the first text was finished). ¹ Above 4 KB only the first text is made, without search, at most 400 seconds; "no text" includes the functions that were not finished by then.

| Size band | Game functions (share) | Share of code bytes | Exact / tried (95% Wilson CI) | Median / Q1 instr agreement | Stop: no text / no compile / differs |
|---|---:|---:|---|---|---|
| `< 32 B` | 72,710 (26.6%) | 2.4% | 79 / 80 (98.8%, 93–100%) | 100.0% / 100.0% | 0 / 0 / 1 |
| `32–64 B` | 57,706 (21.1%) | 6.9% | 88 / 88 (100.0%, 96–100%) | 100.0% / 100.0% | 0 / 0 / 0 |
| `64–128 B` | 72,000 (26.4%) | 16.6% | 75 / 77 (97.4%, 91–99%) | 100.0% / 100.0% | 0 / 0 / 2 |
| `128–256 B` | 38,664 (14.2%) | 17.2% | 47 / 54 (87.0%, 76–94%) | 100.0% / 100.0% | 0 / 0 / 7 |
| `256–512 B` | 19,199 (7.0%) | 17.1% | 25 / 42 (59.5%, 44–73%) | 100.0% / 93.0% | 1 / 0 / 16 |
| `512–1K` | 8,469 (3.1%) | 15.1% | 5 / 29 (17.2%, 8–35%) | 82.9% / 54.0% | 0 / 0 / 24 |
| `1K–2K` | 2,954 (1.1%) | 10.3% | 1 / 21 (4.8%, 1–23%) | 83.4% / 61.1% | 0 / 1 / 19 |
| `2K–4K` | 1,015 (0.4%) | 7.0% | 0 / 18 (0.0%, 0–18%) | 56.1% / 20.0% | 0 / 0 / 18 |
| `4K–8K` ¹ | 279 (0.1%) | 3.8% | 0 / 14 (0.0%, 0–22%) | 12.7% / 0.0% | 2 / 1 / 11 |
| `8K–16K` ¹ | 112 (0.0%) | 3.0% | 2 / 11 (18.2%, 5–48%) | 0.0% / 0.0% | 4 / 0 / 5 |
| `16K–32K` ¹ | 8 (0.0%) | 0.4% | 0 / 8 (0.0%, 0–32%) | 78.1% / 77.9% (2 functions) | 6 / 0 / 2 |
| `> 32K` ¹ | 2 (0.0%) | 0.2% | 0 / 2 (0.0%, 0–66%) | — | 2 / 0 / 0 |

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
| `rc/`, `scripts/` | frozen Python reference for `src/test/`; new rules go into `compilers/` only |
| `docs/` | project-wide documentation (`STATUS.md`, `FORWARD.md`, `BACKWARD.md`, `ARCHITECTURE.md`, `MODULES.md`) |
| `data/` | target-binary tables and samples (`data/README.md`) |
| `agents/` | working copies for parallel work (`agents/README.md`) |
| `runs/` | results; every run writes a new file here |
| `local/` | private: compiler, decompiled compiler, game, debug files, known sources. Never publish |
| `archive/` | finished one-off scripts and probes that the notes name (`archive/README.md`) |

## License

ReverseCompiler is licensed under the **GNU Affero General Public License v3.0 (AGPL-3.0)** — see [LICENSE](LICENSE).

Contributions require agreement to the [Contributor License Agreement](CLA.md) — see [CONTRIBUTING.md](CONTRIBUTING.md).
