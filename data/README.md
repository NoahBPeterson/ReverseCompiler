# data/: tables the reader loads

| File | Content | Made by |
|---|---|---|
| `flags.json` | compiler flags of a function where they are known (measured with its known source); grows by itself | `rcbase.flags_for` |
| `variadic.json` | functions of the game with a variable number of arguments, and how many fixed ones; 13 entries are known to be wrong, 14 missing | `rcsig` |
| `ehparent.json` | cleanup and catch pieces: [smallest function it belongs to, kind, state or try block, number of such functions]; used by `rclow` | `fparent` |
| `exc_ehparent.json` | the same pieces with another choice where several functions share one, last value = number of the catch; used by `rceh.pieces()` | `rceh`, when missing |
| `eh_owners.json` | every cleanup and catch piece with all functions it belongs to; `ehrun` draws its samples from it | by hand from `rceh.pieces()` on 2026-12-23 |
| `eh.json` | exception tables of the game, one record per function | `rceh` |
| `intrin.json` | the compiler's intrinsics: number, name, types, which arguments must be constants | `rcintrin` |
| `vecops.json` | vector intrinsics that become a single instruction | `rcvec make` |
| `opnames.json` | names of instruction-list operations learnt from listings | `rcstage` |
| `probes.jsonl` | 2,684 small C++ functions of our own, each with one construct, and the machine code they become (key, family, source, code) | `cppprobe run` |
| `routes.json` | address ranges that other compilers or other command lines produced, and the functions built with `/Od` | copied from the lists of the checker (`local/f4check/compare.py`) |
| `flt_mods.json` | the game's source files and their command lines, from the debug file | `modflags` |
| `flt_fpruns.json` | which part of the code was compiled with which float mode | `fpruns` |
| `flt_datasym.json` | symbols of the data sections: literals and variables | `datasym` |
| `flt_fvars.json` | float constants that are variables with a name of their own | `fvars` |
| `samples/` | the fixed samples, one address per line; which one is for what: `docs/METHOD.md` | `rcbench mksample` |

Most of these tables are made from the game (`docs/PUBLISHING.md`).
