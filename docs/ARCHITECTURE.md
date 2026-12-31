# How the reverse compiler is built

Every module with its purpose: `docs/MODULES.md` (made by `modlist` from the first sentence of each file, run it again after changes).

## The idea

The compiler back end turns the front end's first instruction list into machine code in passes. The reader goes the same way in the other direction:

    bytes --C--> the optimizer's last list --B--> the front end's first list --A--> C++ text --> real compiler --> compare with the bytes

| Stage | From -> to | Modules |
|---|---|---|
| C | bytes -> a list the optimizer could have ended with | `rclow` (class `Lift`) with `rcsem rcflow rcfn rcvar rckeep rcloop rcmem rcsub rcszo`; functions with exception tables: `rceh rcobj rcscope rcdtor rcjoin` |
| B | the optimizer's list -> a list the front end could have made | `rcun` (`rcun.undo`), checked by the fixed-point test `rcfix` |
| A | first list -> C++ | `rcil2c`, `rcprint` |
| Reader | all three, then a search over what the bytes leave open, judged by the real compiler | `rcread`, `rcbatch`; alternatives `rcalt rcsched rctype rcways rccall` |

Coverage of the single stages, measured on their own: A prints 330 of 417 first lists so that they compile back to the same list (326 to the same code); B gives 299 of 393 the
same code with `undo`, three flow forms and `keep`.

The compiler cannot be inverted uniquely: many sources give the same bytes, and any of them is a correct answer. What the bytes do not show is listed at the end.

## A run of the reader (`rcread.one`, `rcread.search`)

1. `rcread.lifted(addr)` builds the `Lift` for each flag set the function may have been compiled with (`rcbench.flag_sets_of`), `rcread.start(addr, opts)` prints its text.
2. `rclow.axes(L)` says which axes have more than one possible value for this function. Their values are printed as further start texts.
3. `rcbatch.run` compiles up to 60 texts in one run of the real compiler (about 12 ms per text) and compares each function with the game's bytes (`rccmp.compare`).
4. The best texts are taken on: every alternative (a function from text to text) that touches the differing rows is tried, in rounds, until 0 rows differ or the time is over.
   Kinds in `rcread.LATENT` are kept even if they do not help alone, because their effect may only show together with another one.
5. Exact = 0 rows differ, where a row is an instruction with its operands and relocations.

## Stage C in detail: `rclow.Lift`

Steps in the order of `__init__`: for exception functions `esc` first; `unordered`, frames, flagstore, ways, signature (-> `outgoing`, `self.ret`, `retbyte`, `retlow`), stack (sets
`self.slots` = frame cells), build (-> `crossed`/`uncross`, `sunk`, `arity`, `argbytes`, `leftover`), edges, webs (-> `vectors`, `widths`, `pweb`), restart when `self.need` is more than the
parameters known, unread, pcopy, scan, promoted, settle, chains, partial, rounds, tails (-> `vtail`, `thread`), exits, settle (late), noprefetch, join("tail") when exit=tail, divs, vain,
unthread, bitsets, prior, zerofirst, carry, scan, reread, field, indvar, natural, lonely, overwritten, unmerge, `szo`, restart for `esc` and `atobj`, `vanished`, plain, hcopy, `compared`, squeezed,
types, hold, widened, cleared, truth4.

Data
- Blocks `Blk(id, S, succ, pred, term, next)`.
- Statements `St(kind, d, e, k, x=None)` with `.alt`; kinds def, store, eff, br, ret, sw.
- Nodes `N(op, a, T, x)` with `.d`; `T` = (class, size), class 0 open, 1 signed, 2 unsigned, 5 float, 6 struct, 12 and up vector. A memory node `m` has x = (size, displacement, global address, frame
  offset) and a = [base, index]. A call node has x = {"t", "k", "ts"}.
- After `scan()`: `self.dfn[w]` = [(block, pos, st)], `self.use[w]` = [(block, pos, st, node)].
- `text(addr, opts, L)`: printer text -> bits -> predicate -> byvalue -> strings -> nameless -> slot -> wayout. Class `Rows` writes the lines for the printer.

The class `Lift` is spread over `rclow.cs`, `rclow.b.cs`, `rclow.c.cs`, `rclow.d.cs`, `rcvar.cs` (rules about which variable a value belongs to) and `rcszo.cs` (compares read back from flags). A name defined twice is
reported by the C# compiler; two rules that write the same field are not.

## Options and axes of the lifter

Options switch one rule each; the value "0" turns it off. They exist to measure a rule and to find which rule changed a text (`whichopt`, `optcmp`, `opttest`).

    vol byte lock vt set prior cret small asc npf plain lone ended rknown wide vret vcall idx pred thr rep out byval str cross sink rb sw sqz slot fold0 arg8
    keep early hand zero rank rpast carry exk exo exv exr exw exm exn exb van iv unf inc mset late csel over pcopy stay reread field hcopy indvar truth swaps tags undef fork
    szo word uword imm16 argb bsign cmov1 cshare ret1 twob mixw dem4 cmp8 zero2 two cyc cont below mcmp inner again vtail

Rules without a switch: `unordered`, the unsigned 2-byte constant, `odds`, `atobj`, the result rules, `tlsleft`, `steady`, rdtsc, scalar conversion in vectors.

