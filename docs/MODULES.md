# Modules and scripts

Made by `bin/rc modlist` from the first sentence of each file. The full description: `bin/rc NAME --help`, or at the top of the file itself.

## The reader

| Module | Purpose |
|---|---|
| `rcread` | no description |
| `rclow` | stage C of the reverse compiler: machine code back to a list the optimizer could have ended with. |
| `rcsem` | no description |
| `rcflow` | no description |
| `rcfn` | no description |
| `rcvar` | no description |
| `rckeep` | no description |
| `rcloop` | the optimizer's loop phase undone, and a probe table that asks the compiler what this phase does. |
| `rcmem` | no description |
| `rcsub` | no description |
| `rcszo` | no description |
| `rcvec` | which instruction the compiler makes of each _mm_* intrinsic, asked of the compiler itself. |
| `rcun` | no description |
| `rcil2c` | no description |
| `rcprint` | stage A of the reverse compiler: the compiler's first instruction list (IL0, rcil0.capture) -> flat C++. |
| `rcalt` | no description |
| `rcsched` | no description |
| `rctype` | no description |
| `rcways` | no description |
| `rccall` | no description |
| `rcwhole` | no description |
| `rcbatch` | no description |

## Functions with exception tables

| Module | Purpose |
|---|---|
| `rceh` | no description |
| `rcobj` | no description |
| `rcscope` | no description |
| `rcdtor` | no description |
| `rcjoin` | no description |

## Game, compiler and comparison

| Module | Purpose |
|---|---|
| `rcpath` | no description |
| `rcbase` | no description |
| `rcpe` | no description |
| `rccl` | no description |
| `rccmp` | no description |
| `rccoff` | no description |
| `rcintrin` | which number c2 gives each compiler intrinsic (tuple opcode 0x553, number at +0x48). |
| `rcsig` | no description |
| `rctruth` | no description |
| `rcext` | no description |
| `extbuild` | the eleven open-source projects that serve as a second test set: where their sources lie, how they are compiled with the game's compiler, and how one DLL with a debug file is linked from the objects of a project (rcext reads the result). |
| `cppprobe` | no description |
| `pdbfull` | no description |
| `devcalls` | the callees' real signatures, from the 2019 dev build (local/game/pc_dev_2019/Fallout4.exe + Fallout4.pdb, private, never packaged). |

## Looking into the real compiler

| Module | Purpose |
|---|---|
| `c2read` | Compact reader for the decompiled compiler (local/c2decomp/fn, local/c1decomp/fn). |
| `c2asm` | disassembly of one function of the compiler back end (c2.dll, 32-bit), call targets named. |
| `rctrace` | the real compiler under the Win32 debug API, with Python hooks at c2.dll functions. |
| `rcil` | the compiler's own instruction list (tuples) of the function being compiled, read at pass boundaries. |
| `rcil0` | the compiler's instruction list as the optimizer receives it (IL0), captured with its symbols. |
| `rcforce` | no description |
| `rcfire` | the firing record. Which routines of the real compiler act on a piece of source. |
| `rcprov` | the provenance record. For every emitted instruction of a compiled source: which routines of the real compiler created its tuple and rewrote it, in order. |
| `rcfork` | where two compiles part. |
| `rcfix` | stage B of the reverse compiler: the fixed-point test. |
| `rcncol` | what the real register allocator (NColor) saw and decided, read out of the running compiler. |
| `rcstack` | the compiler's frame-slot decision (StackPack) recorded from the running compiler, an exact model of it, and the inverse: what a source must change so that two locals swap their places in the frame. |
| `rcwrap` | where the compiler saves callee-saved registers LATE (shrink wrapping), recorded inside the real compiler. |
| `rcreg` | no description |
| `rcord` | no description |
| `rcframe` | the frame of a game function read backwards through StackPack (rc_passes.md section 9). |
| `rcfold` | register or memory operand? The allocator's fold decision for every candidate, recorded inside the real compiler (own tracer). |
| `rcfact` | no description |
| `rcsymids` | no description |
| `rcalloc` | the compiler's symbol-number timeline for one function: every SymAlloc / SymFree of the running compiler with the pass that asked for it. |
| `rcpool` | the compiler's symbol-number pools, replayed: what number every symbol gets, and what numbers they would get if extra symbols were allocated at some point (a dead local, another inline expansion ...). |
| `rcchain` | operand order of commutative chains (GlobalOptimize: Factoring / FactCanonSort), recorded from the running compiler, recomputed with the rule read from the compiler's own code, and turned round. |
| `rclw_scan` | no description |

## Tests and working copies

| Module | Purpose |
|---|---|
| `rcbench` | no description |
| `rcopen` | no description |
| `rccopy` | a working copy of the program for one agent or one experiment, so that several can change it at the same time. |

## Older reader v14f and its analysis tools (still used by the tests, not developed further)

| Module | Purpose |
|---|---|
| `rcdec` | no description |
| `rcemit` | no description |
| `rcsearch` | no description |
| `rcpairs` | the place catalogue. Where, and why, the reader's text compiles to other instructions than the game's. |
| `rccat` | what the bytes -> source reader (rcdec) writes differently from a known source, place by place. |
| `rcdefects` | what still differs in the non-exact functions of a benchmark sample, grouped into classes. |
| `rcstage` | two sources of one function compared INSIDE the compiler, pass boundary by pass boundary. |
| `rcwhy` | a draft against the game's code, allocator decision by allocator decision, inside the real compiler. |
| `rcblock` | what a differing straight-line region COMPUTES, game against draft. |
| `rcnum` | how many dead locals put the operands of commutative operations in the game's order. |
| `rcplace` | where to put how many unused locals so that the operand lists come out as in the game. |
| `rcflip` | the forced-order oracle: which operand lists must be the other way round for the game's code. |
| `rcconst` | corpus scan of the game for callee-saved xmm registers that hold nothing but a constant. |