Axes are choices the bytes leave open; the search tries their values (`rclow.AXES`, `rclow.axes(L)`):

    exit ret tail rep thr vain place cond res dep back vt split edge part vars form lock fit plain prior byte vol out byval rank early zero cross sink rb slot fold0 van under np hid a<k>
    on the text: known idx whole

Alternatives (functions text -> texts), by module:

    rcread   inline share name keep object whole formal order scope float base reload loop frame via ahead width sub
    rcsched  lock chain
    rcalt    free exit flag tail split else known home unshare result volatile swap head own apart count choice sign behind
    rctype   type
    rcways   dup fork hole into retw
    rccall   top arity comma join differ put twice held

Environment variables of the search: `RC_NEAR=N` (up to N differing rows a round starts from texts with different machine code), `RC_MUT` (single types exchanged in close texts, `rcmut`), `RC_FOLLOW` (parameters follow the type of the value), `RC_WIDER`,
`RC_PER` (texts per compiler run), `RC_GROUP`, `RC_SKEL`, `RC_SAY=1` (every round with its times).
Environment variables for experiments: `RC_CRTNAME RC_ARMOBJ RC_INDEXED RC_OBJSPLIT RC_PLACEDEEP RC_PLACEDEPTH RC_PLACEWIDTH RC_RUNSPILLS RC_RUNTWICE RC_RUNSLOTS RC_PLACESAY RC_PLACED RC_BEGINSECS RC_SETTLEMAX RC_SETTLE RC_CARRIED RC_SINGLY RC_REUSE RC_EPOCH RC_DIVIDED RC_SCOPED RC_KTSAVE RC_KTNAME RC_NDB RC_LATEMODELS RC_TRIESSAY RC_HIDSAY RC_HIDPAIR RC_LOCK RC_REG RC_FOCUS RC_SCHED RC_CALLS RC_ARITY RC_SUBTOP RC_FPMODE RCOBJ_<name> RC_OFF RC_STRT RC_FILLR RC_FILLO RC_SPNT RC_ZPRS RC_SHLO RC_SWEEP RC_SWEEP_EARLY RC_SWEEP_HELD RC_FROM RC_SWEEPDIR RC_SWEEP_S RC_BIG RC_LEAF RC_VSRC RC_CLPATCH RC_LANE RC_STEP RC_GLOBJ RC_ROWS RC_AGAIN RC_VOBJ RC_FLOWW RC_ADDRW RC_FLOWW_S RC_SWEEP_OPS RC_SWEEP_KICKS RC_SWEEP_KICKBY RC_SWEEP_FLOW RC_SWEEP_ADDR RC_SWEEP_COPY RC_SWEEP_LITS RC_SWEEP_POINTS RC_SWEEP_RATE RC_SWEEP_KEEP RC_KEEP RC_LOOSE RC_UZF RC_IXB RC_WALKS WALK_SAY RC_MERGE RC_OPS RC_NDKINDS RC_NDFIX RC_NDTEXT RC_SAY RC_SAYTEXT`; `RC_IMAGE` names another exe, `RC_RUNS` another folder
for results, `RC_PROCS` the number of processes, `RC_ROOT` the project folder, `RCEXT` and `RCEXT_REC` choose an external project (`rcext.use`).

## Oracles: the real compiler as a witness

- `rccl` runs it, also with single passes switched off by a byte patch (patched copies in `local/patched/bin`, built when needed).
- `rcforce` turns single yes/no decisions round: a stub in front of 857 routines (`rcforce build` makes `local/patched/force`).
- `rctrace` runs it under the debugger with hooks (functions of the reader) at any routine; on top of it `rcil`, `rcil0` (instruction lists at pass boundaries), `rcncol` (register allocator), `rcstack` (frame slots),
  `rcwrap` (late register saves), `rcfire` (which routines act), `rcprov` (which routine made or changed each instruction), `rcfork` (where two compiles part), `rcreg` and `rcord` (first register and
  scheduling decision that differs from the game).

## What the bytes do not show

A named local or a repeated expression; address variables (except saved but never used, and a kept order); a reassigned parameter or a local; the sign of plain operations; int or float constant stores; names;
scopes (except shared frame cells and tail jumps); variable or memory place (except the copy mark); how many times a condition was written; which equal returns were one statement (partly shown); volatile (except
unshared loads, unmerged stores and the struct form of a dead read); index or moving pointer (except marks); one or several variables at a join; `?:` or `if/else`; `r = X; if (C) r = Y;` or two arms; a value set
before an `if` or in both arms; a byte result or a widened byte; the number of fixed parameters of a variadic callee; WHICH parameter is the struct by value; struct copy or field copies (except into an unaliased
place); the byte offset of a named member pointer; which all-ones constant is the unsigned one; the spelling of a float `if` under /fp:fast; `x - 3` or `x + -3`; the order inside the inner sum of three products; a
struct returned by value or a `__restrict` pointer parameter returned; `return this` or the returned object for the first parameter; `((n+4-1)/4)*4` or `n+3 & ~3`.

## Marks in printed text

`x<k>_FUN_e0NN()` state change of an exception function; `FUN_e801()` result complete; `FUN_eaNN(p)` address stored into the NN-th cell a cleanup piece reads; struct types `C<k>_<n>`; typedefs s1 s2 s4 s8
u1 u2 u4 u8 f4 f8 P PR (`typedef P_* __restrict PR`); `rt_fn` the function itself.