## Others

| Module | Purpose |
|---|---|
| `rcagg` | no description |
| `rcclean` | no description |
| `rcinl` | no description |
| `rcmut` | no description |
| `rcpoint` | no description |

## scripts

Measuring and looking (compilers/msvc2012/scripts). They run from any folder: `bin/rc NAME ..`; results go to `runs/low/`.

| Script | Use |
|---|---|
| `addrtest` | no description |
| `altcount` | no description |
| `asm` | no description |
| `asmof` | no description |
| `atdiff` | no description |
| `atpoint` | no description |
| `audit1` | no description |
| `axt` | no description |
| `banerjee` | no description |
| `bareexit` | no description |
| `best` | no description |
| `bigskel` | no description |
| `both1` | no description |
| `bytetest` | no description |
| `ccmap` | no description |
| `chkal` | no description |
| `chkcopy` | no description |
| `chkcross` | no description |
| `chkgrep` | no description |
| `chkhl` | no description |
| `chkhome` | no description |
| `chklives` | no description |
| `chkneg` | no description |
| `chkprt` | no description |
| `chkpun` | no description |
| `chkqa` | no description |
| `chkset` | no description |
| `chktext` | no description |
| `chktj` | no description |
| `chktruth` | no description |
| `chkups` | no description |
| `chkwho` | no description |
| `chkwide` | no description |
| `classlist` | no description |
| `clus` | no description |
| `clus2` | no description |
| `cmpb` | no description |
| `cmpf` | no description |
| `crosstest` | no description |
| `datasym` | no description |
| `ddshow` | no description |
| `deaddef` | no description |
| `deadload` | no description |
| `decsw` | no description |
| `doccheck` | no description |
| `drows` | no description |
| `dupes` | no description |
| `echo` | no description |
| `ehrun` | no description |
| `ehshare` | no description |
| `ehshow` | no description |
| `ehtry` | no description |
| `ehwhy` | no description |
| `fcscan` | no description |
| `fdiff` | no description |
| `feat` | no description |
| `fields` | no description |
| `final1` | no description |
| `first` | no description |
| `firstx` | no description |
| `flowitems` | no description |
| `fltlit` | no description |
| `fltshare` | no description |
| `fparent` | no description |
| `fpcount` | no description |
| `fpmark` | no description |
| `fpruns` | no description |
| `fr2` | no description |
| `fralcen` | no description |
| `fralign` | no description |
| `frhome` | no description |
| `frmiss` | no description |
| `frobj` | no description |
| `frord` | no description |
| `frparm` | no description |
| `frspill` | no description |
| `frsyms` | no description |
| `frthru` | no description |
| `frx16` | no description |
| `ft` | no description |
| `funforms` | no description |
| `fvars` | no description |
| `game` | no description |
| `goal` | no description |
| `grp` | no description |
| `headcen` | no description |
| `heavy` | no description |
| `hk` | no description |
| `homeof` | no description |
| `homepar` | no description |
| `keepwall` | no description |
| `kindex` | no description |
| `kindtest` | no description |
| `latecen` | no description |
| `leafw` | no description |
| `left` | no description |
| `leftover` | no description |
| `leftrows` | no description |
| `listrt` | no description |
| `lists` | no description |
| `locktest` | no description |
| `look` | no description |
| `lookt` | no description |
| `loops` | no description |
| `lowall` | no description |
| `lowcen` | no description |
| `lowcmp` | no description |
| `lphase` | no description |
| `markcen` | no description |
| `marks` | no description |
| `mention` | no description |
| `missclass` | no description |
| `modflags` | no description |
| `modlist` | no description |
| `mutlook` | no description |
| `names` | no description |
| `nan3` | no description |
| `narrowand` | no description |
| `near` | no description |
| `nearlist` | no description |
| `nearmiss` | no description |
| `oneall` | no description |
| `onlyin` | no description |
| `optcmp` | no description |
| `optlist` | no description |
| `opttest` | no description |
| `opttext` | no description |
| `orphan` | no description |
| `outside` | no description |
| `passdiff` | no description |
| `passmap` | no description |
| `path` | no description |
| `plainname` | no description |
| `pr` | no description |
| `prl` | no description |
| `ran` | no description |
| `rawdiff` | no description |
| `rbconst` | no description |
| `rbtest` | no description |
| `readown` | no description |
| `redo` | no description |
| `regcen` | no description |
| `regwhy` | no description |
| `rejump` | no description |
| `reloads` | no description |
| `restv` | no description |
| `rownorm` | no description |
| `rowsof` | no description |
| `sbbcen` | no description |
| `selfrt` | no description |
| `shape` | no description |
| `show1` | no description |
| `shrink` | no description |
| `signt` | no description |
| `skel` | no description |
| `skelctx` | no description |
| `smallrest` | no description |
| `srctest` | no description |
| `stagel` | no description |
| `startax` | no description |
| `sub` | no description |
| `subb` | no description |
| `subl` | no description |
| `symal` | no description |
| `symborn` | no description |
| `symord` | no description |
| `symwords` | no description |
| `tailmark` | no description |
| `tdiff` | no description |
| `truth` | no description |
| `truthtest` | no description |
| `trytext` | no description |
| `unsup` | no description |
| `vartest` | no description |
| `vocab` | no description |
| `vocclass` | no description |
| `vocsum` | no description |
| `vtext` | no description |
| `whatif` | no description |
| `whereop` | no description |
| `whichopt` | no description |
| `whots` | no description |
| `whynone` | no description |
| `xcensus` | no description |
| `xmiss` | no description |
